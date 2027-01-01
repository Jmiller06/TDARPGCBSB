using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Drifter talent tree (Miller, 0.4.1).</summary>
public class TalentTests
{
    /// <summary>A player at this level, with no talents yet.</summary>
    static PlayerState AtLevel(int level)
    {
        var s = PlayerState.SpawnAt(0, 0);
        int xp = 0;
        for (int l = 1; l < level; l++) xp += Progression.XpToNext(l);
        Progression.Award(ref s, xp);
        s.Health = s.MaxHealth;
        Assert.Equal(level, s.Level);
        return s;
    }

    static void Learn(ref PlayerState s, Talent t, int times)
    {
        for (int i = 0; i < times; i++) Assert.True(TalentTree.Learn(ref s, t), $"{t} rank {i + 1}: {TalentTree.Problem(s, t)}");
    }

    [Fact]
    public void EachLevelGivesAPointAndATalentStopsAtFive()
    {
        var s = AtLevel(1);
        Assert.Equal(0, TalentTree.FreePoints(s));
        Assert.False(TalentTree.Learn(ref s, Talent.Acclimation));
        s = AtLevel(8);
        Assert.Equal(7, TalentTree.FreePoints(s));
        Learn(ref s, Talent.Acclimation, 5);
        Assert.False(TalentTree.Learn(ref s, Talent.Acclimation));   // 5/5
        Assert.Equal(2, TalentTree.FreePoints(s));
    }

    [Fact]
    public void TiersOpenAtFiveTenAndFifteenPointsAndTierTwoNeedsItsTalentFull()
    {
        var s = AtLevel(30);
        Assert.NotNull(TalentTree.Problem(s, Talent.MightOfArms));     // tier 1 needs 5 spent
        Learn(ref s, Talent.Acclimation, 4);
        Assert.False(TalentTree.Learn(ref s, Talent.Conditioning));
        Learn(ref s, Talent.Acclimation, 1);
        Learn(ref s, Talent.MightOfArms, 4);
        Learn(ref s, Talent.Handiness, 1);                               // 10 spent
        Assert.False(TalentTree.Learn(ref s, Talent.HatchetSpecialist)); // Might of Arms only 4/5
        Assert.False(TalentTree.Learn(ref s, Talent.Craftiness));        // Handiness 1/5
        Learn(ref s, Talent.MightOfArms, 1);
        Learn(ref s, Talent.HatchetSpecialist, 3);                       // 14 spent
        Assert.False(TalentTree.Learn(ref s, Talent.FleetOfFoot));
        Learn(ref s, Talent.HatchetSpecialist, 1);
        Learn(ref s, Talent.FleetOfFoot, 5);
        Assert.False(TalentTree.Learn(ref s, Talent.Fortitude));         // Conditioning 0/5
    }

    [Fact]
    public void HealthTalentsRaiseTheMaximumAndTheHealthWithIt()
    {
        var s = AtLevel(16);
        int baseMax = s.MaxHealth;
        Learn(ref s, Talent.Acclimation, 5);
        Learn(ref s, Talent.Conditioning, 5);
        Learn(ref s, Talent.Fortitude, 2);
        Assert.Equal(baseMax + 50 + 50 + 40, s.MaxHealth);
        Assert.Equal(s.MaxHealth, s.Health);
        Assert.True(s.Talents.CanWear(ArmorClass.Medium));
        Assert.False(s.Talents.CanWear(ArmorClass.Heavy));
    }

    [Fact]
    public void DamageSpeedAndCraftingBonuses()
    {
        var t = new TalentRanks().With(Talent.MightOfArms, 5).With(Talent.HatchetSpecialist, 5).With(Talent.Handiness, 2).With(Talent.FleetOfFoot, 3).With(Talent.Craftiness, 5);
        Assert.Equal(15, t.Damage(ItemId.DriftersHatchet, 10));         // +25% might, +25% hatchet
        Assert.Equal(10, t.Damage(ItemId.SimplePickaxe, 8));      // +25%
        Assert.Equal(1.35f, t.UseSpeed(ItemId.DriftersHatchet), 3);     // Handiness 10% and Hatchet Specialist 25%
        Assert.Equal(1.1f, t.UseSpeed(ItemId.SimpleShovel), 3);
        Assert.Equal(1f, t.UseSpeed(ItemId.OakLog));
        Assert.Equal(1.3f, t.SpeedFactor, 3);
        Assert.Equal(1f, t.DoubleCraftChance(ItemId.OakBeam));
        Assert.Equal(0f, t.DoubleCraftChance(ItemId.SimpleShovel));    // a tool is equipment
        Assert.Equal(0f, t.DoubleCraftChance(ItemId.LeatherTunic));
        Assert.Equal(0f, t.DoubleCraftChance(ItemId.Torch));
        Assert.True(HostSim.CooldownFor(ItemId.SimpleShovel, t) < HostSim.CooldownFor(ItemId.SimpleShovel));
    }

