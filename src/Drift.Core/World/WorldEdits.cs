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
}

/// <summary>One change to the world, as the host sends it.</summary>
public readonly record struct EditOp(EditKind Kind, int X, int Y, double Day = 0, int Peer = 0)
{
    public static byte[] EncodeList(IReadOnlyList<EditOp> ops)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(ops.Count);
        foreach (var op in ops) { w.Write((byte)op.Kind); w.Write(op.X); w.Write(op.Y); w.Write(op.Day); w.Write(op.Peer); }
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
                list.Add(new EditOp((EditKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadInt32()));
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

    /// <summary>Host only: chop hits so far on each tree. Not sent; a tree just needs N hits from anyone.</summary>
    public readonly Dictionary<(int, int), int> ChopHits = new();

    /// <summary>Goes up on every change, so caches know to refresh.</summary>
    public int Version { get; private set; }

    public bool IsRemoved(int x, int y) => _removed.Contains((x, y));
    public bool IsGrown(int x, int y) => _grown.Contains((x, y));
    public bool HasSapling(int x, int y) => _saplings.ContainsKey((x, y));
    public IReadOnlyDictionary<(int, int), double> Saplings => _saplings;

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
        return ops;
    }
}
