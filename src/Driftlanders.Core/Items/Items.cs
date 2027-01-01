using System.Linq;
using System.Collections.Generic;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Items;

/// <summary>Every kind of item. Values are saved and sent over the network: only append.</summary>
public enum ItemId : byte
{
    None = 0,
    /// <summary>Drifter's Hatchet (Miller, 0.5.2; was the Worn Hatchet): what every Drifter starts with. Nothing is made from it.</summary>
    DriftersHatchet = 1,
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
    OakRailStairs = 50,
    StoneRailStairs = 51,
    StoneHoe = 52,
    FeroHoe = 53,
    GrablinFur = 54,
    GrablinFurCloak = 55,
    SporkLeather = 56,
    LeatherTunic = 57,
    LeatherTrousers = 58,
    GrablinFurHat = 59,
    SurvivorBoots = 60,
    // Marble (Miller, 0.3.3): found in Rocky islands, cut like stone.
    MarbleBlock = 61,
    MarblePillar = 62,
    MarbleBrick = 63,
    MarblePlatform = 64,
    MarbleFloor = 65,
    MarbleWall = 66,
    MarbleStairs = 67,
    MarbleRailStairs = 68,
    // Spork Droppings and Fertilizer (Miller, 0.3.3).
    SporkDroppings = 69,
    Fertilizer = 70,
    // Aetherite (Miller, 0.4.2).
    Aetherite = 71,
    AetheritePillar = 72,
    // Cosmium (Miller, 0.4.2).
    CosmiumPlatform = 73, CosmiumFloor = 74,
    AetheriumBrazier = 75,
    /// <summary>Floor A (Miller, 0.4.2): the same floors cut in triangles on the tile's edges. The older floor items are Floor B.</summary>
    OakFloorA = 76, StoneFloorA = 77, MarbleFloorA = 78, CosmiumFloorA = 79,
    AetherCrystal = 80,
    /// <summary>Blood Quartz (Miller, 0.4.4): an uncommon gemstone out of Fero Nodes.</summary>
    BloodQuartz = 81,
    /// <summary>Stone Hermit meat, raw and cooked (Miller, 0.4.4).</summary>
    RawHermitMeat = 82, CookedHermitMeat = 83,
    /// <summary>Rope Ladder (Miller, 0.4.4).</summary>
    RopeLadder = 84,
    /// <summary>Maple (Miller, 0.4.4): the Woodlands' tree. Its log, the beam cut from it, and the seed it grows from.</summary>
    MapleLog = 85, MapleBeam = 86, MapleSeed = 87,
    /// <summary>Pine (Miller, 0.4.4): its log, the beam cut from it, and the Pinecone it grows from.</summary>
    PineLog = 88, PineBeam = 89, Pinecone = 90,
    /// <summary>Maple building pieces (Miller, 0.4.4): every oak one again but the post (one Wooden Post serves all woods).</summary>
    MaplePlanks = 91, MapleWall = 92, MaplePlatform = 93, MapleDoor = 94, MapleFence = 95, MapleFenceGate = 96, MapleFloor = 97, MapleFloorA = 98, MapleStairs = 99, MapleWallStairs = 100, MapleRailStairs = 101,
    /// <summary>Pine building pieces (Miller, 0.4.4): every oak one again but the post (one Wooden Post serves all woods).</summary>
    PinePlanks = 102, PineWall = 103, PinePlatform = 104, PineDoor = 105, PineFence = 106, PineFenceGate = 107, PineFloor = 108, PineFloorA = 109, PineStairs = 110, PineWallStairs = 111, PineRailStairs = 112,
    /// <summary>
    /// Oathstone (Miller, 0.5.1): the dark aetheric stone of the Taurians, veined with glowing amber, to build dungeons of.
    /// Four finishes (polished, squared bricks, hex bricks, cobbled), each a core block, wall, platform, floors and stair block.
    /// </summary>
    OathPolishedBlock = 113, OathPolishedWall = 114, OathPolishedPlatform = 115, OathPolishedFloor = 116, OathPolishedFloorA = 117, OathPolishedStairs = 118,
    OathBrickBlock = 119, OathBrickWall = 120, OathBrickPlatform = 121, OathBrickFloor = 122, OathBrickFloorA = 123, OathBrickStairs = 124,
    OathHexBlock = 125, OathHexWall = 126, OathHexPlatform = 127, OathHexFloor = 128, OathHexFloorA = 129, OathHexStairs = 130,
    OathCobbleBlock = 131, OathCobbleWall = 132, OathCobblePlatform = 133, OathCobbleFloor = 134, OathCobbleFloorA = 135, OathCobbleStairs = 136,
    /// <summary>Oathstone as ground (Miller, 0.5.1): a full terrain block of each finish.</summary>
    OathPolishedGround = 137, OathBrickGround = 138, OathHexGround = 139, OathCobbleGround = 140,
    /// <summary>Basalt (Miller, 0.5.1): a stone type like marble, dark, with every stone piece cut from it.</summary>
    BasaltBlock = 141, BasaltPillar = 142, BasaltBrick = 143, BasaltPlatform = 144, BasaltFloor = 145, BasaltFloorA = 146, BasaltWall = 147, BasaltStairs = 148, BasaltRailStairs = 149,
    /// <summary>
    /// Fero from under the ground and the Ferium smelted from it (Miller, 0.5.1). <see cref="Fero"/> (12) and
    /// <see cref="FeroIngot"/> (45) are now Sky Fero, out of the meteorite nodes on the surface, and Sky Ferium: the
    /// numbers stay with what players already hold, which made the tools that are now Sky Ferium tools.
    /// </summary>
    DeepFero = 150, Ferium = 151,
    /// <summary>Simple Axe (Miller, 0.5.2): made like the other simple tools, and what the Sky Ferium Axe is made from.</summary>
    SimpleAxe = 152,
}

