using System;
using System.Linq;
using System.Collections.Generic;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.World;

/// <summary>Kinds of placeable block. Values are saved and sent over the network: only append, never renumber.</summary>
public enum BlockKind : byte
{
    None = 0, OakLog = 1, OakBeam = 2,
    /// <summary>A torch standing on whatever is under its cell.</summary>
    Torch = 3,
    /// <summary>A torch hung like a sconce on the side of the solid cell next door, toward Hex.Neighbors[0] to [5].</summary>
    TorchSide0 = 4, TorchSide1 = 5, TorchSide2 = 6, TorchSide3 = 7, TorchSide4 = 8, TorchSide5 = 9,
    /// <summary>A loose rock lying on the ground: grown by the seed here and there, or put down by a player.</summary>
    Rock = 10,
    /// <summary>A lump of stone on the surface with Incendium in it. Only the seed grows these.</summary>
    IncendiumNode = 11,
    /// <summary>A flat floor of planks across the bottom of its cell: level with the top of whatever is under or beside it.</summary>
    OakPlatform = 12,
    /// <summary>
    /// A torch hung on a log or beam, kept in that block's own cell: on its side toward
    /// Hex.Neighbors[0] to [5]. (On the side of the ground a hung torch is a TorchSide in the cell next door.)
    /// </summary>
    TorchOn0 = 13, TorchOn1 = 14, TorchOn2 = 15, TorchOn3 = 16, TorchOn4 = 17, TorchOn5 = 18,
    /// <summary>A tuft of tall grass the seed grows on grassy ground. Chop it for Fiber.</summary>
    TallGrass = 19,
    /// <summary>A slim post of sticks: solid like a log, but thinner, so it takes up less room.</summary>
    OakPost = 20,
    /// <summary>
    /// Oak Stairs (0.2.3): a flight filling its cell that climbs one level toward Hex.Neighbors[0] to [5],
    /// from the floor of the cell at the far edge to the top of it at that neighbour's edge.
    /// </summary>
    OakStairs0 = 21, OakStairs1 = 22, OakStairs2 = 23, OakStairs3 = 24, OakStairs4 = 25, OakStairs5 = 26,
    /// <summary>
    /// A Simple Cot (Furniture, 0.2.4): a low bed of sticks and woven fiber lying across its cell, turned one of
    /// three ways (its long side 0, 60 or 120 degrees round from world east). Press E on it to sleep.
    /// </summary>
    SimpleCot0 = 27, SimpleCot1 = 28, SimpleCot2 = 29,
    /// <summary>A Workbench (Furniture and a crafting station, 0.2.4), turned one of three ways like a cot.</summary>
    Workbench0 = 30, Workbench1 = 31, Workbench2 = 32,
    /// <summary>A Stone Pillar (0.2.4): a smooth stone column, solid like a beam.</summary>
    StonePillar = 33,
    /// <summary>A Stone Platform (0.2.4): a flat floor of stone slabs, like an Oak Platform.</summary>
    StonePlatform = 34,
    /// <summary>A Stone Stair Block (0.2.4): like an Oak Stair Block, climbing toward Hex.Neighbors[0] to [5].</summary>
    StoneStairs0 = 35, StoneStairs1 = 36, StoneStairs2 = 37, StoneStairs3 = 38, StoneStairs4 = 39, StoneStairs5 = 40,
    /// <summary>A Masonry Slab (Furniture and a crafting station, 0.2.4), turned one of three ways.</summary>
    MasonrySlab0 = 41, MasonrySlab1 = 42, MasonrySlab2 = 43,
    /// <summary>A Stone Kiln (Furniture and a crafting station, 0.2.4): six-sided and the same all round, so it has one way.</summary>
    StoneKiln = 44,
    /// <summary>A Grub Root (0.2.4): a small white tuber with a leafy top, growing in dirt. Any tool pops it out; Sporks root them up and eat them.</summary>
    GrubRoot = 45,
    /// <summary>Grub Root Seeds planted in dirt: a sprout that becomes a full Grub Root after a day.</summary>
    GrubSprout = 46,
    /// <summary>A Railed Oak Stair Block (0.3): an Oak Stair Block with a fence rail along each side, climbing toward Hex.Neighbors[0] to [5].</summary>
    OakRailStairs0 = 47, OakRailStairs1 = 48, OakRailStairs2 = 49, OakRailStairs3 = 50, OakRailStairs4 = 51, OakRailStairs5 = 52,
    /// <summary>A Railed Stone Stair Block (0.3): a Stone Stair Block with oak fence rails along its sides.</summary>
    StoneRailStairs0 = 53, StoneRailStairs1 = 54, StoneRailStairs2 = 55, StoneRailStairs3 = 56, StoneRailStairs4 = 57, StoneRailStairs5 = 58,
    /// <summary>Each stair block climbing due east (6) and due west (7), the grid's fourth axis (0.3).</summary>
    OakStairs6 = 59, OakStairs7 = 60, StoneStairs6 = 61, StoneStairs7 = 62,
    OakRailStairs6 = 63, OakRailStairs7 = 64, StoneRailStairs6 = 65, StoneRailStairs7 = 66,
    /// <summary>Furniture turned its fourth way (0.3): its long side running north to south, end on to the camera.</summary>
    SimpleCot3 = 67, Workbench3 = 68, MasonrySlab3 = 69,
    /// <summary>Marble (Miller, 0.3.3): the stone pieces again, of white marble.</summary>
    MarblePillar = 70, MarblePlatform = 71,
    MarbleStairs0 = 72, MarbleStairs1 = 73, MarbleStairs2 = 74, MarbleStairs3 = 75, MarbleStairs4 = 76, MarbleStairs5 = 77, MarbleStairs6 = 78, MarbleStairs7 = 79,
    MarbleRailStairs0 = 80, MarbleRailStairs1 = 81, MarbleRailStairs2 = 82, MarbleRailStairs3 = 83, MarbleRailStairs4 = 84, MarbleRailStairs5 = 85, MarbleRailStairs6 = 86, MarbleRailStairs7 = 87,
    /// <summary>Spork Droppings (Miller, 0.3.3): left on the ground by a Spork; a Grub Root a day later.</summary>
    SporkDroppings = 88,
    /// <summary>
    /// Platforms lying on the bottom of their own cell, a quarter level thick (Miller, 0.4.1): you stand a quarter up.
    /// OakPlatform, StonePlatform and MarblePlatform are the ones filling the top quarter of the cell below theirs.
    /// </summary>
    OakPlatformLow = 89, StonePlatformLow = 90, MarblePlatformLow = 91,
    /// <summary>An Aetherite Pillar (Miller, 0.4.2): a fluted column of Aetherite. Nothing breaks it.</summary>
    AetheritePillar = 92,
    /// <summary>Cosmium Platforms (Miller, 0.4.2): high and low, like the other platforms. Nothing breaks them.</summary>
    CosmiumPlatform = 93, CosmiumPlatformLow = 94,
    /// <summary>
    /// An Aetherium Brazier (Miller, 0.4.2): furniture, a filigreed bowl of the blue and gold metals of Aetherite with a
    /// bright purple flame. It faces any of eight ways: toward each neighbour, then due east and due west (Hex.Lines).
    /// Nothing breaks it.
    /// </summary>
    AetheriumBrazier0 = 95, AetheriumBrazier1 = 96, AetheriumBrazier2 = 97, AetheriumBrazier3 = 98,
    AetheriumBrazier4 = 99, AetheriumBrazier5 = 100, AetheriumBrazier6 = 101, AetheriumBrazier7 = 102,
    /// <summary>Aether Crystal (Miller, 0.4.2): a floating blue crystal in a gold ring. Indestructible.</summary>
    AetherCrystal = 103,
    /// <summary>A lump of stone with Fero in it (Miller, 0.4.4), on Rocky islands. Only the seed grows these, and only a pickaxe breaks them.</summary>
    FeroNode = 104,
    /// <summary>
    /// A plain lump of stone (Miller, 0.4.4), on Rocky islands. The other two are a Stone Hermit sitting still, which
    /// looks just like one but is a twentieth smaller or bigger: a pickaxe wakes it (see <see cref="Sim.StoneHermit"/>).
    /// </summary>
    StoneNode = 105, SmallHermitNode = 106, BigHermitNode = 107,
    /// <summary>
    /// A Rope Ladder (Miller, 0.4.4) hanging in its cell against the solid cell next door toward Hex.Neighbors[0] to [5],
    /// or under another one. You climb it.
    /// </summary>
    RopeLadder0 = 108, RopeLadder1 = 109, RopeLadder2 = 110, RopeLadder3 = 111, RopeLadder4 = 112, RopeLadder5 = 113,
    /// <summary>Maple wood (Miller, 0.4.4): the log and the beam cut from it, richer and darker than oak.</summary>
    MapleLog = 114, MapleBeam = 115,
    /// <summary>Pine wood (Miller, 0.4.4): paler and less saturated than oak.</summary>
    PineLog = 116, PineBeam = 117,
    /// <summary>Maple building pieces (Miller, 0.4.4), like the oak ones: platform high and low, stair block and railed stair block turned eight ways.</summary>
    MaplePlatform = 118, MaplePlatformLow = 119,
    MapleStairs0 = 120, MapleStairs1 = 121, MapleStairs2 = 122, MapleStairs3 = 123, MapleStairs4 = 124, MapleStairs5 = 125, MapleStairs6 = 126, MapleStairs7 = 127,
    MapleRailStairs0 = 128, MapleRailStairs1 = 129, MapleRailStairs2 = 130, MapleRailStairs3 = 131, MapleRailStairs4 = 132, MapleRailStairs5 = 133, MapleRailStairs6 = 134, MapleRailStairs7 = 135,
    /// <summary>Pine building pieces (Miller, 0.4.4), the same.</summary>
    PinePlatform = 136, PinePlatformLow = 137,
    PineStairs0 = 138, PineStairs1 = 139, PineStairs2 = 140, PineStairs3 = 141, PineStairs4 = 142, PineStairs5 = 143, PineStairs6 = 144, PineStairs7 = 145,
    PineRailStairs0 = 146, PineRailStairs1 = 147, PineRailStairs2 = 148, PineRailStairs3 = 149, PineRailStairs4 = 150, PineRailStairs5 = 151, PineRailStairs6 = 152, PineRailStairs7 = 153,
    /// <summary>Oathstone (Miller, 0.5.1), in each of its four finishes: a core block, a platform high and low, a stair block turned eight ways. Nothing breaks them.</summary>
    OathPolishedBlock = 154, OathPolishedPlatform = 155, OathPolishedPlatformLow = 156, OathPolishedStairs0 = 157, OathPolishedStairs1 = 158, OathPolishedStairs2 = 159, OathPolishedStairs3 = 160, OathPolishedStairs4 = 161, OathPolishedStairs5 = 162, OathPolishedStairs6 = 163, OathPolishedStairs7 = 164,
    OathBrickBlock = 165, OathBrickPlatform = 166, OathBrickPlatformLow = 167, OathBrickStairs0 = 168, OathBrickStairs1 = 169, OathBrickStairs2 = 170, OathBrickStairs3 = 171, OathBrickStairs4 = 172, OathBrickStairs5 = 173, OathBrickStairs6 = 174, OathBrickStairs7 = 175,
    OathHexBlock = 176, OathHexPlatform = 177, OathHexPlatformLow = 178, OathHexStairs0 = 179, OathHexStairs1 = 180, OathHexStairs2 = 181, OathHexStairs3 = 182, OathHexStairs4 = 183, OathHexStairs5 = 184, OathHexStairs6 = 185, OathHexStairs7 = 186,
    OathCobbleBlock = 187, OathCobblePlatform = 188, OathCobblePlatformLow = 189, OathCobbleStairs0 = 190, OathCobbleStairs1 = 191, OathCobbleStairs2 = 192, OathCobbleStairs3 = 193, OathCobbleStairs4 = 194, OathCobbleStairs5 = 195, OathCobbleStairs6 = 196, OathCobbleStairs7 = 197,
    /// <summary>Basalt (Miller, 0.5.1): the stone pieces again, of dark basalt.</summary>
    BasaltPillar = 198, BasaltPlatform = 199, BasaltPlatformLow = 200,
    BasaltStairs0 = 201, BasaltStairs1 = 202, BasaltStairs2 = 203, BasaltStairs3 = 204, BasaltStairs4 = 205, BasaltStairs5 = 206, BasaltStairs6 = 207, BasaltStairs7 = 208,
    BasaltRailStairs0 = 209, BasaltRailStairs1 = 210, BasaltRailStairs2 = 211, BasaltRailStairs3 = 212, BasaltRailStairs4 = 213, BasaltRailStairs5 = 214, BasaltRailStairs6 = 215, BasaltRailStairs7 = 216,
}

