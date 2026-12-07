using System;
using System.Collections.Generic;
using System.IO;

namespace Drift.Core.World;

public enum EditKind : byte
{
    /// <summary>A tree was chopped down.</summary>
    RemoveTree = 1,
    /// <summary>An acorn was planted; Day is when.</summary>
    PlantSapling = 2,
    /// <summary>A sapling grew into a tree.</summary>
    GrowTree = 3,
    /// <summary>Someone hit a tree (effect only, not stored). Peer is who.</summary>
    ChopHit = 4,
    /// <summary>A block was placed in hex (X, Y) at Level. Data is the BlockKind.</summary>
    PlaceBlock = 5,
    /// <summary>The block in hex (X, Y) at Level was taken.</summary>
    RemoveBlock = 6,
    /// <summary>The top cell of the ground in hex (X, Y) was dug out.</summary>
    DigGround = 7,
    /// <summary>A cell of ground was put on top of the ground in hex (X, Y). Data is the TileKind.</summary>
    FillGround = 8,
    /// <summary>Someone hit the ground in hex (X, Y) with a tool (effect only, not stored). Peer is who.</summary>
    DigHit = 9,
    /// <summary>A wall section from hex (X, Y) to its neighbour in direction Data (0 east, 1 north-east, 2 north-west), at Level.</summary>
    PlaceWall = 10,
    /// <summary>That wall section was taken down.</summary>
    RemoveWall = 11,
}

/// <summary>Kinds of placeable block. Values are sent over the network: only append.</summary>
public enum BlockKind : byte { None = 0, OakLog = 1, OakBeam = 2, Torch = 3 }

public static class BlockKindExtensions
{
    /// <summary>Does this block stop you and hold you up? A torch doesn't.</summary>
    public static bool IsSolid(this BlockKind kind) => kind is not (BlockKind.None or BlockKind.Torch);
}

/// <summary>One change to the world, as the host sends it.</summary>
/// <remarks>Level is a block's height: it fills Level to Level + 1, so it stands on ground of height Level.</remarks>
public readonly record struct EditOp(EditKind Kind, int X, int Y, double Day = 0, int Peer = 0, byte Data = 0, int Level = 0)
{
    public static byte[] EncodeList(IReadOnlyList<EditOp> ops)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(ops.Count);
        foreach (var op in ops) { w.Write((byte)op.Kind); w.Write(op.X); w.Write(op.Y); w.Write(op.Day); w.Write(op.Peer); w.Write(op.Data); w.Write(op.Level); }
        w.Flush();
        return ms.ToArray();
    }

    public static List<EditOp>? DecodeList(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int n = r.ReadInt32();
            if (n < 0 || n > 1_000_000) return null;
            var list = new List<EditOp>(n);
            for (int i = 0; i < n; i++)
                list.Add(new EditOp((EditKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadInt32(), r.ReadByte(), r.ReadInt32()));
            return list;
        }
        catch (EndOfStreamException) { return null; }
    }
}

/// <summary>
/// Everything players have changed in the seeded world. The world is still
/// generated from the seed; these edits are laid on top. The host is the only
/// one that makes edits; it sends them to everyone as EditOps, and sends the
/// whole set (ToOps) to players who join later.
/// </summary>
public sealed class WorldEdits
{
    readonly HashSet<(int, int)> _removed = new();
    readonly Dictionary<(int, int), double> _saplings = new();
    readonly HashSet<(int, int)> _grown = new();
    readonly Dictionary<(int, int), List<KeyValuePair<int, BlockKind>>> _blocks = new();   // sorted by level

    /// <summary>
    /// Wall sections, each running from a hex's centre to a neighbour's centre
    /// at one level. Kept under the end that has the neighbour to its east,
    /// north-east or north-west (directions 0 to 2), so each section has one home.
    /// </summary>
    readonly Dictionary<(int, int), List<(byte Dir, int Level)>> _walls = new();

    /// <summary>The same section named from its home end: directions 3 to 5 are 0 to 2 seen from the other hex.</summary>
    public static (int X, int Y, int Dir) WallHome(int x, int y, int dir) =>
        dir < 3 ? (x, y, dir) : (x + Hex.Neighbors[dir].Dq, y + Hex.Neighbors[dir].Dr, dir - 3);

    /// <summary>Is there a wall section from (x, y) toward neighbour <paramref name="dir"/> (0 to 5) at this level?</summary>
    public bool HasWall(int x, int y, int dir, int level)
    {
        var (hx, hy, hd) = WallHome(x, y, dir);
        return _walls.TryGetValue((hx, hy), out var l) && l.Contains(((byte)hd, level));
    }

    /// <summary>Wall sections whose home end is this hex: direction (0 to 2) and level.</summary>
    public IReadOnlyList<(byte Dir, int Level)> WallsFrom(int x, int y) =>
        _walls.TryGetValue((x, y), out var l) ? l : Array.Empty<(byte, int)>();

    /// <summary>Every hex that is the home end of some wall section (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> WallHexes => _walls.Keys;

    public int WallCount { get; private set; }

    /// <summary>How a column of ground differs from what the seed grew: cells dug off the top, then cells put back on.</summary>
    public sealed class ColumnEdit
    {
        public int Dug;
        public readonly List<TileKind> Added = new();
    }

    readonly Dictionary<(int, int), ColumnEdit> _columns = new();

    /// <summary>The changes to a column of ground, or null if it's as the seed grew it.</summary>
    public ColumnEdit? Column(int x, int y) => _columns.TryGetValue((x, y), out var c) ? c : null;

    /// <summary>Goes up when the ground itself changes (dug or filled), so height caches know to refresh.</summary>
    public int TerrainVersion { get; private set; }

