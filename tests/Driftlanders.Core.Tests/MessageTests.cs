using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Each network message reads back as it was written, and its bytes stay as 0.1 laid them out.</summary>
public class MessageTests
{
    static byte[] Body(byte[] packet) => packet[1..];

    [Fact]
    public void EveryMessageRoundTrips()
    {
        Assert.Equal(new WelcomeMsg(3, 42, 900), WelcomeMsg.Decode(Body(new WelcomeMsg(3, 42, 900).Encode())));
        Assert.Equal(new UseItemMsg(ItemId.FeroAxe), UseItemMsg.Decode(Body(new UseItemMsg(ItemId.FeroAxe).Encode())));
        var useAt = new UseAtMsg(ItemId.OakLog, new Pick(-12, 7, 3, 4));
        Assert.Equal(useAt, UseAtMsg.Decode(Body(useAt.Encode())));
        var hung = new UseAtMsg(ItemId.DriftersHatchet, new Pick(1, 2, 3, (sbyte)(Pick.HungTorch + 4)));   // a torch on a beam
        Assert.Equal(hung, UseAtMsg.Decode(Body(hung.Encode())));
        var takeHung = new TakeAtMsg(1, 2, 3, (sbyte)(Pick.HungTorch + 4));
        Assert.Equal(takeHung, TakeAtMsg.Decode(Body(takeHung.Encode())));
        Assert.Equal(new TakeAtMsg(1, 2, 3), TakeAtMsg.Decode(Body(new TakeAtMsg(1, 2, 3).Encode())));
        var onFloor = new UseAtMsg(ItemId.DriftersHatchet, new Pick(1, 2, 3, Pick.Floor));   // a platform's middle
        Assert.Equal(onFloor, UseAtMsg.Decode(Body(onFloor.Encode())));
        Assert.Equal(new TakeAtMsg(1, -2, 3), TakeAtMsg.Decode(Body(new TakeAtMsg(1, -2, 3).Encode())));
        Assert.Equal(new PlaceWallMsg(5, 6, -1, 4, 9), PlaceWallMsg.Decode(Body(new PlaceWallMsg(5, 6, -1, 4, 9).Encode())));
        Assert.Equal(new CraftMsg(2, 500), CraftMsg.Decode(Body(new CraftMsg(2, 500).Encode())));
        Assert.Equal(new HelloMsg("Miller"), HelloMsg.Decode(Body(new HelloMsg("Miller").Encode())));
        Assert.Equal(new HelloMsg(""), HelloMsg.Decode(Body(new HelloMsg("").Encode())));
        Assert.Equal(new HeldMsg(ItemId.Torch), HeldMsg.Decode(Body(new HeldMsg(ItemId.Torch).Encode())));

        var held = new HeldAllMsg(new List<KeyValuePair<int, ItemId>> { new(1, ItemId.DriftersHatchet), new(4, ItemId.None) });
        Assert.Equal(held.Held, HeldAllMsg.Decode(Body(held.Encode()))!.Value.Held);
        var names = new NamesMsg(new List<KeyValuePair<int, string>> { new(1, "Miller"), new(2, ""), new(3, "Zoë") });
        Assert.Equal(names.Names, NamesMsg.Decode(Body(names.Encode()))!.Value.Names);

        var frames = new List<InputFrame> { new(7, 1f, 0f), new(8, 0.5f, -0.5f, true), new(9, 0f, 0f) };
        Assert.Equal(frames, InputsMsg.Decode(Body(new InputsMsg(frames).Encode()))!.Value.Frames);
    }

    [Fact]
    public void ThePacketStartsWithItsTypeAndKeepsThe01Layout()
    {
        Assert.Equal(new byte[] { 1, 3, 0, 0, 0, 42, 0, 0, 0, 0x84, 3, 0, 0 }, new WelcomeMsg(3, 42, 900).Encode());
        Assert.Equal(new byte[] { 7, 2, 0xF4, 0xFF, 0xFF, 0xFF, 7, 0, 0, 0, 3, 0, 0, 0, 4 }, new UseAtMsg(ItemId.OakLog, new Pick(-12, 7, 3, 4)).Encode());
        // A string is its UTF-8 length plus one in 16 bits, then the bytes.
        Assert.Equal(new byte[] { 10, 3, 0, (byte)'H', (byte)'i' }, new HelloMsg("Hi").Encode());
        Assert.Equal(new byte[] { 10, 0, 0 }, new HelloMsg("").Encode());
        Assert.Equal(new byte[] { 9, 2, 0xF4, 1 }, new CraftMsg(2, 500).Encode());
        Assert.Equal(new byte[] { 8, 9, 9 }, Wire.Packet(Msg.Drops, new byte[] { 9, 9 }));
    }

    [Fact]
    public void BrokenOrSillyPacketsAreRefusedNotCrashedOn()
    {
        Assert.Null(WelcomeMsg.Decode(new byte[] { 1, 2, 3 }));
        Assert.Null(UseAtMsg.Decode(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 99 }));   // side 99 of nothing
        Assert.Null(NamesMsg.Decode(new byte[] { 5, 1, 0, 0, 0 }));
        Assert.Null(HelloMsg.Decode(new byte[] { 200, 0, 65 }));                                  // claims more letters than it has
        Assert.Equal("", HelloMsg.Decode(Body(new HelloMsg(new string('x', 65)).Encode()))!.Value.Name);   // too long a name reads as none
        Assert.Equal((ushort)1, CraftMsg.Decode(new byte[] { 2 })!.Value.Times);                  // no count means once
        Assert.Equal(InputsMsg.Redundancy, InputsMsg.Decode(new byte[] { 9, 0, 0, 0, 200 }.Concat(new byte[27]).ToArray())!.Value.Frames.Count);
    }
}