/// <summary>
/// A class of material (0.3.3): items of one class stand in for each other in recipes that ask for the class.
/// Values are saved nowhere yet, but keep them append-only like the rest.
/// </summary>
public enum MaterialClass : byte { None = 0, LowQualityLeather = 1, WoodPlanks = 2, WoodLog = 3, WoodBeam = 4 }   // 2 to 4 (Miller, 0.4.4): planks, logs and beams of any tree

/// <summary>Inventory filter groups.</summary>
public enum ItemCategory : byte { Tool, Material, Seed, Furniture }

/// <summary>What a tool works on: an axe on trees and wooden blocks, a shovel on soil, a pickaxe on rock.</summary>
public enum ToolKind : byte { None = 0, Axe, Shovel, Pickaxe, Hoe }

/// <summary>
/// The item catalogue: one <see cref="Item"/> object for each kind of item, made from the class of its family
/// (see ItemTypes.cs). Add new items here.
/// </summary>
public static class ItemCatalog
{
    /// <summary>How much faster Fero tools work than simple ones.</summary>
    public const float FeroSpeed = 1.2f;
    /// <summary>A Drifter's Hatchet's or Simple Axe's hit: a Spork (50 health) goes down in 5. A Sky Ferium Axe hits 20% harder.</summary>
    public const int HatchetDamage = 10, FeroHatchetDamage = 12;
    /// <summary>A pickaxe's hit: the only thing that hurts a Doom Dropper (40 health, down in 5). A Fero Pickaxe hits 25% harder.</summary>
    public const int PickaxeDamage = 8, FeroPickaxeDamage = 10;
    /// <summary>Seconds between one tilling and the next with a Stone Hoe (Miller, 0.3.1); a Fero Hoe waits 20% less.</summary>
    public const float HoeCooldown = 1.5f;

