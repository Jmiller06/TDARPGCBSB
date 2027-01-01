using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Simple Cot (0.2.4): Furniture, turned with R, and sleeping the night away once half of everyone is asleep.</summary>
public class CotTests
{
    static (IslandWorld World, PlayerState S, Inventory Inv, int Q, int R, int Top) Start(int seed = 7)
    {
        var world = new IslandWorld(seed);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.SimpleCot, 3);
        return (world, s, inv, q, r, top);
    }

    [Fact]
    public void TenSticksAndTenFiberMakeASimpleCotWhichIsFurniture()
    {
        var recipe = RecipeCatalog.All.Single(x => x.Output.Id == ItemId.SimpleCot);
        Assert.Equal(new ItemStack(ItemId.SimpleCot, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.Stick, 10), new ItemStack(ItemId.Fiber, 10) }, recipe.Inputs);
        var def = ItemCatalog.Get(ItemId.SimpleCot);
        Assert.Equal(ItemCategory.Furniture, def.Category);
        Assert.True(def.IsPlaceable);
        Assert.True(def.Places.IsFurniture());
        Assert.False(def.Places.IsSolid());
    }

    [Fact]
    public void ItTurnsFourWays()
    {
        // 0, 60 and 120 degrees from east, and since 0.3 north to south (3).
        Assert.Equal(new[] { 0, 1, 2, 3, 0, 1 }, Enumerable.Range(0, 6).Select(t => BlockKindExtensions.Cot(t).CotAxis()).ToArray());
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        Assert.Equal(top, world.ColumnTop(q + 1, r));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 3, new[] { s }, edits, ItemId.SimpleCot).Outcome);
        Assert.Equal(BlockKind.SimpleCot3, world.Edits.BlockAt(q + 1, r, top));
        Assert.Equal(2, inv.Count(ItemId.SimpleCot));
        // A hatchet takes it back.
        inv.Add(ItemId.DriftersHatchet);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q + 1, r, top), 0, 1, new[] { s }, edits);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q + 1, r, top));
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.SimpleCot);
    }

    [Fact]
    public void ItNeedsAFloorUnderItAndATileClearOfWalls()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        // Up against the side of a block, one level over the ground: nothing to stand on.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakBeam, Level: top));
        Assert.False(world.FurnitureFloor(q + 1, r, top + 1) && world.FurnitureFloor(q + 2, r, top + 1));
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q + 2, r, top + 1, 0, new[] { s }, edits, ItemId.SimpleCot));
        // On top of the beam is fine, and so is a platform.
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top + 1, 0, new[] { s }, edits, ItemId.SimpleCot).Outcome);
        // Not in a tile a wall runs into.
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r - 1, Data: 0, Level: top));
        Assert.Equal(default, ItemUse.PlaceStairs(world, s, inv, q, r - 1, top, 0, new[] { s }, edits, ItemId.SimpleCot));
        Assert.False(ItemUse.WouldActAt(world, ItemId.SimpleCot, s, new Pick(q, r - 1, top - 1), new[] { s }));
    }

    [Fact]
    public void YouCanStandOnItsTop()
    {
        var (world, s, inv, q, r, top) = Start();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.SimpleCot0, Level: top));
        var (cx, cy) = Hex.Center(q, r);
        Assert.Equal(top + IslandWorld.CotTop, PlayerSim.Footing(world, cx, cy, top, SimConfig.WalkStepUp), 3);
        Assert.Equal(top + IslandWorld.CotTop, PlayerSim.Footing(world, cx + 8, cy, top, SimConfig.WalkStepUp), 3);   // along it
        Assert.Equal(top, PlayerSim.Footing(world, cx, cy + 8, top, SimConfig.WalkStepUp), 3);                        // off its side
    }

    static HostSim Host(float time, int players, out int q, out int r, out int top)
    {
        var world = new IslandWorld(7);
        var host = new HostSim(world, new DayNightClock(time));
        (q, r) = world.SpawnTile;
        top = world.ColumnTop(q, r);
        for (int id = 1; id <= players; id++) host.AddPlayer(id);
        // A cot for each player, in a ring round the spawn.
        for (int d = 0; d < Math.Min(players, 6); d++)
            host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + Hex.Neighbors[d].Dq, r + Hex.Neighbors[d].Dr, Data: (byte)BlockKind.SimpleCot0, Level: top));
        return host;
    }

    static List<EditOp> Run(HostSim host, float seconds)
    {
        var seen = new List<EditOp>();
        host.EditsApplied += ops => seen.AddRange(ops);
        for (int i = 0; i < seconds * SimConfig.TicksPerSecond; i++) host.Step(0, 0, false);
        return seen;
    }

    [Fact]
    public void SleepingAloneSkipsToTheNextDawnAfterTheFade()
    {
        var host = Host(0.9f, 1, out int q, out int r, out int top);
        double daysBefore = host.Clock.TotalDays;
        host.Sleep(HostSim.HostId, q + 1, r, top);
        var s = host.States[HostSim.HostId];
        Assert.Equal(PlayerMode.Sleeping, s.Mode);
        Assert.Equal(top + IslandWorld.CotTop, s.Z, 3);
        // Not before the fade is done...
        Assert.DoesNotContain(Run(host, SimConfig.SleepFadeSeconds - 0.5f), o => o.Kind == EditKind.Dawn);
        Assert.Equal(PlayerMode.Sleeping, host.States[HostSim.HostId].Mode);
        // ...then it is dawn, they are up, and everyone is told.
        Assert.Contains(Run(host, 1f), o => o.Kind == EditKind.Dawn);
        Assert.Equal(PlayerMode.Walking, host.States[HostSim.HostId].Mode);
        Assert.InRange(host.Clock.TimeOfDay, SimConfig.DawnTime, SimConfig.DawnTime + 0.01f);
        Assert.InRange(host.Clock.TotalDays - daysBefore, 0.34, 0.37);   // 0.9 to the next day's 0.25
    }

    /// <summary>Miller, 0.5.1: "If used during the day, it will take you to the next dusk, if used at night, to the next dawn."</summary>
    [Fact]
    public void ByDayACotTakesYouToDuskAndByNightToDawn()
    {
        Assert.Equal((SimConfig.DuskTime, 0.45f), (ItemUse.WakeTime(0.3f), MathF.Round(ItemUse.UntilWake(0.3f), 3)));
        Assert.Equal((SimConfig.DuskTime, 0.5f), (ItemUse.WakeTime(SimConfig.DawnTime), MathF.Round(ItemUse.UntilWake(SimConfig.DawnTime), 3)));   // at dawn it is day
        Assert.Equal((SimConfig.DuskTime, 0.05f), (ItemUse.WakeTime(0.7f), MathF.Round(ItemUse.UntilWake(0.7f), 3)));
        Assert.Equal((SimConfig.DawnTime, 0.5f), (ItemUse.WakeTime(SimConfig.DuskTime), MathF.Round(ItemUse.UntilWake(SimConfig.DuskTime), 3)));   // at dusk it is night
        Assert.Equal((SimConfig.DawnTime, 0.35f), (ItemUse.WakeTime(0.9f), MathF.Round(ItemUse.UntilWake(0.9f), 3)));
        Assert.Equal((SimConfig.DawnTime, 0.05f), (ItemUse.WakeTime(0.2f), MathF.Round(ItemUse.UntilWake(0.2f), 3)));

        // Lying down at mid morning: up at dusk the same day.
        var host = Host(0.4f, 1, out int q, out int r, out int top);
        double daysBefore = host.Clock.TotalDays;
        host.Sleep(HostSim.HostId, q + 1, r, top);
        Assert.Contains(Run(host, SimConfig.SleepFadeSeconds + 0.5f), o => o.Kind == EditKind.Dawn);
        Assert.Equal(PlayerMode.Walking, host.States[HostSim.HostId].Mode);
        Assert.InRange(host.Clock.TimeOfDay, SimConfig.DuskTime, SimConfig.DuskTime + 0.01f);
        Assert.InRange(host.Clock.TotalDays - daysBefore, 0.34, 0.36);
        // And straight back to bed: dawn.
        Run(host, 1f);
        host.Sleep(HostSim.HostId, q + 1, r, top);
        Run(host, SimConfig.SleepFadeSeconds + 0.5f);
        Assert.InRange(host.Clock.TimeOfDay, SimConfig.DawnTime, SimConfig.DawnTime + 0.01f);
    }

    [Theory]
    [InlineData(1, 1, true)]
    [InlineData(2, 1, true)]
    [InlineData(3, 1, false)]
    [InlineData(3, 2, true)]
    [InlineData(4, 1, false)]
    [InlineData(4, 2, true)]
    [InlineData(5, 2, false)]
    [InlineData(5, 3, true)]
    public void AtLeastHalfOfThePlayersMustBeAsleep(int players, int asleep, bool skips)
    {
        var host = Host(0.9f, players, out int q, out int r, out int top);
        for (int id = 1; id <= asleep; id++)
        {
            int d = id - 1;
            // Walk them over to their cot first: it must be in reach.
            var (cx, cy) = Hex.Center(q + Hex.Neighbors[d].Dq, r + Hex.Neighbors[d].Dr);
            var st = host.States[id]; st.X = cx; st.Y = cy + 9; host.SetState(id, st);
            host.Sleep(id, q + Hex.Neighbors[d].Dq, r + Hex.Neighbors[d].Dr, top);
            Assert.Equal(PlayerMode.Sleeping, host.States[id].Mode);
        }
        Assert.Equal(asleep, host.SleepingCount);
        bool dawned = Run(host, SimConfig.SleepFadeSeconds + 0.5f).Any(o => o.Kind == EditKind.Dawn);
        Assert.Equal(skips, dawned);
        Assert.Equal(skips ? 0 : asleep, host.SleepingCount);
    }

    [Fact]
    public void TwoCannotShareACotAndItMustBeInReach()
    {
        var host = Host(0.9f, 2, out int q, out int r, out int top);
        host.Sleep(1, q + 1, r, top);
        host.Sleep(2, q + 1, r, top);
        Assert.Equal(PlayerMode.Sleeping, host.States[1].Mode);
        Assert.Equal(PlayerMode.Walking, host.States[2].Mode);
        var far = host.States[2]; far.X += Hex.Width * 6; host.SetState(2, far);
        host.Sleep(2, q + Hex.Neighbors[1].Dq, r + Hex.Neighbors[1].Dr, top);
        Assert.Equal(PlayerMode.Walking, host.States[2].Mode);
    }

    [Fact]
    public void MovingOrJumpingGetsYouUpOnTheCot()
    {
        var (world, s, inv, q, r, top) = Start();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.SimpleCot2, Level: top));
        Assert.True(ItemUse.Sleep(world, ref s, q, r, top, Array.Empty<PlayerState>()));
        float x = s.X;
        PlayerSim.Step(ref s, new InputFrame(1, 0, 0), world);
        Assert.Equal(PlayerMode.Sleeping, s.Mode);
        Assert.Equal(x, s.X);
        PlayerSim.Step(ref s, new InputFrame(2, 1, 0), world);
        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal(top + IslandWorld.CotTop, s.Z, 3);   // standing on it
        // And if the cot is taken away under a sleeper, they are up too.
        Assert.True(ItemUse.Sleep(world, ref s, q, r, top, Array.Empty<PlayerState>()));
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r, Level: top));
        PlayerSim.Step(ref s, new InputFrame(3, 0, 0), world);
        Assert.Equal(PlayerMode.Walking, s.Mode);
    }

    [Fact]
    public void SleepGoesOverTheWireAndASleeperIsSavedOnTheirFeet()
    {
        var m = new SleepMsg(3, -4, 2);
        Assert.Equal((byte)Msg.Sleep, m.Encode()[0]);
        Assert.Equal(m, SleepMsg.Decode(m.Encode()[1..]));
        var cot = new PlaceStairsMsg(1, 2, 3, 4, ItemId.SimpleCot);
        Assert.Equal(cot, PlaceStairsMsg.Decode(cot.Encode()[1..]));
        var stairs = new PlaceStairsMsg(1, 2, 3, 4);
        Assert.Equal(14, stairs.Encode().Length);   // stairs still go as before, with no item byte
        Assert.Equal(stairs, PlaceStairsMsg.Decode(stairs.Encode()[1..]));

        var s = PlayerState.SpawnAt(10, 20);
        s.Mode = PlayerMode.Sleeping;
        var snap = new Snapshot { Tick = 1, Players = { new PlayerSnapshot(2, 0, s) } };
        Assert.Equal(PlayerMode.Sleeping, Snapshot.Decode(snap.Encode())!.Players[0].State.Mode);
        Assert.Equal(PlayerMode.Walking, WorldSave.PlayerOf("Sam", false, s, new Inventory()).State.Mode);
    }
}
