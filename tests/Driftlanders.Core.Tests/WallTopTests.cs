using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The tops of walls and fences (0.2.3): you can stand on them and build on them, but not walk up onto them.</summary>
public class WallTopTests
{
    /// <summary>A wall section from the spawn tile toward its south-east neighbour, standing on the ground.</summary>
    static (IslandWorld World, PlayerState S, int Q, int R, int Top, float Mx, float My, float Nx, float Ny, float Ax, float Ay) Start(WallKind kind = WallKind.OakWall)
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(0 | (int)kind << 2), Level: top));
        var (ax, ay) = Hex.Center(q, r);
        var (bx, by) = Hex.Center(q + 1, r);
        float len = MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay));
        float alx = (bx - ax) / len, aly = (by - ay) / len;
        var s = PlayerState.SpawnAt((ax + bx) / 2, (ay + by) / 2);
        s.Z = top;
        return (world, s, q, r, top, (ax + bx) / 2, (ay + by) / 2, -aly, alx, alx, aly);
    }

    [Theory]
    [InlineData(WallKind.OakWall)]
    [InlineData(WallKind.OakFence)]
    public void YouStandOnAWallWalkAlongItAndFallOffItsSide(WallKind kind)
    {
        var (world, s, _, _, top, mx, my, nx, ny, ax, ay) = Start(kind);
        s.Z = top + 1; s.OnGround = true;
        for (int i = 0; i < 30; i++) PlayerSim.Step(ref s, default, world);
        Assert.True(s.OnGround);
        Assert.Equal(top + 1, s.Z, 3);
        // Along it, a little way: still up there.
        for (int i = 0; i < 2; i++) PlayerSim.Step(ref s, new InputFrame { MoveX = ax, MoveY = ay }, world);
        Assert.True(s.OnGround);
        Assert.Equal(top + 1, s.Z, 3);
        // Off its side: down to the ground.
        for (int i = 0; i < 60; i++) PlayerSim.Step(ref s, new InputFrame { MoveX = nx, MoveY = ny }, world);
        Assert.True(s.OnGround);
        Assert.Equal(top, s.Z, 3);
    }

    [Fact]
    public void WalkingIntoAWallDoesNotClimbItButAJumpLandsOnIt()
    {
        var (world, s, _, _, top, mx, my, nx, ny, _, _) = Start();
        s.X = mx + nx * 9; s.Y = my + ny * 9;
        Assert.Equal(top, world.FloorBelowAtPixel(s.X, s.Y, top + 0.5f));
        var toward = new InputFrame { MoveX = -nx, MoveY = -ny };
        for (int i = 0; i < 60; i++) PlayerSim.Step(ref s, toward, world);
        Assert.Equal(top, s.Z, 3);                                                   // stopped by it, still on the ground
        Assert.True((s.X - mx) * nx + (s.Y - my) * ny > IslandWorld.WallHalfWidth);  // and on the side you came from

        // Jump, and steer onto it while in the air.
        bool landed = false;
        for (int i = 0; i < 120 && !landed; i++)
        {
            float off = (s.X - mx) * nx + (s.Y - my) * ny;
            var input = new InputFrame { Jump = i == 0, MoveX = off > 0.5f ? -nx : 0, MoveY = off > 0.5f ? -ny : 0 };
            PlayerSim.Step(ref s, input, world);
            landed = i > 0 && s.OnGround;
        }
        Assert.True(landed);
        Assert.Equal(top + 1, s.Z, 3);
    }

    [Fact]
    public void TheTopOfAWallCanBePickedAndBuiltOn()
    {
        var (world, s, q, r, top, _, _, _, _, _, _) = Start();
        var (fx, fy) = Hex.Center(q - 1, r);
        s.X = fx; s.Y = fy;                       // stand clear of the tile being built in
        var others = new[] { s };
        Assert.True(ItemUse.InReach(world, s, new Pick(q, r, top)));
        Assert.True(ItemUse.InReach(world, s, new Pick(q + 1, r, top)));
        Assert.False(ItemUse.InReach(world, s, new Pick(q, r + 1, top)));          // no wall ends there: nothing to pick in the air
        Assert.Equal((q, r, top + 1), ItemUse.BlockCell(world, new Pick(q, r, top)));
        Assert.True(ItemUse.CanPlaceAt(world, s, q, r, top + 1, others));
        Assert.False(ItemUse.CanPlaceAt(world, s, q, r + 1, top + 1, others));
        Assert.True(ItemUse.PlatformHeld(world, q + 1, r, top + 1));

        var inv = new Inventory();
        inv.Add(ItemId.OakBeam, 1);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakBeam, s, inv, new Pick(q, r, top), 0, 1, others, edits).Outcome);
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(q, r, top + 1));
    }
}
