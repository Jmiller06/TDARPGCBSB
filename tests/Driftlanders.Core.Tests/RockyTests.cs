using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Rocky islands as of 0.4.4 (Miller): hills, ridgelines, cliffs, ravines, natural caves, Fero Nodes and Blood Quartz.</summary>
public class RockyTests
{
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

    /// <summary>Room for a player to stand with their feet at this level: ground under it and two open cells.</summary>
    static bool CanStand(IslandWorld world, int q, int r, int level) =>
        world.GroundAt(q, r, level - 1) && !world.GroundAt(q, r, level) && !world.GroundAt(q, r, level + 1);

    /// <summary>Miller, 0.4.4: every ravine has a way out, a step up at a time.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(3)]
    [InlineData(-77)]
    [InlineData(90210)]
    public void YouCanWalkOutOfEveryRavine(int seed)
    {
        var world = new IslandWorld(seed);
        var hexes = HexesOf(world, world.NearRocky);
        // Everywhere you can walk to from outside the ravines, backwards: from a hex to any neighbour no more than a step lower.
        var free = new HashSet<(int, int)>();
        var queue = new Queue<(int Q, int R)>();
        int floors = 0;
        foreach (var (q, r) in hexes)
            if (world.IsRavine(q, r)) floors++;
            else if (world.Gen(q, r).Height >= 0 && free.Add((q, r))) queue.Enqueue((q, r));
        Assert.True(floors > 0, $"{floors} ravine floor hexes");
        while (queue.Count > 0)
        {
            var (q, r) = queue.Dequeue();
            int h = world.Gen(q, r).Height;
            foreach (var (dq, dr) in Hex.Neighbors)
                if (world.Gen(q + dq, r + dr) is { Ground: true } n && n.Height >= h - 1 && free.Add((q + dq, r + dr))) queue.Enqueue((q + dq, r + dr));
        }
        var stuck = hexes.Where(h => world.IsRavine(h.Item1, h.Item2) && !free.Contains(h)).ToList();
        Assert.True(stuck.Count == 0, $"{stuck.Count} of {floors} ravine floor hexes have no way out, such as {(stuck.Count > 0 ? stuck[0] : default)}");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(3)]
    [InlineData(-77)]
    [InlineData(90210)]
    public void TheNearRockyIslandHasHillsCliffsRavinesAndCavesYouCanWalkInto(int seed)
    {
        var world = new IslandWorld(seed);
        var hexes = HexesOf(world, world.NearRocky);
        int cliffs = 0, ravine = 0, top = 0;
        var spots = new HashSet<(int, int, int)>();     // places to stand in natural caves
        var seen = new HashSet<(int, int, int)>();
        var queue = new Queue<(int Q, int R, int Level)>();
        foreach (var (q, r) in hexes)
        {
            var g = world.Gen(q, r);
            Assert.InRange(g.Height, -9, IslandWorld.MaxHeight);
            Assert.True(g.Bottom <= g.Height - 3 && g.Bottom >= -IslandWorld.MaxDepth);
            Assert.Equal(TileKind.Aetherroot, world.GeneratedCell(q, r, g.Bottom));
            Assert.False(g.Hollow(g.Bottom) || g.Hollow(g.Bottom + 1) || g.Hollow(g.Height - 1));   // always a floor and a surface
            top = Math.Max(top, g.Height);
            if (g.Height < 0) ravine++;
            foreach (var (dq, dr) in Hex.Neighbors)
                if (world.Gen(q + dq, r + dr) is { Ground: true } n && g.Height - n.Height >= 4) cliffs++;
            for (int level = g.Bottom + 1; level < g.Height - 1; level++)
                if (g.Hollow(level) && CanStand(world, q, r, level)) spots.Add((q, r, level));
            seen.Add((q, r, g.Height));
            queue.Enqueue((q, r, g.Height));
            // No gravel hangs over a cave: it would come down the first time anyone digs near it.
            for (int level = g.Bottom + 1; level < g.Height; level++)
                if (world.GeneratedCell(q, r, level) == TileKind.Gravel) Assert.False(g.Hollow(level - 1));
        }
        Assert.True(top >= 8, $"highest ground {top}");
        Assert.True(cliffs > 100, $"{cliffs} cliff edges");
        Assert.True(ravine > 50, $"{ravine} ravine hexes");
        Assert.True(spots.Count > 200, $"{spots.Count} cave spots");

        // Walking in from the open, a step up or down at a time, gets you into most of them.
        while (queue.Count > 0)
        {
            var (q, r, level) = queue.Dequeue();
            foreach (var (dq, dr) in Hex.Neighbors)
                for (int step = -1; step <= 1; step++)
                    if (CanStand(world, q + dq, r + dr, level + step) && seen.Add((q + dq, r + dr, level + step))) queue.Enqueue((q + dq, r + dr, level + step));
        }
        Assert.True(spots.Count(seen.Contains) > spots.Count * 0.6f, $"{spots.Count(seen.Contains)} of {spots.Count} cave spots can be walked to");
    }

