using System.Collections.Generic;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Items;

/// <summary>Every kind of item. Values are saved and sent over the network: only append.</summary>
public enum ItemId : byte
{
    None = 0,
    SimpleAxe = 1,
    OakLog = 2,
    OakAcorn = 3,
    OakBeam = 4,
    SimpleShovel = 5,
    SimplePickaxe = 6,
    DirtBlock = 7,
    GrassBlock = 8,
    Gravel = 9,
    StoneBlock = 10,
    Incendium = 11,
    Fero = 12,
    OakPlanks = 13,
    Stick = 14,
    Torch = 15,
    FeroAxe = 16,
    FeroShovel = 17,
    FeroPickaxe = 18,
    OakWall = 19,
    Rock = 20,
    RawSpam = 21,
    OakPlatform = 22,
    OakDoor = 23,
    Fiber = 24,
    OakFence = 25,
    OakPost = 26,
    LushGrassBlock = 27,
    OakFenceGate = 28,
    OakFloor = 29,
    WoodWindowFrame = 30,
    OakStairs = 31,
    OakWallStairs = 32,
    DoomCore = 33,
    SimpleCot = 34,
    Workbench = 35,
    StonePillar = 36,
    StoneBrick = 37,
    StonePlatform = 38,
    StoneFloor = 39,
    StoneWall = 40,
    StoneStairs = 41,
    MasonrySlab = 42,
    StoneKiln = 43,
    Charcoal = 44,
    FeroIngot = 45,
    CookedSpam = 46,
    GrubRoot = 47,
    GrilledGrubRoot = 48,
    GrubRootSeeds = 49,
}

/// <summary>Inventory filter groups.</summary>
public enum ItemCategory : byte { Tool, Material, Seed, Furniture }

/// <summary>
/// Broad kinds an item belongs to, on top of its category. An item can have
/// several. Placeable: it can be put down in the world (a block, or a seed in the ground).
/// Consumable: using it eats or drinks it, and it is gone.
/// </summary>
[System.Flags]
public enum ItemSupertype : byte { None = 0, Placeable = 1, Consumable = 2 }

/// <summary>What a tool works on: an axe on trees and wooden blocks, a shovel on soil, a pickaxe on rock.</summary>
public enum ToolKind : byte { None = 0, Axe, Shovel, Pickaxe }

/// <param name="Places">The block this item puts down when used on a hex, or None.</param>
/// <param name="Fills">The kind of ground this item puts back on top of the ground, or Sky for none.</param>
/// <param name="Tool">What kind of tool it is, if any.</param>
/// <param name="Speed">How fast a tool works: 1.2 swings 20% more often than 1.</param>
/// <param name="Damage">Health a swing of it takes off a creature; 0 for something that is no weapon.</param>
/// <param name="Heals">Health you get back by consuming one.</param>
public sealed record ItemDef(ItemId Id, string Name, ItemCategory Category, string Description, BlockKind Places = BlockKind.None,
    ItemSupertype Supertypes = ItemSupertype.None, TileKind Fills = TileKind.Sky, ToolKind Tool = ToolKind.None, float Speed = 1f,
    int Damage = 0, int Heals = 0)
{
    public bool IsPlaceable => (Supertypes & ItemSupertype.Placeable) != 0;
    public bool IsConsumable => (Supertypes & ItemSupertype.Consumable) != 0;
}

/// <summary>The item catalogue. Add new items here.</summary>
public static class ItemCatalog
{
    /// <summary>How much faster Fero tools work than simple ones.</summary>
    public const float FeroSpeed = 1.2f;
    /// <summary>A Worn Hatchet's hit: a Spork (50 health) goes down in 5. A Fero Hatchet hits 20% harder.</summary>
    public const int HatchetDamage = 10, FeroHatchetDamage = 12;
    /// <summary>A pickaxe's hit: the only thing that hurts a Doom Dropper (40 health, down in 5). A Fero Pickaxe hits 25% harder.</summary>
    public const int PickaxeDamage = 8, FeroPickaxeDamage = 10;

