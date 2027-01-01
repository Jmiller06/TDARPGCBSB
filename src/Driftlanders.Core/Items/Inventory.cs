using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Quests;

namespace Driftlanders.Core.Items;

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

    /// <summary>What is worn (0.3.3). A worn item is out of the rows: putting it on takes one from them, taking it off puts it back.</summary>
    public Equipment Worn { get; } = new();

    /// <summary>Their quests (0.5.2). Kept with the items because it goes everywhere they go: into saves, to the player, between the host's worlds.</summary>
    public QuestLog Quests { get; } = new();

    /// <summary>Goes up on every change, so views know when to refresh.</summary>
    public int Version { get; private set; }

    /// <summary>Host: the quests changed.</summary>
    public void QuestsChanged() => Version++;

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
            if (_rows[i].Count == count) { _rows.RemoveAt(i); Worn.LetGo(id); }   // the last one: a hand holding it is empty now
            else _rows[i] = _rows[i] with { Count = _rows[i].Count - count };
            Version++;
            return true;
        }
        return false;
    }

    /// <summary>Puts one of an item on in a slot it fits, taking it from the rows; whatever was there goes back into them.</summary>
    /// <returns>False (and no change) if it isn't held or doesn't go in that slot.</returns>
    public bool Equip(EquipSlot slot, ItemId item)
    {
        if ((int)slot >= Equipment.Slots || !Equipment.Fits(item, slot) || !Has(item)) return false;
        if (Worn[slot] == item) return true;
        if (Equipment.IsHand(slot))
        {
            // A hand only points at the item (0.4.1): it stays in the rows, used from there.
            Worn.Set(slot, item);
            Version++;
            return true;
        }
        Remove(item);
        if (Worn[slot] != ItemId.None) Add(Worn[slot]);
        Worn.Set(slot, item);
        Version++;
        return true;
    }

    /// <summary>Takes off what is worn in a slot, back into the rows.</summary>
    public bool Unequip(EquipSlot slot)
    {
        if ((int)slot >= Equipment.Slots || Worn[slot] == ItemId.None) return false;
        var item = Worn[slot];
        Worn.Set(slot, ItemId.None);
        if (Equipment.IsHand(slot)) { Version++; return true; }   // it never left the rows
        Add(item);
        return true;
    }

    /// <summary>Replaces the contents with what the host says we have.</summary>
    public void CopyFrom(Inventory other)
    {
        _rows.Clear();
        _rows.AddRange(other._rows);
        Worn.CopyFrom(other.Worn);
        Quests.CopyFrom(other.Quests);
        Version++;
    }

    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)_rows.Count);
        foreach (var r in _rows) { w.Write((byte)r.Id); w.Write(r.Count); }
        // What is worn (0.3.3) follows, only when something is: so saves with nothing worn keep their old bytes.
        if (Worn.Any || Quests.Any) { w.Write((byte)Equipment.Slots); w.Write(Worn.ToBytes()); }
        // Then the quests (0.5.2), only when there are any.
        if (Quests.Any) { var q = Quests.Encode(); w.Write(q.Length); w.Write(q); }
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
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                int slots = r.ReadByte();
                inv.Worn.FromBytes(r.ReadBytes(slots));
                if (r.BaseStream.Position < r.BaseStream.Length && r.ReadInt32() is > 0 and < 1_000_000 and var len) inv.Quests.Decode(r.ReadBytes(len));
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
    /// Makes sure there's a Drifter's Hatchet: the one tool everyone starts with. The rest are made from sticks and rocks.
    /// Also run on players as they come back from a save: until 0.5.2 a Sky Ferium one used the hatchet up, and whoever
    /// made one gets their hatchet again (Miller).
    /// </summary>
    public void EnsureStarterTools()
    {
        if (!Has(ItemId.DriftersHatchet)) Add(ItemId.DriftersHatchet);
    }
}
