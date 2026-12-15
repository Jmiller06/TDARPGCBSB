using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Doors and gates hung on a due east-west section (Miller, 0.3.1): a pair of leaves that part in the middle.</summary>
public class EastDoorTests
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
        inv.Add(ItemId.OakFenceGate, 3);
        return (world, s, inv, q, r, top);
    }

    [Theory]
    [InlineData(Hex.East)]
    [InlineData(Hex.West)]
    public void ADoorHangsDueEastOrWestAsTwoLeaves(int line)
    {
        var (world, s, inv, q, r, top) = Start();
        // The section two hexes north of the player, from one column west of them to one column east.
        int aq = line == Hex.East ? q - 1 : q + 1, ar = line == Hex.East ? r - 1 : r - 2;
        Assert.Null(ItemUse.DoorProblem(world, s, inv, aq, ar, top, line));
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, aq, ar, top, line, edits).Outcome);
        var door = world.Edits.DoorAt(q - 1, r - 1, Hex.East, top + 1)!.Value;
        Assert.Equal(Hex.East, door.Dir);
        Assert.NotNull(world.Edits.DoorAt(q + 1, r - 2, Hex.West, top));   // seen from its other end
        Assert.Equal(2, door.LeavesNow.Count());
        // It stops you crossing the line, shut, at the middle where the two leaves meet.
        var (nx, ny) = Hex.Center(q, r - 2);
        var (sx, sy) = Hex.Center(q, r - 1);
        Assert.True(world.WallDistance((nx + sx) / 2, (ny + sy) / 2, top, 1.6f) < 1f);
        // It opens away from you and shuts again.
        Assert.True(ItemUse.UseDoor(world, s, inv, q - 1, r - 1, Hex.East, top, take: false, edits));
        Assert.True(world.Edits.DoorAt(q - 1, r - 1, Hex.East, top)!.Value.IsOpen);
        // Sent to a late joiner, it comes back the same.
        var copy = new WorldEdits();
        foreach (var op in world.Edits.ToOps()) copy.Apply(op);
        Assert.Equal(world.Edits.Doors.Single(), copy.Doors.Single());
        // A wall can't run through it, and a hatchet takes it down again.
        inv.Add(ItemId.OakWall, 5);
        Assert.Equal("A door is in the way.", ItemUse.WallProblem(world, s, inv, q - 1, r - 1, top, Hex.East, 1));
        inv.Add(ItemId.SimpleAxe, 1);
        Assert.True(ItemUse.UseDoor(world, s, inv, q - 1, r - 1, Hex.East, top, take: true, edits));
        Assert.Empty(world.Edits.Doors);
    }

    [Fact]
    public void ADoorDueEastReplacesAnEastWall()
    {
        var (world, s, inv, q, r, top) = Start();
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q - 1, r - 1, Data: (byte)WorldEdits.WallData(Hex.East), Level: top));
        Assert.True(world.Edits.HasWall(q - 1, r - 1, Hex.East, top));
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceDoor(world, s, inv, q - 1, r - 1, top, Hex.East, edits, DoorKind.OakFenceGate).Outcome);
        Assert.False(world.Edits.HasWall(q - 1, r - 1, Hex.East, top));
        Assert.True(world.Edits.DoorAt(q - 1, r - 1, Hex.East, top)!.Value.IsGate);
    }
}
