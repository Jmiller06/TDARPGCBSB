using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Net;

/// <summary>Every kind of message between host and players. Values go over the network: only append.</summary>
public enum Msg : byte
{
    /// <summary>Host to a new player: who you are and which world this is.</summary>
    Welcome = 1,
    /// <summary>Player to host: their latest movement inputs.</summary>
    Inputs = 2,
    /// <summary>Host to players: where everyone is this tick (a <see cref="Snapshot"/>).</summary>
    Snapshot = 3,
    /// <summary>Player to host: use this item where I face.</summary>
    UseItem = 4,
    /// <summary>Host to one player: your items (Inventory bytes).</summary>
    Inventory = 5,
    /// <summary>Host to players: changes to the world (an EditOp list).</summary>
    Edits = 6,
    /// <summary>Player to host: use this item on the face I picked.</summary>
    UseAt = 7,
    /// <summary>Host to players: every item lying in the world (Drops bytes).</summary>
    Drops = 8,
    /// <summary>Player to host: craft this recipe.</summary>
    Craft = 9,
    /// <summary>Player to host: my display name.</summary>
    Hello = 10,
    /// <summary>Host to players: everyone's display name.</summary>
    Names = 11,
    /// <summary>Player to host: run a wall.</summary>
    PlaceWall = 12,
    /// <summary>Player to host: take back the torch I picked.</summary>
    TakeAt = 13,
    /// <summary>Player to host: the item in my hand. Host to players: the item in everyone's hand.</summary>
    Held = 14,
    /// <summary>Host to players: every creature in the world (Mobs bytes).</summary>
    Mobs = 15,
    /// <summary>Player to host: swing this weapon this way.</summary>
    Attack = 16,
    /// <summary>Player to host: eat or drink one of this item.</summary>
    Consume = 17,
    /// <summary>Player to host: hang a door.</summary>
    PlaceDoor = 18,
    /// <summary>Player to host: open, shut or take down a door.</summary>
    Door = 19,
    /// <summary>Player to host: lay Oak Floor between two tiles.</summary>
    PlaceFloor = 20,
    /// <summary>Player to host: put Oak Stairs in a cell, turned one of six ways.</summary>
    PlaceStairs = 21,
    /// <summary>Player to host: build Oak Wall Stairs into a wall section.</summary>
    PlaceWallStairs = 22,
    /// <summary>Player to host: swap the wall sections of a run for another kind.</summary>
    SwapWalls = 23,
    /// <summary>Player to host: take up one piece of a tile's Oak Floor with this hatchet.</summary>
    TakeFloorPiece = 24,
    /// <summary>Player to host: a line I typed in the chat. Host to players: a line to show, and who said it (0 = the game).</summary>
    Chat = 25,
    /// <summary>Player to host: lie down on the cot in this cell (0.2.4).</summary>
    Sleep = 26,
    /// <summary>Player to host: I am dead; bring me back at my cot (true) or at the origin (0.2.4).</summary>
    Respawn = 27,
    /// <summary>Player to host: fuel a Stone Kiln, take fuel out, or switch its fuel (0.2.4).</summary>
    Kiln = 28,
    /// <summary>Player to host: I hold a Grub Root out to this Spork (0.2.4).</summary>
    FeedMob = 29,
    /// <summary>Player to host: put on this item, or take off what is in this slot (0.3.3).</summary>
    Equip = 30,
    /// <summary>Player to host: put a talent point in this talent (0.4.1).</summary>
    LearnTalent = 31,
    /// <summary>Host to one player: you are in another of my worlds now, the sandbox world or a dungeon area (0.5.1). Its edits and drops follow.</summary>
    EnterWorld = 32,
    /// <summary>Player to host: put down what I dragged out: an area of platforms or ground, or a pillar of blocks (0.5.2).</summary>
    PlaceDrag = 33,
    /// <summary>Player to host: I speak with whoever I stand by (0.5.2).</summary>
    Talk = 34,
    /// <summary>Host to one player: what the one you spoke with says.</summary>
    Speech = 35,
    /// <summary>Player to host: show or hide this quest on my objective tracker.</summary>
    TrackQuest = 36,
    /// <summary>Host to players: the quests this host has beside the built-in ones, as their files' text.</summary>
    Quests = 37,
}

