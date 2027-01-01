using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Wall Stairs (0.2.3): built into the side of an Oak Wall, sharing its space, climbing a level along it.</summary>
public class WallStairsTests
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
        inv.Add(ItemId.OakWallStairs, 2);
        return (world, s, inv, q, r, top);
    }

    [Fact]
    public void FourPlanksMakeWallStairsWhichNeedAWallOfAnyKindAndComeOffWithIt()
    {
        var recipe = RecipeCatalog.Get(21)!;
        Assert.Equal(new ItemStack(ItemId.OakWallStairs, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakPlanks, 4) }, recipe.Inputs);

        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.NotNull(ItemUse.WallStairsProblem(world, s, inv, q, r, 0, top));                       // no wall there
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: 0, Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(1 | (int)WallKind.OakFence << 2), Level: top));
        Assert.Null(ItemUse.WallStairsProblem(world, s, inv, q, r, 1, top));                          // a fence will do, like any wall kind (Miller, 0.2.4)
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(2 | (int)WallKind.StoneWall << 2), Level: top));
        Assert.Null(ItemUse.WallStairsProblem(world, s, inv, q, r, 2, top));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWallStairs(world, s, inv, q, r, 0, top, true, false, edits).Outcome);
        Assert.Equal(new WallStair(q, r, 0, top, true, false), world.Edits.WallStairAt(q, r, 0, top));
        Assert.True(world.Edits.HasWall(q, r, 0, top));                                               // the wall stays: they share its space
        Assert.Equal(1, inv.Count(ItemId.OakWallStairs));
        Assert.Equal(default, ItemUse.PlaceWallStairs(world, s, inv, q, r, 0, top, false, true, edits));   // one flight to a section

        // Saved and sent like any other edit.
        var again = new IslandWorld(7);
        foreach (var op in world.Edits.ToOps()) again.Edits.Apply(op);
        Assert.Equal(world.Edits.WallStairAt(q, r, 0, top), again.Edits.WallStairAt(q, r, 0, top));
        var m = new PlaceWallStairsMsg(2, -3, 4, 1, 3);
        Assert.Equal((byte)Msg.PlaceWallStairs, m.Encode()[0]);
        Assert.Equal(m, PlaceWallStairsMsg.Decode(m.Encode()[1..]));

        // A hatchet takes the stairs first and the wall next.
        inv.Add(ItemId.DriftersHatchet);
        var wall = new Pick(q, r, top, Pick.WallSide);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, wall, 0, 1, new[] { s }, edits);
        Assert.Null(world.Edits.WallStairAt(q, r, 0, top));
        Assert.True(world.Edits.HasWall(q, r, 0, top));
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakWallStairs);

        // And when the wall itself goes, stairs on it come off.
        inv.Add(ItemId.OakWallStairs);
        ItemUse.PlaceWallStairs(world, s, inv, q, r, 0, top, true, true, edits);
        world.Edits.Apply(new EditOp(EditKind.RemoveWall, q, r, Data: 0, Level: top));
        ItemUse.SettleWallStairs(world, edits);
        Assert.Null(world.Edits.WallStairAt(q, r, 0, top));
        Assert.Equal(2, world.Drops.All.Where(d => d.Item == ItemId.OakWallStairs).Sum(d => d.Count));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(0, false, false)]
    [InlineData(1, true, false)]
    [InlineData(2, false, true)]
    public void YouWalkUpWallStairsAlongTheWallAndBackDown(int dir, bool up, bool left)
    {
        var (world, s, _, q, r, top) = Start();
        // Two wall sections in a line, stairs on the second, so you come at them along the wall.
        var (dq, dr) = Hex.Neighbors[dir];
        int fq = up ? q : q + dq, fr = up ? r : r + dr;          // the tile at the foot of the flight
        int hq = up ? q + dq : q, hr = up ? r + dr : r;          // and at its head
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)dir, Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceWallStairs, q, r, Data: (byte)(dir | (up ? 4 : 0) | (left ? 8 : 0)), Level: top));
        var (ax, ay) = Hex.Center(fq, fr);
        var (bx, by) = Hex.Center(hq, hr);
        float ux = (bx - ax) / Hex.Width, uy = (by - ay) / Hex.Width;
        // Out from the wall on the stairs' side, far enough that the wall doesn't push you.
        var (hx, hy) = Hex.Center(q, r);
        var (nx0, ny0) = Hex.Center(q + dq, r + dr);
        float wx = (nx0 - hx) / Hex.Width, wy = (ny0 - hy) / Hex.Width;
        float sx = (left ? 1 : -1) * wy, sy = (left ? -1 : 1) * wx;
        s.X = ax - ux * 5 + sx * 5.5f; s.Y = ay - uy * 5 + sy * 5.5f; s.Z = top;
        Assert.Equal(top, world.FloorBelowAtPixel(s.X, s.Y, top + 0.5f));

        var go = new InputFrame { MoveX = ux, MoveY = uy };
        var back = new InputFrame { MoveX = -ux, MoveY = -uy };
        float last = s.Z, highest = s.Z;
        bool between = false;
        float Along() => ((s.X - ax) * ux + (s.Y - ay) * uy) / Hex.Width;
        for (int i = 0; i < 600 && Along() < 0.9f; i++)
        {
            PlayerSim.Step(ref s, go, world);
            Assert.True(s.OnGround, $"left the ground going up at z {s.Z}");
            Assert.True(s.Z >= last - 0.001f && s.Z - last < 0.3f, $"jumped from {last} to {s.Z}");
            between |= s.Z > top + 0.2f && s.Z < top + 0.8f;
            last = s.Z;
        }
        Assert.True(between);
        Assert.True(s.Z > top + 0.85f, $"only got to {s.Z - top}");
        for (int i = 0; i < 600 && Along() > -0.2f; i++)
        {
            PlayerSim.Step(ref s, back, world);
            Assert.True(s.OnGround, $"left the ground going down at z {s.Z}");
            Assert.True(s.Z <= last + 0.001f && last - s.Z < 0.3f, $"dropped from {last} to {s.Z}");
            last = s.Z;
        }
        Assert.Equal(top, s.Z, 3);
    }
}