    [Fact]
    public void ANaturalCaveIsOpenSpaceToEverythingThatAsks()
    {
        var world = new IslandWorld(42);
        var (q, r) = HexesOf(world, world.NearRocky).First(h => world.Gen(h.Q, h.R) is { CaveFloor: { } f } g && f >= -4 && g.Height >= f + 5 && CanStand(world, h.Q, h.R, f));
        var gen = world.Gen(q, r);
        int floor = gen.CaveFloor!.Value;
        var (x, y) = Hex.Center(q, r);
        Assert.False(world.IsWhole(q, r));
        Assert.Equal((gen.Bottom, gen.Height), world.GroundSpan(q, r));
        Assert.Equal(floor, world.FloorBelowAtPixel(x, y, floor + 1.2f));
        Assert.Equal(gen.Height, world.FloorBelowAtPixel(x, y, 20f));
        Assert.False(world.BodyBlockedAtPixel(x, y, floor, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f));
        Assert.True(world.BodyBlockedAtPixel(x, y, gen.Height - 1f, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f));
        // Filling a cell of it and digging that out again leaves the cave as it was.
        world.Edits.Apply(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Stone, Level: floor));
        Assert.True(world.GroundAt(q, r, floor));
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r, Level: floor));
        Assert.False(world.GroundAt(q, r, floor));
        Assert.Equal(floor, world.FloorBelowAtPixel(x, y, floor + 1.2f));
    }

    [Fact]
    public void OnlyAPickaxeBreaksAFeroNode()
    {
        var world = new IslandWorld(42);
        var (q, r) = HexesOf(world, world.NearRocky).First(h => world.NaturalFeature(h.Q, h.R) is { Kind: BlockKind.FeroNode } f && f.Level == world.NaturalHeight(h.Q, h.R));
        int level = world.NaturalHeight(q, r);
        var s = PlayerState.SpawnAt(0, 0);
        (s.X, s.Y) = Hex.Center(q, r); s.Z = level;
        var inv = TestKit.Starter();
        var edits = new List<EditOp>();
        var players = new[] { s };
        var pick = new Pick(q, r, level);
        foreach (var wrong in new[] { ItemId.DriftersHatchet, ItemId.SimpleShovel })
        {
            Assert.False(ItemUse.WouldActAt(world, wrong, s, pick, players));
            for (int i = 0; i < 5; i++) Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, wrong, s, inv, pick, 0, 1, players, edits).Outcome);
        }
        Assert.Empty(edits);
        Assert.True(ItemUse.WouldActAt(world, ItemId.SimplePickaxe, s, pick, players));
        for (int i = 0; i < 2; i++) Assert.Equal(UseOutcome.DugHit, ItemUse.UseAt(world, ItemId.SimplePickaxe, s, inv, pick, 0, 1, players, edits).Outcome);
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.SimplePickaxe, s, inv, pick, 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, level));
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.Fero), 1, 3);
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.Rock), 2, 5);
        Assert.Equal(ItemUse.NodeYield(world, BlockCatalog.FeroNode, q, r).Bonus, world.Drops.All.Count(d => d.Item == ItemId.BloodQuartz));
        // It is gone for the day, saved or sent (it may grow back at midnight: StoneHermitTests).
        var again = new IslandWorld(42);
        foreach (var op in world.Edits.ToOps()) again.Edits.Apply(op);
        Assert.Equal(BlockKind.None, again.Edits.BlockAt(q, r, level));
    }

    [Fact]
    public void BloodQuartzComesOutOfOneNodeInFiveAndTwoOfItOutOfOneInTwenty()
    {
        var world = new IslandWorld(7);
        var count = new int[3];
        var fero = new HashSet<int>();
        var rocks = new HashSet<int>();
        for (int q = 0; q < 200; q++)
            for (int r = 0; r < 200; r++)
            {
                var y = ItemUse.NodeYield(world, BlockCatalog.FeroNode, q, r);
                count[y.Bonus]++;
                fero.Add(y.Ore);
                rocks.Add(y.Rocks);
                Assert.Equal(0, ItemUse.NodeYield(world, BlockCatalog.IncendiumNode, q, r).Bonus);
            }
        Assert.InRange(count[1] / 40000f, 0.19f, 0.21f);
        Assert.InRange(count[2] / 40000f, 0.045f, 0.055f);
        Assert.Equal(new[] { 1, 2, 3 }, fero.OrderBy(n => n));
        Assert.Equal(new[] { 2, 3, 4, 5 }, rocks.OrderBy(n => n));
    }

    [Fact]
    public void FeroNodesGrowOnlyOnRockyIslands()
    {
        var world = new IslandWorld(11);
        int nodes = 0, incendium = 0, inCaves = 0;
        foreach (var (q, r) in HexesOf(world, world.NearRocky))
        {
            if (world.NaturalFeature(q, r) is not { } f) continue;
            if (f.Kind == BlockKind.FeroNode) nodes++;
            if (f.Kind == BlockKind.IncendiumNode) incendium++;
            if (f.Level < world.NaturalHeight(q, r)) inCaves++;
            Assert.True(world.GroundAt(q, r, f.Level - 1) && !world.GroundAt(q, r, f.Level));   // lying on something, in the open
        }
        Assert.True(nodes > 20 && incendium > 20 && inCaves > 20, $"{nodes} Fero, {incendium} Incendium, {inCaves} things in caves");
        foreach (var (q, r) in HexesOf(world, world.StartIsland)) Assert.NotEqual(BlockKind.FeroNode, world.NaturalFeature(q, r)?.Kind);
    }
}