/// <summary>
/// A message with fields of its own (0.3). Each says once which <see cref="Msg"/> it travels as and how it is
/// written and read; <see cref="MessageRouter{TContext}"/> uses that to hand an arriving packet to whoever
/// asked for that message, so there is no list of cases to keep in step.
/// </summary>
public interface IMessage<TSelf> where TSelf : struct, IMessage<TSelf>
{
    /// <summary>The type byte its packet starts with.</summary>
    static abstract Msg Type { get; }

    /// <summary>The whole packet: the type byte, then its fields.</summary>
    byte[] Encode();

    /// <summary>Reads the fields after the type byte; null if they are cut short or make no sense.</summary>
    static abstract TSelf? Decode(byte[] payload);
}

/// <summary>
/// Hands arriving packets to their handlers by message type. One side of a connection builds one of these
/// (the host one, a joining player another), naming each message it listens for once with <see cref="On{T}"/>.
/// A packet that doesn't decode, or that nobody listens for, is dropped.
/// </summary>
/// <typeparam name="TContext">What every handler is given besides the message (who it came from, say).</typeparam>
public sealed class MessageRouter<TContext>
{
    readonly Dictionary<Msg, Action<TContext, byte[]>> _routes = new();

    /// <summary>Listen for a message: it is decoded, and the handler runs if it is sound.</summary>
    public MessageRouter<TContext> On<T>(Action<TContext, T> handle) where T : struct, IMessage<T>
    {
        _routes.Add(T.Type, (context, payload) => { if (T.Decode(payload) is { } message) handle(context, message); });
        return this;
    }

    /// <summary>Listen for a packet whose body is ready-made bytes (a snapshot, an inventory, an edit list).</summary>
    public MessageRouter<TContext> OnBytes(Msg type, Action<TContext, byte[]> handle)
    {
        _routes.Add(type, handle);
        return this;
    }

    public bool Handles(Msg type) => _routes.ContainsKey(type);

    /// <summary>Hands a packet's body to the handler for its type. False if nobody listens for that type.</summary>
    public bool Route(Msg type, TContext context, byte[] payload)
    {
        if (!_routes.TryGetValue(type, out var route)) return false;
        route(context, payload);
        return true;
    }
}

/// <summary>
/// How messages are laid out in bytes. A packet is the <see cref="Msg"/> byte
/// followed by the message's own fields, little-endian. Each message type
/// below has one Encode (the whole packet) and one Decode (the fields after
/// the type byte; null if they are cut short or make no sense).
/// </summary>
public static class Wire
{
    static readonly UTF8Encoding Utf8 = new(false, false);

    public static byte[] Packet(Msg type, Action<BinaryWriter> write)
    {
        using var ms = new MemoryStream(32);
        using var w = new BinaryWriter(ms);
        w.Write((byte)type);
        write(w);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>A packet that is the type byte and then ready-made bytes (a snapshot, an inventory, ...).</summary>
    public static byte[] Packet(Msg type, byte[] body)
    {
        var packet = new byte[body.Length + 1];
        packet[0] = (byte)type;
        Buffer.BlockCopy(body, 0, packet, 1, body.Length);
        return packet;
    }

    public static T? Read<T>(byte[] payload, Func<BinaryReader, T?> read) where T : struct
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(payload, false));
            return read(r);
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>A string as a 16-bit length-plus-one and then UTF-8 (zero alone means empty).</summary>
    public static void WriteString(BinaryWriter w, string value)
    {
        if (string.IsNullOrEmpty(value)) { w.Write((ushort)0); return; }
        var bytes = Utf8.GetBytes(value);
        w.Write(checked((ushort)(bytes.Length + 1)));
        w.Write(bytes);
    }

