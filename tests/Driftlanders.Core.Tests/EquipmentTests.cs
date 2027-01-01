using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Equipment slots, the Character panel's rules and the Grablin Fur Cloak (Miller, 0.3.3).</summary>
public class EquipmentTests
{
    static HostSim NewHost()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0.5f));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    [Fact]
    public void TheCloakIsMadeFromTenFurAndTenFiberAtAWorkbench()
    {
        var recipe = RecipeCatalog.Making(ItemId.GrablinFurCloak).Single();
        Assert.Equal(CraftStation.Workbench, recipe.Station);
        Assert.Equal(10, recipe.Inputs.Single(i => i.Id == ItemId.GrablinFur).Count);
        Assert.Equal(10, recipe.Inputs.Single(i => i.Id == ItemId.Fiber).Count);
        var cloak = Assert.IsType<WearableItem>(ItemCatalog.Get(ItemId.GrablinFurCloak));
        Assert.Equal(WearSpot.Back, cloak.Spot);
        Assert.Equal(1, cloak.Armor);
    }

    [Fact]
    public void ThereAreTwelveSlotsWithTwoForRingsAndTwoHands()
    {
        Assert.Equal(12, Equipment.Slots);
        Assert.Equal(2, Enumerable.Range(0, Equipment.Slots).Count(i => Equipment.IsHand((EquipSlot)i)));
        Assert.Equal(2, Enumerable.Range(0, Equipment.Slots).Count(i => Equipment.SpotOf((EquipSlot)i) == WearSpot.Ring));
    }

    [Fact]
    public void PuttingOnTakesItOutOfThePackAndTakingOffPutsItBack()
    {
        var inv = new Inventory();
        inv.Add(ItemId.GrablinFurCloak, 2);
        Assert.False(inv.Equip(EquipSlot.Head, ItemId.GrablinFurCloak));   // a cloak goes on the back
        Assert.False(inv.Equip(EquipSlot.Back, ItemId.OakLog));
        Assert.True(inv.Equip(EquipSlot.Back, ItemId.GrablinFurCloak));
        Assert.Equal(ItemId.GrablinFurCloak, inv.Worn[EquipSlot.Back]);
        Assert.Equal(1, inv.Count(ItemId.GrablinFurCloak));
        Assert.Equal(1, inv.Worn.Armor);
        Assert.True(inv.Unequip(EquipSlot.Back));
        Assert.Equal(ItemId.None, inv.Worn[EquipSlot.Back]);
        Assert.Equal(2, inv.Count(ItemId.GrablinFurCloak));
        Assert.Equal(0, inv.Worn.Armor);
        Assert.False(inv.Unequip(EquipSlot.Back));
    }

    [Fact]
    public void WhatIsWornIsKeptInTheInventoryBytesAndNothingWornChangesNoBytes()
    {
        var inv = new Inventory();
        inv.Add(ItemId.OakLog, 3);
        int plain = inv.Encode().Length;
        Assert.Equal(2 + 5, plain);   // the 0.3.2 layout: count, then id and count per row
        inv.Add(ItemId.GrablinFurCloak);
        inv.Equip(EquipSlot.Back, ItemId.GrablinFurCloak);
        var back = Inventory.Decode(inv.Encode())!;
        Assert.Equal(ItemId.GrablinFurCloak, back.Worn[EquipSlot.Back]);
        Assert.Equal(3, back.Count(ItemId.OakLog));
        Assert.False(back.Has(ItemId.GrablinFurCloak));
    }

    [Fact]
    public void TheHostPutsItOnWhereItGoesAndEveryoneSeesIt()
    {
        var host = NewHost();
        host.InventoryOf(1)!.Add(ItemId.GrablinFurCloak);
        host.Equip(1, ItemId.GrablinFurCloak);
        Assert.Equal(ItemId.GrablinFurCloak, host.InventoryOf(1)!.Worn[EquipSlot.Back]);
        var snap = Snapshot.Decode(host.Snapshot().Encode())!;
        Assert.Equal((byte)ItemId.GrablinFurCloak, snap.Players[0].Worn![(int)EquipSlot.Back]);
        host.Unequip(1, EquipSlot.Back);
        Assert.Null(Snapshot.Decode(host.Snapshot().Encode())!.Players[0].Worn);
    }

    [Fact]
    public void TheCloakTakesOneOffEachBlow()
    {
        var host = NewHost();
        Assert.Equal(10, host.Blocked(1, 10));
        host.InventoryOf(1)!.Add(ItemId.GrablinFurCloak);
        host.Equip(1, ItemId.GrablinFurCloak);
        Assert.Equal(9, host.Blocked(1, 10));
        Assert.Equal(19, host.Blocked(1, 20));
        Assert.Equal(0, host.Blocked(1, 1));
    }

    [Fact]
    public void ASporkHittingBackDoesOneLessThroughTheCloak()
    {
        var host = NewHost();
        host.InventoryOf(1)!.Add(ItemId.GrablinFurCloak);
        host.Equip(1, ItemId.GrablinFurCloak);
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y + 12, s.Z);
        host.World.Mobs.Face(id, 0, -1);
        int before = host.States[1].Health;
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);
        Assert.Equal(before - (Spork.CounterDamage - 1), host.States[1].Health);
    }

    [Fact]
    public void WhatIsWornIsSavedWithTheWorld()
    {
        var host = NewHost();
        host.InventoryOf(1)!.Add(ItemId.GrablinFurCloak);
        host.Equip(1, ItemId.GrablinFurCloak);
        var save = WorldSave.Decode(host.ToSave().Encode())!;
        Assert.Equal(ItemId.GrablinFurCloak, save.Players.Single(p => p.IsHost).Inventory.Worn[EquipSlot.Back]);
    }

    [Fact]
    public void TheTunicTakesAnyLowQualityLeatherAndTenFiberAtAWorkbench()
    {
        var recipe = RecipeCatalog.Making(ItemId.LeatherTunic).Single();
        Assert.Equal(CraftStation.Workbench, recipe.Station);
        Assert.Equal(MaterialClass.LowQualityLeather, recipe.ClassOf(recipe.Inputs.Single(i => i.Id == ItemId.SporkLeather)));
        Assert.Equal(10, recipe.Inputs.Single(i => i.Id == ItemId.Fiber).Count);
        var tunic = Assert.IsType<WearableItem>(ItemCatalog.Get(ItemId.LeatherTunic));
        Assert.Equal(WearSpot.Body, tunic.Spot);
        Assert.Equal(2, tunic.Armor);
        Assert.Contains(recipe, RecipeCatalog.UsedIn(ItemId.SporkLeather));

        var inv = new Inventory();
        inv.Add(ItemId.SporkLeather, 9);
        inv.Add(ItemId.Fiber, 10);
        Assert.False(Crafting.CanCraft(inv, recipe));
        inv.Add(ItemId.SporkLeather, 2);
        Assert.True(Crafting.Craft(inv, recipe));
        Assert.Equal(1, inv.Count(ItemId.SporkLeather));
        Assert.Equal(0, inv.Count(ItemId.Fiber));
        Assert.Equal(1, inv.Count(ItemId.LeatherTunic));
    }

    [Fact]
    public void TrousersTakeAnyLowQualityLeatherAndGoOnTheLegs()
    {
        var recipe = RecipeCatalog.Making(ItemId.LeatherTrousers).Single();
        Assert.Equal(CraftStation.Workbench, recipe.Station);
        Assert.Equal(MaterialClass.LowQualityLeather, recipe.ClassOf(recipe.Inputs.Single(i => i.Id == ItemId.SporkLeather)));
        Assert.Equal(10, recipe.Inputs.Single(i => i.Id == ItemId.SporkLeather).Count);
        Assert.Equal(10, recipe.Inputs.Single(i => i.Id == ItemId.Fiber).Count);
        var trousers = Assert.IsType<WearableItem>(ItemCatalog.Get(ItemId.LeatherTrousers));
        Assert.Equal(WearSpot.Legs, trousers.Spot);
        Assert.Equal(2, trousers.Armor);
    }

    [Fact]
    public void TheHatIsFiveFurAndFiveFiberForTheHead()
    {
        var recipe = RecipeCatalog.Making(ItemId.GrablinFurHat).Single();
        Assert.Equal(CraftStation.Workbench, recipe.Station);
        Assert.Equal(5, recipe.Inputs.Single(i => i.Id == ItemId.GrablinFur).Count);
        Assert.Equal(5, recipe.Inputs.Single(i => i.Id == ItemId.Fiber).Count);
        var hat = Assert.IsType<WearableItem>(ItemCatalog.Get(ItemId.GrablinFurHat));
        Assert.Equal(WearSpot.Head, hat.Spot);
        Assert.Equal(1, hat.Armor);
    }

    [Fact]
    public void BootsAreFiveLeatherFiveFurAndFiveFiberForTheFeet()
    {
        var recipe = RecipeCatalog.Making(ItemId.SurvivorBoots).Single();
        Assert.Equal(CraftStation.Workbench, recipe.Station);
        Assert.True(recipe.ByClass);
        Assert.Equal(new[] { 5, 5, 5 }, new[] { ItemId.SporkLeather, ItemId.GrablinFur, ItemId.Fiber }.Select(id => recipe.Inputs.Single(i => i.Id == id).Count).ToArray());
        var boots = Assert.IsType<WearableItem>(ItemCatalog.Get(ItemId.SurvivorBoots));
        Assert.Equal(WearSpot.Feet, boots.Spot);
        Assert.Equal(1, boots.Armor);
        Assert.Equal(0.05f, boots.SpeedBonus);
    }

    [Fact]
    public void BootsWalkYouFivePercentFaster()
    {
        float Walked(bool boots)
        {
            var host = NewHost();
            if (boots)
            {
                host.InventoryOf(1)!.Add(ItemId.SurvivorBoots);
                host.Equip(1, ItemId.SurvivorBoots);
                Assert.Equal(ItemId.SurvivorBoots, host.InventoryOf(1)!.Worn[EquipSlot.Feet]);
            }
            for (int i = 0; i < 5; i++) host.Step(0, 0, false);   // settle on the ground
            float x0 = host.States[1].X;
            for (int i = 0; i < 10; i++) host.Step(1, 0, false);
            return host.States[1].X - x0;
        }
        float plain = Walked(false), shod = Walked(true);
        Assert.True(plain > 1f);
        Assert.InRange(shod / plain, 1.04f, 1.06f);
    }

    [Fact]
    public void PredictionWalksAtTheBootsSpeedToo()
    {
        var host = NewHost();
        var start = host.States[1];
        var plain = new ClientPrediction(host.World, start);
        var shod = new ClientPrediction(host.World, start) { SpeedFactor = 1.05f };
        for (int i = 1; i <= 10; i++) { plain.ApplyLocalInput(new InputFrame(i, 1, 0, false)); shod.ApplyLocalInput(new InputFrame(i, 1, 0, false)); }
        Assert.True(shod.State.X - start.X > plain.State.X - start.X);
    }

    [Fact]
    public void TunicAndCloakTogetherTakeThreeOffEachBlow()
    {
        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.GrablinFurCloak);
        inv.Add(ItemId.LeatherTunic);
        host.Equip(1, ItemId.GrablinFurCloak);
        host.Equip(1, ItemId.LeatherTunic);
        Assert.Equal(ItemId.LeatherTunic, inv.Worn[EquipSlot.Body]);
        Assert.Equal(17, host.Blocked(1, 20));
    }

    [Fact]
    public void GrownSporksDropNoneToTwoLeather()
    {
        var seen = new System.Collections.Generic.HashSet<int>();
        for (int run = 0; run < 40; run++)
        {
            var host = new HostSim(new IslandWorld(100 + run), new DayNightClock(0.5f));
            host.AddPlayer(HostSim.HostId);
            var s = host.States[1];
            int id = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y + 12, s.Z);
            host.World.Mobs.Face(id, 0, 1);
            host.World.Mobs.Attack(host.World, s, 0, 1, Spork.MaxHealth, out _);
            int leather = host.World.Drops.All.Where(d => d.Item == ItemId.SporkLeather).Sum(d => d.Count);
            Assert.InRange(leather, 0, 2);
            Assert.Equal(1, host.World.Drops.All.Where(d => d.Item == ItemId.RawSpam).Sum(d => d.Count));
            seen.Add(leather);
        }
        Assert.Equal(3, seen.Count);
    }

    [Fact]
    public void HandsHoldAReferenceThatGoesWhenTheLastOneIsUsed()
    {
        var inv = new Inventory();
        inv.Add(ItemId.Torch, 2);
        Assert.True(Equipment.Fits(ItemId.Torch, EquipSlot.OffHand));
        Assert.True(Equipment.Fits(ItemId.Torch, EquipSlot.MainHand));     // equipment goes in either hand
        Assert.False(Equipment.Fits(ItemId.Torch, EquipSlot.Head));
        Assert.True(inv.Equip(EquipSlot.OffHand, ItemId.Torch));
        Assert.Equal(2, inv.Count(ItemId.Torch));                          // still in the pack
        Assert.Equal(ItemId.Torch, inv.Worn[EquipSlot.OffHand]);
        inv.Remove(ItemId.Torch, 1);
        Assert.Equal(ItemId.Torch, inv.Worn[EquipSlot.OffHand]);
        inv.Remove(ItemId.Torch, 1);
        Assert.Equal(ItemId.None, inv.Worn[EquipSlot.OffHand]);            // used the last one
    }

    [Fact]
    public void ToolsAreEquipmentForEitherHand()
    {
        foreach (var tool in new[] { ItemId.SimpleShovel, ItemId.SimplePickaxe, ItemId.DriftersHatchet })
        {
            Assert.True(ItemCatalog.Get(tool).IsHandEquipment);
            Assert.True(Equipment.Fits(tool, EquipSlot.MainHand));
            Assert.True(Equipment.Fits(tool, EquipSlot.OffHand));
            Assert.False(Equipment.Fits(tool, EquipSlot.Belt));
        }
        Assert.False(ItemCatalog.Get(ItemId.GrablinFurCloak).IsHandEquipment);
        var inv = new Inventory();
        inv.Add(ItemId.SimpleShovel);
        Assert.Equal(EquipSlot.OffHand, inv.Worn.SlotFor(ItemId.SimpleShovel));
    }
}
