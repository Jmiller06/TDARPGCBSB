using System;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Altar of Serenity at the origin of every world (Miller, 0.4.2).</summary>
public class LandmarkTests
{
    static IslandWorld NewWorld(int seed)
    {
        var world = new IslandWorld(seed);
        Landmarks.Raise(world, Array.Empty<EditOp>());
        return world;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(77)]
    [InlineData(4242)]
    public void ANewWorldHasTheAltarOnItsSpawnHexAndPlayersArriveInFrontOfIt(int seed)
    {
        var world = NewWorld(seed);
        var (q, r) = world.SpawnTile;
        Assert.Equal(0, world.Gen(q, r).Height);
        // Its raised middle: two Aetherite cells with a Cosmium platform on them; a pillar crowned by an Aether Crystal on its corner.
        Assert.Equal(TileKind.Aetherite, world.CellKind(q, r, 0));
        Assert.Equal(TileKind.Aetherite, world.CellKind(q, r, 1));
        Assert.Equal(BlockKind.CosmiumPlatformLow, world.Edits.PlatformAt(q, r, 2));
        Assert.Equal(BlockKind.AetheritePillar, world.Edits.BlockAt(q - 3, r, 3));
        Assert.Equal(BlockKind.AetherCrystal, world.Edits.BlockAt(q - 3, r, 4));
        // Nothing the seed left lies inside it.
        foreach (var (hq, hr) in Landmarks.AltarHexes(world))
            for (int level = -1; level <= 6; level++)
                Assert.NotEqual(BlockKind.Rock, world.Edits.BlockAt(hq, hr, level));

        var arrive = world.ArrivalTile;
        Assert.DoesNotContain(arrive, Landmarks.AltarHexes(world));
        Assert.True(Hex.Center(arrive.Q, arrive.R).Y > Hex.Center(q, r).Y);
        Assert.True(Hex.Distance(arrive.Q, arrive.R, q, r) <= Landmarks.Altar.Radius + 3);

        var host = new HostSim(world, new DayNightClock());
        host.AddPlayer(HostSim.HostId);
        Assert.Equal(arrive, Hex.FromPixel(host.States[HostSim.HostId].X, host.States[HostSim.HostId].Y));
    }

    [Fact]
    public void AnOldSaveGetsTheAltarAndLosesOnlyWhatWasInItsWay()
    {
        var old = new IslandWorld(77);
        var (q, r) = old.SpawnTile;
        old.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakBeam, Level: 3));     // over the altar
        old.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakBeam, Level: 0)); // in it
        old.Edits.Apply(new EditOp(EditKind.DigGround, q + 2, r, Level: -1));                                // under its foot
        old.Edits.Apply(new EditOp(EditKind.DigGround, q + 2, r, Level: -2));                                // deeper: kept
        old.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 8, r, Data: (byte)BlockKind.OakBeam, Level: 0)); // well away: kept
        var save = WorldSave.Capture(old, new DayNightClock());
        var me = PlayerState.SpawnAt(Hex.Center(q, r).X, Hex.Center(q, r).Y);
        save.Players.Add(WorldSave.PlayerOf("Miller", true, me, TestKit.Starter()));

        var loaded = WorldSave.Decode(save.Encode())!;
        var world = loaded.Restore(new DayNightClock(), landmarks: true);

        Assert.Equal(BlockKind.None, world.Edits.BlockAt(q, r, 3));
        Assert.Equal(TileKind.Aetherite, world.CellKind(q + 1, r, 0));
        Assert.NotEqual(BlockKind.OakBeam, world.Edits.BlockAt(q + 1, r, 0));
        Assert.Equal(world.GeneratedCell(q + 2, r, -1), world.CellKind(q + 2, r, -1));
        Assert.Equal(TileKind.Sky, world.CellKind(q + 2, r, -2));
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(q + 8, r, 0));
        Assert.Equal(TileKind.Aetherite, world.CellKind(q, r, 1));

        // Whoever was saved standing where the altar now is comes back in front of it.
        var host = loaded.Players.Single(p => p.IsHost);
        Assert.Equal(world.ArrivalTile, Hex.FromPixel(host.State.X, host.State.Y));
    }

    [Fact]
    public void AWorldThatHasTheAltarKeepsWhatIsBuiltOnIt()
    {
        var world = NewWorld(77);
        var (q, r) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r - 1, Data: (byte)BlockKind.OakBeam, Level: 2));
        var save = WorldSave.Capture(world, new DayNightClock());
        Assert.Equal(save.Edits.Count, Landmarks.WithLandmarks(new IslandWorld(77), save.Edits).Count);

        var back = WorldSave.Decode(save.Encode())!.Restore(new DayNightClock(), landmarks: true);
        Assert.Equal(BlockKind.OakBeam, back.Edits.BlockAt(q + 1, r - 1, 2));
        Assert.Equal(TileKind.Aetherite, back.CellKind(q, r, 1));
    }

    [Fact]
    public void ASaveWithTheOldAltarGetsTheNewOne()
    {
        // The first altar of 0.4.2 had braziers on its pillars; the one Miller made after has Aether Crystals there.
        var world = NewWorld(77);
        var (q, r) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q - 3, r, Data: (byte)BlockKind.AetheriumBrazier1, Level: 4));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 6, r, Data: (byte)BlockKind.OakLog, Level: 0));
        var back = WorldSave.Decode(WorldSave.Capture(world, new DayNightClock()).Encode())!.Restore(new DayNightClock(), landmarks: true);
        Assert.Equal(BlockKind.AetherCrystal, back.Edits.BlockAt(q - 3, r, 4));
        Assert.Equal(BlockKind.OakLog, back.Edits.BlockAt(q + 6, r, 0));
    }

    [Fact]
    public void ACanvasHasNoAltar()
    {
        var canvas = IslandWorld.CreateCanvas();
        Assert.Empty(Landmarks.Raise(canvas, Array.Empty<EditOp>()));
        Assert.Equal(canvas.SpawnTile, canvas.ArrivalTile);
    }
}
