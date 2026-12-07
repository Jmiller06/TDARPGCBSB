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
}

/// <summary>Kinds of placeable block. Values are sent over the network: only append.</summary>
public enum BlockKind : byte { None = 0, OakLog = 1, OakBeam = 2 }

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
        foreach (var ((x, y), col) in _blocks)
            foreach (var (level, b) in col) ops.Add(new EditOp(EditKind.PlaceBlock, x, y, Data: (byte)b, Level: level));
        return ops;
    }
}