    /// <summary>Host only: tool hits so far on the top of each column of ground. Cleared when that column changes.</summary>
    public readonly Dictionary<(int, int), int> DigHits = new();

    /// <summary>Host only: chop hits so far on each tree. Not sent; a tree just needs N hits from anyone.</summary>
    public readonly Dictionary<(int, int), int> ChopHits = new();

    /// <summary>Goes up on every change, so caches know to refresh.</summary>
    public int Version { get; private set; }

    public bool IsRemoved(int x, int y) => _removed.Contains((x, y));
    public bool IsGrown(int x, int y) => _grown.Contains((x, y));
    public bool HasSapling(int x, int y) => _saplings.ContainsKey((x, y));
    public IReadOnlyDictionary<(int, int), double> Saplings => _saplings;

    /// <summary>How many blocks are in a hex column, at any height.</summary>
    public int BlockCount(int x, int y) => _blocks.TryGetValue((x, y), out var l) ? l.Count : 0;

    /// <summary>The block at (x, y, level), or None.</summary>
    public BlockKind BlockAt(int x, int y, int level)
    {
        if (!_blocks.TryGetValue((x, y), out var l)) return BlockKind.None;
        foreach (var (lv, k) in l) if (lv == level) return k;
        return BlockKind.None;
    }

    /// <summary>Blocks in a hex column by level, lowest first. Empty if none.</summary>
    public IReadOnlyList<KeyValuePair<int, BlockKind>> BlocksIn(int x, int y) =>
        _blocks.TryGetValue((x, y), out var l) ? l : Array.Empty<KeyValuePair<int, BlockKind>>();

    /// <summary>Whether any block sits in levels [from, to) of a column.</summary>
    public bool AnyBlockIn(int x, int y, int from, int to)
    {
        if (!_blocks.TryGetValue((x, y), out var l)) return false;
        foreach (var (lv, _) in l) if (lv >= from && lv < to) return true;
        return false;
    }

    /// <summary>Every column that has blocks (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> BlockColumns => _blocks.Keys;

    public void Apply(EditOp op)
    {
        var key = (op.X, op.Y);
        switch (op.Kind)
        {
            case EditKind.RemoveTree:
                _grown.Remove(key);
                _removed.Add(key);
                ChopHits.Remove(key);
                break;
            case EditKind.PlantSapling:
                _saplings[key] = op.Day;
                break;
            case EditKind.GrowTree:
                if (!_saplings.Remove(key)) return;
                _grown.Add(key);
                break;
            case EditKind.PlaceBlock:
            {
                if (!_blocks.TryGetValue(key, out var col)) _blocks[key] = col = new();
                int i = 0;
                while (i < col.Count && col[i].Key < op.Level) i++;
                var entry = new KeyValuePair<int, BlockKind>(op.Level, (BlockKind)op.Data);
                if (i < col.Count && col[i].Key == op.Level) col[i] = entry; else col.Insert(i, entry);
                break;
            }
            case EditKind.RemoveBlock:
            {
                if (!_blocks.TryGetValue(key, out var col)) return;
                int i = col.FindIndex(e => e.Key == op.Level);
                if (i < 0) return;
                col.RemoveAt(i);
                if (col.Count == 0) _blocks.Remove(key);
                break;
            }
            case EditKind.PlaceWall:
            {
                if (op.Data > 2) return;
                if (!_walls.TryGetValue(key, out var l)) _walls[key] = l = new();
                if (l.Contains((op.Data, op.Level))) return;
                l.Add((op.Data, op.Level));
                WallCount++;
                break;
            }
            case EditKind.RemoveWall:
            {
                if (!_walls.TryGetValue(key, out var l) || !l.Remove((op.Data, op.Level))) return;
                if (l.Count == 0) _walls.Remove(key);
                WallCount--;
                break;
            }
            case EditKind.DigGround:
            {
                if (!_columns.TryGetValue(key, out var col)) _columns[key] = col = new();
                if (col.Added.Count > 0) col.Added.RemoveAt(col.Added.Count - 1); else col.Dug++;
                DigHits.Remove(key);
                TerrainVersion++;
                break;
            }
            case EditKind.FillGround:
            {
                if (!_columns.TryGetValue(key, out var col)) _columns[key] = col = new();
                col.Added.Add((TileKind)op.Data);
                DigHits.Remove(key);
                TerrainVersion++;
                break;
            }
            default:
                return; // effects change nothing
        }
        Version++;
    }

    /// <summary>The whole edit set as ops, for a player who just joined.</summary>
    public List<EditOp> ToOps()
    {
        var ops = new List<EditOp>();
        foreach (var (x, y) in _removed) ops.Add(new EditOp(EditKind.RemoveTree, x, y));
        foreach (var ((x, y), day) in _saplings) ops.Add(new EditOp(EditKind.PlantSapling, x, y, day));
        foreach (var (x, y) in _grown)
        {
            ops.Add(new EditOp(EditKind.PlantSapling, x, y));
            ops.Add(new EditOp(EditKind.GrowTree, x, y));
        }
        foreach (var ((x, y), c) in _columns)
        {
            for (int i = 0; i < c.Dug; i++) ops.Add(new EditOp(EditKind.DigGround, x, y));
            foreach (var kind in c.Added) ops.Add(new EditOp(EditKind.FillGround, x, y, Data: (byte)kind));
        }
        foreach (var ((x, y), l) in _walls)
            foreach (var (dir, level) in l) ops.Add(new EditOp(EditKind.PlaceWall, x, y, Data: dir, Level: level));
        foreach (var ((x, y), col) in _blocks)
            foreach (var (level, b) in col) ops.Add(new EditOp(EditKind.PlaceBlock, x, y, Data: (byte)b, Level: level));
        return ops;
    }
}