    /// <summary>Reads what WriteString wrote. A string longer than <paramref name="maxChars"/> reads as empty.</summary>
    public static string ReadString(BinaryReader r, int maxChars)
    {
        int size = r.ReadUInt16();
        if (size == 0) return "";
        var bytes = r.ReadBytes(size - 1);
        if (bytes.Length != size - 1) throw new EndOfStreamException();
        return maxChars > 0 && Utf8.GetCharCount(bytes) > maxChars ? "" : Utf8.GetString(bytes);
    }
}

/// <summary>
/// Host to one player: you have gone into another of the host's worlds (0.5.1). <paramref name="Area"/> is the dungeon
/// area's bytes (<see cref="Dungeons.AreaDef.Encode"/>, without its blocks: everything in the world follows as edits),
/// or empty for the sandbox world, which grows from <paramref name="Seed"/>.
/// </summary>
public readonly record struct EnterWorldMsg(int World, int Seed, int Tick, byte[] Area) : IMessage<EnterWorldMsg>
{
    public static Msg Type => Msg.EnterWorld;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write(m.World); w.Write(m.Seed); w.Write(m.Tick); w.Write(m.Area.Length); w.Write(m.Area); });
    }
    public static EnterWorldMsg? Decode(byte[] payload) =>
        Wire.Read<EnterWorldMsg>(payload, r =>
        {
            int world = r.ReadInt32(), seed = r.ReadInt32(), tick = r.ReadInt32(), n = r.ReadInt32();
            if (n < 0 || n > 1_000_000) return null;
            var area = r.ReadBytes(n);
            return area.Length == n ? new EnterWorldMsg(world, seed, tick, area) : null;
        });
}

public readonly record struct WelcomeMsg(int PlayerId, int Seed, int Tick) : IMessage<WelcomeMsg>
{
    public static Msg Type => Msg.Welcome;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write(m.PlayerId); w.Write(m.Seed); w.Write(m.Tick); });
    }
    public static WelcomeMsg? Decode(byte[] payload) =>
        Wire.Read<WelcomeMsg>(payload, r => new WelcomeMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
}

/// <summary>
/// A player's newest inputs, oldest first. The last few are sent again each
/// tick so a lost packet doesn't lose an input.
/// </summary>
public readonly record struct InputsMsg(IReadOnlyList<InputFrame> Frames) : IMessage<InputsMsg>
{
    public static Msg Type => Msg.Inputs;

    /// <summary>How many recent inputs ride along in each packet.</summary>
    public const int Redundancy = 3;

    public byte[] Encode()
    {
        var frames = Frames;
        return Wire.Packet(Type, w =>
        {
            w.Write(frames.Count > 0 ? frames[^1].Seq : 0);
            w.Write((byte)frames.Count);
            foreach (var f in frames) { w.Write(f.MoveX); w.Write(f.MoveY); w.Write((byte)((f.Jump ? 1 : 0) | (f.Sprint ? 2 : 0) | (f.Crouch ? 4 : 0))); }
        });
    }

    public static InputsMsg? Decode(byte[] payload) => Wire.Read<InputsMsg>(payload, r =>
    {
        int lastSeq = r.ReadInt32();
        int count = Math.Min((int)r.ReadByte(), Redundancy);
        var frames = new List<InputFrame>(count);
        for (int i = 0; i < count; i++)
        {
            float mx = r.ReadSingle(), my = r.ReadSingle();
            byte keys = r.ReadByte();   // bit 0 jump (0.2.1 and before sent only this), 1 sprint, 2 crouch
            frames.Add(new InputFrame(lastSeq - (count - 1 - i), mx, my, (keys & 1) != 0, (keys & 2) != 0, (keys & 4) != 0));
        }
        return new InputsMsg(frames);
    });
}

