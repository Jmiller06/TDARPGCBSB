using System;
using System.Collections.Generic;
using System.IO;

namespace Drift.Core.Items;

public readonly record struct ItemStack(ItemId Id, int Count);

/// <summary>
/// A player's items, as a list with one row per kind of item, in the order
/// they were first picked up. The host owns the real copy and sends each
/// player theirs whenever it changes.
/// </summary>
public sealed class Inventory
{
    readonly List<ItemStack> _rows = new();

    public IReadOnlyList<ItemStack> Rows => _rows;

    /// <summary>Goes up on every change, so views know when to refresh.</summary>
    public int Version { get; private set; }

    public int Count(ItemId id)
    {
        foreach (var r in _rows) if (r.Id == id) return r.Count;
        return 0;
    }

    public bool Has(ItemId id) => Count(id) > 0;

    public void Add(ItemId id, int count = 1)
    {
        if (count <= 0 || !ItemCatalog.Exists(id)) return;
        for (int i = 0; i < _rows.Count; i++)
            if (_rows[i].Id == id) { _rows[i] = _rows[i] with { Count = _rows[i].Count + count }; Version++; return; }
        _rows.Add(new ItemStack(id, count));
        Version++;
    }

    /// <returns>False (and no change) if there aren't enough.</returns>
    public bool Remove(ItemId id, int count = 1)
    {
        for (int i = 0; i < _rows.Count; i++)
        {
            if (_rows[i].Id != id) continue;
            if (_rows[i].Count < count) return false;
            if (_rows[i].Count == count) _rows.RemoveAt(i);
            else _rows[i] = _rows[i] with { Count = _rows[i].Count - count };
            Version++;
            return true;
        }
        return false;
    }

    /// <summary>Replaces the contents with what the host says we have.</summary>
    public void CopyFrom(Inventory other)
    {
        _rows.Clear();
        _rows.AddRange(other._rows);
        Version++;
    }

    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)_rows.Count);
        foreach (var r in _rows) { w.Write((byte)r.Id); w.Write(r.Count); }
        w.Flush();
        return ms.ToArray();
    }

    public static Inventory? Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            var inv = new Inventory();
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                var id = (ItemId)r.ReadByte();
                int count = r.ReadInt32();
                if (ItemCatalog.Exists(id) && count > 0) inv._rows.Add(new ItemStack(id, count));
            }
            return inv;
        }
        catch (EndOfStreamException) { return null; }
    }

    /// <summary>What every new player starts with.</summary>
    public static Inventory Starter()
    {
        var inv = new Inventory();
        inv.EnsureStarterTools();
        return inv;
    }

    /// <summary>
    /// Makes sure there's an axe, a shovel and a pickaxe (simple or Fero).
    /// Also run on players from older saves, made before a tool existed.
    /// </summary>
    public void EnsureStarterTools()
    {
        foreach (var (simple, kind) in new[] { (ItemId.SimpleAxe, ToolKind.Axe), (ItemId.SimpleShovel, ToolKind.Shovel), (ItemId.SimplePickaxe, ToolKind.Pickaxe) })
        {
            bool has = false;
            foreach (var r in _rows) if (ItemCatalog.ToolOf(r.Id) == kind) has = true;
            if (!has) Add(simple);
        }
    }
}
