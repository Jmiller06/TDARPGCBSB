using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The block catalogue is complete, agrees with the item catalogue, and keeps the numbers saves use.</summary>
public class BlockCatalogTests
{
    [Fact]
    public void EveryBlockKindHasAnEntry()
    {
        foreach (var kind in Enum.GetValues<BlockKind>())
            if (kind != BlockKind.None) Assert.NotNull(BlockCatalog.Find(kind));
        Assert.Null(BlockCatalog.Find(BlockKind.None));
        Assert.Null(BlockCatalog.Find((BlockKind)250));   // from a newer version: unknown, and nothing solid
        Assert.False(((BlockKind)250).IsSolid());
    }

    [Fact]
    public void ItemsAndBlocksPointAtEachOther()
    {
        foreach (var item in ItemCatalog.All)
            if (item.Places != BlockKind.None) Assert.Equal(item.Id, BlockCatalog.Get(item.Places).Item);
        foreach (var block in BlockCatalog.All)
            if (block.Item != ItemId.None) Assert.True(ItemCatalog.Exists(block.Item));
    }

    [Fact]
    public void TheNumbersSavedIn01StayTheSame()
    {
        // Saves and the network carry these as bytes.
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, new[] {
            BlockKind.None, BlockKind.OakLog, BlockKind.OakBeam, BlockKind.Torch, BlockKind.TorchSide0, BlockKind.TorchSide1, BlockKind.TorchSide2,
            BlockKind.TorchSide3, BlockKind.TorchSide4, BlockKind.TorchSide5, BlockKind.Rock, BlockKind.IncendiumNode }.Select(k => (int)k).ToArray());
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 }, new[] {
            EditKind.RemoveTree, EditKind.PlantSapling, EditKind.GrowTree, EditKind.ChopHit, EditKind.PlaceBlock, EditKind.RemoveBlock,
            EditKind.DigGround, EditKind.FillGround, EditKind.DigHit, EditKind.PlaceWall, EditKind.RemoveWall }.Select(k => (int)k).ToArray());
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 }, new[] {
            TileKind.Sky, TileKind.Grass, TileKind.GrassDark, TileKind.Flowers, TileKind.Dirt, TileKind.Stone, TileKind.Gravel,
            TileKind.IncendiumOre, TileKind.FeroOre, TileKind.Aetherroot }.Select(k => (int)k).ToArray());
        Assert.Equal(20, (int)ItemId.Rock);
        // Added since (appended, never renumbered): 0.2.1 Raw Spam, the Swing effect.
        Assert.Equal(21, (int)ItemId.RawSpam);
        Assert.Equal(12, (int)EditKind.Swing);
        // 0.2.1 Oak Platform.
        Assert.Equal(22, (int)ItemId.OakPlatform);
        Assert.Equal(12, (int)BlockKind.OakPlatform);
        // 0.2.3 Oak Door, its edits and messages.
        Assert.Equal(23, (int)ItemId.OakDoor);
        Assert.Equal(new[] { 13, 14, 15 }, new[] { (int)EditKind.PlaceDoor, (int)EditKind.RemoveDoor, (int)EditKind.SetDoor });
        Assert.Equal(new[] { 18, 19 }, new[] { (int)Driftlanders.Core.Net.Msg.PlaceDoor, (int)Driftlanders.Core.Net.Msg.Door });
        // 0.2.3 tall grass, Fiber, Oak Fence (a kind of wall section) and Oak Post.
        Assert.Equal(new[] { 24, 25, 26 }, new[] { (int)ItemId.Fiber, (int)ItemId.OakFence, (int)ItemId.OakPost });
        Assert.Equal(new[] { 19, 20 }, new[] { (int)BlockKind.TallGrass, (int)BlockKind.OakPost });
        Assert.Equal(1, (int)WallKind.OakFence);
        // 0.2.3 Lush Grass block and grass sprouts.
        Assert.Equal(27, (int)ItemId.LushGrassBlock);
        Assert.Equal(16, (int)EditKind.SproutGrass);
        // 0.2.3 Oak Fence Gate (a kind of door).
        Assert.Equal(28, (int)ItemId.OakFenceGate);
        Assert.Equal(new[] { 0, 1 }, new[] { (int)DoorKind.OakDoor, (int)DoorKind.OakFenceGate });
        // 0.2.3 Oak Floor, its edits and message.
        Assert.Equal(29, (int)ItemId.OakFloor);
        Assert.Equal(new[] { 17, 18 }, new[] { (int)EditKind.PlaceFloor, (int)EditKind.RemoveFloor });
        Assert.Equal(20, (int)Driftlanders.Core.Net.Msg.PlaceFloor);
        // 0.2.3 Wood Window Frame (a kind of wall section).
        Assert.Equal(30, (int)ItemId.WoodWindowFrame);
        Assert.Equal(2, (int)WallKind.WoodWindowFrame);
        // 0.2.3 Oak Stairs: six blocks, one for each way they climb.
        Assert.Equal(31, (int)ItemId.OakStairs);
        Assert.Equal(new[] { 21, 26 }, new[] { (int)BlockKind.OakStairs0, (int)BlockKind.OakStairs5 });
        Assert.Equal(21, (int)Driftlanders.Core.Net.Msg.PlaceStairs);
        Assert.Equal(22, (int)Driftlanders.Core.Net.Msg.PlaceWallStairs);
        Assert.Equal(32, (int)ItemId.OakWallStairs);
        Assert.Equal(new[] { 19, 20 }, new[] { (int)EditKind.PlaceWallStairs, (int)EditKind.RemoveWallStairs });
        // 0.2.3 Doom Core and the Doom Dropper.
        Assert.Equal(33, (int)ItemId.DoomCore);
        Assert.Equal(2, (int)Driftlanders.Core.Sim.MobKind.DoomDropper);
        // 0.2.4 Simple Cot (Furniture): three blocks, one for each way it lies; lying down on it; the dawn after sleeping.
        Assert.Equal(34, (int)ItemId.SimpleCot);
        Assert.Equal(new[] { 27, 29 }, new[] { (int)BlockKind.SimpleCot0, (int)BlockKind.SimpleCot2 });
        Assert.Equal(26, (int)Driftlanders.Core.Net.Msg.Sleep);
        Assert.Equal(27, (int)Driftlanders.Core.Net.Msg.Respawn);
        Assert.Equal(3, (int)Driftlanders.Core.Sim.PlayerMode.Dead);
        Assert.Equal(21, (int)EditKind.Dawn);
        // 0.2.4 Workbench (Furniture, a crafting station).
        Assert.Equal(35, (int)ItemId.Workbench);
        Assert.Equal(new[] { 30, 32 }, new[] { (int)BlockKind.Workbench0, (int)BlockKind.Workbench2 });
        Assert.Equal(1, (int)CraftStation.Workbench);
        // 0.2.4 stone and the kiln.
        Assert.Equal(new[] { 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46 }, new[] { ItemId.StonePillar, ItemId.StoneBrick, ItemId.StonePlatform, ItemId.StoneFloor,
            ItemId.StoneWall, ItemId.StoneStairs, ItemId.MasonrySlab, ItemId.StoneKiln, ItemId.Charcoal, ItemId.FeroIngot, ItemId.CookedSpam }.Select(i => (int)i).ToArray());
        Assert.Equal(new[] { 33, 34, 35, 40, 41, 43, 44 }, new[] { BlockKind.StonePillar, BlockKind.StonePlatform, BlockKind.StoneStairs0, BlockKind.StoneStairs5,
            BlockKind.MasonrySlab0, BlockKind.MasonrySlab2, BlockKind.StoneKiln }.Select(b => (int)b).ToArray());
        Assert.Equal(new[] { 2, 3 }, new[] { (int)CraftStation.MasonrySlab, (int)CraftStation.Kiln });
        Assert.Equal(3, (int)WallKind.StoneWall);
        Assert.Equal(new[] { 22, 23 }, new[] { (int)EditKind.KilnFuel, (int)EditKind.KilnPuff });
        Assert.Equal(28, (int)Driftlanders.Core.Net.Msg.Kiln);
        Assert.Equal(0x40, (int)WorldEdits.StoneFloorBit);
        // 0.2.4 Grub Roots and Spork breeding.
        Assert.Equal(new[] { 47, 48, 49 }, new[] { (int)ItemId.GrubRoot, (int)ItemId.GrilledGrubRoot, (int)ItemId.GrubRootSeeds });
        Assert.Equal(new[] { 45, 46 }, new[] { (int)BlockKind.GrubRoot, (int)BlockKind.GrubSprout });
        Assert.Equal(24, (int)EditKind.GrubSprout);
        Assert.Equal(29, (int)Driftlanders.Core.Net.Msg.FeedMob);
        // 0.3 railed stairs.
        Assert.Equal(new[] { 50, 51 }, new[] { (int)ItemId.OakRailStairs, (int)ItemId.StoneRailStairs });
        Assert.Equal(new[] { 47, 52, 53, 58 }, new[] { BlockKind.OakRailStairs0, BlockKind.OakRailStairs5, BlockKind.StoneRailStairs0, BlockKind.StoneRailStairs5 }.Select(k => (int)k).ToArray());
        // 0.3.1 hoes and Tilled Soil.
        Assert.Equal(new[] { 52, 53 }, new[] { (int)ItemId.StoneHoe, (int)ItemId.FeroHoe });
        Assert.Equal(10, (int)TileKind.TilledSoil);
        Assert.Equal(4, (int)ToolKind.Hoe);
        // 0.3.2 Night Grablins.
        Assert.Equal(54, (int)ItemId.GrablinFur);
        Assert.Equal(3, (int)Driftlanders.Core.Sim.MobKind.Grablin);
        Assert.Equal(new[] { 13, 20 }, new[] { (int)Driftlanders.Core.Sim.MobAct.Seek, (int)Driftlanders.Core.Sim.MobAct.Poof });
        // 0.3.3 equipment.
        Assert.Equal(55, (int)ItemId.GrablinFurCloak);
        Assert.Equal(new[] { 56, 57, 58 }, new[] { (int)ItemId.SporkLeather, (int)ItemId.LeatherTunic, (int)ItemId.LeatherTrousers });
        Assert.Equal(59, (int)ItemId.GrablinFurHat);
        Assert.Equal(60, (int)ItemId.SurvivorBoots);
        // 0.3.3 marble.
        Assert.Equal(new[] { 61, 62, 63, 64, 65, 66, 67, 68 }, new[] { ItemId.MarbleBlock, ItemId.MarblePillar, ItemId.MarbleBrick, ItemId.MarblePlatform, ItemId.MarbleFloor, ItemId.MarbleWall, ItemId.MarbleStairs, ItemId.MarbleRailStairs }.Select(i => (int)i).ToArray());
        Assert.Equal(11, (int)TileKind.Marble);
        Assert.Equal(4, (int)WallKind.MarbleWall);
        Assert.Equal(new[] { 70, 71, 72, 79, 80, 87 }, new[] { BlockKind.MarblePillar, BlockKind.MarblePlatform, BlockKind.MarbleStairs0, BlockKind.MarbleStairs7, BlockKind.MarbleRailStairs0, BlockKind.MarbleRailStairs7 }.Select(k => (int)k).ToArray());
        Assert.Equal(1, (int)MaterialClass.LowQualityLeather);
        Assert.Equal(30, (int)Driftlanders.Core.Net.Msg.Equip);
        Assert.Equal(new[] { 0, 4, 6, 7, 8 }, new[] { EquipSlot.Head, EquipSlot.Back, EquipSlot.Ring1, EquipSlot.Ring2, EquipSlot.Neck }.Select(k => (int)k).ToArray());
        Assert.Equal(new[] { 69, 70 }, new[] { (int)ItemId.SporkDroppings, (int)ItemId.Fertilizer });   // 0.3.3
        Assert.Equal(71, (int)ItemId.Aetherite);   // 0.4.2
        Assert.Equal(13, (int)TileKind.Aetherite);
        Assert.Equal(72, (int)ItemId.AetheritePillar);
        Assert.Equal(92, (int)BlockKind.AetheritePillar);
        Assert.Equal(26, (int)EditKind.Shimmer);
        Assert.Equal(new[] { 73, 74 }, new[] { (int)ItemId.CosmiumPlatform, (int)ItemId.CosmiumFloor });
        Assert.Equal(new[] { 93, 94 }, new[] { (int)BlockKind.CosmiumPlatform, (int)BlockKind.CosmiumPlatformLow });
        Assert.Equal(0xC0, (int)WorldEdits.CosmiumFloorBits);
        Assert.Equal(75, (int)ItemId.AetheriumBrazier);
        Assert.Equal(new[] { 95, 102 }, new[] { (int)BlockKind.AetheriumBrazier0, (int)BlockKind.AetheriumBrazier7 });
        Assert.Equal(new[] { 76, 77, 78, 79 }, new[] { (int)ItemId.OakFloorA, (int)ItemId.StoneFloorA, (int)ItemId.MarbleFloorA, (int)ItemId.CosmiumFloorA });
        Assert.Equal(80, (int)ItemId.AetherCrystal);
        Assert.Equal(103, (int)BlockKind.AetherCrystal);
        // 0.4.4 Fero Node, Blood Quartz.
        Assert.Equal(104, (int)BlockKind.FeroNode);
        Assert.Equal(81, (int)ItemId.BloodQuartz);
        // 0.4.4 Stone Node, Stone Hermit and its meat.
        Assert.Equal(new[] { 105, 106, 107 }, new[] { (int)BlockKind.StoneNode, (int)BlockKind.SmallHermitNode, (int)BlockKind.BigHermitNode });
        Assert.Equal(new[] { 82, 83 }, new[] { (int)ItemId.RawHermitMeat, (int)ItemId.CookedHermitMeat });
        Assert.Equal(5, (int)Driftlanders.Core.Sim.MobKind.StoneHermit);
        Assert.Equal(new[] { 22, 23, 24 }, new[] { (int)Driftlanders.Core.Sim.MobAct.Rise, (int)Driftlanders.Core.Sim.MobAct.Scuttle, (int)Driftlanders.Core.Sim.MobAct.Snap });
        // 0.4.4 Rope Ladder.
        Assert.Equal(84, (int)ItemId.RopeLadder);
        Assert.Equal(new[] { 108, 109, 110, 111, 112, 113 }, BlockCatalog.RopeLadder.Kinds.Select(k => (int)k).ToArray());
        Assert.Equal(152, (int)ItemId.SimpleAxe);   // 0.5.2
        Assert.Equal(Enumerable.Range(0, 153).ToArray(), Enum.GetValues<ItemId>().Select(i => (int)i).OrderBy(i => i).ToArray());
    }

    [Fact]
    public void BlocksBehaveAsTheyDidBeforeTheCatalogue()
    {
        Assert.True(BlockKind.OakLog.IsSolid() && BlockKind.OakBeam.IsSolid());
        Assert.False(BlockKind.Torch.IsSolid() || BlockKind.Rock.IsSolid() || BlockKind.IncendiumNode.IsSolid() || BlockKind.None.IsSolid());
        Assert.True(BlockKind.Torch.IsLoose() && BlockKind.TorchSide3.IsLoose() && BlockKind.Rock.IsLoose() && BlockKind.IncendiumNode.IsLoose());
        Assert.False(BlockKind.OakLog.IsLoose() || BlockKind.None.IsLoose());
        // A platform is neither a solid block nor a loose thing that falls off when its support goes.
        Assert.True(BlockKind.OakPlatform.IsPlatform());
        Assert.False(BlockKind.OakPlatform.IsSolid() || BlockKind.OakPlatform.IsLoose() || BlockKind.OakLog.IsPlatform());
        Assert.True(BlockKind.Torch.IsTorch() && BlockKind.TorchSide0.IsTorch() && BlockKind.TorchSide5.IsTorch());
        Assert.False(BlockKind.Rock.IsTorch() || BlockKind.OakBeam.IsTorch());
        Assert.Equal(ItemId.OakLog, ItemCatalog.ItemFor(BlockKind.OakLog));
        Assert.Equal(ItemId.OakBeam, ItemCatalog.ItemFor(BlockKind.OakBeam));
        Assert.Equal(ItemId.Torch, ItemCatalog.ItemFor(BlockKind.TorchSide4));
        Assert.Equal(ItemId.Rock, ItemCatalog.ItemFor(BlockKind.Rock));
        Assert.Equal(ItemId.None, ItemCatalog.ItemFor(BlockKind.IncendiumNode));
        Assert.Equal(ItemId.None, ItemCatalog.ItemFor(BlockKind.None));
    }
}
