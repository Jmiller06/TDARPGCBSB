using System;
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

    [Fact]
    public void IslandsStayInsideTheirCell()
    {
        var world = new IslandWorld(99);
        for (int cy = -6; cy <= 6; cy++)
            for (int cx = -6; cx <= 6; cx++)
            {
                // Hexes on the border lines between cells are always open sky,
                // which guarantees islands never merge.
                // (Not inside the starting island's own block of cells, which it and its neighbours share.)
                if (Math.Abs(cx) <= IslandWorld.StartBlock && Math.Abs(cy) <= IslandWorld.StartBlock && cx > -IslandWorld.StartBlock && cy > -IslandWorld.StartBlock) continue;
                float x0 = cx * IslandWorld.CellSize * IslandWorld.UnitSize, y0 = cy * IslandWorld.CellSize * IslandWorld.UnitSize;
                for (float i = 0; i < IslandWorld.CellSize * IslandWorld.UnitSize; i += 4f)
                {
                    Assert.False(world.IsGroundAtPixel(x0 + i, y0));
                    Assert.False(world.IsGroundAtPixel(x0, y0 + i));
                }
            }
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
    public void SkyHasAMixOfIslandSizesAndEmptyCells()
    {
        var world = new IslandWorld(5);
        int empty = 0;
        var sizes = new System.Collections.Generic.HashSet<IslandSize>();
        for (int cy = -10; cy <= 10; cy++)
            for (int cx = -10; cx <= 10; cx++)
            {
                var island = world.IslandInCell(cx, cy);
                if (island is null) empty++;
                else sizes.Add(island.Value.Size);
            }
        Assert.InRange(empty, 50, 300);
        Assert.Equal(4, sizes.Count);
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
