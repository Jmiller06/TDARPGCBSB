using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Stairs (0.2.3): the recipe, turning them six ways, and walking smoothly up and down a level.</summary>
public class StairsTests
{
    static (IslandWorld World, PlayerState S, Inventory Inv, int Q, int R, int Top) Start()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.OakStairs, 3);
        return (world, s, inv, q, r, top);
    }

    [Fact]
    public void FourLogsOrBeamsMakeAStairBlockAndItGoesDownTurnedAnyOfSixWays()
    {
        var recipe = RecipeCatalog.Get(19)!;
        Assert.Equal(new ItemStack(ItemId.OakStairs, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakLog, 4) }, recipe.Inputs);
        Assert.Equal(new ItemStack(ItemId.OakStairs, 1), RecipeCatalog.Get(20)!.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakBeam, 4) }, RecipeCatalog.Get(20)!.Inputs);
        Assert.Equal("Oak Stair Block", ItemCatalog.Get(ItemId.OakStairs).Name);

        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal(top, world.ColumnTop(q + 1, r));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 4, new[] { s }, edits).Outcome);
        Assert.Equal(BlockKindExtensions.Stairs(4), world.Edits.BlockAt(q + 1, r, top));
        Assert.Equal(4, world.Edits.BlockAt(q + 1, r, top).StairDir());
        Assert.Equal(2, inv.Count(ItemId.OakStairs));
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 0, new[] { s }, edits));   // the cell is taken
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q, r - 1, top, 8, new[] { s }, edits));   // no such way to turn (6 and 7 are east and west since 0.3)
        // They don't stop you or hold other blocks up, and a hatchet takes them back as Oak Stairs.
        Assert.False(world.Edits.BlockAt(q + 1, r, top).IsSolid());
        inv.Add(ItemId.DriftersHatchet);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q + 1, r, top), 0, 1, new[] { s }, edits);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q + 1, r, top));
        Assert.True(inv.Count(ItemId.OakStairs) == 3 || world.Drops.All.Any(d => d.Item == ItemId.OakStairs));
        // A stair block keeps out of a tile that a wall runs into.
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + 1, r, Data: 0, Level: top));
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 0, new[] { s }, edits));
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q + 2, r, top, 0, new[] { s }, edits));
        Assert.False(ItemUse.WouldActAt(world, ItemId.OakStairs, s, new Pick(q + 1, r, top - 1), new[] { s }));
        var m = new PlaceStairsMsg(2, -3, 4, 5);
        Assert.Equal((byte)Msg.PlaceStairs, m.Encode()[0]);
        Assert.Equal(m, PlaceStairsMsg.Decode(m.Encode()[1..]));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    [InlineData(4)]
    public void YouWalkUpAFlightAndBackDownWithoutLeavingTheGround(int dir)
    {
        var (world, s, _, q, r, top) = Start();
        var (dq, dr) = Hex.Neighbors[dir];
        Assert.Equal(top, world.ColumnTop(q + dq, r + dr));
        // A flight in the next tile climbing away from you, and a platform on a beam beyond it, one level up.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + dq, r + dr, Data: (byte)BlockKindExtensions.Stairs(dir), Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 2 * dq, r + 2 * dr, Data: (byte)BlockKind.OakPlatform, Level: top + 1));
        var (nx, ny) = Hex.Center(dq, dr);
        float len = MathF.Sqrt(nx * nx + ny * ny);
        var go = new InputFrame { MoveX = nx / len, MoveY = ny / len };
        var back = new InputFrame { MoveX = -nx / len, MoveY = -ny / len };

        var (tx, ty) = Hex.Center(q + 2 * dq, r + 2 * dr);
        float last = s.Z;
        bool between = false;
        for (int i = 0; i < 600 && IslandWorld.DistToCenter(s.X, s.Y, q + 2 * dq, r + 2 * dr) > 2f; i++)
        {
            PlayerSim.Step(ref s, go, world);
            Assert.True(s.OnGround, $"left the ground going up at z {s.Z}");
            Assert.True(s.Z >= last - 0.001f && s.Z - last < 0.3f, $"jumped from {last} to {s.Z}");
            between |= s.Z > top + 0.2f && s.Z < top + 0.8f;
            last = s.Z;
        }
        Assert.True(between);                       // it was a slope, not one big step
        Assert.Equal(top + 1, s.Z, 3);
        Assert.True(MathF.Abs(s.X - tx) < 3f && MathF.Abs(s.Y - ty) < 3f);

        for (int i = 0; i < 600 && IslandWorld.DistToCenter(s.X, s.Y, q, r) > 2f; i++)
        {
            PlayerSim.Step(ref s, back, world);
            Assert.True(s.OnGround, $"left the ground going down at z {s.Z}");
            Assert.True(s.Z <= last + 0.001f && last - s.Z < 0.3f, $"dropped from {last} to {s.Z}");
            last = s.Z;
        }
        Assert.Equal(top, s.Z, 3);
    }
}