/// <summary>How a block sits in its cell.</summary>
public enum BlockForm : byte
{
    /// <summary>
    /// A Core Block (Miller's word, 0.2.4, for logs, beams, pillars and posts as a kind): fills its hex one level high;
    /// it stops you, holds you up, and other things rest on it.
    /// </summary>
    Solid,
    /// <summary>A small thing lying on what is under it. You walk through it, and it comes away when its support goes.</summary>
    Loose,
    /// <summary>Loose, and either standing on what is under it or hung on the side of the cell next door.</summary>
    Torch,
    /// <summary>A ladder hanging down one side of its cell (0.4.4). You walk through it and climb it.</summary>
    Ladder,
    /// <summary>
    /// A thin floor a whole hex wide, lying across the bottom of its cell. You stand on it and
    /// can't pass up or down through it, but it takes up no room: you walk under it where there is height to.
    /// </summary>
    Platform,
    /// <summary>A slope you walk up and down (see <see cref="BlockKind.OakStairs0"/>). It never stops you: your feet ride up it.</summary>
    Stairs,
    /// <summary>
    /// Furniture (0.2.4): something low that stands on the floor of its cell. It takes the cell for itself; its top
    /// is a little step you can stand on, and nothing rests on it.
    /// </summary>
    Furniture,
}

