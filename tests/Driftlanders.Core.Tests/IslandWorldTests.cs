using System;
using System.Linq;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class IslandWorldTests
{
    [Fact]
    public void SameSeedGivesSameWorld()
    {
        var a = new IslandWorld(1234);
        var b = new IslandWorld(1234);
        for (int y = -100; y < 200; y += 3)
            for (int x = -100; x < 200; x += 3)
                Assert.Equal(a.GetTile(x, y), b.GetTile(x, y));
    }

    [Fact]
    public void DifferentSeedsGiveDifferentWorlds()
    {
        var a = new IslandWorld(1);
        var b = new IslandWorld(2);
        int differences = 0;
        for (int y = -200; y < 200; y += 2)
            for (int x = -200; x < 200; x += 2)
                if (a.GetTile(x, y) != b.GetTile(x, y)) differences++;
        Assert.True(differences > 100, $"only {differences} tiles differ");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(42)]
    [InlineData(-7)]
    [InlineData(int.MaxValue)]
    public void SpawnIsAlwaysSolidGround(int seed)
    {
        var world = new IslandWorld(seed);
        var (sx, sy) = world.SpawnTile;
        for (int dy = -3; dy <= 3; dy++)
            for (int dx = -3; dx <= 3; dx++)
                if (Hex.Distance(sx, sy, sx + dx, sy + dy) <= 3)
                    Assert.True(world.IsGround(sx + dx, sy + dy));
    }

    [Theory]
    [InlineData(99)]
    [InlineData(1)]
    [InlineData(-512)]
    public void IslandsNeverTouch(int seed)
    {
        var world = new IslandWorld(seed);
        var (sq, sr) = world.SpawnTile;
        for (int q = sq - 260; q <= sq + 260; q++)
            for (int r = sr - 260; r <= sr + 260; r++)
            {
                if (world.IslandAtTile(q, r) is not { } here) continue;
                for (int i = 0; i < 3; i++)
                    if (world.IslandAtTile(q + Hex.Neighbors[i].Dq, r + Hex.Neighbors[i].Dr) is { } next)
                        Assert.Equal(here, next);
            }
    }

    [Fact]
    public void TheSkyIsTheSameWhicheverWayYouCome()
    {
        // Islands are worked out as they are asked for: the order must not matter, or two players would see different skies.
        var a = new IslandWorld(77);
        var b = new IslandWorld(77);
        for (int cy = -9; cy <= 9; cy++) for (int cx = -9; cx <= 9; cx++) a.IslandsAround(cx, cy);
        for (int cx = 9; cx >= -9; cx--)
            for (int cy = 9; cy >= -9; cy--)
                Assert.Equal(new System.Collections.Generic.HashSet<Island>(a.IslandsAround(cx, cy)), new System.Collections.Generic.HashSet<Island>(b.IslandsAround(cx, cy)));
    }

    /// <summary>Every island with land in the cells this far from the middle.</summary>
    static System.Collections.Generic.HashSet<Island> Islands(IslandWorld world, int cells)
    {
        var all = new System.Collections.Generic.HashSet<Island>();
        for (int cy = -cells; cy <= cells; cy++)
            for (int cx = -cells; cx <= cells; cx++) all.UnionWith(world.IslandsAround(cx, cy));
        return all;
    }

    [Theory]
    [InlineData(0, 40)]
    [InlineData(1000, 1040)]
    [InlineData(-90040, -90000)]
    public void ARockyIslandIsWithinFiftyHexesOfTheStart(int from, int to)
    {
        // Miller (0.4.4): at least one medium or large Rocky island within 50 blocks of the origin island, not isolated from it.
        for (int seed = from; seed < to; seed++)
        {
            var world = new IslandWorld(seed);
            _coasts.Clear();   // the starting island is named alike in every world
            // And a Woodlands island the same way (Miller, 0.4.4).
            var woods = world.NearWoodlands;
            Assert.Equal(Biome.Woodlands, woods.Biome);
            Assert.Equal(IslandSize.Medium, woods.Size);
            Assert.True(Gap(world, world.StartIsland, woods) / 1.25f <= 50f, $"seed {seed}: woodlands {Gap(world, world.StartIsland, woods) / 1.25f:0} hexes away");
            var rocky = world.NearRocky;
            Assert.Equal(Biome.Rocky, rocky.Biome);
            Assert.Equal(IslandSize.Medium, rocky.Size);
            float gap = Gap(world, world.StartIsland, rocky);
            Assert.True(gap / 1.25f <= 50f, $"seed {seed}: {gap / 1.25f:0} hexes away");   // a hex is 1.25 units across

            // From island to island, each in sight of the last, you get there.
            var islands = Islands(world, 4);
            var reached = new System.Collections.Generic.HashSet<Island> { world.StartIsland };
            var queue = new System.Collections.Generic.Queue<Island>(reached);
            while (queue.Count > 0)
            {
                var here = queue.Dequeue();
                foreach (var next in islands)
                    if (!reached.Contains(next) && Gap(world, here, next) <= 12f) { reached.Add(next); queue.Enqueue(next); }
            }
            Assert.True(reached.Contains(rocky), $"seed {seed}: no way to the Rocky island");
            Assert.True(reached.Contains(woods), $"seed {seed}: no way to the Woodlands island");
        }
    }

    readonly System.Collections.Generic.Dictionary<Island, System.Collections.Generic.List<(float U, float V)>> _coasts = new();

    /// <summary>The sky between two islands' coasts at the nearest, in units.</summary>
    float Gap(IslandWorld world, Island a, Island b)
    {
        float dx = a.CenterX - b.CenterX, dy = a.CenterY - b.CenterY;
        float apart = MathF.Sqrt(dx * dx + dy * dy) - 1.15f * (a.Radius + b.Radius);
        if (apart > 60f) return apart;
        System.Collections.Generic.List<(float U, float V)> Coast(Island i)
        {
            if (_coasts.TryGetValue(i, out var known)) return known;
            var coast = new System.Collections.Generic.List<(float U, float V)>();
            for (int k = 0; k < 120; k++)
            {
                float cx = MathF.Cos(k * MathF.Tau / 120f), cy = MathF.Sin(k * MathF.Tau / 120f);
                for (float t = i.Radius * 1.15f; t > 0f; t -= 0.5f)
                    if (world.IslandAt(i.CenterX + cx * t, i.CenterY + cy * t) == i) { coast.Add((i.CenterX + cx * t, i.CenterY + cy * t)); break; }
            }
            return _coasts[i] = coast;
        }
        float best = float.MaxValue;
        foreach (var (au, av) in Coast(a))
            foreach (var (bu, bv) in Coast(b)) best = MathF.Min(best, (au - bu) * (au - bu) + (av - bv) * (av - bv));
        return MathF.Sqrt(best);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(777)]
    [InlineData(98765)]
    [InlineData(-3)]
    public void TheStartingIslandIsBigAndHasNeighboursInSightOfItsCoast(int seed)
    {
        var world = new IslandWorld(seed);
        var start = world.StartIsland;
        var (sq, sr) = world.SpawnTile;
        // Big: solid ground at least 16 hexes from the spawn point in every direction.
        for (int i = 0; i < 6; i++)
            Assert.True(world.IsGround(sq + Hex.Neighbors[i].Dq * 16, sr + Hex.Neighbors[i].Dr * 16));

        Assert.InRange(world.StartNeighbours.Count, 1, 5);
        foreach (var n in world.StartNeighbours)
        {
            // Walk the line from the middle of the starting island to the neighbour's middle:
            // land, then a stretch of open sky, then the neighbour's land.
            float dx = n.CenterX - start.CenterX, dy = n.CenterY - start.CenterY;
            float len = MathF.Sqrt(dx * dx + dy * dy);
            float lastStart = 0, firstOther = -1;
            for (float t = 0; t <= len; t += 0.25f)
            {
                float u = start.CenterX + dx / len * t, v = start.CenterY + dy / len * t;
                var (q, r) = Hex.FromPixel(u * IslandWorld.UnitSize, v * IslandWorld.UnitSize);
                var here = world.IslandAtTile(q, r);
                if (here == start) lastStart = t;
                else if (here == n && firstOther < 0) firstOther = t;
            }
            Assert.True(firstOther > 0, "the neighbour has no land on the line");
            float gap = firstOther - lastStart;
            // Half the 640x360 view is about 14 units; the gap has to be well inside that, and still be a gap.
            Assert.InRange(gap, 3f, 10f);
        }
    }

    [Fact]
    public void SkyHasAMixOfIslandSizesAndEmptyStretches()
    {
        var world = new IslandWorld(5);
        const int far = 22;
        var islands = Islands(world, far);
        Assert.Equal(5, islands.Select(i => i.Size).Distinct().Count());   // Tiny, Small, Medium, Large and Huge (Miller, 0.3.3)
        Assert.Equal(3, islands.Select(i => i.Biome).Distinct().Count());   // Sky Meadows, Rocky and Woodlands (0.4.4)
        // Large is twice the starting island across, Huge twice a Large.
        float large = islands.First(i => i.Size == IslandSize.Large).Radius, huge = islands.First(i => i.Size == IslandSize.Huge).Radius;
        Assert.InRange(large / IslandWorld.StartRadius, 1.7f, 2.3f);
        Assert.InRange(huge / large, 1.6f, 2.4f);
        // Areas of empty sky (Miller, 0.4.4): whole cells with no land, and some of them side by side.
        bool Empty(int cx, int cy) => world.IslandsAround(cx, cy).Count == 0;
        int empty = 0, wide = 0;
        for (int cy = -far; cy < far; cy++)
            for (int cx = -far; cx < far; cx++)
            {
                if (!Empty(cx, cy)) continue;
                empty++;
                if (Empty(cx + 1, cy) && Empty(cx, cy + 1) && Empty(cx + 1, cy + 1)) wide++;
            }
        Assert.InRange(empty / (4f * far * far), 0.05f, 0.5f);
        Assert.True(wide > 10, $"only {wide} wide stretches of empty sky");
        // Close to the start there is always something about.
        for (int cy = -3; cy <= 4; cy++)
            for (int cx = -3; cx <= 4; cx++)
                Assert.True(!Empty(cx, cy) || !Empty(cx + 1, cy) || !Empty(cx - 1, cy) || !Empty(cx, cy + 1) || !Empty(cx, cy - 1));
    }

    [Theory]
    [InlineData(5)]
    [InlineData(42)]
    [InlineData(-9)]
    [InlineData(1)]
    [InlineData(777)]
    [InlineData(2024)]
    [InlineData(123456789)]
    [InlineData(3)]
    [InlineData(17)]
    [InlineData(99)]
    [InlineData(314)]
    [InlineData(1000)]
    [InlineData(31337)]
    [InlineData(-4242)]
    [InlineData(8675309)]
    [InlineData(11)]
    [InlineData(23)]
    [InlineData(58)]
    [InlineData(606)]
    [InlineData(4096)]
    [InlineData(77777)]
    [InlineData(-31)]
    [InlineData(2468)]
    public void EveryIslandHasAnotherInSightOfItsCoast(int seed)
    {
        // Miller (0.3.3): "islands to all have at least one new island within view of its edges".
        const float sight = 12f;   // units; half the default view is about 14
        var world = new IslandWorld(seed);
        var seen = new System.Collections.Generic.HashSet<Island>();
        var lonely = new System.Collections.Generic.List<string>();
        for (int cy = -7; cy <= 7; cy++)
            for (int cx = -7; cx <= 7; cx++)
                foreach (var island in world.IslandsAround(cx, cy))
                {
                    if (!seen.Add(island)) continue;
                    if (!SeesAnother(world, island, sight)) lonely.Add($"{island.Size} r={island.Radius:0.0} at {island.CenterX:0},{island.CenterY:0}");
                }
        Assert.True(seen.Count > 100);
        Assert.True(lonely.Count == 0, string.Join("; ", lonely));
    }

    static bool SeesAnother(IslandWorld world, Island island, float sight)
    {
        for (int a = 0; a < 72; a++)
        {
            float dx = MathF.Cos(a * MathF.PI / 36f), dy = MathF.Sin(a * MathF.PI / 36f);
            // Out to its coast this way...
            float coast = 0f;
            for (float t = 0f; t <= island.Radius * 1.2f; t += 0.5f)
                if (world.IslandAt(island.CenterX + dx * t, island.CenterY + dy * t) == island) coast = t;
            float cu = island.CenterX + dx * coast, cv = island.CenterY + dy * coast;
            // ...and look round from there.
            for (float d = 1f; d <= sight; d += 1f)
                for (int b = 0; b < 24; b++)
                {
                    var other = world.IslandAt(cu + MathF.Cos(b * MathF.PI / 12f) * d, cv + MathF.Sin(b * MathF.PI / 12f) * d);
                    if (other is { } o && o != island) return true;
                }
        }
        return false;
    }

    [Fact]
    public void TheStartingIslandIsAMediumSkyMeadowWithTinyNeighbours()
    {
        var world = new IslandWorld(7);
        Assert.Equal(IslandSize.Medium, world.StartIsland.Size);
        Assert.Equal(Biome.SkyMeadows, world.StartIsland.Biome);
        Assert.All(world.StartNeighbours, n => { Assert.Equal(IslandSize.Tiny, n.Size); Assert.Equal(Biome.SkyMeadows, n.Biome); });
    }

    [Fact]
    public void RockyIslandsHaveNoGrassNoTreesAndMarble()
    {
        var world = new IslandWorld(5);
        var island = world.NearRocky;
        int marble = 0, ground = 0;
        float reach = island.Radius * 1.2f;
        for (float v = island.CenterY - reach; v <= island.CenterY + reach; v += 0.5f)
            for (float u = island.CenterX - reach; u <= island.CenterX + reach; u += 0.5f)
            {
                var (q, r) = Hex.FromPixel(u * IslandWorld.UnitSize, v * IslandWorld.UnitSize);
                var g = world.Gen(q, r);
                if (!g.Ground || world.IslandAtTile(q, r) != island) continue;
                ground++;
                Assert.Equal(Biome.Rocky, g.Biome);
                Assert.False(g.Surface.IsGrass(), "no grass on a Rocky island");
                Assert.Null(world.TreeAt(q, r));
                for (int level = g.Bottom; level < g.Height; level++)
                    if (world.GeneratedCell(q, r, level) == TileKind.Marble) marble++;
            }
        Assert.True(ground > 50);
        Assert.True(marble > 10, $"only {marble} marble cells");
    }

    [Fact]
    public void DifficultyGrowsWithDistance()
    {
        var world = new IslandWorld(3);
        var (sx, sy) = world.SpawnTile;
        Assert.True(world.DifficultyAtTile(sx, sy) < 0.1f);
        Assert.True(world.DifficultyAtTile(sx + 500, sy) > world.DifficultyAtTile(sx + 100, sy));
    }

    [Theory]
    [InlineData(10, 3, 3)]
    [InlineData(-1, 3, -1)]
    [InlineData(-3, 3, -1)]
    [InlineData(-4, 3, -2)]
    [InlineData(0, 3, 0)]
    public void FloorDivRoundsDown(int a, int b, int expected)
        => Assert.Equal(expected, IslandWorld.FloorDiv(a, b));

    [Fact]
    public void HexMathIsConsistent()
    {
        for (int r = -20; r <= 20; r++)
            for (int q = -20; q <= 20; q++)
            {
                var (x, y) = Hex.Center(q, r);
                Assert.Equal((q, r), Hex.FromPixel(x, y));
                // Points well inside the hex still map to it.
                Assert.Equal((q, r), Hex.FromPixel(x + 7f, y + 3f));
                Assert.Equal((q, r), Hex.FromPixel(x - 3f, y - 8f));
            }
        // Neighbours are one step away and exactly one hex width apart.
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            Assert.Equal(1, Hex.Distance(0, 0, dq, dr));
            var (x, y) = Hex.Center(dq, dr);
            Assert.Equal(Hex.Width, System.MathF.Sqrt(x * x + y * y), 3);
        }
        Assert.Equal(3, Hex.Distance(0, 0, 3, -3));
    }

    [Fact]
    public void TreesAreDeterministicAndGrowOnlyOnInlandGrass()
    {
        var a = new IslandWorld(99);
        var b = new IslandWorld(99);
        int count = 0;
        var sizes = new System.Collections.Generic.HashSet<TreeSize>();
        for (int y = -150; y < 150; y++)
            for (int x = -150; x < 150; x++)
            {
                var t = a.TreeAt(x, y);
                Assert.Equal(t, b.TreeAt(x, y));
                if (t is not { } tree) continue;
                count++;
                sizes.Add(tree.Size);
                Assert.Contains(a.GetTile(x, y), new[] { TileKind.Grass, TileKind.GrassDark, TileKind.Flowers });
                foreach (var (dq, dr) in Hex.Neighbors) Assert.True(a.IsGround(x + dq, y + dr));
                // The trunk stays inside its own hex.
                Assert.Equal((x, y), Hex.FromPixel(tree.X, tree.Y));
            }
        Assert.True(count > 50, $"expected a decent number of trees, got {count}");
        Assert.Equal(3, sizes.Count);
    }

    [Fact]
    public void SpawnHasAClearing()
    {
        var world = new IslandWorld(5);
        var (sx, sy) = world.SpawnTile;
        for (int y = sy - IslandWorld.SpawnClearing; y <= sy + IslandWorld.SpawnClearing; y++)
            for (int x = sx - IslandWorld.SpawnClearing; x <= sx + IslandWorld.SpawnClearing; x++)
                if (Hex.Distance(x, y, sx, sy) <= IslandWorld.SpawnClearing)
                    Assert.Null(world.TreeAt(x, y));
    }
}
