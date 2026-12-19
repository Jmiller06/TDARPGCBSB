using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Floor (0.2.3): the recipe, the area between two corners, half tiles along its edges, one floor a piece, taking it up.</summary>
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
    public void TheAreaIsARectangleWithBothEndTilesWhole()
    {
        // Straight across, four columns east (0.4.2: triangle pieces, rectangular areas): the end tiles and the one
        // between them in their row are whole; the tiles of the columns between, half up and half down, give the
        // three pieces of their half inside the band.
        var area = ItemUse.FloorArea(0, 0, 4, -2).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        Assert.Equal(Hex.Center(0, 0).Y, Hex.Center(4, -2).Y);
        foreach (var whole in new[] { (0, 0), (2, -1), (4, -2) }) Assert.Equal(WorldEdits.WholeFloor, area[whole]);
        byte south = (byte)(1 << 0 | 1 << 4 | 1 << 5), north = (byte)(1 << 1 | 1 << 2 | 1 << 3);
        Assert.Equal(south, area[(1, -1)]);
        Assert.Equal(north, area[(1, 0)]);
        Assert.Equal(south, area[(3, -2)]);
        Assert.Equal(north, area[(3, -1)]);
        Assert.Equal(7, area.Count);
        // The same floor whichever corner is picked first.
        var back = ItemUse.FloorArea(4, -2, 0, 0).ToDictionary(t => (t.Q, t.R), t => t.Mask);
        Assert.Equal(area.OrderBy(k => k.Key), back.OrderBy(k => k.Key));
        // Straight down a column: just that column's tiles, whole.
        var column = ItemUse.FloorArea(0, 0, 0, 2);
        Assert.Equal(new[] { (0, 0), (0, 1), (0, 2) }, column.Select(t => (t.Q, t.R)).OrderBy(t => t).ToArray());
        Assert.All(column, t => Assert.Equal(WorldEdits.WholeFloor, t.Mask));
        // One tile: all of it.
        Assert.Equal(new[] { (0, 0, WorldEdits.WholeFloor) }, ItemUse.FloorArea(0, 0, 0, 0).ToArray());
    }

    [Fact]
    public void PiecesAreTrianglesOnTheEdgesOfTheTile()
    {
        for (int k = 0; k < 6; k++)
        {
            // The middle of piece k, and the middle of the edge toward neighbour k, are in piece k.
            var (mx, my) = WorldEdits.PieceMiddle(k);
            Assert.Equal(k, WorldEdits.PieceAt(mx, my));
            var (nx, ny) = Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
            Assert.Equal(k, WorldEdits.PieceAt(nx * 0.49f, ny * 0.49f));
            // Its outer corners are the tile's corners: as far from the centre as a tile's side is long.
            var (cx, cy) = WorldEdits.PieceCorner(k, 0, i => Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr));
            var (dx, dy) = WorldEdits.PieceCorner(k, 1, i => Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr));
            float side = Hex.Width / System.MathF.Sqrt(3f);
            Assert.Equal(side, System.MathF.Sqrt(cx * cx + cy * cy), 2);
            Assert.Equal(side, System.MathF.Sqrt((cx - dx) * (cx - dx) + (cy - dy) * (cy - dy)), 2);
        }
    }

    [Fact]
    public void LayingItCostsOneFloorPerTileAndJoinsUpWithWhatIsThere()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal(4, ItemUse.NewFloor(world, q, r, q + 2, r - 1, top).Count);   // two whole tiles, and half of each of the two between
        int tiles = ItemUse.FloorCost(world, q, r, q + 2, r - 1, top);
        Assert.Equal(18, tiles);   // eighteen pieces in all: one Oak Floor a piece
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r - 1));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 2, r - 1, edits).Outcome);
        Assert.Equal(30 - tiles, inv.Count(ItemId.OakFloor));
        Assert.Equal(4, edits.Count);
        Assert.Equal("Floor is already there.", ItemUse.FloorProblem(world, s, inv, q, r, top, q + 2, r - 1));
        // The patch next to it shares an edge: the tiles along it get more of themselves covered.
        byte before = world.Edits.BoardsAt(q + 1, r, top);
        Assert.Equal(3, Bits(before));   // its northern half
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, top, q + 1, r, edits).Outcome);
        Assert.Equal(6, Bits(world.Edits.BoardsAt(q + 1, r, top)));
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
    public void OnePieceOfATileCanBeLaidForOneFloor()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Null(ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, 2));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 2, edits).Outcome);
        Assert.Equal(1 << 2, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(29, inv.Count(ItemId.OakFloor));
        Assert.Equal("Floor is already there.", ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, 2));
        // Each piece is one Oak Floor: a whole tile takes six.
        for (int k = 0; k < 6; k++) ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, k, edits);
        Assert.Equal(WorldEdits.WholeFloor, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(24, inv.Count(ItemId.OakFloor));
        // An area only charges for the pieces not already down: this patch has eighteen, three of them on the tile just boarded.
        Assert.Equal(15, ItemUse.FloorCost(world, q, r, q + 2, r - 1, top));
        var none = new Inventory();
        Assert.Equal("Needs 1 Oak Floor.", ItemUse.FloorPieceProblem(world, s, none, q, r - 1, top, 0));
        Assert.NotNull(ItemUse.FloorPieceProblem(world, s, inv, q, r - 1, top + 3, 1));   // nothing to lie on up there
        // Which piece a point is in: piece k is the triangle on the edge toward neighbour k.
        for (int k = 0; k < 6; k++)
        {
            var (mx, my) = WorldEdits.PieceMiddle(k);
            Assert.Equal(k, ItemUse.FloorPiece(mx, my, i => Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr)));
        }
        var m = new PlaceFloorMsg(1, -2, 3, 1, -2, 4);
        Assert.Equal(m, PlaceFloorMsg.Decode(m.Encode()[1..]));
    }

    [Fact]
    public void AHatchetTakesATileOfItBackAndItStaysWhenTheGroundUnderItGoes()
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
        Assert.Equal(3, world.Drops.All.Where(d => d.Item == ItemId.OakFloor).Sum(d => d.Count));   // that tile had three pieces down
        // Dig the ground from under another tile of it: the boards there stay, held by the boards beside them.
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 1, r - 1, top));
        world.Edits.Apply(new EditOp(EditKind.DigGround, q + 1, r - 1, Level: top - 1));
        ItemUse.SettleFloors(world, edits);
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 1, r - 1, top));
        // Even with the ground gone from under every tile of it, the ground round the hole holds its edges up.
        // (Boards cut off from everything solid do come up: see AFloorRunsOutOverAVoidFromSomethingSolid.)
        foreach (var cell in world.Edits.Boards.Keys.ToList())
            world.Edits.Apply(new EditOp(EditKind.DigGround, cell.Q, cell.R, Level: top - 1));
        int down = world.Edits.Boards.Count;
        ItemUse.SettleFloors(world, edits);
        Assert.Equal(down, world.Edits.Boards.Count);
    }

    /// <summary>A two-log pillar on the spawn tile with the player on top: nothing but air around at that height.</summary>
    static (IslandWorld World, PlayerState S, Inventory Inv, int Q, int R, int Up) OnAPillar()
    {
        var (world, s, inv, q, r, top) = Start();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakLog, Level: top));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakLog, Level: top + 1));
        s.Z = top + 2;
        for (int k = 0; k < 6; k++) Assert.False(ItemUse.FloorHeld(world, q + Hex.Neighbors[k].Dq, r + Hex.Neighbors[k].Dr, top + 2));
        return (world, s, inv, q, r, top + 2);
    }

    [Fact]
    public void ShiftClickBoardsTheRestOfATileIfYouHaveEnough()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 2, edits);
        Assert.Equal(29, inv.Count(ItemId.OakFloor));
        // The other five pieces, for five floors (Miller, 0.4.1).
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, ItemUse.WholeTile, edits).Outcome);
        Assert.Equal(WorldEdits.WholeFloor, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(24, inv.Count(ItemId.OakFloor));
        Assert.Equal("Floor is already there.", ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top, ItemUse.WholeTile));
        // Not enough for a whole tile: nothing is laid.
        var few = new Inventory();
        few.Add(ItemId.OakFloor, 5);
        Assert.Equal("Needs 6 Oak Floor.", ItemUse.FloorPieceProblem(world, s, few, q, r - 1, top, ItemUse.WholeTile));
    }

    [Fact]
    public void BlocksAndFurnitureGoOnBoardsOverAVoid()
    {
        var (world, s, inv, q, r, up) = OnAPillar();
        var edits = new List<EditOp>();
        ItemUse.PlaceFloor(world, s, inv, q, r, up, q + 2, r - 1, edits);
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 1, r, up));
        inv.Add(ItemId.OakLog, 1);
        inv.Add(ItemId.SimpleCot, 1);
        // Out over nothing, held up only by the boards (Miller, 0.4.1).
        Assert.True(ItemUse.CanPlaceAt(world, s, q + 1, r, up, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, up, 0, new[] { s }, edits, ItemId.SimpleCot).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, new Pick(q + 2, r - 1, up - 1), 0, 1, new[] { s }, edits).Outcome);
        Assert.True(world.IsSolid(q + 2, r - 1, up));
    }

    [Fact]
    public void AFloorRunsOutOverAVoidFromSomethingSolid()
    {
        var (world, s, inv, q, r, up) = OnAPillar();
        var edits = new List<EditOp>();
        // Dragged from the pillar out over the air: every tile of the area is boarded, and paid for.
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q, r, up, q + 2, r - 1));
        int cost = ItemUse.FloorCost(world, q, r, q + 2, r - 1, up);
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q, r, up, q + 2, r - 1, edits).Outcome);
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 1, r, up));
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 2, r - 1, up));
        Assert.Equal(30 - cost, inv.Count(ItemId.OakFloor));
        // It works from the far corner back to the solid one as well.
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q - 2, r + 1, up, q, r));
        // An area with neither corner on anything has nothing to start from.
        Assert.Equal("A floor needs something to start from.", ItemUse.FloorProblem(world, s, inv, q + 1, r + 1, up, q + 3, r));
        // The boards stay where they are, and can be pointed at and taken back.
        ItemUse.SettleFloors(world, edits);
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 2, r - 1, up));
        var loose = new Pick(q + 2, r - 1, up - 1);
        Assert.True(ItemUse.InReach(world, s, loose));
        Assert.Equal((q + 2, r - 1, up), ItemUse.FloorPicked(world, loose));
        // Take the boards between them and the pillar: the far ones, joined to nothing solid now, come up.
        world.Edits.Apply(new EditOp(EditKind.RemoveFloor, q + 1, r, Level: up));
        world.Edits.Apply(new EditOp(EditKind.RemoveFloor, q + 1, r - 1, Level: up));
        ItemUse.SettleFloors(world, edits);
        Assert.Equal(0, world.Edits.BoardsAt(q + 2, r - 1, up));
        Assert.NotEqual(0, world.Edits.BoardsAt(q, r, up));
    }

    [Fact]
    public void SinglePiecesGoOneTileOutFromASurfaceOrFromBoards()
    {
        var (world, s, inv, q, r, up) = OnAPillar();
        var edits = new List<EditOp>();
        // Two tiles out there is nothing next to it yet.
        Assert.Equal("A floor needs something to start from.", ItemUse.FloorPieceProblem(world, s, inv, q + 2, r, up, 0));
        // Next to the pillar it goes down, and then the tile beyond can carry on from those boards.
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, up, 3, edits).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 2, r, up, 3, edits).Outcome);
        ItemUse.SettleFloors(world, edits);
        Assert.Equal(1 << 3, world.Edits.BoardsAt(q + 2, r, up));
    }

    [Fact]
    public void AHatchetTakesOnePieceAtATime()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        for (int k = 0; k < 6; k++) ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, k, edits);
        Assert.Equal("Needs a hatchet.", ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.SimpleAxe, q + 1, r, top, 2));
        inv.Add(ItemId.SimpleAxe);
        Assert.Equal(UseOutcome.TookBlock, ItemUse.TakeFloorPiece(world, s, inv, ItemId.SimpleAxe, q + 1, r, top, 2, edits).Outcome);
        Assert.Equal(WorldEdits.WholeFloor & ~(1 << 2), world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(1, world.Drops.All.Where(d => d.Item == ItemId.OakFloor).Sum(d => d.Count));
        Assert.Equal("No floor there.", ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.SimpleAxe, q + 1, r, top, 2));
        // Another world following the edits ends up with the same boards; the last piece clears the tile.
        var copy = new IslandWorld(7);
        foreach (var op in edits) copy.Edits.Apply(op);
        Assert.Equal(world.Edits.BoardsAt(q + 1, r, top), copy.Edits.BoardsAt(q + 1, r, top));
        foreach (int k in new[] { 0, 1, 3, 4, 5 }) ItemUse.TakeFloorPiece(world, s, inv, ItemId.SimpleAxe, q + 1, r, top, k, edits);
        Assert.Empty(world.Edits.Boards);
        var m = new TakeFloorPieceMsg(4, -2, 1, 3, (ushort)ItemId.SimpleAxe);
        Assert.Equal(m, TakeFloorPieceMsg.Decode(m.Encode()[1..]));
        Assert.Equal(24, (int)Msg.TakeFloorPiece);
    }

    [Fact]
    public void AFloorStartsFromTheTopOfAWall()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        // Up at wall-top height there is nothing to start from until a wall stands under it.
        Assert.NotNull(ItemUse.FloorPieceProblem(world, s, inv, q + 1, r, top + 1, 0));
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q + 1, r, Data: 0, Level: top));
        Assert.True(ItemUse.FloorStart(world, q + 1, r, top + 1));
        Assert.True(ItemUse.FloorStart(world, q + 2, r, top + 1));   // the wall's other end
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top + 1, 0, edits).Outcome);
        Assert.Null(ItemUse.FloorProblem(world, s, inv, q + 1, r, top + 1, q + 3, r - 1));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloor(world, s, inv, q + 1, r, top + 1, q + 3, r - 1, edits).Outcome);
        ItemUse.SettleFloors(world, edits);
        Assert.NotEqual(0, world.Edits.BoardsAt(q + 2, r - 1, top + 1));
        // Take the wall away and the boards it held come down.
        world.Edits.Apply(new EditOp(EditKind.RemoveWall, q + 1, r, Data: 0, Level: top));
        ItemUse.SettleFloors(world, edits);
        Assert.Empty(world.Edits.Boards);
    }

    [Fact]
    public void BoardsOverAVoidHoldYouUpPieceByPiece()
    {
        var (world, s, inv, q, r, up) = OnAPillar();
        var edits = new List<EditOp>();
        for (int k = 0; k < 6; k++) ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, up, k, edits);
        var (cx, cy) = Hex.Center(q + 1, r);
        Assert.Equal(up, world.FloorBelowAtPixel(cx, cy, up));
        // Walk out onto them from the pillar: no fall on the way.
        var (nx, ny) = Hex.Center(1, 0);
        float len = System.MathF.Sqrt(nx * nx + ny * ny);
        var go = new InputFrame { MoveX = nx / len, MoveY = ny / len };
        for (int i = 0; i < 600 && IslandWorld.DistToCenter(s.X, s.Y, q + 1, r) > 2f; i++)
        {
            PlayerSim.Step(ref s, go, world);
            Assert.True(s.OnGround && s.Z == up, $"fell at z {s.Z}");
        }
        Assert.True(IslandWorld.DistToCenter(s.X, s.Y, q + 1, r) <= 2f);
        // A tile with only one piece down holds you on that piece and nowhere else in it.
        ItemUse.PlaceFloorPiece(world, s, inv, q + 2, r, up, 0, edits);
        var (fx, fy) = Hex.Center(q + 2, r);
        var (mx, my) = WorldEdits.PieceMiddle(0);
        Assert.Equal(up, world.FloorBelowAtPixel(fx + mx, fy + my, up));
        Assert.True(world.FloorBelowAtPixel(fx - mx, fy - my, up) < up);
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