/// <summary>What a block gives off in the dark.</summary>
public enum BlockLight : byte
{
    None,
    /// <summary>A small pool of its own colour.</summary>
    Glow,
    /// <summary>Lights the ground around it.</summary>
    Lamp,
}

/// <summary>
/// The block catalogue (0.3): one <see cref="BlockType"/> object for each family of block, found by any of the
/// <see cref="BlockKind"/> numbers it is saved as. To add a block: append its value (or one value for each way
/// it can be turned) to <see cref="BlockKind"/>, add a field for it here made from the class of its family
/// (see BlockTypes.cs), give its item a line in ItemCatalog (with Places set to it), and give it a picture
/// in the game's Art.
/// </summary>
public static class BlockCatalog
{
    // ---- Core Blocks
    public static readonly CoreBlock OakLog = new("Oak Log", ItemId.OakLog, BlockKind.OakLog);
    public static readonly CoreBlock OakBeam = new("Oak Beam", ItemId.OakBeam, BlockKind.OakBeam);
    public static readonly CoreBlock MapleLog = new("Maple Log", ItemId.MapleLog, BlockKind.MapleLog) { Material = BuildMaterial.Maple };
    public static readonly CoreBlock MapleBeam = new("Maple Beam", ItemId.MapleBeam, BlockKind.MapleBeam) { Material = BuildMaterial.Maple };
    public static readonly CoreBlock PineLog = new("Pine Log", ItemId.PineLog, BlockKind.PineLog) { Material = BuildMaterial.Pine };
    public static readonly CoreBlock PineBeam = new("Pine Beam", ItemId.PineBeam, BlockKind.PineBeam) { Material = BuildMaterial.Pine };
    public static readonly CoreBlock OakPost = new("Wooden Post", ItemId.OakPost, BlockKind.OakPost) { Radius = 2.5f, Sound = HitSound.None };   // silent in 0.2.4 (probably an oversight; kept so nothing changes)
    public static readonly CoreBlock StonePillar = new("Stone Pillar", ItemId.StonePillar, BlockKind.StonePillar) { Material = BuildMaterial.Stone };
    public static readonly CoreBlock MarblePillar = new("Marble Pillar", ItemId.MarblePillar, BlockKind.MarblePillar) { Material = BuildMaterial.Marble };
    public static readonly CoreBlock AetheritePillar = new("Aetherite Pillar", ItemId.AetheritePillar, BlockKind.AetheritePillar) { Material = BuildMaterial.Aetherite };

