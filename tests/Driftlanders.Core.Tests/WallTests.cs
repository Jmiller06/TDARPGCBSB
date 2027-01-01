using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class WallTests
{
    /// <summary>A flat stretch of the start island: the player at the spawn hex, on level 0.</summary>
    static (IslandWorld World, PlayerState S, int Q, int R) Flat()
    {
        var world = new IslandWorld(42);
        var (q, r) = world.SpawnTile;
        var (x, y) = Hex.Center(q, r);
        for (int d = -3; d <= 3; d++) Assert.Equal(0, world.NaturalHeight(q + d, r));
        return (world, PlayerState.SpawnAt(x, y), q, r);
    }

    [Fact]
    public void LinesRunOnlyAlongTheThreeHexAxes()
    {
        Assert.True(Hex.TryLine(0, 0, 3, 0, out int dir, out int len));
        Assert.Equal((0, 3), (dir, len));
        Assert.True(Hex.TryLine(0, 0, 0, -2, out dir, out len));
        Assert.Equal((2, 2), (dir, len));
        Assert.True(Hex.TryLine(5, 5, 3, 7, out dir, out len));
        Assert.Equal((4, 2), (dir, len));
        Assert.False(Hex.TryLine(0, 0, 2, 1, out _, out _));
        Assert.False(Hex.TryLine(0, 0, 0, 0, out _, out _));
    }

    [Fact]
    public void AWallCostsOnePerStepAndTheHostChecksIt()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakWall, 4);
        var edits = new List<EditOp>();

        // Two tiles apart to the east: 2 walls.
        Assert.Null(ItemUse.WallProblem(world, s, inv, q, r, 0, 0, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 0, 0, 2, edits).Outcome);
        Assert.Equal(2, inv.Count(ItemId.OakWall));
        Assert.Equal(2, world.Edits.WallCount);
        Assert.True(world.Edits.HasWall(q, r, 0, 0));
        Assert.True(world.Edits.HasWall(q + 1, r, 0, 0));
        // The same section seen from its other end.
        Assert.True(world.Edits.HasWall(q + 2, r, 3, 0));
        Assert.False(world.Edits.HasWall(q + 2, r, 0, 0));

        // Running over what's there only pays for the new part; all there already is refused.
        Assert.Equal(1, ItemUse.WallCost(world, q, r, 0, 0, 3));
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r, 0, 0, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 0, 0, 3, edits).Outcome);
        Assert.Equal(1, inv.Count(ItemId.OakWall));

        // Not enough walls, out of reach, into a hill, or with an end hanging in the air.
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r, 0, 2, 2));
        inv.Add(ItemId.OakWall, 20);
        Assert.Null(ItemUse.WallProblem(world, s, inv, q, r, 0, 2, 2));
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r, 0, 0, 4));
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r, 2, 2, 2));
        world.Edits.Apply(new EditOp(EditKind.FillGround, q, r - 1, Data: (byte)TileKind.Dirt));
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r, 0, 2, 2));
    }

    [Fact]
    public void AWallOnlyNeedsSomethingToStartFrom()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakWall, 20);
        var edits = new List<EditOp>();
        // A post one block high: a wall from its top runs out over nothing.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakBeam));
        Assert.Null(ItemUse.WallProblem(world, s, inv, q, r, 1, 0, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q, r, 1, 0, 2, edits).Outcome);
        // The far end can be the one that has the support.
        Assert.Null(ItemUse.WallProblem(world, s, inv, q - 2, r, 1, 0, 2));
        // And a wall carries on from the end of a wall, still in the air, or goes up on top of one.
        Assert.Null(ItemUse.WallProblem(world, s, inv, q + 2, r, 1, 1, 1));
        Assert.Null(ItemUse.WallProblem(world, s, inv, q + 1, r, 2, 0, 1));
        // With nothing at either end it is still refused.
        Assert.NotNull(ItemUse.WallProblem(world, s, inv, q, r - 2, 2, 0, 1));
    }

    [Fact]
    public void AWallJoinsABlockAtItsOwnLevelAndBlocksGoInWallTiles()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakWall, 5);
        inv.Add(ItemId.OakBeam, 2);
        var players = new[] { s };
        var edits = new List<EditOp>();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakBeam));

        // Picking the beam means the beam's own cell; picking grass means the cell on top of it.
        Assert.Equal((q + 1, r, 0), ItemUse.WallCell(world, new Pick(q + 1, r, 0)));
        Assert.Equal((q + 1, r, 0), ItemUse.WallCell(world, new Pick(q + 1, r, 0, 0)));
        Assert.Equal((q + 3, r, 0), ItemUse.WallCell(world, new Pick(q + 3, r, -1)));

        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWall(world, s, inv, q + 1, r, 0, 0, 2, edits).Outcome);
        // A beam goes into the tile where the wall ends, and another on the far side of the first.
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakBeam, s, inv, new Pick(q + 3, r, -1), 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(q + 3, r, 0));
        Assert.True(world.Edits.HasWall(q + 2, r, 0, 0));
    }

    [Fact]
    public void WallsStopYouButYouCanBackAwayAndJumpOver()
    {
        var (world, s, q, r) = Flat();
        // A wall running north-west to south-east across the tile to the east.
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + 1, r + 1, Data: 2, Level: 0));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + 1, r, Data: 2, Level: 0));
        float wallX = Hex.Center(q + 1, r).X;

        for (int i = 0; i < 40; i++) PlayerSim.Step(ref s, new InputFrame(i, 1, 0), world);
        Assert.Equal(0f, s.Z);
        Assert.True(s.X < wallX - IslandWorld.WallHalfWidth - SimConfig.BodyRadius + 0.6f, $"walked through the wall: {s.X} vs {wallX}");
        float stopped = s.X;
        Assert.True(stopped > wallX - 9f, "stopped too far from the wall");

        // Backing away always works, even from right against it.
        PlayerSim.Step(ref s, new InputFrame(100, -1, 0), world);
        Assert.True(s.X < stopped);

        // A running jump clears it (1.3 over a 1 high wall).
        for (int i = 0; i < 4; i++) PlayerSim.Step(ref s, new InputFrame(200 + i, -1, 0), world);
        PlayerSim.Step(ref s, new InputFrame(300, 1, 0, true), world);
        for (int i = 0; i < 40; i++) PlayerSim.Step(ref s, new InputFrame(301 + i, 1, 0), world);
        Assert.True(s.X > wallX + 10f, $"didn't clear the wall: {s.X} vs {wallX}");
        Assert.Equal(0f, s.Z);
    }

    [Fact]
    public void TheAxeTakesASectionAndWallsSurviveASave()
    {
        var (world, s, q, r) = Flat();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakWall, 3);
        var players = new[] { s };
        var edits = new List<EditOp>();
        ItemUse.PlaceWall(world, s, inv, q, r, 0, 5, 3, edits);   // south-east: sections live at their far ends
        Assert.Equal(3, world.Edits.WallCount);
        Assert.True(world.Edits.HasWall(q, r + 1, 2, 0));

        var back = WorldSave.Decode(WorldSave.Capture(world, new DayNightClock()).Encode())!.Restore(new DayNightClock());
        Assert.Equal(3, back.Edits.WallCount);
        Assert.True(back.Edits.HasWall(q, r, 5, 0) && back.Edits.HasWall(q, r + 2, 5, 0));

        var pick = new Pick(q, r + 1, 0, (sbyte)(Pick.WallSide + 2));
        Assert.True(ItemUse.WouldActAt(world, ItemId.DriftersHatchet, s, pick, players));
        Assert.False(ItemUse.WouldActAt(world, ItemId.SimpleShovel, s, pick, players));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, pick, 0, 1, players, edits).Outcome);
        Assert.Equal(2, world.Edits.WallCount);
        Assert.False(world.Edits.HasWall(q, r, 5, 0));
        Assert.Equal(ItemId.OakWall, world.Drops.All[^1].Item);
        Assert.False(ItemUse.InReach(world, s, pick));
    }

    [Fact]
    public void WallsAndPlanksAreCrafted()
    {
        var wall = RecipeCatalog.UsedIn(ItemId.OakPlanks).Single(x => x.Output.Id == ItemId.OakWall);
        Assert.Equal(new ItemStack(ItemId.OakWall, 1), wall.Output);
        Assert.Equal(new ItemStack(ItemId.OakPlanks, 2), wall.Inputs.Single());
        Assert.Contains(RecipeCatalog.UsedIn(ItemId.OakLog), x => x.Output == new ItemStack(ItemId.OakPlanks, 4));
        Assert.Contains(RecipeCatalog.UsedIn(ItemId.OakLog), x => x.Output.Id == ItemId.OakBeam);
        Assert.True(ItemCatalog.Get(ItemId.OakWall).IsPlaceable);
        Assert.Equal(ItemCategory.Material, ItemCatalog.Get(ItemId.OakWall).Category);
    }

    [Fact]
    public void PushingIntoAWallAtAnAngleSlidesYouAlongIt()
    {
        var (world, s, q, r) = Flat();
        // A long wall running down to the south-east, a little south of where we stand.
        for (int i = -3; i < 8; i++) world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + i, r + 1, Data: 0, Level: 0));
        var (ax, ay) = Hex.Center(q, r + 1);
        var (bx, by) = Hex.Center(q + 1, r + 1);
        float len = System.MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        float ux = (bx - ax) / len, uy = (by - ay) / len;
        float Side(PlayerState p) => (p.X - ax) * -uy + (p.Y - ay) * ux;   // which side of the wall's line, and how far
        float Along(PlayerState p) => (p.X - ax) * ux + (p.Y - ay) * uy;

        // Walk straight south into it: we reach it, never cross it, and keep moving along it.
        float side0 = Side(s);
        for (int i = 0; i < 30; i++) PlayerSim.Step(ref s, new InputFrame(i + 1, 0, 1), world);
        float touching = Along(s);
        for (int i = 0; i < 20; i++) PlayerSim.Step(ref s, new InputFrame(100 + i, 0, 1), world);
        Assert.True(Side(s) * side0 > 0, "crossed the wall");
        Assert.True(System.MathF.Abs(Side(s)) < IslandWorld.WallHalfWidth + SimConfig.BodyRadius + 1f, "not against the wall");
        Assert.True(Along(s) > touching + 8f, $"did not slide along it: {Along(s) - touching}");

        // Square on, there is nothing to slide with: we stay where we are.
        float before = Along(s);
        for (int i = 0; i < 20; i++) PlayerSim.Step(ref s, new InputFrame(200 + i, -uy * System.MathF.Sign(-side0) , ux * System.MathF.Sign(-side0)), world);
        Assert.InRange(Along(s) - before, -3f, 3f);   // at most the last little gap being closed
        Assert.True(Side(s) * side0 > 0);
    }
}
