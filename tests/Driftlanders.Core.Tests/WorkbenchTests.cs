using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Workbench (0.2.4): Furniture in three positions, and the crafting station recipes with fiber need.</summary>
public class WorkbenchTests
{
    [Fact]
    public void EightPlanksAndFourSticksMakeAWorkbenchAnywhere()
    {
        var recipe = RecipeCatalog.All.Single(x => x.Output.Id == ItemId.Workbench);
        Assert.Equal(new[] { new ItemStack(ItemId.OakPlanks, 8), new ItemStack(ItemId.Stick, 4) }, recipe.Inputs);
        Assert.Equal(CraftStation.None, recipe.Station);
        Assert.Equal(ItemCategory.Furniture, ItemCatalog.Get(ItemId.Workbench).Category);
        Assert.True(ItemCatalog.Get(ItemId.Workbench).Places.IsFurniture());
        Assert.Equal(new[] { 0, 1, 2, 3, 0, 1 }, Enumerable.Range(0, 6).Select(t => BlockKindExtensions.Furniture(BlockKind.Workbench0, t).FurnitureAxis()).ToArray());   // four ways since 0.3
        Assert.All(new[] { BlockKind.Workbench0, BlockKind.Workbench1, BlockKind.Workbench2 }, k => Assert.Equal(CraftStation.Workbench, k.StationOf()));
        Assert.Equal(CraftStation.None, BlockKind.SimpleCot1.StationOf());
    }

    [Fact]
    public void EveryRecipeWithFiberOrFeroIngotsNeedsAWorkbench()
    {
        // Fiber (0.2.4), and the Fero tools since they take ingots; stone is cut at a Masonry Slab and the kiln cooks.
        foreach (var r in RecipeCatalog.All)
            if (r.Station is not (CraftStation.MasonrySlab or CraftStation.Kiln) && r.Output.Id != ItemId.RopeLadder)   // (a Rope Ladder is made anywhere: Miller, 0.4.4)
                Assert.Equal(r.Uses(ItemId.Fiber) || r.Uses(ItemId.FeroIngot) ? CraftStation.Workbench : CraftStation.None, r.Station);
        Assert.Equal(CraftStation.Workbench, RecipeCatalog.Get(10)!.Station);   // shovel
        Assert.Equal(CraftStation.Workbench, RecipeCatalog.Get(11)!.Station);   // pickaxe
    }

    [Fact]
    public void TheHostOnlyMakesThemNearAWorkbench()
    {
        var world = new IslandWorld(7);
        var host = new HostSim(world, new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        var inv = host.InventoryOf(HostSim.HostId)!;
        inv.Add(ItemId.Stick, 2); inv.Add(ItemId.Rock, 10); inv.Add(ItemId.Fiber, 6);
        host.Craft(HostSim.HostId, 10);
        Assert.Equal(0, inv.Count(ItemId.SimpleShovel));
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        var s = host.States[HostSim.HostId];
        Assert.False(world.StationNear(CraftStation.Workbench, s.X, s.Y, s.Z));
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 2, r, Data: (byte)BlockKind.Workbench1, Level: top));
        Assert.True(world.StationNear(CraftStation.Workbench, s.X, s.Y, s.Z));
        host.Craft(HostSim.HostId, 10);
        Assert.Equal(1, inv.Count(ItemId.SimpleShovel));
        // Three hexes off is too far.
        host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q + 2, r, Level: top));
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 3, r, Data: (byte)BlockKind.Workbench1, Level: top));
        host.Craft(HostSim.HostId, 11);
        Assert.Equal(0, inv.Count(ItemId.SimplePickaxe));
    }

    [Fact]
    public void ItGoesDownTurnedAndYouCanStandOnIt()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.Workbench, 1);
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.Placed, ItemUse.PlaceStairs(world, s, inv, q + 1, r, top, 5, new[] { s }, edits, ItemId.Workbench).Outcome);
        Assert.Equal(BlockKind.Workbench1, world.Edits.BlockAt(q + 1, r, top));   // turn 5 wraps round four ways (0.3)
        var (bx, by) = Hex.Center(q + 1, r);
        Assert.Equal(top + IslandWorld.WorkbenchTop, PlayerSim.Footing(world, bx, by, top, SimConfig.WalkStepUp), 3);
    }
}