    // ---- Platforms
    public static readonly PlatformBlock OakPlatform = new("Oak Platform", ItemId.OakPlatform, BlockKind.OakPlatform, BlockKind.OakPlatformLow);
    public static readonly PlatformBlock StonePlatform = new("Stone Platform", ItemId.StonePlatform, BlockKind.StonePlatform, BlockKind.StonePlatformLow) { Material = BuildMaterial.Stone };
    public static readonly PlatformBlock MarblePlatform = new("Marble Platform", ItemId.MarblePlatform, BlockKind.MarblePlatform, BlockKind.MarblePlatformLow) { Material = BuildMaterial.Marble };
    public static readonly PlatformBlock CosmiumPlatform = new("Cosmium Platform", ItemId.CosmiumPlatform, BlockKind.CosmiumPlatform, BlockKind.CosmiumPlatformLow) { Material = BuildMaterial.Cosmium };

    public static readonly PlatformBlock MaplePlatform = new("Maple Platform", ItemId.MaplePlatform, BlockKind.MaplePlatform, BlockKind.MaplePlatformLow) { Material = BuildMaterial.Maple };
    public static readonly PlatformBlock PinePlatform = new("Pine Platform", ItemId.PinePlatform, BlockKind.PinePlatform, BlockKind.PinePlatformLow) { Material = BuildMaterial.Pine };

