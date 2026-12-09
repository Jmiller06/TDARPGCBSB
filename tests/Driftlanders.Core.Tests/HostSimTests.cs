using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The host's rules for a shared world, run without any network or window.</summary>
public class HostSimTests
{
    static HostSim NewHost(int seed = 42)
    {
        var host = new HostSim(new IslandWorld(seed), new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        host.SetHostName("Miller");
        return host;
    }

    static void Run(HostSim host, int ticks)
    {
        for (int i = 0; i < ticks; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false); }
    }

    [Fact]
    public void AJoiningPlayerStartsNearTheSpawnPointWithTheStartingItems()
    {
        var host = NewHost();
        host.AddPlayer(2);
        Run(host, 5);

        var a = host.States[HostSim.HostId];
        var b = host.States[2];
        float dx = a.X - b.X, dy = a.Y - b.Y;
        Assert.InRange(System.MathF.Sqrt(dx * dx + dy * dy), 10f, 30f);   // beside the host, not on top of them
        Assert.Equal(Inventory.Starter().Rows, host.InventoryOf(2)!.Rows);
        Assert.Equal(new[] { 1, 2 }, host.Snapshot().Players.Select(p => p.PeerId).ToArray());
    }

    [Fact]
    public void ANamedPlayerWhoLeavesGetsTheirPlaceAndItemsBackWhenTheyReturn()
    {
        var host = NewHost();
        host.AddPlayer(2);
        Assert.False(host.Hello(2, "Robin"));
        host.InventoryOf(2)!.Add(ItemId.OakBeam, 7);
        var there = host.States[2];
        there.X += 50f; there.SafeX += 50f;
        host.SetState(2, there);

        host.RemovePlayer(2);
        Assert.False(host.States.ContainsKey(2));
        Assert.True(host.Away.ContainsKey("robin"));   // names match whatever the capitals

        // They come back on another connection, so with another id.
        var told = new List<int>();
        host.InventoryChanged += told.Add;
        host.AddPlayer(3);
        Assert.True(host.Hello(3, "ROBIN"));
        Assert.Equal(there.X, host.States[3].X);
        Assert.Equal(7, host.InventoryOf(3)!.Count(ItemId.OakBeam));
        Assert.Contains(3, told);
        Assert.Empty(host.Away);

        // Saying hello again (a name change) doesn't hand anything out twice.
        Assert.False(host.Hello(3, "Robin"));
    }

    [Fact]
    public void TheSaveKeepsNamedPlayersHereOrAwayAndLeavesOutNamelessGuests()
    {
        var host = NewHost();
        host.AddPlayer(2); host.Hello(2, "Robin");
        host.AddPlayer(3); host.Hello(3, "Sam");
        host.AddPlayer(4);                       // never said a name
        host.RemovePlayer(3);

        var save = host.ToSave();
        Assert.Equal(new[] { "Miller", "Robin", "Sam" }, save.Players.Select(p => p.Name).OrderBy(n => n).ToArray());
        Assert.Single(save.Players, p => p.IsHost);

        // Loading it puts the host back and has the others waiting.
        var clock = new DayNightClock();
        var again = new HostSim(WorldSave.Decode(save.Encode())!.Restore(clock), clock);
        again.AddPlayer(HostSim.HostId);
        again.RestorePlayers(save);
        Assert.Equal(host.States[1].X, again.States[1].X);
        Assert.Equal(new[] { "Robin", "Sam" }, again.Away.Keys.OrderBy(n => n).ToArray());
    }