    static readonly Catalog<ItemId, Item> Defs = new(d => d.Id, Join(new Item[]
        {
        new AxeItem(ItemId.DriftersHatchet, "Drifter's Hatchet", "The hatchet you came to the Drift with. Chops down trees, and takes placed wood back. Swing it at a creature to fight.") { Damage = HatchetDamage },
        new AxeItem(ItemId.SimpleAxe, "Simple Axe", "A stone blade lashed to a stick with plant fibre. Chops down trees, and takes placed wood back.") { Damage = HatchetDamage },
        new ShovelItem(ItemId.SimpleShovel, "Simple Spade", "A flat stone lashed to a stick with plant fibre. Digs up grass, dirt and gravel."),
        new PickaxeItem(ItemId.SimplePickaxe, "Simple Pickaxe", "Breaks stone, and the ore in it. The only thing that cracks a Doom Dropper.") { Damage = PickaxeDamage },
        new AxeItem(ItemId.FeroAxe, "Sky Ferium Axe", "A stone axe edged with Sky Ferium. Chops 20% faster and hits 20% harder.") { Speed = FeroSpeed, Damage = FeroHatchetDamage },
        new ShovelItem(ItemId.FeroShovel, "Sky Ferium Spade", "A stone spade edged with Sky Ferium. Digs 20% faster.") { Speed = FeroSpeed },
        new HoeItem(ItemId.StoneHoe, "Stone Hoe", "A stone blade lashed to a stick. Use it on grass or dirt to till it into soil, where Grub Root Seeds will grow.") { Cooldown = HoeCooldown },
        new HoeItem(ItemId.FeroHoe, "Sky Ferium Hoe", "A stone hoe edged with Sky Ferium. Tills 20% faster.") { Cooldown = HoeCooldown * 0.8f },
        new PickaxeItem(ItemId.FeroPickaxe, "Sky Ferium Pickaxe", "A stone pickaxe tipped with Sky Ferium. Breaks stone 20% faster, hits 25% harder, and is the least that will break Fero ore out of the rock.") { Speed = FeroSpeed, Damage = FeroPickaxeDamage, Tier = 1 },
        new CoreBlockItem(ItemId.OakLog, "Oak Log", "Sturdy wood from an oak. Place it as a block to build up.", BlockCatalog.OakLog) { Class = MaterialClass.WoodLog },
        new CoreBlockItem(ItemId.OakBeam, "Oak Beam", "A log cut square, with smooth planed faces. Place it as a block to build with.", BlockCatalog.OakBeam) { Class = MaterialClass.WoodBeam },
        new MaterialItem(ItemId.OakPlanks, "Oak Planks", "Boards sawn from an oak beam.") { Class = MaterialClass.WoodPlanks },
        new RunItem(ItemId.OakWall, "Oak Wall", "A plank wall. Pick a tile, then a second one in line with it, to run a wall between them.", WallKind.OakWall),
        new PlatformItem(ItemId.OakPlatform, "Oak Platform", "A flat floor of planks, a hex wide. Lay it on top of a block, or out over empty space from the top or side of something that holds it up.", BlockCatalog.OakPlatform),
        new DoorItem(ItemId.OakDoor, "Oak Door", "A plank door two blocks tall. Pick a tile, then the one next to it in line, to hang it like a wall. Press E on it to open or close it.", DoorKind.OakDoor),
        new RunItem(ItemId.OakFence, "Oak Fence", "A low rail fence. Pick a tile, then a second one in line with it, to run a fence between them, like a wall.", WallKind.OakFence),
        new DoorItem(ItemId.OakFenceGate, "Oak Fence Gate", "A gate for a fence, one block high, in two halves that part in the middle. Hang it like a door; press E on it to open or close it.", DoorKind.OakFenceGate),
        new FloorItem(ItemId.OakFloor, "Oak Floor B", "Floorboards, cut in kites so a floor's edges line up with walls. Right click a part of a tile to board it, or hold and drag out an area. Crafts into Oak Floor A one for one.", BuildMaterial.Oak),
        new RunItem(ItemId.WoodWindowFrame, "Wood Window Frame", "An empty four-pane window frame of sticks bound with fiber. Run it like a wall, in line with walls. Light comes through; you don't.", WallKind.WoodWindowFrame),
        new StairsItem(ItemId.OakStairs, "Oak Stair Block", "A solid flight of stairs that fills a tile and climbs one block. Press R to turn it before you put it down. Walk up and down it without jumping. It needs a tile of its own, clear of walls.", BlockCatalog.OakStairs),
        new WallStairsItem(ItemId.OakWallStairs, "Oak Wall Stairs", "Plank steps built into the side of any wall, window frame or fence, with a brace along their outer edge. Point at a wall, press R to turn them, right click to build. They climb one block along the wall."),
        new FurnitureItem(ItemId.SimpleCot, "Simple Cot", "A low cot of sticks lashed together, with fiber woven across it. Press R to turn it before you put it down on a floor. Press E on it to sleep: by day until dusk, by night until dawn.", BlockCatalog.SimpleCot),
        new FurnitureItem(ItemId.Workbench, "Workbench", "A sturdy plank table with some simple hand tools on it: a crafting station. Recipes that need fiber can only be made near one. Press R to turn it before you put it down; press E on it to craft.", BlockCatalog.Workbench),
        new FurnitureItem(ItemId.MasonrySlab, "Masonry Slab", "A slab of stone topped with planks, with chisels and a saw laid on it: a crafting station for cutting stone. Press R to turn it before you put it down; press E on it to craft.", BlockCatalog.MasonrySlab),
        new FurnitureItem(ItemId.StoneKiln, "Stone Kiln", "A six-sided brick furnace, open at the top: a crafting station for cooking and smelting. Feed it Charcoal or Incendium; each craft in it burns some. Press E on it to craft and to fuel it.", BlockCatalog.StoneKiln),
        new CoreBlockItem(ItemId.StonePillar, "Stone Pillar", "A smooth column of cut stone. Place it as a block to build with; a pickaxe takes it back.", BlockCatalog.StonePillar),
        new MaterialItem(ItemId.StoneBrick, "Stone Brick", "A small block of dressed stone, for building."),
        new PlatformItem(ItemId.StonePlatform, "Stone Platform", "A flat floor of stone slabs, a hex wide. Lay it like an Oak Platform; a pickaxe takes it back.", BlockCatalog.StonePlatform),
        new FloorItem(ItemId.StoneFloor, "Stone Floor B", "Flagstones, cut in kites. Lay them like Oak Floor: right click a part of a tile, or hold and drag out an area. A pickaxe takes them up.", BuildMaterial.Stone),
        new RunItem(ItemId.StoneWall, "Stone Wall", "A brick wall. Pick a tile, then a second one in line with it, to run a wall between them. A pickaxe takes it down.", WallKind.StoneWall),
        new StairsItem(ItemId.StoneStairs, "Stone Stair Block", "A solid flight of stone stairs that fills a tile and climbs one block. Press R to turn it before you put it down. It needs a tile of its own, clear of walls.", BlockCatalog.StoneStairs),
        new StairsItem(ItemId.OakRailStairs, "Railed Oak Stair Block", "An Oak Stair Block with a fence rail along each side, so you can't walk off its edges. You can still jump onto a rail or over it. Press R to turn it before you put it down.", BlockCatalog.OakRailStairs),
        new StairsItem(ItemId.StoneRailStairs, "Railed Stone Stair Block", "A Stone Stair Block with an oak fence rail along each side, so you can't walk off its edges. You can still jump onto a rail or over it. Press R to turn it before you put it down.", BlockCatalog.StoneRailStairs),
        new CoreBlockItem(ItemId.MarblePillar, "Marble Pillar", "A smooth column of white marble. Place it as a block to build with; a pickaxe takes it back.", BlockCatalog.MarblePillar),
        new MaterialItem(ItemId.MarbleBrick, "Marble Brick", "A small block of dressed marble, for building."),
        new PlatformItem(ItemId.MarblePlatform, "Marble Platform", "A flat floor of marble slabs, a hex wide. Lay it like an Oak Platform; a pickaxe takes it back.", BlockCatalog.MarblePlatform),
        new FloorItem(ItemId.MarbleFloor, "Marble Floor B", "Polished marble tiles, cut in kites. Lay them like Oak Floor: right click a part of a tile, or hold and drag out an area. A pickaxe takes them up.", BuildMaterial.Marble),
        new RunItem(ItemId.MarbleWall, "Marble Wall", "A wall of marble bricks. Pick a tile, then a second one in line with it, to run a wall between them. A pickaxe takes it down.", WallKind.MarbleWall),
        new StairsItem(ItemId.MarbleStairs, "Marble Stair Block", "A solid flight of marble stairs that fills a tile and climbs one block. Press R to turn it before you put it down. It needs a tile of its own, clear of walls.", BlockCatalog.MarbleStairs),
        new StairsItem(ItemId.MarbleRailStairs, "Railed Marble Stair Block", "A Marble Stair Block with an oak fence rail along each side, so you can't walk off its edges. You can still jump onto a rail or over it. Press R to turn it before you put it down.", BlockCatalog.MarbleRailStairs),
        new MaterialItem(ItemId.Charcoal, "Charcoal", "Wood burned black in a kiln. Fuel for a Stone Kiln: one piece lasts 5 crafts."),
        new MaterialItem(ItemId.FeroIngot, "Sky Ferium", "A bar of Sky Fero smelted in a kiln. Makes Sky Ferium tools."),
        new ConsumableItem(ItemId.CookedSpam, "Cooked Spam", "A slab of Spork meat cooked in a kiln. Eat it to get 10 health back.", heals: 10),
        new CoreBlockItem(ItemId.OakPost, "Wooden Post", "A slim post of sticks bound with fiber. Place it like a log; it takes up less room.", BlockCatalog.OakPost),
        new MaterialItem(ItemId.Fiber, "Fiber", "Tough strands from tall grass. Binds tools and fences together."),
        new MaterialItem(ItemId.Stick, "Stick", "A straight bit of branch. Handy for handles and torches."),
        new LooseItem(ItemId.Torch, "Torch", "Burns with Incendium. Place it to light the dark, or carry it in a hand (Character panel, C) to light your way.", BlockCatalog.Torch) { HandEquipment = true },
        new GroundItem(ItemId.GrassBlock, "Grass Block", "A sod of earth with grass on top. Put it back on the ground.", TileKind.Grass),
        new GroundItem(ItemId.LushGrassBlock, "Lush Grass", "A sod of rich, dark grass. Put it back on the ground and tall grass grows on it again and again.", TileKind.GrassDark),
        new GroundItem(ItemId.DirtBlock, "Dirt Block", "A block of earth. Put it back on the ground.", TileKind.Dirt),
        new GroundItem(ItemId.Gravel, "Gravel", "Loose stones. Put it back on the ground.", TileKind.Gravel),
        new GroundItem(ItemId.StoneBlock, "Stone Block", "A block of solid stone. Put it back on the ground.", TileKind.Stone),
        new GroundItem(ItemId.MarbleBlock, "Marble Block", "A block of white marble from a Rocky island. Put it back on the ground, or cut it at a Masonry Slab.", TileKind.Marble),
        new LooseItem(ItemId.Rock, "Rock", "A loose stone. Good for simple tools; set it down anywhere flat.", BlockCatalog.Rock),
        new MaterialItem(ItemId.Incendium, "Incendium", "A chunk of fiery orange ore. It glows in the dark. Fuel for a Stone Kiln: one piece lasts 10 crafts."),
        new MaterialItem(ItemId.Fero, "Sky Fero", "A pitted chunk of iron that fell out of the sky, broken from a Sky Fero Node. Smelt it in a kiln into Sky Ferium."),
        new MaterialItem(ItemId.GrablinFur, "Grablin Fur", "A scruffy tuft of green fur from a Night Grablin. It smells of mischief. Woven with fiber at a Workbench, it makes a cloak."),
        new WearableItem(ItemId.GrablinFurCloak, "Grablin Fur Cloak", "A shaggy green cloak of Grablin fur stitched with fiber. Worn on your back, every blow on you does 1 less damage.", WearSpot.Back) { Armor = 1 },
        new WearableItem(ItemId.GrablinFurHat, "Grablin Fur Hat", "A soft, pointed cap of green Grablin fur whose tip flops forward. Worn on your head, every blow on you does 1 less damage.", WearSpot.Head) { Armor = 1 },
        new WearableItem(ItemId.SurvivorBoots, "Survivor Boots", "Tough leather boots lined with Grablin fur. Worn on your feet, every blow on you does 1 less damage and you walk 5% faster.", WearSpot.Feet) { Armor = 1, SpeedBonus = 0.05f },
        new WearableItem(ItemId.LeatherTunic, "Leather Tunic", "A plain sleeveless tunic of rough leather, laced up with fiber. Worn on your body, every blow on you does 2 less damage.", WearSpot.Body) { Armor = 2 },
        new WearableItem(ItemId.LeatherTrousers, "Leather Trousers", "Sturdy trousers of rough leather, stitched with fiber. Worn on your legs, every blow on you does 2 less damage.", WearSpot.Legs) { Armor = 2 },
        new MaterialItem(ItemId.SporkLeather, "Spork Leather", "A tough, bristly hide from a Spork. Low quality leather: any will do where a recipe asks for low quality leather.") { Class = MaterialClass.LowQualityLeather },
        new MaterialItem(ItemId.DoomCore, "Doom Core", "A green crystal from the heart of a Doom Dropper. It glows, and hums a little. No use for it yet."),
        new ConsumableItem(ItemId.RawSpam, "Raw Spam", "A pink slab of Spork meat. Eat it to get 5 health back.", heals: 5),
        new ConsumableItem(ItemId.GrubRoot, "Grub Root", "A fat white root, curled like a larva, with a leafy green top where its head should be. Eat it to get 2 health back. Sporks love them: hold one and they follow you, and click a Spork with it to feed it.", heals: 2),
        new ConsumableItem(ItemId.GrilledGrubRoot, "Grilled Grub Root", "A Grub Root grilled brown in a kiln. Eat it to get 5 health back.", heals: 5),
        new GrubSeedsItem(ItemId.GrubRootSeeds, "Grub Root Seeds", "Plant in Tilled Soil (till grass or dirt with a hoe). Grows into a Grub Root in a day."),
        new AcornItem(ItemId.OakAcorn, "Oak Acorn", "Plant on grass. Grows into an oak in a day."),
        new MaterialItem(ItemId.SporkDroppings, "Spork Droppings", "What a Spork leaves behind after a Grub Root. Left lying, it grows into a Grub Root in a day. Craft it into a Grub Root Seed, or seven of them into Fertilizer."),
        new FertilizerItem(ItemId.Fertilizer, "Fertilizer", "Rich, dark muck from Spork Droppings. Work it into Tilled Soil to make it Fertile: Grub Roots grow 50% faster there."),
        new GroundItem(ItemId.Aetherite, "Aetherite", "Stone like marble, veined pale blue and gold. It is found nowhere in the Drift, and nothing can break it.", TileKind.Aetherite),
        new CoreBlockItem(ItemId.AetheritePillar, "Aetherite Pillar", "A fluted column of Aetherite, grooved like the pillars of an old temple. Nothing can break it.", BlockCatalog.AetheritePillar),
        new PlatformItem(ItemId.CosmiumPlatform, "Cosmium Platform", "A slab of Cosmium, a dark purple alloy with stars twinkling deep inside it. Lay it like an Oak Platform. Nothing can break it.", BlockCatalog.CosmiumPlatform),
        new FloorItem(ItemId.CosmiumFloor, "Cosmium Floor B", "Slices of Cosmium, dark purple and full of stars, cut in kites. Lay them like Oak Floor. Nothing can break them.", BuildMaterial.Cosmium),
        new FurnitureItem(ItemId.AetheriumBrazier, "Aetherium Brazier", "An ornately filigreed brazier of the blue and gold metals found in Aetherite, burning with a bright purple flame. Press R to turn it any of eight ways. Nothing can break it.", BlockCatalog.AetheriumBrazier),
        // Floor A (Miller, 0.4.2): each slice a triangle with a whole edge of the tile as its outer side.
        new FloorItem(ItemId.OakFloorA, "Oak Floor A", "Floorboards, cut in triangles on the edges of a tile. Right click a part of a tile to board it, or hold and drag out a rectangle. Crafts into Oak Floor B one for one.", BuildMaterial.Oak, FloorShape.Triangle),
        new FloorItem(ItemId.StoneFloorA, "Stone Floor A", "Flagstones, cut in triangles on the edges of a tile. Lay them like Oak Floor A. A pickaxe takes them up.", BuildMaterial.Stone, FloorShape.Triangle),
        new FloorItem(ItemId.MarbleFloorA, "Marble Floor A", "Polished marble tiles, cut in triangles on the edges of a tile. Lay them like Oak Floor A. A pickaxe takes them up.", BuildMaterial.Marble, FloorShape.Triangle),
        new FloorItem(ItemId.CosmiumFloorA, "Cosmium Floor A", "Slices of Cosmium, dark purple and full of stars, cut in triangles on the edges of a tile. Nothing can break them.", BuildMaterial.Cosmium, FloorShape.Triangle),
        new FurnitureItem(ItemId.AetherCrystal, "Aether Crystal", "A great faceted crystal of clear blue, floating gently up and down inside a ring of gold that never touches it. It gives off a soft blue light. Nothing can break it.", BlockCatalog.AetherCrystal),
        new MaterialItem(ItemId.BloodQuartz, "Blood Quartz", "A cloudy red crystal encrusted with Fero, found now and then in Sky Fero Nodes, and once in a while in plain stone ones. No use for it yet."),
        new ConsumableItem(ItemId.RawHermitMeat, "Raw Hermit Meat", "A flaky white stick of Stone Hermit meat, red down one side. Eat it to get 3 health back, or cook it in a kiln.", heals: 3),
        new ConsumableItem(ItemId.CookedHermitMeat, "Cooked Hermit Meat", "Stone Hermit meat, seared golden in a kiln. Eat it to get 15 health back.", heals: 15),
        new LadderItem(ItemId.RopeLadder, "Rope Ladder", "Rungs of stick on fiber rope. Right click the side of a wall or block to hang it there, and click it again to hang another under it, as far down as there is room. Walk into it to climb; let go to slide down. Hold Shift to hang it on the far side of a block. A hatchet or axe takes it down.", BlockCatalog.RopeLadder),
        new CoreBlockItem(ItemId.MapleLog, "Maple Log", "Dark, close-grained wood from a maple of the Woodlands. Place it as a block to build up.", BlockCatalog.MapleLog) { Class = MaterialClass.WoodLog },
        new CoreBlockItem(ItemId.MapleBeam, "Maple Beam", "A maple log cut square: rich red-brown wood, darker than oak. Place it as a block to build with.", BlockCatalog.MapleBeam) { Class = MaterialClass.WoodBeam },
        new AcornItem(ItemId.MapleSeed, "Maple Seed", "A winged maple key. Plant on grass. Grows into a maple in a day.", TreeKind.Maple),
        new CoreBlockItem(ItemId.PineLog, "Pine Log", "Pale, light wood from a pine of the Woodlands. Place it as a block to build up.", BlockCatalog.PineLog) { Class = MaterialClass.WoodLog },
        new CoreBlockItem(ItemId.PineBeam, "Pine Beam", "A pine log cut square: pale, cool wood, lighter than oak. Place it as a block to build with.", BlockCatalog.PineBeam) { Class = MaterialClass.WoodBeam },
        new AcornItem(ItemId.Pinecone, "Pinecone", "A scaly cone full of seeds. Plant on grass. Grows into a pine in a day.", TreeKind.Pine),
        new MaterialItem(ItemId.MaplePlanks, "Maple Planks", "Boards sawn from a maple beam.") { Class = MaterialClass.WoodPlanks },
        new RunItem(ItemId.MapleWall, "Maple Wall", "A plank wall of rich red-brown maple. Run it like an Oak Wall: pick a tile, then a second one in line with it.", WallKind.MapleWall),
        new PlatformItem(ItemId.MaplePlatform, "Maple Platform", "A flat floor of maple planks, a hex wide. Lay it like an Oak Platform.", BlockCatalog.MaplePlatform),
        new DoorItem(ItemId.MapleDoor, "Maple Door", "A plank door of rich red-brown maple, two blocks tall. Hang it like an Oak Door; press E on it to open or close it.", DoorKind.MapleDoor),
        new RunItem(ItemId.MapleFence, "Maple Fence", "A low rail fence of maple. Run it like a wall.", WallKind.MapleFence),
        new DoorItem(ItemId.MapleFenceGate, "Maple Fence Gate", "A gate for a fence, of maple, one block high, in two halves that part in the middle. Hang it like a door; press E on it to open or close it.", DoorKind.MapleFenceGate),
        new FloorItem(ItemId.MapleFloor, "Maple Floor B", "Maple flooring, a parquet of short blocks, cut in kites so a floor's edges line up with walls. Lay it like Oak Floor. Crafts into Maple Floor A one for one.", BuildMaterial.Maple),
        new FloorItem(ItemId.MapleFloorA, "Maple Floor A", "Maple flooring, a parquet of short blocks, cut in triangles on the edges of a tile. Lay it like Oak Floor A. Crafts into Maple Floor B one for one.", BuildMaterial.Maple, FloorShape.Triangle),
        new StairsItem(ItemId.MapleStairs, "Maple Stair Block", "A solid flight of maple stairs that fills a tile and climbs one block. Press R to turn it before you put it down.", BlockCatalog.MapleStairs),
        new WallStairsItem(ItemId.MapleWallStairs, "Maple Wall Stairs", "Maple plank steps built into the side of any wall, window frame or fence. Point at a wall, press R to turn them, right click to build.", Wood.Maple),
        new StairsItem(ItemId.MapleRailStairs, "Railed Maple Stair Block", "A Maple Stair Block with a fence rail along each side, so you can't walk off its edges. Press R to turn it before you put it down.", BlockCatalog.MapleRailStairs),
        new MaterialItem(ItemId.PinePlanks, "Pine Planks", "Boards sawn from a pine beam.") { Class = MaterialClass.WoodPlanks },
        new RunItem(ItemId.PineWall, "Pine Wall", "A plank wall of pale pine. Run it like an Oak Wall: pick a tile, then a second one in line with it.", WallKind.PineWall),
        new PlatformItem(ItemId.PinePlatform, "Pine Platform", "A flat floor of pine planks, a hex wide. Lay it like an Oak Platform.", BlockCatalog.PinePlatform),
        new DoorItem(ItemId.PineDoor, "Pine Door", "A plank door of pale pine, two blocks tall. Hang it like an Oak Door; press E on it to open or close it.", DoorKind.PineDoor),
        new RunItem(ItemId.PineFence, "Pine Fence", "A low rail fence of pine. Run it like a wall.", WallKind.PineFence),
        new DoorItem(ItemId.PineFenceGate, "Pine Fence Gate", "A gate for a fence, of pine, one block high, in two halves that part in the middle. Hang it like a door; press E on it to open or close it.", DoorKind.PineFenceGate),
        new FloorItem(ItemId.PineFloor, "Pine Floor B", "Pine flooring, long, wide boards, cut in kites so a floor's edges line up with walls. Lay it like Oak Floor. Crafts into Pine Floor A one for one.", BuildMaterial.Pine),
        new FloorItem(ItemId.PineFloorA, "Pine Floor A", "Pine flooring, long, wide boards, cut in triangles on the edges of a tile. Lay it like Oak Floor A. Crafts into Pine Floor B one for one.", BuildMaterial.Pine, FloorShape.Triangle),
        new StairsItem(ItemId.PineStairs, "Pine Stair Block", "A solid flight of pine stairs that fills a tile and climbs one block. Press R to turn it before you put it down.", BlockCatalog.PineStairs),
        new WallStairsItem(ItemId.PineWallStairs, "Pine Wall Stairs", "Pine plank steps built into the side of any wall, window frame or fence. Point at a wall, press R to turn them, right click to build.", Wood.Pine),
        new StairsItem(ItemId.PineRailStairs, "Railed Pine Stair Block", "A Pine Stair Block with a fence rail along each side, so you can't walk off its edges. Press R to turn it before you put it down.", BlockCatalog.PineRailStairs),
        }, Oathstone().Concat(Basalt()).Concat(new Item[]
        {
            new MaterialItem(ItemId.DeepFero, "Fero", "A chunk of rusty iron ore from under the ground. It takes a Sky Ferium Pickaxe or better to break it out. Smelt it in a kiln into Ferium."),
            new MaterialItem(ItemId.Ferium, "Ferium", "A bar of Fero smelted in a kiln. No use for it yet."),
        }).ToArray()));

