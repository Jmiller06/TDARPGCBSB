using System.Linq;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Chat and its commands (Miller, 0.2.3).</summary>
public class ChatTests
{
    static HostSim NewHost()
    {
        var host = new HostSim(new IslandWorld(42), new DayNightClock(0f));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    [Fact]
    public void APlainLineGoesToEveryoneCleanedUp()
    {
        var host = NewHost();
        Assert.Equal("hello there", host.Say(1, "  hello\tthere\r\n", out var reply));
        Assert.Null(reply);
        Assert.Null(host.Say(1, "   ", out _));
        Assert.Equal(Chat.MaxLength, host.Say(1, new string('x', 500), out _)!.Length);
    }

    [Fact]
    public void SlashDoomCallsADoomDropperDownOnWhoeverAsked()
    {
        var host = NewHost();
        Assert.Null(host.Say(1, "/doom", out var reply));
        Assert.NotNull(reply);
        var m = host.World.Mobs.All.Single();
        Assert.Equal(MobKind.DoomDropper, m.Kind);
        Assert.Equal(MobAct.Fall, m.Act);
        Assert.Equal(1, ((DoomDropper)m).Target);
    }

    [Fact]
    public void SlashDoomDoesNothingUnderARoof()
    {
        var host = NewHost();
        var s = host.States[1];
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPlatform, Level: (int)s.Z + 2));
        Assert.Null(host.Say(1, "/DOOM", out var reply));
        Assert.Contains("cover", reply);
        Assert.Empty(host.World.Mobs.All);
    }

    [Fact]
    public void AnUnknownCommandIsAnsweredAndNotShownToOthers()
    {
        var host = NewHost();
        Assert.Null(host.Say(1, "/fly", out var reply));
        Assert.Contains("/fly", reply);
    }

    [Fact]
    public void AChatLineSurvivesTheWire()
    {
        var bytes = new ChatMsg(3, "héllo / wörld").Encode();
        Assert.Equal((byte)Msg.Chat, bytes[0]);
        Assert.Equal(25, (int)Msg.Chat);
        var back = ChatMsg.Decode(bytes[1..]);
        Assert.Equal(new ChatMsg(3, "héllo / wörld"), back);
    }
}
