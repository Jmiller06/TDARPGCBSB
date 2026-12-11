using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class SaveTests
{
    [Fact]
    public void AWorldComesBackAsItWasSaved()
    {
        var world = new IslandWorld(77);
        var clock = new DayNightClock();
        clock.Advance(SimConfig.DayLengthSeconds * 2.4f);
        var (q, r) = world.SpawnTile;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakBeam, Level: 3));
        world.Edits.Apply(new EditOp(EditKind.PlantSapling, q - 2, r, 1.5));
        world.Drops.Spawn(ItemId.OakLog, 2, 10f, 20f, 1f);

        var me = PlayerState.SpawnAt(123f, 45f);
        me.Z = 2f; me.Health = 60;
        var inv = TestKit.Starter();
        inv.Add(ItemId.OakBeam, 9);
        var save = WorldSave.Capture(world, clock);
        save.Players.Add(WorldSave.PlayerOf("Miller", true, me, inv));
        save.Players.Add(WorldSave.PlayerOf("Friend", false, PlayerState.SpawnAt(1, 2), TestKit.Starter()));

        var loaded = WorldSave.Decode(save.Encode());
        Assert.NotNull(loaded);
        var clock2 = new DayNightClock();
        var world2 = loaded!.Restore(clock2);

        Assert.Equal(77, world2.Seed);
        Assert.Equal(BlockKind.OakBeam, world2.Edits.BlockAt(q + 1, r, 3));
        Assert.True(world2.Edits.HasSapling(q - 2, r));
        Assert.Equal(1.5, world2.Edits.Saplings[(q - 2, r)]);
        Assert.Equal(world.Drops.All, world2.Drops.All);
        Assert.Equal(clock.TotalDays, clock2.TotalDays);
        Assert.Equal(clock.TimeOfDay, clock2.TimeOfDay);

        var host = loaded.Players.Single(p => p.IsHost);
        Assert.Equal("Miller", host.Name);
        Assert.Equal((123f, 45f, 2f, 60), (host.State.X, host.State.Y, host.State.Z, host.State.Health));
        Assert.Equal(9, host.Inventory.Count(ItemId.OakBeam));
        Assert.Equal("Friend", loaded.Players.Single(p => !p.IsHost).Name);
    }

    [Fact]
    public void APlayerSavedMidFallComesBackAtTheirLastSafeSpot()
    {
        var s = PlayerState.SpawnAt(50f, 60f);
        s.X = 500f; s.Y = 600f; s.Mode = PlayerMode.Falling;
        var saved = WorldSave.PlayerOf("A", true, s, new Inventory());
        Assert.Equal((50f, 60f), (saved.State.X, saved.State.Y));
        var back = WorldSave.Decode(new WorldSave { Seed = 1, Players = { saved } }.Encode())!.Players[0];
        Assert.Equal(PlayerMode.Walking, back.State.Mode);
    }

    [Fact]
    public void JunkIsNotASave()
    {
        Assert.Null(WorldSave.Decode(new byte[0]));
        Assert.Null(WorldSave.Decode(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }));
        var good = new WorldSave { Seed = 5 }.Encode();
        Assert.NotNull(WorldSave.Decode(good));
        Assert.Null(WorldSave.Decode(good.Take(good.Length - 3).ToArray()));
    }

    [Fact]
    public void TheToolbarIsSavedAndAnOlderSaveWithoutOneStillLoads()
    {
        var save = WorldSave.Capture(new IslandWorld(5), new DayNightClock());
        save.Players.Add(WorldSave.PlayerOf("Miller", true, PlayerState.SpawnAt(1, 2), TestKit.Starter()));
        byte[] old = save.Encode();   // no toolbar: nothing after the players
        save.Toolbar = new byte[] { 1, 0, 3, 0, 0, 0, 0, 0, 0, 22, 2 };
        var back = WorldSave.Decode(save.Encode());
        Assert.NotNull(back);
        Assert.Equal(save.Toolbar, back!.Toolbar);
        Assert.Single(back.Players);

        // As written before the toolbar existed: the file stops after the players.
        var before = WorldSave.Decode(old);
        Assert.NotNull(before);
        Assert.Empty(before!.Toolbar);
        Assert.Single(before.Players);
    }
}
