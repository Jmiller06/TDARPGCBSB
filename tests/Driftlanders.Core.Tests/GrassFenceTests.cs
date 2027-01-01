using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>0.2.3: tall grass and Fiber, the Oak Fence and the Oak Post (Miller).</summary>
public class GrassFenceTests
{
    static (IslandWorld World, PlayerState S, Inventory Inv, int Q, int R, int Top) Start()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.DriftersHatchet);
        return (world, s, inv, q, r, top);
    }

    static (int Q, int R, int Level)? GrassNear(IslandWorld world, int q, int r, int within)
    {
        for (int a = q - within; a <= q + within; a++)
            for (int b = r - within; b <= r + within; b++)
                if (Hex.Distance(a, b, q, r) <= within && world.Edits.Natural?.Invoke(a, b) is { Kind: BlockKind.TallGrass } g) return (a, b, g.Level);
        return null;
    }

    [Fact]
    public void TallGrassGrowsOnGrassyGroundOnly()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        int grass = 0, all = 0;
        for (int a = q - 20; a <= q + 20; a++)
            for (int b = r - 20; b <= r + 20; b++)
            {
                if (world.Edits.Natural?.Invoke(a, b) is not { } f) continue;
                all++;
                if (f.Kind == BlockKind.TallGrass) grass++;
            }
        Assert.InRange(grass, 20, all);
        Assert.True(BlockKind.TallGrass.LiesLoose());
        Assert.False(BlockKind.TallGrass.IsSolid());
    }

    [Fact]
    public void ChoppingGrassGivesOneToThreeFiber()
    {
        var (world, s, inv, q, r, _) = Start();
        var at = GrassNear(world, q, r, SimConfig.PlaceRange)!.Value;
        var res = ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(at.Q, at.R, at.Level), 0, 1, new[] { s }, new List<EditOp>());
        Assert.Equal(UseOutcome.TookBlock, res.Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(at.Q, at.R, at.Level));
        int fiber = world.Drops.All.Where(d => d.Item == ItemId.Fiber).Sum(d => d.Count);
        Assert.InRange(fiber, 1, 3);
        Assert.DoesNotContain(world.Drops.All, d => d.Item == ItemId.Rock);
    }

    [Fact]
    public void ABlockPutOnGrassTramplesItForGood()
    {
        var (world, s, inv, q, r, _) = Start();
        var at = GrassNear(world, q, r, 6)!.Value;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, at.Q, at.R, Data: (byte)BlockKind.OakLog, Level: at.Level));
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, at.Q, at.R, Level: at.Level));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(at.Q, at.R, at.Level));
    }

    [Fact]
    public void TheNewRecipes()
    {
        RecipeCatalog.All.Single(x => x.Output.Id == ItemId.SimpleShovel).Inputs.Contains(new ItemStack(ItemId.Fiber, 3));
        Assert.Contains(new ItemStack(ItemId.Fiber, 3), RecipeCatalog.All.Single(x => x.Output.Id == ItemId.SimpleShovel).Inputs);
        Assert.Contains(new ItemStack(ItemId.Fiber, 3), RecipeCatalog.All.Single(x => x.Output.Id == ItemId.SimplePickaxe).Inputs);
        var fence = RecipeCatalog.Get(14)!;
        Assert.Equal(new ItemStack(ItemId.OakFence, 1), fence.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.OakPlanks, 1), new ItemStack(ItemId.Fiber, 2), new ItemStack(ItemId.Stick, 2) }, fence.Inputs);
        var post = RecipeCatalog.Get(15)!;
        Assert.Equal(new ItemStack(ItemId.OakPost, 1), post.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.Stick, 3), new ItemStack(ItemId.Fiber, 2) }, post.Inputs);
    }

    [Fact]
    public void AFenceRunsLikeAWallAndComesBackAsAFence()
    {
        var (world, s, inv, q, r, top) = Start();
        inv.Add(ItemId.OakFence, 3);
        var edits = new List<EditOp>();
        // From the tile north of the player, two steps south-east.
        int sq = q, sr = r - 1, level = world.ColumnTop(sq, sr);
        Assert.Equal("Needs 2 Oak Walls.", ItemUse.WallProblem(world, s, inv, sq, sr, level, 0, 2));
        Assert.Null(ItemUse.WallProblem(world, s, inv, sq, sr, level, 0, 2, WallKind.OakFence));
        ItemUse.PlaceWall(world, s, inv, sq, sr, level, 0, 2, edits, WallKind.OakFence);
        Assert.Equal(1, inv.Count(ItemId.OakFence));
        Assert.True(world.Edits.HasWall(sq, sr, 0, level));
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(sq, sr, 0, level));
        Assert.Equal(WallKind.OakFence, world.Edits.WallKindAt(sq + 1, sr, 3, level));   // seen from the other end

        // Saved and sent as edits, it is still a fence.
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(WallKind.OakFence, copy.Edits.WallKindAt(sq, sr, 0, level));

        // The hatchet takes a section back as an Oak Fence.
        var (hx, hy, hd) = WorldEdits.WallHome(sq, sr, 0);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(hx, hy, level, (sbyte)(Pick.WallSide + hd)), 0, 1, new[] { s }, edits);
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakFence);
        Assert.Equal(WallKind.OakWall, world.Edits.WallKindAt(sq, sr, 0, level));
    }

    [Fact]
    public void AWoodWindowFrameIsMadeOfSticksAndFiberAndRunsLikeAWall()
    {
        var recipe = RecipeCatalog.Get(18)!;
        Assert.Equal(new ItemStack(ItemId.WoodWindowFrame, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.Stick, 6), new ItemStack(ItemId.Fiber, 5) }, recipe.Inputs);
        Assert.Equal("Wood Window Frame", ItemCatalog.Get(ItemId.WoodWindowFrame).Name);
        Assert.Equal(WallKind.WoodWindowFrame, ItemUse.WallKindOf(ItemId.WoodWindowFrame));

        var (world, s, inv, q, r, top) = Start();
        inv.Add(ItemId.WoodWindowFrame, 1);
        var edits = new List<EditOp>();
        int sq = q, sr = r - 1, level = world.ColumnTop(sq, sr);
        Assert.Equal("Needs 2 Wood Window Frames.", ItemUse.WallProblem(world, s, inv, sq, sr, level, 0, 2, WallKind.WoodWindowFrame));
        Assert.Null(ItemUse.WallProblem(world, s, inv, sq, sr, level, 0, 1, WallKind.WoodWindowFrame));
        ItemUse.PlaceWall(world, s, inv, sq, sr, level, 0, 1, edits, WallKind.WoodWindowFrame);
        Assert.Equal(0, inv.Count(ItemId.WoodWindowFrame));
        Assert.Equal(WallKind.WoodWindowFrame, world.Edits.WallKindAt(sq, sr, 0, level));
        // It stops you like any wall section.
        var (ax, ay) = Hex.Center(sq, sr);
        var (bx, by) = Hex.Center(sq + 1, sr);
        float mx = (ax + bx) / 2, my = (ay + by) / 2, nx = -(by - ay) / Hex.Width, ny = (bx - ax) / Hex.Width;
        Assert.True(world.WallBlocksMove(mx + nx * 6, my + ny * 6, mx - nx, my - ny, level, SimConfig.BodyRadius, 1.6f));
        // Saved and sent, it is still a window frame; the hatchet takes it back as one.
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(WallKind.WoodWindowFrame, copy.Edits.WallKindAt(sq, sr, 0, level));
        var (hx, hy, hd) = WorldEdits.WallHome(sq, sr, 0);
        ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(hx, hy, level, (sbyte)(Pick.WallSide + hd)), 0, 1, new[] { s }, edits);
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.WoodWindowFrame);
    }

    [Fact]
    public void PlaceWallMessagesCarryTheKind()
    {
        var wall = new PlaceWallMsg(1, 2, 3, 4, 5);
        Assert.Equal(wall, PlaceWallMsg.Decode(wall.Encode()[1..]));
        Assert.Equal(1 + 14, wall.Encode().Length);   // an Oak Wall is sent as before
        var fence = new PlaceWallMsg(1, 2, 3, 4, 5, (byte)WallKind.OakFence);
        Assert.Equal(fence, PlaceWallMsg.Decode(fence.Encode()[1..]));
    }

    [Fact]
    public void AnOakPostIsASolidBlockButThinner()
    {
        var (world, s, inv, q, r, _) = Start();
        Assert.Equal(BlockKind.OakPost, ItemCatalog.Get(ItemId.OakPost).Places);
        Assert.True(BlockKind.OakPost.IsSolid());
        int bq = q + 2, level = world.ColumnTop(bq, r);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, bq, r, Data: (byte)BlockKind.OakPost, Level: level));
        var (cx, cy) = Hex.Center(bq, r);
        // 6 world px from its middle a log would stop you; a post doesn't.
        float near = IslandWorld.BlockRadius + SimConfig.BodyRadius - 1f;
        Assert.False(world.BodyBlockedAtPixel(cx + near, cy, level, SimConfig.BodyRadius, 1.6f, 0.4f));
        Assert.True(world.BodyBlockedAtPixel(cx + 2f, cy, level, SimConfig.BodyRadius, 1.6f, 0.4f));
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, bq, r, Level: level));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, bq, r, Data: (byte)BlockKind.OakLog, Level: level));
        Assert.True(world.BodyBlockedAtPixel(cx + near, cy, level, SimConfig.BodyRadius, 1.6f, 0.4f));
    }

    /// <summary>A clear cell on Lush Grass near the spawn point.</summary>
    static (int Q, int R, int Level) LushNear(IslandWorld world, int q, int r)
    {
        for (int d = 1; d < 30; d++)
            for (int a = q - d; a <= q + d; a++)
                for (int b = r - d; b <= r + d; b++)
                {
                    if (Hex.Distance(a, b, q, r) != d) continue;
                    int top = world.NaturalHeight(a, b);
                    if (top == IslandWorld.NoGround || world.CellKind(a, b, top - 1) != TileKind.GrassDark || world.TreeAt(a, b) != null) continue;
                    return (a, b, top);
                }
        throw new System.Exception("no lush grass");
    }

    [Fact]
    public void DiggingDarkGrassGivesLushGrass()
    {
        Assert.Equal(ItemId.LushGrassBlock, ItemCatalog.ItemFor(TileKind.GrassDark));
        Assert.Equal(TileKind.GrassDark, ItemCatalog.Get(ItemId.LushGrassBlock).Fills);
        Assert.Equal("Lush Grass", ItemCatalog.Get(ItemId.LushGrassBlock).Name);
        Assert.Equal(ItemId.GrassBlock, ItemCatalog.ItemFor(TileKind.Grass));
    }

    [Fact]
    public void TallGrassGrowsBackOnLushGrass()
    {
        var world = new IslandWorld(7);
        var (sq, sr) = world.SpawnTile;
        var (q, r, level) = LushNear(world, sq, sr);
        var edits = new List<EditOp>();
        // Whatever stood there is cut (or nothing was): once clear, it sprouts.
        if (world.Edits.BlockAt(q, r, level) != BlockKind.None) world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r, Level: level));
        edits.Add(new EditOp(EditKind.RemoveBlock, q, r, Level: level));
        ItemUse.SproutGrass(world, 1.0, new PlayerState[0], edits);
        Assert.Equal(1.0 + SimConfig.LushRegrowDays, world.Edits.Sprouts[(q, r, level)]);
        Assert.Contains(edits, e => e.Kind == EditKind.SproutGrass);

        // Not yet...
        edits.Clear();
        ItemUse.SproutGrass(world, 1.2, new PlayerState[0], edits);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, level));
        // ...then it is back, and can be cut again.
        ItemUse.SproutGrass(world, 1.0 + SimConfig.LushRegrowDays, new PlayerState[0], edits);
        Assert.Equal(BlockKind.TallGrass, world.Edits.BlockAt(q, r, level));
        Assert.Empty(world.Edits.Sprouts);
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r, Level: level));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, level));

        // A sprout is saved with the world.
        var sprout = new EditOp(EditKind.SproutGrass, q, r, 3.0, Level: level);
        world.Edits.Apply(sprout);
        var copy = new IslandWorld(7);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(3.0, copy.Edits.Sprouts[(q, r, level)]);
    }

    [Fact]
    public void ItDoesNotGrowOnOrdinaryGrassOrUnderABlock()
    {
        var world = new IslandWorld(7);
        var (sq, sr) = world.SpawnTile;
        var (q, r, level) = LushNear(world, sq, sr);
        if (world.Edits.BlockAt(q, r, level) != BlockKind.None) world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r, Level: level));
        world.Edits.Apply(new EditOp(EditKind.SproutGrass, q, r, 1.0, Level: level));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakLog, Level: level));
        var edits = new List<EditOp>();
        ItemUse.SproutGrass(world, 5.0, new PlayerState[0], edits);
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(q, r, level));
        // Ordinary grass at the spawn point never gets a sprout.
        int top = world.NaturalHeight(sq, sr);
        Assert.NotEqual(TileKind.GrassDark, world.CellKind(sq, sr, top - 1));
        edits.Add(new EditOp(EditKind.RemoveBlock, sq, sr, Level: top));
        ItemUse.SproutGrass(world, 5.0, new PlayerState[0], edits);
        Assert.False(world.Edits.Sprouts.ContainsKey((sq, sr, top)));
    }

    [Fact]
    public void TheItemPanelListsWhatMakesAnItemFirst()
    {
        var planks = RecipeCatalog.ForItem(ItemId.OakPlanks).ToList();
        Assert.Equal(new[] { 2, 7 }, planks.Take(2).Select(x => (int)x.Id));            // beam and log make planks
        Assert.All(planks.Skip(2), x => Assert.NotEqual(ItemId.OakPlanks, x.Output.Id));  // then what planks go into
        Assert.Equal(planks.Count, planks.Distinct().Count());
        Assert.Equal(RecipeCatalog.UsedIn(ItemId.Fiber).Count(), RecipeCatalog.ForItem(ItemId.Fiber).Count());   // nothing makes Fiber
    }
}
