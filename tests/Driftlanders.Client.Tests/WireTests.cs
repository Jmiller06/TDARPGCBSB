using Driftlanders.Core.Net;
using LiteNetLib.Utils;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>
/// Up to 0.1.1 messages were written with LiteNetLib's own writer. These
/// check the core's writer lays strings and numbers out the same way.
/// </summary>
public class WireTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Miller")]
    [InlineData("Zoë the 2nd!")]
    public void StringsMatchLiteNetLib(string name)
    {
        var w = new NetDataWriter();
        w.Put((byte)Msg.Hello);
        w.Put(name);
        Assert.Equal(w.CopyData(), new HelloMsg(name).Encode());

        var r = new NetDataReader(new HelloMsg(name).Encode());
        r.GetByte();
        Assert.Equal(name, r.GetString(64));
    }

    [Fact]
    public void NumbersMatchLiteNetLib()
    {
        var w = new NetDataWriter();
        w.Put((byte)Msg.PlaceWall);
        w.Put(-5); w.Put(123456); w.Put(3); w.Put((byte)4); w.Put((byte)9);
        Assert.Equal(w.CopyData(), new PlaceWallMsg(-5, 123456, 3, 4, 9).Encode());

        w.Reset();
        w.Put((byte)Msg.Inputs);
        w.Put(9); w.Put((byte)1); w.Put(0.25f); w.Put(-1f); w.Put(true);
        Assert.Equal(w.CopyData(), new InputsMsg(new[] { new Driftlanders.Core.Sim.InputFrame(9, 0.25f, -1f, true) }).Encode());
    }
}
