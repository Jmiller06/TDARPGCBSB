using System;

namespace Driftlanders.Core.Items;

/// <summary>
/// The places on a player that equipment goes (Miller, 0.3.3): one slot each, and two for rings. Values are saved
/// and sent over the network: only append.
/// </summary>
public enum EquipSlot : byte { Head = 0, Body = 1, Legs = 2, Feet = 3, Back = 4, Hands = 5, Ring1 = 6, Ring2 = 7, Neck = 8 }

/// <summary>Where on the body a wearable item goes. A ring fits either ring slot; everything else has a slot of its own.</summary>
public enum WearSpot : byte { Head, Body, Legs, Feet, Back, Hands, Ring, Neck }

/// <summary>Something worn in an equipment slot: a cloak, a hat, boots, a ring. Hold it and click to put it on, or drag it to the Character panel.</summary>
public sealed class WearableItem : Item
{
    public WearableItem(ItemId id, string name, string description, WearSpot spot) : base(id, name, description) => Spot = spot;

    /// <summary>Where it is worn.</summary>
    public WearSpot Spot { get; }

    /// <summary>Health taken off every blow that lands on the wearer (Miller, 0.3.3: the Grablin Fur Cloak takes 1).</summary>
    public int Armor { get; init; }

    /// <summary>Extra walking speed as a share of the usual (Miller, 0.3.3: Survivor Boots give 0.05, +5%).</summary>
    public float SpeedBonus { get; init; }

    /// <summary>Listed with the tools: the inventory has no room for another tab.</summary>
    public override ItemCategory Category => ItemCategory.Tool;

    public bool Fits(EquipSlot slot) => Equipment.SpotOf(slot) == Spot;
}

/// <summary>What a player wears: an item, or None, in each <see cref="EquipSlot"/>.</summary>
public sealed class Equipment
{
    public const int Slots = 9;
    readonly ItemId[] _worn = new ItemId[Slots];

    public ItemId this[EquipSlot slot] => (int)slot < Slots ? _worn[(int)slot] : ItemId.None;

    public bool Any => Array.Exists(_worn, w => w != ItemId.None);

    /// <summary>Health taken off each blow by everything worn.</summary>
    /// <summary>What everything worn multiplies walking speed by: 1 plus every item's bonus.</summary>
    public float SpeedFactor
    {
        get
        {
            float f = 1f;
            foreach (var id in _worn) if (ItemCatalog.Find(id) is WearableItem w) f += w.SpeedBonus;
            return f;
        }
    }

    public int Armor
    {
        get
        {
            int armor = 0;
            foreach (var id in _worn) if (ItemCatalog.Find(id) is WearableItem w) armor += w.Armor;
            return armor;
        }
    }

    public static WearSpot SpotOf(EquipSlot slot) => slot switch
    {
        EquipSlot.Head => WearSpot.Head, EquipSlot.Body => WearSpot.Body, EquipSlot.Legs => WearSpot.Legs,
        EquipSlot.Feet => WearSpot.Feet, EquipSlot.Back => WearSpot.Back, EquipSlot.Hands => WearSpot.Hands,
        EquipSlot.Neck => WearSpot.Neck, _ => WearSpot.Ring,
    };

    public static string NameOf(EquipSlot slot) => slot switch
    {
        EquipSlot.Ring1 or EquipSlot.Ring2 => "Ring", _ => slot.ToString(),
    };

    /// <summary>Where a wearable goes: its own slot, or for a ring the first free ring slot (the first one if both are full).</summary>
    public EquipSlot? SlotFor(ItemId item)
    {
        if (ItemCatalog.Find(item) is not WearableItem w) return null;
        if (w.Spot == WearSpot.Ring) return this[EquipSlot.Ring1] == ItemId.None || this[EquipSlot.Ring2] != ItemId.None ? EquipSlot.Ring1 : EquipSlot.Ring2;
        for (var s = EquipSlot.Head; (int)s < Slots; s++) if (w.Fits(s)) return s;
        return null;
    }

    internal void Set(EquipSlot slot, ItemId item) => _worn[(int)slot] = item;

    public void CopyFrom(Equipment other) => Array.Copy(other._worn, _worn, Slots);

    public void Clear() => Array.Clear(_worn);

    /// <summary>The slots as bytes, one per slot.</summary>
    public byte[] ToBytes()
    {
        var b = new byte[Slots];
        for (int i = 0; i < Slots; i++) b[i] = (byte)_worn[i];
        return b;
    }

    /// <summary>Fills the slots from bytes; anything this version doesn't know, or that doesn't fit its slot, is left out.</summary>
    public void FromBytes(ReadOnlySpan<byte> b)
    {
        Clear();
        for (int i = 0; i < Math.Min(Slots, b.Length); i++)
            if (ItemCatalog.Find((ItemId)b[i]) is WearableItem w && w.Fits((EquipSlot)i)) _worn[i] = w.Id;
    }
}
