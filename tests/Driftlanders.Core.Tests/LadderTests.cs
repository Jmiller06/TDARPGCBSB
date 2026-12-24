using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Rope Ladders (Miller, 0.4.4): the recipe, hanging them, letting a chain down, climbing, and what holds them up.</summary>
public class LadderTests
{
    const int North = 2, South = 5;

    /// <summary>At the spawn, with a wall of logs <paramref name="high"/> levels tall on the hex to the north.</summary>
    static (IslandWorld World, PlayerState S, Inventory Inv, int Q, int R, int Top) Start(int high = 3, bool wholeWall = true, bool rock = false)
    {
        Assert.Equal((0, -1), Hex.Neighbors[North]);
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        Assert.Equal(top, world.ColumnTop(q, r - 1));
        s.Z = top;
        s.OnGround = true;
        for (int i = wholeWall ? 0 : high - 1; i < high; i++)
            if (rock) world.Edits.Apply(new EditOp(EditKind.FillGround, q, r - 1, Data: (byte)TileKind.Stone, Level: top + i));
            else Put(world, q, r - 1, top + i, BlockKind.OakLog);
        var inv = new Inventory();
        inv.Add(ItemId.RopeLadder, 10);
        return (world, s, inv, q, r, top);
    }

    static void Put(IslandWorld world, int q, int r, int level, BlockKind kind) =>
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));

    static UseOutcome Use(IslandWorld world, PlayerState s, Inventory inv, Pick p) =>
        ItemUse.UseAt(world, ItemId.RopeLadder, s, inv, p, 0, 1, new[] { s }, new List<EditOp>()).Outcome;

    [Fact]
    public void TwoSticksAndFourFiberMakeOne()
    {
        var recipe = RecipeCatalog.Get(65)!;
        Assert.Equal(new ItemStack(ItemId.RopeLadder, 1), recipe.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 4) }, recipe.Inputs);
        Assert.Equal(CraftStation.None, recipe.Station);   // made anywhere (Miller)
        Assert.Equal(84, (int)ItemId.RopeLadder);
        Assert.Equal(new[] { 108, 113 }, new[] { (int)BlockKind.RopeLadder0, (int)BlockKind.RopeLadder5 });
    }

    [Fact]
    public void ItHangsAgainstTheSideYouPickAndTheNextOnesGoUnderIt()
    {
        var (world, s, inv, q, r, top) = Start();
        var face = new Pick(q, r - 1, top + 2, South);
        Assert.Equal(UseOutcome.Placed, Use(world, s, inv, face));
        Assert.Equal(ItemUse.LadderOn(North), world.Edits.BlockAt(q, r, top + 2));
        Assert.False(world.IsSolid(q, r, top + 2));
        // The same spot again, by the face or by the ladder itself: one lower each time, down to the ground.
        Assert.Equal(UseOutcome.Placed, Use(world, s, inv, face));
        Assert.Equal(ItemUse.LadderOn(North), world.Edits.BlockAt(q, r, top + 1));
        Assert.Equal(UseOutcome.Placed, Use(world, s, inv, new Pick(q, r, top + 2)));
        Assert.Equal(ItemUse.LadderOn(North), world.Edits.BlockAt(q, r, top));
        Assert.Equal(7, inv.Count(ItemId.RopeLadder));
        Assert.Equal(UseOutcome.Nothing, Use(world, s, inv, face));
        Assert.Equal(7, inv.Count(ItemId.RopeLadder));
        // Not on a top, and not against nothing.
        Assert.Null(ItemUse.LadderSpot(world, new Pick(q + 2, r, top - 1)));
        Assert.False(ItemUse.LadderHeld(world, q + 2, r, top + 1, ItemUse.LadderOn(North)));
    }

    [Fact]
    public void AChainHangsOnDownPastTheEndOfTheWall()
    {
        // One log up in the air: the ladders under the first hang from it, not from any wall.
        var (world, s, inv, q, r, top) = Start(wholeWall: false);
        var face = new Pick(q, r - 1, top + 2, South);
        for (int i = 0; i < 3; i++) Assert.Equal(UseOutcome.Placed, Use(world, s, inv, face));
        for (int i = 0; i < 3; i++) Assert.True(world.Edits.BlockAt(q, r, top + i).IsLadder());

        // The log goes: the whole chain comes down as items.
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q, r - 1, Level: top + 2));
        var edits = new List<EditOp>();
        Assert.Equal(3, ItemUse.BreakLooseTorches(world, q, r - 1, edits));
        for (int i = 0; i < 3; i++) Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, top + i));
        Assert.Equal(3, world.Drops.All.Where(d => d.Item == ItemId.RopeLadder).Sum(d => d.Count));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WalkingIntoItClimbsItAndYouStepOffAtTheTop(bool rock)
    {
        var (world, s, inv, q, r, top) = Start(rock: rock);
        var face = new Pick(q, r - 1, top + 2, South);
        for (int i = 0; i < 3; i++) Assert.Equal(UseOutcome.Placed, Use(world, s, inv, face));

        float fastest = 0f, last = s.Z;
        for (int i = 1; i <= 90; i++)
        {
            PlayerSim.Step(ref s, new InputFrame(i, 0, -1), world);
            fastest = MathF.Max(fastest, (s.Z - last) / SimConfig.TickSeconds);
            last = s.Z;
            if (s.OnGround && s.Z == top + 3) break;
        }
        Assert.Equal(top + 3f, s.Z);
        Assert.True(s.OnGround);
        Assert.Equal((q, r - 1), Hex.FromPixel(s.X, s.Y));

        // Back over the edge: you slide down it, no faster than a ladder lets you, and you can stop on it by crouching.
        float steepest = 0f;
        bool held = false;
        for (int i = 1; i <= 200 && !(s.OnGround && s.Z == top); i++)
        {
            float before = s.Z;
            bool hold = !s.OnGround && s.Z < top + 2 && s.Z > top + 1.5f;
            PlayerSim.Step(ref s, hold ? new InputFrame(i, 0, 0, false, false, true) : new InputFrame(i, 0, s.OnGround ? 1 : 0), world);
            if (hold && i > 1) { held |= s.Z == before; if (held) s.Z = top + 1.4f; }
            else if (!s.OnGround && s.Z < top + 2.9f) steepest = MathF.Max(steepest, (before - s.Z) / SimConfig.TickSeconds);
        }
        Assert.Equal((float)top, s.Z);
        Assert.True(held, "crouching holds you on the ladder");
        Assert.True(steepest <= SimConfig.LadderSlide + 0.01f, $"slid at {steepest} levels a second");
    }

    [Fact]
    public void WithoutALadderTheWallStopsYou()
    {
        var (world, s, _, _, _, top) = Start();
        for (int i = 1; i <= 90; i++) PlayerSim.Step(ref s, new InputFrame(i, 0, -1), world);
        Assert.Equal((float)top, s.Z);
    }
}
