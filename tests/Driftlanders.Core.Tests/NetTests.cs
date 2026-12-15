using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class NetTests
{
    [Fact]
    public void SnapshotRoundTrips()
    {
        var snap = new Snapshot
        {
            Tick = 1234,
            TimeOfDay = 0.42f,
            Players =
            {
                new PlayerSnapshot(1, 77, new PlayerState { X = 10.5f, Y = -3, Health = 85, Mode = PlayerMode.Falling, FallTime = 0.3f, SafeX = 1, SafeY = 2, FaceX = 0, FaceY = 1 }),
                new PlayerSnapshot(987654, 5, PlayerState.SpawnAt(400, 400)),
            },
        };
        var back = Snapshot.Decode(snap.Encode());
        Assert.NotNull(back);
        Assert.Equal(1234, back!.Tick);
        Assert.Equal(0.42f, back.TimeOfDay);
        Assert.Equal(snap.Players, back.Players);
    }

    [Fact]
    public void BadSnapshotDataIsRejected()
    {
        Assert.Null(Snapshot.Decode(new byte[] { 99, 1, 2 }));
        Assert.Null(Snapshot.Decode(new byte[] { Snapshot.FormatVersion, 1 }));
    }

    [Fact]
    public void PredictionMatchesHostWhenNothingIsLost()
    {
        var world = new IslandWorld(8);
        var (tx, ty) = world.SpawnTile;
        var start = PlayerState.SpawnAt(tx * 16 + 8, ty * 16 + 8);
        var client = new ClientPrediction(world, start);
        var hostState = start;
        var queue = new HostInputQueue();

        for (int seq = 1; seq <= 60; seq++)
        {
            var input = new InputFrame(seq, seq % 20 < 10 ? 1 : 0, seq % 7 < 3 ? -1 : 0.5f);
            client.ApplyLocalInput(input);
            queue.Enqueue(input);

            // Host lags a few ticks behind, as it would over a network.
            if (seq > 3)
            {
                var next = queue.Next();
                PlayerSim.Step(ref hostState, next, world);
                client.Reconcile(hostState, queue.LastProcessedSeq);
                Assert.True(client.LastCorrection < 0.001f, $"tick {seq} corrected by {client.LastCorrection}");
            }
        }
        Assert.Equal(3, client.PendingCount);
    }

    [Fact]
    public void HostQueueIgnoresDuplicatesAndOldInputs()
    {
        var q = new HostInputQueue();
        q.Enqueue(new InputFrame(1, 1, 0));
        q.Enqueue(new InputFrame(1, 1, 0));
        q.Enqueue(new InputFrame(2, 0, 1));
        Assert.Equal(1, q.Next().Seq);
        q.Enqueue(new InputFrame(1, 1, 0));
        Assert.Equal(2, q.Next().Seq);
        var idle = q.Next();
        Assert.Equal(2, idle.Seq);
        Assert.Equal(0f, idle.MoveX);
    }

    [Fact]
    public void ClockCyclesThroughDayAndNight()
    {
        var clock = new DayNightClock(0.5f);
        Assert.Equal(1f, clock.SkyBrightness);
        Assert.Equal("12:00", clock.ClockText);
        clock.Advance(SimConfig.DayLengthSeconds / 2);
        Assert.Equal(0f, clock.SkyBrightness);
        Assert.True(clock.IsNight);
        clock.Advance(SimConfig.DayLengthSeconds * 0.3f);
        Assert.InRange(clock.TimeOfDay, 0.29f, 0.31f); // wrapped past midnight
        Assert.InRange(DayNightClock.BrightnessAt(0.2f), 0.01f, 0.99f);
    }
}


public class MessageRouterTests
{
    static void RoundTrips<T>(T message) where T : struct, Driftlanders.Core.Net.IMessage<T>
    {
        var packet = message.Encode();
        Assert.Equal((byte)T.Type, packet[0]);
        Assert.Equal(message, T.Decode(packet[1..]));
        Assert.Equal(packet, T.Decode(packet[1..])!.Value.Encode());
    }

