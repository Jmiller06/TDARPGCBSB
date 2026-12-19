using System;

namespace Driftlanders.Core.Items;

/// <summary>
/// The places on a player that equipment goes (Miller, 0.3.3): one slot each, and two for rings. Values are saved
/// and sent over the network: only append. Belt, Main Hand and Off Hand came in 0.4.1 (Miller).
/// </summary>
public enum EquipSlot : byte { Head = 0, Body = 1, Legs = 2, Feet = 3, Back = 4, Hands = 5, Ring1 = 6, Ring2 = 7, Neck = 8, Belt = 9, MainHand = 10, OffHand = 11 }

/// <summary>Where on the body a wearable item goes. A ring fits either ring slot; everything else has a slot of its own.</summary>
/// <summary>How heavy a piece of armour is (Miller, 0.4.1). All armour so far is light; medium and heavy come later and need talents to wear without penalty.</summary>
public enum ArmorClass : byte { Light, Medium, Heavy }

public enum WearSpot : byte { Head, Body, Legs, Feet, Back, Hands, Ring, Neck, Belt, Held }   // Held: the two hand slots, which no wearable goes in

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

    /// <summary>Its weight class (0.4.1): everything made so far is light.</summary>
    public ArmorClass Weight { get; init; } = ArmorClass.Light;

    /// <summary>Listed with the tools: the inventory has no room for another tab.</summary>
    public override ItemCategory Category => ItemCategory.Tool;

    public bool Fits(EquipSlot slot) => Equipment.SpotOf(slot) == Spot;
}

/// <summary>What a player wears: an item, or None, in each <see cref="EquipSlot"/>.</summary>
public sealed class Equipment
{
    public const int Slots = 12;
    readonly ItemId[] _worn = new ItemId[Slots];

    public ItemId this[EquipSlot slot] => (int)slot < Slots ? _worn[(int)slot] : ItemId.None;

    public bool Any => Array.Exists(_worn, w => w != ItemId.None);

    /// <summary>Clears a hand that holds this item (its last one is gone from the inventory).</summary>
    internal bool LetGo(ItemId item)
    {
        bool any = false;
        foreach (var hand in new[] { EquipSlot.MainHand, EquipSlot.OffHand })
            if (_worn[(int)hand] == item) { _worn[(int)hand] = ItemId.None; any = true; }
        return any;
    }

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
        EquipSlot.Neck => WearSpot.Neck, EquipSlot.Belt => WearSpot.Belt,
        EquipSlot.MainHand or EquipSlot.OffHand => WearSpot.Held, _ => WearSpot.Ring,
    };

    public static string NameOf(EquipSlot slot) => slot switch
    {
        EquipSlot.Ring1 or EquipSlot.Ring2 => "Ring", EquipSlot.MainHand => "Main", EquipSlot.OffHand => "Off", _ => slot.ToString(),
    };

    /// <summary>The two hands (0.4.1). What is in them stays in the inventory: the slot only says which item that hand holds.</summary>
    public static bool IsHand(EquipSlot slot) => slot is EquipSlot.MainHand or EquipSlot.OffHand;

    /// <summary>
    /// Does an item go in this slot? Wearables in their own. The main hand takes a weapon (anything that does damage) or
    /// hand equipment such as a torch; the off hand anything placeable, any tool or weapon, or hand equipment (Miller, 0.4.1).
    /// </summary>
    public static bool Fits(ItemId item, EquipSlot slot)
    {
        if (ItemCatalog.Find(item) is not { } def) return false;
        if (def is WearableItem w) return w.Fits(slot);
        return slot switch
        {
            EquipSlot.MainHand => def.Damage > 0 || def.IsHandEquipment,
            EquipSlot.OffHand => def.IsPlaceable || def.Tool != ToolKind.None || def.Damage > 0 || def.IsHandEquipment,
            _ => false,
        };
    }

    /// <summary>Is a lit torch (or any hand equipment that gives light) in either hand (0.4.1)?</summary>
    public bool HandLight => this[EquipSlot.MainHand] == ItemId.Torch || this[EquipSlot.OffHand] == ItemId.Torch;

    /// <summary>
    /// Where an item goes: a wearable in its own slot, or for a ring the first free ring slot (the first one if both are
    /// full); a weapon in the main hand (the off hand if the main is taken); hand equipment and tools in the off hand, or the main hand if the off hand is taken;
    /// anything else that a hand takes in the off hand.
    /// </summary>
    public EquipSlot? SlotFor(ItemId item)
    {
        if (ItemCatalog.Find(item) is { } def && def is not WearableItem)
        {
            if (def.Damage > 0) return this[EquipSlot.MainHand] != ItemId.None && this[EquipSlot.OffHand] == ItemId.None ? EquipSlot.OffHand : EquipSlot.MainHand;
            if (def.IsHandEquipment) return this[EquipSlot.OffHand] != ItemId.None && this[EquipSlot.MainHand] == ItemId.None ? EquipSlot.MainHand : EquipSlot.OffHand;
            return Fits(item, EquipSlot.OffHand) ? EquipSlot.OffHand : null;
        }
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
            if (Fits((ItemId)b[i], (EquipSlot)i)) _worn[i] = (ItemId)b[i];
    }
}