    const ItemSupertype P = ItemSupertype.Placeable;
    const ItemCategory Tool = ItemCategory.Tool, Material = ItemCategory.Material;

    static readonly Dictionary<ItemId, ItemDef> Defs = Build(
        new(ItemId.SimpleAxe, "Worn Hatchet", Tool, "Chops down trees, and takes placed wood back. Swing it at a creature to fight.", Tool: ToolKind.Axe, Damage: HatchetDamage),
        new(ItemId.SimpleShovel, "Simple Shovel", Tool, "Digs up grass, dirt and gravel.", Tool: ToolKind.Shovel),
        new(ItemId.SimplePickaxe, "Simple Pickaxe", Tool, "Breaks stone, and the ore in it. The only thing that cracks a Doom Dropper.", Tool: ToolKind.Pickaxe, Damage: PickaxeDamage),
        new(ItemId.FeroAxe, "Fero Hatchet", Tool, "A hatchet with a Fero head. Chops 20% faster and hits 20% harder.", Tool: ToolKind.Axe, Speed: FeroSpeed, Damage: FeroHatchetDamage),
        new(ItemId.FeroShovel, "Fero Shovel", Tool, "A shovel with a Fero blade. Digs 20% faster.", Tool: ToolKind.Shovel, Speed: FeroSpeed),
        new(ItemId.FeroPickaxe, "Fero Pickaxe", Tool, "A pickaxe with a Fero head. Breaks stone 20% faster and hits 25% harder.", Tool: ToolKind.Pickaxe, Speed: FeroSpeed, Damage: FeroPickaxeDamage),
        new(ItemId.OakLog, "Oak Log", Material, "Sturdy wood from an oak. Place it as a block to build up.", BlockKind.OakLog, P),
        new(ItemId.OakBeam, "Oak Beam", Material, "A log cut square, with smooth planed faces. Place it as a block to build with.", BlockKind.OakBeam, P),
        new(ItemId.OakPlanks, "Oak Planks", Material, "Boards sawn from an oak beam."),
        new(ItemId.OakWall, "Oak Wall", Material, "A plank wall. Pick a tile, then a second one in line with it, to run a wall between them.", Supertypes: P),
        new(ItemId.OakPlatform, "Oak Platform", Material, "A flat floor of planks, a hex wide. Lay it on top of a block, or out over empty space from the top or side of something that holds it up.", BlockKind.OakPlatform, P),
        new(ItemId.OakDoor, "Oak Door", Material, "A plank door two blocks tall. Pick a tile, then the one next to it in line, to hang it like a wall. Press E on it to open or close it.", Supertypes: P),
        new(ItemId.OakFence, "Oak Fence", Material, "A low rail fence. Pick a tile, then a second one in line with it, to run a fence between them, like a wall.", Supertypes: P),
        new(ItemId.OakFenceGate, "Oak Fence Gate", Material, "A gate for a fence, one block high, in two halves that part in the middle. Hang it like a door; press E on it to open or close it.", Supertypes: P),
        new(ItemId.OakFloor, "Oak Floor", Material, "Floorboards. Click a part of a tile to board it, or hold and drag out an area. Its edges line up with walls.", Supertypes: P),
        new(ItemId.WoodWindowFrame, "Wood Window Frame", Material, "An empty four-pane window frame of sticks bound with fiber. Run it like a wall, in line with walls. Light comes through; you don't.", Supertypes: P),
        new(ItemId.OakStairs, "Oak Stair Block", Material, "A solid flight of stairs that fills a tile and climbs one block. Press R to turn it before you put it down. Walk up and down it without jumping. It needs a tile of its own, clear of walls.", BlockKind.OakStairs0, P),
        new(ItemId.OakWallStairs, "Oak Wall Stairs", Material, "Plank steps built into the side of any wall, window frame or fence, with a brace along their outer edge. Point at a wall, press R to turn them, click to build. They climb one block along the wall.", Supertypes: P),
        new(ItemId.SimpleCot, "Simple Cot", ItemCategory.Furniture, "A low cot of sticks lashed together, with fiber woven across it. Press R to turn it before you put it down on a floor. Press E on it to sleep until dawn.", BlockKind.SimpleCot0, P),
        new(ItemId.Workbench, "Workbench", ItemCategory.Furniture, "A sturdy plank table with some simple hand tools on it: a crafting station. Recipes that need fiber can only be made near one. Press R to turn it before you put it down; press E on it to craft.", BlockKind.Workbench0, P),
        new(ItemId.MasonrySlab, "Masonry Slab", ItemCategory.Furniture, "A slab of stone topped with planks, with chisels and a saw laid on it: a crafting station for cutting stone. Press R to turn it before you put it down; press E on it to craft.", BlockKind.MasonrySlab0, P),
        new(ItemId.StoneKiln, "Stone Kiln", ItemCategory.Furniture, "A six-sided brick furnace, open at the top: a crafting station for cooking and smelting. Feed it Charcoal or Incendium; each craft in it burns some. Press E on it to craft and to fuel it.", BlockKind.StoneKiln, P),
        new(ItemId.StonePillar, "Stone Pillar", Material, "A smooth column of cut stone. Place it as a block to build with; a pickaxe takes it back.", BlockKind.StonePillar, P),
        new(ItemId.StoneBrick, "Stone Brick", Material, "A small block of dressed stone, for building."),
        new(ItemId.StonePlatform, "Stone Platform", Material, "A flat floor of stone slabs, a hex wide. Lay it like an Oak Platform; a pickaxe takes it back.", BlockKind.StonePlatform, P),
        new(ItemId.StoneFloor, "Stone Floor", Material, "Flagstones. Lay them like Oak Floor: click a part of a tile, or hold and drag out an area. A pickaxe takes them up.", Supertypes: P),
        new(ItemId.StoneWall, "Stone Wall", Material, "A brick wall. Pick a tile, then a second one in line with it, to run a wall between them. A pickaxe takes it down.", Supertypes: P),
        new(ItemId.StoneStairs, "Stone Stair Block", Material, "A solid flight of stone stairs that fills a tile and climbs one block. Press R to turn it before you put it down. It needs a tile of its own, clear of walls.", BlockKind.StoneStairs0, P),
        new(ItemId.Charcoal, "Charcoal", Material, "Wood burned black in a kiln. Fuel for a Stone Kiln: one piece lasts 5 crafts."),
        new(ItemId.FeroIngot, "Fero Ingot", Material, "A bar of Fero smelted in a kiln. Makes Fero tools."),
        new(ItemId.CookedSpam, "Cooked Spam", Material, "A slab of Spork meat cooked in a kiln. Eat it to get 10 health back.", Supertypes: ItemSupertype.Consumable, Heals: 10),
        new(ItemId.OakPost, "Oak Post", Material, "A slim post of sticks bound with fiber. Place it like a log; it takes up less room.", BlockKind.OakPost, P),
        new(ItemId.Fiber, "Fiber", Material, "Tough strands from tall grass. Binds tools and fences together."),
        new(ItemId.Stick, "Stick", Material, "A straight bit of branch. Handy for handles and torches."),
        new(ItemId.Torch, "Torch", Material, "Burns with Incendium. Place it to light the dark.", BlockKind.Torch, P),
        new(ItemId.GrassBlock, "Grass Block", Material, "A sod of earth with grass on top. Put it back on the ground.", Supertypes: P, Fills: TileKind.Grass),
        new(ItemId.LushGrassBlock, "Lush Grass", Material, "A sod of rich, dark grass. Put it back on the ground and tall grass grows on it again and again.", Supertypes: P, Fills: TileKind.GrassDark),
        new(ItemId.DirtBlock, "Dirt Block", Material, "A block of earth. Put it back on the ground.", Supertypes: P, Fills: TileKind.Dirt),
        new(ItemId.Gravel, "Gravel", Material, "Loose stones. Put it back on the ground.", Supertypes: P, Fills: TileKind.Gravel),
        new(ItemId.StoneBlock, "Stone Block", Material, "A block of solid stone. Put it back on the ground.", Supertypes: P, Fills: TileKind.Stone),
        new(ItemId.Rock, "Rock", Material, "A loose stone. Good for simple tools; set it down anywhere flat.", BlockKind.Rock, P),
        new(ItemId.Incendium, "Incendium", Material, "A chunk of fiery orange ore. It glows in the dark. Fuel for a Stone Kiln: one piece lasts 10 crafts."),
        new(ItemId.Fero, "Fero", Material, "A chunk of rusty iron ore. Smelt it in a kiln into a Fero Ingot."),
        new(ItemId.DoomCore, "Doom Core", Material, "A green crystal from the heart of a Doom Dropper. It glows, and hums a little. No use for it yet."),
        new(ItemId.RawSpam, "Raw Spam", Material, "A pink slab of Spork meat. Eat it to get 5 health back.", Supertypes: ItemSupertype.Consumable, Heals: 5),
        new(ItemId.GrubRoot, "Grub Root", Material, "A fat white root, curled like a larva, with a leafy green top where its head should be. Eat it to get 2 health back. Sporks love them: hold one and they follow you, and click a Spork with it to feed it.", Supertypes: ItemSupertype.Consumable, Heals: 2),
        new(ItemId.GrilledGrubRoot, "Grilled Grub Root", Material, "A Grub Root grilled brown in a kiln. Eat it to get 5 health back.", Supertypes: ItemSupertype.Consumable, Heals: 5),
        new(ItemId.GrubRootSeeds, "Grub Root Seeds", ItemCategory.Seed, "Plant on a dirt block. Grows into a Grub Root in a day.", Supertypes: P),
        new(ItemId.OakAcorn, "Oak Acorn", ItemCategory.Seed, "Plant on grass. Grows into an oak in a day.", Supertypes: P));

