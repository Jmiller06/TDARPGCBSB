using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>
/// 0.3 (Miller): walls also run due east and west, the grid's fourth axis, square on to the camera. Since 0.3.1 each
/// section is a half: from a hex's centre to the middle of the edge between the two hexes of the next column.
/// </summary>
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
        // A half section ends at the middle of the edge between (1, -1) and (1, 0), as long as a section to a neighbour.
        var (mx, my) = Hex.LineEnd(0, 0, Hex.East);
        Assert.Equal(Hex.ColStep, mx - ax, 3);
        Assert.Equal(ay, my, 3);
        Assert.Equal((4, 6, Hex.West), WorldEdits.WallHome(4, 6, Hex.West));   // each half belongs to the hex it starts from
        Assert.Equal(Hex.East, WorldEdits.WallDirOf(WorldEdits.WallData(Hex.East)));
        Assert.Equal(Hex.West, WorldEdits.WallDirOf(WorldEdits.WallData(Hex.West)));
        Assert.Equal(Hex.West, Pick.Wall(0, 0, 0, Hex.West).WallDir);
        // A run east goes out to an edge, in to the next centre, and so on.
        Assert.Equal((0, 0, Hex.East), Hex.RunSection(0, 0, Hex.East, 0));
        Assert.Equal((2, -1, Hex.West), Hex.RunSection(0, 0, Hex.East, 1));
        Assert.Equal((2, -1, Hex.East), Hex.RunSection(0, 0, Hex.East, 2));
        Assert.Equal(Hex.East, Pick.Wall(0, 0, 0, Hex.East).WallDir);
        Assert.True(Pick.Wall(0, 0, 0, Hex.East).IsWall);
        Assert.False(Pick.Wall(0, 0, 0, Hex.East).IsHung);
    }

    [Fact]
    public void AnEastWallGoesUpAHalfAtATime()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        int had = inv.Count(ItemId.OakWall);
        inv.Add(ItemId.OakWall, 3);
        var edits = new List<EditOp>();
        // One half: from the centre out to the middle of the edge beyond. It costs one wall.
        Assert.Equal(1, ItemUse.WallCost(world, q, r, 0, Hex.East, 1));
        Assert.Null(ItemUse.WallProblem(world, s, inv, q, r, 0, Hex.East, 1));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 0, Hex.East, 1, edits).Outcome);
        Assert.Equal(had + 2, inv.Count(ItemId.OakWall));
        Assert.True(world.Edits.HasWall(q, r, Hex.East, 0));
        Assert.False(world.Edits.HasWall(q + 2, r - 1, Hex.West, 0));
        Assert.False(world.Edits.HasWall(q, r, 0, 0));
        Assert.False(world.Edits.HasWall(q, r, 1, 0));
        // It touches its own tile and the two whose shared edge it ends on, not the hex beyond.
        foreach (var (tq, tr) in new[] { (q, r), (q + 1, r - 1), (q + 1, r) }) Assert.True(world.Edits.WallTouches(tq, tr, 0));
        Assert.False(world.Edits.WallTouches(q + 2, r - 1, 0));
        Assert.False(world.Edits.WallTouches(q + 1, r + 1, 0));
        // The other half, in from the edge to the next centre, belongs to that hex: run west from there.
        Assert.Null(ItemUse.WallProblem(world, s, inv, q + 2, r - 1, 0, Hex.West, 1));
        // Two halves from the start: the first is already there, so it costs one.
        Assert.Equal(1, ItemUse.WallCost(world, q, r, 0, Hex.East, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 0, Hex.East, 2, edits).Outcome);
        Assert.True(world.Edits.HasWall(q + 2, r - 1, Hex.West, 0));
        Assert.True(world.Edits.WallTouches(q + 2, r - 1, 0));
        Assert.Equal("There's already a wall there.", ItemUse.WallProblem(world, s, inv, q + 2, r - 1, 0, Hex.West, 1));

        // It goes over the wire and into saves like any other section.
        var copy = new WorldEdits();
        foreach (var op in world.Edits.ToOps()) copy.Apply(op);
        Assert.True(copy.HasWall(q, r, Hex.East, 0));
        Assert.True(copy.HasWall(q + 2, r - 1, Hex.West, 0));
        Assert.Equal(2, copy.EastWallCount);

        // A hatchet takes it back.
        inv.Add(ItemId.DriftersHatchet);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, Pick.Wall(q, r, 0, Hex.East), 0, 1, new[] { s }, edits);
        Assert.False(world.Edits.HasWall(q, r, Hex.East, 0));
        Assert.Equal(1, world.Edits.EastWallCount);
    }

    [Fact]
    public void AWholeEastSectionFromA030SaveComesInAsItsTwoHalves()
    {
        var edits = new WorldEdits();
        // 0.3.0 wrote an east section as 3 in the low bits, its kind above: here a fence.
        edits.Apply(new EditOp(EditKind.PlaceWall, 5, 5, Data: (byte)(3 | (int)WallKind.OakFence << 2), Level: 1));
        Assert.True(edits.HasWall(5, 5, Hex.East, 1));
        Assert.True(edits.HasWall(7, 4, Hex.West, 1));
        Assert.Equal(WallKind.OakFence, edits.WallKindAt(7, 4, Hex.West, 1));
        Assert.Equal(2, edits.WallCount);
        edits.Apply(new EditOp(EditKind.RemoveWall, 5, 5, Data: 3, Level: 1));
        Assert.Equal(0, edits.WallCount);
    }

    [Fact]
    public void AnEastWallStopsYouWalkingThroughIt()
    {
        var (world, s, q, r) = Flat();
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)WorldEdits.WallData(Hex.East), Level: 0));
        // From the middle of the tile south of the wall, walking north into it.
        var (cx, cy) = Hex.Center(q + 1, r);
        cx -= 3f;   // the half runs from the centre west of here to the middle of this tile's north edge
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
        // Four halves from two columns west: east from there, west into here, then this one east. The third is missing.
        Assert.Equal(2, ItemUse.WallSwapCount(world, q - 2, r + 1, 0, Hex.East, 4, WallKind.OakFence));
        ItemUse.SwapWalls(world, s, inv, q - 2, r + 1, 0, Hex.East, 4, WallKind.OakFence, edits);
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(q, r, Hex.East, 0));
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(q - 2, r + 1, Hex.East, 0));
        Assert.False(world.Edits.HasWall(q, r, Hex.West, 0));
        Assert.Equal(2, inv.Count(ItemId.OakWall) - TestKit.Starter().Count(ItemId.OakWall));
    }
}
