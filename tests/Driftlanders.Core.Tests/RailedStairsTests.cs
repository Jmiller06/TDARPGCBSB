using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>0.3 (Miller): stair blocks are rectangles, not hexes; railed stairs (a stair block and two fences) keep you on them.</summary>
public class RailedStairsTests
{
    /// <summary>A flight climbing toward neighbour dir in the tile next to spawn, and a player standing half way up it.</summary>
    static (IslandWorld World, PlayerState S, float Cx, float Cy, int Top) OnAFlight(BlockKind kind, int dir)
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        var (dq, dr) = Hex.Neighbors[dir];
        Assert.Equal(top, world.ColumnTop(q + dq, r + dr));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + dq, r + dr, Data: (byte)BlockKindExtensions.Stairs(kind, dir), Level: top));
        var (cx, cy) = Hex.Center(q + dq, r + dr);
        var s = PlayerState.SpawnAt(cx, cy);
        s.Z = top + 0.5f;
        s.OnGround = true;
        return (world, s, cx, cy, top);
    }

    static (float X, float Y) Across(int dir)
    {
        var (nx, ny) = Hex.Center(Hex.Neighbors[dir].Dq, Hex.Neighbors[dir].Dr);
        float len = MathF.Sqrt(nx * nx + ny * ny);
        return (-ny / len, nx / len);
    }

    [Fact]
    public void AStairBlockAndTwoFencesMakeRailedStairs()
    {
        Assert.Equal(new[] { new ItemStack(ItemId.OakStairs, 1), new ItemStack(ItemId.OakFence, 2) }, RecipeCatalog.Get(39)!.Inputs);
        Assert.Equal(new ItemStack(ItemId.OakRailStairs, 1), RecipeCatalog.Get(39)!.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.StoneStairs, 1), new ItemStack(ItemId.OakFence, 2) }, RecipeCatalog.Get(40)!.Inputs);
        Assert.Equal(new ItemStack(ItemId.StoneRailStairs, 1), RecipeCatalog.Get(40)!.Output);
        Assert.True(BlockKind.OakRailStairs3.IsRailedStairs() && BlockKind.OakRailStairs3.IsStairs());
        Assert.Equal(3, BlockKind.OakRailStairs3.StairDir());
        Assert.True(BlockKind.StoneRailStairs0.IsStone());
        Assert.False(BlockKind.OakStairs0.IsRailedStairs());
        Assert.Equal(BlockKind.StoneRailStairs4, BlockKindExtensions.Stairs(BlockKind.StoneRailStairs0, 4));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void AFlightIsARectangleAcrossItsTile(int dir)
    {
        var (world, _, cx, cy, top) = OnAFlight(BlockKind.OakStairs0, dir);
        var (ax, ay) = Across(dir);
        // Half way up, in the middle and near its side: a tread. Out in the corner of the hex beside it: none.
        Assert.Equal(top + 0.5f, world.StairsBelowAtPixel(cx, cy, top + 1)!.Value, 3);
        float w = IslandWorld.StairHalfWidth;
        Assert.NotNull(world.StairsBelowAtPixel(cx + ax * (w - 0.5f), cy + ay * (w - 0.5f), top + 1));
        Assert.Null(world.StairsBelowAtPixel(cx + ax * (w + 2f), cy + ay * (w + 2f), top + 1));
    }

    /// <summary>Walks sideways for a second from half way up; where do you end up across the flight?</summary>
    static float WalkSideways(IslandWorld world, ref PlayerState s, int dir, float cx, float cy, bool jump)
    {
        var (ax, ay) = Across(dir);
        for (int i = 0; i < 30; i++)
            PlayerSim.Step(ref s, new InputFrame(i, ax, ay, Jump: jump && i == 0), world);
        return (s.X - cx) * ax + (s.Y - cy) * ay;
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    public void RailsStopYouWalkingOffTheSideButPlainStairsDoNot(int dir)
    {
        var (plain, s, cx, cy, _) = OnAFlight(BlockKind.OakStairs0, dir);
        Assert.True(WalkSideways(plain, ref s, dir, cx, cy, jump: false) > IslandWorld.StairHalfWidth + 2f);

        var (railed, r, rx, ry, top) = OnAFlight(BlockKind.OakRailStairs0, dir);
        float across = WalkSideways(railed, ref r, dir, rx, ry, jump: false);
        Assert.InRange(across, 0f, IslandWorld.StairHalfWidth);
        Assert.True(r.OnGround);
        Assert.InRange(r.Z, top + 0.2f, top + 0.8f);   // still on the treads
    }

    [Fact]
    public void YouCanJumpOverARail()
    {
        var (world, s, cx, cy, top) = OnAFlight(BlockKind.OakRailStairs0, 2);
        float across = WalkSideways(world, ref s, 2, cx, cy, jump: true);
        Assert.True(across > IslandWorld.StairHalfWidth + 2f, $"stopped at {across}");
    }

    [Fact]
    public void YouCanStandOnARailTop()
    {
        var (world, _, cx, cy, top) = OnAFlight(BlockKind.OakRailStairs0, 2);
        var (ax, ay) = Across(2);
        float w = IslandWorld.StairHalfWidth;
        float rail = top + 0.5f + IslandWorld.RailHeight;
        // Coming down from a jump onto the rail half way up: it holds you.
        Assert.Equal(rail, PlayerSim.Footing(world, cx + ax * w, cy + ay * w, rail + 0.1f, 0f), 3);
        // And it is a wall to someone beside it on the ground below its top.
        Assert.True(world.WallDistance(cx + ax * (w + 1f), cy + ay * (w + 1f), top, SimConfig.BodyHeight) < IslandWorld.WallHalfWidth + SimConfig.BodyRadius);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void YouStillWalkStraightUpARailedFlight(int dir)
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        var (dq, dr) = Hex.Neighbors[dir];
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + dq, r + dr, Data: (byte)BlockKindExtensions.Stairs(BlockKind.OakRailStairs0, dir), Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 2 * dq, r + 2 * dr, Data: (byte)BlockKind.OakPlatform, Level: top + 1));
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        s.Z = top;
        var (nx, ny) = Hex.Center(dq, dr);
        float len = MathF.Sqrt(nx * nx + ny * ny);
        for (int i = 0; i < 600 && IslandWorld.DistToCenter(s.X, s.Y, q + 2 * dq, r + 2 * dr) > 2f; i++)
            PlayerSim.Step(ref s, new InputFrame(i, nx / len, ny / len), world);
        Assert.Equal(top + 1, s.Z, 3);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    public void StairsAlsoClimbDueEastAndWest(int dir)
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        // A flight in the hex two columns over climbing back toward you, its foot at your side.
        var (dq, dr) = Hex.Lines[dir];
        Assert.Equal(top, world.ColumnTop(q + dq, r + dr));
        var kind = BlockKindExtensions.Stairs(BlockKind.OakStairs0, dir);
        Assert.Equal(dir, kind.StairDir());
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + dq, r + dr, Data: (byte)kind, Level: top));
        var (cx, cy) = Hex.Center(q + dq, r + dr);
        var (ux, uy) = (dir == Hex.East ? 1f : -1f, 0f);
        Assert.Equal(top + 0.5f, world.StairsBelowAtPixel(cx, cy, top + 1)!.Value, 3);
        Assert.Equal(top + 1f, world.StairsBelowAtPixel(cx + ux * IslandWorld.StairHalfLength, cy, top + 1)!.Value, 3);
        Assert.Equal(top + 0f, world.StairsBelowAtPixel(cx - ux * IslandWorld.StairHalfLength, cy, top + 1)!.Value, 3);
        // The flight's corners reach a little past its hex: those count too.
        float cornerX = cx + ux * (IslandWorld.StairHalfLength - 0.5f), cornerY = cy + IslandWorld.StairHalfWidth - 0.5f;
        Assert.NotEqual(Hex.FromPixel(cornerX, cornerY), (q + dq, r + dr));
        Assert.NotNull(world.StairsBelowAtPixel(cornerX, cornerY, top + 1));
    }
}
