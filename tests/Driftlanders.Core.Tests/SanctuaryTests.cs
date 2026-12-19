using System;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Altar of Serenity is a sanctuary (Miller, 0.4.3): nobody is hurt on it, hostile creatures keep off it, no Doom Dropper comes.</summary>
public class SanctuaryTests
{
    static HostSim NewHost(float time = 0f, bool altar = true)
    {
        var world = new IslandWorld(42);
        if (altar) Landmarks.Raise(world, Array.Empty<EditOp>());
        var host = new HostSim(world, new DayNightClock(time));
        host.AddPlayer(HostSim.HostId);
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 1000f;
        host.World.Mobs.GrablinsOut = false;
        return host;
    }

    /// <summary>Puts the player on the altar's lower step, south-west of the middle.</summary>
    static PlayerState OnAltar(HostSim host)
    {
        var (q, r) = host.World.SpawnTile;
        var (x, y) = Hex.Center(q - 2, r + 1);
        var s = host.States[1];
        s.X = x; s.Y = y; s.Z = host.World.FloorBelowAtPixel(x, y, 10f);
        s.SafeX = x; s.SafeY = y;
        host.SetState(1, s);
        return s;
    }

    static void Run(HostSim host, float seconds)
    {
        for (int i = 0; i < (int)MathF.Ceiling(seconds / SimConfig.TickSeconds); i++)
        {
            host.Now += SimConfig.TickSeconds;
            host.Step(0, 0, false, clockScale: 0f);
        }
    }

    [Fact]
    public void TheAltarsHexesAreTheSanctuaryAndNothingElseIs()
    {
        var host = NewHost();
        var s = OnAltar(host);
        Assert.True(s.Z >= 1f);
        Assert.True(Landmarks.Shelters(host.World, s));
        var (aq, ar) = host.World.ArrivalTile;
        var (ax, ay) = Hex.Center(aq, ar);
        Assert.False(Landmarks.Shelters(host.World, ax, ay, host.World.FloorBelowAtPixel(ax, ay, 10f)));
        // Under it, in a tunnel, is not on it.
        Assert.False(Landmarks.Shelters(host.World, s.X, s.Y, -2f));
        var bare = NewHost(altar: false);
        Assert.False(Landmarks.Shelters(bare.World, s.X, s.Y, s.Z));
    }

    [Fact]
    public void NobodyIsHurtOnTheAltar()
    {
        var host = NewHost();
        OnAltar(host);
        Assert.Equal(0, host.Blocked(1, 25));
        var s = host.States[1];
        host.SetState(1, s with { X = s.X + 200f });
        Assert.Equal(25, host.Blocked(1, 25));
    }

    [Fact]
    public void NoDoomDropperComesForSomeoneOnTheAltar()
    {
        var host = NewHost();
        var s = OnAltar(host);
        Assert.False(host.World.Mobs.DropOn(host.World, 1, s));
        var (aq, ar) = host.World.ArrivalTile;
        var (ax, ay) = Hex.Center(aq, ar);
        var off = s with { X = ax, Y = ay, Z = host.World.FloorBelowAtPixel(ax, ay, 10f) };
        Assert.True(host.World.Mobs.DropOn(host.World, 1, off));
    }

    [Fact]
    public void AGrablinWontSetFootOnTheAltarNorHurtSomeoneOnIt()
    {
        var host = NewHost();
        var s = OnAltar(host);
        // Just off the altar, as near the player as can be, stalking them.
        var hexes = Landmarks.AltarHexes(host.World);
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        var (gq, gr) = Enumerable.Range(-8, 17).SelectMany(dq => Enumerable.Range(-8, 17).Select(dr => (Q: pq + dq, R: pr + dr)))
            .Where(h => !hexes.Contains(h) && host.World.IsGround(h.Q, h.R) && host.World.Edits.BlocksIn(h.Q, h.R).Count == 0)
            .OrderBy(h => Hex.Distance(pq, pr, h.Q, h.R)).First();
        var (gx, gy) = Hex.Center(gq, gr);
        int id = host.World.Mobs.AddGrablin(gx, gy, host.World.FloorBelowAtPixel(gx, gy, 10f), HostSim.HostId);
        Assert.NotEqual(0, id);
        for (int i = 0; i < 300; i++)
        {
            Run(host, SimConfig.TickSeconds);
            if (host.World.Mobs.Find<Grablin>(id) is { } g) Assert.False(Landmarks.Shelters(host.World, g.X, g.Y, g.Z), "the Grablin stepped onto the altar");
        }
        Assert.Equal(s.Health, host.States[1].Health);
    }
}