    [Fact]
    public void FleetOfFootWalksFaster()
    {
        var world = new IslandWorld(42);
        var (tx, ty) = world.SpawnTile;
        var (cx, cy) = Hex.Center(tx, ty);
        var slow = PlayerState.SpawnAt(cx, cy);
        slow.Z = world.ColumnTop(tx, ty);
        var fast = slow;
        fast.Talents = new TalentRanks().With(Talent.FleetOfFoot, 5);
        PlayerSim.Step(ref slow, new InputFrame(1, 1, 0), world);
        PlayerSim.Step(ref fast, new InputFrame(1, 1, 0), world);
        Assert.Equal((slow.X - cx) * 1.5f, fast.X - cx, 2);
    }

    [Fact]
    public void CraftinessAtFiveMakesEveryCraftDouble()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0.5f));
        host.AddPlayer(HostSim.HostId);
        var s = AtLevel(30);
        Learn(ref s, Talent.Acclimation, 5);
        Learn(ref s, Talent.Handiness, 5);
        Learn(ref s, Talent.Craftiness, 5);
        host.SetState(HostSim.HostId, s);
        var recipe = RecipeCatalog.All.First(r => r.Output.Id == ItemId.OakBeam && r.Station == CraftStation.None);
        var inv = host.InventoryOf(HostSim.HostId)!;
        int before = inv.Count(ItemId.OakBeam);
        foreach (var i in recipe.Inputs) inv.Add(i.Id, i.Count * 3);
        host.Craft(HostSim.HostId, recipe.Id, 3);
        Assert.Equal(before + recipe.Output.Count * 6, inv.Count(ItemId.OakBeam));
    }

    [Fact]
    public void TheHostChecksTheRulesAndTalentsAreSavedAndSent()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0.5f));
        host.AddPlayer(HostSim.HostId);
        host.LearnTalent(HostSim.HostId, Talent.Acclimation);
        Assert.Equal(0, host.States[HostSim.HostId].Talents.Spent);   // no points at level 1
        host.SetState(HostSim.HostId, AtLevel(4));
        host.LearnTalent(HostSim.HostId, Talent.MightOfArms);        // tier 1 is shut
        host.LearnTalent(HostSim.HostId, Talent.Acclimation);
        host.LearnTalent(HostSim.HostId, Talent.Acclimation);
        var s = host.States[HostSim.HostId];
        Assert.Equal(2, s.Talents[Talent.Acclimation]);
        Assert.Equal(2, s.Talents.Spent);

        var world = new IslandWorld(42);
        PlayerSim.Die(ref s);
        PlayerSim.Respawn(ref s, world);
        Assert.Equal(2, s.Talents[Talent.Acclimation]);              // kept through death

        var save = WorldSave.Capture(world, new DayNightClock());
        save.Players.Add(WorldSave.PlayerOf("Miller", true, s, TestKit.Starter()));
        save.Players.Add(WorldSave.PlayerOf("Friend", false, PlayerState.SpawnAt(1, 2), TestKit.Starter()));
        var loaded = WorldSave.Decode(save.Encode())!;
        Assert.Equal(s.Talents, loaded.Players[0].State.Talents);
        Assert.False(loaded.Players[1].State.Talents.Any);

        var snap = new Snapshot { Tick = 1, Players = { new PlayerSnapshot(1, 0, s) } };
        Assert.Equal(s.Talents, Snapshot.Decode(snap.Encode())!.Players[0].State.Talents);
        Assert.Equal(new LearnTalentMsg(6), LearnTalentMsg.Decode(new LearnTalentMsg(6).Encode()[1..]));
    }

    [Fact]
    public void AllArmourSoFarIsLight()
    {
        var worn = ItemCatalog.All.OfType<WearableItem>().ToList();
        Assert.NotEmpty(worn);
        Assert.All(worn, w => Assert.Equal(ArmorClass.Light, w.Weight));
    }
}
