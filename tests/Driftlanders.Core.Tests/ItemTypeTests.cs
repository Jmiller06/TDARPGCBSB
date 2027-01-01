using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class ItemTypeTests
{
    /// <summary>The item table as it stood in 0.2.4: id, name, category, places, placeable, consumable, fills, tool, speed, damage, heals.</summary>
    static readonly (ItemId Id, string Name, ItemCategory Category, BlockKind Places, bool Placeable, bool Consumable, TileKind Fills, ToolKind Tool, float Speed, int Damage, int Heals)[] In024 =
    {
        (ItemId.DriftersHatchet, "Drifter's Hatchet", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Axe, 1f, ItemCatalog.HatchetDamage, 0),
        (ItemId.SimpleAxe, "Simple Axe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Axe, 1f, ItemCatalog.HatchetDamage, 0),   // 0.5.2
        (ItemId.SimpleShovel, "Simple Spade", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Shovel, 1f, 0, 0),
        (ItemId.SimplePickaxe, "Simple Pickaxe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Pickaxe, 1f, ItemCatalog.PickaxeDamage, 0),
        (ItemId.FeroAxe, "Sky Ferium Axe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Axe, ItemCatalog.FeroSpeed, ItemCatalog.FeroHatchetDamage, 0),
        (ItemId.FeroShovel, "Sky Ferium Spade", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Shovel, ItemCatalog.FeroSpeed, 0, 0),
        (ItemId.StoneHoe, "Stone Hoe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Hoe, 1f, 0, 0),   // 0.3.1
        (ItemId.FeroHoe, "Sky Ferium Hoe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Hoe, 1f, 0, 0),
        (ItemId.FeroPickaxe, "Sky Ferium Pickaxe", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.Pickaxe, ItemCatalog.FeroSpeed, ItemCatalog.FeroPickaxeDamage, 0),
        (ItemId.OakLog, "Oak Log", ItemCategory.Material, BlockKind.OakLog, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakBeam, "Oak Beam", ItemCategory.Material, BlockKind.OakBeam, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakPlanks, "Oak Planks", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakWall, "Oak Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakPlatform, "Oak Platform", ItemCategory.Material, BlockKind.OakPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakDoor, "Oak Door", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakFence, "Oak Fence", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakFenceGate, "Oak Fence Gate", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakFloor, "Oak Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.WoodWindowFrame, "Wood Window Frame", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakStairs, "Oak Stair Block", ItemCategory.Material, BlockKind.OakStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakWallStairs, "Oak Wall Stairs", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.SimpleCot, "Simple Cot", ItemCategory.Furniture, BlockKind.SimpleCot0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Workbench, "Workbench", ItemCategory.Furniture, BlockKind.Workbench0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MasonrySlab, "Masonry Slab", ItemCategory.Furniture, BlockKind.MasonrySlab0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneKiln, "Stone Kiln", ItemCategory.Furniture, BlockKind.StoneKiln, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StonePillar, "Stone Pillar", ItemCategory.Material, BlockKind.StonePillar, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneBrick, "Stone Brick", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StonePlatform, "Stone Platform", ItemCategory.Material, BlockKind.StonePlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneFloor, "Stone Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneWall, "Stone Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneStairs, "Stone Stair Block", ItemCategory.Material, BlockKind.StoneStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        // Added in 0.3 (railed stairs), in their place in the catalogue.
        (ItemId.OakRailStairs, "Railed Oak Stair Block", ItemCategory.Material, BlockKind.OakRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneRailStairs, "Railed Stone Stair Block", ItemCategory.Material, BlockKind.StoneRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarblePillar, "Marble Pillar", ItemCategory.Material, BlockKind.MarblePillar, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleBrick, "Marble Brick", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarblePlatform, "Marble Platform", ItemCategory.Material, BlockKind.MarblePlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleFloor, "Marble Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleWall, "Marble Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleStairs, "Marble Stair Block", ItemCategory.Material, BlockKind.MarbleStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleRailStairs, "Railed Marble Stair Block", ItemCategory.Material, BlockKind.MarbleRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Charcoal, "Charcoal", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.FeroIngot, "Sky Ferium", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.CookedSpam, "Cooked Spam", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 10),
        (ItemId.OakPost, "Wooden Post", ItemCategory.Material, BlockKind.OakPost, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Fiber, "Fiber", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Stick, "Stick", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Torch, "Torch", ItemCategory.Material, BlockKind.Torch, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.GrassBlock, "Grass Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.Grass, ToolKind.None, 1f, 0, 0),
        (ItemId.LushGrassBlock, "Lush Grass", ItemCategory.Material, BlockKind.None, true, false, TileKind.GrassDark, ToolKind.None, 1f, 0, 0),
        (ItemId.DirtBlock, "Dirt Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.Dirt, ToolKind.None, 1f, 0, 0),
        (ItemId.Gravel, "Gravel", ItemCategory.Material, BlockKind.None, true, false, TileKind.Gravel, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneBlock, "Stone Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.Stone, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleBlock, "Marble Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.Marble, ToolKind.None, 1f, 0, 0),
        (ItemId.Rock, "Rock", ItemCategory.Material, BlockKind.Rock, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Incendium, "Incendium", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Fero, "Sky Fero", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.GrablinFur, "Grablin Fur", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.GrablinFurCloak, "Grablin Fur Cloak", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),   // 0.3.3
        (ItemId.GrablinFurHat, "Grablin Fur Hat", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.SurvivorBoots, "Survivor Boots", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.LeatherTunic, "Leather Tunic", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.LeatherTrousers, "Leather Trousers", ItemCategory.Tool, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.SporkLeather, "Spork Leather", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.DoomCore, "Doom Core", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.RawSpam, "Raw Spam", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 5),
        (ItemId.GrubRoot, "Grub Root", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 2),
        (ItemId.GrilledGrubRoot, "Grilled Grub Root", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 5),
        (ItemId.GrubRootSeeds, "Grub Root Seeds", ItemCategory.Seed, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OakAcorn, "Oak Acorn", ItemCategory.Seed, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        // 0.3.3
        (ItemId.SporkDroppings, "Spork Droppings", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Fertilizer, "Fertilizer", ItemCategory.Seed, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        // Added since 0.2.4 (appended): Aetherite (0.4.2).
        (ItemId.Aetherite, "Aetherite", ItemCategory.Material, BlockKind.None, true, false, TileKind.Aetherite, ToolKind.None, 1f, 0, 0),
        (ItemId.AetheritePillar, "Aetherite Pillar", ItemCategory.Material, BlockKind.AetheritePillar, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.CosmiumPlatform, "Cosmium Platform", ItemCategory.Material, BlockKind.CosmiumPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.CosmiumFloor, "Cosmium Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.AetheriumBrazier, "Aetherium Brazier", ItemCategory.Furniture, BlockKind.AetheriumBrazier0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        // Floor A (0.4.2); the floors above became Floor B.
        (ItemId.OakFloorA, "Oak Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.StoneFloorA, "Stone Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MarbleFloorA, "Marble Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.CosmiumFloorA, "Cosmium Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.AetherCrystal, "Aether Crystal", ItemCategory.Furniture, BlockKind.AetherCrystal, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BloodQuartz, "Blood Quartz", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),   // 0.4.4
        (ItemId.RawHermitMeat, "Raw Hermit Meat", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 3),
        (ItemId.CookedHermitMeat, "Cooked Hermit Meat", ItemCategory.Material, BlockKind.None, false, true, TileKind.Sky, ToolKind.None, 1f, 0, 15),
        (ItemId.RopeLadder, "Rope Ladder", ItemCategory.Material, BlockKind.RopeLadder0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleLog, "Maple Log", ItemCategory.Material, BlockKind.MapleLog, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleBeam, "Maple Beam", ItemCategory.Material, BlockKind.MapleBeam, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleSeed, "Maple Seed", ItemCategory.Seed, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineLog, "Pine Log", ItemCategory.Material, BlockKind.PineLog, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineBeam, "Pine Beam", ItemCategory.Material, BlockKind.PineBeam, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.Pinecone, "Pinecone", ItemCategory.Seed, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MaplePlanks, "Maple Planks", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleWall, "Maple Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MaplePlatform, "Maple Platform", ItemCategory.Material, BlockKind.MaplePlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleDoor, "Maple Door", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleFence, "Maple Fence", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleFenceGate, "Maple Fence Gate", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleFloor, "Maple Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleFloorA, "Maple Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleStairs, "Maple Stair Block", ItemCategory.Material, BlockKind.MapleStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleWallStairs, "Maple Wall Stairs", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.MapleRailStairs, "Railed Maple Stair Block", ItemCategory.Material, BlockKind.MapleRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PinePlanks, "Pine Planks", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineWall, "Pine Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PinePlatform, "Pine Platform", ItemCategory.Material, BlockKind.PinePlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineDoor, "Pine Door", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineFence, "Pine Fence", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineFenceGate, "Pine Fence Gate", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineFloor, "Pine Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineFloorA, "Pine Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineStairs, "Pine Stair Block", ItemCategory.Material, BlockKind.PineStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineWallStairs, "Pine Wall Stairs", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.PineRailStairs, "Railed Pine Stair Block", ItemCategory.Material, BlockKind.PineRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        // Oathstone (0.5.1): six pieces for each of four finishes.
        (ItemId.OathPolishedBlock, "Polished Oathstone Block", ItemCategory.Material, BlockKind.OathPolishedBlock, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedWall, "Polished Oathstone Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedPlatform, "Polished Oathstone Platform", ItemCategory.Material, BlockKind.OathPolishedPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedFloor, "Polished Oathstone Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedFloorA, "Polished Oathstone Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedStairs, "Polished Oathstone Stair Block", ItemCategory.Material, BlockKind.OathPolishedStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickBlock, "Oathstone Brick Block", ItemCategory.Material, BlockKind.OathBrickBlock, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickWall, "Oathstone Brick Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickPlatform, "Oathstone Brick Platform", ItemCategory.Material, BlockKind.OathBrickPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickFloor, "Oathstone Brick Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickFloorA, "Oathstone Brick Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickStairs, "Oathstone Brick Stair Block", ItemCategory.Material, BlockKind.OathBrickStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexBlock, "Oathstone Hex Brick Block", ItemCategory.Material, BlockKind.OathHexBlock, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexWall, "Oathstone Hex Brick Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexPlatform, "Oathstone Hex Brick Platform", ItemCategory.Material, BlockKind.OathHexPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexFloor, "Oathstone Hex Brick Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexFloorA, "Oathstone Hex Brick Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexStairs, "Oathstone Hex Brick Stair Block", ItemCategory.Material, BlockKind.OathHexStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleBlock, "Cobbled Oathstone Block", ItemCategory.Material, BlockKind.OathCobbleBlock, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleWall, "Cobbled Oathstone Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobblePlatform, "Cobbled Oathstone Platform", ItemCategory.Material, BlockKind.OathCobblePlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleFloor, "Cobbled Oathstone Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleFloorA, "Cobbled Oathstone Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleStairs, "Cobbled Oathstone Stair Block", ItemCategory.Material, BlockKind.OathCobbleStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.OathPolishedGround, "Polished Oathstone Terrain Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.OathPolished, ToolKind.None, 1f, 0, 0),
        (ItemId.OathBrickGround, "Oathstone Brick Terrain Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.OathBrick, ToolKind.None, 1f, 0, 0),
        (ItemId.OathHexGround, "Oathstone Hex Brick Terrain Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.OathHex, ToolKind.None, 1f, 0, 0),
        (ItemId.OathCobbleGround, "Cobbled Oathstone Terrain Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.OathCobble, ToolKind.None, 1f, 0, 0),
        // Basalt (0.5.1).
        (ItemId.BasaltBlock, "Basalt Block", ItemCategory.Material, BlockKind.None, true, false, TileKind.Basalt, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltPillar, "Basalt Pillar", ItemCategory.Material, BlockKind.BasaltPillar, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltBrick, "Basalt Brick", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltPlatform, "Basalt Platform", ItemCategory.Material, BlockKind.BasaltPlatform, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltFloor, "Basalt Floor B", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltFloorA, "Basalt Floor A", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltWall, "Basalt Wall", ItemCategory.Material, BlockKind.None, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltStairs, "Basalt Stair Block", ItemCategory.Material, BlockKind.BasaltStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.BasaltRailStairs, "Railed Basalt Stair Block", ItemCategory.Material, BlockKind.BasaltRailStairs0, true, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
        (ItemId.DeepFero, "Fero", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),   // 0.5.1: Fero from under the ground; 12 and 45 became Sky Fero and Sky Ferium
        (ItemId.Ferium, "Ferium", ItemCategory.Material, BlockKind.None, false, false, TileKind.Sky, ToolKind.None, 1f, 0, 0),
    };

    [Fact]
    public void EveryItemSaysWhatItSaidIn024()
    {
        int i = 0;
        foreach (var item in ItemCatalog.All)
        {
            var was = In024[i++];
            Assert.Equal(was.Id, item.Id);   // same order too: the inventory lists items in it
            Assert.Equal(was.Name, item.Name);
            Assert.Equal(was.Category, item.Category);
            Assert.Equal(was.Places, item.Places);
            Assert.Equal(was.Placeable, item.IsPlaceable);
            Assert.Equal(was.Consumable, item.IsConsumable);
            Assert.Equal(was.Fills, item.Fills);
            Assert.Equal(was.Tool, item.Tool);
            Assert.Equal(was.Speed, item.Speed);
            Assert.Equal(was.Damage, item.Damage);
            Assert.Equal(was.Heals, item.Heals);
        }
        Assert.Equal(In024.Length, i);
    }

    [Fact]
    public void FamiliesAreTheirClasses()
    {
        Assert.IsType<AxeItem>(ItemCatalog.Get(ItemId.FeroAxe));
        Assert.IsAssignableFrom<DiggingToolItem>(ItemCatalog.Get(ItemId.SimpleShovel));
        Assert.Same(BuildMaterial.Stone, ((ToolItem)ItemCatalog.Get(ItemId.FeroPickaxe)).TakesBack);
        Assert.Null(((ToolItem)ItemCatalog.Get(ItemId.FeroShovel)).TakesBack);
        Assert.Same(BlockCatalog.StoneKiln, ((BlockItem)ItemCatalog.Get(ItemId.StoneKiln)).Block);
        Assert.IsAssignableFrom<SeedItem>(ItemCatalog.Get(ItemId.GrubRootSeeds));
        foreach (var item in ItemCatalog.All)
            if (item is BlockItem b) Assert.Equal(item.Id, b.Block.Item);   // the block comes back as the item that places it
    }

    [Fact]
    public void WallsDoorsAndFloorsFindTheirItemsBothWays()
    {
        foreach (var kind in Enum.GetValues<WallKind>())
            Assert.Equal(kind, Driftlanders.Core.Sim.ItemUse.WallKindOf(Driftlanders.Core.Sim.ItemUse.WallItem(kind)));
        foreach (var kind in Enum.GetValues<DoorKind>())
            Assert.Equal(kind, Driftlanders.Core.Sim.ItemUse.DoorKindOf(Driftlanders.Core.Sim.ItemUse.DoorItem(kind)));
        Assert.Null(Driftlanders.Core.Sim.ItemUse.WallKindOf(ItemId.OakLog));
        Assert.True(Driftlanders.Core.Sim.ItemUse.IsFloorItem(ItemId.StoneFloor));
        Assert.False(Driftlanders.Core.Sim.ItemUse.IsFloorItem(ItemId.OakPlatform));
        foreach (var m in BuildMaterial.All) Assert.Same(m, ((FloorItem)ItemCatalog.Get(m.Floor)).Material);
    }
}
