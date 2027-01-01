using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>
/// Floor A and Floor B (Miller, 0.4.2): the same floors cut two ways, triangles on the tile's edges (A) or the first
/// kites (B), a tile all one or the other, crafted into each other one for one.
/// </summary>
public class FloorShapeTests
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
        inv.Add(ItemId.OakFloorA, 30);
        return (world, s, inv, q, r, top);
    }

    static int Bits(byte m) => System.Numerics.BitOperations.PopCount(m);

    [Fact]
    public void EachMaterialHasAFloorAAndAFloorBThatCraftIntoEachOther()
    {
        foreach (var made in BuildMaterial.All)
        {
            Assert.Equal(FloorShape.Kite, ItemUse.ShapeOf(made.Floor));
            Assert.Equal(FloorShape.Triangle, ItemUse.ShapeOf(made.FloorA));
            Assert.EndsWith(" Floor B", ItemCatalog.Get(made.Floor).Name);
            Assert.EndsWith(" Floor A", ItemCatalog.Get(made.FloorA).Name);
            Assert.Same(made, BuildMaterial.OfFloor(made.FloorA));
            if (made.Unbreakable) continue;   // Cosmium has no recipes: it comes only with the Creator Canvas
            var inv = new Inventory();
            inv.Add(made.Floor, 3);
            var toA = RecipeCatalog.All.Single(x => x.Inputs.Length == 1 && x.Inputs[0].Id == made.Floor && x.Output.Id == made.FloorA);
            var toB = RecipeCatalog.All.Single(x => x.Inputs.Length == 1 && x.Inputs[0].Id == made.FloorA && x.Output.Id == made.Floor);
            Assert.Equal((1, 1), (toA.Inputs[0].Count, toA.Output.Count));
            Assert.Equal((1, 1), (toB.Inputs[0].Count, toB.Output.Count));
            Assert.Equal(3, Crafting.Craft(inv, toA, 3));
            Assert.Equal(3, inv.Count(made.FloorA));
            Assert.Equal(1, Crafting.Craft(inv, toB, 1));
            Assert.Equal((1, 2), (inv.Count(made.Floor), inv.Count(made.FloorA)));
        }
    }

    [Fact]
    public void PiecesOfFloorAAreTrianglesOnTheEdgesOfTheTile()
    {
        System.Func<int, (float, float)> n = i => Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr);
        for (int k = 0; k < 6; k++)
        {
            var (mx, my) = WorldEdits.PieceMiddle(k, FloorShape.Triangle);
            Assert.Equal(k, WorldEdits.PieceAt(mx, my, FloorShape.Triangle));
            var (nx, ny) = n(k);
            Assert.Equal(k, WorldEdits.PieceAt(nx * 0.49f, ny * 0.49f, FloorShape.Triangle));
            // Its outer corners are the tile's corners: as far from the centre as a side is long, and a side apart.
            var (cx, cy) = WorldEdits.PieceRay(k, 0, n, FloorShape.Triangle);
            var (dx, dy) = WorldEdits.PieceRay(k, 1, n, FloorShape.Triangle);
            float side = Hex.Width / System.MathF.Sqrt(3f);
            Assert.Equal(side, System.MathF.Sqrt(cx * cx + cy * cy), 2);
            Assert.Equal(side, System.MathF.Sqrt((cx - dx) * (cx - dx) + (cy - dy) * (cy - dy)), 2);
            // Floor B's kites are as they were: piece k between neighbours k and k + 1.
            var (kx, ky) = WorldEdits.PieceMiddle(k, FloorShape.Kite);
            Assert.Equal(k, WorldEdits.PieceAt(kx, ky, FloorShape.Kite));
        }
    }

    [Fact]
    public void AFloorAAreaIsARectangleWithBothEndTilesWhole()
    {
        var area = ItemUse.FloorArea(0, 0, 4, -2, FloorShape.Triangle).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        Assert.Equal(Hex.Center(0, 0).Y, Hex.Center(4, -2).Y);
        foreach (var whole in new[] { (0, 0), (2, -1), (4, -2) }) Assert.Equal(WorldEdits.WholeFloor, area[whole]);
        byte south = (byte)(1 << 0 | 1 << 4 | 1 << 5), north = (byte)(1 << 1 | 1 << 2 | 1 << 3);
        Assert.Equal(south, area[(1, -1)]);
        Assert.Equal(north, area[(1, 0)]);
        Assert.Equal(south, area[(3, -2)]);
        Assert.Equal(north, area[(3, -1)]);
        Assert.Equal(7, area.Count);
        var back = ItemUse.FloorArea(4, -2, 0, 0, FloorShape.Triangle).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        Assert.Equal(area.OrderBy(k => k.Key), back.OrderBy(k => k.Key));
        var column = ItemUse.FloorArea(0, 0, 0, 2, FloorShape.Triangle);
        Assert.Equal(new[] { (0, 0), (0, 1), (0, 2) }, column.Select(t => (t.Q, t.R)).OrderBy(t => t).ToArray());
        Assert.All(column, t => Assert.Equal(WorldEdits.WholeFloor, t.Mask));
        // Floor B is unchanged: in line, no area.
        Assert.Empty(ItemUse.FloorArea(0, 0, 3, 0));
    }

    [Fact]
    public void ATileIsAllFloorAOrAllFloorB()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 2, edits, ItemId.OakFloorA).Outcome);
        Assert.Equal(FloorShape.Triangle, world.Edits.ShapeAt(q + 1, r, top));
        Assert.Equal(29, inv.Count(ItemId.OakFloorA));
        // Floor B doesn't go in among it, and an area of Floor B over it leaves that tile be.
        Assert.Equal("That tile is laid with Floor A.", ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, 3, ItemId.OakFloor));
        Assert.DoesNotContain(ItemUse.NewFloor(world, q, r, q + 2, r - 1, top, FloorShape.Kite), t => (t.Q, t.R) == (q + 1, r));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 3, edits, ItemId.OakFloorA).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q - 1, r, top, 3, edits, ItemId.OakFloor).Outcome);
        Assert.Equal(FloorShape.Kite, world.Edits.ShapeAt(q - 1, r, top));
        // Walking: a Floor A piece holds you where its triangle is.
        var (fx, fy) = Hex.Center(q + 1, r);
        var (mx, my) = WorldEdits.PieceMiddle(2, FloorShape.Triangle);
        Assert.True(world.Edits.BoardsAt(q + 1, r, top) != 0);
        Assert.Equal(2, WorldEdits.PieceAt(mx, my, world.Edits.ShapeAt(q + 1, r, top)));
        // A hatchet takes a piece up as the floor it is: Oak Floor A here, Oak Floor B there.
        inv.Add(ItemId.DriftersHatchet);
        ItemUse.TakeFloorPiece(world, s, inv, ItemId.DriftersHatchet, q + 1, r, top, 2, edits);
        ItemUse.TakeFloorPiece(world, s, inv, ItemId.DriftersHatchet, q - 1, r, top, 3, edits);
        Assert.Equal(1, world.Drops.All.Where(d => d.Item == ItemId.OakFloorA).Sum(d => d.Count));
        Assert.Equal(1, world.Drops.All.Where(d => d.Item == ItemId.OakFloor).Sum(d => d.Count));
        Assert.Equal(FloorShape.Triangle, world.Edits.ShapeAt(q + 1, r, top));   // what is left is still Floor A
        // And another world following the edits, or loading the save, has the same shapes.
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(FloorShape.Triangle, copy.Edits.ShapeAt(q + 1, r, top));
        Assert.Equal(world.Edits.BoardsAt(q + 1, r, top), copy.Edits.BoardsAt(q + 1, r, top));
    }

    [Fact]
    public void DraggingFloorACostsOneAPieceAndLaysTriangles()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        int cost = ItemUse.FloorCost(world, q, r, q + 2, r - 1, top, FloorShape.Triangle);
        Assert.Equal(18, cost);   // two whole tiles and half of each of the two between
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r - 1, ItemId.OakFloorA));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 2, r - 1, edits, ItemId.OakFloorA).Outcome);
        Assert.Equal(30 - cost, inv.Count(ItemId.OakFloorA));
        Assert.Equal(30, inv.Count(ItemId.OakFloor));
        Assert.All(world.Edits.Boards.Keys, c => Assert.Equal(FloorShape.Triangle, world.Edits.ShapeAt(c.Q, c.R, c.Level)));
        Assert.Equal(3, Bits(world.Edits.BoardsAt(q + 1, r, top)));
    }
}