    // ---- Stair Blocks, turned eight ways: toward each neighbour, then due east and west (0.3)
    public static readonly StairBlock OakStairs = new("Oak Stair Block", ItemId.OakStairs, BlockKind.OakStairs0, BlockKind.OakStairs6);
    public static readonly StairBlock StoneStairs = new("Stone Stair Block", ItemId.StoneStairs, BlockKind.StoneStairs0, BlockKind.StoneStairs6) { Material = BuildMaterial.Stone };
    public static readonly StairBlock OakRailStairs = new("Railed Oak Stair Block", ItemId.OakRailStairs, BlockKind.OakRailStairs0, BlockKind.OakRailStairs6) { Railed = true };
    public static readonly StairBlock StoneRailStairs = new("Railed Stone Stair Block", ItemId.StoneRailStairs, BlockKind.StoneRailStairs0, BlockKind.StoneRailStairs6) { Material = BuildMaterial.Stone, Railed = true };
    public static readonly StairBlock MarbleStairs = new("Marble Stair Block", ItemId.MarbleStairs, BlockKind.MarbleStairs0, BlockKind.MarbleStairs6) { Material = BuildMaterial.Marble };
    public static readonly StairBlock MarbleRailStairs = new("Railed Marble Stair Block", ItemId.MarbleRailStairs, BlockKind.MarbleRailStairs0, BlockKind.MarbleRailStairs6) { Material = BuildMaterial.Marble, Railed = true };

    public static readonly StairBlock MapleStairs = new("Maple Stair Block", ItemId.MapleStairs, BlockKind.MapleStairs0, BlockKind.MapleStairs6) { Material = BuildMaterial.Maple };
    public static readonly StairBlock MapleRailStairs = new("Railed Maple Stair Block", ItemId.MapleRailStairs, BlockKind.MapleRailStairs0, BlockKind.MapleRailStairs6) { Material = BuildMaterial.Maple, Railed = true };
    public static readonly StairBlock PineStairs = new("Pine Stair Block", ItemId.PineStairs, BlockKind.PineStairs0, BlockKind.PineStairs6) { Material = BuildMaterial.Pine };
    public static readonly StairBlock PineRailStairs = new("Railed Pine Stair Block", ItemId.PineRailStairs, BlockKind.PineRailStairs0, BlockKind.PineRailStairs6) { Material = BuildMaterial.Pine, Railed = true };

    // ---- Oathstone (Miller, 0.5.1): one of each for each finish, in the order of BuildMaterial.Oathstones
    public static readonly CoreBlock[] OathstoneBlocks = Oath((made, first) => new CoreBlock($"{made.Name} Block", made.FloorA - 4, first) { Material = made });
    public static readonly PlatformBlock[] OathstonePlatforms = Oath((made, first) => new PlatformBlock($"{made.Name} Platform", made.FloorA - 2, first + 1, first + 2) { Material = made });
    public static readonly StairBlock[] OathstoneStairs = Oath((made, first) => new StairBlock($"{made.Name} Stair Block", made.FloorA + 1, first + 3, first + 9) { Material = made });

    static T[] Oath<T>(Func<BuildMaterial, BlockKind, T> make) =>
        BuildMaterial.Oathstones.Select((made, v) => make(made, (BlockKind)((int)BlockKind.OathPolishedBlock + v * 11))).ToArray();

    // ---- Basalt (Miller, 0.5.1)
    public static readonly CoreBlock BasaltPillar = new("Basalt Pillar", ItemId.BasaltPillar, BlockKind.BasaltPillar) { Material = BuildMaterial.Basalt };
    public static readonly PlatformBlock BasaltPlatform = new("Basalt Platform", ItemId.BasaltPlatform, BlockKind.BasaltPlatform, BlockKind.BasaltPlatformLow) { Material = BuildMaterial.Basalt };
    public static readonly StairBlock BasaltStairs = new("Basalt Stair Block", ItemId.BasaltStairs, BlockKind.BasaltStairs0, BlockKind.BasaltStairs6) { Material = BuildMaterial.Basalt };
    public static readonly StairBlock BasaltRailStairs = new("Railed Basalt Stair Block", ItemId.BasaltRailStairs, BlockKind.BasaltRailStairs0, BlockKind.BasaltRailStairs6) { Material = BuildMaterial.Basalt, Railed = true };

    // ---- Torches
    public static readonly TorchBlock Torch = new("Torch", ItemId.Torch, BlockKind.Torch, BlockKind.TorchSide0, BlockKind.TorchOn0) { Light = BlockLight.Lamp };

