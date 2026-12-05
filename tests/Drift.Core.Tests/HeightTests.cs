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
    public void ABlockIsAWallUntilYouJumpOntoIt()
    {
        var (world, s) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // A log on the hex to the east.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakLog));
        var (bx, _) = Hex.Center(q + 1, r);

        Run(ref s, world, 30, mx: 1);
        Assert.True(s.X < bx - Hex.Width / 2f + 1f, "walked through the block");
        Assert.Equal(0f, s.Z);

        // Jump while walking east: land on top.
        PlayerSim.Step(ref s, new InputFrame(100, 1, 0, true), world);
        for (int i = 0; i < 40 && s.X < bx; i++) PlayerSim.Step(ref s, new InputFrame(101 + i, 1, 0), world);
        Run(ref s, world, 30);
        Assert.Equal((q + 1, r), Hex.FromPixel(s.X, s.Y));
        Assert.Equal(1f, s.Z);
        Assert.True(s.OnGround);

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

        // Not on your own hex, not more than 3 away.
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.OakLog, s, inv, q, r, players, edits).Outcome);
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.OakLog, s, inv, q + 4, r, players, edits).Outcome);
        Assert.Equal(UseOutcome.Placed, ItemUse.Place(world, ItemId.OakLog, s, inv, q + 3, r, players, edits).Outcome);
        Assert.Equal(9, inv.Count(ItemId.OakLog));

        // You can build on any column whose top is within 3 levels of you,
        // so from the ground a stack can reach 4 high.
        for (int i = 0; i < 4; i++)
            Assert.Equal(UseOutcome.Placed, ItemUse.Place(world, ItemId.OakLog, s, inv, q + 2, r, players, edits).Outcome);
        Assert.Equal(4, world.ColumnTop(q + 2, r));
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.OakLog, s, inv, q + 2, r, players, edits).Outcome);

        // Not into the sky, and only with logs in hand.
        var empty = new Inventory();
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.OakLog, s, empty, q + 1, r, players, edits).Outcome);
        Assert.Equal(UseOutcome.Nothing, ItemUse.Place(world, ItemId.SimpleAxe, s, inv, q + 1, r, players, edits).Outcome);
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
        Assert.Equal(1, inv.Count(ItemId.OakLog));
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
        Assert.True(ItemUse.WouldActAt(world, ItemId.SimpleAxe, s, q - 2, r + 1, players));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.UseAt(world, ItemId.SimpleAxe, s, inv, q - 2, r + 1, 0, 1, players, edits).Outcome);
        Assert.Equal(1, inv.Count(ItemId.OakLog));
        Assert.False(ItemUse.WouldActAt(world, ItemId.SimpleAxe, s, q - 2, r + 1, players));

        // Out of reach does nothing; an acorn plants on the selected hex.
        Assert.Equal(UseOutcome.Nothing, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, q + 4, r, 0, 1, players, edits).Outcome);
        Assert.True(ItemUse.WouldActAt(world, ItemId.OakAcorn, s, q, r - 2, players));
        Assert.Equal(UseOutcome.Planted, ItemUse.UseAt(world, ItemId.OakAcorn, s, inv, q, r - 2, 0, 1, players, edits).Outcome);
        Assert.Equal(0, inv.Count(ItemId.OakAcorn));
    }

    [Fact]
    public void BlocksSurviveTheLateJoinReplayAndSnapshotsCarryHeight()
    {
        var world = new IslandWorld(4);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, 3, 4, Data: (byte)BlockKind.OakLog));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, 3, 4, Data: (byte)BlockKind.OakLog));
        var copy = new IslandWorld(4);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(world.Edits.ToOps()))!) copy.Edits.Apply(op);
        Assert.Equal(2, copy.Edits.BlockCount(3, 4));

        var st = PlayerState.SpawnAt(1, 2);
        st.Z = 1.25f; st.VZ = -3f; st.OnGround = false;
        var snap = new Snapshot { Tick = 1, Players = { new PlayerSnapshot(1, 1, st) } };
        Assert.Equal(st, Snapshot.Decode(snap.Encode())!.Players[0].State);
    }
}
