using System.Collections.Generic;
using System.Linq;
using Drift.Core.Items;
using Drift.Core.Sim;
using Drift.Core.World;
using Xunit;

namespace Drift.Core.Tests;

public class ItemTests
{
    [Fact]
    public void InventoryStacksRemovesAndRoundTrips()
    {
        var inv = Inventory.Starter();
        inv.Add(ItemId.OakLog, 3);
        inv.Add(ItemId.OakLog, 2);
        inv.Add(ItemId.OakAcorn);
        Assert.Equal(5, inv.Count(ItemId.OakLog));
        Assert.Equal(new[] { ItemId.SimpleAxe, ItemId.SimpleShovel, ItemId.SimplePickaxe, ItemId.OakLog, ItemId.OakAcorn }, inv.Rows.Select(r => r.Id));

        Assert.False(inv.Remove(ItemId.OakAcorn, 2));
        Assert.True(inv.Remove(ItemId.OakAcorn));
        Assert.False(inv.Has(ItemId.OakAcorn));
        Assert.Equal(4, inv.Rows.Count);

        var back = Inventory.Decode(inv.Encode());
        Assert.NotNull(back);
        Assert.Equal(inv.Rows, back!.Rows);
    }

    /// <summary>A player standing just west of a tree, facing it.</summary>
    static (IslandWorld, Tree, PlayerState) FacingATree(int seed = 11)
    {
        var world = new IslandWorld(seed);
        for (int y = -200; y < 200; y++)
            for (int x = -200; x < 200; x++)
                if (world.TreeAt(x, y) is { } t && world.IsFertile(x - 1, y) && world.TreeAt(x - 1, y) == null && !world.HitsTree(t.X - 10f, t.Y, SimConfig.BodyRadius))
                {
                    var s = PlayerState.SpawnAt(t.X - 10f, t.Y);
                    s.FaceX = 1; s.FaceY = 0;
                    if (ItemUse.ChopTarget(world, s) == t) return (world, t, s);
                }
        throw new System.InvalidOperationException("no tree");
    }