public readonly record struct UseItemMsg(ItemId Item) : IMessage<UseItemMsg>
{
    public static Msg Type => Msg.UseItem;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => w.Write((byte)m.Item)); }
    public static UseItemMsg? Decode(byte[] payload) => Wire.Read<UseItemMsg>(payload, r => new UseItemMsg((ItemId)r.ReadByte()));
}

/// <param name="DirX">Where the swing is aimed, in world space; zero for "the way I face".</param>
/// <param name="TryUse">Nothing was picked with the mouse: first try the tool on what the player faces (a tree), and swing only if that does nothing.</param>
/// <param name="Target">The creature the mouse is on (0.3.3), or 0.</param>
public readonly record struct AttackMsg(ItemId Item, float DirX, float DirY, bool TryUse, ushort Target = 0) : IMessage<AttackMsg>
{
    public static Msg Type => Msg.Attack;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write((byte)m.Item); w.Write(m.DirX); w.Write(m.DirY); w.Write(m.TryUse); w.Write(m.Target); });
    }
    public static AttackMsg? Decode(byte[] payload) =>
        Wire.Read<AttackMsg>(payload, r => new AttackMsg((ItemId)r.ReadByte(), r.ReadSingle(), r.ReadSingle(), r.ReadBoolean(),
            r.BaseStream.Position + 2 <= r.BaseStream.Length ? r.ReadUInt16() : (ushort)0));
}

public readonly record struct ConsumeMsg(ItemId Item) : IMessage<ConsumeMsg>
{
    public static Msg Type => Msg.Consume;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => w.Write((byte)m.Item)); }
    public static ConsumeMsg? Decode(byte[] payload) => Wire.Read<ConsumeMsg>(payload, r => new ConsumeMsg((ItemId)r.ReadByte()));
}

/// <summary>Put an item on (in <paramref name="Slot"/>, or 255 for wherever it goes), or with Item None take off what <paramref name="Slot"/> holds.</summary>
public readonly record struct EquipMsg(ItemId Item, byte Slot) : IMessage<EquipMsg>
{
    public const byte AnySlot = 255;
    public static Msg Type => Msg.Equip;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write((byte)m.Item); w.Write(m.Slot); }); }
    public static EquipMsg? Decode(byte[] payload) => Wire.Read<EquipMsg>(payload, r => new EquipMsg((ItemId)r.ReadByte(), r.ReadByte()));
}

public readonly record struct TalkMsg : IMessage<TalkMsg>
{
    public static Msg Type => Msg.Talk;
    public byte[] Encode() => Wire.Packet(Type, _ => { });
    public static TalkMsg? Decode(byte[] payload) => new TalkMsg();
}

public readonly record struct SpeechMsg(string Npc, IReadOnlyList<string> Lines) : IMessage<SpeechMsg>
{
    public static Msg Type => Msg.Speech;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write(m.Npc); w.Write((byte)Math.Min(255, m.Lines.Count)); foreach (var line in m.Lines.Take(255)) w.Write(line); });
    }

    public static SpeechMsg? Decode(byte[] payload) => Wire.Read<SpeechMsg>(payload, r =>
    {
        string npc = r.ReadString();
        var lines = new string[r.ReadByte()];
        for (int i = 0; i < lines.Length; i++) lines[i] = r.ReadString();
        return new SpeechMsg(npc, lines);
    });
}

public readonly record struct TrackQuestMsg(string Quest, bool Tracked) : IMessage<TrackQuestMsg>
{
    public static Msg Type => Msg.TrackQuest;
    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Quest); w.Write(m.Tracked); }); }
    public static TrackQuestMsg? Decode(byte[] payload) => Wire.Read<TrackQuestMsg>(payload, r => new TrackQuestMsg(r.ReadString(), r.ReadBoolean()));
}

