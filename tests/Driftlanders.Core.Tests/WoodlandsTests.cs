using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Woodlands and Maple (Miller, 0.4.4): a thinner rock layer, thick woods, a lot of lush grass, and maple wood.</summary>
public class WoodlandsTests
{
    static Island Nearest(IslandWorld world, Biome biome, float least = 30f)
    {
        Island? best = null;
        float bestD = float.MaxValue;
        for (int cy = -14; cy <= 14; cy++)
            for (int cx = -14; cx <= 14; cx++)
                foreach (var i in world.IslandsAround(cx, cy))
                {
                    if (i == world.StartIsland || i.Biome != biome || i.Radius < least) continue;
                    float d = MathF.Abs(i.CenterX) + MathF.Abs(i.CenterY);
                    if (d < bestD) { bestD = d; best = i; }
                }
        return best ?? throw new InvalidOperationException($"no {biome} island");
    }

    static List<(int Q, int R)> HexesOf(IslandWorld world, Island island)
    {
        var (cq, cr) = Hex.FromPixel(island.CenterX * IslandWorld.UnitSize, island.CenterY * IslandWorld.UnitSize);
        int reach = (int)(island.Radius * 1.15f) + 4;
        var hexes = new List<(int, int)>();
        for (int q = cq - reach; q <= cq + reach; q++)
            for (int r = cr - reach * 3 / 2; r <= cr + reach * 3 / 2; r++)
                if (world.IslandAtTile(q, r) == island) hexes.Add((q, r));
        return hexes;
    }

    (int Lush, int Grass, int Trees, int Maples, int Pines, int Rock, int Soil, int Hexes) Survey(IslandWorld world, Island island)
    {
        int lush = 0, grass = 0, trees = 0, maples = 0, pines = 0, rock = 0, soil = 0;
        var hexes = HexesOf(world, island);
        foreach (var (q, r) in hexes)
        {
            var top = world.GeneratedCell(q, r, world.NaturalHeight(q, r) - 1);
            if (top == TileKind.GrassDark) lush++;
            if (top.IsGrass()) grass++;
            if (world.TreeAt(q, r) is { } t) { trees++; if (t.Kind == TreeKind.Maple) maples++; if (t.Kind == TreeKind.Pine) pines++; }
            for (int level = world.NaturalHeight(q, r) - 2; level > -IslandWorld.MaxDepth - 1; level--)
            {
                var cell = world.GeneratedCell(q, r, level);
                if (cell == TileKind.Dirt) soil++;
                else if (cell is TileKind.Stone or TileKind.FeroOre or TileKind.IncendiumOre) rock++;
            }
        }
        return (lush, grass, trees, maples, pines, rock, soil, hexes.Count);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(90210)]
    public void WoodlandsAreLushThickWithTreesAndThinOnRock(int seed)
    {
        var world = new IslandWorld(seed);
        var woods = Survey(world, Nearest(world, Biome.Woodlands));
        var meadow = Survey(world, Nearest(world, Biome.SkyMeadows));

        // A lot of lush grass: most of the ground.
        Assert.True(woods.Lush > woods.Hexes * 0.5f, $"lush {woods.Lush} of {woods.Hexes}");
        // More densely wooded: at least twice the meadows' trees for the same ground; oaks, maples and pines in about even shares.
        float woodsTrees = woods.Trees / (float)woods.Hexes, meadowTrees = meadow.Trees / (float)meadow.Hexes;
        Assert.True(woodsTrees > meadowTrees * 2f, $"trees {woodsTrees:0.000} against {meadowTrees:0.000}");
        foreach (int n in new[] { woods.Maples, woods.Pines, woods.Trees - woods.Maples - woods.Pines })
            Assert.InRange(n / (float)woods.Trees, 0.27f, 0.40f);
        Assert.Equal(0, meadow.Maples + meadow.Pines);
        // A thinner rock layer: far less rock under a hex than in the meadows, but some everywhere there is soil.
        float woodsRock = woods.Rock / (float)woods.Hexes, meadowRock = meadow.Rock / (float)meadow.Hexes;
        Assert.True(woodsRock < meadowRock * 0.5f, $"rock {woodsRock:0.00} against {meadowRock:0.00}");
        Assert.True(woods.Soil > woods.Rock);
    }

    [Fact]
    public void NoMaplesOutsideTheWoodlandsAndTheStartIsAsItWas()
    {
        var world = new IslandWorld(42);
        Assert.Equal(Biome.SkyMeadows, world.StartIsland.Biome);
        Assert.Equal(Biome.Rocky, world.NearRocky.Biome);
        foreach (var (q, r) in HexesOf(world, world.StartIsland))
            Assert.NotEqual(TreeKind.Maple, world.TreeAt(q, r)?.Kind);
        // Rocky islands keep the rolls they had before there were Woodlands.
        Assert.Equal(Biome.Rocky, IslandWorld.BiomeFor(0.34f));
        Assert.Equal(Biome.Woodlands, IslandWorld.BiomeFor(0.36f));
        Assert.Equal(Biome.Woodlands, IslandWorld.BiomeFor(0.69f));
        Assert.Equal(Biome.SkyMeadows, IslandWorld.BiomeFor(0.71f));
    }

