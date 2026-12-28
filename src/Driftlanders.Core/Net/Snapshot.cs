using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Net;

/// <summary>One player's entry in a snapshot, as the host sees it.</summary>
/// <param name="Worn">What they wear, one item byte per <see cref="Items.EquipSlot"/> (0.3.3), so everyone draws it on them; null for nothing.</param>
public readonly record struct PlayerSnapshot(int PeerId, int LastInputSeq, PlayerState State, byte[]? Worn = null);

/// <summary>
/// The host's view of the world for one tick, sent to every client.
/// Kept engine-agnostic: the game only carries the bytes.
/// </summary>
public sealed class Snapshot
{
    public const byte FormatVersion = 7;   // 7 (0.5.1): which of the host's worlds it is of; 6 (0.4.1): talents; 3 (0.2.2): crouch and sprint byte per player; 4 (0.3.2): experience; 5 (0.3.3): equipment

    /// <summary>Which of the host's worlds this is a picture of (0.5.1): 0 the sandbox world, others dungeon areas.</summary>
    public int World { get; init; }
    public int Tick { get; init; }
    public float TimeOfDay { get; init; }
    public List<PlayerSnapshot> Players { get; init; } = new();

    public byte[] Encode()
    {
        using var ms = new MemoryStream(16 + Players.Count * 48);
        using var w = new BinaryWriter(ms);
        w.Write(FormatVersion);
        w.Write(World);
        w.Write(Tick);
        w.Write(TimeOfDay);
        w.Write((byte)Players.Count);
        foreach (var p in Players)
        {
            var s = p.State;
            w.Write(p.PeerId);
            w.Write(p.LastInputSeq);
            w.Write(s.X); w.Write(s.Y);
            w.Write((short)s.Health);
            w.Write((byte)s.Mode);
            w.Write(s.FallTime);
            w.Write(s.SafeX); w.Write(s.SafeY);
            w.Write(s.FaceX); w.Write(s.FaceY);
            w.Write(s.Z); w.Write(s.VZ); w.Write(s.OnGround);
            w.Write((byte)((s.Crouched ? 1 : 0) | (s.Sprinting ? 2 : 0) | (s.HasSpawn ? 4 : 0)));
            w.Write(s.Xp);
            w.Write(s.Talents.Bits);
            var worn = p.Worn ?? System.Array.Empty<byte>();
            w.Write((byte)worn.Length);
            w.Write(worn);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Returns null for data that is malformed or from another version.</summary>
    public static Snapshot? Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadByte() != FormatVersion) return null;
            int world = r.ReadInt32();
            int tick = r.ReadInt32();
            float tod = r.ReadSingle();
            int count = r.ReadByte();
            var players = new List<PlayerSnapshot>(count);
            for (int i = 0; i < count; i++)
            {
                int peer = r.ReadInt32();
                int seq = r.ReadInt32();
                var s = new PlayerState
                {
                    X = r.ReadSingle(), Y = r.ReadSingle(),
                    Health = r.ReadInt16(),
                    Mode = (PlayerMode)r.ReadByte(),
                    FallTime = r.ReadSingle(),
                    SafeX = r.ReadSingle(), SafeY = r.ReadSingle(),
                    FaceX = r.ReadSingle(), FaceY = r.ReadSingle(),
                    Z = r.ReadSingle(), VZ = r.ReadSingle(), OnGround = r.ReadBoolean(),
                };
                byte pose = r.ReadByte();
                s.Crouched = (pose & 1) != 0;
                s.Sprinting = (pose & 2) != 0;
                s.HasSpawn = (pose & 4) != 0;   // whether you have a cot to respawn at (0.2.4); where is the host's business
                s.Xp = r.ReadInt32();
                s.Talents = new TalentRanks(r.ReadUInt64());
                int wornCount = r.ReadByte();
                var worn = r.ReadBytes(wornCount);
                if (worn.Length != wornCount) return null;
                players.Add(new PlayerSnapshot(peer, seq, s, wornCount > 0 ? worn : null));
            }
            return new Snapshot { World = world, Tick = tick, TimeOfDay = tod, Players = players };
        }
        catch (EndOfStreamException)
        {
            return null;
        }
    }
}