public readonly record struct QuestsMsg(IReadOnlyList<string> Files) : IMessage<QuestsMsg>
{
    public static Msg Type => Msg.Quests;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write((ushort)m.Files.Count); foreach (var f in m.Files) w.Write(f); });
    }

    public static QuestsMsg? Decode(byte[] payload) => Wire.Read<QuestsMsg>(payload, r =>
    {
        var files = new string[r.ReadUInt16()];
        for (int i = 0; i < files.Length; i++) files[i] = r.ReadString();
        return new QuestsMsg(files);
    });
}

public readonly record struct LearnTalentMsg(byte Talent) : IMessage<LearnTalentMsg>
{
    public static Msg Type => Msg.LearnTalent;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => w.Write(m.Talent)); }
    public static LearnTalentMsg? Decode(byte[] payload) => Wire.Read<LearnTalentMsg>(payload, r => new LearnTalentMsg(r.ReadByte()));
}

public readonly record struct FeedMobMsg(int Mob) : IMessage<FeedMobMsg>
{
    public static Msg Type => Msg.FeedMob;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => w.Write((ushort)m.Mob)); }
    public static FeedMobMsg? Decode(byte[] payload) => Wire.Read<FeedMobMsg>(payload, r => new FeedMobMsg(r.ReadUInt16()));
}

public readonly record struct UseAtMsg(ItemId Item, Pick Pick) : IMessage<UseAtMsg>
{
    public static Msg Type => Msg.UseAt;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w =>
        {
            w.Write((byte)m.Item); w.Write(m.Pick.Q); w.Write(m.Pick.R); w.Write(m.Pick.Level); w.Write(m.Pick.Side);
            if (m.Pick.High) w.Write((byte)1);   // the top half of a side (0.4.1); sent only then
        });
    }

    public static UseAtMsg? Decode(byte[] payload) => Wire.Read<UseAtMsg>(payload, r =>
    {
        var item = (ItemId)r.ReadByte();
        int q = r.ReadInt32(), rr = r.ReadInt32(), level = r.ReadInt32();
        sbyte side = r.ReadSByte();
        if (side < Pick.Floor || side >= Pick.HungTorch + 6) return null;   // not a side of anything
        bool high = r.BaseStream.Position < r.BaseStream.Length && r.ReadByte() != 0;
        return new UseAtMsg(item, new Pick(q, rr, level, side, high));
    });
}

/// <param name="Side">The pick's side when it names a torch hung on a block (sent only then; else -1).</param>
public readonly record struct TakeAtMsg(int Q, int R, int Level, sbyte Side = -1) : IMessage<TakeAtMsg>
{
    public static Msg Type => Msg.TakeAt;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); if (m.Side >= Pick.HungTorch) w.Write(m.Side); }); }
    public static TakeAtMsg? Decode(byte[] payload) =>
        Wire.Read<TakeAtMsg>(payload, r =>
        {
            int q = r.ReadInt32(), rr = r.ReadInt32(), level = r.ReadInt32();
            sbyte side = r.BaseStream.Position < r.BaseStream.Length ? r.ReadSByte() : (sbyte)-1;
            if (side != -1 && (side < Pick.HungTorch || side >= Pick.HungTorch + 6)) return null;
            return new TakeAtMsg(q, rr, level, side);
        });
}

/// <param name="Kind">What it is made of (a <see cref="Driftlanders.Core.World.WallKind"/>); sent only when not an Oak Wall (added in 0.2.3).</param>
public readonly record struct PlaceWallMsg(int Q, int R, int Level, byte Dir, byte Length, byte Kind = 0) : IMessage<PlaceWallMsg>
{
    public static Msg Type => Msg.PlaceWall;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir); w.Write(m.Length); if (m.Kind != 0) w.Write(m.Kind); });
    }
    public static PlaceWallMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceWallMsg>(payload, r => new PlaceWallMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(), r.ReadByte(),
            r.BaseStream.Position < r.BaseStream.Length ? r.ReadByte() : (byte)0));
}

