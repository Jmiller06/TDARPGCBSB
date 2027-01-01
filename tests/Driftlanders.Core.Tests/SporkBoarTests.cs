using System;
using System.IO;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Spork boars and the wait between litters (Miller, 0.3.3).</summary>
public class SporkBoarTests
{
    static HostSim NewHost()
    {
        // Night, so no wild Sporks turn up.
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0f));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, double seconds, float clockScale = 0f)
    {
        for (int i = 0; i < seconds / SimConfig.TickSeconds; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, clockScale); }
    }

    static int Boar(HostSim host, float dx, float dy)
    {
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X + dx, s.Y + dy, s.Z);
        host.World.Mobs.Change<Spork>(id, m => m.SetMale(true));
        return id;
    }

    static Spork Get(HostSim host, int id) => host.World.Mobs.All.OfType<Spork>().Single(m => m.Id == id);

    [Fact]
    public void ABoarHasHalfAgainTheHealthAndGoresTwiceAsHard()
    {
        Assert.Equal(75, Spork.MaleHealth);
        var host = NewHost();
        int id = Boar(host, 0, 12);
        Assert.Equal(Spork.MaleHealth, Get(host, id).Health);
        host.World.Mobs.Face(id, 0, -1);
        int before = host.States[1].Health;
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
        Assert.Equal(before - 2 * Spork.CounterDamage, host.States[1].Health);
    }

    [Fact]
    public void ABoarHitFromBehindRunsHalfAsLongThenChargesThenRunsForGood()
    {
        var host = NewHost();
        int id = Boar(host, 0, 12);
        host.World.Mobs.Face(id, 0, 1);   // looking away
        int before = host.States[1].Health;
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
        Assert.Equal(before, host.States[1].Health);
        Assert.Equal(MobAct.Flee, Get(host, id).Act);
        Assert.Equal(Spork.MaleFleeSeconds, Get(host, id).ActTime, 2);
        Run(host, Spork.MaleFleeSeconds + 0.1);
        Assert.Equal(MobAct.Charge, Get(host, id).Act);
        // It comes back and hits.
        for (int i = 0; i < 200 && Get(host, id).Act == MobAct.Charge; i++) Run(host, SimConfig.TickSeconds);
        Assert.Equal(before - Spork.MaleCounterDamage, host.States[1].Health);
        var after = Get(host, id);
        Assert.Equal(MobAct.Flee, after.Act);
        Assert.True(after.ActTime > Spork.FleeSeconds - 0.2f);
        // And then it settles down instead of charging again.
        Run(host, Spork.FleeSeconds + 0.2);
        Assert.NotEqual(MobAct.Charge, Get(host, id).Act);
        Assert.Equal(before - Spork.MaleCounterDamage, host.States[1].Health);
    }

    [Fact]
    public void AChargeThatMissesRunsOutAndTheBoarRunsAway()
    {
        var host = NewHost();
        int id = Boar(host, 0, 12);
        host.World.Mobs.Face(id, 0, 1);
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
        Run(host, Spork.MaleFleeSeconds + 0.1);
        Assert.Equal(MobAct.Charge, Get(host, id).Act);
        host.World.Mobs.Change<Spork>(id, m => { m.Foe = 99; });   // whoever it was after is gone
        Run(host, SimConfig.TickSeconds * 2);
        Assert.Equal(MobAct.Flee, Get(host, id).Act);
    }

    [Fact]
    public void ABoarDropsOneToThreeLeatherAndIsWorthTwoExperience()
    {
        for (int round = 0; round < 6; round++)
        {
            var host = NewHost();
            int id = Boar(host, 0, 12);
            host.World.Mobs.Change<Spork>(id, m => m.Health = 5);
            host.World.Mobs.Face(id, 0, 1);
            int xp = host.States[1].Xp;
            host.Now += 1;
            host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
            Assert.DoesNotContain(host.World.Mobs.All, m => m.Id == id);
            Assert.Equal(xp + 2, host.States[1].Xp);
            int leather = host.World.Drops.All.Where(d => d.Item == ItemId.SporkLeather).Sum(d => d.Count);
            Assert.InRange(leather, 1, 3);
        }
    }

    [Fact]
    public void TwoSowsDoNotMakeALitter()
    {
        var host = NewHost();
        var s = host.States[1];
        host.InventoryOf(1)!.Add(ItemId.GrubRoot, 2);
        int a = host.World.Mobs.Add(MobKind.Spork, s.X + 20f, s.Y + 6f, s.Z), b = host.World.Mobs.Add(MobKind.Spork, s.X - 20f, s.Y + 6f, s.Z);
        Assert.True(host.FeedMob(HostSim.HostId, a));
        Assert.True(host.FeedMob(HostSim.HostId, b));
        Run(host, 6.0);
        Assert.DoesNotContain(host.World.Mobs.All.OfType<Spork>(), m => m.Baby);
    }

    [Fact]
    public void AfterALitterBothParentsWaitHalfADayBeforeTheyTakeAnotherRoot()
    {
        var host = NewHost();
        var s = host.States[1];
        host.InventoryOf(1)!.Add(ItemId.GrubRoot, 4);
        int a = host.World.Mobs.Add(MobKind.Spork, s.X + 20f, s.Y + 6f, s.Z), b = Boar(host, -20f, 6f);
        Assert.True(host.FeedMob(HostSim.HostId, a));
        Assert.True(host.FeedMob(HostSim.HostId, b));
        Run(host, 6.0);
        Assert.Contains(host.World.Mobs.All.OfType<Spork>(), m => m.Baby);
        foreach (int id in new[] { a, b })
        {
            Assert.InRange(Get(host, id).RestDays, 0.45f, 0.5f);
            Assert.False(Get(host, id).Hungry);
            Get(host, id).X = s.X + 10f; Get(host, id).Y = s.Y + 4f;
            Assert.False(host.FeedMob(HostSim.HostId, id));
        }
        // The host sends the wait (and the boar) to everyone.
        var copy = new Mobs();
        Assert.True(copy.Decode(host.World.Mobs.Encode()));
        var sent = copy.All.OfType<Spork>().Single(m => m.Id == b);
        Assert.True(sent.Male);
        Assert.InRange(sent.RestDays, 0.45f, 0.51f);
        Assert.False(copy.All.OfType<Spork>().Single(m => m.Id == a).Male);
        // Half a day on, they will.
        Run(host, SimConfig.DayLengthSeconds * 0.52 / 60, clockScale: 60f);
        Assert.Equal(0f, Get(host, a).RestDays);
        Get(host, a).X = s.X + 10f; Get(host, a).Y = s.Y + 4f;
        host.World.Mobs.Change<Spork>(a, m => { m.Act = MobAct.Idle; m.ActTime = 5f; });
        Assert.True(host.FeedMob(HostSim.HostId, a));
    }

    [Fact]
    public void ASporkWaitingAfterALitterDoesNotFollowAGrubRoot()
    {
        // Miller (0.3.3): resting Sporks don't come over to a Grub Root in your hand.
        var host = NewHost();
        var s = host.States[1];
        int resting = host.World.Mobs.Add(MobKind.Spork, s.X + 90f, s.Y, s.Z);
        int ready = host.World.Mobs.Add(MobKind.Spork, s.X - 90f, s.Y, s.Z);
        host.World.Mobs.Change<Spork>(resting, m => m.BreedAt = host.Clock.TotalDays + 0.25);
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.GrubRoot);
        host.SetHeld(HostSim.HostId, ItemId.GrubRoot);
        Run(host, 4.0);
        Assert.Equal(MobAct.Follow, Get(host, ready).Act);
        Assert.NotEqual(MobAct.Follow, Get(host, resting).Act);
        Assert.True(Get(host, resting).X - s.X > 50f, "the resting one stays where it was");
    }

    [Fact]
    public void BoarsAndTheWaitAreSaved()
    {
        var host = NewHost();
        int id = Boar(host, 30, 0);
        host.World.Mobs.Change<Spork>(id, m => m.BreedAt = 3.25);
        var loaded = new Mobs();
        Assert.True(loaded.DecodeSave(host.World.Mobs.EncodeSave()));
        var back = loaded.All.OfType<Spork>().Single();
        Assert.True(back.Male);
        Assert.Equal(3.25, back.BreedAt);
    }

    [Fact]
    public void SporksFromAWorldSavedBeforeBoarsComeBackHalfAndHalf()
    {
        // Layout 1, as 0.2.4 to 0.3.2 wrote it.
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            w.Write((byte)1);
            w.Write((ushort)Mobs.MaxMobs);
            for (int i = 0; i < Mobs.MaxMobs; i++)
            {
                w.Write(i * 20f); w.Write(0f); w.Write(3f); w.Write(0f); w.Write(1f);
                w.Write((short)40); w.Write((byte)MobAct.Idle); w.Write(1f); w.Write((byte)2);
                w.Write((byte)0); w.Write(0f); w.Write(0.0);
            }
        }
        var loaded = new Mobs(7);
        Assert.True(loaded.DecodeSave(ms.ToArray()));
        var sporks = loaded.All.OfType<Spork>().ToList();
        Assert.Equal(Mobs.MaxMobs, sporks.Count);
        int boars = sporks.Count(m => m.Male);
        Assert.InRange(boars, 10, 30);
        Assert.All(sporks.Where(m => m.Male), m => Assert.Equal(60, m.Health));   // 40 of 50 -> 60 of 75
        Assert.All(sporks.Where(m => !m.Male), m => Assert.Equal(40, m.Health));
    }

    [Fact]
    public void WildSporksAreHalfBoars()
    {
        int boars = 0;
        for (int id = 1; id <= 400; id++) if (Spork.MaleById(id)) boars++;
        Assert.InRange(boars, 160, 240);
    }
}
