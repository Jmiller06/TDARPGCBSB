using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Night Grablins (Miller, 0.3.2).</summary>
public class GrablinTests
{
    static HostSim NewHost(float time = 0f)
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(time));
        host.AddPlayer(HostSim.HostId);
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 1000f;
        return host;
    }

    static void Run(HostSim host, float seconds, Func<bool>? until = null)
    {
        for (int i = 0; i < (int)MathF.Ceiling(seconds / SimConfig.TickSeconds); i++)
        {
            host.Now += SimConfig.TickSeconds;
            host.Step(0, 0, false, clockScale: 0f);
            if (until != null && until()) return;
        }
    }

    static Grablin? Find(HostSim host, int id) => host.World.Mobs.Find<Grablin>(id);

    static int GrablinNear(HostSim host, float dx, float dy, bool stalking = true)
    {
        host.World.Mobs.GrablinsOut = false;
        var s = host.States[1];
        int id = host.World.Mobs.AddGrablin(s.X + dx, s.Y + dy, s.Z, stalking ? HostSim.HostId : 0);
        Assert.NotEqual(0, id);
        return id;
    }

    static void Swing(HostSim host, ItemId item, float dx, float dy)
    {
        host.Now += 1;
        host.Attack(HostSim.HostId, item, dx, dy, tryUse: false);
    }

    [Fact]
    public void BehindMeansTheBackOfWhereThePlayerLooks()
    {
        var p = PlayerState.SpawnAt(0, 0);
        Assert.True(Grablin.FromBehind(p, 0, -10));
        Assert.True(Grablin.FromBehind(p, 6, -6));
        Assert.False(Grablin.FromBehind(p, 0, 10));
        Assert.False(Grablin.FromBehind(p, 10, 0));
    }

    [Fact]
    public void TheyComeOutAtNightAndNotByDay()
    {
        var night = NewHost(0f);
        Run(night, 40f, () => night.World.Mobs.All.Any(m => m.Kind == MobKind.Grablin));
        Assert.Contains(night.World.Mobs.All, m => m.Kind == MobKind.Grablin);
        var p = night.States[1];
        Assert.All(night.World.Mobs.All.Where(m => m.Kind == MobKind.Grablin), m =>
            Assert.True(MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y)) > 150f, "one turned up in sight"));

        var day = NewHost(0.5f);
        Run(day, 40f);
        Assert.DoesNotContain(day.World.Mobs.All, m => m.Kind == MobKind.Grablin);
    }

    [Fact]
    public void ItCreepsRoundToTheBackAndStrikesForTwenty()
    {
        var host = NewHost();
        // In front of a player who looks +Y and stands still: it has to work its way round.
        int id = GrablinNear(host, 0, 40);
        Run(host, 8f, () => host.States[1].Health < SimConfig.MaxHealth);
        Assert.Equal(SimConfig.MaxHealth - Grablin.BackDamage, host.States[1].Health);
        var g = Find(host, id)!;
        Assert.True(g.Y < host.States[1].Y + 4f, "it should have struck from behind the player");
    }

    [Fact]
    public void FromTheFrontItHitsForTen()
    {
        var host = NewHost();
        int id = GrablinNear(host, 0, 30);
        // Out of patience, it goes in from wherever it is: keep turning the player to face it.
        host.World.Mobs.Change<Grablin>(id, g => g.Circling = Grablin.Patience + 1f);
        for (int i = 0; i < 90 && host.States[1].Health == SimConfig.MaxHealth; i++)
        {
            var g = Find(host, id)!;
            var me = host.States[1];
            float fx = g.X - me.X, fy = g.Y - me.Y, fl = MathF.Max(0.01f, MathF.Sqrt(fx * fx + fy * fy));
            me.FaceX = fx / fl; me.FaceY = fy / fl;
            host.SetState(HostSim.HostId, me);
            Run(host, SimConfig.TickSeconds);
        }
        Assert.Equal(SimConfig.MaxHealth - Grablin.FrontDamage, host.States[1].Health);
    }

    [Fact]
    public void ItSnatchesAnItemAndRunsInCirclesUntilHit()
    {
        var host = NewHost();
        var s = host.States[1];
        int drop = host.World.Drops.Spawn(ItemId.OakLog, 3, s.X + 70, s.Y, s.Z);
        host.World.Mobs.GrablinsOut = false;
        int id = host.World.Mobs.AddGrablin(s.X + 120, s.Y, s.Z);
        Run(host, 5f, () => Find(host, id)!.Act == MobAct.Joy);
        var g = Find(host, id)!;
        Assert.Equal(MobAct.Joy, g.Act);
        Assert.Equal(ItemId.OakLog, g.Held);
        Assert.Equal(3, g.HeldCount);
        Assert.Null(host.World.Drops.Find(drop));
        // Round and round it goes, staying about where it was.
        float cx = g.CircleX, cy = g.CircleY;
        Run(host, 4f);
        g = Find(host, id)!;
        Assert.Equal(MobAct.Joy, g.Act);
        Assert.True(MathF.Abs(MathF.Sqrt((g.X - g.CircleX) * (g.X - g.CircleX) + (g.Y - g.CircleY) * (g.Y - g.CircleY)) - Grablin.JoyRadius) < 6f);
    }

    [Fact]
    public void HitItBoltsAndKilledItDropsFurAndWhatItHeld()
    {
        var host = NewHost();
        int id = GrablinNear(host, 0, 12, stalking: false);
        host.World.Mobs.Change<Grablin>(id, g => { g.Held = ItemId.Rock; g.HeldCount = 2; });
        Swing(host, ItemId.DriftersHatchet, 0, 1);
        var hit = Find(host, id)!;
        Assert.Equal(MobAct.Flee, hit.Act);
        Assert.True(hit.Health < Grablin.MaxHealth);
        host.World.Mobs.Change<Grablin>(id, g => { g.X = host.States[1].X; g.Y = host.States[1].Y + 12; });
        Swing(host, ItemId.DriftersHatchet, 0, 1);
        Swing(host, ItemId.DriftersHatchet, 0, 1);
        Assert.Null(Find(host, id));
        Assert.Contains(host.World.Drops.All, d => d.Item == ItemId.Rock && d.Count == 2);
        Assert.True(host.World.Drops.All.Where(d => d.Item == ItemId.GrablinFur).Sum(d => d.Count) <= 2);
    }

    [Fact]
    public void AtDawnTheIdleOnesPoofAndTheFightingOnesStay()
    {
        var host = NewHost(0.26f);
        int idle = GrablinNear(host, 200, 0, stalking: false);
        int fighting = GrablinNear(host, 0, 30);
        host.World.Mobs.Change<Grablin>(fighting, g => g.SinceFight = 0f);
        Run(host, 3.5f);
        Assert.True(Find(host, idle) is null || Find(host, idle)!.Act == MobAct.Poof);
        Run(host, 1f);
        Assert.Null(Find(host, idle));
        Assert.NotNull(Find(host, fighting));
    }

    [Fact]
    public void TorchLightKeepsThemOff()
    {
        var host = NewHost();
        var s = host.States[1];
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.Torch, Level: (int)s.Z));
        Assert.True(Grablin.LitAt(host.World, s.X, s.Y, s.Z));
        Assert.False(Grablin.CanSpawnAt(host.World, q, r));
        // Stalking someone who stands by a torch, it lurks out at the edge of the light and never strikes.
        int id = GrablinNear(host, 0, 90);
        Run(host, 10f);
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
        var g = Find(host, id)!;
        Assert.False(Grablin.LitAt(host.World, g.X, g.Y, g.Z));
    }

    [Fact]
    public void TheHeldItemGoesOverTheWire()
    {
        var host = NewHost();
        int id = GrablinNear(host, 200, 0, stalking: false);
        host.World.Mobs.Change<Grablin>(id, g => { g.Held = ItemId.Torch; g.Act = MobAct.Joy; });
        var other = new Mobs();
        Assert.True(other.Decode(host.World.Mobs.Encode()));
        var copy = (Grablin)other.All.Single();
        Assert.Equal(ItemId.Torch, copy.Held);
        Assert.Equal(MobAct.Joy, copy.Act);
        Assert.Equal(0f, copy.Air);
    }
}