/// <summary>Swap the sections from a cell toward Dir, Length of them, for sections of Kind (a <see cref="Driftlanders.Core.World.WallKind"/>).</summary>
public readonly record struct SwapWallsMsg(int Q, int R, int Level, byte Dir, byte Length, byte Kind) : IMessage<SwapWallsMsg>
{
    public static Msg Type => Msg.SwapWalls;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir); w.Write(m.Length); w.Write(m.Kind); }); }
    public static SwapWallsMsg? Decode(byte[] payload) =>
        Wire.Read<SwapWallsMsg>(payload, r => new SwapWallsMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(), r.ReadByte(), r.ReadByte()));
}

/// <param name="Kind">A <see cref="Driftlanders.Core.World.DoorKind"/>: an Oak Door or an Oak Fence Gate.</param>
public readonly record struct PlaceDoorMsg(int Q, int R, int Level, byte Dir, byte Kind = 0) : IMessage<PlaceDoorMsg>
{
    public static Msg Type => Msg.PlaceDoor;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir); w.Write(m.Kind); }); }
    public static PlaceDoorMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceDoorMsg>(payload, r => new PlaceDoorMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(),
            r.BaseStream.Position < r.BaseStream.Length ? r.ReadByte() : (byte)0));
}

/// <summary>Oak Floor over the area with cell (Q, R, Level) at one corner and tile (Q2, R2) at the opposite one.</summary>
/// <param name="Piece">0 to 5: just that piece of the tile at (Q, R), and Q2, R2 mean nothing. 255: the whole area.</param>
public readonly record struct PlaceFloorMsg(int Q, int R, int Level, int Q2, int R2, byte Piece = 255, ItemId Item = ItemId.OakFloor) : IMessage<PlaceFloorMsg>
{
    public static Msg Type => Msg.PlaceFloor;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w =>
        {
            w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Q2); w.Write(m.R2); w.Write(m.Piece);
            if (m.Item != ItemId.OakFloor) w.Write((byte)m.Item);   // Stone Floor (0.2.4); oak goes as before
        });
    }
    public static PlaceFloorMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceFloorMsg>(payload, r => new PlaceFloorMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(),
            r.BaseStream.Position < r.BaseStream.Length ? r.ReadByte() : (byte)255,
            r.BaseStream.Position < r.BaseStream.Length ? (ItemId)r.ReadByte() : ItemId.OakFloor));
}

/// <summary>A drag of an item from cell (Q, R, Level) to tile (Q2, R2), or for a pillar to Level2 (see ItemUse.PlaceDrag).</summary>
/// <param name="High">Platforms: in the top quarter of the space.</param>
public readonly record struct PlaceDragMsg(ItemId Item, int Q, int R, int Level, int Q2, int R2, int Level2, bool High) : IMessage<PlaceDragMsg>
{
    public static Msg Type => Msg.PlaceDrag;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write((byte)m.Item); w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Q2); w.Write(m.R2); w.Write(m.Level2); w.Write(m.High); }); }
    public static PlaceDragMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceDragMsg>(payload, r => new PlaceDragMsg((ItemId)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadBoolean()));
}

/// <summary>Put fuel in the Stone Kiln in cell (Q, R, Level), take unlit fuel out, or switch which fuel it lights (0.2.4).</summary>
public readonly record struct KilnMsg(int Q, int R, int Level, KilnAction Action) : IMessage<KilnMsg>
{
    public static Msg Type => Msg.Kiln;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write((byte)m.Action); }); }
    public static KilnMsg? Decode(byte[] payload) =>
        Wire.Read<KilnMsg>(payload, r => new KilnMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), (KilnAction)r.ReadByte()));
}

/// <summary>Take up piece Piece (0 to 5) of the Oak Floor in cell (Q, R, Level) with the hatchet Tool (an ItemId).</summary>
public readonly record struct TakeFloorPieceMsg(int Q, int R, int Level, byte Piece, ushort Tool) : IMessage<TakeFloorPieceMsg>
{
    public static Msg Type => Msg.TakeFloorPiece;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Piece); w.Write(m.Tool); }); }
    public static TakeFloorPieceMsg? Decode(byte[] payload) =>
        Wire.Read<TakeFloorPieceMsg>(payload, r => new TakeFloorPieceMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(), r.ReadUInt16()));
}

