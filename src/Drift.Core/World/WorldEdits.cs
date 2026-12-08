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
    /// <summary>A block was placed in hex (Q, R) at Level. Data is the BlockKind.</summary>
    PlaceBlock = 5,
    /// <summary>The block in hex (Q, R) at Level was taken.</summary>
    RemoveBlock = 6,
    /// <summary>The cell of ground in hex (Q, R) at Level was dug out.</summary>
    DigGround = 7,
    /// <summary>A cell of ground was put in hex (Q, R) at Level. Data is the TileKind.</summary>
    FillGround = 8,
    /// <summary>Someone hit the ground cell in hex (Q, R) at Level with a tool (effect only, not stored). Peer is who.</summary>
    DigHit = 9,
    /// <summary>A wall section from hex (Q, R) to its neighbour in direction Data (0 east, 1 north-east, 2 north-west), at Level.</summary>
    PlaceWall = 10,
    /// <summary>That wall section was taken down.</summary>
    RemoveWall = 11,
}

/// <summary>Kinds of placeable block. Values are sent over the network: only append.</summary>
public enum BlockKind : byte
{
    None = 0, OakLog = 1, OakBeam = 2,
    /// <summary>A torch standing on whatever is under its cell.</summary>
    Torch = 3,
    /// <summary>A torch hung like a sconce on the side of the solid cell next door, toward Hex.Neighbors[0] to [5].</summary>
    TorchSide0 = 4, TorchSide1 = 5, TorchSide2 = 6, TorchSide3 = 7, TorchSide4 = 8, TorchSide5 = 9,
    /// <summary>A loose rock lying on the ground: grown by the seed here and there, or put down by a player.</summary>
    Rock = 10,
    /// <summary>A lump of stone on the surface with Incendium in it. Only the seed grows these.</summary>
    IncendiumNode = 11,
}

public static class BlockKindExtensions
{
    /// <summary>Does this block stop you and hold you up? A torch doesn't.</summary>
    public static bool IsSolid(this BlockKind kind) => kind is BlockKind.OakLog or BlockKind.OakBeam;

    /// <summary>Small things that lie or hang on something else and come away when it goes: torches, rocks, ore nodes.</summary>
    public static bool IsLoose(this BlockKind kind) => kind.IsTorch() || kind is BlockKind.Rock or BlockKind.IncendiumNode;

    public static bool IsTorch(this BlockKind kind) => kind >= BlockKind.Torch && kind <= BlockKind.TorchSide5;

    /// <summary>What a torch hangs on: -1 for the cell under it, else the neighbour (0 to 5) whose side it is fixed to.</summary>
    public static int TorchMount(this BlockKind kind) => kind is >= BlockKind.TorchSide0 and <= BlockKind.TorchSide5 ? kind - BlockKind.TorchSide0 : -1;

    /// <summary>The torch fixed to the side of the neighbour in direction <paramref name="dir"/> (0 to 5).</summary>
    public static BlockKind SideTorch(int dir) => (BlockKind)((int)BlockKind.TorchSide0 + dir);
}

