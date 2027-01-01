using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class MobTests
{
    static HostSim NewHost(float time = 0.5f, int seed = 42)
    {
        var host = new HostSim(new IslandWorld(seed), new DayNightClock(time));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, int ticks)
    {
        for (int i = 0; i < ticks; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, clockScale: 0f); }
    }

    /// <summary>A Spork right in front of the host (who faces +Y at the spawn point), looking away from them unless told to face them.</summary>
    static int SporkInFront(HostSim host, float ahead = 12f, bool facingPlayer = false)
    {
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y + ahead, s.Z);
        host.World.Mobs.Face(id, 0, facingPlayer ? -1 : 1);
        return id;
    }

    static void Swing(HostSim host, ItemId item, float dx = 0, float dy = 1)
    {
        host.Now += 1;
        host.Attack(HostSim.HostId, item, dx, dy, tryUse: false);
    }

    [Fact]
    public void SporksTurnUpByDayInClumpsOfOneToThreeOutOfSight()
    {
        var host = NewHost(time: 0.5f);
        Run(host, 30 * 20);
        var mobs = host.World.Mobs.All;
        Assert.NotEmpty(mobs);
        Assert.True(mobs.Count <= Spork.NearTarget + 2, $"{mobs.Count} sporks around one player");
        var p = host.States[1];
        Assert.All(mobs, m => Assert.True(MathF.Abs(m.X - p.X) > 250 || MathF.Abs(m.Y - p.Y) > 300, "a spork appeared in view"));
        Assert.All(mobs, m => Assert.Equal(MobKind.Spork, m.Kind));
    }

    [Fact]
    public void NoSporksTurnUpAtNight()
    {
        var host = NewHost(time: 0.0f);
        Run(host, 30 * 20);
        Assert.DoesNotContain(host.World.Mobs.All, m => m.Kind == MobKind.Spork);
    }

    [Fact]
    public void ASporkWandersThenRootsAndStaysOnTheGround()
    {
        var host = NewHost(time: 0.0f);
        int id = SporkInFront(host, 30f);
        var start = host.World.Mobs.All[0].Copy();   // as it stood: the creature itself moves on
        bool wandered = false, rooted = false;
        float far = 0;
        for (int i = 0; i < 30 * 60; i++)
        {
            Run(host, 1);
            var m = host.World.Mobs.All.Single(x => x.Id == id);
            wandered |= m.Act == MobAct.Wander;
            rooted |= m.Act == MobAct.Root;
            far = MathF.Max(far, MathF.Sqrt((m.X - start.X) * (m.X - start.X) + (m.Y - start.Y) * (m.Y - start.Y)));
            Assert.True(host.World.IsGroundAtPixel(m.X, m.Y), "the spork walked off the island");
        }
        Assert.True(wandered && rooted);
        Assert.InRange(far, 5f, 400f);
    }

    [Fact]
    public void AWornHatchetKillsASporkInFiveHitsAndItDropsRawSpam()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host);
        for (int hit = 1; hit <= 4; hit++)
        {
            // Bring it back in front each time: it runs when hit.
            var m = host.World.Mobs.All[0];
            Swing(host, ItemId.DriftersHatchet, m.X - host.States[1].X, m.Y - host.States[1].Y);
            Assert.Single(host.World.Mobs.All);
            Assert.Equal(Spork.MaxHealth - hit * ItemCatalog.HatchetDamage, host.World.Mobs.All[0].Health);
        }
        Assert.Empty(host.World.Drops.All);
        Swing(host, ItemId.DriftersHatchet);
        Assert.Empty(host.World.Mobs.All);
        var drop = Assert.Single(host.World.Drops.All);
        Assert.Equal(ItemId.RawSpam, drop.Item);
        Assert.Equal(1, drop.Count);
    }

    [Fact]
    public void AFeroHatchetHitsTwentyPercentHarder()
    {
        var host = NewHost(time: 0.0f);
        host.InventoryOf(1)!.Add(ItemId.FeroAxe);
        SporkInFront(host);
        Swing(host, ItemId.FeroAxe);
        Assert.Equal(Spork.MaxHealth - 12, host.World.Mobs.All[0].Health);
        Assert.Equal(1.2, ItemCatalog.FeroHatchetDamage / (double)ItemCatalog.HatchetDamage, 3);
    }

    [Fact]
    public void ASwingMissesWhatIsBehindOrOutOfReach()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host, 14f);
        Swing(host, ItemId.DriftersHatchet, 0, -1);   // the other way
        Assert.Equal(Spork.MaxHealth, host.World.Mobs.All[0].Health);
        Swing(host, ItemId.DriftersHatchet, 0, 1);
        Assert.Equal(Spork.MaxHealth - 10, host.World.Mobs.All[0].Health);

        var far = NewHost(time: 0.0f);
        SporkInFront(far, 45f);
        Swing(far, ItemId.DriftersHatchet);
        Assert.Equal(Spork.MaxHealth, far.World.Mobs.All[0].Health);
    }

    [Fact]
    public void ASporkHitWhileFacingThePlayerStrikesBackThenRuns()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host, facingPlayer: true);
        var was = host.States[1];
        Swing(host, ItemId.DriftersHatchet);
        // Shoved a little way back, straight away from the Spork (which stood at +Y).
        Assert.Equal(was.X, host.States[1].X, 3);
        Assert.Equal(was.Y - Spork.CounterKnockback, host.States[1].Y, 3);
        Assert.Equal(10, Spork.CounterDamage);
        Assert.Equal(SimConfig.MaxHealth - 10, host.States[1].Health);
        Assert.Equal(MobAct.Strike, host.World.Mobs.All[0].Act);
        var p = host.States[1];
        float Dist() { var m = host.World.Mobs.All[0]; return MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y)); }
        Run(host, (int)(30 * Spork.StrikeSeconds) + 2);
        Assert.Equal(MobAct.Flee, host.World.Mobs.All[0].Act);
        float before = Dist();
        Run(host, 30);
        Assert.True(Dist() > before + 20f, "it should run once it has struck");
        Assert.Equal(SimConfig.MaxHealth - 10, host.States[1].Health);
    }

    [Fact]
    public void ASporkHitFromBehindOrTheSideDoesNotStrikeBack()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host);
        Swing(host, ItemId.DriftersHatchet);
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
        Assert.Equal(MobAct.Flee, host.World.Mobs.All[0].Act);

        var side = NewHost(time: 0.0f);
        int id = SporkInFront(side);
        side.World.Mobs.Face(id, 1, 0);
        Swing(side, ItemId.DriftersHatchet);
        Assert.Equal(SimConfig.MaxHealth, side.States[1].Health);
    }

    [Fact]
    public void ASporkAlreadyStrikingOrRunningDoesNotStrikeAgain()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host, facingPlayer: true);
        Swing(host, ItemId.DriftersHatchet);
        Swing(host, ItemId.DriftersHatchet);   // still mid-lunge, still facing the player
        Assert.Equal(SimConfig.MaxHealth - 10, host.States[1].Health);
    }

    [Fact]
    public void AShoveStopsAtAnEdgeAndNeverThrowsYouOff()
    {
        var world = new IslandWorld(7);
        var (tx, ty) = world.SpawnTile;
        var (cx, cy) = Hex.Center(tx, ty);
        var s = PlayerState.SpawnAt(cx, cy);
        s.Z = world.ColumnTop(tx, ty);
        // A long way in one direction: wherever it ends up, there is still ground under the player at their level.
        PlayerSim.Knockback(ref s, world, 1, 0, 4000f);
        Assert.NotEqual(IslandWorld.NoGround, world.FloorBelowAtPixel(s.X, s.Y, s.Z, SimConfig.StepUp));
        Assert.True(world.FloorBelowAtPixel(s.X, s.Y, s.Z, SimConfig.StepUp) >= s.Z - 0.5f);
        Assert.True(s.X > cx, "it should have moved at all");
    }

    [Fact]
    public void TheKillingBlowIsNotAnswered()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host, facingPlayer: true);
        int hits = host.World.Mobs.Attack(host.World, host.States[1], 0, 1, Spork.MaxHealth, out int counter);
        Assert.Equal(1, hits);
        Assert.Equal(0, counter);
        Assert.Empty(host.World.Mobs.All);
    }

    [Fact]
    public void AHitSporkRunsAwayForAFewSecondsThenGoesBackToNormal()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host);
        Swing(host, ItemId.DriftersHatchet);
        var p = host.States[1];
        float Dist() { var m = host.World.Mobs.All[0]; return MathF.Sqrt((m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y)); }
        Assert.Equal(MobAct.Flee, host.World.Mobs.All[0].Act);
        float before = Dist();
        Run(host, 30);
        Assert.True(Dist() > before + 20f, "it should have run from the player");
        Assert.Equal(MobAct.Flee, host.World.Mobs.All[0].Act);
        Run(host, (int)(30 * Spork.FleeSeconds));
        Assert.NotEqual(MobAct.Flee, host.World.Mobs.All[0].Act);
    }

    [Fact]
    public void SwingingTurnsThePlayerAndTellsEveryone()
    {
        var host = NewHost(time: 0.0f);
        EditOp? swing = null;
        host.EditsApplied += ops => { foreach (var op in ops) if (op.Kind == EditKind.Swing) swing = op; };
        Swing(host, ItemId.DriftersHatchet, 1, 0);
        Run(host, 1);
        Assert.Equal(1f, host.States[1].FaceX, 3);
        Assert.NotNull(swing);
        Assert.Equal(1, swing!.Value.Peer);
        Assert.Equal((byte)ItemId.DriftersHatchet, swing.Value.Data);
        Assert.Equal(0, swing.Value.Q);
    }

    [Fact]
    public void OnlyAWeaponYouHoldSwings()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host);
        Swing(host, ItemId.FeroAxe);      // not in the inventory
        Swing(host, ItemId.SimpleShovel); // not a weapon
        Assert.Equal(Spork.MaxHealth, host.World.Mobs.All[0].Health);
    }

    [Fact]
    public void RawSpamIsAConsumableMaterialThatGivesFiveHealthBack()
    {
        var def = ItemCatalog.Get(ItemId.RawSpam);
        Assert.Equal(ItemCategory.Material, def.Category);
        Assert.True(def.IsConsumable);

        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.RawSpam, 3);
        // At full health nothing is eaten.
        host.Consume(1, ItemId.RawSpam);
        Assert.Equal(3, inv.Count(ItemId.RawSpam));

        var s = host.States[1];
        s.Health = 92;
        host.SetState(1, s);
        host.Consume(1, ItemId.RawSpam);
        Assert.Equal(97, host.States[1].Health);
        host.Consume(1, ItemId.RawSpam);
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
        Assert.Equal(1, inv.Count(ItemId.RawSpam));
        // Things that are no food are not eaten.
        host.SetState(1, s);
        host.Consume(1, ItemId.DriftersHatchet);
        Assert.True(inv.Has(ItemId.DriftersHatchet));
    }

    [Fact]
    public void TheMobListSurvivesTheWire()
    {
        var host = NewHost(time: 0.0f);
        SporkInFront(host);
        SporkInFront(host, 30f);
        Swing(host, ItemId.DriftersHatchet);
        var copy = new Mobs();
        Assert.True(copy.Decode(host.World.Mobs.Encode()));
        Assert.Equal(2, copy.All.Count);
        for (int i = 0; i < 2; i++)
        {
            var a = host.World.Mobs.All[i]; var b = copy.All[i];
            Assert.Equal(a.Id, b.Id);
            Assert.Equal(a.X, b.X);
            Assert.Equal(a.Health, b.Health);
            Assert.Equal(a.Act, b.Act);
            Assert.Equal(a.FaceX, b.FaceX, 1);
        }
        Assert.False(copy.Decode(new byte[] { 3, 1 }));
        Assert.True(host.World.Mobs.Encode().Length <= 1 + 17 * Mobs.MaxMobs);
    }

    [Fact]
    public void AttackAndConsumeMessagesSurviveTheWire()
    {
        var attack = AttackMsg.Decode(new AttackMsg(ItemId.FeroAxe, 0.6f, -0.8f, true).Encode()[1..]);
        Assert.Equal(new AttackMsg(ItemId.FeroAxe, 0.6f, -0.8f, true), attack);
        Assert.Equal(new ConsumeMsg(ItemId.RawSpam), ConsumeMsg.Decode(new ConsumeMsg(ItemId.RawSpam).Encode()[1..]));
        Assert.Null(AttackMsg.Decode(new byte[] { 1, 2 }));
    }
}