    /// <summary>Basalt (Miller, 0.5.1): the marble pieces again, of dark basalt. After Oathstone in the catalog, so the order of what came before holds.</summary>
    static Item[] Basalt() => new Item[]
    {
        new GroundItem(ItemId.BasaltBlock, "Basalt Block", "A block of dark basalt, standing in many-sided columns. Put it back on the ground, or cut it at a Masonry Slab.", TileKind.Basalt),
        new CoreBlockItem(ItemId.BasaltPillar, "Basalt Pillar", "A smooth column of dark basalt. Place it as a block to build with; a pickaxe takes it back.", BlockCatalog.BasaltPillar),
        new MaterialItem(ItemId.BasaltBrick, "Basalt Brick", "A small block of dressed basalt, for building."),
        new PlatformItem(ItemId.BasaltPlatform, "Basalt Platform", "A flat floor of basalt slabs, a hex wide. Lay it like an Oak Platform; a pickaxe takes it back.", BlockCatalog.BasaltPlatform),
        new FloorItem(ItemId.BasaltFloor, "Basalt Floor B", "Dark basalt tiles, cut in kites. Lay them like Oak Floor: right click a part of a tile, or hold and drag out an area. A pickaxe takes them up.", BuildMaterial.Basalt),
        new FloorItem(ItemId.BasaltFloorA, "Basalt Floor A", "Dark basalt tiles, cut in triangles on the edges of a tile. Lay them like Oak Floor A. A pickaxe takes them up.", BuildMaterial.Basalt, FloorShape.Triangle),
        new RunItem(ItemId.BasaltWall, "Basalt Wall", "A wall of basalt bricks. Pick a tile, then a second one in line with it, to run a wall between them. A pickaxe takes it down.", WallKind.BasaltWall),
        new StairsItem(ItemId.BasaltStairs, "Basalt Stair Block", "A solid flight of basalt stairs that fills a tile and climbs one block. Press R to turn it before you put it down. It needs a tile of its own, clear of walls.", BlockCatalog.BasaltStairs),
        new StairsItem(ItemId.BasaltRailStairs, "Railed Basalt Stair Block", "A Basalt Stair Block with an oak fence rail along each side, so you can't walk off its edges. You can still jump onto a rail or over it. Press R to turn it before you put it down.", BlockCatalog.BasaltRailStairs),
    };

