using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class HeightTests
{
    static (IslandWorld, PlayerState) AtSpawn(int seed = 11)
    {
        var world = new IslandWorld(seed);
        var (q, r) = world.SpawnTile;
        var (x, y) = Hex.Center(q, r);
        return (world, PlayerState.SpawnAt(x, y));
    }

    static void Run(ref PlayerState s, IslandWorld w, int ticks, float mx = 0, float my = 0, bool jump = false)
    {
        for (int i = 0; i < ticks; i++) PlayerSim.Step(ref s, new InputFrame(i + 1, mx, my, jump && i == 0), w);
    }

    [Fact]
    public void SpawnAreaIsFlatAndTerrainHasGentleHeights()
    {
        var world = new IslandWorld(21);
        var (sq, sr) = world.SpawnTile;
        for (int r = sr - 5; r <= sr + 5; r++)
            for (int q = sq - 5; q <= sq + 5; q++)
                if (Hex.Distance(q, r, sq, sr) <= IslandWorld.SpawnClearing) Assert.Equal(0, world.NaturalHeight(q, r));

        // Sky Meadows (the starting island and its neighbours) roll gently; Rocky islands (0.3.3) have crags.
        var heights = new HashSet<int>();
        for (int r = -150; r < 150; r++)
            for (int q = -150; q < 150; q++)
                if (world.IsGround(q, r) && world.Gen(q, r).Biome == Biome.SkyMeadows) heights.Add(world.NaturalHeight(q, r));
        Assert.Equal(new[] { 0, 1, 2 }, heights.OrderBy(h => h));
    }

    [Fact]
    public void JumpPeaksALittleAboveOneBlock()
    {
        var (world, s) = AtSpawn();
        float peak = 0;
        PlayerSim.Step(ref s, new InputFrame(1, 0, 0, true), world);
        for (int i = 0; i < 60; i++)
        {
            PlayerSim.Step(ref s, new InputFrame(i + 2, 0, 0), world);
            peak = System.MathF.Max(peak, s.Z);
        }
        Assert.InRange(peak, 1.1f, 1.45f);
        Assert.True(s.OnGround);
        Assert.Equal(0f, s.Z);
    }

    [Fact]
    public void YouWalkUpOneBlockButTwoIsAWall()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // One log on the hex to the south, and a stack of two on the hex beyond it... then three.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog));
        for (int level = 0; level < 3; level++)
            world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 2, Data: (byte)BlockKind.OakLog, Level: level));
        var (_, bx) = Hex.Center(q, r + 1);
        var (_, wx) = Hex.Center(q, r + 2);

        // Walking south steps up onto the single block, then stops at the stack: 3 is two more than 1.
        Run(ref s, world, 60, my: 1);
        Assert.Equal(1f, s.Z);
        Assert.True(s.OnGround);
        Assert.True(s.Y > bx - 4f, "didn't step up onto the block");
        Assert.True(s.Y < wx - IslandWorld.BlockRadius - SimConfig.BodyRadius + 0.5f, "walked through the stack");

        // A jump doesn't make the step any taller: 1.3 up from 1 is still short of 3.
        PlayerSim.Step(ref s, new InputFrame(100, 0, 1, true), world);
        Run(ref s, world, 40, my: 1);
        Assert.Equal(1f, s.Z);

        // Walk back off: drop down without damage.
        Run(ref s, world, 30, my: -1);
        Assert.Equal(0f, s.Z);
        Assert.Equal(SimConfig.MaxHealth, s.Health);
    }

    [Fact]
    public void PlacingFollowsTheRangeRules()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        var inv = new Inventory();
        inv.Add(ItemId.OakLog, 10);
        var edits = new List<EditOp>();
        var players = new[] { s };
        // (Whatever the seed left lying on these tiles, a rock or a Grub Root, is cleared off first.)
        for (int dq = 2; dq <= 4; dq++)
            if (world.Edits.BlockAt(q + dq, r, 0) != BlockKind.None) world.Edits.Apply(new EditOp(EditKind.RemoveBlock, q + dq, r, Level: 0));
        UseOutcome Put(int dq, int level, Inventory? i = null, ItemId item = ItemId.OakLog) =>
            ItemUse.Place(world, item, s, i ?? inv, q + dq, r, level, players, edits).Outcome;

        // Not inside yourself, not more than 3 away.
        Assert.Equal(UseOutcome.Nothing, Put(0, 0));
        Assert.Equal(UseOutcome.Nothing, Put(4, 0));
        Assert.Equal(UseOutcome.Placed, Put(3, 0));
        Assert.Equal(9, inv.Count(ItemId.OakLog));

        // Up to 3 levels above your feet, so from the ground a stack can reach 4 high.
        for (int level = 0; level < 4; level++) Assert.Equal(UseOutcome.Placed, Put(2, level));
        Assert.Equal(4, world.ColumnTop(q + 2, r));
        Assert.Equal(UseOutcome.Nothing, Put(2, 4));

        // Blocks need something to rest against: not floating free, but beside another block is fine.
        Assert.Equal(UseOutcome.Placed, Put(1, 3));
        Assert.Equal(BlockKind.OakLog, world.Edits.BlockAt(q + 1, r, 3));
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.OakLog, s, inv, q - 2, r - 1, 2, players, edits).Outcome);

        // Only with logs in hand.
        Assert.Equal(UseOutcome.Nothing, Put(1, 0, new Inventory()));
        Assert.Equal(UseOutcome.Nothing, Put(1, 0, item: ItemId.DriftersHatchet));
    }

    [Fact]
    public void ABridgeCanGoOutOverTheSkyAndBeWalkedOn()
    {
        var world = new IslandWorld(11);
        var (sq, sr) = world.SpawnTile;
        // Walk south along the spawn column to the island's edge.
        int r = sr;
        while (world.IsGround(sq, r + 1)) r++;
        var (ex, ey) = Hex.Center(sq, r);
        var s = PlayerState.SpawnAt(ex, ey);
        s.Z = world.NaturalHeight(sq, r);
        int h = (int)s.Z;
        var inv = new Inventory();
        inv.Add(ItemId.OakLog, 10);
        var edits = new List<EditOp>();

        // Against the island's side, out over the sky: its top is flush with the ground.
        var pick = new Pick(sq, r, h - 1, Side: 5);   // south side of the ground cell
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakLog, s, pick, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, pick, 0, 1, new[] { s }, edits).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, new Pick(sq, r + 1, h - 1, 5), 0, 1, new[] { s }, edits).Outcome);
        Assert.False(world.IsGround(sq, r + 2));
        Assert.Equal(h, world.ColumnTop(sq, r + 2));

        // Walk out onto it: you don't fall.
        var (_, endY) = Hex.Center(sq, r + 2);
        for (int i = 0; i < 60 && s.Y < endY; i++) PlayerSim.Step(ref s, new InputFrame(i + 1, 0, 1), world);
        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal((sq, r + 2), Hex.FromPixel(s.X, s.Y));
        Assert.Equal((float)h, s.Z);
        // Keep going past the end: you do.
        bool fell = false;
        for (int i = 0; i < 40 && !fell; i++) { PlayerSim.Step(ref s, new InputFrame(200 + i, 0, 1), world); fell = s.Mode == PlayerMode.Falling; }
        Assert.True(fell);
    }

    [Fact]
    public void LogsAreThinPostsYouCanWalkBetweenAndAlongTheTopsOf()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // Two posts side by side.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r - 1, Data: (byte)BlockKind.OakLog));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog));
        var (ax, ay) = Hex.Center(q + 1, r - 1);
        var (bx, by) = Hex.Center(q + 1, r);
        float mx = (ax + bx) / 2, my = (ay + by) / 2;
        float px = -(by - ay), py = bx - ax;
        float len = MathF.Sqrt(px * px + py * py); px /= len; py /= len;

        // Walk through the gap between them on the ground.
        s.X = mx - px * 12; s.Y = my - py * 12;
        Run(ref s, world, 15, mx: px, my: py);
        Assert.True((s.X - mx) * px + (s.Y - my) * py > 8, "couldn't walk between the posts");
        Assert.Equal(0f, s.Z);

        // On top, the gap between neighbouring posts holds you up.
        s.X = mx; s.Y = my; s.Z = 1; s.OnGround = true; s.VZ = 0;
        Run(ref s, world, 10);
        Assert.Equal(1f, s.Z);
    }

    [Fact]
    public void YouCanWalkUnderABlockWithRoomButNotALowOne()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // A beam at level 2 (two levels of headroom) to the south; a beam at level 1 to the north.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog, Level: 2));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r - 1, Data: (byte)BlockKind.OakLog, Level: 1));
        var start = s;
        var (_, cx) = Hex.Center(q, r);
        Run(ref s, world, 15, my: 1);
        Assert.True(s.Y > cx + Hex.Width, "should pass under the high beam");
        s = start;
        Run(ref s, world, 15, my: -1);
        var (_, wx) = Hex.Center(q, r - 1);
        Assert.True(s.Y > wx + IslandWorld.BlockRadius + SimConfig.BodyRadius - 0.5f, "walked under a one-level gap");
    }

    [Fact]
    public void TheAxeTakesAPlacedLogBack()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog));
        s.FaceX = 1; s.FaceY = 0;
        s.X += 6; // reach lands in the next hex
        var inv = TestKit.Starter();
        // Only once it is picked (Miller, 0.3.3): swung at the air in front of it, it stays.
        Assert.Equal(UseOutcome.Nothing, ItemUse.Use(world, ItemId.DriftersHatchet, s, inv, 0, 1, new List<EditOp>()).Outcome);
        Assert.True(world.Edits.BlockAt(q + 1, r, 0).IsSolid());
        var result = ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q + 1, r, 0), 0, 1, new[] { s }, new List<EditOp>());
        Assert.Equal(UseOutcome.TookBlock, result.Outcome);
        Assert.False(world.Edits.BlockAt(q + 1, r, 0).IsSolid());
        // The log drops where the block stood, to be picked up.
        Assert.Equal(0, inv.Count(ItemId.OakLog));
        Assert.Equal(ItemId.OakLog, Assert.Single(world.Drops.All).Item);
    }

    [Fact]
    public void AShovelOrPickaxeWithNothingPickedDigsNothing()
    {
        // Miller (0.3.3): tools break only what is picked.
        var (world, s) = AtSpawn();
        var inv = TestKit.Starter();
        int before = world.Edits.Version;
        foreach (var tool in new[] { ItemId.SimpleShovel, ItemId.SimplePickaxe })
            Assert.Equal(UseOutcome.Nothing, ItemUse.Use(world, tool, s, inv, 0, 1, new List<EditOp>()).Outcome);
        Assert.Equal(before, world.Edits.Version);
    }

    [Fact]
    public void ToolsWorkOnTheMouseSelectedHex()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        var players = new[] { s };
        var edits = new List<EditOp>();
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakAcorn, 1);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q - 2, r + 1, Data: (byte)BlockKind.OakLog));

        // The axe takes a block back from a selected hex, whichever way you face.
        Assert.True(ItemUse.WouldActAt(world, ItemId.DriftersHatchet, s, new Pick(q - 2, r + 1, 0), players));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.DriftersHatchet, s, inv, new Pick(q - 2, r + 1, 0), 0, 1, players, edits).Outcome);
        Assert.Single(world.Drops.All);
        Assert.False(ItemUse.WouldActAt(world, ItemId.DriftersHatchet, s, new Pick(q - 2, r + 1, 0), players));

        // Out of reach does nothing; an acorn plants on the selected hex.
        Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, new Pick(q + 4, r, -1), 0, 1, players, edits).Outcome);
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakAcorn, s, new Pick(q + 1, r - 2, -1), players));
        Assert.Equal(UseOutcome.Planted, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, new Pick(q + 1, r - 2, -1), 0, 1, players, edits).Outcome);
        Assert.Equal(0, inv.Count(ItemId.OakAcorn));
    }

    [Fact]
    public void BlocksSurviveTheLateJoinReplayAndSnapshotsCarryHeight()
    {
        var world = new IslandWorld(4);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, 3, 4, Data: (byte)BlockKind.OakLog));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, 3, 4, Data: (byte)BlockKind.OakLog, Level: 5));
        var copy = new IslandWorld(4);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(2, copy.Edits.BlockCount(3, 4));
        Assert.Equal(BlockKind.OakLog, copy.Edits.BlockAt(3, 4, 5));

        var st = PlayerState.SpawnAt(1, 2);
        st.Z = 1.25f; st.VZ = -3f; st.OnGround = false;
        var snap = new Snapshot { Tick = 1, Players = { new PlayerSnapshot(1, 1, st) } };
        Assert.Equal(st, Snapshot.Decode(snap.Encode())!.Players[0].State);
    }

    [Fact]
    public void WalkingIntoAStackOfBlocksDoesNotClimbIt()
    {
        foreach (int tall in new[] { 2, 3 })
        {
            var (world, start) = AtSpawn();
            var (q, r) = world.SpawnTile;
            for (int level = 0; level < tall; level++)
                world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog, Level: level));
            // Straight at it, and brushing past either side of the post: never lifted off the ground.
            foreach (float mx in new[] { 0f, 0.35f, -0.35f })
            {
                var s = start;
                var (_, postY) = Hex.Center(q, r + 1);
                for (int i = 0; i < 90 && s.Y < postY + 9f; i++)
                {
                    PlayerSim.Step(ref s, new InputFrame(i + 1, mx, 1), world);
                    Assert.True(s.Z <= 0f, $"lifted to {s.Z} by a stack of {tall}");
                }
            }
        }
        // A single block is still a step.
        var (w1, s1) = AtSpawn();
        var (q1, r1) = w1.SpawnTile;
        w1.Edits.Apply(new EditOp(EditKind.PlaceBlock, q1, r1 + 1, Data: (byte)BlockKind.OakLog));
        for (int i = 0; i < 60 && s1.Z < 1f; i++) PlayerSim.Step(ref s1, new InputFrame(i + 1, 0, 1), w1);
        Assert.Equal(1f, s1.Z);
    }
}
