using System;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Herald of Serenity, the first NPC (Miller, 0.4.3).</summary>
public class HeraldTests
{
    [Fact]
    public void TheHeraldFloatsOverTheAltarsMiddlePlatformOnceTheWorldStarts()
    {
        var world = new IslandWorld(77);
        Landmarks.Raise(world, Array.Empty<EditOp>());
        _ = new HostSim(world, new DayNightClock());
        _ = new HostSim(world, new DayNightClock());   // a second start doesn't bring a second one
        var heralds = world.Mobs.All.OfType<Herald>().ToList();
        var h = Assert.Single(heralds);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        Assert.Equal(cx, h.X, 3);
        Assert.Equal(cy, h.Y, 3);
        Assert.Equal(2 + WorldEdits.PlatformThick, h.Z, 3);
        Assert.Equal(MobKind.Herald, h.Kind);
    }

    [Fact]
    public void NoAltarNoHerald()
    {
        var world = new IslandWorld(77);
        _ = new HostSim(world, new DayNightClock());
        Assert.Empty(world.Mobs.All.OfType<Herald>());
    }

    [Fact]
    public void BlowsPassThroughItAndItStaysPutWhenEveryoneIsFarAway()
    {
        var world = new IslandWorld(77);
        Landmarks.Raise(world, Array.Empty<EditOp>());
        _ = new HostSim(world, new DayNightClock());
        var h = world.Mobs.All.OfType<Herald>().Single();
        var s = PlayerState.SpawnAt(h.X, h.Y + 10);
        s.Z = h.Z;
        Assert.Equal(0, world.Mobs.Attack(world, s, 0, -1, 50));
        Assert.Equal(Herald.MaxHealth, h.Health);
        float x0 = h.X, y0 = h.Y;
        var far = new System.Collections.Generic.Dictionary<int, PlayerState> { [1] = PlayerState.SpawnAt(h.X + 5000, h.Y) };
        for (int i = 0; i < 60; i++) world.Mobs.Step(world, SimConfig.TickSeconds, far, daylight: false);
        Assert.Single(world.Mobs.All.OfType<Herald>());
        Assert.Equal((x0, y0), (h.X, h.Y));
    }

    [Fact]
    public void TheHeraldCrossesTheWire()
    {
        var world = new IslandWorld(77);
        Landmarks.Raise(world, Array.Empty<EditOp>());
        _ = new HostSim(world, new DayNightClock());
        var client = new Mobs();
        Assert.True(client.Decode(world.Mobs.Encode()));
        var h = Assert.IsType<Herald>(Assert.Single(client.All));
        Assert.Equal(2 + WorldEdits.PlatformThick, h.Z, 2);
    }
}