    static Item[] Join(Item[] first, Item[] more) => first.Concat(more).ToArray();

    /// <summary>The Oathstone pieces (Miller, 0.5.1): the same six for each finish. Nothing breaks them, and nothing is crafted into them: they are a dungeon builder's.</summary>
    static Item[] Oathstone()
    {
        var items = new List<Item>();
        for (int v = 0; v < BuildMaterial.Oathstones.Count; v++)
        {
            var made = BuildMaterial.Oathstones[v];
            ItemId Id(int piece) => (ItemId)((int)ItemId.OathPolishedBlock + v * 6 + piece);
            string n = made.Name, look = made.Look;
            items.Add(new CoreBlockItem(Id(0), $"{n} Block", $"A block of Oathstone, {look}. Place it as a block to build with. Nothing can break it.", BlockCatalog.OathstoneBlocks[v]));
            items.Add(new RunItem(Id(1), $"{n} Wall", $"A wall of Oathstone, {look}. Pick a tile, then a second one in line with it, to run a wall between them. Nothing can break it.", (WallKind)((int)WallKind.OathPolishedWall + v)));
            items.Add(new PlatformItem(Id(2), $"{n} Platform", $"A slab of Oathstone, {look}, a hex wide. Lay it like an Oak Platform. Nothing can break it.", BlockCatalog.OathstonePlatforms[v]));
            items.Add(new FloorItem(Id(3), $"{n} Floor B", $"Oathstone flooring, {look}, cut in kites. Lay it like Oak Floor. Nothing can break it.", made));
            items.Add(new FloorItem(Id(4), $"{n} Floor A", $"Oathstone flooring, {look}, cut in triangles on the edges of a tile. Lay it like Oak Floor A. Nothing can break it.", made, FloorShape.Triangle));
            items.Add(new StairsItem(Id(5), $"{n} Stair Block", $"A solid flight of Oathstone stairs, {look}, that fills a tile and climbs one block. Press R to turn it before you put it down. Nothing can break it.", BlockCatalog.OathstoneStairs[v]));
        }
        // A full terrain block of each finish (Miller, 0.5.1), after the pieces: ground like Aetherite, filling its whole cell.
        for (int v = 0; v < BuildMaterial.Oathstones.Count; v++)
            items.Add(new GroundItem((ItemId)((int)ItemId.OathPolishedGround + v), $"{BuildMaterial.Oathstones[v].Name} Terrain Block",
                $"Solid Oathstone ground, {BuildMaterial.Oathstones[v].Look}. Put it down like any block of ground. Nothing can break it.", (TileKind)((int)TileKind.OathPolished + v)));
        return items.ToArray();
    }

