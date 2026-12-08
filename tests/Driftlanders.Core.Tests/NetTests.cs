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