    static Dictionary<ItemId, ItemDef> Build(params ItemDef[] defs)
    {
        var d = new Dictionary<ItemId, ItemDef>();
        foreach (var def in defs) d[def.Id] = def;
        return d;
    }

    public static ItemDef Get(ItemId id) => Defs[id];

    /// <summary>The tool kind of an item (None for anything that isn't a tool, or isn't an item).</summary>
    public static ToolKind ToolOf(ItemId id) => Defs.TryGetValue(id, out var d) ? d.Tool : ToolKind.None;

    /// <summary>The item you get back when a block is taken off.</summary>
    public static ItemId ItemFor(BlockKind block) => BlockCatalog.Find(block)?.Item ?? ItemId.None;

    /// <summary>The block you get when a cell of ground is dug out. Ore gives stone (the chunks come on top).</summary>
    public static ItemId ItemFor(TileKind ground) => ground switch
    {
        TileKind.Grass or TileKind.Flowers => ItemId.GrassBlock,
        TileKind.GrassDark => ItemId.LushGrassBlock,
        TileKind.Dirt => ItemId.DirtBlock,
        TileKind.Gravel => ItemId.Gravel,
        TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre => ItemId.StoneBlock,
        _ => ItemId.None,
    };

    /// <summary>The ore chunks a cell of ground gives on top of its block, or None.</summary>
    public static ItemId OreIn(TileKind ground) => ground switch
    {
        TileKind.IncendiumOre => ItemId.Incendium, TileKind.FeroOre => ItemId.Fero, _ => ItemId.None,
    };

    public static bool Exists(ItemId id) => Defs.ContainsKey(id);
    public static IEnumerable<ItemDef> All => Defs.Values;
}
