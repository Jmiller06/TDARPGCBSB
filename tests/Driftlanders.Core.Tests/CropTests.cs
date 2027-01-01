using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Tilled soil holding up to seven plants, crops a swing leaves alone, and swings aimed at a creature (Miller, 0.3.3).</summary>
public class CropTests
{
    static HostSim NewHost()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0f));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, double seconds, float clockScale = 0f)
    {
        for (int i = 0; i < seconds / SimConfig.TickSeconds; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, clockScale); }
    }

    /// <summary>The tile next to spawn turned to tilled soil; returns it and the level plants stand at on it.</summary>
    static (int Q, int R, int Level) Tilled(HostSim host, int dq = 1, int dr = 0)
    {
        var (sq, sr) = host.World.SpawnTile;
        int q = sq + dq, r = sr + dr, lv = host.World.ColumnTop(q, r);
        if (host.World.Edits.BlockAt(q, r, lv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.TilledSoil, Level: lv - 1));
        return (q, r, lv);
    }

    static void Use(HostSim host, ItemId item, Pick pick) { host.Now += 2; host.UseAt(HostSim.HostId, item, pick); }

    [Fact]
    public void ACellOfTilledSoilTakesSevenSeedsAndGivesSevenRoots()
    {
        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.GrubRootSeeds, 9);
        var (q, r, lv) = Tilled(host);
        for (int i = 0; i < 9; i++)
            Use(host, ItemId.GrubRootSeeds, i % 2 == 0 ? new Pick(q, r, lv - 1) : new Pick(q, r, lv));   // on the soil, or on the sprouts
        Assert.Equal(2, inv.Count(ItemId.GrubRootSeeds));
        Assert.Equal(7, host.World.Edits.CropsAt(q, r, lv));
        // Ripe, it takes no more seeds; a tool pulls all seven.
        Run(host, SimConfig.DayLengthSeconds * 1.05 / 60, clockScale: 60f);
        Assert.Equal(BlockKind.GrubRoot, host.World.Edits.BlockAt(q, r, lv));
        Assert.False(ItemUse.CanPlantGrub(host.World, new Pick(q, r, lv - 1)));
        Use(host, ItemId.DriftersHatchet, new Pick(q, r, lv));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(7, host.World.Drops.All.Where(d => d.Item == ItemId.GrubRoot).Sum(d => d.Count));
        // And a cell planted afresh starts at one.
        Use(host, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Assert.Equal(1, host.World.Edits.CropsAt(q, r, lv));
    }

    [Fact]
    public void PulledSproutsGiveTheirSeedsBack()
    {
        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.GrubRootSeeds, 3);
        var (q, r, lv) = Tilled(host);
        for (int i = 0; i < 3; i++) Use(host, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Use(host, ItemId.DriftersHatchet, new Pick(q, r, lv));
        Assert.Equal(3, host.World.Drops.All.Where(d => d.Item == ItemId.GrubRootSeeds).Sum(d => d.Count));
    }

    [Fact]
    public void ASwingThroughTheAirHarvestsRipeRootsButPassesOverSprouts()
    {
        var host = NewHost();
        var s = host.States[1];
        var (q, r, lv) = Tilled(host);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubSprout, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.CropCount, q, r, Data: 5, Level: lv));
        var (cx, cy) = Hex.Center(q, r);
        float dx = cx - s.X, dy = cy - s.Y;
        var edits = new List<EditOp>();
        ItemUse.Slash(host.World, s, dx, dy, edits);
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(q, r, lv));   // still growing: left alone
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));   // ripe
        ItemUse.Slash(host.World, s, dx, dy, edits);
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(5, host.World.Drops.All.Where(d => d.Item == ItemId.GrubRoot).Sum(d => d.Count));
    }

    [Fact]
    public void ASporkRootsUpOneRootOfACellAtATime()
    {
        var host = NewHost();
        var (q, r, lv) = Tilled(host, 4, 0);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.CropCount, q, r, Data: 4, Level: lv));
        var (cx, cy) = Hex.Center(q, r);
        int id = host.World.Mobs.Add(MobKind.Spork, cx - 12f, cy, lv);
        host.World.Mobs.Change<Spork>(id, m => { m.Act = MobAct.Root; m.ActTime = 0.5f; });
        Run(host, 1.0);
        Assert.Equal(BlockKind.GrubRoot, host.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(3, host.World.Edits.CropsAt(q, r, lv));
        Assert.Equal(1, host.World.Drops.All.Where(d => d.Item == ItemId.GrubRoot).Sum(d => d.Count));
    }

    [Fact]
    public void ASwingAimedAtACreatureGoesAtItWhereverThePlayerFaces()
    {
        var host = NewHost();
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y - 14f, s.Z);   // behind, to the north
        host.World.Mobs.Face(id, 0, -1);   // looking away
        int before = host.World.Mobs.All.Single(m => m.Id == id).Health;
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false);   // swung south: it misses
        Assert.Equal(before, host.World.Mobs.All.Single(m => m.Id == id).Health);
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, 0, 1, tryUse: false, target: id);
        Assert.True(host.World.Mobs.All.Single(m => m.Id == id).Health < before);
    }

    [Fact]
    public void AHoeOnTilledSoilTurnsItBackToDirtAndWhatWasSownPopsOut()
    {
        var host = NewHost();
        var inv = host.InventoryOf(1)!;
        inv.Add(ItemId.GrubRootSeeds, 3);
        inv.Add(ItemId.StoneHoe);
        var (q, r, lv) = Tilled(host);
        for (int i = 0; i < 3; i++) Use(host, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Use(host, ItemId.StoneHoe, new Pick(q, r, lv));   // picked on the sprouts
        Assert.Equal(TileKind.Dirt, host.World.CellKind(q, r, lv - 1));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(3, host.World.Drops.All.Where(d => d.Item == ItemId.GrubRootSeeds).Sum(d => d.Count));
        // Bare tilled soil too, and the dirt tills again.
        Use(host, ItemId.StoneHoe, new Pick(q, r, lv - 1));
        Assert.Equal(TileKind.TilledSoil, host.World.CellKind(q, r, lv - 1));
        Use(host, ItemId.StoneHoe, new Pick(q, r, lv - 1));
        Assert.Equal(TileKind.Dirt, host.World.CellKind(q, r, lv - 1));
    }
}
