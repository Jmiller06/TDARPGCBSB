using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Creator Canvas (Miller, 0.4.2): the flat canvas world, the builder's kit, and structures exported from it.</summary>
public class CanvasTests
{
    static HostSim NewCanvas()
    {
        var host = new HostSim(IslandWorld.CreateCanvas(), new DayNightClock { TimeOfDay = 0.5f });
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, int ticks)
    {
        for (int i = 0; i < ticks; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false); }
    }

    [Fact]
    public void TheCanvasIsFlatGrassAboutOneScreenAcrossWithNothingOnIt()
    {
        var w = IslandWorld.CreateCanvas();
        var (oq, or) = w.CanvasOrigin;
        var hexes = w.CanvasHexes();
        Assert.InRange(hexes.Count, 300, 700);
        foreach (var (q, r) in hexes)
        {
            Assert.Equal(0, w.NaturalHeight(q, r));
            Assert.Equal(TileKind.Grass, w.CellKind(q, r, -1));
            Assert.Equal(TileKind.Aetherroot, w.CellKind(q, r, -IslandWorld.CanvasDepth));
            Assert.Null(w.TreeAt(q, r));
            Assert.Null(w.NaturalFeature(q, r));
        }
        // Off its edges there is only sky.
        Assert.False(w.IsGround(oq + 20, or));
        Assert.False(w.IsGround(oq, or + 20));
        Assert.False(new IslandWorld(5).IsCanvas);
    }

    [Fact]
    public void TheBuilderHasNoBodyInTheWayAndHoldsEveryPlaceable()
    {
        var host = NewCanvas();
        var me = host.States[HostSim.HostId];
        Assert.True(me.Z > IslandWorld.MaxLevel);
        var inv = host.InventoryOf(HostSim.HostId)!;
        foreach (var item in ItemCatalog.All.Where(i => i.IsPlaceable)) Assert.True(inv.Count(item.Id) >= CanvasKit.Stock / 2, item.Name);
        Assert.True(inv.Has(ItemId.FeroAxe) && inv.Has(ItemId.FeroPickaxe) && inv.Has(ItemId.FeroShovel));
        Run(host, 60);
        Assert.Equal(me.X, host.States[HostSim.HostId].X);
        Assert.Equal(me.Z, host.States[HostSim.HostId].Z);   // nobody falls or walks
        Assert.Equal(0.5f, host.Clock.TimeOfDay, 3);
        Assert.Empty(host.World.Mobs.All);
    }

    [Fact]
    public void AnythingOnTheCanvasCanBeReachedAndTakingThingsLeavesNoDrops()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        // A corner of the canvas, far further off than a player's three hexes.
        var corner = w.CanvasHexes().OrderByDescending(h => Hex.Distance(h.Q, h.R, oq, or)).First();
        host.UseAt(HostSim.HostId, ItemId.OakLog, new Pick(corner.Q, corner.R, -1));
        Run(host, 30);
        Assert.Equal(BlockKind.OakLog, w.Edits.BlockAt(corner.Q, corner.R, 0));
        for (int i = 0; i < 20 && w.Edits.BlockAt(corner.Q, corner.R, 0) != BlockKind.None; i++)
        {
            host.UseAt(HostSim.HostId, ItemId.FeroAxe, new Pick(corner.Q, corner.R, 0));
            Run(host, 30);
        }
        Assert.Equal(BlockKind.None, w.Edits.BlockAt(corner.Q, corner.R, 0));
        Assert.Empty(w.Drops.All);
        Assert.InRange(host.InventoryOf(HostSim.HostId)!.Count(ItemId.OakLog), CanvasKit.Stock / 2, CanvasKit.Stock);
    }

    static Blueprint SmallHut(out HostSim host)
    {
        host = NewCanvas();
        var (oq, or) = host.World.CanvasOrigin;
        host.UseAt(HostSim.HostId, ItemId.OakLog, new Pick(oq, or, -1));
        Run(host, 30);
        host.UseAt(HostSim.HostId, ItemId.OakBeam, new Pick(oq, or, 0));
        Run(host, 30);
        host.PlaceWall(HostSim.HostId, oq + 1, or, 0, 5, 3);
        Run(host, 30);
        for (int i = 0; i < 20 && host.World.GroundAt(oq - 3, or, -1); i++)
        {
            host.UseAt(HostSim.HostId, ItemId.FeroShovel, new Pick(oq - 3, or, -1));
            Run(host, 30);
        }
        Assert.False(host.World.GroundAt(oq - 3, or, -1));
        return Blueprint.Capture(host.World, "Hut");
    }

    [Fact]
    public void AStructureIsWhatWasBuiltMeasuredFromTheMiddleOfTheCanvas()
    {
        var bp = SmallHut(out _);
        Assert.Contains(bp.Edits, op => op.Kind == EditKind.PlaceBlock && op.Q == 0 && op.R == 0 && op.Level == 0 && (BlockKind)op.Data == BlockKind.OakLog);
        Assert.Contains(bp.Edits, op => op.Kind == EditKind.PlaceBlock && op.Q == 0 && op.R == 0 && op.Level == 1 && (BlockKind)op.Data == BlockKind.OakBeam);
        Assert.Equal(3, bp.Edits.Count(op => op.Kind == EditKind.PlaceWall));
        var mats = bp.Materials().ToDictionary(m => m.Item, m => m.Count);
        Assert.Equal(1, mats[ItemId.OakLog]);
        Assert.Equal(1, mats[ItemId.OakBeam]);
        Assert.Equal(3, mats[ItemId.OakWall]);
    }

    [Fact]
    public void AStructureFileReadsBackTheSame()
    {
        var bp = SmallHut(out _);
        string json = bp.ToJson();
        Assert.Contains("\"OakWall\": 3", json);
        var back = Blueprint.FromJson(json)!;
        Assert.Equal("Hut", back.Name);
        Assert.Equal(bp.Edits, back.Edits);
        Assert.Null(Blueprint.FromJson("{ \"format\": \"something else\" }"));
        Assert.Null(Blueprint.FromJson("not json"));
    }

    [Fact]
    public void AStructureLaidIntoAWorldOrBackOntoACanvasStandsTheSame()
    {
        var bp = SmallHut(out var made);
        // Onto a fresh canvas: the same world as the one it was built on.
        var again = IslandWorld.CreateCanvas();
        var (oq, or) = again.CanvasOrigin;
        bp.ApplyTo(again, oq, or);
        Assert.Equal(made.World.Edits.ToOps().OrderBy(o => o.ToString()), again.Edits.ToOps().OrderBy(o => o.ToString()));
        // Into a world, two levels up and somewhere else: every piece moved by the same amount.
        var world = new IslandWorld(42);
        var placed = bp.ApplyTo(world, 10, -4, 2);
        Assert.Equal(bp.Edits.Count, placed.Count);
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(10, -4, 2));
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(10, -4, 3));
        Assert.Equal(3, world.Edits.WallCount);
    }

    [Fact]
    public void SlashStructureBuildsAnExportedStructureInFrontOfYou()
    {
        var bp = SmallHut(out _);
        var host = new HostSim(new IslandWorld(42), new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        host.StructureByName = name => name == "hut" ? bp : null;
        host.Say(HostSim.HostId, "/structure nope", out var missing);
        Assert.Contains("No structure", missing);
        host.Say(HostSim.HostId, "/structure hut", out var reply);
        Assert.Contains("Built Hut", reply);
        Assert.Equal(3, host.World.Edits.WallCount);
    }

    [Fact]
    public void AetheriteGoesDownLikeAnyGroundBlockAndNothingBreaksIt()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        Assert.Equal(ItemId.Aetherite, ItemCatalog.ItemFor(TileKind.Aetherite));
        Assert.True(ItemCatalog.Get(ItemId.Aetherite).IsPlaceable);
        Assert.True(host.InventoryOf(HostSim.HostId)!.Has(ItemId.Aetherite));   // in the canvas kit
        host.UseAt(HostSim.HostId, ItemId.Aetherite, new Pick(oq, or, -1));
        Run(host, 30);
        Assert.Equal(TileKind.Aetherite, w.CellKind(oq, or, 0));
        foreach (var tool in new[] { ItemId.FeroPickaxe, ItemId.FeroShovel, ItemId.FeroAxe, ItemId.SimplePickaxe })
        {
            Assert.False(ItemUse.CanDig(w, tool, oq, or, 0));
            for (int i = 0; i < 10; i++) { host.UseAt(HostSim.HostId, tool, new Pick(oq, or, 0)); Run(host, 30); }
            Assert.Equal(TileKind.Aetherite, w.CellKind(oq, or, 0));
        }
        // And it is nowhere in a generated world.
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        for (int q = sq - 40; q <= sq + 40; q++)
            for (int r = sr - 40; r <= sr + 40; r++)
                for (int level = world.GroundBottom(q, r); level < world.NaturalHeight(q, r); level++)
                    Assert.NotEqual(TileKind.Aetherite, world.GeneratedCell(q, r, level));
    }

    [Fact]
    public void AetheritePillarsStandLikeAnyPillarAndToolsOnlyMakeThemShimmer()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        var shimmers = new List<EditOp>();
        host.EditsApplied += ops => shimmers.AddRange(ops.Where(o => o.Kind == EditKind.Shimmer));
        Assert.True(host.InventoryOf(HostSim.HostId)!.Has(ItemId.AetheritePillar));   // in the canvas kit
        host.UseAt(HostSim.HostId, ItemId.AetheritePillar, new Pick(oq, or, -1));
        Run(host, 30);
        Assert.Equal(BlockKind.AetheritePillar, w.Edits.BlockAt(oq, or, 0));
        Assert.True(BlockKind.AetheritePillar.IsSolid());
        Assert.Null(BuildMaterial.TakenBy(ToolKind.None));   // no tool is paired with Aetherite
        foreach (var tool in new[] { ItemId.FeroPickaxe, ItemId.FeroShovel, ItemId.FeroAxe, ItemId.FeroHoe })
        {
            int before = shimmers.Count;
            host.UseAt(HostSim.HostId, tool, new Pick(oq, or, 0));
            Run(host, 30);
            Assert.Equal(BlockKind.AetheritePillar, w.Edits.BlockAt(oq, or, 0));
            var shim = Assert.Single(shimmers.Skip(before));
            Assert.Equal((oq, or, 0, (byte)tool), (shim.Q, shim.R, shim.Level, shim.Data));
        }
        // Breakable things never shimmer: a pickaxe on grass does nothing at all.
        int had = shimmers.Count;
        var (gq, gr) = (oq + 3, or);
        host.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(gq, gr, -1));
        Run(host, 30);
        Assert.Equal(had, shimmers.Count);
    }

    [Fact]
    public void OathstoneIdsStayPut()
    {
        // Saved and sent: only append.
        Assert.Equal(new[] { 113, 119, 125, 131, 136 }, new[] { (int)ItemId.OathPolishedBlock, (int)ItemId.OathBrickBlock, (int)ItemId.OathHexBlock, (int)ItemId.OathCobbleBlock, (int)ItemId.OathCobbleStairs });
        Assert.Equal(new[] { 154, 165, 176, 187, 197 }, new[] { (int)BlockKind.OathPolishedBlock, (int)BlockKind.OathBrickBlock, (int)BlockKind.OathHexBlock, (int)BlockKind.OathCobbleBlock, (int)BlockKind.OathCobbleStairs7 });
        Assert.Equal(new[] { 9, 12 }, new[] { (int)WallKind.OathPolishedWall, (int)WallKind.OathCobbleWall });
        Assert.Equal(new[] { 1, 2, 3, 4 }, BuildMaterial.Oathstones.Select(m => m.Oath).ToArray());
    }

    [Fact]
    public void EveryOathstoneFinishHasItsSixPiecesInTheKitAndNothingBreaksThem()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        var inv = host.InventoryOf(HostSim.HostId)!;
        var shimmers = new List<EditOp>();
        host.EditsApplied += ops => shimmers.AddRange(ops.Where(o => o.Kind == EditKind.Shimmer));
        for (int v = 0; v < 4; v++)
        {
            var made = BuildMaterial.Oathstones[v];
            ItemId Id(int piece) => (ItemId)((int)ItemId.OathPolishedBlock + v * 6 + piece);
            for (int piece = 0; piece < 6; piece++)
            {
                Assert.True(inv.Has(Id(piece)), $"{Id(piece)} in the canvas kit");
                Assert.Contains("Oathstone", ItemCatalog.Get(Id(piece)).Name);
                Assert.DoesNotContain(RecipeCatalog.All, r => r.Output.Id == Id(piece));
            }
            Assert.True(made.Unbreakable);
            Assert.Same(made, BuildMaterial.OfFloor(Id(3)));
            Assert.Same(made, BuildMaterial.OfFloor(Id(4)));
            var wall = (WallKind)((int)WallKind.OathPolishedWall + v);
            Assert.Same(made, wall.Material());
            Assert.Equal(Id(1), ItemUse.WallItem(wall));
            Assert.Same(made, BlockCatalog.OathstoneBlocks[v].Material);
            Assert.Equal(Id(0), ItemCatalog.ItemFor(BlockCatalog.OathstoneBlocks[v].Kind));
            Assert.Equal(Id(2), ItemCatalog.ItemFor(BlockCatalog.OathstonePlatforms[v].Low));
            Assert.Equal(Id(5), ItemCatalog.ItemFor(BlockCatalog.OathstoneStairs[v].Turned(7)));
            Assert.True(BlockCatalog.OathstoneBlocks[v].Kind.IsSolid() && BlockCatalog.OathstoneStairs[v].Kind.IsStairs() && BlockCatalog.OathstonePlatforms[v].Kind.IsPlatform());

            // A row for each finish: a block, a floor of each cut, a wall; then a pickaxe at them.
            int r = or - 4 + v * 2;
            host.UseAt(HostSim.HostId, Id(0), new Pick(oq - 3, r, -1));
            host.PlaceFloor(HostSim.HostId, oq - 1, r, 0, oq - 1, r, ItemUse.WholeTile, Id(3));
            host.PlaceFloor(HostSim.HostId, oq, r, 0, oq, r, ItemUse.WholeTile, Id(4));
            host.PlaceWall(HostSim.HostId, oq + 2, r, 0, 0, 1, wall);
            Run(host, 30);
            Assert.Equal(BlockCatalog.OathstoneBlocks[v].Kind, w.Edits.BlockAt(oq - 3, r, 0));
            Assert.Equal(WorldEdits.WholeFloor, w.Edits.BoardsOf(oq - 1, r, 0, made));
            Assert.Equal(WorldEdits.WholeFloor, w.Edits.BoardsOf(oq, r, 0, made));
            Assert.Equal(FloorShape.Triangle, w.Edits.ShapeAt(oq, r, 0));
            Assert.True(w.Edits.HasWall(oq + 2, r, 0, 0));
            Assert.Equal(wall, w.Edits.WallKindAt(oq + 2, r, 0, 0));
            Assert.Equal(0, w.Edits.BoardsTakenWith(oq, r, 0, ToolKind.Pickaxe));
            int before = shimmers.Count;
            host.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(oq - 3, r, 0));
            Run(host, 30);
            host.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(oq, r, -1));
            Run(host, 30);
            Assert.Equal(BlockCatalog.OathstoneBlocks[v].Kind, w.Edits.BlockAt(oq - 3, r, 0));
            Assert.Equal(WorldEdits.WholeFloor, w.Edits.BoardsOf(oq, r, 0, made));
            Assert.Equal(2, shimmers.Count - before);
        }
        // A full terrain block of each finish: ground like Aetherite, and a pickaxe only makes it shimmer.
        Assert.Equal(new[] { 14, 17, 137, 140 }, new[] { (int)TileKind.OathPolished, (int)TileKind.OathCobble, (int)ItemId.OathPolishedGround, (int)ItemId.OathCobbleGround });
        for (int v = 0; v < 4; v++)
        {
            var ground = (TileKind)((int)TileKind.OathPolished + v);
            var item = (ItemId)((int)ItemId.OathPolishedGround + v);
            Assert.True(inv.Has(item));
            Assert.Equal(item, ItemCatalog.ItemFor(ground));
            Assert.False(ground.IsRock() || ground.IsSoil());
            host.UseAt(HostSim.HostId, item, new Pick(oq + 4, or - 4 + v * 2, -1));
            Run(host, 30);
            Assert.Equal(ground, w.CellKind(oq + 4, or - 4 + v * 2, 0));
            int before = shimmers.Count;
            host.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(oq + 4, or - 4 + v * 2, 0));
            Run(host, 30);
            Assert.Equal(ground, w.CellKind(oq + 4, or - 4 + v * 2, 0));
            Assert.Equal(1, shimmers.Count - before);
        }
        // Saved and loaded, every piece is still of its own finish.
        var copy = new WorldEdits();
        foreach (var op in w.Edits.ToOps()) copy.Apply(op);
        for (int v = 0; v < 4; v++)
        {
            var made = BuildMaterial.Oathstones[v];
            int r = or - 4 + v * 2;
            Assert.Equal(WorldEdits.WholeFloor, copy.BoardsOf(oq - 1, r, 0, made));
            Assert.Equal(WorldEdits.WholeFloor, copy.BoardsOf(oq, r, 0, made));
            Assert.Equal(FloorShape.Triangle, copy.ShapeAt(oq, r, 0));
            Assert.Equal(0, copy.BoardsOf(oq, r, 0, BuildMaterial.Oak));
            Assert.Equal((WallKind)((int)WallKind.OathPolishedWall + v), copy.WallKindAt(oq + 2, r, 0, 0));
            Assert.Equal(BlockCatalog.OathstoneBlocks[v].Kind, copy.BlockAt(oq - 3, r, 0));
        }
    }

    [Fact]
    public void CosmiumPlatformsAndFloorsGoDownAndNothingTakesThemUp()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        var shimmers = new List<EditOp>();
        host.EditsApplied += ops => shimmers.AddRange(ops.Where(o => o.Kind == EditKind.Shimmer));
        var inv = host.InventoryOf(HostSim.HostId)!;
        Assert.True(inv.Has(ItemId.CosmiumPlatform) && inv.Has(ItemId.CosmiumFloor));   // in the canvas kit
        Assert.Same(BuildMaterial.Cosmium, BuildMaterial.OfFloor(ItemId.CosmiumFloor));
        Assert.Null(BuildMaterial.TakenBy(ToolKind.None));

        // Floor slices: a whole tile of them on the grass, then a pickaxe and a hatchet at them.
        host.PlaceFloor(HostSim.HostId, oq, or, 0, oq, or, ItemUse.WholeTile, ItemId.CosmiumFloor);
        Run(host, 30);
        Assert.Equal(WorldEdits.WholeFloor, w.Edits.BoardsOf(oq, or, 0, BuildMaterial.Cosmium));
        Assert.Same(BuildMaterial.Cosmium, w.Edits.BoardMaterial(oq, or, 0, 3));
        Assert.Equal(0, w.Edits.BoardsTakenWith(oq, or, 0, ToolKind.Pickaxe));
        Assert.Equal("Nothing can break it.", ItemUse.TakeFloorPieceProblem(w, host.States[HostSim.HostId], inv, ItemId.FeroAxe, oq, or, 0, 3));
        foreach (var tool in new[] { ItemId.FeroPickaxe, ItemId.FeroAxe })
        {
            int before = shimmers.Count;
            host.UseAt(HostSim.HostId, tool, new Pick(oq, or, -1));
            Run(host, 30);
            Assert.Equal(WorldEdits.WholeFloor, w.Edits.BoardsOf(oq, or, 0, BuildMaterial.Cosmium));
            Assert.Single(shimmers.Skip(before));
        }
        // Saved and loaded, the slices are still Cosmium.
        var copy = new WorldEdits();
        foreach (var op in w.Edits.ToOps()) copy.Apply(op);
        Assert.Equal(WorldEdits.WholeFloor, copy.BoardsOf(oq, or, 0, BuildMaterial.Cosmium));
        Assert.Equal(0, copy.BoardsOf(oq, or, 0, BuildMaterial.Stone) | copy.BoardsOf(oq, or, 0, BuildMaterial.Marble));

        // A platform: placed on the grass a few tiles off, and struck.
        var (pq, pr) = (oq + 3, or);
        host.UseAt(HostSim.HostId, ItemId.CosmiumPlatform, new Pick(pq, pr, -1));
        Run(host, 30);
        var where = w.Edits.PlatformAt(pq, pr, 0) != BlockKind.None ? 0 : 1;
        Assert.Equal(BuildMaterial.Cosmium, w.Edits.PlatformAt(pq, pr, where).Material());
        int had = shimmers.Count;
        host.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(pq, pr, where, Pick.Floor));
        Run(host, 30);
        Assert.Equal(BuildMaterial.Cosmium, w.Edits.PlatformAt(pq, pr, where).Material());
        Assert.Equal(had + 1, shimmers.Count);
    }

    [Fact]
    public void TheAetheriumBrazierFacesEightWaysAndNothingBreaksIt()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        var shimmers = new List<EditOp>();
        host.EditsApplied += ops => shimmers.AddRange(ops.Where(o => o.Kind == EditKind.Shimmer));
        Assert.Equal(8, BlockKind.AetheriumBrazier0.FurnitureTurns());
        Assert.False(BlockKind.AetheriumBrazier0.IsCot());
        Assert.Equal(CraftStation.None, BlockKind.AetheriumBrazier0.StationOf());
        Assert.Equal(BlockLight.Lamp, BlockCatalog.Get(BlockKind.AetheriumBrazier3).Light);
        for (int turn = 0; turn < 8; turn++)
        {
            int q = oq - 4 + turn, r = or;
            host.PlaceStairs(HostSim.HostId, q, r, 0, turn, ItemId.AetheriumBrazier);
            Run(host, 30);
            Assert.Equal(turn, w.Edits.BlockAt(q, r, 0).FurnitureAxis());
        }
        foreach (var tool in new[] { ItemId.FeroPickaxe, ItemId.FeroAxe })
        {
            int before = shimmers.Count;
            host.UseAt(HostSim.HostId, tool, new Pick(oq, or, 0));
            Run(host, 30);
            Assert.Equal(BlockKind.AetheriumBrazier4, w.Edits.BlockAt(oq, or, 0));
            Assert.Single(shimmers.Skip(before));
        }
    }

    [Fact]
    public void TheAetherCrystalIsACoreBlockWideAndNothingBreaksIt()
    {
        var crystal = BlockCatalog.AetherCrystal;
        Assert.Same(crystal, BlockCatalog.Find(BlockKind.AetherCrystal));
        Assert.Equal(ItemId.AetherCrystal, ItemCatalog.ItemFor(BlockKind.AetherCrystal));
        Assert.True(crystal.Material.Unbreakable);
        Assert.Equal(IslandWorld.BlockRadius, crystal.HalfLength);
        Assert.Equal(BlockLight.Lamp, crystal.Light);
        Assert.Equal(0, BlockKind.AetherCrystal.FurnitureAxis());
        Assert.False(BlockKind.AetherCrystal.IsCot());
    }

    [Fact]
    public void DeleteOnTheCanvasTakesAwayWhateverIsPickedEvenWhatNothingBreaks()
    {
        var host = NewCanvas();
        var w = host.World;
        var (oq, or) = w.CanvasOrigin;
        host.UseAt(HostSim.HostId, ItemId.AetheritePillar, new Pick(oq, or, -1));
        Run(host, 30);
        Assert.Equal(BlockKind.AetheritePillar, w.Edits.BlockAt(oq, or, 0));
        Assert.True(host.CanvasErase(HostSim.HostId, new Pick(oq, or, 0)));
        Run(host, 2);
        Assert.Equal(BlockKind.None, w.Edits.BlockAt(oq, or, 0));
        Assert.Empty(w.Drops.All);
        // Cosmium floor slices on the grass, then the grass itself.
        host.PlaceFloor(HostSim.HostId, oq, or, 0, oq, or, ItemUse.WholeTile, ItemId.CosmiumFloor);
        Run(host, 30);
        Assert.True(host.CanvasErase(HostSim.HostId, new Pick(oq, or, -1)));
        Assert.Equal(0, w.Edits.BoardsAt(oq, or, 0));
        Assert.True(host.CanvasErase(HostSim.HostId, new Pick(oq, or, -1)));
        Assert.False(w.GroundAt(oq, or, -1));
        // Aetherite ground too.
        host.UseAt(HostSim.HostId, ItemId.Aetherite, new Pick(oq + 2, or, -1));
        Run(host, 30);
        Assert.Equal(TileKind.Aetherite, w.CellKind(oq + 2, or, 0));
        Assert.True(host.CanvasErase(HostSim.HostId, new Pick(oq + 2, or, 0)));
        Assert.False(w.GroundAt(oq + 2, or, 0));
        // Never in a world.
        var world = new HostSim(new IslandWorld(42), new DayNightClock());
        world.AddPlayer(HostSim.HostId);
        var (sq, sr) = world.World.SpawnTile;
        Assert.False(world.CanvasErase(HostSim.HostId, new Pick(sq, sr, world.World.NaturalHeight(sq, sr) - 1)));
    }

    /// <summary>Miller, 0.5.1: in the builders a middle click copies the block selected to the hotbar. The item that builds what is picked.</summary>
    [Fact]
    public void WhatIsPickedOnTheCanvasNamesTheItemThatBuildsIt()
    {
        var world = IslandWorld.CreateCanvas();
        var (q, r) = world.SpawnTile;
        int top = world.NaturalHeight(q, r);
        // The ground itself, and ground put there.
        Assert.Equal(ItemCatalog.ItemFor(world.CellKind(q, r, top - 1)), ItemUse.ItemOf(world, new Pick(q, r, top - 1)));
        world.Edits.Apply(new EditOp(EditKind.FillGround, q + 3, r, Data: (byte)TileKind.Basalt, Level: top));
        Assert.Equal(ItemId.BasaltBlock, ItemUse.ItemOf(world, new Pick(q + 3, r, top)));
        // A block.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.BasaltPillar, Level: top));
        Assert.Equal(ItemId.BasaltPillar, ItemUse.ItemOf(world, new Pick(q + 1, r, top)));
        // A wall section.
        var (hq, hr, hd) = WorldEdits.WallHome(q, r - 2, 0);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)WallKind.BasaltWall << 2), Level: top));
        Assert.Equal(ItemId.BasaltWall, ItemUse.ItemOf(world, new Pick(hq, hr, top, (sbyte)(Pick.WallSide + hd))));
        // A floor, by its make and its cut.
        world.Edits.Apply(new EditOp(EditKind.PlaceFloor, q - 2, r, Peer: WorldEdits.FloorPeer(BuildMaterial.Basalt, FloorShape.Triangle), Data: WorldEdits.WholeFloor, Level: top));
        var onFloor = new Pick(q - 2, r, top - 1);
        Assert.NotNull(ItemUse.FloorPicked(world, onFloor));
        Assert.Equal(BuildMaterial.Basalt.FloorOf(FloorShape.Triangle), ItemUse.ItemOf(world, onFloor));
        // Empty air names nothing.
        Assert.Equal(ItemId.None, ItemUse.ItemOf(world, new Pick(q, r, top + 6)));
    }
}
