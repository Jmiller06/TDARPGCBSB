using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>0.2.4: the Masonry Slab and its stone recipes, the Stone Kiln and its fuel, Fero Ingots.</summary>
public class StoneAndKilnTests
{
    static Recipe Making(ItemId item, ItemId from) => RecipeCatalog.Making(item).Single(r => r.Uses(from));

    [Fact]
    public void TheRecipesAreTheOnesAskedFor()
    {
        var slab = RecipeCatalog.Making(ItemId.MasonrySlab).Single();
        Assert.Equal(new[] { new ItemStack(ItemId.StoneBlock, 1), new ItemStack(ItemId.OakPlanks, 7), new ItemStack(ItemId.Rock, 5), new ItemStack(ItemId.Stick, 5), new ItemStack(ItemId.Fiber, 6) }, slab.Inputs);
        Assert.Equal(CraftStation.Workbench, slab.Station);
        void Is(ItemId outId, int outN, ItemId inId, int inN, CraftStation at)
        {
            var r = Making(outId, inId);
            Assert.Equal(new[] { new ItemStack(inId, inN) }, r.Inputs);
            Assert.Equal(new ItemStack(outId, outN), r.Output);
            Assert.Equal(at, r.Station);
        }
        Is(ItemId.StonePillar, 4, ItemId.StoneBlock, 1, CraftStation.MasonrySlab);
        Is(ItemId.StoneBrick, 4, ItemId.StonePillar, 1, CraftStation.MasonrySlab);
        Is(ItemId.StonePlatform, 1, ItemId.StoneBrick, 7, CraftStation.MasonrySlab);
        Is(ItemId.StoneFloor, 6, ItemId.StonePlatform, 1, CraftStation.MasonrySlab);
        Is(ItemId.StoneWall, 1, ItemId.StoneBrick, 2, CraftStation.MasonrySlab);
        Is(ItemId.StoneStairs, 1, ItemId.StonePillar, 2, CraftStation.MasonrySlab);
        Is(ItemId.StoneStairs, 1, ItemId.StoneBrick, 8, CraftStation.MasonrySlab);
        Is(ItemId.Charcoal, 1, ItemId.OakLog, 1, CraftStation.Kiln);
        Is(ItemId.Charcoal, 1, ItemId.OakBeam, 1, CraftStation.Kiln);
        Is(ItemId.CookedSpam, 1, ItemId.RawSpam, 1, CraftStation.Kiln);
        Is(ItemId.FeroIngot, 1, ItemId.Fero, 1, CraftStation.Kiln);
        Assert.Equal(10, ItemCatalog.Get(ItemId.CookedSpam).Heals);
        // The Fero upgrades take ingots now, at a Workbench.
        foreach (var tool in new[] { ItemId.FeroAxe, ItemId.FeroShovel, ItemId.FeroPickaxe })
        {
            var r = RecipeCatalog.Making(tool).Single();
            Assert.True(r.Uses(ItemId.FeroIngot));
            Assert.False(r.Uses(ItemId.Fero));
            Assert.Equal(CraftStation.Workbench, r.Station);
        }
    }

    [Fact]
    public void CharcoalLastsFiveCraftsAndIncendiumTen()
    {
        var f = new KilnFuel(1, 1, 0, false);
        Assert.Equal(15, f.CraftsLeft);
        Assert.True(f.Burn(out f));
        Assert.Equal(new KilnFuel(0, 1, 4, false), f);   // charcoal first by default
        for (int i = 0; i < 4; i++) Assert.True(f.Burn(out f));
        Assert.True(f.Burn(out f));                       // nothing else: the Incendium is lit
        Assert.Equal(new KilnFuel(0, 0, 9, false), f);
        for (int i = 0; i < 9; i++) Assert.True(f.Burn(out f));
        Assert.False(f.Burn(out _));
        Assert.False(f.Fueled);
        Assert.True(new KilnFuel(3, 2, 0, true).Burn(out var inc));
        Assert.Equal(new KilnFuel(3, 1, 9, true), inc);
        Assert.Equal(inc, KilnFuel.Unpack(inc.Pack()));
    }

