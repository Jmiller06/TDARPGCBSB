using System.Linq;
using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Doors (0.2.3): the recipe, hanging one in a wall line, opening it away from you, and what it blocks.</summary>
public class DoorTests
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
        inv.Add(ItemId.OakDoor, 3);
        return (world, s, inv, q, r, top);
    }

    /// <summary>A door one hex north of the player, on the section running south-east from there.</summary>
    static Door Hang(IslandWorld world, PlayerState s, Inventory inv, int q, int r, int top)
    {
        var edits = new List<EditOp>();
        int dq = q, dr = r - 1;
        Assert.Equal(top, world.ColumnTop(dq, dr));
        Assert.Equal(top, world.ColumnTop(dq + 1, dr));
        Assert.Null(ItemUse.DoorProblem(world, s, inv, dq, dr, top, 0));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, dq, dr, top, 0, edits).Outcome);
        Assert.Single(edits);
        return world.Edits.DoorAt(dq, dr, 0, top)!.Value;
    }

    [Fact]
    public void SixPlanksMakeOneDoor()
    {
        var recipe = RecipeCatalog.Get(13)!;
        Assert.Equal(new ItemStack(ItemId.OakDoor, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakPlanks, 6) }, recipe.Inputs);
        Assert.True(ItemCatalog.Get(ItemId.OakDoor).IsPlaceable);
    }

    [Fact]
    public void ItHangsOnOneSectionAndStandsTwoLevelsTall()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        Assert.Equal(2, inv.Count(ItemId.OakDoor));
        Assert.False(door.IsOpen);
        Assert.True(door.Fills(top) && door.Fills(top + 1) && !door.Fills(top + 2));
        Assert.NotNull(world.Edits.DoorAt(q + 1, r - 1, 3, top + 1));   // the same section seen from its other end
        // Nothing else goes in the same place: no second door, no wall through it.
        Assert.NotNull(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0));
        Assert.NotNull(ItemUse.DoorProblem(world, s, inv, q + 1, r - 1, top + 1, 3));
        inv.Add(ItemId.OakWall, 5);
        Assert.Equal("A door is in the way.", ItemUse.WallProblem(world, s, inv, q - 1, r - 1, top, 0, 3));
    }

    [Fact]
    public void ItLinesUpWithWallsAndHingesOnThem()
    {
        var (world, s, inv, q, r, top) = Start();
        // A wall ending at the second tile: the door hangs from there.
        var (wq, wr, wd) = WorldEdits.WallHome(q + 1, r - 1, 0);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, wq, wr, Data: (byte)wd, Level: top));
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, q, r - 1, top, 0, edits).Outcome);
        var door = world.Edits.DoorAt(q, r - 1, 0, top)!.Value;
        Assert.Equal(Hex.Center(q + 1, r - 1), door.Hinge);
    }

    [Fact]
    public void ItOpensAwayFromWhoeverOpensItAndShutsAgain()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        var edits = new List<EditOp>();
        int me = door.SideOf(s.X, s.Y);
        Assert.True(ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, false, edits));
        var open = world.Edits.DoorAt(door.Q, door.R, door.Dir, door.Level)!.Value;
        Assert.Equal(-me, open.Swing);
        // Its free edge is now on the far side of the doorway from the player.
        var (_, _, fx, fy) = open.Leaf;
        Assert.Equal(-me, door.SideOf(fx, fy));
        // Again: it shuts.
        Assert.True(ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, false, edits));
        Assert.False(world.Edits.DoorAt(door.Q, door.R, door.Dir, door.Level)!.Value.IsOpen);
        // From the other side it opens the other way.
        var (ox, oy) = Hex.Center(q, r - 2);
        var other = s with { X = ox, Y = oy };
        Assert.Equal(-me, door.SideOf(ox, oy));
        Assert.True(ItemUse.UseDoor(world, other, inv, door.Q, door.R, door.Dir, door.Level, false, edits));
        Assert.Equal(me, world.Edits.DoorAt(door.Q, door.R, door.Dir, door.Level)!.Value.Swing);
    }

    [Fact]
    public void ShutItBlocksTheWayOpenItLetsYouThrough()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        var (a, b) = door.Ends;
        // Walking across the middle of the doorway, at foot height.
        float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
        float nx = -(b.Y - a.Y) / Hex.Width, ny = (b.X - a.X) / Hex.Width;
        float fromX = mx + nx * 6, fromY = my + ny * 6, toX = mx - nx * 1, toY = my - ny * 1;
        Assert.True(world.WallBlocksMove(fromX, fromY, toX, toY, top, SimConfig.BodyRadius, 1.6f));
        Assert.True(world.WallBlocksMove(fromX, fromY, toX, toY, top + 1, SimConfig.BodyRadius, 0.5f));   // it is two levels tall
        Assert.False(world.WallBlocksMove(fromX, fromY, toX, toY, top + 2, SimConfig.BodyRadius, 1.6f));  // but no taller
        ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, false, new List<EditOp>());
        Assert.False(world.WallBlocksMove(fromX, fromY, toX, toY, top, SimConfig.BodyRadius, 1.6f));
    }

    [Fact]
    public void AHatchetTakesItDownAsAnOakDoor()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        var edits = new List<EditOp>();
        Assert.False(ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, true, edits));   // no hatchet
        inv.Add(ItemId.DriftersHatchet);
        Assert.True(ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, true, edits));
        Assert.Empty(world.Edits.Doors);
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakDoor);
    }

    [Fact]
    public void ItIsOutOfReachFromAfar()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        var (fx, fy) = Hex.Center(q, r + 6);
        Assert.False(ItemUse.UseDoor(world, s with { X = fx, Y = fy }, inv, door.Q, door.R, door.Dir, door.Level, false, new List<EditOp>()));
    }

    [Fact]
    public void OpenDoorsAreSavedAndSentToLateJoiners()
    {
        var (world, s, inv, q, r, top) = Start();
        var door = Hang(world, s, inv, q, r, top);
        ItemUse.UseDoor(world, s, inv, door.Q, door.R, door.Dir, door.Level, false, new List<EditOp>());
        var copy = new IslandWorld(7);
        var bytes = EditOp.EncodeList(world.Edits.ToOps());
        foreach (var op in EditOp.DecodeList(bytes)!) copy.Edits.Apply(op);
        Assert.Equal(world.Edits.Doors, copy.Edits.Doors);
    }

    [Fact]
    public void DoorMessagesRoundTrip()
    {
        var m = new DoorMsg(3, -4, 2, 1, true);
        var bytes = m.Encode();
        Assert.Equal((byte)Msg.Door, bytes[0]);
        Assert.Equal(m, DoorMsg.Decode(bytes[1..]));
        var p = new PlaceDoorMsg(-1, 5, 3, 4);
        Assert.Equal(p, PlaceDoorMsg.Decode(p.Encode()[1..]));
    }

    // ---- Oak Fence Gate (0.2.3): works like the door, one level high, opens in the middle. ----

    static Door HangGate(IslandWorld world, PlayerState s, Inventory inv, int q, int r, int top, bool wallAtFarEnd = false)
    {
        inv.Add(ItemId.OakFenceGate, 2);
        if (wallAtFarEnd)
        {
            var (wq, wr, wd) = WorldEdits.WallHome(q + 1, r - 1, 0);
            world.Edits.Apply(new EditOp(EditKind.PlaceWall, wq, wr, Data: (byte)(wd | (int)WallKind.OakFence << 2), Level: top));
        }
        var edits = new List<EditOp>();
        Assert.Null(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0, DoorKind.OakFenceGate));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, q, r - 1, top, 0, edits, DoorKind.OakFenceGate).Outcome);
        return world.Edits.DoorAt(q, r - 1, 0, top)!.Value;
    }

    [Fact]
    public void AFenceTwoSticksAndTwoFiberMakeAGate()
    {
        var recipe = RecipeCatalog.Get(16)!;
        Assert.Equal(new ItemStack(ItemId.OakFenceGate, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakFence, 1), new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 2) }, recipe.Inputs);
        Assert.True(ItemCatalog.Get(ItemId.OakFenceGate).IsPlaceable);
        Assert.Equal(DoorKind.OakFenceGate, ItemUse.DoorKindOf(ItemId.OakFenceGate));
    }

    [Fact]
    public void AGateIsOneLevelHighAndNeedsAGateToHang()
    {
        var (world, s, inv, q, r, top) = Start();
        Assert.Equal("Needs an Oak Fence Gate.", ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0, DoorKind.OakFenceGate));
        var gate = HangGate(world, s, inv, q, r, top);
        Assert.True(gate.IsGate);
        Assert.Equal(1, inv.Count(ItemId.OakFenceGate));
        Assert.Equal(3, inv.Count(ItemId.OakDoor));
        Assert.True(gate.Fills(top) && !gate.Fills(top + 1));
        Assert.Null(world.Edits.DoorAt(q, r - 1, 0, top + 1));
        // Nothing else on its section, but there is room above it.
        Assert.NotNull(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0, DoorKind.OakFenceGate));
        Assert.NotNull(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AGateOpensInTheMiddleBothHalvesAwayFromYou(bool wallAtFarEnd)
    {
        var (world, s, inv, q, r, top) = Start();
        var gate = HangGate(world, s, inv, q, r, top, wallAtFarEnd);
        Assert.Equal(wallAtFarEnd, gate.Hinge == Hex.Center(q + 1, r - 1));
        var (a, b) = gate.Ends;
        float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
        // Shut: two halves, one from each end, meeting in the middle.
        var shut = new List<(float HX, float HY, float FX, float FY)>(gate.LeavesNow);
        Assert.Equal(2, shut.Count);
        Assert.Contains(shut, l => (l.HX, l.HY) == a);
        Assert.Contains(shut, l => (l.HX, l.HY) == b);
        foreach (var l in shut) { Assert.Equal(mx, l.FX, 3); Assert.Equal(my, l.FY, 3); }

        int me = gate.SideOf(s.X, s.Y);
        Assert.True(ItemUse.UseDoor(world, s, inv, gate.Q, gate.R, gate.Dir, gate.Level, false, new List<EditOp>()));
        var open = world.Edits.DoorAt(gate.Q, gate.R, gate.Dir, gate.Level)!.Value;
        Assert.Equal(-me, open.Swing);
        var leaves = new List<(float HX, float HY, float FX, float FY)>(open.LeavesNow);
        Assert.Equal(2, leaves.Count);
        foreach (var l in leaves)
        {
            // Each half stays on its own post and its free edge is on the far side from the player, half a section out.
            Assert.Equal(-me, gate.SideOf(l.FX, l.FY));
            Assert.Equal(Hex.Width / 2, MathF.Sqrt((l.FX - l.HX) * (l.FX - l.HX) + (l.FY - l.HY) * (l.FY - l.HY)), 2);
        }
        Assert.Contains(leaves, l => (l.HX, l.HY) == a);
        Assert.Contains(leaves, l => (l.HX, l.HY) == b);
        // From the other side it opens the other way.
        ItemUse.UseDoor(world, s, inv, gate.Q, gate.R, gate.Dir, gate.Level, false, new List<EditOp>());
        var (ox, oy) = Hex.Center(q, r - 2);
        Assert.True(ItemUse.UseDoor(world, s with { X = ox, Y = oy }, inv, gate.Q, gate.R, gate.Dir, gate.Level, false, new List<EditOp>()));
        Assert.Equal(me, world.Edits.DoorAt(gate.Q, gate.R, gate.Dir, gate.Level)!.Value.Swing);
    }

    [Fact]
    public void AShutGateBlocksLikeAFenceAndAnOpenOneLetsYouThrough()
    {
        var (world, s, inv, q, r, top) = Start();
        var gate = HangGate(world, s, inv, q, r, top);
        var (a, b) = gate.Ends;
        float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
        float nx = -(b.Y - a.Y) / Hex.Width, ny = (b.X - a.X) / Hex.Width;
        float fromX = mx + nx * 6, fromY = my + ny * 6, toX = mx - nx * 1, toY = my - ny * 1;
        Assert.True(world.WallBlocksMove(fromX, fromY, toX, toY, top, SimConfig.BodyRadius, 1.6f));
        Assert.False(world.WallBlocksMove(fromX, fromY, toX, toY, top + 1, SimConfig.BodyRadius, 0.5f));   // one level: you can jump it
        ItemUse.UseDoor(world, s, inv, gate.Q, gate.R, gate.Dir, gate.Level, false, new List<EditOp>());
        Assert.False(world.WallBlocksMove(fromX, fromY, toX, toY, top, SimConfig.BodyRadius, 1.6f));
    }

    [Fact]
    public void AGateComesDownAsAGateAndIsSavedAsOne()
    {
        var (world, s, inv, q, r, top) = Start();
        var gate = HangGate(world, s, inv, q, r, top);
        ItemUse.UseDoor(world, s, inv, gate.Q, gate.R, gate.Dir, gate.Level, false, new List<EditOp>());
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(world.Edits.Doors, copy.Edits.Doors);
        Assert.True(copy.Edits.Doors[0].IsGate && copy.Edits.Doors[0].IsOpen);
        var p = new PlaceDoorMsg(-1, 5, 3, 4, 1);
        Assert.Equal(p, PlaceDoorMsg.Decode(p.Encode()[1..]));

        inv.Add(ItemId.DriftersHatchet);
        Assert.True(ItemUse.UseDoor(world, s, inv, gate.Q, gate.R, gate.Dir, gate.Level, true, new List<EditOp>()));
        Assert.Empty(world.Edits.Doors);
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakFenceGate);
        Assert.DoesNotContain(world.Drops.All, d => d.Item == ItemId.OakDoor);
    }

    [Fact]
    public void ADoorOrGateHungOverAWallOrFenceReplacesIt()
    {
        var (world, s, inv, q, r, top) = Start();
        // Two storeys of wall on the section north of the player, and a fence on the next one along.
        var (wq, wr, wd) = WorldEdits.WallHome(q, r - 1, 0);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, wq, wr, Data: (byte)wd, Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, wq, wr, Data: (byte)wd, Level: top + 1));
        var (fq, fr, fd) = WorldEdits.WallHome(q + 1, r - 1, 0);
        Assert.Equal(top, world.ColumnTop(q + 2, r - 1));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, fq, fr, Data: (byte)(fd | (int)WallKind.OakFence << 2), Level: top));

        var edits = new List<EditOp>();
        Assert.Null(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, q, r - 1, top, 0, edits).Outcome);
        Assert.NotNull(world.Edits.DoorAt(q, r - 1, 0, top));
        Assert.False(world.Edits.HasWall(q, r - 1, 0, top) || world.Edits.HasWall(q, r - 1, 0, top + 1));
        Assert.Equal(2, world.Drops.All.Where(d => d.Item == ItemId.OakWall).Sum(d => d.Count));
        Assert.Equal(3, edits.Count);   // two walls out, one door in: all sent on to the other players

        inv.Add(ItemId.OakFenceGate);
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, q + 1, r - 1, top, 0, edits, DoorKind.OakFenceGate).Outcome);
        Assert.True(world.Edits.DoorAt(q + 1, r - 1, 0, top)!.Value.IsGate);
        Assert.False(world.Edits.HasWall(q + 1, r - 1, 0, top));
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakFence);
        // Still never over another door.
        Assert.NotNull(ItemUse.DoorProblem(world, s, inv, q, r - 1, top, 0));

        // And it all survives a save.
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(world.Edits.Doors, copy.Edits.Doors);
        Assert.False(copy.Edits.HasWall(q, r - 1, 0, top));
    }
}
