using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Sprinting (Shift) and crouching (Ctrl), Miller's 0.2.2 ask.</summary>
public class SprintCrouchTests
{
    static (IslandWorld, PlayerState) AtSpawn()
    {
        var world = new IslandWorld(11);
        var (q, r) = world.SpawnTile;
        var (x, y) = Hex.Center(q, r);
        return (world, PlayerState.SpawnAt(x, y));
    }

    static void Run(ref PlayerState s, IslandWorld w, int ticks, float mx, float my, bool sprint = false, bool crouch = false, bool jumpFirst = false)
    {
        for (int i = 0; i < ticks; i++) PlayerSim.Step(ref s, new InputFrame(i + 1, mx, my, jumpFirst && i == 0, sprint, crouch), w);
    }

    [Fact]
    public void SprintIsHalfAgainAsFastAndCrouchingHalfAsFast()
    {
        var (world, start) = AtSpawn();
        var walk = start; Run(ref walk, world, 10, 1, 0);
        var run = start; Run(ref run, world, 10, 1, 0, sprint: true);
        var low = start; Run(ref low, world, 10, 1, 0, crouch: true);
        float w = walk.X - start.X, r = run.X - start.X, c = low.X - start.X;
        Assert.InRange(r / w, 1.45f, 1.55f);
        Assert.InRange(c / w, 0.45f, 0.55f);
        Assert.True(run.Sprinting);
        Assert.True(low.Crouched);
        Assert.False(low.Sprinting);   // crouching wins over Shift
    }

    [Fact]
    public void ARunningJumpGoesFurther()
    {
        var (world, start) = AtSpawn();
        float Air(bool sprint)
        {
            var s = start;
            PlayerSim.Step(ref s, new InputFrame(1, 0, -1, true, sprint), world);
            float from = s.Y;
            int i = 2;
            while (!s.OnGround && i < 60) PlayerSim.Step(ref s, new InputFrame(i++, 0, -1, false, sprint), world);
            return from - s.Y;
        }
        Assert.InRange(Air(true) / Air(false), 1.4f, 1.6f);

        // Letting go of Shift in mid air doesn't cut the jump short: the pace is set on take-off.
        var t = start;
        PlayerSim.Step(ref t, new InputFrame(1, 0, -1, true, true), world);
        PlayerSim.Step(ref t, new InputFrame(2, 0, -1, false, false), world);
        Assert.True(t.Sprinting);
    }

    [Fact]
    public void CrouchingGetsYouThroughAOneBlockGapAndYouStayDownUnderIt()
    {
        var (world, start) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // A beam at level 1 to the north: a one-level gap under it.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r - 1, Data: (byte)BlockKind.OakLog, Level: 1));
        var (_, gapY) = Hex.Center(q, r - 1);

        var stand = start;
        Run(ref stand, world, 30, 0, -1);
        Assert.True(stand.Y > gapY + IslandWorld.BlockRadius, "standing, you don't fit under");

        var low = start;
        Run(ref low, world, 14, 0, -1, crouch: true);
        // Under the beam now (or nearly). Let go of Ctrl right under it: no room to stand, so you stay down.
        while (low.Y > gapY + 1) PlayerSim.Step(ref low, new InputFrame(99, 0, -1, false, false, true), world);
        PlayerSim.Step(ref low, new InputFrame(100, 0, 0), world);
        Assert.True(low.Crouched, "no room to stand under the beam");
        // Jumping does nothing while crouched under something.
        PlayerSim.Step(ref low, new InputFrame(101, 0, 0, true), world);
        Assert.True(low.OnGround);
        // Keep going without Ctrl: still crouched until clear of the beam, then up again.
        Run(ref low, world, 40, 0, -1);
        Assert.True(low.Y < gapY - Hex.Width / 2, "came out the far side");
        Assert.False(low.Crouched);
    }

    [Fact]
    public void YouCanJumpFromACrouchInTheOpenAndPutABlockUnderYourFeet()
    {
        var (world, s) = AtSpawn();
        PlayerSim.Step(ref s, new InputFrame(1, 0, 0, false, false, true), world);
        Assert.True(s.Crouched);
        float ground = s.Z;
        PlayerSim.Step(ref s, new InputFrame(2, 0, 0, true, false, true), world);
        Assert.False(s.OnGround);                                   // Miller, 0.2.4: jump while crouching
        // In the air, what Ctrl aims at is the top of the ground under you; at the top of the jump a block fits there.
        var under = ItemUse.UnderFeet(world, s);
        Assert.Equal(new Pick(world.SpawnTile.Q, world.SpawnTile.R, (int)ground - 1), under);
        bool fitted = false;
        for (int i = 3; i < 60 && !s.OnGround; i++)
        {
            PlayerSim.Step(ref s, new InputFrame(i, 0, 0, false, false, true), world);
            var cell = under!.Value.PlaceCell;
            if (ItemUse.CanPlaceAt(world, s, cell.Q, cell.R, cell.Level, new[] { s })) fitted = true;
        }
        Assert.True(fitted, "a block fits under your feet near the top of a jump");
    }

    [Fact]
    public void CrouchedYouKeepToYourLevel()
    {
        var (world, start) = AtSpawn();
        var (q, r) = world.SpawnTile;
        // A block to the south, a dug pit (one level down) to the north.
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r + 1, Data: (byte)BlockKind.OakLog));
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r - 1, Level: -1));

        // Standing, you step up onto the block and drop into the pit.
        var up = start; Run(ref up, world, 60, 0, 1);
        Assert.Equal(1f, up.Z);
        var down = start;
        float lowest = 0;
        for (int i = 0; i < 60; i++) { PlayerSim.Step(ref down, new InputFrame(i + 1, 0, -1), world); lowest = MathF.Min(lowest, down.Z); }
        Assert.Equal(-1f, lowest);

        // Crouched, you stop at both edges and stay at level 0.
        var (_, cy) = Hex.Center(q, r);
        var low = start; Run(ref low, world, 60, 0, 1, crouch: true);
        Assert.Equal(0f, low.Z);
        Assert.True(low.OnGround);
        Assert.True(low.Y > cy + 2f, "should still walk up to the block");
        low = start; Run(ref low, world, 60, 0, -1, crouch: true);
        Assert.Equal(0f, low.Z);
        Assert.True(low.OnGround);
        Assert.True(low.Y < cy - 2f, "should still walk up to the pit's edge");

        // At the pit's edge, letting go of Ctrl and walking on drops you in.
        lowest = 0;
        for (int i = 0; i < 20; i++) { PlayerSim.Step(ref low, new InputFrame(i + 1, 0, -1), world); lowest = MathF.Min(lowest, low.Z); }
        Assert.True(lowest < -0.5f);
    }

    [Fact]
    public void SprintAndCrouchGoOverTheWire()
    {
        var frames = new[] { new InputFrame(5, 0.5f, -1f, true, true, false), new InputFrame(6, 0f, 1f, false, false, true) };
        var back = InputsMsg.Decode(new InputsMsg(frames).Encode()[1..])!.Value.Frames;
        Assert.Equal(frames, back);

        var s = PlayerState.SpawnAt(1, 2);
        s.Crouched = true;
        var snap = new Snapshot { Tick = 3, Players = new() { new PlayerSnapshot(1, 0, s) } };
        var got = Snapshot.Decode(snap.Encode())!.Players[0].State;
        Assert.True(got.Crouched);
        Assert.False(got.Sprinting);
    }
}