    public static Item Get(ItemId id) => Defs.Get(id);

    /// <summary>The tool kind of an item (None for anything that isn't a tool, or isn't an item).</summary>
    public static ToolKind ToolOf(ItemId id) => Defs.Find(id)?.Tool ?? ToolKind.None;

    /// <summary>The item you get back when a block is taken off.</summary>
    public static ItemId ItemFor(BlockKind block) => BlockCatalog.Find(block)?.Item ?? ItemId.None;

    /// <summary>The block you get when a cell of ground is dug out. Ore gives stone (the chunks come on top).</summary>
    public static ItemId ItemFor(TileKind ground) => ground switch
    {
        TileKind.Grass or TileKind.Flowers => ItemId.GrassBlock,
        TileKind.GrassDark => ItemId.LushGrassBlock,
        TileKind.Dirt or TileKind.TilledSoil or TileKind.FertileTilledSoil => ItemId.DirtBlock,   // tilled soil dug up is plain dirt again (Miller, 0.3.1)
        TileKind.Gravel => ItemId.Gravel,
        TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre => ItemId.StoneBlock,
        TileKind.Marble => ItemId.MarbleBlock,
        TileKind.Aetherite => ItemId.Aetherite,
        TileKind.Basalt => ItemId.BasaltBlock,
        _ when ground.Oath() > 0 => (ItemId)((int)ItemId.OathPolishedGround + ground.Oath() - 1),
        _ => ItemId.None,
    };

