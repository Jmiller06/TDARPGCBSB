using System.Collections.Generic;
using Drift.Core.World;

namespace Drift.Core.Items;

/// <summary>Every kind of item. Values are sent over the network: only append.</summary>
public enum ItemId : byte
{
    None = 0,
    SimpleAxe = 1,
    OakLog = 2,
    OakAcorn = 3,
    OakBeam = 4,
}

/// <summary>Inventory filter groups.</summary>
public enum ItemCategory : byte { Tool, Material, Seed }

/// <summary>
/// Broad kinds an item belongs to, on top of its category. An item can have
/// several. Placeable: it can be put down in the world (a block, or a seed in the ground).
/// </summary>
[System.Flags]
public enum ItemSupertype : byte { None = 0, Placeable = 1 }

/// <param name="Places">The block this item puts down when used on a hex, or None.</param>
public sealed record ItemDef(ItemId Id, string Name, ItemCategory Category, string Description, BlockKind Places = BlockKind.None,
    ItemSupertype Supertypes = ItemSupertype.None)
{
    public bool IsPlaceable => (Supertypes & ItemSupertype.Placeable) != 0;
}

/// <summary>The item catalogue. Add new items here.</summary>
public static class ItemCatalog
{
    static readonly Dictionary<ItemId, ItemDef> Defs = new()
    {
        [ItemId.SimpleAxe] = new(ItemId.SimpleAxe, "Simple Axe", ItemCategory.Tool, "Chops down trees, and takes placed logs back."),
        [ItemId.OakLog] = new(ItemId.OakLog, "Oak Log", ItemCategory.Material, "Sturdy wood from an oak. Place it as a block to build up.", BlockKind.OakLog, ItemSupertype.Placeable),
        [ItemId.OakBeam] = new(ItemId.OakBeam, "Oak Beam", ItemCategory.Material, "A log cut square, with smooth planed faces. Place it as a block to build with.", BlockKind.OakBeam, ItemSupertype.Placeable),
        [ItemId.OakAcorn] = new(ItemId.OakAcorn, "Oak Acorn", ItemCategory.Seed, "Plant on grass. Grows into an oak in a day.", Supertypes: ItemSupertype.Placeable),
    };

    public static ItemDef Get(ItemId id) => Defs[id];

    /// <summary>The item you get back when a block is taken off.</summary>
    public static ItemId ItemFor(BlockKind block) => block switch { BlockKind.OakLog => ItemId.OakLog, BlockKind.OakBeam => ItemId.OakBeam, _ => ItemId.None };
    public static bool Exists(ItemId id) => Defs.ContainsKey(id);
    public static IEnumerable<ItemDef> All => Defs.Values;
}
