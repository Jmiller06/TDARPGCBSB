using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>0.3 (Miller): walls also run due east and west, the grid's fourth axis, square on to the camera.</summary>
public class EastWallTests
{
    static (IslandWorld World, PlayerState S, int Q, int R) Flat()
    {
        var world = new IslandWorld(42);
        var (q, r) = world.SpawnTile;
        var (x, y) = Hex.Center(q, r);
        foreach (var (dq, dr) in new[] { (0, 0), (1, -1), (1, 0), (2, -1), (-2, 1), (-1, 0), (-1, 1), (1, 1), (0, 1) })
            Assert.Equal(0, world.NaturalHeight(q + dq, r + dr));
        return (world, PlayerState.SpawnAt(x, y), q, r);
    }

    [Fact]
    public void EastAndWestAreLinesTwoColumnsAStep()
    {
        Assert.True(Hex.TryLine(0, 0, 4, -2, out int dir, out int len));
        Assert.Equal((Hex.East, 2), (dir, len));
        Assert.True(Hex.TryLine(3, 1, 1, 2, out dir, out len));
        Assert.Equal((Hex.West, 1), (dir, len));
        Assert.False(Hex.TryLine(0, 0, 4, -1, out _, out _));
        var (ax, ay) = Hex.Center(0, 0);
        var (bx, by) = Hex.Center(2, -1);
        Assert.Equal(ay, by, 3);                          // the same row: straight across the screen
        Assert.Equal(2 * Hex.ColStep, bx - ax, 3);
        Assert.Equal(Hex.West, Hex.OppositeLine(Hex.East));
        Assert.Equal((2, 7, Hex.East), WorldEdits.WallHome(4, 6, Hex.West));
        Assert.Equal(Hex.East, WorldEdits.WallDirOf(WorldEdits.WallData(Hex.East)));
        Assert.Equal(Hex.East, Pick.Wall(0, 0, 0, Hex.East).WallDir);
        Assert.True(Pick.Wall(0, 0, 0, Hex.East).IsWall);
        Assert.False(Pick.Wall(0, 0, 0, Hex.East).IsHung);
    }

    [Fact]
    public void AnEastWallGoesUpTakesOneWallAndIsThereFromBothEnds()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakWall, 3);
        var edits = new List<EditOp>();
        Assert.Equal(1, ItemUse.WallCost(world, q, r, 0, Hex.East, 1));
        Assert.Null(ItemUse.WallProblem(world, s, inv, q, r, 0, Hex.East, 1));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 0, Hex.East, 1, edits).Outcome);
        Assert.Equal(2, inv.Count(ItemId.OakWall));
        Assert.True(world.Edits.HasWall(q, r, Hex.East, 0));
        Assert.True(world.Edits.HasWall(q + 2, r - 1, Hex.West, 0));
        Assert.False(world.Edits.HasWall(q, r, 0, 0));
        Assert.False(world.Edits.HasWall(q, r, 1, 0));
        // It touches its two end tiles and the two in between, whose shared edge it runs along.
        foreach (var (tq, tr) in new[] { (q, r), (q + 2, r - 1), (q + 1, r - 1), (q + 1, r) }) Assert.True(world.Edits.WallTouches(tq, tr, 0));
        Assert.False(world.Edits.WallTouches(q + 1, r + 1, 0));
        Assert.Equal("There's already a wall there.", ItemUse.WallProblem(world, s, inv, q + 2, r - 1, 0, Hex.West, 1));

        // It goes over the wire and into saves like any other section.
        var copy = new WorldEdits();
        foreach (var op in world.Edits.ToOps()) copy.Apply(op);
        Assert.True(copy.HasWall(q, r, Hex.East, 0));
        Assert.Equal(1, copy.EastWallCount);

        // A hatchet takes it back.
        inv.Add(ItemId.SimpleAxe);
        ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, Pick.Wall(q, r, 0, Hex.East), 0, 1, new[] { s }, edits);
        Assert.False(world.Edits.HasWall(q, r, Hex.East, 0));
        Assert.Equal(0, world.Edits.EastWallCount);
    }

    [Fact]
    public void AnEastWallStopsYouWalkingThroughIt()
    {
        var (world, s, q, r) = Flat();
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)WorldEdits.WallData(Hex.East), Level: 0));
        // From the middle of the tile south of the wall, walking north into it.
        var (cx, cy) = Hex.Center(q + 1, r);
        s.X = cx; s.Y = cy; s.Z = 0;
        float line = cy - Hex.Width / 2f;
        for (int i = 0; i < 30; i++) PlayerSim.Step(ref s, new InputFrame(i, 0, -1), world);
        Assert.True(s.Y > line + IslandWorld.WallHalfWidth, $"went through to {s.Y}, the wall is at {line}");
        Assert.True(world.WallDistance(cx, line, 0, SimConfig.BodyHeight) < 0.01f);
        // And you can stand on its top.
        Assert.Equal(1, world.WallTopBelowAtPixel(cx, line, 1.1f));
    }

    [Fact]
    public void EastSectionsSwapForFences()
    {
        var (world, s, q, r) = Flat();
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q - 2, r + 1, Data: (byte)WorldEdits.WallData(Hex.East), Level: 0));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)WorldEdits.WallData(Hex.East), Level: 0));
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakFence, 2);
        var edits = new List<EditOp>();
        Assert.Equal(2, ItemUse.WallSwapCount(world, q - 2, r + 1, 0, Hex.East, 2, WallKind.OakFence));
        ItemUse.SwapWalls(world, s, inv, q - 2, r + 1, 0, Hex.East, 2, WallKind.OakFence, edits);
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(q, r, Hex.East, 0));
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(q, r, Hex.West, 0));
        Assert.Equal(2, inv.Count(ItemId.OakWall) - TestKit.Starter().Count(ItemId.OakWall));
    }
}