    /// <summary>How good a pickaxe an item is: 0 a Simple Pickaxe (or no pickaxe), 1 a Sky Ferium one.</summary>
    public static int PickTier(ItemId item) => Get(item) is PickaxeItem pick ? pick.Tier : 0;

    /// <summary>The least pickaxe that breaks a kind of rock: 1 for Fero ore (Miller, 0.5.1: "at least a Sky Ferium Pickaxe"), 0 for the rest.</summary>
    public static int PickTierFor(TileKind ground) => ground == TileKind.FeroOre ? 1 : 0;

    /// <summary>The ore chunks a cell of ground gives on top of its block, or None.</summary>
    public static ItemId OreIn(TileKind ground) => ground switch
    {
        TileKind.IncendiumOre => ItemId.Incendium, TileKind.FeroOre => ItemId.DeepFero, _ => ItemId.None,
    };

    public static bool Exists(ItemId id) => Defs.Has(id);

    /// <summary>The item, or null for None and for values this version doesn't know.</summary>
    public static Item? Find(ItemId id) => Defs.Find(id);

    /// <summary>The first item of a family that fits, in catalogue order: the wall item that runs Oak Fence, say.</summary>
    public static T? First<T>(System.Func<T, bool> fits) where T : Item
    {
        foreach (var item in Defs.All) if (item is T t && fits(t)) return t;
        return null;
    }
    public static IEnumerable<Item> All => Defs.All;
}