    [Fact]
    public void EveryPlainMessageStartsWithItsTypeAndReadsBackTheSame()
    {
        RoundTrips(new Driftlanders.Core.Net.WelcomeMsg(3, 42, 900));
        RoundTrips(new Driftlanders.Core.Net.UseItemMsg(Driftlanders.Core.Items.ItemId.FeroAxe));
        RoundTrips(new Driftlanders.Core.Net.AttackMsg(Driftlanders.Core.Items.ItemId.SimplePickaxe, 0.6f, -0.8f, true));
        RoundTrips(new Driftlanders.Core.Net.ConsumeMsg(Driftlanders.Core.Items.ItemId.RawSpam));
        RoundTrips(new Driftlanders.Core.Net.FeedMobMsg(17));
        RoundTrips(new Driftlanders.Core.Net.PlaceWallMsg(1, -2, 3, 2, 5, 3));
        RoundTrips(new Driftlanders.Core.Net.SwapWallsMsg(1, -2, 3, 1, 4, 2));
        RoundTrips(new Driftlanders.Core.Net.PlaceDoorMsg(4, 5, 1, 0, 1));
        RoundTrips(new Driftlanders.Core.Net.PlaceFloorMsg(1, 2, 3, 4, 5, 2, Driftlanders.Core.Items.ItemId.StoneFloor));
        RoundTrips(new Driftlanders.Core.Net.KilnMsg(1, 2, 3, (Driftlanders.Core.Sim.KilnAction)1));
        RoundTrips(new Driftlanders.Core.Net.TakeFloorPieceMsg(1, 2, 3, 4, 16));
        RoundTrips(new Driftlanders.Core.Net.PlaceStairsMsg(1, 2, 3, 4, Driftlanders.Core.Items.ItemId.StoneStairs));
        RoundTrips(new Driftlanders.Core.Net.SleepMsg(7, 8, 2));
        RoundTrips(new Driftlanders.Core.Net.RespawnMsg(true));
        RoundTrips(new Driftlanders.Core.Net.DoorMsg(1, 2, 3, 1, true));
        RoundTrips(new Driftlanders.Core.Net.CraftMsg(12, 3));
        RoundTrips(new Driftlanders.Core.Net.HelloMsg("Miller"));
        RoundTrips(new Driftlanders.Core.Net.HeldMsg(Driftlanders.Core.Items.ItemId.Torch));
        RoundTrips(new Driftlanders.Core.Net.ChatMsg(2, "hello there"));
        RoundTrips(new Driftlanders.Core.Net.PlaceWallStairsMsg(1, 2, 3, 2, 3));
    }

    [Fact]
    public void TheRouterHandsEachMessageToItsHandlerAndDropsTheRest()
    {
        var seen = new System.Collections.Generic.List<string>();
        var router = new Driftlanders.Core.Net.MessageRouter<int>()
            .On<Driftlanders.Core.Net.SleepMsg>((from, m) => seen.Add($"{from} sleeps at {m.Q},{m.R},{m.Level}"))
            .On<Driftlanders.Core.Net.ChatMsg>((from, m) => seen.Add($"{from} says {m.Text}"))
            .OnBytes(Driftlanders.Core.Net.Msg.Drops, (from, bytes) => seen.Add($"{bytes.Length} bytes of drops"));

        Assert.True(router.Route(Driftlanders.Core.Net.Msg.Sleep, 2, new Driftlanders.Core.Net.SleepMsg(7, 8, 2).Encode()[1..]));
        Assert.True(router.Route(Driftlanders.Core.Net.Msg.Chat, 3, new Driftlanders.Core.Net.ChatMsg(0, "hi").Encode()[1..]));
        Assert.True(router.Route(Driftlanders.Core.Net.Msg.Drops, 0, new byte[5]));
        Assert.True(router.Route(Driftlanders.Core.Net.Msg.Sleep, 2, new byte[2]));   // cut short: listened for, and dropped
        Assert.False(router.Route(Driftlanders.Core.Net.Msg.Craft, 2, new byte[3]));  // nobody listens
        Assert.Equal(new[] { "2 sleeps at 7,8,2", "3 says hi", "5 bytes of drops" }, seen);
        Assert.Throws<System.ArgumentException>(() => router.On<Driftlanders.Core.Net.SleepMsg>((_, _) => { }));   // one handler a message
    }
}