/// <summary>
/// Oak Stairs in cell (Q, R, Level), climbing toward neighbour Dir (0 to 5); or, with Item a piece of furniture
/// (0.2.4), that turned Dir sixths. Item is a trailing byte, left off for stairs.
/// </summary>
public readonly record struct PlaceStairsMsg(int Q, int R, int Level, byte Dir, ItemId Item = ItemId.OakStairs) : IMessage<PlaceStairsMsg>
{
    public static Msg Type => Msg.PlaceStairs;

    public byte[] Encode()
    {
        var m = this;
        return Wire.Packet(Type, w =>
        {
            w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir);
            if (m.Item != ItemId.OakStairs) w.Write((byte)m.Item);
        });
    }
    public static PlaceStairsMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceStairsMsg>(payload, r => new PlaceStairsMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(),
            r.BaseStream.Position < r.BaseStream.Length ? (ItemId)r.ReadByte() : ItemId.OakStairs));
}

/// <summary>Lie down on the cot in cell (Q, R, Level) (0.2.4).</summary>
public readonly record struct SleepMsg(int Q, int R, int Level) : IMessage<SleepMsg>
{
    public static Msg Type => Msg.Sleep;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); }); }
    public static SleepMsg? Decode(byte[] payload) =>
        Wire.Read<SleepMsg>(payload, r => new SleepMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32()));
}

/// <summary>A dead player picks where to come back: at their cot, or at the origin (0.2.4).</summary>
public readonly record struct RespawnMsg(bool AtCot) : IMessage<RespawnMsg>
{
    public static Msg Type => Msg.Respawn;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => w.Write(m.AtCot)); }
    public static RespawnMsg? Decode(byte[] payload) => Wire.Read<RespawnMsg>(payload, r => new RespawnMsg(r.ReadBoolean()));
}

/// <summary>A door named by its home hex, direction and foot level. Take: bring it down (hatchet) instead of opening or shutting it.</summary>
public readonly record struct DoorMsg(int Q, int R, int Level, byte Dir, bool Take) : IMessage<DoorMsg>
{
    public static Msg Type => Msg.Door;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir); w.Write(m.Take); }); }
    public static DoorMsg? Decode(byte[] payload) =>
        Wire.Read<DoorMsg>(payload, r => new DoorMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(), r.ReadBoolean()));
}

public readonly record struct CraftMsg(byte RecipeId, ushort Times) : IMessage<CraftMsg>
{
    public static Msg Type => Msg.Craft;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.RecipeId); w.Write(m.Times); }); }

    public static CraftMsg? Decode(byte[] payload) => Wire.Read<CraftMsg>(payload, r =>
    {
        byte recipe = r.ReadByte();
        // The count was added later: a packet without one means once.
        return new CraftMsg(recipe, payload.Length >= 3 ? r.ReadUInt16() : (ushort)1);
    });
}

public readonly record struct HelloMsg(string Name) : IMessage<HelloMsg>
{
    public static Msg Type => Msg.Hello;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => Wire.WriteString(w, m.Name)); }
    public static HelloMsg? Decode(byte[] payload) => Wire.Read<HelloMsg>(payload, r => new HelloMsg(Wire.ReadString(r, 64)));
}

/// <summary>Player to host: the item in my hand, and (0.4.1, a trailing byte) whether my off hand's item is out (left Alt held).</summary>
public readonly record struct HeldMsg(ItemId Item, bool OffOut = false) : IMessage<HeldMsg>
{
    public static Msg Type => Msg.Held;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write((byte)m.Item); if (m.OffOut) w.Write((byte)1); }); }
    public static HeldMsg? Decode(byte[] payload) => Wire.Read<HeldMsg>(payload, r =>
        new HeldMsg((ItemId)r.ReadByte(), r.BaseStream.Position < r.BaseStream.Length && r.ReadByte() != 0));
}

