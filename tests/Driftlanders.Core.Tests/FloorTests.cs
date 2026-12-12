using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Floor (0.2.3): the recipe, the area between two corners, half tiles along its edges, cost, taking it up.</summary>
public class FloorTests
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
        inv.Add(ItemId.OakFloor, 30);
        return (world, s, inv, q, r, top);
    }

    static int Bits(byte m) => System.Numerics.BitOperations.PopCount(m);

    [Fact]
    public void OnePlatformMakesSixFloors()
    {
        var recipe = RecipeCatalog.Get(17)!;
        Assert.Equal(new ItemStack(ItemId.OakFloor, 6), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakPlatform, 1) }, recipe.Inputs);
        Assert.True(ItemCatalog.Get(ItemId.OakFloor).IsPlaceable);
    }

    [Fact]
    public void TheAreaRunsBetweenTileCentresSoEdgeTilesAreHalfCovered()
    {
        // Three steps one way and two the next way round: corners at tile centres.
        var area = ItemUse.FloorArea(0, 0, 3 * 1 + 2 * 1, 3 * 0 + 2 * -1).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        // Inside: whole tiles.
        Assert.Equal(WorldEdits.WholeFloor, area[(2, -1)]);
        Assert.Equal(WorldEdits.WholeFloor, area[(3, -1)]);
        // Along an edge: half a tile (three of its six pieces).
        Assert.Equal(3, Bits(area[(1, 0)]));
        Assert.Equal(3, Bits(area[(2, 0)]));
        Assert.Equal(3, Bits(area[(1, -1)]));
        Assert.Equal(3, Bits(area[(4, -1)]));
        // At the corners: one piece at the sharp ones, two at the blunt ones.
        Assert.Equal(1, Bits(area[(0, 0)]));
        Assert.Equal(1, Bits(area[(5, -2)]));
        Assert.Equal(2, Bits(area[(3, 0)]));
        Assert.Equal(2, Bits(area[(2, -2)]));
        Assert.Equal(12, area.Count);
        // In all: 3 x 2 cells of the centre grid, each the size of one tile, so six tiles' worth of pieces.
        Assert.Equal(6 * 6, area.Values.Sum(Bits));
        // The same floor whichever corner is picked first.
        var back = ItemUse.FloorArea(5, -2, 0, 0).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        Assert.Equal(area.OrderBy(k => k.Key), back.OrderBy(k => k.Key));
        // In line or the same tile: no area.
        Assert.Empty(ItemUse.FloorArea(0, 0, 3, 0));
        Assert.Empty(ItemUse.FloorArea(0, 0, 0, 0));
    }

    [Fact]
    public void LayingItCostsOneFloorPerTileAndJoinsUpWithWhatIsThere()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal("Pick a corner that is not in line with the first.", ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r));
        int tiles = ItemUse.NewFloor(world, q, r, q + 2, r - 1, top).Count;
        Assert.Equal(4, tiles);   // a one by one patch touches four tiles, a corner of each: still one Oak Floor a tile
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r - 1));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 2, r - 1, edits).Outcome);
        Assert.Equal(30 - tiles, inv.Count(ItemId.OakFloor));
        Assert.Equal(tiles, edits.Count);
        Assert.Equal("Floor is already there.", ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r - 1));
        // The patch next to it shares an edge: the tiles along it get more of themselves covered.
        byte before = world.Edits.BoardsAt(q + 1, r, top);
        Assert.Equal(2, Bits(before));   // a blunt corner of the first patch
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 1, r + 1, edits).Outcome);
        Assert.Equal(4, Bits(world.Edits.BoardsAt(q + 1, r, top)));
        Assert.Equal(before, (byte)(world.Edits.BoardsAt(q + 1, r, top) & before));
        // Too few in the bag: nothing is laid.
        var poor = new Inventory();
        poor.Add(ItemId.OakFloor, 1);
        Assert.StartsWith("Needs ", ItemUse.FloorProblem(world, s, poor, q, r, top, q - 2, r + 1)!);
        Assert.Equal(default, ItemUse.PlaceFloor(world, s, poor, q, r, top, q - 2, r + 1, edits));
        // Out over nothing there is no surface to lie on.
        Assert.False(ItemUse.FloorHeld(world, q, r, top + 3));
    }

    [Fact]
    public void OnePieceOfATileCanBeLaidAndOnlyTheFirstOnATileCosts()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Null(ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 2, edits).Outcome);
        Assert.Equal(1 << 2, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(29, inv.Count(ItemId.OakFloor));
        Assert.Equal("Floor is already there.", ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, 2));
        // The rest of the same tile is free, a piece at a time or as part of an area.
        for (int k = 0; k < 6; k++) ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, k, edits);
        Assert.Equal(WorldEdits.WholeFloor, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(29, inv.Count(ItemId.OakFloor));
        Assert.Equal(3, ItemUse.FloorCost(world, q, r, q + 2, r - 1, top));   // four tiles, one of them boarded already
        // With none in the bag a bare tile can't be started, but one already started can be carried on.
        var none = new Inventory();
        Assert.Equal("Needs 1 Oak Floor.", ItemUse.FloorPieceProblem(world, s, none, q, r - 1, top, 0));
        ItemUse.PlaceFloorPiece(world, s, inv, q, r - 1, top, 0, edits);
        Assert.Null(ItemUse.FloorPieceProblem(world, s, none, q, r - 1, top, 1));
        Assert.NotNull(ItemUse.FloorPieceProblem(world, s, inv, q, r - 1, top + 3, 1));   // nothing to lie on up there
        // Which piece a point is in: piece k is between neighbours k and k + 1.
        for (int k = 0; k < 6; k++)
        {
            var (ax, ay) = Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
            var (bx, by) = Hex.Center(Hex.Neighbors[(k + 1) % 6].Dq, Hex.Neighbors[(k + 1) % 6].Dr);
            Assert.Equal(k, ItemUse.FloorPiece((ax + bx) * 0.2f, (ay + by) * 0.2f, i => Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr)));
        }
        var m = new PlaceFloorMsg(1, -2, 3, 1, -2, 4);
        Assert.Equal(m, PlaceFloorMsg.Decode(m.Encode()[1..]));
    }

    [Fact]
    public void AHatchetTakesATileOfItBackAndItComesUpWhenTheGroundGoes()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 2, r - 1, edits);
        inv.Add(ItemId.SimpleAxe);
        var onTop = new Pick(q + 1, r, top - 1);
        Assert.True(onTop.IsTop);
        Assert.Equal((q + 1, r, top), ItemUse.FloorPicked(world, onTop));
        Assert.True(ItemUse.WouldActAt(world, ItemId.SimpleAxe, s, onTop, new[] { s }));
        ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, onTop, 0, 1, new[] { s }, edits);
        Assert.Equal(0, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(1, world.Drops.All.Count(d => d.Item == ItemId.OakFloor));
        // Dig the ground from under another tile of it: the boards there come up too.
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 1, r - 1, top));
        world.Edits.Apply(new EditOp(EditKind.DigGround, q + 1, r - 1, Level: top - 1));
        ItemUse.SettleFloors(world, edits);
        Assert.Equal(0, world.Edits.BoardsAt(q + 1, r - 1, top));
        Assert.Equal(2, world.Drops.All.Count(d => d.Item == ItemId.OakFloor));
    }

    [Fact]
    public void FloorsAreSavedAndSent()
    {
        var (world, s, inv, q, r, top) = Start();
        ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 2, r - 1, new List<EditOp>());
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(world.Edits.Boards.OrderBy(k => k.Key), copy.Edits.Boards.OrderBy(k => k.Key));
        Assert.NotEmpty(copy.Edits.Boards);
        var m = new PlaceFloorMsg(1, -2, 3, 4, -5);
        var bytes = m.Encode();
        Assert.Equal((byte)Msg.PlaceFloor, bytes[0]);
        Assert.Equal(m, PlaceFloorMsg.Decode(bytes[1..]));
    }
}
