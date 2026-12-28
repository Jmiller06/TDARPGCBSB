using System;
using System.Linq;
using Driftlanders.Core;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class CatalogTests
{
    sealed record Thing(int Id, string Name);

    [Fact]
    public void FindsByKeyAndKeepsTheOrderWritten()
    {
        var c = new Catalog<int, Thing>(t => t.Id, new Thing(3, "c"), new Thing(1, "a"), new Thing(2, "b"));
        Assert.Equal("a", c.Get(1).Name);
        Assert.Null(c.Find(9));
        Assert.True(c.Has(2));
        Assert.False(c.Has(9));
        Assert.Equal(new[] { 3, 1, 2 }, c.All.Select(t => t.Id));
        Assert.Equal(3, c.Count);
    }

    [Fact]
    public void AKeyListedTwiceIsRefused() =>
        Assert.Throws<ArgumentException>(() => new Catalog<int, Thing>(t => t.Id, new Thing(1, "a"), new Thing(1, "b")));

    [Fact]
    public void TheGameCatalogsCoverTheirEnums()
    {
        foreach (var id in Enum.GetValues<ItemId>()) if (id != ItemId.None) Assert.True(ItemCatalog.Exists(id), id.ToString());
        foreach (var kind in Enum.GetValues<BlockKind>()) if (kind != BlockKind.None) Assert.NotNull(BlockCatalog.Find(kind));
        Assert.Equal(RecipeCatalog.All.Count, RecipeCatalog.All.Select(r => r.Id).Distinct().Count());
        for (int i = 0; i < RecipeCatalog.All.Count; i++) Assert.Equal(i + 1, RecipeCatalog.All[i].Id);   // book order is id order
    }
}

public class BlockTypeTests
{
    [Fact]
    public void EveryKindBelongsToOneTypeAndTurnsRoundTrip()
    {
        int kinds = 0;
        foreach (var type in BlockCatalog.All)
        {
            Assert.Equal(type.Turns, type.Kinds.Count);
            for (int turn = 0; turn < type.Turns; turn++)
            {
                var kind = type.Turned(turn);
                Assert.Same(type, BlockCatalog.Find(kind));
                Assert.Equal(turn, type.TurnOf(kind));
                kinds++;
            }
            Assert.Equal(type.Kinds[0], type.Turned(type.Turns));    // turns wrap
            Assert.Equal(type.Kinds[^1], type.Turned(-1));
            Assert.Equal(-1, type.TurnOf(BlockKind.None));
        }
        Assert.Equal(Enum.GetValues<BlockKind>().Length - 1, kinds);
    }

    [Fact]
    public void FamiliesAreTheirClasses()
    {
        Assert.IsType<CoreBlock>(BlockCatalog.Get(BlockKind.OakLog));
        Assert.IsType<CoreBlock>(BlockCatalog.Get(BlockKind.OakBeam));
        Assert.IsType<CoreBlock>(BlockCatalog.Get(BlockKind.StonePillar));
        Assert.IsType<CoreBlock>(BlockCatalog.Get(BlockKind.OakPost));
        Assert.IsType<StairBlock>(BlockCatalog.Get(BlockKind.StoneStairs4));
        Assert.IsType<TorchBlock>(BlockCatalog.Get(BlockKind.TorchOn3));
        Assert.IsAssignableFrom<FurnitureBlock>(BlockCatalog.Get(BlockKind.SimpleCot2));
        Assert.IsAssignableFrom<LooseBlock>(BlockCatalog.Get(BlockKind.GrubSprout));
        Assert.Equal(CraftStation.Kiln, ((StationBlock)BlockCatalog.Get(BlockKind.StoneKiln)).Station);
    }

