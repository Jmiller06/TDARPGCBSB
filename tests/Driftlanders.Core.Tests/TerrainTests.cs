using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class TerrainTests
{
    static IEnumerable<(int Q, int R)> StartIslandHexes(IslandWorld world)
    {
        var (sq, sr) = world.SpawnTile;
        for (int r = sr - 30; r <= sr + 30; r++)
            for (int q = sq - 30; q <= sq + 30; q++)
                if (world.IsGround(q, r)) yield return (q, r);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(42)]
    [InlineData(98765)]
    public void EveryColumnIsSoilOverStoneOverAetherroot(int seed)
    {
        var world = new IslandWorld(seed);
        var depths = new HashSet<int>();
        int stone = 0, fero = 0, incendium = 0;
        foreach (var (q, r) in StartIslandHexes(world))
        {
            int top = world.NaturalHeight(q, r), bottom = world.GroundBottom(q, r);
            depths.Add(bottom);
            Assert.InRange(-bottom, IslandWorld.MinDepth, IslandWorld.MaxDepth);
            Assert.Equal(TileKind.Aetherroot, world.CellKind(q, r, bottom));
            Assert.Equal(TileKind.Sky, world.CellKind(q, r, bottom - 1));
            Assert.Equal(TileKind.Sky, world.CellKind(q, r, top));
            Assert.False(world.IsSolid(q, r, bottom - 1));

            // Going down: never soil again once you've hit rock, and Aetherroot only at the very bottom.
            bool rock = false;
            for (int level = top - 1; level > bottom; level--)
            {
                var kind = world.CellKind(q, r, level);
                Assert.NotEqual(TileKind.Aetherroot, kind);
                if (kind.IsRock()) rock = true;
                else Assert.False(rock, $"soil under rock at {q},{r},{level}");
                if (kind == TileKind.Stone) stone++;
                if (kind == TileKind.FeroOre) fero++;
                if (kind == TileKind.IncendiumOre) incendium++;
            }
        }
        Assert.True(depths.Count >= 4, "the underside should be uneven");
        Assert.True(stone > 200 && fero > 10 && incendium > 5, $"stone {stone}, fero {fero}, incendium {incendium}");
        Assert.True(fero > incendium);
    }

    static (IslandWorld World, PlayerState S, int Q, int R) OnDeepGrass()
    {
        var world = new IslandWorld(42);
        // Two hexes north of the spawn point, facing south: the hex in front is deep grass.
        var (q, r) = world.SpawnTile;
        r -= 2;
        var (x, y) = Hex.Center(q, r);
        Assert.True(world.GetTile(q, r + 1).IsGrass());
        Assert.True(world.GroundBottom(q, r + 1) <= -6);
        return (world, PlayerState.SpawnAt(x, y), q, r + 1);
    }

    static Inventory Kit(ItemId tool) { var inv = TestKit.Starter(); if (inv.Count(tool) == 0) inv.Add(tool); return inv; }

    static UseOutcome Hit(IslandWorld world, ItemId tool, PlayerState s, int q, int r) =>
        ItemUse.UseAt(world, tool, s, Kit(tool), new Pick(q, r, world.NaturalHeight(q, r) - 1), 0, 1, new[] { s }, new List<EditOp>()).Outcome;

    [Fact]
    public void ShovelDigsSoilPickaxeDigsStoneNothingDigsAetherroot()
    {
        var (world, s, q, r) = OnDeepGrass();
        int bottom = world.GroundBottom(q, r);
        var got = new List<ItemId>();
        s.Z = 0;

        for (int guard = 0; guard < 200 && world.NaturalHeight(q, r) - 1 > bottom; guard++)
        {
            int top = world.NaturalHeight(q, r);
            var kind = world.CellKind(q, r, top - 1);
            var right = kind.IsSoil() ? ItemId.SimpleShovel : kind == TileKind.FeroOre ? ItemId.FeroPickaxe : ItemId.SimplePickaxe;   // Fero ore: a Sky Ferium Pickaxe (0.5.1)
            var wrong = kind.IsSoil() ? ItemId.SimplePickaxe : ItemId.SimpleShovel;
            // Stand level with it so it stays in reach: our own hex is dug down alongside.
            var (pq, pr) = Hex.FromPixel(s.X, s.Y);
            int stand = System.Math.Max(top, world.GroundBottom(pq, pr) + 1);
            for (int l = world.NaturalHeight(pq, pr) - 1; l >= stand; l--) world.Edits.Apply(new EditOp(EditKind.DigGround, pq, pr, Level: l));
            s.Z = stand;
            Assert.False(ItemUse.WouldActAt(world, wrong, s, new Pick(q, r, top - 1), new[] { s }));
            Assert.Equal(UseOutcome.Nothing, Hit(world, wrong, s, q, r));
            Assert.Equal(UseOutcome.Nothing, Hit(world, ItemId.DriftersHatchet, s, q, r));

            int hits = ItemUse.HitsToDig(kind);
            for (int i = 1; i < hits; i++) Assert.Equal(UseOutcome.DugHit, Hit(world, right, s, q, r));
            Assert.Equal(top, world.NaturalHeight(q, r));
            Assert.Equal(UseOutcome.Dug, Hit(world, right, s, q, r));
            Assert.Equal(top - 1, world.NaturalHeight(q, r));

            // It drops as its block; ore adds 1 to 3 chunks.
            var drops = world.Drops.All.Select(d => d.Item).ToList();
            world.Drops.Decode(new Drops().Encode());
            Assert.Contains(ItemCatalog.ItemFor(kind), drops);
            if (ItemCatalog.OreIn(kind) is var ore && ore != ItemId.None) Assert.InRange(drops.Count(d => d == ore), 1, 3);
            else Assert.Single(drops);
            got.AddRange(drops);
        }

        // Down to the Aetherroot, which nothing breaks: since 0.4.2 a tool striking it only makes it shimmer.
        Assert.Equal(TileKind.Aetherroot, world.GetTile(q, r));
        int depth = world.NaturalHeight(q, r);
        foreach (var tool in new[] { ItemId.SimpleShovel, ItemId.SimplePickaxe, ItemId.DriftersHatchet })   // (the starter kit has no Fero tools)
            Assert.Equal(UseOutcome.Shimmered, Hit(world, tool, s, q, r));
        Assert.Equal(depth, world.NaturalHeight(q, r));
        Assert.Equal(ItemId.GrassBlock, got[0]);
        Assert.Contains(ItemId.DirtBlock, got);
        Assert.Contains(ItemId.StoneBlock, got);
    }

    [Fact]
    public void DugBlocksGoBackOnTheGroundAndSurviveASave()
    {
        var (world, s, q, r) = OnDeepGrass();
        for (int i = 0; i < SimConfig.SoilHits; i++) Hit(world, ItemId.SimpleShovel, s, q, r);
        Assert.Equal(-1, world.NaturalHeight(q, r));
        Assert.Equal(TileKind.Dirt, world.GetTile(q, r));

        var inv = TestKit.Starter();
        inv.Add(ItemId.StoneBlock, 2);
        var edits = new List<EditOp>();
        var players = new[] { s };
        // Onto the bottom of the hole, then one more on top of that.
        Assert.Equal(UseOutcome.Filled, ItemUse.UseAt(world, ItemId.StoneBlock, s, inv, new Pick(q, r, -2), 0, 1, players, edits).Outcome);
        Assert.Equal(UseOutcome.Filled, ItemUse.UseAt(world, ItemId.StoneBlock, s, inv, new Pick(q, r, -1), 0, 1, players, edits).Outcome);
        Assert.Equal(1, world.NaturalHeight(q, r));
        Assert.Equal(TileKind.Stone, world.CellKind(q, r, 0));
        Assert.Equal(TileKind.Stone, world.CellKind(q, r, -1));
        Assert.Equal(TileKind.Dirt, world.CellKind(q, r, -2));
        Assert.Equal(0, inv.Count(ItemId.StoneBlock));

        // Not in mid-air, not on open sky, not where someone stands.
        inv.Add(ItemId.DirtBlock, 3);
        Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, ItemId.DirtBlock, s, inv, new Pick(q, r, 3), 0, 1, players, edits).Outcome);
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, ItemId.DirtBlock, s, inv, new Pick(pq, pr, -1), 0, 1, players, edits).Outcome);

        var back = WorldSave.Decode(WorldSave.Capture(world, new DayNightClock()).Encode())!.Restore(new DayNightClock());
        Assert.Equal(1, back.NaturalHeight(q, r));
        for (int level = -3; level <= 1; level++) Assert.Equal(world.CellKind(q, r, level), back.CellKind(q, r, level));
    }

    [Fact]
    public void YouWalkUpGroundOneHigherAndOutOfAOneDeepHole()
    {
        var (world, s, q, r) = OnDeepGrass();
        var (_, y0) = Hex.Center(q, r);
        // Raise the hex to the south by one, and the one beyond by three.
        world.Edits.Apply(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: 0));
        for (int i = 0; i < 3; i++) world.Edits.Apply(new EditOp(EditKind.FillGround, q, r + 1, Data: (byte)TileKind.Dirt, Level: i));
        for (int i = 0; i < 90; i++) PlayerSim.Step(ref s, new InputFrame(i, 0, 1), world);
        Assert.Equal(1f, s.Z);
        Assert.Equal((q, r), Hex.FromPixel(s.X, s.Y));

        // Dig the hex we came from one down, drop in, and walk back out.
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r - 1, Level: -1));
        for (int i = 0; i < 60 && Hex.FromPixel(s.X, s.Y) != (q, r - 1); i++) PlayerSim.Step(ref s, new InputFrame(100 + i, 0, -1), world);
        for (int i = 0; i < 20; i++) PlayerSim.Step(ref s, new InputFrame(180 + i, 0, 0), world);
        Assert.Equal((q, r - 1), Hex.FromPixel(s.X, s.Y));
        Assert.Equal(-1f, s.Z);
        for (int i = 0; i < 30; i++) PlayerSim.Step(ref s, new InputFrame(200 + i, 0, -1), world);
        Assert.Equal(0f, s.Z);
        Assert.True(s.Y < y0 - 30f);
    }

    [Fact]
    public void NewRecipesAndFeroTools()
    {
        ItemStack Out(ItemId input, ItemId output) => RecipeCatalog.UsedIn(input).Single(x => x.Output.Id == output).Output;
        Assert.Equal(4, Out(ItemId.OakBeam, ItemId.OakPlanks).Count);
        Assert.Equal(6, Out(ItemId.Stick, ItemId.Torch).Count);
        Assert.Equal(6, Out(ItemId.Incendium, ItemId.Torch).Count);

        foreach (var (simple, fero) in new[] { (ItemId.SimpleAxe, ItemId.FeroAxe), (ItemId.SimpleShovel, ItemId.FeroShovel), (ItemId.SimplePickaxe, ItemId.FeroPickaxe) })
        {
            var recipe = RecipeCatalog.UsedIn(simple).Single();
            Assert.Equal(fero, recipe.Output.Id);
            Assert.Contains(new ItemStack(ItemId.FeroIngot, 5), recipe.Inputs);   // ingots since 0.2.4
            Assert.Equal(CraftStation.Workbench, recipe.Station);
            Assert.Equal(ItemCatalog.ToolOf(simple), ItemCatalog.ToolOf(fero));
            Assert.Equal(1.2f, ItemCatalog.Get(fero).Speed / ItemCatalog.Get(simple).Speed, 3);

            var inv = TestKit.Starter();
            inv.Add(ItemId.FeroIngot, 4);
            Assert.False(Crafting.Craft(inv, recipe));
            inv.Add(ItemId.FeroIngot, 1);
            Assert.True(Crafting.Craft(inv, recipe));
            Assert.False(inv.Has(simple));
            Assert.True(inv.Has(fero));
            Assert.False(inv.Has(ItemId.FeroIngot));
        }
        foreach (var id in new[] { ItemId.OakPlanks, ItemId.Stick, ItemId.Incendium, ItemId.Fero })
            Assert.Equal(ItemCategory.Material, ItemCatalog.Get(id).Category);
    }

    [Theory]
    [InlineData(4, 3)]   // front left -> back left
    [InlineData(5, 2)]   // front middle -> back middle
    [InlineData(0, 1)]   // front right -> back right
    public void ShiftMirrorsAFrontFaceToTheBackFaceOnTheSameSide(int front, int back)
    {
        Assert.Equal(back, ItemUse.MirrorFace(new Pick(1, 2, 0, (sbyte)front)).Side);
        Assert.Equal(front, ItemUse.MirrorFace(new Pick(1, 2, 0, (sbyte)back)).Side);
        Assert.Equal(new Pick(1, 2, 0), ItemUse.MirrorFace(new Pick(1, 2, 0)));   // a top stays a top
    }

    [Fact]
    public void ATorchAimedAtAFrontFaceWithShiftHangsOnTheBackFace()
    {
        var (world, s, q, r) = OnDeepGrass();
        var inv = TestKit.Starter();
        inv.Add(ItemId.Torch, 1);
        var players = new[] { s };
        var edits = new List<EditOp>();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog));
        var aimed = ItemUse.MirrorFace(new Pick(q, r + 1, 0, (sbyte)Hex.South));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, aimed, 0, 1, players, edits).Outcome);
        Assert.True(world.Edits.Has(q, r + 1, 0, BlockKindExtensions.TorchOn(2)));   // the north face
    }

    [Fact]
    public void ATorchHangsOnTheSideOfABlockAndComesBackWithARightClick()
    {
        var (world, s, q, r) = OnDeepGrass();
        var inv = TestKit.Starter();
        inv.Add(ItemId.Torch, 2);
        var players = new[] { s };
        var edits = new List<EditOp>();
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog));
        // Against the log's north side: the torch is kept in the log's own cell, on that side (Miller, 2026-12-10), and the cell north stays empty.
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, new Pick(q, r + 1, 0, 2), 0, 1, players, edits).Outcome);
        Assert.True(world.Edits.Has(q, r + 1, 0, BlockKindExtensions.TorchOn(2)));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, 0));
        Assert.Equal(1, inv.Count(ItemId.Torch));
        // On top of it: an ordinary standing torch.
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, new Pick(q, r + 1, 0), 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.Torch, world.Edits.BlockAt(q, r + 1, 1));
        Assert.Equal(0, inv.Count(ItemId.Torch));
        // A torch gives nothing to hang another torch on.
        inv.Add(ItemId.Torch, 1);
        Assert.False(ItemUse.WouldActAt(world, ItemId.Torch, s, new Pick(q, r, 0, 2), players));

        Assert.Equal(UseOutcome.TookBlock, ItemUse.PickUpTorch(world, s, inv, new Pick(q, r + 1, 0, (sbyte)(Pick.HungTorch + 2)), edits).Outcome);
        Assert.False(world.Edits.Has(q, r + 1, 0, BlockKindExtensions.TorchOn(2)));
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(q, r + 1, 0));
        Assert.Equal(2, inv.Count(ItemId.Torch));
        Assert.Equal(0, world.Drops.All.Count);
        // Only torches come up that way.
        Assert.Equal(UseOutcome.Nothing, ItemUse.PickUpTorch(world, s, inv, new Pick(q, r + 1, 0), edits).Outcome);
    }

    [Theory]
    [InlineData(ItemId.DriftersHatchet)]
    [InlineData(ItemId.SimpleShovel)]
    [InlineData(ItemId.SimplePickaxe)]
    public void AnyToolKnocksATorchOff(ItemId tool)
    {
        var (world, s, q, r) = OnDeepGrass();
        var inv = TestKit.Starter();
        var players = new[] { s };
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.Torch));
        Assert.True(ItemUse.WouldActAt(world, tool, s, new Pick(q, r, 0), players));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, tool, s, inv, new Pick(q, r, 0), 0, 1, players, new List<EditOp>()).Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, 0));
        Assert.Equal(ItemId.Torch, Assert.Single(world.Drops.All).Item);
    }

    [Fact]
    public void TheSimpleAxeIsMadeLikeTheOtherSimpleToolsAndTheHatchetIsNeverUsedUp()
    {
        Recipe Simple(ItemId tool) => RecipeCatalog.Making(tool).Single();
        foreach (var other in new[] { ItemId.SimpleShovel, ItemId.SimplePickaxe })
        {
            Assert.Equal(Simple(other).Inputs, Simple(ItemId.SimpleAxe).Inputs);
            Assert.Equal(Simple(other).Station, Simple(ItemId.SimpleAxe).Station);
        }
        Assert.Empty(RecipeCatalog.UsedIn(ItemId.DriftersHatchet));
    }

    [Fact]
    public void WhoeverUpgradedTheirHatchetGetsItBackOnce()
    {
        var inv = new Inventory();
        inv.Add(ItemId.FeroAxe);
        inv.EnsureStarterTools();
        inv.EnsureStarterTools();
        Assert.Equal(1, inv.Count(ItemId.DriftersHatchet));
        Assert.Equal(1, inv.Count(ItemId.FeroAxe));
    }

    [Fact]
    public void YouStartWithAHatchetAndMakeTheOtherToolsFromSticksAndRocks()
    {
        var inv = Inventory.Starter();
        Assert.Equal(new[] { ItemId.DriftersHatchet }, inv.Rows.Select(x => x.Id));
        Assert.Equal("Drifter's Hatchet", ItemCatalog.Get(ItemId.DriftersHatchet).Name);
        Assert.Equal("Sky Ferium Axe", ItemCatalog.Get(ItemId.FeroAxe).Name);
        var rock = ItemCatalog.Get(ItemId.Rock);
        Assert.Equal(ItemCategory.Material, rock.Category);
        Assert.True(rock.IsPlaceable);

        inv.Add(ItemId.Gravel, 1);
        inv.Add(ItemId.Stick, 2);
        inv.Add(ItemId.Fiber, 6);   // 3 for each since 0.2.3 (Miller)
        Recipe Making(ItemId output) => RecipeCatalog.All.Single(x => x.Output.Id == output && x.Uses(output == ItemId.Rock ? ItemId.Gravel : ItemId.Rock));
        Assert.True(Crafting.Craft(inv, Making(ItemId.Rock)));
        Assert.Equal(10, inv.Count(ItemId.Rock));
        Assert.True(Crafting.Craft(inv, Making(ItemId.SimpleShovel)));
        Assert.True(Crafting.Craft(inv, Making(ItemId.SimplePickaxe)));
        Assert.True(inv.Has(ItemId.SimpleShovel) && inv.Has(ItemId.SimplePickaxe));
        Assert.Equal(0, inv.Count(ItemId.Rock));
        Assert.Equal(0, inv.Count(ItemId.Fiber));
        Assert.Equal(0, inv.Count(ItemId.Stick));
    }

    [Fact]
    public void RocksAndOreNodesLieOnTheSurface()
    {
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        var s = PlayerState.SpawnAt(0, 0);
        int grass = 0, grassRocks = 0, stony = 0, stonyRocks = 0;
        (int Q, int R, int Level)? node = null, rockAt = null;
        for (int r = sr - 45; r <= sr + 45; r++)
            for (int q = sq - 45; q <= sq + 45; q++)
            {
                if (world.IslandAtTile(q, r) != world.StartIsland) continue;
                var surface = world.Gen(q, r).Surface;
                bool isStony = surface is TileKind.Stone or TileKind.Gravel;
                var kind = world.Edits.BlockAt(q, r, world.NaturalHeight(q, r));
                if (isStony) { stony++; if (kind == BlockKind.Rock) stonyRocks++; } else { grass++; if (kind == BlockKind.Rock) grassRocks++; }
                if (kind == BlockKind.IncendiumNode) node ??= (q, r, world.NaturalHeight(q, r));
                if (kind == BlockKind.Rock) rockAt ??= (q, r, world.NaturalHeight(q, r));
                if (kind != BlockKind.None) Assert.Null(world.TreeAt(q, r));
            }
        // Uncommon on grass, very common on gravel and stone.
        Assert.InRange(grassRocks / (float)grass, 0.005f, 0.04f);
        Assert.InRange(stonyRocks / (float)stony, 0.2f, 0.4f);
        Assert.NotNull(node);
        Assert.NotNull(rockAt);

        // A rock lifts straight into the inventory and does not come back, even after a save and load.
        var (rq, rr, rl) = rockAt!.Value;
        (s.X, s.Y) = Hex.Center(rq, rr); s.Z = rl;
        var inv = Inventory.Starter();
        var edits = new List<EditOp>();
        Assert.Equal(UseOutcome.TookBlock, ItemUse.PickUpTorch(world, s, inv, new Pick(rq, rr, rl), edits).Outcome);
        Assert.Equal(1, inv.Count(ItemId.Rock));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(rq, rr, rl));
        var again = new IslandWorld(42);
        Assert.Equal(BlockKind.Rock, again.Edits.BlockAt(rq, rr, rl));
        foreach (var op in world.Edits.ToOps()) again.Edits.Apply(op);
        Assert.Equal(BlockKind.None, again.Edits.BlockAt(rq, rr, rl));
        // ...and can be set down again on a top.
        var players = new[] { s };
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Rock, s, inv, new Pick(rq, rr, rl - 1), 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.Rock, world.Edits.BlockAt(rq, rr, rl));

        // A node takes a few hits of any tool, then breaks into 1 to 3 Incendium and 1 to 3 rocks.
        var (nq, nr, nl) = node!.Value;
        (s.X, s.Y) = Hex.Center(nq, nr); s.Z = nl;
        players = new[] { s };
        for (int i = 0; i < ItemUse.NodeHits - 1; i++)
            Assert.Equal(UseOutcome.DugHit, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(nq, nr, nl), 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.IncendiumNode, world.Edits.BlockAt(nq, nr, nl));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(nq, nr, nl), 0, 1, players, edits).Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(nq, nr, nl));
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.Incendium), 1, 3);
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.Rock), 1, 3);
    }

    [Fact]
    public void TorchesComeLooseWhenWhatHoldsThemGoes()
    {
        var (world, s, q, r) = OnDeepGrass();
        var edits = new List<EditOp>();
        void Put(int bq, int br, BlockKind kind, int level = 0) => world.Edits.Apply(new EditOp(EditKind.PlaceBlock, bq, br, Data: (byte)kind, Level: level));
        Put(q, r + 1, BlockKind.OakLog);
        Put(q, r + 1, BlockKind.Torch, 1);                               // on top of the log
        Put(q, r, BlockKindExtensions.SideTorch(Hex.South));             // on its north side
        Put(q + 1, r, BlockKindExtensions.SideTorch(4));                 // on its north-east side
        Put(q, r + 2, BlockKind.Torch);                                  // on the ground beside it: nothing to do with the log
        Assert.Equal(0, ItemUse.BreakLooseTorches(world, q, r + 1, edits));

        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r + 1, Level: 0));
        Assert.Equal(3, ItemUse.BreakLooseTorches(world, q, r + 1, edits));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r + 1, 1));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, 0));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q + 1, r, 0));
        Assert.Equal(BlockKind.Torch, world.Edits.BlockAt(q, r + 2, 0));
        Assert.Equal(3, world.Drops.All.Count);
        Assert.All(world.Drops.All, d => Assert.Equal(ItemId.Torch, d.Item));

        // Dig the ground out from under the last one.
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r + 2, Level: -1));
        Assert.Equal(1, ItemUse.BreakLooseTorches(world, q, r + 2, edits));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r + 2, 0));
    }

    [Fact]
    public void ATorchIsPlacedButDoesNotBlockYou()
    {
        var (world, s, q, r) = OnDeepGrass();
        var inv = TestKit.Starter();
        inv.Add(ItemId.Torch, 1);
        var players = new[] { s };
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, new Pick(q, r, -1), 0, 1, players, new List<EditOp>()).Outcome);
        Assert.Equal(BlockKind.Torch, world.Edits.BlockAt(q, r, 0));
        Assert.False(world.IsSolid(q, r, 0));
        for (int i = 0; i < 12; i++) PlayerSim.Step(ref s, new InputFrame(i, 1, 0), world);
        Assert.Equal(0f, s.Z);
        Assert.True(s.X > Hex.Center(q, r).X + 5f, "the torch stopped us");
        // The axe takes it back.
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q, r, 0), 0, 1, players, new List<EditOp>()).Outcome);
        Assert.Equal(ItemId.Torch, world.Drops.All[^1].Item);
    }
}