public class MobFactoryTests
{
    [Fact]
    public void MakesEachKindAsItsOwnClassAtFullHealth()
    {
        Assert.IsType<Spork>(MobFactory.Create(MobKind.Spork));
        Assert.IsType<DoomDropper>(MobFactory.Create(MobKind.DoomDropper));
        Assert.Equal(Spork.MaxHealth, MobFactory.Create(MobKind.Spork)!.Health);
        Assert.Equal(DoomDropper.MaxHealth, MobFactory.Create<DoomDropper>().Health);
        foreach (var kind in Enum.GetValues<MobKind>())
        {
            Assert.True(MobFactory.Knows(kind));
            Assert.Equal(kind, MobFactory.Create(kind)!.Kind);
        }
        Assert.Null(MobFactory.Create((MobKind)200));   // from a newer version
    }

    [Fact]
    public void AKindFromANewerVersionIsLeftOutOfTheList()
    {
        var mobs = new Mobs();
        mobs.Add(MobKind.Spork, 1, 2, 3);
        mobs.Add(MobKind.DoomDropper, 4, 5, 6);
        var bytes = mobs.Encode();
        bytes[3] = 200;   // the first creature's kind byte
        var other = new Mobs();
        Assert.True(other.Decode(bytes));
        Assert.Equal(MobKind.DoomDropper, Assert.Single(other.All).Kind);
        Assert.Equal(0, new Mobs().Add((MobKind)200, 0, 0, 0));
    }

    [Fact]
    public void ACopyStaysAsItWasWhileTheCreatureMovesOn()
    {
        var mobs = new Mobs();
        int id = mobs.Add(MobKind.Spork, 10, 20, 0);
        var was = (Spork)mobs.All[0].Copy();
        Assert.True(mobs.Change<Spork>(id, s => { s.X = 99; s.Love = 5; }));
        Assert.False(mobs.Change<DoomDropper>(id, d => d.Stun = 1));   // it is not one of those
        Assert.Equal((10f, 0f), (was.X, was.Love));
        Assert.Equal((99f, 5f), (mobs.Find<Spork>(id)!.X, mobs.Find<Spork>(id)!.Love));
    }
}
