using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Basalt (Miller, 0.5.1): a stone type like marble, with a basalt twin of every marble piece and recipe.</summary>
public class BasaltTests
{
    static ItemId BasaltOf(ItemId marble) => System.Enum.Parse<ItemId>(marble.ToString().Replace("Marble", "Basalt"));

    [Fact]
    public void EveryMarblePieceAndRecipeHasABasaltTwin()
    {
        foreach (var marble in System.Enum.GetValues<ItemId>().Where(i => i.ToString().StartsWith("Marble")))
        {
            var basalt = BasaltOf(marble);
            Assert.Equal(ItemCatalog.Get(marble).GetType(), ItemCatalog.Get(basalt).GetType());
            Assert.Equal(ItemCatalog.Get(marble).Name.Replace("Marble", "Basalt"), ItemCatalog.Get(basalt).Name);
            var theirs = RecipeCatalog.Making(marble).ToList();
            var ours = RecipeCatalog.Making(basalt).ToList();
            Assert.Equal(theirs.Count, ours.Count);
            for (int i = 0; i < theirs.Count; i++)
            {
                Assert.Equal(theirs[i].Station, ours[i].Station);
                Assert.Equal(theirs[i].Output.Count, ours[i].Output.Count);
                Assert.Equal(theirs[i].Inputs.Select(x => (x.Id.ToString().Replace("Marble", "Basalt"), x.Count)), ours[i].Inputs.Select(x => (x.Id.ToString(), x.Count)));
            }
        }
    }

    [Fact]
    public void BasaltIdsStayPutAndItIsRockAPickaxeTakes()
    {
        Assert.Equal(new[] { 18, 141, 149, 198, 216, 13, 5 }, new[] { (int)TileKind.Basalt, (int)ItemId.BasaltBlock, (int)ItemId.BasaltRailStairs, (int)BlockKind.BasaltPillar, (int)BlockKind.BasaltRailStairs7, (int)WallKind.BasaltWall, BuildMaterial.Basalt.FloorCode });
        Assert.True(TileKind.Basalt.IsRock());
        Assert.Equal(ItemId.BasaltBlock, ItemCatalog.ItemFor(TileKind.Basalt));
        Assert.Equal(ItemUse.HitsToDig(TileKind.Stone), ItemUse.HitsToDig(TileKind.Basalt));
        Assert.True(BlockKind.BasaltPillar.IsSolid() && BlockKind.BasaltPillar.IsStone());
        Assert.True(BlockKind.BasaltStairs3.IsStairs() && BlockKind.BasaltRailStairs7.IsRailedStairs() && BlockKind.BasaltPlatformLow.IsLowPlatform());
        Assert.Equal(BuildMaterial.Basalt, WallKind.BasaltWall.Material());
        Assert.True(WallKind.BasaltWall.IsStone());
        Assert.Equal(ItemId.BasaltWall, ItemUse.WallItem(WallKind.BasaltWall));
        Assert.Equal(ToolKind.Pickaxe, BuildMaterial.Basalt.TakenWith);
        Assert.False(BuildMaterial.Basalt.Unbreakable);
    }

    [Fact]
    public void BasaltFloorsOfBothCutsAreKeptAsBasaltThroughASave()
    {
        var edits = new WorldEdits();
        edits.Apply(new EditOp(EditKind.PlaceFloor, 2, 3, Peer: WorldEdits.FloorPeer(BuildMaterial.Basalt, FloorShape.Kite), Data: 0b000111, Level: 1));
        edits.Apply(new EditOp(EditKind.PlaceFloor, 2, 3, Peer: WorldEdits.FloorPeer(BuildMaterial.Oak, FloorShape.Kite), Data: 0b111000, Level: 1));
        edits.Apply(new EditOp(EditKind.PlaceFloor, 4, 3, Peer: WorldEdits.FloorPeer(BuildMaterial.Basalt, FloorShape.Triangle), Data: WorldEdits.WholeFloor, Level: 1));
        var copy = new WorldEdits();
        foreach (var op in edits.ToOps()) copy.Apply(op);
        Assert.Equal(0b000111, copy.BoardsOf(2, 3, 1, BuildMaterial.Basalt));
        Assert.Equal(0b111000, copy.BoardsOf(2, 3, 1, BuildMaterial.Oak));
        Assert.Equal(WorldEdits.WholeFloor, copy.BoardsOf(4, 3, 1, BuildMaterial.Basalt));
        Assert.Equal(FloorShape.Triangle, copy.ShapeAt(4, 3, 1));
        Assert.Equal(WorldEdits.WholeFloor, copy.BoardsTakenWith(4, 3, 1, ToolKind.Pickaxe));
        Assert.Equal(0, copy.BoardsOf(4, 3, 1, BuildMaterial.Marble) | copy.BoardsOf(4, 3, 1, BuildMaterial.Stone));
    }

