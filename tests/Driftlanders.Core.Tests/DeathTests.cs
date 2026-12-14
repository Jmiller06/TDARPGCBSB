using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Dying (0.2.4): you lie where you fell until you pick where to respawn, at the origin or the cot you last slept on.</summary>
public class DeathTests
{
    /// <summary>A host at midday with player 1, a cot one hex east of the spawn and one two hexes north-east.</summary>
    static HostSim Host(out int q, out int r, out int top)
    {
        var world = new IslandWorld(7);
        var host = new HostSim(world, new DayNightClock(0.9f));
        (q, r) = world.SpawnTile;
        top = world.ColumnTop(q, r);
        host.AddPlayer(HostSim.HostId);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.SimpleCot0, Level: top));
        return host;
    }

    static void Run(HostSim host, float seconds, float moveX = 0)
    {
        for (int i = 0; i < seconds * SimConfig.TicksPerSecond; i++) host.Step(moveX, 0, false, clockScale: 0f);
    }

    static void Kill(HostSim host, int id = HostSim.HostId)
    {
        var s = host.States[id];
        PlayerSim.Die(ref s);
        host.SetState(id, s);
    }

    [Fact]
    public void SleepingOnACotMakesItYourSpawnPoint()
    {
        var host = Host(out int q, out int r, out int top);
        Assert.False(host.States[1].HasSpawn);
        host.Sleep(HostSim.HostId, q + 1, r, top);
        var s = host.States[1];
        Assert.True(s.HasSpawn);
        Assert.Equal((q + 1, r, top), (s.SpawnQ, s.SpawnR, s.SpawnLevel));
    }

    [Fact]
    public void DeadYouStayDownWhateverYouPressUntilYouRespawn()
    {
        var host = Host(out _, out _, out _);
        Kill(host);
        var at = host.States[1];
        Run(host, 3f, moveX: 1);
        Assert.Equal(PlayerMode.Dead, host.States[1].Mode);
        Assert.Equal(at.X, host.States[1].X);
        Assert.Equal(3f, host.States[1].FallTime, 1);   // the clock the swoon and the death screen run on
        // Nothing comes after you, and you can't use anything.
        host.InventoryOf(1)!.Add(ItemId.OakLog, 1);
        Assert.Equal(default, ItemUse.Use(host.World, ItemId.OakLog, host.States[1], host.InventoryOf(1)!, 0, 1, new()));
    }

    [Fact]
    public void RespawnAtTheOriginOrAtTheCot()
    {
        var host = Host(out int q, out int r, out int top);
        host.Sleep(HostSim.HostId, q + 1, r, top);
        Run(host, 0.2f, moveX: 1);   // up again
        Assert.Equal(PlayerMode.Walking, host.States[1].Mode);

        Kill(host);
        host.Respawn(HostSim.HostId, atCot: true);
        var s = host.States[1];
        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal(SimConfig.MaxHealth, s.Health);
        Assert.Equal((q + 1, r), Hex.FromPixel(s.X, s.Y));
        Assert.Equal(top + IslandWorld.CotTop, s.Z, 3);
        Assert.True(s.HasSpawn);   // still yours for next time

        Kill(host);
        host.Respawn(HostSim.HostId, atCot: false);
        s = host.States[1];
        Assert.Equal(host.World.SpawnTile, Hex.FromPixel(s.X, s.Y));
        Assert.True(s.HasSpawn);

        // Asking to respawn when you aren't dead does nothing.
        var before = host.States[1];
        host.Respawn(HostSim.HostId, atCot: true);
        Assert.Equal(before.X, host.States[1].X);
    }

    [Fact]
    public void ACotThatIsGoneIsNoLongerASpawnPoint()
    {
        var host = Host(out int q, out int r, out int top);
        host.Sleep(HostSim.HostId, q + 1, r, top);
        Run(host, 0.2f, moveX: 1);
        host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q + 1, r, Level: top));
        Run(host, 0.1f);
        Assert.False(host.States[1].HasSpawn);
        // And asking for it anyway brings you back at the origin.
        Kill(host);
        host.Respawn(HostSim.HostId, atCot: true);
        Assert.Equal(host.World.SpawnTile, Hex.FromPixel(host.States[1].X, host.States[1].Y));
    }

    [Fact]
    public void ACounterBlowThatTakesYourLastHealthKillsYouWhereYouStand()
    {
        var host = Host(out _, out _, out _);
        var s = host.States[1];
        s.Health = 1;
        host.SetState(1, s);
        // A Doom Dropper landing on you.
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 1000f;
        Assert.True(host.World.Mobs.DropOn(host.World, 1, host.States[1]));
        Run(host, 5.5f);
        Assert.Equal(PlayerMode.Dead, host.States[1].Mode);
        Assert.Equal(0, host.States[1].Health);
    }

    [Fact]
    public void TheSpawnPointIsSavedAndADeadPlayerIsSavedBackOnTheirFeet()
    {
        var host = Host(out int q, out int r, out int top);
        host.SetHostName("Miller");
        host.AddPlayer(2); host.Hello(2, "Robin");
        host.Sleep(HostSim.HostId, q + 1, r, top);
        Run(host, 0.2f, moveX: 1);
        Kill(host);

        var save = WorldSave.Decode(host.ToSave().Encode())!;
        var me = save.Players.Single(p => p.IsHost).State;
        Assert.True(me.HasSpawn);
        Assert.Equal((q + 1, r, top), (me.SpawnQ, me.SpawnR, me.SpawnLevel));
        Assert.Equal(PlayerMode.Walking, me.Mode);
        Assert.Equal(SimConfig.MaxHealth, me.Health);
        Assert.Equal((q + 1, r), Hex.FromPixel(me.X, me.Y));   // back at their cot
        Assert.False(save.Players.Single(p => p.Name == "Robin").State.HasSpawn);

        // Someone who leaves keeps theirs for when they come back.
        host.Sleep(2, q + 1, r, top);
        host.RemovePlayer(2);
        host.AddPlayer(3);
        host.Hello(3, "Robin");
        Assert.True(host.States[3].HasSpawn);
    }

    [Fact]
    public void ASaveWithoutSpawnPointsIsByteForByteWhatItWas()
    {
        var host = Host(out _, out _, out _);
        host.SetHostName("Miller");
        var save = host.ToSave();
        var bytes = save.Encode();
        var s = save.Players[0].State;
        s.HasSpawn = true; s.SpawnQ = 4; s.SpawnR = -2; s.SpawnLevel = 1;
        save.Players[0] = save.Players[0] with { State = s };
        var withSpawn = save.Encode();
        Assert.Equal(bytes, withSpawn[..bytes.Length]);   // the spawn points only add a tail
        Assert.Equal(bytes.Length + 4 + 4 + 16, withSpawn.Length);   // an empty toolbar, then one spawn point
    }

    [Fact]
    public void RespawnGoesOverTheWireAndSnapshotsSayWhetherYouHaveACot()
    {
        foreach (bool cot in new[] { true, false })
        {
            var m = new RespawnMsg(cot);
            Assert.Equal((byte)Msg.Respawn, m.Encode()[0]);
            Assert.Equal(m, RespawnMsg.Decode(m.Encode()[1..]));
        }
        var s = PlayerState.SpawnAt(10, 20);
        PlayerSim.Die(ref s);
        s.HasSpawn = true;
        var back = Snapshot.Decode(new Snapshot { Tick = 1, Players = { new PlayerSnapshot(2, 0, s) } }.Encode())!.Players[0].State;
        Assert.Equal(PlayerMode.Dead, back.Mode);
        Assert.True(back.HasSpawn);
    }
}
