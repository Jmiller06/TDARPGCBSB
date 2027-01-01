using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Click and drag placing of platforms, ground and pillars (Miller, 0.5.2).</summary>
public class DragPlacingTests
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
        foreach (var item in new[] { ItemId.OakPlatform, ItemId.DirtBlock, ItemId.OakLog }) inv.Add(item, 30);
        return (world, s, inv, q, r, top);
    }

    [Fact]
    public void AnAreaIsEveryWholeTileBetweenTheTwo()
    {
        Assert.Equal(new[] { (0, 0) }, ItemUse.TileArea(0, 0, 0, 0));
        foreach (var (q, r) in Hex.Neighbors) Assert.Equal(2, ItemUse.TileArea(0, 0, q, r).Count);
        // Two columns over and level with it: three tiles, all touching.
        Assert.Equal(new[] { (0, 0), (1, 0), (2, -1) }, ItemUse.TileArea(0, 0, 2, -1));
        // Two columns over and two down: 3 + 2 + 3.
        var area = ItemUse.TileArea(0, 0, 2, 1);
        Assert.Equal(8, area.Count);
        Assert.Equal(area.OrderBy(x => x), ItemUse.TileArea(2, 1, 0, 0).OrderBy(x => x));
    }

    [Fact]
    public void ItemsDragAsAreasOrPillarsOrNotAtAll()
    {
        DragShape Of(ItemId i) => ItemCatalog.Get(i).Drags;
        foreach (var i in new[] { ItemId.OakPlatform, ItemId.CosmiumPlatform, ItemId.DirtBlock, ItemId.StoneBlock, ItemId.OathBrickGround }) Assert.Equal(DragShape.Area, Of(i));
        foreach (var i in new[] { ItemId.OakLog, ItemId.PineBeam, ItemId.StonePillar, ItemId.OakPost, ItemId.OathHexBlock }) Assert.Equal(DragShape.Pillar, Of(i));
        foreach (var i in new[] { ItemId.OakStairs, ItemId.Workbench, ItemId.Torch, ItemId.RopeLadder, ItemId.OakWall, ItemId.OakAcorn, ItemId.DriftersHatchet }) Assert.Equal(DragShape.None, Of(i));
    }

    [Fact]
    public void APillarGoesUpAsFarAsYouReachAndCostsOneABlock()
    {
        var (world, s, inv, q, r, top) = Start();
        var (pq, pr) = OpenTile(world, s, q, r, top);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDrag(world, s, inv, ItemId.OakLog, false, pq, pr, top, pq, pr, top + 20, new[] { s }, edits).Outcome);
        Assert.Equal(Enumerable.Range(top, world.PlaceRange + 1), edits.Select(e => e.Level));
        Assert.Equal(30 - edits.Count, inv.Count(ItemId.OakLog));
        Assert.True(world.IsSolid(pq, pr, top + world.PlaceRange));
        // It stops under whatever is in its way.
        var (world2, s2, inv2, _, _, _) = Start();
        world2.Edits.Apply(new EditOp(EditKind.PlaceBlock, pq, pr, Data: (byte)BlockKind.OakLog, Level: top + 2));
        Assert.Equal(2, ItemUse.DragCells(world2, s2, ItemId.OakLog, false, pq, pr, top, pq, pr, top + 3, new[] { s2 }).Count);
        // Too few for all of it: none go down.
        inv2.Remove(ItemId.OakLog, 29);
        Assert.Equal(default, ItemUse.PlaceDrag(world2, s2, inv2, ItemId.OakLog, false, pq, pr, top, pq, pr, top + 1, new[] { s2 }, edits));
        Assert.Equal(1, inv2.Count(ItemId.OakLog));
    }

    [Theory]
    [InlineData(ItemId.OakPlatform)]
    [InlineData(ItemId.DirtBlock)]
    public void AnAreaRunsOutOverOpenAirFromWhatHoldsIt(ItemId item)
    {
        var (world, s, inv, q, r, top) = Start();
        var (pq, pr) = OpenTile(world, s, q, r, top);
        // Two levels over the ground, with one log's side to start from.
        int up = top + 2;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, pq, pr, Data: (byte)BlockKind.OakLog, Level: up));
        var (aq, ar) = (2 * q - pq, 2 * r - pr);   // the far side of the player
        var cells = ItemUse.DragCells(world, s, item, false, pq, pr, up, aq, ar, up, new[] { s });
        Assert.All(cells, c => Assert.Equal(up, c.Level));
        Assert.Contains((aq, ar, up), cells);
        var edits = new List<EditOp>();
        Assert.NotEqual(UseOutcome.Nothing, ItemUse.PlaceDrag(world, s, inv, item, false, pq, pr, up, aq, ar, up, new[] { s }, edits).Outcome);
        Assert.Equal(cells, edits.Select(e => (e.Q, e.R, e.Level)));
        Assert.Equal(30 - cells.Count, inv.Count(item));
        // With nothing to start from, nothing goes down; nor out of reach.
        Assert.Empty(ItemUse.DragCells(world, s, item, false, pq, pr, up + 3, aq, ar, up + 3, new[] { s }));
        Assert.Equal(default, ItemUse.PlaceDrag(world, s, inv, item, false, pq, pr, up, q + 500000, r, up, new[] { s }, edits));
    }

    [Fact]
    public void ABuildersKitCoversAnyArea()
    {
        var world = IslandWorld.CreateCanvas();
        var host = new HostSim(world, new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        var builder = host.States[HostSim.HostId];
        var (q, r) = world.SpawnTile;
        var inv = new Inventory();
        inv.Add(ItemId.StoneBlock, 5);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Filled, ItemUse.PlaceDrag(world, builder, inv, ItemId.StoneBlock, false, q - 4, r + 2, 0, q + 4, r - 2, 0, new[] { builder }, edits).Outcome);
        Assert.Equal(ItemUse.TileArea(q - 4, r + 2, q + 4, r - 2).Count, edits.Count);
        Assert.True(edits.Count > 5);
        host.PlaceDrag(HostSim.HostId, ItemId.OakLog, false, q, r, 1, q, r, 9);
        Assert.True(world.IsSolid(q, r, 9));
    }

    [Fact]
    public void TheMessageSurvivesTheWire()
    {
        var m = new PlaceDragMsg(ItemId.StonePlatform, 1, -2, 3, 4, -5, 6, true);
        Assert.Equal(m, PlaceDragMsg.Decode(m.Encode()[1..]));
    }

    /// <summary>A tile next to the player where a log can stand on level ground and up.</summary>
    static (int Q, int R) OpenTile(IslandWorld world, PlayerState s, int q, int r, int top) =>
        Hex.Neighbors.Select(n => (Q: q + n.Dq * 2, R: r + n.Dr * 2)).First(t => world.ColumnTop(t.Q, t.R) == top && Enumerable.Range(top, 4).All(lv => ItemUse.CanPlaceAt(world, s, t.Q, t.R, lv, new[] { s }, held: true)));
}