    [Fact]
    public void TheOldNumberRangesStillAnswerTheSame()
    {
        // What the range checks of 0.2.4 gave, kind by kind.
        foreach (var kind in Enum.GetValues<BlockKind>())
        {
            int k = (int)kind;
            Assert.Equal(k is >= 4 and <= 9 ? k - 4 : -1, kind.TorchMount());
            Assert.Equal(k is >= 13 and <= 18 ? k - 13 : -1, kind.TorchFace());
            Assert.Equal(k is 3 or >= 4 and <= 9 or >= 13 and <= 18, kind.IsTorch());
            Assert.Equal(k is >= 21 and <= 26 ? k - 21 : k is >= 35 and <= 40 ? k - 35 : k is >= 47 and <= 58 ? (k - 47) % 6 : k is >= 59 and <= 66 ? 6 + (k - 59) % 2 : k is >= 72 and <= 87 ? (k - 72) % 8 : k is >= 120 and <= 135 ? (k - 120) % 8 : k is >= 138 and <= 153 ? (k - 138) % 8 : k is >= 154 and <= 197 && (k - 154) % 11 >= 3 ? (k - 154) % 11 - 3 : k is >= 201 and <= 216 ? (k - 201) % 8 : -1, kind.StairDir());   // 201 to 216: basalt stairs and railed basalt stairs, 0.5.1   // 154 on: Oathstone, eleven kinds a finish (block, platform high and low, stairs eight ways), 0.5.1   // 120 to 135, 138 to 153: maple and pine stairs, 0.4.4   // 72 to 87: marble stairs and railed marble stairs, 0.3.3   // 0.3: 47 to 58 railed stairs, 59 to 66 climbing east and west
            Assert.Equal(k is >= 27 and <= 29 or 67, kind.IsCot());
            Assert.Equal(k is >= 27 and <= 29 ? k - 27 : k is >= 30 and <= 32 ? k - 30 : k is >= 41 and <= 43 ? k - 41 : k == 44 ? 0 : k is >= 67 and <= 69 ? 3 : k is >= 95 and <= 102 ? k - 95 : k == 103 ? 0 : -1, kind.FurnitureAxis());   // 103: Aether Crystal, one way, 0.4.2   // 95 to 102: Aetherium Brazier, eight facings, 0.4.2   // 67 to 69: the fourth way, 0.3
            Assert.Equal(k is >= 30 and <= 32 or 68 ? CraftStation.Workbench : k is >= 41 and <= 43 or 69 ? CraftStation.MasonrySlab : k == 44 ? CraftStation.Kiln : CraftStation.None, kind.StationOf());
            Assert.Equal(k is 1 or 2 or 20 or 33 or 70 or 92 or >= 114 and <= 117 || k is >= 154 and <= 197 && (k - 154) % 11 == 0 || k == 198, kind.IsSolid());   // 114 to 117: Maple and Pine Log and Beam, 0.4.4   // 92: Aetherite Pillar, 0.4.2
            Assert.Equal(k is 12 or 34 or 71 or >= 89 and <= 91 or 93 or 94 or 118 or 119 or 136 or 137 || k is >= 154 and <= 197 && (k - 154) % 11 is 1 or 2 || k is 199 or 200, kind.IsPlatform());   // 118, 119, 136, 137: maple and pine, 0.4.4   // 93, 94: Cosmium, 0.4.2   // 89 to 91: low platforms, 0.4.1
            Assert.Equal(k is 10 or 11 or 19 or 45 or 46 or 88 or >= 104 and <= 107, kind.LiesLoose());   // 105 to 107: Stone Node, 0.4.4   // 104: Fero Node, 0.4.4   // 88: Spork Droppings, 0.3.3
            Assert.Equal(k >= 33 && k <= 44 || k >= 53 && k <= 58 || k is 61 or 62 or 65 or 66 or 69 || k >= 70 && k <= 87 || k is 90 or 91 || k >= 198 && k <= 216, kind.IsStone());   // 198 to 216: basalt, 0.5.1   // marble counts as stone: a pickaxe takes it back
        }
        for (int d = -6; d < 12; d++)
        {
            // Since 0.3 stairs turn eight ways (6 and 7 due east and west) and cots four (3 end on).
            int s8 = ((d % 8) + 8) % 8, c4 = ((d % 4) + 4) % 4;
            Assert.Equal((BlockKind)(s8 < 6 ? 21 + s8 : 59 + s8 - 6), BlockKindExtensions.Stairs(d));
            Assert.Equal((BlockKind)(s8 < 6 ? 35 + s8 : 61 + s8 - 6), BlockKindExtensions.Stairs(BlockKind.StoneStairs2, d));
            Assert.Equal((BlockKind)(c4 < 3 ? 27 + c4 : 67), BlockKindExtensions.Cot(d));
            Assert.Equal(BlockKind.StoneKiln, BlockKindExtensions.Furniture(BlockKind.StoneKiln, d));
        }
        Assert.Equal(BlockKind.TorchSide4, BlockKindExtensions.SideTorch(4));
        Assert.Equal(BlockKind.TorchOn5, BlockKindExtensions.TorchOn(5));
        Assert.Equal(BlockKind.Workbench0, BlockKindExtensions.StationBlock(CraftStation.Workbench));
        Assert.Equal(BlockKind.None, BlockKindExtensions.StationBlock(CraftStation.None));
        Assert.Equal(2.5f, IslandWorld.RadiusOf(BlockKind.OakPost));
        Assert.Equal(5f, IslandWorld.RadiusOf(BlockKind.Torch));
    }
}

