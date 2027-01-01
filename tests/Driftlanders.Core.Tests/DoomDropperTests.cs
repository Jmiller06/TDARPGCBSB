using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Doom Droppers (Miller, 0.2.3): stone skulls that fall on you out in the open, then hop after you.</summary>
public class DoomDropperTests
{
    static HostSim NewHost()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0f));   // night: no Sporks about
        host.AddPlayer(HostSim.HostId);
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 1000f;    // none of their own accord
        host.World.Mobs.GrablinsOut = false;   // nor Grablins (0.3.2)
        return host;
    }

    static void Run(HostSim host, float seconds, float moveX = 0, float moveY = 0)
    {
        for (int i = 0; i < (int)MathF.Ceiling(seconds / SimConfig.TickSeconds); i++) { host.Now += SimConfig.TickSeconds; host.Step(moveX, moveY, false, clockScale: 0f); }
    }

    static Mob Dropper(HostSim host) => host.World.Mobs.All.Single(m => m.Kind == MobKind.DoomDropper);

    static void Swing(HostSim host, ItemId item, float dx = 0, float dy = 1)
    {
        host.Now += 1;
        host.Attack(HostSim.HostId, item, dx, dy, tryUse: false);
    }

    [Fact]
    public void ItFallsForFiveSecondsAndLandsOnSomeoneStandingStill()
    {
        var host = NewHost();
        Assert.True(host.World.Mobs.DropOn(host.World, 1, host.States[1]));
        Run(host, 4.8f);
        Assert.Equal(MobAct.Fall, Dropper(host).Act);
        Assert.True(Dropper(host).Air > 0 && Dropper(host).Air < DoomDropper.FallHeight * 0.2f, "it should be nearly down");
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
        Run(host, 0.3f);
        Assert.Equal(SimConfig.MaxHealth - DoomDropper.LandDamage, host.States[1].Health);
        Assert.NotEqual(MobAct.Stunned, Dropper(host).Act);
    }

    [Fact]
    public void KeepMovingAndItMissesAndSitsDazedForThreeSeconds()
    {
        var host = NewHost();
        host.World.Mobs.DropOn(host.World, 1, host.States[1]);
        // Round and round a small patch: it follows at half your speed and never catches up.
        for (int leg = 0; leg < 11; leg++)
            Run(host, 0.5f, leg % 4 == 0 ? 1 : leg % 4 == 2 ? -1 : 0, leg % 4 == 1 ? 1 : leg % 4 == 3 ? -1 : 0);
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
        Assert.Equal(MobAct.Stunned, Dropper(host).Act);
        Run(host, 2.0f, 1, 0);
        Assert.Equal(MobAct.Stunned, Dropper(host).Act);
        Run(host, 1.2f, 1, 0);
        Assert.NotEqual(MobAct.Stunned, Dropper(host).Act);
    }

    [Fact]
    public void ItDoesNotComeForSomeoneUnderARoof()
    {
        var host = NewHost();
        var s = host.States[1];
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        Assert.True(DoomDropper.UnderOpenSky(host.World, s.X, s.Y, s.Z));
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPlatform, Level: (int)s.Z + 2));
        Assert.False(DoomDropper.UnderOpenSky(host.World, s.X, s.Y, s.Z));
        Assert.False(host.World.Mobs.DropOn(host.World, 1, host.States[1]));
        Assert.Empty(host.World.Mobs.All);
    }

    [Fact]
    public void OneComesByItselfWhenItsTimeIsUp()
    {
        var host = NewHost();
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 2f / SimConfig.DayLengthSeconds;   // two seconds
        host.World.Mobs.DoomQuietUntil = 0;
        Run(host, 1f);
        Assert.Empty(host.World.Mobs.All);
        Run(host, 1.5f);
        Assert.Equal(MobAct.Fall, Dropper(host).Act);
    }

    [Fact]
    public void NoneComesOnTheWorldsFirstDay()
    {
        // Miller (0.3.3): half a day to two days apart, none on the first day.
        var host = NewHost();
        Assert.Equal(0.5f, new Mobs().DoomMinDays);
        Assert.Equal(2f, new Mobs().DoomMaxDays);
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 2f / SimConfig.DayLengthSeconds;   // two seconds
        Run(host, 4f);      // the clock stands still at the very start of the world
        Assert.Empty(host.World.Mobs.All);
        host.Clock.TotalDays = 1.3;     // a full day after the morning it began
        Run(host, 2.5f);
        Assert.Equal(MobAct.Fall, Dropper(host).Act);
    }

    [Fact]
    public void OnTheGroundItHopsOntoSomeoneStandingStillForTen()
    {
        var host = NewHost();
        var s = host.States[1];
        host.World.Mobs.AddDropper(s.X, s.Y + 24f, s.Z);
        Run(host, 1.2f);
        Assert.Equal(SimConfig.MaxHealth - DoomDropper.SlamDamage, host.States[1].Health);
        var after = host.States[1];
        Assert.True(MathF.Abs(after.X - s.X) + MathF.Abs(after.Y - s.Y) > 5f, "the slam should shove you back");
    }

    [Theory]
    [InlineData(ItemId.SimplePickaxe, 5)]
    [InlineData(ItemId.FeroPickaxe, 4)]
    public void OnlyAPickaxeBreaksIt(ItemId pick, int blows)
    {
        var host = NewHost();
        host.InventoryOf(1)!.Add(pick);
        var s = host.States[1];
        host.World.Mobs.AddDropper(s.X, s.Y + 12f, s.Z);
        // Dazed, so it stays put while it is hit.
        for (int i = 0; i < blows; i++)
        {
            Assert.Single(host.World.Mobs.All);
            Swing(host, pick);
        }
        Assert.Empty(host.World.Mobs.All);
        var drops = host.World.Drops.All;
        Assert.InRange(drops.Where(d => d.Item == ItemId.StoneBlock).Sum(d => d.Count), 3, 10);
        Assert.Equal(2, drops.Where(d => d.Item == ItemId.Incendium).Sum(d => d.Count));
        Assert.Equal(1, drops.Where(d => d.Item == ItemId.DoomCore).Sum(d => d.Count));
    }

    [Fact]
    public void AHatchetOnlyKnocksItBack()
    {
        var host = NewHost();
        var s = host.States[1];
        host.World.Mobs.AddDropper(s.X, s.Y + 12f, s.Z);
        Swing(host, ItemId.DriftersHatchet);
        var m = Dropper(host);
        Assert.Equal(DoomDropper.MaxHealth, m.Health);
        Assert.Equal(MobAct.Knocked, m.Act);
        Run(host, 0.3f);
        Assert.True(Dropper(host).Y > s.Y + 12f + 20f, "it should have slid away");
        Assert.Equal(SimConfig.MaxHealth, host.States[1].Health);
    }

    [Fact]
    public void KnockedOffTheIslandItIsGoneAndLeavesNothing()
    {
        var host = NewHost();
        var world = host.World;
        // Out along +q from the start to the last hex with ground under it.
        var (q, r) = world.SpawnTile;
        while (world.IsGround(q + 1, r)) q++;
        while (world.Edits.BlocksIn(q, r).Count > 0 || world.TreeAt(q, r) != null || world.TreeAt(q - 1, r) != null) r++;
        while (world.IsGround(q + 1, r)) q++;
        var (cx, cy) = Hex.Center(q, r);
        var s = host.States[1];
        s.X = cx - 14f; s.Y = cy; s.Z = world.ColumnTop(q, r);
        host.SetState(1, s);
        int id = world.Mobs.AddDropper(cx + 4f, cy, world.ColumnTop(q, r));
        Swing(host, ItemId.DriftersHatchet, 1, 0);
        Run(host, 0.4f);
        Assert.Equal(MobAct.Plunge, Dropper(host).Act);
        Run(host, 2f);
        Assert.Empty(world.Mobs.All);
        Assert.Empty(world.Drops.All);
    }

    [Fact]
    public void TheListKeepsItsHeightOverTheWire()
    {
        var host = NewHost();
        host.World.Mobs.DropOn(host.World, 1, host.States[1]);
        Run(host, 1f);
        var other = new Mobs();
        Assert.True(other.Decode(host.World.Mobs.Encode()));
        var m = other.All.Single();
        Assert.Equal(MobKind.DoomDropper, m.Kind);
        Assert.Equal(MobAct.Fall, m.Act);
        Assert.Equal(Dropper(host).Air, m.Air, 0);
    }
}