    // ---- Furniture
    public static readonly CotBlock SimpleCot = new("Simple Cot", ItemId.SimpleCot, BlockKind.SimpleCot0, turns: 3, fourth: BlockKind.SimpleCot3);
    public static readonly StationBlock Workbench = new("Workbench", ItemId.Workbench, CraftStation.Workbench, BlockKind.Workbench0, turns: 3, fourth: BlockKind.Workbench3)
        { HalfLength = IslandWorld.WorkbenchHalfLength, HalfWidth = IslandWorld.WorkbenchHalfWidth, Top = IslandWorld.WorkbenchTop };
    public static readonly StationBlock MasonrySlab = new("Masonry Slab", ItemId.MasonrySlab, CraftStation.MasonrySlab, BlockKind.MasonrySlab0, turns: 3, fourth: BlockKind.MasonrySlab3)
        { Material = BuildMaterial.Stone, HalfLength = IslandWorld.SlabHalfLength, HalfWidth = IslandWorld.SlabHalfWidth, Top = IslandWorld.SlabTop };
    public static readonly OrnamentBlock AetheriumBrazier = new("Aetherium Brazier", ItemId.AetheriumBrazier, BlockKind.AetheriumBrazier0, turns: 8)
        { Material = BuildMaterial.Aetherite, HalfLength = IslandWorld.BrazierRadius, HalfWidth = IslandWorld.BrazierRadius, Top = IslandWorld.BrazierTop, Round = true, Light = BlockLight.Lamp };
    /// <summary>
    /// Aether Crystal (Miller, 0.4.2): a big faceted blue crystal bobbing in a still gold hex ring as wide as a core
    /// block, giving off a gentle blue light. Nothing breaks it.
    /// </summary>
    public static readonly OrnamentBlock AetherCrystal = new("Aether Crystal", ItemId.AetherCrystal, BlockKind.AetherCrystal, turns: 1)
        { Material = BuildMaterial.Aetherite, HalfLength = IslandWorld.BlockRadius, HalfWidth = IslandWorld.BlockRadius, Top = 1f, Round = true, Light = BlockLight.Lamp };
    public static readonly StationBlock StoneKiln = new("Stone Kiln", ItemId.StoneKiln, CraftStation.Kiln, BlockKind.StoneKiln, turns: 1)
        { Material = BuildMaterial.Stone, HalfLength = IslandWorld.KilnRadius, HalfWidth = IslandWorld.KilnRadius, Top = IslandWorld.KilnTop, Round = true };

    // ---- Loose things and plants
    public static readonly LooseBlock Rock = new("Rock", ItemId.Rock, BlockKind.Rock) { Sound = HitSound.Stone };
    public static readonly LooseBlock IncendiumNode = new("Incendium Node", ItemId.None, BlockKind.IncendiumNode) { Hits = 3, BreaksInto = ItemId.Incendium, Light = BlockLight.Glow, Sound = HitSound.Stone };
    /// <summary>Fero Node (Miller, 0.4.4): only a pickaxe breaks it, into 1 to 3 Fero, 2 to 5 rocks and now and then Blood Quartz.</summary>
    public static readonly LooseBlock FeroNode = new("Sky Fero Node", ItemId.None, BlockKind.FeroNode)
        { Hits = 3, BreaksInto = ItemId.Fero, Rocks = (2, 5), Bonus = new BonusDrop(One: 0.20f, Two: 0.05f, ItemId.BloodQuartz), OnlyWith = ToolKind.Pickaxe, Sound = HitSound.Stone };
    /// <summary>Stone Node (Miller, 0.4.4): a pickaxe breaks it into 2 to 5 stone, and one time in six something finer.</summary>
    public static readonly LooseBlock StoneNode = new("Stone Node", ItemId.None, BlockKind.StoneNode, BlockKind.SmallHermitNode, BlockKind.BigHermitNode)
        { Hits = 3, BreaksInto = ItemId.StoneBlock, Pieces = (2, 5), Rocks = (0, 0), Bonus = new BonusDrop(One: 1f / 6f, Two: 0f, ItemId.Fero, ItemId.Incendium, ItemId.BloodQuartz), OnlyWith = ToolKind.Pickaxe, Sound = HitSound.Stone };
    /// <summary>Rope Ladder (Miller, 0.4.4): hung against a wall or a block, and one under another as far down as there is room.</summary>
    public static readonly LadderBlock RopeLadder = new("Rope Ladder", ItemId.RopeLadder, BlockKind.RopeLadder0);
    public static readonly LooseBlock TallGrass = new("Tall Grass", ItemId.None, BlockKind.TallGrass) { BreaksInto = ItemId.Fiber, Rocks = (0, 0) };
    public static readonly PlantBlock GrubRoot = new("Grub Root", ItemId.GrubRoot, BlockKind.GrubRoot);
    public static readonly PlantBlock GrubSprout = new("Grub Root Sprout", ItemId.GrubRootSeeds, BlockKind.GrubSprout);
    public static readonly LooseBlock SporkDroppings = new("Spork Droppings", ItemId.SporkDroppings, BlockKind.SporkDroppings);

