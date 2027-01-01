using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Experience and levels (Miller, 0.3.2).</summary>
public class ProgressionTests
{
    [Fact]
    public void LevelTwoTakesTenAndEachLevelAfterTakesAQuarterMore()
    {
        Assert.Equal(new[] { 10, 13, 16, 20, 24, 31 }, Enumerable.Range(1, 6).Select(Progression.XpToNext).ToArray());
        Assert.Equal((1, 0, 10), Progression.Progress(0));
        Assert.Equal((1, 9, 10), Progression.Progress(9));
        Assert.Equal((2, 0, 13), Progression.Progress(10));
        Assert.Equal((3, 1, 16), Progression.Progress(24));
    }

    [Fact]
    public void EachLevelAddsOneMaximumHealth()
    {
        var s = PlayerState.SpawnAt(0, 0);
        Assert.Equal(1, s.Level);
        Assert.Equal(SimConfig.MaxHealth, s.MaxHealth);
        s.Health = 50;
        Assert.Equal(2, Progression.Award(ref s, 23));   // 10 + 13: level 3
        Assert.Equal(3, s.Level);
        Assert.Equal(SimConfig.MaxHealth + 2, s.MaxHealth);
        Assert.Equal(52, s.Health);
    }

    [Theory]
    [InlineData(MobKind.Spork, 1)]
    [InlineData(MobKind.Grablin, 2)]
    [InlineData(MobKind.DoomDropper, 5)]
    public void KillsAreWorthTheirXp(MobKind kind, int xp) => Assert.Equal(xp, Progression.XpFor(kind));

    [Fact]
    public void KillingASporkWithAHatchetGivesOneXp()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0.5f));
        host.AddPlayer(HostSim.HostId);
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y + 12, s.Z);
        host.World.Mobs.Face(id, 0, 1);
        for (int i = 0; i < 5; i++)
        {
            host.World.Mobs.Change<Spork>(id, m => { m.X = s.X; m.Y = s.Y + 12; m.FaceX = 0; m.FaceY = 1; });
            host.Now += 1;
            host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
        }
        Assert.Null(host.World.Mobs.Find<Spork>(id));
        Assert.Equal(1, host.States[1].Xp);
    }

    [Fact]
    public void ExperienceSurvivesDeathSavesAndTheWire()
    {
        var world = new IslandWorld(42);
        var s = PlayerState.SpawnAt(0, 0);
        Progression.Award(ref s, 40);
        PlayerSim.Die(ref s);
        PlayerSim.Respawn(ref s, world);
        Assert.Equal(40, s.Xp);
        Assert.Equal(s.MaxHealth, s.Health);
        Assert.True(s.MaxHealth > SimConfig.MaxHealth);

        var save = WorldSave.Capture(world, new DayNightClock());
        save.Players.Add(WorldSave.PlayerOf("Miller", true, s, TestKit.Starter()));
        save.Players.Add(WorldSave.PlayerOf("Friend", false, PlayerState.SpawnAt(1, 2), TestKit.Starter()));
        var loaded = WorldSave.Decode(save.Encode())!;
        Assert.Equal(40, loaded.Players[0].State.Xp);
        Assert.Equal(0, loaded.Players[1].State.Xp);

        var snap = new Snapshot { Tick = 1, Players = { new PlayerSnapshot(1, 0, s) } };
        Assert.Equal(40, Snapshot.Decode(snap.Encode())!.Players[0].State.Xp);
    }

    [Fact]
    public void FoodHealsUpToTheRaisedMaximum()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0.5f));
        host.AddPlayer(HostSim.HostId);
        var s = host.States[1];
        Progression.Award(ref s, 23);   // level 3: 102 most
        s.Health = 100;
        host.SetState(HostSim.HostId, s);
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.RawSpam, 1);
        host.Consume(HostSim.HostId, ItemId.RawSpam);
        Assert.Equal(102, host.States[1].Health);
    }
}