/// <summary>Host to players: the item in everyone's hand, by player id.</summary>
/// <remarks>Since 0.4.1 the players whose off hand's item is out follow, by id.</remarks>
public readonly record struct HeldAllMsg(IReadOnlyList<KeyValuePair<int, ItemId>> Held, IReadOnlyCollection<int>? OffOut = null) : IMessage<HeldAllMsg>
{
    public static Msg Type => Msg.Held;

    public byte[] Encode()
    {
        var held = Held;
        var off = OffOut;
        return Wire.Packet(Type, w =>
        {
            w.Write((byte)held.Count);
            foreach (var (id, item) in held) { w.Write(id); w.Write((byte)item); }
            if (off is { Count: > 0 }) { w.Write((byte)off.Count); foreach (int id in off) w.Write(id); }
        });
    }

    public static HeldAllMsg? Decode(byte[] payload) => Wire.Read<HeldAllMsg>(payload, r =>
    {
        int n = r.ReadByte();
        var held = new List<KeyValuePair<int, ItemId>>(n);
        for (int i = 0; i < n; i++) { int who = r.ReadInt32(); held.Add(new(who, (ItemId)r.ReadByte())); }
        var off = new List<int>();
        if (r.BaseStream.Position < r.BaseStream.Length) { int k = r.ReadByte(); for (int i = 0; i < k; i++) off.Add(r.ReadInt32()); }
        return new HeldAllMsg(held, off);
    });
}

/// <summary>A line of chat. To the host, From is ignored (the host knows who sent it); from the host, From is the player who said it, or 0 for a note from the game.</summary>
public readonly record struct ChatMsg(int From, string Text) : IMessage<ChatMsg>
{
    public static Msg Type => Msg.Chat;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.From); Wire.WriteString(w, m.Text); }); }
    public static ChatMsg? Decode(byte[] payload) => Wire.Read<ChatMsg>(payload, r => new ChatMsg(r.ReadInt32(), Wire.ReadString(r, Chat.MaxLength)));
}

/// <summary>Host to players: everyone's display name, by player id.</summary>
public readonly record struct NamesMsg(IReadOnlyList<KeyValuePair<int, string>> Names) : IMessage<NamesMsg>
{
    public static Msg Type => Msg.Names;

    public byte[] Encode()
    {
        var names = Names;
        return Wire.Packet(Type, w =>
        {
            w.Write((byte)names.Count);
            foreach (var (id, name) in names) { w.Write(id); Wire.WriteString(w, name); }
        });
    }

    public static NamesMsg? Decode(byte[] payload) => Wire.Read<NamesMsg>(payload, r =>
    {
        int n = r.ReadByte();
        var names = new List<KeyValuePair<int, string>>(n);
        for (int i = 0; i < n; i++) { int who = r.ReadInt32(); names.Add(new(who, Wire.ReadString(r, 64))); }
        return new NamesMsg(names);
    });
}

/// <summary>Build wall stairs into the section from home hex (Q, R) toward Dir (0 to 2) at Level. Flags: 1 climbs toward that neighbour, 2 on the left of that climb.</summary>
public readonly record struct PlaceWallStairsMsg(int Q, int R, int Level, byte Dir, byte Flags) : IMessage<PlaceWallStairsMsg>
{
    public static Msg Type => Msg.PlaceWallStairs;

    public byte[] Encode() { var m = this; return Wire.Packet(Type, w => { w.Write(m.Q); w.Write(m.R); w.Write(m.Level); w.Write(m.Dir); w.Write(m.Flags); }); }
    public static PlaceWallStairsMsg? Decode(byte[] payload) =>
        Wire.Read<PlaceWallStairsMsg>(payload, r => new PlaceWallStairsMsg(r.ReadInt32(), r.ReadInt32(), r.ReadInt32(), r.ReadByte(), r.ReadByte()));
}
