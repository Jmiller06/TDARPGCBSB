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
    public void ItGoesOnTopOfABlockAndYouStandAQuarterHigherForIt()
    {
        var (world, s, inv, q, r, top) = Start();
        var edits = new List<EditOp>();
        // Two hexes off, on the ground's top face.
        int gq = q + 2, gr = r, gtop = world.ColumnTop(gq, gr);
        var res = ItemUse.UseAt(world, ItemId.OakPlatform, s, inv, new Pick(gq, gr, gtop - 1), 0, 1, new[] { s }, edits);
        Assert.Equal(UseOutcome.Placed, res.Outcome);
        Assert.Equal(BlockKind.OakPlatformLow, world.Edits.BlockAt(gq, gr, gtop));   // lying on the bottom of the cell (0.4.1)
        Assert.Equal(19, inv.Count(ItemId.OakPlatform));
        var (cx, cy) = Hex.Center(gq, gr);
        Assert.Equal(gtop + 0.25f, PlayerSim.Footing(world, cx, cy, gtop + 0.5f, 0f));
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
    public void PickingTheTopOrBottomHalfOfASideMakesItHighOrLow()
    {
        var (world, _, _, q, r, _) = Start();
        int g = world.ColumnTop(q + 2, r);
        Put(world, q + 2, r, g, BlockKind.OakBeam);
        var (dq, dr) = Hex.Neighbors[Hex.South];
        // The bottom half of a side: on the bottom of the space beside it. The top half: in the top quarter of it,
        // kept in the cell above, so its top is level with the beam's (Miller, 0.4.1).
        Assert.Equal((q + 2 + dq, r + dr, g, false), ItemUse.PlatformCell(world, new Pick(q + 2, r, g, (sbyte)Hex.South)));
        Assert.Equal((q + 2 + dq, r + dr, g + 1, true), ItemUse.PlatformCell(world, new Pick(q + 2, r, g, (sbyte)Hex.South, High: true)));
        // On top: on the bottom of the space above.
        Assert.Equal((q + 2, r, g + 1, false), ItemUse.PlatformCell(world, new Pick(q + 2, r, g)));
        // From a high platform's side, the side of the whole space it is in: high again carries on at the same height.
        Put(world, q + 2, r, g + 1, BlockKind.OakPlatform);
        Assert.Equal((q + 2 + dq, r + dr, g + 1, true), ItemUse.PlatformCell(world, new Pick(q + 2, r, g + 1, (sbyte)Hex.South, High: true)));
        Assert.Equal((q + 2 + dq, r + dr, g, false), ItemUse.PlatformCell(world, new Pick(q + 2, r, g + 1, (sbyte)Hex.South)));
        Assert.Null(ItemUse.PlatformCell(world, new Pick(q + 2, r, g + 1, Pick.Floor)));   // no room on top of a high one
        // And from a low one's side, in its own cell.
        var (eq, er) = Hex.Neighbors[Hex.SouthEast];
        Put(world, q + 2 + eq, r + er, g, BlockKind.OakPlatformLow);
        Assert.Equal((q + 2 + 2 * eq, r + 2 * er, g, false), ItemUse.PlatformCell(world, new Pick(q + 2 + eq, r + er, g, (sbyte)Hex.SouthEast)));
        Assert.Equal((q + 2 + eq, r + er, g + 1, false), ItemUse.PlatformCell(world, new Pick(q + 2 + eq, r + er, g, Pick.Floor)));
    }

    [Fact]
    public void ALowPlatformIsAQuarterUpAndWhatStandsOnItToo()
    {
        var (world, s, _, q, r, _) = Start();
        int dq = q + 2, dr = r, g = world.ColumnTop(dq, dr);
        var (cx, cy) = Hex.Center(dq, dr);
        Put(world, dq, dr, g, BlockKind.OakPlatformLow);
        Assert.True(BlockKind.OakPlatformLow.IsPlatform() && BlockKind.OakPlatformLow.IsLowPlatform() && !BlockKind.OakPlatform.IsLowPlatform());
        Assert.Equal(ItemId.OakPlatform, BlockCatalog.Find(BlockKind.OakPlatformLow)!.Item);
        // You stand a quarter up on it, and walk straight on from the ground beside it.
        Assert.Equal(g + 0.25f, PlayerSim.Footing(world, cx, cy, g, SimConfig.StepUp));
        Assert.False(world.BodyBlockedAtPixel(cx, cy, g, SimConfig.BodyRadius, SimConfig.BodyHeight, SimConfig.StepUp));
        // A cot on it stands a quarter up too.
        Put(world, dq, dr, g, BlockKind.SimpleCot0);
        Assert.Equal(g + 0.25f + IslandWorld.CotTop, world.FurnitureBelowAtPixel(cx, cy, g + 1, 0f)!.Value, 3);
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
        inv.Add(ItemId.DriftersHatchet, 1);
        int g = world.ColumnTop(q + 1, r);
        Put(world, q + 1, r, g, BlockKind.OakPlatform);
        var res = ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q + 1, r, g), 0, 1, new[] { s }, new List<EditOp>());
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
        Assert.False(ItemUse.CanPlacePlatformAt(world, s, q, r, top + 1, new[] { s }, BlockKind.OakPlatformLow));
        // Under their feet is fine: a low one they step up onto.
        Assert.True(ItemUse.CanPlacePlatformAt(world, s, q, r, top, new[] { s }, BlockKind.OakPlatformLow));
    }

    [Fact]
    public void APlatformWithATorchInItsCellCanStillBePointedAt()
    {
        var (world, s, inv, q, r, top) = Start();
        inv.Add(ItemId.OakPlatform, 2);
        var edits = new List<EditOp>();
        int aq = q + 2, ar = r, atop = world.ColumnTop(aq, ar);
        Put(world, aq, ar, atop + 1, BlockKind.OakPlatform);
        Put(world, aq, ar, atop + 1, BlockKind.Torch);

        // The torch's own pick is the torch; the platform's middle and outer pieces are the platform.
        var torch = new Pick(aq, ar, atop + 1);
        var middle = new Pick(aq, ar, atop + 1, Pick.Floor);
        var piece = new Pick(aq, ar, atop + 1, 0);
        Assert.Equal(BlockKind.Torch, ItemUse.Picked(world, torch));
        Assert.Equal(BlockKind.OakPlatform, ItemUse.Picked(world, middle));
        Assert.Equal(BlockKind.OakPlatform, ItemUse.Picked(world, piece));
        Assert.True(ItemUse.CanPickUpTorch(world, s, torch));
        Assert.False(ItemUse.CanPickUpTorch(world, s, middle));
        Assert.True(ItemUse.InReach(world, s, middle));

        // Carrying on from an outer piece stays at the platform's height.
        var (dq, dr) = Hex.Neighbors[0];
        Assert.Equal((aq + dq, ar + dr, atop + 1, true), ItemUse.PlatformCell(world, piece with { High = true }));

        // The axe on the middle takes the platform from under the torch, which then has nothing to stand on.
        inv.Add(ItemId.DriftersHatchet, 1);
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, middle, 0, 1, new[] { s }, edits).Outcome);
        Assert.False(world.Edits.FloorAt(aq, ar, atop + 1));
        Assert.Equal(BlockKind.Torch, world.Edits.BlockAt(aq, ar, atop + 1));
        Assert.False(ItemUse.TorchHeld(world, aq, ar, atop + 1, BlockKind.Torch));
    }

    [Fact]
    public void ATorchOnABeamLivesInTheBeamsOwnCell()
    {
        var (world, s, inv, q, r, top) = Start();
        inv.Add(ItemId.Torch, 5);
        inv.Add(ItemId.OakLog, 2);
        inv.Add(ItemId.DriftersHatchet, 1);
        var edits = new List<EditOp>();
        int aq = q + 1, ar = r, atop = world.ColumnTop(aq, ar);
        Put(world, aq, ar, atop, BlockKind.OakBeam);
        var (dq, dr) = Hex.Neighbors[5];

        // Hung on the beam's south side: kept with the beam, and the cell beside it stays empty.
        var south = new Pick(aq, ar, atop, 5);
        Assert.True(ItemUse.WouldActAt(world, ItemId.Torch, s, south, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, south, 0, 1, new[] { s }, edits).Outcome);
        Assert.True(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn5));
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(aq, ar, atop));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(aq + dq, ar + dr, atop));
        // Not a second one on the same side; another side is fine.
        Assert.False(ItemUse.WouldActAt(world, ItemId.Torch, s, south, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, new Pick(aq, ar, atop, 0), 0, 1, new[] { s }, edits).Outcome);
        // So a log can go in the space the torch sticks out over... no: that side would be buried. But a platform can.
        Put(world, aq + dq, ar + dr, atop, BlockKind.OakPlatform);
        Assert.True(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn5));

        // It survives a save: the same blocks come back in the same order.
        var again = new WorldEdits();
        foreach (var op in world.Edits.ToOps()) again.Apply(op);
        Assert.Equal(world.Edits.BlocksIn(aq, ar), again.BlocksIn(aq, ar));

        // Right click takes that torch alone; the axe on the beam's face takes the beam, and the other torch falls off.
        var hung = new Pick(aq, ar, atop, (sbyte)(Pick.HungTorch + 5));
        Assert.Equal(BlockKind.TorchOn5, ItemUse.Picked(world, hung));
        Assert.True(ItemUse.CanPickUpTorch(world, s, hung));
        int had = inv.Count(ItemId.Torch);
        Assert.Equal(UseOutcome.TookBlock, ItemUse.PickUpTorch(world, s, inv, hung, edits).Outcome);
        Assert.Equal(had + 1, inv.Count(ItemId.Torch));
        Assert.False(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn5));
        Assert.True(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn0));
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(aq, ar, atop));

        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, south, 0, 1, new[] { s }, edits).Outcome);
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(aq, ar, atop));
        Assert.True(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn0));
        Assert.Equal(1, ItemUse.BreakLooseTorches(world, aq, ar, edits));
        Assert.False(world.Edits.Has(aq, ar, atop, BlockKind.TorchOn0));
    }

    [Fact]
    public void YouCanBuildOnAPlatformAndPutOneRoundABlock()
    {
        var (world, s, inv, q, r, top) = Start();
        inv.Add(ItemId.OakLog, 5);
        inv.Add(ItemId.Torch, 5);
        var edits = new List<EditOp>();
        int aq = q + 2, ar = r, atop = world.ColumnTop(aq, ar);

        // A platform on the ground, then a log on the platform: both in the one cell.
        Put(world, aq, ar, atop, BlockKind.OakPlatform);
        var onDeck = new Pick(aq, ar, atop);
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakLog, s, onDeck, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, onDeck, 0, 1, new[] { s }, edits).Outcome);
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(aq, ar, atop));
        Assert.True(world.Edits.FloorAt(aq, ar, atop));
        Assert.True(world.IsSolid(aq, ar, atop));

        // A torch stands on a platform too, and comes loose when the platform goes.
        int bq = q + 2, br = r - 1, btop = world.ColumnTop(bq, br);
        Put(world, bq, br, btop + 1, BlockKind.OakPlatform);   // hanging beside nothing in particular: placed directly
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.Torch, s, inv, new Pick(bq, br, btop + 1), 0, 1, new[] { s }, edits).Outcome);
        Assert.Equal(BlockKind.Torch, world.Edits.BlockAt(bq, br, btop + 1));
        Assert.True(ItemUse.TorchHeld(world, bq, br, btop + 1, BlockKind.Torch));

        // A log standing on the ground, then a platform put in round it by pointing at that ground.
        int cq = q - 2, cr = r, ctop = world.ColumnTop(cq, cr);
        Put(world, cq, cr, ctop, BlockKind.OakLog);
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakPlatform, s, inv, new Pick(cq, cr, ctop - 1), 0, 1, new[] { s }, edits).Outcome);
        Assert.True(world.Edits.FloorAt(cq, cr, ctop));
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(cq, cr, ctop));

        // Taking: what stands in the cell goes first, the platform after it.
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, cq, cr, Level: ctop));
        Assert.Equal(BlockKind.OakPlatformLow, world.Edits.BlockAt(cq, cr, ctop));
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, cq, cr, Level: ctop));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(cq, cr, ctop));

        // And the pair survives being written out and read back.
        var copy = new IslandWorld(7);
        foreach (var op in world.Edits.ToOps()) copy.Edits.Apply(op);
        Assert.Equal(BlockKind.OakLog, copy.Edits.BlockAt(aq, ar, atop));
        Assert.True(copy.Edits.FloorAt(aq, ar, atop));
    }
}