    static (IslandWorld World, Tree Tree, PlayerState S) FacingAMaple()
    {
        var world = new IslandWorld(42);
        foreach (var (q, r) in HexesOf(world, Nearest(world, Biome.Woodlands)))
            if (world.TreeAt(q, r) is { Kind: TreeKind.Maple } t && world.TreeAt(q - 1, r) == null && !world.HitsTree(t.X - 10f, t.Y, SimConfig.BodyRadius)
                && world.NaturalHeight(q - 1, r) == world.NaturalHeight(q, r))
            {
                var s = PlayerState.SpawnAt(t.X - 10f, t.Y);
                s.Z = world.NaturalHeight(q, r);
                s.FaceX = 1; s.FaceY = 0;
                if (ItemUse.ChopTarget(world, s) == t) return (world, t, s);
            }
        throw new InvalidOperationException("no maple");
    }

    [Fact]
    public void AFelledMapleDropsMapleLogsAndSeeds()
    {
        var (world, tree, s) = FacingAMaple();
        var inv = TestKit.Starter();
        var edits = new List<EditOp>();
        for (int i = 0; i < ItemUse.HitsToFell(tree.Size); i++) ItemUse.Use(world, ItemId.DriftersHatchet, s, inv, 0, 1, edits);
        Assert.Null(world.TreeAt(tree.Q, tree.R));
        Assert.Equal(ItemUse.LogsFrom(tree.Size), world.Drops.All.Count(d => d.Item == ItemId.MapleLog));
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.MapleSeed), 1, 3);
        Assert.DoesNotContain(world.Drops.All, d => d.Item is ItemId.OakLog or ItemId.OakAcorn);
    }

    [Fact]
    public void AMapleSeedGrowsAMapleAndIsKeptWithTheWorld()
    {
        var world = new IslandWorld(3);
        var (sx, sy) = world.SpawnTile;
        var inv = new Inventory();
        inv.Add(ItemId.MapleSeed, 1);
        inv.Add(ItemId.OakAcorn, 1);
        var edits = new List<EditOp>();
        var s = PlayerState.SpawnAt(Hex.Center(sx, sy).X, Hex.Center(sx, sy).Y);
        var players = new[] { s };
        ItemUse.UseAt(world, ItemId.MapleSeed, s, inv, new Pick(sx + 2, sy, world.NaturalHeight(sx + 2, sy) - 1), 0, 1, players, edits);
        ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, new Pick(sx - 2, sy, world.NaturalHeight(sx - 2, sy) - 1), 0, 1, players, edits);
        Assert.Equal(0, inv.Count(ItemId.MapleSeed));
        Assert.Equal(TreeKind.Maple, world.Edits.TreeKindAt(sx + 2, sy));
        ItemUse.GrowSaplings(world, 5, Array.Empty<PlayerState>(), edits);
        Assert.Equal(TreeKind.Maple, world.TreeAt(sx + 2, sy)!.Value.Kind);
        Assert.Equal(TreeKind.Oak, world.TreeAt(sx - 2, sy)!.Value.Kind);

        // Someone joining later, or loading the save, gets the same trees.
        var later = new IslandWorld(3);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) later.Edits.Apply(op);
        Assert.Equal(TreeKind.Maple, later.TreeAt(sx + 2, sy)!.Value.Kind);
        Assert.Equal(TreeKind.Oak, later.TreeAt(sx - 2, sy)!.Value.Kind);
    }

    [Fact]
    public void MapleWoodIsItsOwnBlocksAndTheIdsAreFixed()
    {
        Assert.Equal(new[] { 114, 115 }, new[] { (int)BlockKind.MapleLog, (int)BlockKind.MapleBeam });
        Assert.Equal(new[] { 85, 86, 87 }, new[] { (int)ItemId.MapleLog, (int)ItemId.MapleBeam, (int)ItemId.MapleSeed });
        Assert.Equal(2, (int)Biome.Woodlands);
        Assert.Equal(1, (int)TreeKind.Maple);
        Assert.Equal(2, (int)TreeKind.Pine);
        Assert.Equal(new[] { 116, 117, 88, 89, 90 }, new[] { (int)BlockKind.PineLog, (int)BlockKind.PineBeam, (int)ItemId.PineLog, (int)ItemId.PineBeam, (int)ItemId.Pinecone });
        Assert.Equal(new ItemStack(ItemId.PineBeam, 1), RecipeCatalog.Get(69)!.Output);
        Assert.Equal(ItemId.PineLog, TreeKind.Pine.Log());
        Assert.Equal(ItemId.Pinecone, TreeKind.Pine.Seed());
        Assert.Equal(BlockKind.MapleLog, ItemCatalog.Get(ItemId.MapleLog).Places);
        Assert.Equal(BlockKind.MapleBeam, ItemCatalog.Get(ItemId.MapleBeam).Places);
        var beam = RecipeCatalog.Get(66)!;
        Assert.Equal(new ItemStack(ItemId.MapleBeam, 1), beam.Output);
        Assert.Equal(new ItemStack(ItemId.MapleLog, 1), beam.Inputs.Single());
    }
}
