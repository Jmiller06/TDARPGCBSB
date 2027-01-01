using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>
/// Miller (0.3.3): resting Sporks leave roots alone, one that finds and eats a root goes into the mood, Spork Droppings
/// when the mood or the rest runs out, droppings growing into roots or planting themselves, and Fertilizer.
/// </summary>
public class SporkDroppingsTests
{
    static HostSim NewHost()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0f));   // night: no wild Sporks
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, double seconds, float clockScale = 0f)
    {
        for (int i = 0; i < seconds / SimConfig.TickSeconds; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, clockScale); }
    }

    static (int Q, int R, int Level) Ground(HostSim host, TileKind kind, int dq, int dr = 0)
    {
        var (sq, sr) = host.World.SpawnTile;
        int q = sq + dq, r = sr + dr, lv = host.World.ColumnTop(q, r);
        if (host.World.Edits.BlockAt(q, r, lv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)kind, Level: lv - 1));
        return (q, r, lv);
    }

    static Spork Get(HostSim host, int id) => host.World.Mobs.All.OfType<Spork>().Single(m => m.Id == id);

    static int SporkOn(HostSim host, int q, int r, int lv)
    {
        var (cx, cy) = Hex.Center(q, r);
        return host.World.Mobs.Add(MobKind.Spork, cx, cy, lv);
    }

    [Fact]
    public void TheIdsAndRecipesAreTheOnesAskedFor()
    {
        Assert.Equal(new[] { 69, 70 }, new[] { (int)ItemId.SporkDroppings, (int)ItemId.Fertilizer });
        Assert.Equal(88, (int)BlockKind.SporkDroppings);
        Assert.Equal(12, (int)TileKind.FertileTilledSoil);
        var inv = new Inventory();
        inv.Add(ItemId.SporkDroppings, 8);   // one for a seed, seven for Fertilizer (0.4.2; was ten)
        Assert.True(Crafting.Craft(inv, RecipeCatalog.Get(56)!));
        Assert.Equal(1, inv.Count(ItemId.GrubRootSeeds));
        Assert.True(Crafting.Craft(inv, RecipeCatalog.Get(57)!));
        Assert.Equal(1, inv.Count(ItemId.Fertilizer));
        Assert.Equal(0, inv.Count(ItemId.SporkDroppings));
    }

    [Fact]
    public void ARestingSporkLeavesARootInTheGround()
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.Dirt, 4);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));
        var (cx, cy) = Hex.Center(q, r);
        int id = host.World.Mobs.Add(MobKind.Spork, cx - 12f, cy, lv);
        host.World.Mobs.Change<Spork>(id, m => { m.BreedAt = 0.25; m.Act = MobAct.Root; m.ActTime = 0.5f; });
        Run(host, 1.0);
        Assert.Equal(BlockKind.GrubRoot, host.World.Edits.BlockAt(q, r, lv));
        Assert.Empty(host.World.Drops.All);
    }

    [Fact]
    public void ASporkThatFindsAndEatsARootItselfGoesIntoTheMood()
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.Dirt, 4);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));
        var (cx, cy) = Hex.Center(q, r);
        int id = host.World.Mobs.Add(MobKind.Spork, cx - 12f, cy, lv);
        host.World.Mobs.Change<Spork>(id, m => { m.Act = MobAct.Root; m.ActTime = 0.5f; });
        Run(host, 1.0 + Spork.EatSeconds + 0.5);
        Assert.True(Get(host, id).Love > 0f, "it should be in mating mode after eating the root");
    }

    [Fact]
    public void WhenTheMoodRunsOutItLeavesDroppingsThatGrowIntoARootInADay()
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.Dirt, 4);
        int id = SporkOn(host, q, r, lv);
        host.World.Mobs.Change<Spork>(id, m => { m.Love = 0.3f; m.Act = MobAct.Idle; m.ActTime = 5f; });
        Run(host, 0.5);
        var (dq, dr, dl) = Find(host, BlockKind.SporkDroppings);
        Assert.Equal(lv, dl);
        // Left alone, it is a Grub Root a day later.
        Run(host, SimConfig.DayLengthSeconds * 1.05 / 60, clockScale: 60f);
        Assert.Equal(BlockKind.GrubRoot, host.World.Edits.BlockAt(dq, dr, dl));
    }

    [Theory]
    [InlineData(ItemId.DriftersHatchet)]
    [InlineData(ItemId.SimpleShovel)]
    [InlineData(ItemId.SimplePickaxe)]
    public void AHatchetShovelOrPickaxeTakesDroppingsUp(ItemId tool)
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.Dirt, 1);
        Assert.True(ItemUse.LeaveDroppings(host.World, Hex.Center(q, r).X, Hex.Center(q, r).Y, lv, 0, new List<EditOp>()));
        Assert.Equal(BlockKind.SporkDroppings, host.World.Edits.BlockAt(q, r, lv));
        host.InventoryOf(1)!.Add(tool);
        host.Now += 2;
        host.UseAt(HostSim.HostId, tool, new Pick(q, r, lv));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
        Assert.DoesNotContain(host.World.Edits.GrubSprouts.Keys, k => k == (q, r, lv));
        Assert.Equal(1, host.World.Drops.All.Where(d => d.Item == ItemId.SporkDroppings).Sum(d => d.Count) + host.InventoryOf(1)!.Count(ItemId.SporkDroppings));
    }

    [Fact]
    public void DroppingsNeverGoWhereAFenceRunsAndOtherwiseDropAsAnItem()
    {
        var host = NewHost();
        var w = host.World;
        var (q, r, lv) = Ground(host, TileKind.Dirt, 4);
        var (cx, cy) = Hex.Center(q, r);
        // Fences from its hex to every neighbour (Miller, 0.4.2): not there, so the next open tile round it.
        for (int d = 0; d < 3; d++) host.ApplyEdit(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(d | (int)WallKind.OakFence << 2), Level: lv));
        Assert.True(ItemUse.LeaveDroppings(w, cx, cy, lv, 0, new List<EditOp>()));
        var (dq, dr, _) = Find(host, BlockKind.SporkDroppings);
        Assert.NotEqual((q, r), (dq, dr));
        Assert.False(w.Edits.WallTouches(dq, dr, lv));
        // Nowhere open within a step: it drops at the Spork's feet as an item.
        var host2 = NewHost();
        var (q2, r2, lv2) = Ground(host2, TileKind.Dirt, 4);
        for (int i = 0; i < 6; i++)
            host2.ApplyEdit(new EditOp(EditKind.PlaceBlock, q2 + Hex.Neighbors[i].Dq, r2 + Hex.Neighbors[i].Dr, Data: (byte)BlockKind.OakLog,
                Level: host2.World.ColumnTop(q2 + Hex.Neighbors[i].Dq, r2 + Hex.Neighbors[i].Dr)));
        host2.ApplyEdit(new EditOp(EditKind.PlaceBlock, q2, r2, Data: (byte)BlockKind.OakLog, Level: lv2));
        var (x2, y2) = Hex.Center(q2, r2);
        Assert.False(ItemUse.LeaveDroppings(host2.World, x2, y2, lv2, 0, new List<EditOp>()));
        var drop = Assert.Single(host2.World.Drops.All, d => d.Item == ItemId.SporkDroppings);
        Assert.Equal((q2, r2), Hex.FromPixel(drop.X, drop.Y));
    }

    [Fact]
    public void WhenTheRestAfterALitterIsOverItLeavesDroppings()
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.Dirt, 4);
        int id = SporkOn(host, q, r, lv);
        host.World.Mobs.Change<Spork>(id, m => { m.BreedAt = 0.3 / SimConfig.DayLengthSeconds; m.Act = MobAct.Idle; m.ActTime = 5f; });
        Run(host, 0.1);
        Assert.Throws<System.InvalidOperationException>(() => Find(host, BlockKind.SporkDroppings));
        host.Clock.TotalDays = 1.0 / SimConfig.DayLengthSeconds;   // the rest is over
        Run(host, 0.1);
        Find(host, BlockKind.SporkDroppings);
    }

    [Fact]
    public void DroppingsOverTilledSoilPlantThemselvesInTheNextFreePlot()
    {
        var host = NewHost();
        var (q, r, lv) = Ground(host, TileKind.TilledSoil, 4);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubSprout, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.CropCount, q, r, Data: 3, Level: lv));
        var (cx, cy) = Hex.Center(q, r);
        Assert.True(ItemUse.LeaveDroppings(host.World, cx, cy, lv, 0, new List<EditOp>()));
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(4, host.World.Edits.CropsAt(q, r, lv));
        // Full up: it goes next door instead.
        host.ApplyEdit(new EditOp(EditKind.CropCount, q, r, Data: 7, Level: lv));
        Assert.True(ItemUse.LeaveDroppings(host.World, cx, cy, lv, 0, new List<EditOp>()));
        Assert.Equal(7, host.World.Edits.CropsAt(q, r, lv));
    }

    [Fact]
    public void FertilizerMakesTilledSoilFertileWhereRootsGrowHalfAgainAsFast()
    {
        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.Fertilizer, 2);
        inv.Add(ItemId.GrubRootSeeds, 1);
        var (dq, dr, dlv) = Ground(host, TileKind.Dirt, 1);
        host.Now += 2; host.UseAt(HostSim.HostId, ItemId.Fertilizer, new Pick(dq, dr, dlv - 1));
        Assert.Equal(TileKind.Dirt, host.World.CellKind(dq, dr, dlv - 1));   // not on plain dirt
        var (q, r, lv) = Ground(host, TileKind.TilledSoil, 1, 1);
        host.Now += 2; host.UseAt(HostSim.HostId, ItemId.Fertilizer, new Pick(q, r, lv - 1));
        Assert.Equal(TileKind.FertileTilledSoil, host.World.CellKind(q, r, lv - 1));
        Assert.Equal(1, inv.Count(ItemId.Fertilizer));
        host.Now += 2; host.UseAt(HostSim.HostId, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(q, r, lv));
        double due = host.World.Edits.GrubSprouts[(q, r, lv)];
        Assert.Equal(host.Clock.TotalDays + SimConfig.GrubGrowDays / 1.5, due, 6);
        // A hoe still works it back to dirt; dug, it is a dirt block.
        Assert.Equal(ItemId.DirtBlock, ItemCatalog.ItemFor(TileKind.FertileTilledSoil));
        Assert.True(ItemUse.CanTill(host.World, new Pick(q, r, lv - 1)));
    }

    static (int Q, int R, int Level) Find(HostSim host, BlockKind kind)
    {
        var (sq, sr) = host.World.SpawnTile;
        for (int q = sq - 8; q <= sq + 8; q++)
            for (int r = sr - 8; r <= sr + 8; r++)
                for (int lv = -4; lv < 20; lv++)
                    if (host.World.Edits.BlockAt(q, r, lv) == kind) return (q, r, lv);
        throw new System.InvalidOperationException("none");
    }
}
