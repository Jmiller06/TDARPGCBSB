using System;
using System.Collections.Generic;
using System.Linq;
using Drift.Core.Items;
using Drift.Core.Net;
using Drift.Core.Sim;
using Drift.Core.World;
using Xunit;

namespace Drift.Core.Tests;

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

        var heights = new HashSet<int>();
        for (int r = -150; r < 150; r++)
            for (int q = -150; q < 150; q++)
                if (world.IsGround(q, r)) heights.Add(world.NaturalHeight(q, r));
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
        // One log on the hex to the east, and a stack of two on the hex beyond it... then three.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog));
        for (int level = 0; level < 3; level++)
            world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 2, r, Data: (byte)BlockKind.OakLog, Level: level));
        var (bx, _) = Hex.Center(q + 1, r);
        var (wx, _) = Hex.Center(q + 2, r);

        // Walking east steps up onto the single block, then stops at the stack: 3 is two more than 1.
        Run(ref s, world, 60, mx: 1);
        Assert.Equal(1f, s.Z);
        Assert.True(s.OnGround);
        Assert.True(s.X > bx - 4f, "didn't step up onto the block");
        Assert.True(s.X < wx - IslandWorld.BlockRadius - SimConfig.BodyRadius + 0.5f, "walked through the stack");

        // A jump doesn't make the step any taller: 1.3 up from 1 is still short of 3.
        PlayerSim.Step(ref s, new InputFrame(100, 1, 0, true), world);
        Run(ref s, world, 40, mx: 1);
        Assert.Equal(1f, s.Z);

        // Walk back off: drop down without damage.
        Run(ref s, world, 30, mx: -1);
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
        Assert.Equal(UseOutcome.Nothing, Put(1, 0, item: ItemId.SimpleAxe));
    }

    [Fact]
    public void ABridgeCanGoOutOverTheSkyAndBeWalkedOn()
    {
        var world = new IslandWorld(11);
        var (sq, sr) = world.SpawnTile;
        // Walk east along the spawn row to the island's edge.
        int q = sq;
        while (world.IsGround(q + 1, sr)) q++;
        var (ex, ey) = Hex.Center(q, sr);
        var s = PlayerState.SpawnAt(ex, ey);
        s.Z = world.NaturalHeight(q, sr);
        int h = (int)s.Z;
        var inv = new Inventory();
        inv.Add(ItemId.OakLog, 10);
        var edits = new List<EditOp>();

        // Against the island's side, out over the sky: its top is flush with the ground.
        var pick = new Pick(q, sr, h - 1, Side: 0);   // east side of the ground cell
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakLog, s, pick, new[] { s }));
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, pick, 0, 1, new[] { s }, edits).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.UseAt(world, ItemId.OakLog, s, inv, new Pick(q + 1, sr, h - 1, 0), 0, 1, new[] { s }, edits).Outcome);
        Assert.False(world.IsGround(q + 2, sr));
        Assert.Equal(h, world.ColumnTop(q + 2, sr));

        // Walk out onto it: you don't fall.
        var (endX, _) = Hex.Center(q + 2, sr);
        for (int i = 0; i < 60 && s.X < endX; i++) PlayerSim.Step(ref s, new InputFrame(i + 1, 1, 0), world);
        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal((q + 2, sr), Hex.FromPixel(s.X, s.Y));
        Assert.Equal((float)h, s.Z);
        // Keep going past the end: you do.
        bool fell = false;
        for (int i = 0; i < 40 && !fell; i++) { PlayerSim.Step(ref s, new InputFrame(200 + i, 1, 0), world); fell = s.Mode == PlayerMode.Falling; }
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
        // A beam at level 2 (two levels of headroom) to the east; a beam at level 1 to the west.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog, Level: 2));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q - 1, r, Data: (byte)BlockKind.OakLog, Level: 1));
        var start = s;
        var (cx, _) = Hex.Center(q, r);
        Run(ref s, world, 15, mx: 1);
        Assert.True(s.X > cx + Hex.Width, "should pass under the high beam");
        s = start;
        Run(ref s, world, 15, mx: -1);
        var (wx, _) = Hex.Center(q - 1, r);
        Assert.True(s.X > wx + IslandWorld.BlockRadius + SimConfig.BodyRadius - 0.5f, "walked under a one-level gap");
    }

    [Fact]
    public void TheAxeTakesAPlacedLogBack()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog));
        s.FaceX = 1; s.FaceY = 0;
        s.X += 6; // reach lands in the next hex
        var inv = Inventory.Starter();
        var result = ItemUse.Use(world, ItemId.SimpleAxe, s, inv, 0, 1, new List<EditOp>());
        Assert.Equal(UseOutcome.TookBlock, result.Outcome);
        Assert.Equal(0, world.Edits.BlockCount(q + 1, r));
        // The log drops where the block stood, to be picked up.
        Assert.Equal(0, inv.Count(ItemId.OakLog));
        Assert.Equal(ItemId.OakLog, Assert.Single(world.Drops.All).Item);
    }

    [Fact]
    public void ToolsWorkOnTheMouseSelectedHex()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        var players = new[] { s };
        var edits = new List<EditOp>();
        var inv = Inventory.Starter();
        inv.Add(ItemId.OakAcorn, 1);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q - 2, r + 1, Data: (byte)BlockKind.OakLog));

        // The axe takes a block back from a selected hex, whichever way you face.
        Assert.True(ItemUse.WouldActAt(world, ItemId.SimpleAxe, s, new Pick(q - 2, r + 1, 0), players));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, new Pick(q - 2, r + 1, 0), 0, 1, players, edits).Outcome);
        Assert.Single(world.Drops.All);
        Assert.False(ItemUse.WouldActAt(world, ItemId.SimpleAxe, s, new Pick(q - 2, r + 1, 0), players));

        // Out of reach does nothing; an acorn plants on the selected hex.
        Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, new Pick(q + 4, r, -1), 0, 1, players, edits).Outcome);
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakAcorn, s, new Pick(q, r - 2, -1), players));
        Assert.Equal(UseOutcome.Planted, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, new Pick(q, r - 2, -1), 0, 1, players, edits).Outcome);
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
}