    static (HostSim Host, IslandWorld World, Inventory Inv, (int Q, int R, int Level) Kiln) AtAKiln()
    {
        var world = new IslandWorld(7);
        var host = new HostSim(world, new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.StoneKiln, Level: top));
        return (host, world, host.InventoryOf(HostSim.HostId)!, (q + 1, r, top));
    }

    [Fact]
    public void TheKilnOnlyCraftsWhileItHasFuelAndUsedFuelStaysIn()
    {
        var (host, world, inv, k) = AtAKiln();
        byte smelt = Making(ItemId.FeroIngot, ItemId.Fero).Id;
        inv.Add(ItemId.Fero, 20); inv.Add(ItemId.Charcoal, 2); inv.Add(ItemId.Incendium, 1);
        host.Craft(HostSim.HostId, smelt);
        Assert.Equal(0, inv.Count(ItemId.FeroIngot));           // cold
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.AddCharcoal);
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.AddCharcoal);
        Assert.Equal(0, inv.Count(ItemId.Charcoal));
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.TakeCharcoal);   // unlit: it comes back out
        Assert.Equal(1, inv.Count(ItemId.Charcoal));
        host.Craft(HostSim.HostId, smelt);
        Assert.Equal(1, inv.Count(ItemId.FeroIngot));
        Assert.Equal(new KilnFuel(0, 0, 4, false), world.Edits.KilnAt(k.Q, k.R, k.Level));
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.TakeCharcoal);   // lit: it stays
        Assert.Equal(1, inv.Count(ItemId.Charcoal));
        // Asking for more than the fuel allows makes only what it allows.
        host.Craft(HostSim.HostId, smelt, 15);
        Assert.Equal(5, inv.Count(ItemId.FeroIngot));
        Assert.False(world.Edits.KilnAt(k.Q, k.R, k.Level).Fueled);
        // The switch chooses which is lit next.
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.AddCharcoal);
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.AddIncendium);
        host.UseKiln(HostSim.HostId, k.Q, k.R, k.Level, KilnAction.ToggleFuel);
        host.Craft(HostSim.HostId, smelt);
        Assert.Equal(new KilnFuel(1, 0, 9, true), world.Edits.KilnAt(k.Q, k.R, k.Level));
    }

    [Fact]
    public void AKilnsFuelIsSavedAndSentToJoiners()
    {
        var (host, world, inv, k) = AtAKiln();
        host.ApplyEdit(new EditOp(EditKind.KilnFuel, k.Q, k.R, Peer: new KilnFuel(4, 2, 7, true).Pack(), Level: k.Level));
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(new KilnFuel(4, 2, 7, true), copy.Edits.KilnAt(k.Q, k.R, k.Level));
        // Taken down, it forgets its fuel.
        host.ApplyEdit(new EditOp(EditKind.RemoveBlock, k.Q, k.R, Level: k.Level));
        Assert.Equal(default, world.Edits.KilnAt(k.Q, k.R, k.Level));
    }

    [Fact]
    public void StoneFloorIsStoneAndOnlyAPickaxeTakesItUp()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.StoneFloor, 2); inv.Add(ItemId.OakFloor, 1); inv.Add(ItemId.DriftersHatchet, 1); inv.Add(ItemId.SimplePickaxe, 1);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 0, edits, ItemId.StoneFloor).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, 1, edits, ItemId.OakFloor).Outcome);
        Assert.Equal(0b11, world.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(0b01, world.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Stone));
        Assert.NotNull(ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.DriftersHatchet, q + 1, r, top, 0));
        Assert.Null(ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.SimplePickaxe, q + 1, r, top, 0));
        Assert.Null(ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.DriftersHatchet, q + 1, r, top, 1));
        Assert.NotNull(ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.SimplePickaxe, q + 1, r, top, 1));
        // Which pieces are stone goes to joiners and into saves.
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(0b11, copy.Edits.BoardsAt(q + 1, r, top));
        Assert.Equal(0b01, copy.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Stone));
    }

    [Fact]
    public void StonePiecesGoDownLikeTheirOakOnes()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.StoneStairs, 1); inv.Add(ItemId.StoneKiln, 1); inv.Add(ItemId.MasonrySlab, 1);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 4, new[] { s }, edits, ItemId.StoneStairs).Outcome);
        Assert.Equal(BlockKind.StoneStairs4, world.Edits.BlockAt(q + 1, r, top));
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q - 1, r, top, 5, new[] { s }, edits, ItemId.StoneKiln).Outcome);
        Assert.Equal(BlockKind.StoneKiln, world.Edits.BlockAt(q - 1, r, top));   // one way round only
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q, r + 1, top, 4, new[] { s }, edits, ItemId.MasonrySlab).Outcome);
        Assert.Equal(BlockKind.MasonrySlab0, world.Edits.BlockAt(q, r + 1, top));   // turn 4 wraps round its four ways (0.3)
        Assert.Equal(CraftStation.Kiln, BlockKind.StoneKiln.StationOf());
        Assert.Equal(CraftStation.MasonrySlab, BlockKind.MasonrySlab2.StationOf());
        Assert.Equal(ItemId.StoneWall, ItemUse.WallItem(WallKind.StoneWall));
        Assert.False(WallKind.StoneWall.LetsLightThrough());
    }

    [Fact]
    public void TheKilnAndFloorMessagesRoundTrip()
    {
        var k = new KilnMsg(-3, 9, 2, KilnAction.TakeIncendium);
        Assert.Equal(k, KilnMsg.Decode(k.Encode()[1..]));
        var f = new PlaceFloorMsg(1, 2, 3, 4, 5, 255, ItemId.StoneFloor);
        Assert.Equal(f, PlaceFloorMsg.Decode(f.Encode()[1..]));
    }
}
