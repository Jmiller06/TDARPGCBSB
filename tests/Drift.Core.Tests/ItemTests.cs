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
        Assert.Equal(new[] { ItemId.SimpleAxe, ItemId.OakLog, ItemId.OakAcorn }, inv.Rows.Select(r => r.Id));

        Assert.False(inv.Remove(ItemId.OakAcorn, 2));
        Assert.True(inv.Remove(ItemId.OakAcorn));
        Assert.False(inv.Has(ItemId.OakAcorn));
        Assert.Equal(2, inv.Rows.Count);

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
        Assert.Equal(ItemUse.LogsFrom(tree.Size), inv.Count(ItemId.OakLog));
        Assert.Equal(1, inv.Count(ItemId.OakAcorn));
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
}