    /// <summary>Miller, 0.5.1: "Mix the basalt terrain into the rocky biome".</summary>
    [Theory]
    [InlineData(5)] [InlineData(42)] [InlineData(1234)]
    public void RockyIslandsHaveFieldsOfBasaltThatRunFromTopToBottom(int seed)
    {
        var world = new IslandWorld(seed);
        var island = world.NearRocky;
        int basaltTops = 0, rockTops = 0, where = 0;
        float reach = island.Radius * 1.2f;
        var seen = new System.Collections.Generic.HashSet<(int, int)>();
        for (float v = island.CenterY - reach; v <= island.CenterY + reach; v += 0.5f)
            for (float u = island.CenterX - reach; u <= island.CenterX + reach; u += 0.5f)
            {
                var (q, r) = Hex.FromPixel(u * IslandWorld.UnitSize, v * IslandWorld.UnitSize);
                var g = world.Gen(q, r);
                if (!g.Ground || world.IslandAtTile(q, r) != island || !seen.Add((q, r))) continue;
                if (g.Surface.IsRock()) rockTops++;
                if (g.Surface != TileKind.Basalt) continue;
                basaltTops++;
                // Under a basalt top there is no stone or marble: basalt (and ore) down to the Aetherroot.
                for (int level = g.Bottom + 1; level < g.Height; level++)
                    Assert.True(world.GeneratedCell(q, r, level) is TileKind.Basalt or TileKind.Sky or TileKind.IncendiumOre or TileKind.FeroOre, $"{world.GeneratedCell(q, r, level)} under basalt");
                where++;
            }
        Assert.InRange(basaltTops / (float)rockTops, 0.08f, 0.40f);
        // None on the start island.
        var (sq, sr) = world.SpawnTile;
        for (int dq = -20; dq <= 20; dq++)
            for (int dr = -20; dr <= 20; dr++)
                for (int level = -12; level < 3; level++)
                    Assert.NotEqual(TileKind.Basalt, world.GeneratedCell(sq + dq, sr + dr, level));
    }

    /// <summary>Miller, 0.5.1: ore variants that blend in with the other stone types. Ore lies in the rock the seed grows round it.</summary>
    [Fact]
    public void OreLiesInTheRockRoundItAndLeavesThatRocksBlock()
    {
        var world = new IslandWorld(42);
        var island = world.NearRocky;
        var hosts = new System.Collections.Generic.Dictionary<TileKind, (int Q, int R, int Level)>();
        float reach = island.Radius;
        for (float v = island.CenterY - reach; v <= island.CenterY + reach; v += 1f)
            for (float u = island.CenterX - reach; u <= island.CenterX + reach; u += 1f)
            {
                var (q, r) = Hex.FromPixel(u * IslandWorld.UnitSize, v * IslandWorld.UnitSize);
                var g = world.Gen(q, r);
                if (!g.Ground) continue;
                for (int level = g.Bottom + 1; level < g.Height; level++)
                {
                    var kind = world.GeneratedCell(q, r, level);
                    var host = world.OreHost(q, r, level);
                    if (kind is TileKind.IncendiumOre or TileKind.FeroOre) hosts[host] = (q, r, level);
                    else if (level < g.Height - 1 && kind is TileKind.Stone or TileKind.Marble or TileKind.Basalt) Assert.Equal(kind, host);   // rock under the surface is its own host
                }
            }
        Assert.Equal(new[] { TileKind.Stone, TileKind.Marble, TileKind.Basalt }, hosts.Keys.OrderBy(k => (int)k));
        // Off Rocky islands it is always stone.
        var (sq, sr) = world.SpawnTile;
        Assert.Equal(TileKind.Stone, world.OreHost(sq, sr, -2));
        // Dug out, ore in basalt leaves a Basalt Block and its ore.
        var (bq, br, bl) = hosts[TileKind.Basalt];
        Assert.Equal(ItemId.BasaltBlock, ItemUse.BlockLeftBy(world, world.GeneratedCell(bq, br, bl), bq, br, bl));
        var (mq, mr, ml) = hosts[TileKind.Marble];
        Assert.Equal(ItemId.MarbleBlock, ItemUse.BlockLeftBy(world, world.GeneratedCell(mq, mr, ml), mq, mr, ml));
        var (tq, tr, tl) = hosts[TileKind.Stone];
        Assert.Equal(ItemId.StoneBlock, ItemUse.BlockLeftBy(world, world.GeneratedCell(tq, tr, tl), tq, tr, tl));
    }
}
