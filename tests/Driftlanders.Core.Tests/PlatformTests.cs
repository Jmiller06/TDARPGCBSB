using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Oak Platforms: the recipe, where one can go, and standing on, under and against one.</summary>
public class PlatformTests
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
        inv.Add(ItemId.OakPlatform, 20);
        return (world, s, inv, q, r, top);
    }

    static void Put(IslandWorld world, int q, int r, int level, BlockKind kind) =>
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));

    [Fact]
    public void SevenPlanksMakeOnePlatform()
    {
        var recipe = RecipeCatalog.Get(12)!;
        Assert.Equal(ItemId.OakPlatform, recipe.Output.Id);
        Assert.Equal(1, recipe.Output.Count);
        Assert.Single(recipe.Inputs);
        Assert.Equal(new ItemStack(ItemId.OakPlanks, 7), recipe.Inputs[0]);
        var inv = new Inventory();
        inv.Add(ItemId.OakPlanks, 13);
        Assert.Equal(1, Crafting.Craft(inv, recipe, 5));
        Assert.Equal(1, inv.Count(ItemId.OakPlatform));
        Assert.Equal(6, inv.Count(ItemId.OakPlanks));
    }

    [Fact]
    public void ItGoesOnTopOfABlockAndYouStandNoHigherForIt()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        // Two hexes off, on the ground's top face.
        int gq = q + 2, gr = r, gtop = world.ColumnTop(gq, gr);
        var res = ItemUse.UseAt(world, ItemId.OakPlatform, s, inv, new Pick(gq, gr, gtop - 1), 0, 1, new[] { s }, edits);
        Assert.Equal(UseOutcome.Placed, res.Outcome);
        Assert.Equal(BlockKind.OakPlatform, world.Edits.BlockAt(gq, gr, gtop));
        Assert.Equal(19, inv.Count(ItemId.OakPlatform));
        var (cx, cy) = Hex.Center(gq, gr);
        Assert.Equal(gtop, world.FloorBelowAtPixel(cx, cy, gtop + 0.5f));
        Assert.False(world.IsSolid(gq, gr, gtop));
    }

    [Fact]
    public void ItNeedsSomethingToHoldItUp()
    {
        var (world, s, _, q, r, top) = Start();
        // In mid air two levels over the ground: nothing under, beside or next to it.
        Assert.False(ItemUse.CanPlacePlatformAt(world, s, q + 1, r, world.ColumnTop(q + 1, r) + 2, new[] { s }));
        // On top of a post, then on from that platform, then on again: a deck.
        int pq = q + 1, pr = r, g = world.ColumnTop(pq, pr);
        Put(world, pq, pr, g, BlockKind.OakLog);
        Put(world, pq, pr, g + 1, BlockKind.OakLog);
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, pq, pr, g + 2, new[] { s }));        // on top of the post
        // A direction in which the ground stays level and clear, so only the post and platforms count.
        var (dq, dr) = (0, 0);
        foreach (var (nq, nr) in Hex.Neighbors)
            if (world.ColumnTop(pq + nq, pr + nr) == g && world.ColumnTop(pq + 2 * nq, pr + 2 * nr) == g
                && world.TreeAt(pq + nq, pr + nr) == null && world.TreeAt(pq + 2 * nq, pr + 2 * nr) == null
                && Hex.Distance(q, r, pq + 2 * nq, pr + 2 * nr) <= SimConfig.PlaceRange) { (dq, dr) = (nq, nr); break; }
        Assert.NotEqual((0, 0), (dq, dr));
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, pq + dq, pr + dr, g + 2, new[] { s }));   // beside the post's top
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, pq + dq, pr + dr, g + 1, new[] { s }));   // against the post's side
        Assert.False(ItemUse.CanPlacePlatformAt(world, s, pq + 2 * dq, pr + 2 * dr, g + 2, new[] { s }));
        Put(world, pq + dq, pr + dr, g + 2, BlockKind.OakPlatform);
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, pq + 2 * dq, pr + 2 * dr, g + 2, new[] { s }));   // next to a platform
    }

    [Fact]
    public void PickingASidePutsItLevelWithThatBlocksTop()
    {
        var (world, _, _, q, r, _) = Start();
        int g = world.ColumnTop(q + 2, r);
        Put(world, q + 2, r, g, BlockKind.OakBeam);
        var (dq, dr) = Hex.Neighbors[Hex.South];
        Assert.Equal((q + 2 + dq, r + dr, g + 1), ItemUse.PlatformCell(world, new Pick(q + 2, r, g, (sbyte)Hex.South)));
        Assert.Equal((q + 2, r, g + 1), ItemUse.PlatformCell(world, new Pick(q + 2, r, g)));
        // From a platform's own side: on at the same height.
        Put(world, q + 2, r, g + 1, BlockKind.OakPlatform);
        Assert.Equal((q + 2 + dq, r + dr, g + 1), ItemUse.PlatformCell(world, new Pick(q + 2, r, g + 1, (sbyte)Hex.South)));
    }

    [Fact]
    public void YouStandOnADeckWalkUnderItAndCannotPassThroughIt()
    {
        var (world, _, _, q, r, _) = Start();
        int dq = q + 2, dr = r, g = world.ColumnTop(dq, dr);
        var (cx, cy) = Hex.Center(dq, dr);
        Put(world, dq, dr, g + 2, BlockKind.OakPlatform);
        // On it: the floor is the deck, across the whole hex (well away from the middle too).
        Assert.Equal(g + 2, world.FloorBelowAtPixel(cx, cy, g + 2.2f));
        Assert.Equal(g + 2, world.FloorBelowAtPixel(cx + 7f, cy, g + 2f));
        // Under it: the floor is the ground, and there is room to stand (two levels, the body is 1.6).
        Assert.Equal(g, world.FloorBelowAtPixel(cx, cy, g));
        Assert.False(world.BodyBlockedAtPixel(cx, cy, g, SimConfig.BodyRadius, SimConfig.BodyHeight, SimConfig.StepUp));
        // One level lower and it is at head height: no way in from the side.
        Put(world, dq, dr, g + 1, BlockKind.OakPlatform);
        Assert.True(world.BodyBlockedAtPixel(cx, cy, g, SimConfig.BodyRadius, SimConfig.BodyHeight, SimConfig.StepUp));
        // ...but one level up is a step you can walk onto.
        Assert.False(world.BodyBlockedAtPixel(cx, cy, g, SimConfig.BodyRadius, SimConfig.BodyHeight, SimConfig.WalkStepUp));
        Assert.Equal(g + 1, world.FloorBelowAtPixel(cx, cy, g, SimConfig.WalkStepUp));
        // Jumping up under one bumps your head.
        Assert.True(world.SolidOverAtPixel(cx, cy, g + 1, SimConfig.BodyRadius));
    }

    [Fact]
    public void AnAxeTakesItBackAsAnItem()
    {
        var (world, s, inv, q, r, _) = Start();
        inv.Add(ItemId.SimpleAxe, 1);
        int g = world.ColumnTop(q + 1, r);
        Put(world, q + 1, r, g, BlockKind.OakPlatform);
        var res = ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, new Pick(q + 1, r, g), 0, 1, new[] { s }, new List<EditOp>());
        Assert.Equal(UseOutcome.TookBlock, res.Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q + 1, r, g));
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.OakPlatform);
    }

    [Fact]
    public void ItCannotGoThroughSomeone()
    {
        var (world, s, _, q, r, top) = Start();
        // In the player's own hex, a level over their feet: between feet and head.
        Put(world, q + 1, r, world.ColumnTop(q + 1, r), BlockKind.OakLog);
        Assert.False(ItemUse.CanPlacePlatformAt(world, s, q, r, top + 1, new[] { s }));
        // Under their feet is fine.
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, q, r, top, new[] { s }));
    }
}