    static readonly Catalog<BlockKind, BlockType> Types = new(t => t.Kinds, new BlockType[] {
        OakLog, OakBeam, Torch, Rock, IncendiumNode, OakPlatform, TallGrass, OakPost, OakStairs, SimpleCot, Workbench,
        StonePillar, StonePlatform, StoneStairs, MasonrySlab, StoneKiln, GrubRoot, GrubSprout, OakRailStairs, StoneRailStairs,
        MarblePillar, MarblePlatform, MarbleStairs, MarbleRailStairs, SporkDroppings, AetheritePillar, CosmiumPlatform, AetheriumBrazier, AetherCrystal, FeroNode, StoneNode, RopeLadder, MapleLog, MapleBeam, PineLog, PineBeam,
        MaplePlatform, MapleStairs, MapleRailStairs, PinePlatform, PineStairs, PineRailStairs }
        .Concat(OathstoneBlocks).Concat(OathstonePlatforms).Concat(OathstoneStairs).Concat(new BlockType[] { BasaltPillar, BasaltPlatform, BasaltStairs, BasaltRailStairs }).ToArray());

    /// <summary>The type of a block, or null for None and for values this version doesn't know.</summary>
    public static BlockType? Find(BlockKind kind) => Types.Find(kind);

    public static BlockType Get(BlockKind kind) => Types.Get(kind);

    /// <summary>Every type of block, each once however many ways it turns.</summary>
    public static IEnumerable<BlockType> All => Types.All;

    /// <summary>The furniture that is that crafting station, or null.</summary>
    public static StationBlock? Station(CraftStation station)
    {
        foreach (var t in Types.All) if (t is StationBlock s && s.Station == station) return s;
        return null;
    }
}

/// <summary>
/// Questions asked of a <see cref="BlockKind"/> number as it is stored in the world. Each is answered by the
/// block's <see cref="BlockType"/>; none of them looks at number ranges.
/// </summary>
public static class BlockKindExtensions
{
    /// <summary>Does this block stop you and hold you up (a Core Block)? A torch doesn't.</summary>
    public static bool IsSolid(this BlockKind kind) => BlockCatalog.Find(kind) is CoreBlock;

    /// <summary>Small things that lie or hang on something else and come away when it goes: torches, rocks, ore nodes.</summary>
    public static bool IsLoose(this BlockKind kind) => BlockCatalog.Find(kind) is LooseBlock or TorchBlock;

    /// <summary>A thin floor across the bottom of its cell (see <see cref="PlatformBlock"/>).</summary>
    public static bool IsPlatform(this BlockKind kind) => BlockCatalog.Find(kind) is PlatformBlock;

    /// <summary>
    /// A platform lying on the bottom of its own cell, a quarter thick, so you stand a quarter up (0.4.1). The other
    /// platforms are the top quarter of the cell below the one they are kept in: their top is that cell's floor.
    /// </summary>
    public static bool IsLowPlatform(this BlockKind kind) => BlockCatalog.Find(kind) is PlatformBlock p && kind == p.Low;

    /// <summary>The same platform lying low (on the bottom of its space) or high (in the top quarter of it).</summary>
    public static BlockKind AsPlatform(this BlockKind kind, bool high) =>
        BlockCatalog.Find(kind) is PlatformBlock p ? high ? p.Kind : p.Low : kind;

    /// <summary>A loose thing that just lies there (a rock, an ore node), not a torch.</summary>
    public static bool LiesLoose(this BlockKind kind) => BlockCatalog.Find(kind) is LooseBlock;

    /// <summary>A lump of stone or ore the seed grows (0.4.4): on Rocky islands these grow back.</summary>
    public static bool IsNode(this BlockKind kind) => kind is BlockKind.IncendiumNode or BlockKind.FeroNode || kind.IsStoneNode();

    /// <summary>A Stone Node, or a Stone Hermit passing for one.</summary>
    public static bool IsStoneNode(this BlockKind kind) => kind == BlockKind.StoneNode || kind.HidesHermit();

    /// <summary>Is this Stone Node really a Stone Hermit sitting still?</summary>
    public static bool HidesHermit(this BlockKind kind) => kind is BlockKind.SmallHermitNode or BlockKind.BigHermitNode;

    /// <summary>A ladder hanging in its cell (0.4.4).</summary>
    public static bool IsLadder(this BlockKind kind) => BlockCatalog.Find(kind) is LadderBlock;

    /// <summary>For a ladder: the neighbour (0 to 5) whose side it hangs against. Else -1.</summary>
    public static int LadderSide(this BlockKind kind) => BlockCatalog.Find(kind) is LadderBlock l ? l.TurnOf(kind) : -1;

    public static bool IsTorch(this BlockKind kind) => BlockCatalog.Find(kind) is TorchBlock;

    /// <summary>What a torch hangs on: -1 for the cell under it, else the neighbour (0 to 5) whose side it is fixed to.</summary>
    public static int TorchMount(this BlockKind kind) => BlockCatalog.Find(kind) is TorchBlock t ? t.MountOf(kind) : -1;