public class BuildMaterialTests
{
    [Fact]
    public void EachMakeHasItsToolAndFloor()
    {
        Assert.Same(BuildMaterial.Oak, BuildMaterial.TakenBy(ToolKind.Axe));
        Assert.Same(BuildMaterial.Stone, BuildMaterial.TakenBy(ToolKind.Pickaxe));
        Assert.Null(BuildMaterial.TakenBy(ToolKind.Shovel));
        Assert.Same(BuildMaterial.Stone, BuildMaterial.OfFloor(ItemId.StoneFloor));
        Assert.Same(BuildMaterial.Oak, BuildMaterial.OfFloor(ItemId.OakFloor));
        Assert.Null(BuildMaterial.OfFloor(ItemId.OakPlanks));
        Assert.Same(BuildMaterial.Stone, WallKind.StoneWall.Material());
        Assert.Same(BuildMaterial.Oak, WallKind.OakFence.Material());
    }

    [Fact]
    public void BlocksSoundAsTheyDidIn024()
    {
        HitSound Old(BlockKind kind) => kind switch
        {
            BlockKind.OakLog or BlockKind.OakBeam or BlockKind.MapleLog or BlockKind.MapleBeam or BlockKind.PineLog or BlockKind.PineBeam or BlockKind.OakPlatform or BlockKind.OakPlatformLow => HitSound.Wood,
            BlockKind.Rock or BlockKind.IncendiumNode or BlockKind.FeroNode or BlockKind.StoneNode or BlockKind.SmallHermitNode or BlockKind.BigHermitNode => HitSound.Stone,
            _ when BlockCatalog.Find(kind) is OrnamentBlock => HitSound.Stone,   // the Aetherium Brazier, 0.4.2
            _ when kind.Material() is { Oath: > 0 } => HitSound.Stone,   // Oathstone, 0.5.1
            _ when kind.IsStairs() && !kind.IsStone() || kind.IsFurniture() && !kind.IsStone() => HitSound.Wood,
            _ when kind.IsStone() || kind is BlockKind.AetheritePillar or BlockKind.CosmiumPlatform or BlockKind.CosmiumPlatformLow || BlockCatalog.Find(kind) is OrnamentBlock => HitSound.Stone,   // Aetherite Pillar, 0.4.2
            _ when (int)kind >= 118 => HitSound.Wood,   // maple and pine pieces (0.4.4)
            _ => HitSound.None,
        };
        foreach (var kind in Enum.GetValues<BlockKind>())
            if (kind != BlockKind.None) Assert.Equal(Old(kind), BlockCatalog.Get(kind).Sound);
    }
}
