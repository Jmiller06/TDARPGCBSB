using System.Collections.Generic;

namespace Drift.Core.Items;

/// <summary>Every kind of item. Values are sent over the network: only append.</summary>
public enum ItemId : byte
{
    None = 0,
    SimpleAxe = 1,
    OakLog = 2,
    OakAcorn = 3,
}

/// <summary>Inventory filter groups.</summary>
public enum ItemCategory : byte { Tool, Material, Seed }

public sealed record ItemDef(ItemId Id, string Name, ItemCategory Category, string Description);

/// <summary>The item catalogue. Add new items here.</summary>
public static class ItemCatalog
{
    static readonly Dictionary<ItemId, ItemDef> Defs = new()
    {
        [ItemId.SimpleAxe] = new(ItemId.SimpleAxe, "Simple Axe", ItemCategory.Tool, "Chops down trees."),
        [ItemId.OakLog] = new(ItemId.OakLog, "Oak Log", ItemCategory.Material, "Sturdy wood from an oak."),
        [ItemId.OakAcorn] = new(ItemId.OakAcorn, "Oak Acorn", ItemCategory.Seed, "Plant on grass. Grows into an oak in a day."),
    };

    public static ItemDef Get(ItemId id) => Defs[id];
    public static bool Exists(ItemId id) => Defs.ContainsKey(id);
    public static IEnumerable<ItemDef> All => Defs.Values;
}