/// <summary>One change to the world, as the host sends it.</summary>
/// <remarks>Level is a block's height: it fills Level to Level + 1, so it stands on ground of height Level.</remarks>
public readonly record struct EditOp(EditKind Kind, int Q, int R, double Day = 0, int Peer = 0, byte Data = 0, int Level = 0)
{
    public static byte[] EncodeList(IReadOnlyList<EditOp> ops)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(ops.Count);
        foreach (var op in ops) { w.Write((byte)op.Kind); w.Write(op.Q); w.Write(op.R); w.Write(op.Day); w.Write(op.Peer); w.Write(op.Data); w.Write(op.Level); }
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
    public static (int X, int Y, int Dir) WallHome(int q, int r, int dir) =>
        dir < 3 ? (q, r, dir) : (q + Hex.Neighbors[dir].Dq, r + Hex.Neighbors[dir].Dr, dir - 3);

    /// <summary>Is there a wall section from (q, r) toward neighbour <paramref name="dir"/> (0 to 5) at this level?</summary>
    public bool HasWall(int q, int r, int dir, int level)
    {
        var (hx, hy, hd) = WallHome(q, r, dir);
        return _walls.TryGetValue((hx, hy), out var l) && l.Contains(((byte)hd, level));
    }

    /// <summary>Wall sections whose home end is this hex: direction (0 to 2) and level.</summary>
    public IReadOnlyList<(byte Dir, int Level)> WallsFrom(int q, int r) =>
        _walls.TryGetValue((q, r), out var l) ? l : Array.Empty<(byte, int)>();

    /// <summary>Every hex that is the home end of some wall section (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> WallHexes => _walls.Keys;

    public int WallCount { get; private set; }

    /// <summary>
    /// How the ground differs from what the seed grew, cell by cell: per hex
    /// column, level to what is there now (Sky for a cell dug out).
    /// </summary>
    readonly Dictionary<(int, int), SortedList<int, TileKind>> _cells = new();

    /// <summary>The changed cells of a column of ground by level, or null if it's as the seed grew it.</summary>
    public SortedList<int, TileKind>? Cells(int q, int r) => _cells.TryGetValue((q, r), out var c) ? c : null;

    /// <summary>Goes up when the ground itself changes (dug or filled), so height caches know to refresh.</summary>
    public int TerrainVersion { get; private set; }

    /// <summary>Host only: tool hits so far on each cell of ground. Cleared when that cell changes.</summary>
    public readonly Dictionary<(int, int, int), int> DigHits = new();

    /// <summary>Host only: chop hits so far on each tree. Not sent; a tree just needs N hits from anyone.</summary>
    public readonly Dictionary<(int, int), int> ChopHits = new();

    /// <summary>Goes up on every change, so caches know to refresh.</summary>
    public int Version { get; private set; }

    public bool IsRemoved(int q, int r) => _removed.Contains((q, r));
    public bool IsGrown(int q, int r) => _grown.Contains((q, r));
    public bool HasSapling(int q, int r) => _saplings.ContainsKey((q, r));
    public IReadOnlyDictionary<(int, int), double> Saplings => _saplings;

    /// <summary>How many blocks are in a hex column, at any height.</summary>
    public int BlockCount(int q, int r) => BlocksIn(q, r).Count;

    /// <summary>
    /// What the seed left lying on a hex's surface (a rock, an ore node), and at
    /// which level, if anything. The world sets this; such a thing counts as a
    /// block in that cell until it's taken (a RemoveBlock there), and never comes back.
    /// </summary>
    public Func<int, int, (int Level, BlockKind Kind)?>? Natural;

    /// <summary>Hexes whose natural rock or node has been taken, with the level it lay at.</summary>
    readonly Dictionary<(int, int), int> _taken = new();
    /// <summary>Columns holding both a natural thing and placed blocks: the two together, by level.</summary>
    readonly Dictionary<(int, int), List<KeyValuePair<int, BlockKind>>> _merged = new();
    readonly Dictionary<(int, int), KeyValuePair<int, BlockKind>[]> _alone = new();

    (int Level, BlockKind Kind)? NaturalAt(int q, int r) =>
        Natural == null || _taken.ContainsKey((q, r)) ? null : Natural(q, r);

    /// <summary>The block at (q, r, level), or None.</summary>
    public BlockKind BlockAt(int q, int r, int level)
    {
        if (_blocks.TryGetValue((q, r), out var l))
            foreach (var (lv, k) in l) if (lv == level) return k;
        return NaturalAt(q, r) is { } n && n.Level == level ? n.Kind : BlockKind.None;
    }

    /// <summary>Blocks in a hex column by level, lowest first. Empty if none.</summary>
    public IReadOnlyList<KeyValuePair<int, BlockKind>> BlocksIn(int q, int r)
    {
        _blocks.TryGetValue((q, r), out var placed);
        if (NaturalAt(q, r) is not { } n) return placed ?? (IReadOnlyList<KeyValuePair<int, BlockKind>>)Array.Empty<KeyValuePair<int, BlockKind>>();
        if (placed == null)
        {
            if (_alone.Count > 50_000) _alone.Clear();
            if (!_alone.TryGetValue((q, r), out var one)) _alone[(q, r)] = one = new[] { new KeyValuePair<int, BlockKind>(n.Level, n.Kind) };
            return one;
        }
        if (_merged.TryGetValue((q, r), out var both)) return both;
        both = new List<KeyValuePair<int, BlockKind>>(placed);
        if (both.FindIndex(e => e.Key == n.Level) < 0)
        {
            int at = 0;
            while (at < both.Count && both[at].Key < n.Level) at++;
            both.Insert(at, new KeyValuePair<int, BlockKind>(n.Level, n.Kind));
        }
        return _merged[(q, r)] = both;
    }

    /// <summary>Whether any block sits in levels [from, to) of a column.</summary>
    public bool AnyBlockIn(int q, int r, int from, int to)
    {
        if (!_blocks.TryGetValue((q, r), out var l)) return false;
        foreach (var (lv, _) in l) if (lv >= from && lv < to) return true;
        return false;
    }

    /// <summary>Every column that has blocks (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> BlockColumns => _blocks.Keys;

    public void Apply(EditOp op)
    {
        var key = (op.Q, op.R);
        if (op.Kind is EditKind.PlaceBlock or EditKind.RemoveBlock) _merged.Remove(key);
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
                int i = _blocks.TryGetValue(key, out var col) ? col.FindIndex(e => e.Key == op.Level) : -1;
                if (i < 0)
                {
                    // Not a placed block: the rock or node the seed left here, then. It's gone for good.
                    if (NaturalAt(op.Q, op.R) is not { } n || n.Level != op.Level) return;
                    _taken[key] = op.Level;
                    _alone.Remove(key);
                    break;
                }
                col!.RemoveAt(i);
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
            case EditKind.FillGround:
            {
                if (!_cells.TryGetValue(key, out var col)) _cells[key] = col = new();
                col[op.Level] = op.Kind == EditKind.DigGround ? TileKind.Sky : (TileKind)op.Data;
                DigHits.Remove((op.Q, op.R, op.Level));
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
        foreach (var ((x, y), c) in _cells)
            foreach (var (level, kind) in c)
                ops.Add(kind == TileKind.Sky ? new EditOp(EditKind.DigGround, x, y, Level: level) : new EditOp(EditKind.FillGround, x, y, Data: (byte)kind, Level: level));
        // Before the placed blocks, so a rock put back where a natural one was taken stays.
        foreach (var ((x, y), level) in _taken) ops.Add(new EditOp(EditKind.RemoveBlock, x, y, Level: level));
        foreach (var ((x, y), l) in _walls)
            foreach (var (dir, level) in l) ops.Add(new EditOp(EditKind.PlaceWall, x, y, Data: dir, Level: level));
        foreach (var ((x, y), col) in _blocks)
            foreach (var (level, b) in col) ops.Add(new EditOp(EditKind.PlaceBlock, x, y, Data: (byte)b, Level: level));
        return ops;
    }
}