    [Fact]
    public void UsingAnItemFasterThanItsCooldownIsIgnored()
    {
        var host = NewHost();
        host.InventoryOf(1)!.Add(ItemId.OakLog, 5);
        Run(host, 5);
        var s = host.States[1];
        // Two free hex tops within reach to put logs on.
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        var spots = Hex.Neighbors
            .Select(n => new Pick(q + n.Dq, r + n.Dr, host.World.ColumnTop(q + n.Dq, r + n.Dr) - 1))
            .Where(p => ItemUse.WouldActAt(host.World, ItemId.OakLog, s, p, host.States.Values))
            .Take(2).ToArray();
        Assert.Equal(2, spots.Length);

        host.UseAt(1, ItemId.OakLog, spots[0]);
        host.UseAt(1, ItemId.OakLog, spots[1]);   // same instant: too soon
        Assert.Equal(4, host.InventoryOf(1)!.Count(ItemId.OakLog));

        host.Now += HostSim.CooldownFor(ItemId.OakLog);
        host.UseAt(1, ItemId.OakLog, spots[1]);
        Assert.Equal(3, host.InventoryOf(1)!.Count(ItemId.OakLog));
    }

    [Fact]
    public void ChangesToTheWorldAreAnnouncedOnceOnTheNextTick()
    {
        var host = NewHost();
        var batches = new List<int>();
        host.EditsApplied += ops => batches.Add(ops.Count);
        var (q, r) = host.World.SpawnTile;
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 2, r, Data: (byte)BlockKind.OakBeam, Level: host.World.ColumnTop(q + 2, r) + 1));
        Assert.Empty(batches);
        Run(host, 3);
        Assert.Equal(new[] { 1 }, batches.ToArray());
    }

    [Fact]
    public void ADropIsHandedToThePlayerStandingOnItAndTheyAreTold()
    {
        var host = NewHost();
        host.AddPlayer(2);
        Run(host, 5);
        var told = new List<int>();
        int dropNews = 0;
        host.InventoryChanged += told.Add;
        host.DropsChanged += () => dropNews++;
        var b = host.States[2];
        host.World.Drops.Spawn(ItemId.OakAcorn, 3, b.X, b.Y, b.Z);

        Run(host, 60);
        Assert.Equal(3, host.InventoryOf(2)!.Count(ItemId.OakAcorn));
        Assert.Equal(0, host.InventoryOf(1)!.Count(ItemId.OakAcorn));
        Assert.Contains(2, told);
        Assert.True(dropNews >= 2);   // it appeared, then it went
        Assert.Empty(host.World.Drops.All);
    }

    [Fact]
    public void AClientWalkingThroughRealPacketsStaysInStepWithTheHost()
    {
        var host = NewHost();
        host.AddPlayer(2);
        var clientWorld = new IslandWorld(host.World.Seed);
        ClientPrediction? prediction = null;
        var recent = new List<InputFrame>();
        float worst = 0;

        for (int tick = 1; tick <= 90; tick++)
        {
            // Client: predict, and send the last few inputs as bytes.
            if (prediction != null)
            {
                var input = new InputFrame(tick, tick < 60 ? 1f : 0f, tick < 30 ? 0f : 0.5f, tick % 20 == 0);
                prediction.ApplyLocalInput(input);
                recent.Add(input);
                if (recent.Count > InputsMsg.Redundancy) recent.RemoveAt(0);
                var packet = new InputsMsg(recent).Encode();
                Assert.Equal((byte)Msg.Inputs, packet[0]);
                // Every third packet is lost; the copies in the next ones cover for it.
                if (tick % 3 != 0)
                    foreach (var frame in InputsMsg.Decode(packet[1..])!.Value.Frames) host.EnqueueInput(2, frame);
            }

            host.Now += SimConfig.TickSeconds;
            host.Step(0, 0, false);

            // Host: the snapshot goes out as bytes too.
            var snap = Snapshot.Decode(host.Snapshot().Encode())!;
            var me = snap.Players.Single(p => p.PeerId == 2);
            if (prediction == null) prediction = new ClientPrediction(clientWorld, me.State);
            else
            {
                prediction.Reconcile(me.State, me.LastInputSeq);
                worst = System.Math.Max(worst, prediction.LastCorrection);
            }
        }

        Assert.True(host.States[2].X - host.States[1].X > 30f, "the client's player walked east on the host");
        Assert.True(worst < 0.01f, $"prediction was corrected by {worst} px");
    }
}