    /// <summary>For a torch hung on the block in its own cell: which of that block's sides (0 to 5) it is on. Else -1.</summary>
    public static int TorchFace(this BlockKind kind) => BlockCatalog.Find(kind) is TorchBlock t ? t.FaceOf(kind) : -1;

    public static bool IsStairs(this BlockKind kind) => BlockCatalog.Find(kind) is StairBlock;

    /// <summary>For stairs: the neighbour (0 to 5) they climb toward. Else -1.</summary>
    /// <summary>Stairs with a rail along each side (0.3)?</summary>
    public static bool IsRailedStairs(this BlockKind kind) => BlockCatalog.Find(kind) is StairBlock { Railed: true };

    public static int StairDir(this BlockKind kind) => BlockCatalog.Find(kind) is StairBlock s ? s.TurnOf(kind) : -1;

    /// <summary>The oak stairs that climb toward neighbour <paramref name="dir"/> (0 to 5).</summary>
    public static BlockKind Stairs(int dir) => BlockCatalog.OakStairs.Turned(dir);

    /// <summary>Stairs of the same make as <paramref name="any"/> (oak, stone or marble), climbing toward neighbour <paramref name="dir"/>.</summary>
    public static BlockKind Stairs(BlockKind any, int dir) => (BlockCatalog.Find(any) as StairBlock ?? BlockCatalog.OakStairs).Turned(dir);

    /// <summary>Made of stone: a pickaxe takes it back (0.2.4).</summary>
    public static bool IsStone(this BlockKind kind) => BlockCatalog.Find(kind)?.Stone == true;

    /// <summary>What a block is made of, or null for no block.</summary>
    public static BuildMaterial? Material(this BlockKind kind) => BlockCatalog.Find(kind)?.Material;

    public static bool IsFurniture(this BlockKind kind) => BlockCatalog.Find(kind) is FurnitureBlock;

    public static bool IsCot(this BlockKind kind) => BlockCatalog.Find(kind) is CotBlock;

    /// <summary>How many ways a piece of furniture can be turned: three, or one for the kiln, which is the same all round.</summary>
    public static int FurnitureTurns(this BlockKind kind) => BlockCatalog.Find(kind) is FurnitureBlock f ? f.Turns : 3;

    /// <summary>
    /// Furniture comes in three positions (Miller, 0.2.4: the standard for furniture): the first of a piece's
    /// kinds. None for anything that isn't furniture.
    /// </summary>
    public static BlockKind FurnitureBase(this BlockKind kind) => BlockCatalog.Find(kind) is FurnitureBlock f ? f.Kinds[0] : BlockKind.None;

    /// <summary>For furniture: which way its long side runs, 0 to 2 (0, 60 or 120 degrees round from world east). Else -1.</summary>
    public static int FurnitureAxis(this BlockKind kind) => BlockCatalog.Find(kind) is FurnitureBlock f ? f.TurnOf(kind) : -1;

    /// <summary>For a cot: which way its long side runs (see <see cref="FurnitureAxis"/>). Else -1.</summary>
    public static int CotAxis(this BlockKind kind) => BlockCatalog.Find(kind) is CotBlock c ? c.TurnOf(kind) : -1;

    /// <summary>
    /// A piece of furniture (any of its kinds) turned <paramref name="turn"/> sixths of a turn: it looks the same end
    /// for end, so only three ways differ. None for anything that isn't furniture.
    /// </summary>
    public static BlockKind Furniture(BlockKind any, int turn) => BlockCatalog.Find(any) is FurnitureBlock f ? f.Turned(turn) : BlockKind.None;

    /// <summary>The cot turned <paramref name="turn"/> sixths of a turn.</summary>
    public static BlockKind Cot(int turn) => BlockCatalog.SimpleCot.Turned(turn);

    /// <summary>The crafting station a block is, if any.</summary>
    public static CraftStation StationOf(this BlockKind kind) => BlockCatalog.Find(kind) is StationBlock s ? s.Station : CraftStation.None;

    /// <summary>The block that is that crafting station (the first of its ways).</summary>
    public static BlockKind StationBlock(CraftStation station) => BlockCatalog.Station(station)?.Kinds[0] ?? BlockKind.None;

    /// <summary>The torch hung on side <paramref name="face"/> (0 to 5) of the block in its own cell.</summary>
    public static BlockKind TorchOn(int face) => BlockCatalog.Torch.On(face);

    /// <summary>The torch fixed to the side of the neighbour in direction <paramref name="dir"/> (0 to 5).</summary>
    public static BlockKind SideTorch(int dir) => BlockCatalog.Torch.OnSideOf(dir);
}
