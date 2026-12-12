using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Swapping standing wall sections for another kind (0.2.3): walls for windows and back, one section or a row.</summary>
public class WallSwapTests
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
        inv.Add(ItemId.WoodWindowFrame, 2);
        // Three Oak Walls in a row heading south-east from the start.
        for (int i = 0; i < 3; i++) world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + i, r, Data: 0, Level: top));
        return (world, s, inv, q, r, top);
    }

    [Fact]
    public void AWindowReplacesAWallAndTheWallComesBack()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.True(ItemUse.WallSwappable(world, q + 1, r, top, 0, WallKind.WoodWindowFrame));
        Assert.False(ItemUse.WallSwappable(world, q + 1, r, top, 0, WallKind.OakWall));      // already that
        Assert.False(ItemUse.WallSwappable(world, q + 3, r, top, 0, WallKind.WoodWindowFrame));   // nothing stands there
        Assert.Equal(UseOutcome.Placed, ItemUse.SwapWalls(world, s, inv, q + 1, r, top, 0, 1, WallKind.WoodWindowFrame, edits).Outcome);
        Assert.Equal(WallKind.WoodWindowFrame, world.Edits.WallKindAt(q + 1, r, 0, top));
        Assert.Equal(WallKind.OakWall, world.Edits.WallKindAt(q, r, 0, top));
        Assert.Equal(1, inv.Count(ItemId.WoodWindowFrame));
        Assert.Equal(1, inv.Count(ItemId.OakWall));
        // And back again, with the wall that came off.
        Assert.Equal(UseOutcome.Placed, ItemUse.SwapWalls(world, s, inv, q + 1, r, top, 0, 1, WallKind.OakWall, edits).Outcome);
        Assert.Equal(WallKind.OakWall, world.Edits.WallKindAt(q + 1, r, 0, top));
        Assert.Equal(2, inv.Count(ItemId.WoodWindowFrame));
        Assert.Equal(0, inv.Count(ItemId.OakWall));
        // The other players' worlds follow from the edits.
        var copy = new IslandWorld(7);
        for (int i = 0; i < 3; i++) copy.Edits.Apply(new EditOp(EditKind.PlaceWall, q + i, r, Data: 0, Level: top));
        foreach (var op in edits) copy.Edits.Apply(op);
        Assert.Equal(WallKind.OakWall, copy.Edits.WallKindAt(q + 1, r, 0, top));
    }

    [Fact]
    public void ARowIsSwappedTogetherIfThereAreEnough()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal(3, ItemUse.WallSwapCount(world, q, r, top, 0, 3, WallKind.WoodWindowFrame));
        Assert.Equal("Needs 3 Wood Window Frames.", ItemUse.WallSwapProblem(world, s, inv, q, r, top, 0, 3, WallKind.WoodWindowFrame));
        Assert.Equal(default, ItemUse.SwapWalls(world, s, inv, q, r, top, 0, 3, WallKind.WoodWindowFrame, edits));
        inv.Add(ItemId.WoodWindowFrame, 1);
        // One of the three is a window already: it is left alone and costs nothing.
        world.Edits.Apply(new EditOp(EditKind.RemoveWall, q + 2, r, Data: 0, Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + 2, r, Data: (byte)((int)WallKind.WoodWindowFrame << 2), Level: top));
        Assert.Equal(UseOutcome.Placed, ItemUse.SwapWalls(world, s, inv, q, r, top, 0, 3, WallKind.WoodWindowFrame, edits).Outcome);
        for (int i = 0; i < 3; i++) Assert.Equal(WallKind.WoodWindowFrame, world.Edits.WallKindAt(q + i, r, 0, top));
        Assert.Equal(1, inv.Count(ItemId.WoodWindowFrame));
        Assert.Equal(2, inv.Count(ItemId.OakWall));
        Assert.Equal("Nothing to replace there.", ItemUse.WallSwapProblem(world, s, inv, q, r, top, 0, 3, WallKind.WoodWindowFrame));
    }

    [Fact]
    public void AWallWithStairsBuiltInStaysAndTheMessageRoundTrips()
    {
        var (world, s, inv, q, r, top) = Start();
        var stairs = new Inventory();
        stairs.Add(ItemId.OakWallStairs, 1);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceWallStairs(world, s, stairs, q, r, 0, top, true, false, edits).Outcome);
        Assert.False(ItemUse.WallSwappable(world, q, r, top, 0, WallKind.WoodWindowFrame));
        Assert.Equal(2, ItemUse.WallSwapCount(world, q, r, top, 0, 3, WallKind.WoodWindowFrame));
        var m = new SwapWallsMsg(3, -4, 2, 1, 5, 2);
        Assert.Equal(m, SwapWallsMsg.Decode(m.Encode()[1..]));
        Assert.Equal(23, (int)Msg.SwapWalls);
    }
}