    [Fact]
    public void ChoppingTakesSeveralHitsThenDropsLogsByHeightAndOneAcorn()
    {
        var (world, tree, s) = FacingATree();
        var inv = Inventory.Starter();
        var edits = new List<EditOp>();
        int hits = ItemUse.HitsToFell(tree.Size);

        for (int i = 1; i < hits; i++)
            Assert.Equal(UseOutcome.Hit, ItemUse.Use(world, ItemId.SimpleAxe, s, inv, 0, 1, edits).Outcome);
        Assert.NotNull(world.TreeAt(tree.TileX, tree.TileY));

        var felled = ItemUse.Use(world, ItemId.SimpleAxe, s, inv, 0, 1, edits);
        Assert.Equal(UseOutcome.Felled, felled.Outcome);
        Assert.Null(world.TreeAt(tree.TileX, tree.TileY));
        Assert.False(world.HitsTree(tree.X, tree.Y, SimConfig.BodyRadius));
        // Nothing goes straight into the inventory: it all lies around the stump.
        Assert.Equal(0, inv.Count(ItemId.OakLog));
        Assert.Equal(ItemUse.LogsFrom(tree.Size), world.Drops.All.Count(d => d.Item == ItemId.OakLog));
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.OakAcorn), 1, 3);
        Assert.InRange(world.Drops.All.Count(d => d.Item == ItemId.Stick), 2, 5);
        Assert.Contains(edits, e => e.Kind == EditKind.RemoveTree);
        Assert.True(ItemUse.LogsFrom(TreeSize.Small) < ItemUse.LogsFrom(TreeSize.Medium));
        Assert.True(ItemUse.LogsFrom(TreeSize.Medium) < ItemUse.LogsFrom(TreeSize.Tall));
    }

    [Fact]
    public void NoAxeNoChop()
    {
        var (world, tree, s) = FacingATree();
        var inv = new Inventory();
        for (int i = 0; i < 10; i++) ItemUse.Use(world, ItemId.SimpleAxe, s, inv, 0, 1, new List<EditOp>());
        Assert.NotNull(world.TreeAt(tree.TileX, tree.TileY));
    }

    [Fact]
    public void AcornGrowsIntoATreeAfterADay()
    {
        var (world, tree, s) = FacingATree();
        var inv = Inventory.Starter();
        var edits = new List<EditOp>();
        while (world.TreeAt(tree.TileX, tree.TileY) != null)
            ItemUse.Use(world, ItemId.SimpleAxe, s, inv, 0, 1, edits);
        // Walk round and pick up what fell.
        Collect(world, s, inv);
        Assert.Empty(world.Drops.All);
        Assert.InRange(inv.Count(ItemId.OakAcorn), 1, 3);
        Assert.InRange(inv.Count(ItemId.Stick), 2, 5);
        inv.Remove(ItemId.OakAcorn, inv.Count(ItemId.OakAcorn) - 1);

        // Plant the acorn where the tree stood.
        var planted = ItemUse.Use(world, ItemId.OakAcorn, s, inv, 2.0, 1, edits);
        Assert.Equal(UseOutcome.Planted, planted.Outcome);
        Assert.Equal(0, inv.Count(ItemId.OakAcorn));
        Assert.True(world.Edits.HasSapling(planted.TileX, planted.TileY));
        Assert.Null(world.TreeAt(planted.TileX, planted.TileY));

        var nobody = new PlayerState[0];
        ItemUse.GrowSaplings(world, 2.5, nobody, edits);
        Assert.Null(world.TreeAt(planted.TileX, planted.TileY));

        ItemUse.GrowSaplings(world, 3.0, nobody, edits);
        Assert.NotNull(world.TreeAt(planted.TileX, planted.TileY));
        Assert.False(world.Edits.HasSapling(planted.TileX, planted.TileY));
    }

    [Fact]
    public void SaplingWaitsIfSomeoneStandsOnIt()
    {
        var world = new IslandWorld(3);
        var (sx, sy) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlantSapling, sx, sy, 0));
        var (cx, cy) = Hex.Center(sx, sy);
        var onIt = new[] { PlayerState.SpawnAt(cx, cy) };
        ItemUse.GrowSaplings(world, 5, onIt, new List<EditOp>());
        Assert.True(world.Edits.HasSapling(sx, sy));
        ItemUse.GrowSaplings(world, 5, new PlayerState[0], new List<EditOp>());
        Assert.NotNull(world.TreeAt(sx, sy));
    }

    [Fact]
    public void ALateJoinerRebuildsTheSameWorldFromTheEditList()
    {
        var (host, tree, s) = FacingATree();
        var inv = Inventory.Starter();
        var edits = new List<EditOp>();
        while (host.TreeAt(tree.TileX, tree.TileY) != null) ItemUse.Use(host, ItemId.SimpleAxe, s, inv, 0, 1, edits);
        ItemUse.Use(host, ItemId.OakAcorn, s, inv, 0, 1, edits);
        var (sx, sy) = host.SpawnTile;
        host.Edits.Apply(new EditOp(EditKind.PlantSapling, sx + 2, sy, 0));
        ItemUse.GrowSaplings(host, 0.5, new PlayerState[0], edits); // nothing yet
        host.Edits.Apply(new EditOp(EditKind.GrowTree, sx + 2, sy));

        var bytes = EditOp.EncodeList(host.Edits.ToOps());
        var joiner = new IslandWorld(host.Seed);
        foreach (var op in EditOp.DecodeList(bytes)!) joiner.Edits.Apply(op);

        for (int y = tree.TileY - 30; y < tree.TileY + 30; y++)
            for (int x = tree.TileX - 30; x < tree.TileX + 30; x++)
            {
                Assert.Equal(host.TreeAt(x, y), joiner.TreeAt(x, y));
                Assert.Equal(host.Edits.HasSapling(x, y), joiner.Edits.HasSapling(x, y));
            }
        Assert.NotNull(joiner.TreeAt(sx + 2, sy));
    }

    /// <summary>Stands on each drop in turn until it's picked up.</summary>
    static void Collect(IslandWorld world, PlayerState s, Inventory inv)
    {
        Run(world, s, inv, 1f);   // let them land
        for (int guard = 0; guard < 100 && world.Drops.All.Count > 0; guard++)
        {
            var d = world.Drops.All[0];
            s.X = d.X; s.Y = d.Y; s.Z = d.Z;
            Run(world, s, inv, 0.2f);
        }
    }

    static void Run(IslandWorld world, PlayerState s, Inventory inv, float seconds)
    {
        var players = new[] { new KeyValuePair<int, PlayerState>(1, s) };
        for (int i = 0; i < seconds * SimConfig.TicksPerSecond; i++)
            world.Drops.Step(world, SimConfig.TickSeconds, players, (_, item, count) => inv.Add(item, count));
    }

    [Fact]
    public void DropsLandThenGoToAPlayerWhoWalksUp()
    {
        var (world, tree, s) = FacingATree();
        var inv = Inventory.Starter();
        // On the spawn hex, which is always land and well away from the tree.
        var (sq, sr) = world.SpawnTile;
        var (dropX, dropY) = Hex.Center(sq, sr);
        Assert.True(System.MathF.Abs(dropX - s.X) + System.MathF.Abs(dropY - s.Y) > 60f);
        world.Drops.Spawn(ItemId.OakLog, 2, dropX, dropY, world.NaturalHeight(sq, sr) + 1f, 3f);

        // Far away: it falls to the ground and stays.
        Run(world, s, inv, 2f);
        var d = Assert.Single(world.Drops.All);
        Assert.True(d.Resting);
        Assert.Equal(world.FloorBelowAtPixel(d.X, d.Y, d.Z), d.Z);
        Assert.Equal(0, inv.Count(ItemId.OakLog));

        // Standing next to it: it slides over and is picked up, whole stack.
        s.X = d.X + 12f; s.Y = d.Y; s.Z = d.Z;
        Run(world, s, inv, 1f);
        Assert.Empty(world.Drops.All);
        Assert.Equal(2, inv.Count(ItemId.OakLog));
    }

    [Fact]
    public void AFreshDropCannotBePickedUpStraightAway()
    {
        var (world, _, s) = FacingATree();
        var inv = Inventory.Starter();
        world.Drops.Spawn(ItemId.OakAcorn, 1, s.X, s.Y, s.Z);
        Run(world, s, inv, Drops.PickupDelay * 0.5f);
        Assert.Single(world.Drops.All);
        Run(world, s, inv, Drops.PickupDelay);
        Assert.Empty(world.Drops.All);
        Assert.Equal(1, inv.Count(ItemId.OakAcorn));
    }

    [Fact]
    public void ClientsAnimateDropsButNeverTakeThem()
    {
        var (world, _, s) = FacingATree();
        world.Drops.Spawn(ItemId.OakLog, 1, s.X + 10f, s.Y, s.Z);
        var players = new[] { new KeyValuePair<int, PlayerState>(1, s) };
        for (int i = 0; i < 60; i++) world.Drops.Step(world, SimConfig.TickSeconds, players, null);
        var d = Assert.Single(world.Drops.All);
        Assert.True(System.MathF.Abs(d.X - s.X) < 1f);
    }

    [Fact]
    public void DropsOverOpenSkyHangWhereTheyAre()
    {
        var world = new IslandWorld(1);
        // Far out between islands: find a sky hex.
        int q = 0, r = 0;
        while (world.NaturalHeight(q, r) != IslandWorld.NoGround) q--;
        var (x, y) = Hex.Center(q - 2, r);
        world.Drops.Spawn(ItemId.OakLog, 1, x, y, 2.2f, 3f);
        for (int i = 0; i < 90; i++) world.Drops.Step(world, SimConfig.TickSeconds, System.Array.Empty<KeyValuePair<int, PlayerState>>(), null);
        var d = Assert.Single(world.Drops.All);
        Assert.Equal(2.2f, d.Z, 3);
    }

    [Fact]
    public void DropListSurvivesTheWire()
    {
        var a = new Drops();
        a.Spawn(ItemId.OakLog, 3, 10.5f, -4f, 1.25f, 2f);
        a.Spawn(ItemId.OakAcorn, 1, 0f, 7f, 0f);
        var b = new Drops();
        Assert.True(b.Decode(a.Encode()));
        Assert.Equal(a.All, b.All);
        Assert.False(b.Decode(new byte[] { 5, 0, 1 }));
        Assert.Equal(2, b.All.Count);
    }

    [Fact]
    public void CraftingSeveralAtOnceStopsAtWhatYouCanMake()
    {
        var recipe = RecipeCatalog.All[0];   // 1 Oak Log makes 1 Oak Beam
        var inv = new Inventory();
        inv.Add(ItemId.OakLog, 7);
        Assert.Equal(7, Crafting.MaxCrafts(inv, recipe));
        Assert.Equal(5, Crafting.Craft(inv, recipe, 5));
        Assert.Equal(2, inv.Count(ItemId.OakLog));
        Assert.Equal(5 * recipe.Output.Count, inv.Count(recipe.Output.Id));
        Assert.Equal(2, Crafting.Craft(inv, recipe, 5));
        Assert.Equal(0, Crafting.Craft(inv, recipe, int.MaxValue));
        Assert.Equal(7 * recipe.Output.Count, inv.Count(recipe.Output.Id));
    }

    [Fact]
    public void OakLogsCraftIntoOakBeamsOneForOne()
    {
        var recipe = RecipeCatalog.UsedIn(ItemId.OakLog).Single(x => x.Output.Id == ItemId.OakBeam);
        Assert.Equal(new ItemStack(ItemId.OakPlanks, 4), RecipeCatalog.UsedIn(ItemId.OakLog).Single(x => x.Output.Id == ItemId.OakPlanks).Output);
        Assert.Equal(new ItemStack(ItemId.OakWall, 1), Assert.Single(RecipeCatalog.UsedIn(ItemId.OakPlanks)).Output);
        Assert.Equal(new ItemStack(ItemId.OakBeam, 1), recipe.Output);
        Assert.Equal(new ItemStack(ItemId.OakPlanks, 4), Assert.Single(RecipeCatalog.UsedIn(ItemId.OakBeam)).Output);
        Assert.Same(recipe, RecipeCatalog.Get(recipe.Id));
        Assert.Null(RecipeCatalog.Get(200));

        var inv = Inventory.Starter();
        Assert.False(Crafting.CanCraft(inv, recipe));
        Assert.False(Crafting.Craft(inv, recipe));
        inv.Add(ItemId.OakLog, 2);
        Assert.True(Crafting.Craft(inv, recipe));
        Assert.True(Crafting.Craft(inv, recipe));
        Assert.False(Crafting.Craft(inv, recipe));
        Assert.Equal(0, inv.Count(ItemId.OakLog));
        Assert.Equal(2, inv.Count(ItemId.OakBeam));
    }

    [Fact]
    public void OakBeamsPlaceAsBlocksAndComeBackAsBeams()
    {
        var (world, _, s) = FacingATree();
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        int h = world.NaturalHeight(q + 1, r);
        var inv = Inventory.Starter();
        inv.Add(ItemId.OakBeam, 1);
        var players = new[] { s };
        var edits = new List<EditOp>();
        var ground = new Pick(q + 1, r, h - 1);
        if (!ItemUse.WouldActAt(world, ItemId.OakBeam, s, ground, players)) ground = new Pick(q - 1, r, world.NaturalHeight(q - 1, r) - 1);
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakBeam, s, inv, ground, 0, 1, players, edits).Outcome);
        var (bq, br, bl) = ground.PlaceCell;
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(bq, br, bl));
        Assert.Equal(0, inv.Count(ItemId.OakBeam));

        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, new Pick(bq, br, bl), 0, 1, players, edits).Outcome);
        Assert.Equal(ItemId.OakBeam, Assert.Single(world.Drops.All).Item);
    }

    [Fact]
    public void LogsBeamsAndAcornsArePlaceableTheAxeIsNot()
    {
        Assert.True(ItemCatalog.Get(ItemId.OakLog).IsPlaceable);
        Assert.True(ItemCatalog.Get(ItemId.OakBeam).IsPlaceable);
        Assert.True(ItemCatalog.Get(ItemId.OakAcorn).IsPlaceable);
        Assert.False(ItemCatalog.Get(ItemId.SimpleAxe).IsPlaceable);
        // Anything that puts down a block has to carry the supertype.
        foreach (var def in ItemCatalog.All)
            if (def.Places != BlockKind.None) Assert.True(def.IsPlaceable);
    }
}
