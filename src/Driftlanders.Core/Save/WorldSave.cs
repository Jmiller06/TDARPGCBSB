using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Save;

/// <summary>One player as saved: who they are (by display name), where they stood and what they held.</summary>
public sealed record PlayerSave(string Name, bool IsHost, PlayerState State, Inventory Inventory);

/// <summary>
/// A whole world as written to disk: the seed it grows from, everything
/// players changed, the items lying about, the clock, and each player.
/// Engine-free, so it can be tested and reused by any front end.
/// </summary>
public sealed class WorldSave
{
    const uint Magic = 0x54465244;   // "DRFT"
    public const int FormatVersion = 3;
    /// <summary>
    /// The oldest format this version still loads. Raise it (to a plain number: the release workflow reads this line) when
    /// older saves stop loading or stop being playable, along with <see cref="FormatVersion"/>: the updater then warns
    /// players once more before they update (Miller, 0.5.2).
    /// </summary>
    public const int OldestReadable = 3;

    public int Seed { get; init; }
    public float TimeOfDay { get; init; }
    public double TotalDays { get; init; }
    public List<EditOp> Edits { get; init; } = new();
    public byte[] Drops { get; init; } = Array.Empty<byte>();
    public List<PlayerSave> Players { get; init; } = new();
    /// <summary>
    /// The quick slots of whoever saved, as the front end packs them (empty: none saved). It is
    /// written after everything else, so saves from before it existed still load, without it,
    /// and builds from before it existed load these saves and skip it.
    /// </summary>
    public byte[] Toolbar { get; set; } = Array.Empty<byte>();
    /// <summary>The Sporks (0.2.4), as <see cref="Mobs.EncodeSave"/> packs them; empty when there are none. Written last of all.</summary>
    public byte[] Sporks { get; init; } = Array.Empty<byte>();

    /// <summary>Captures a running world. Players are added by the caller, who knows their names.</summary>
    public static WorldSave Capture(IslandWorld world, DayNightClock clock) => new()
    {
        Seed = world.Seed,
        TimeOfDay = clock.TimeOfDay,
        TotalDays = clock.TotalDays,
        Edits = world.Edits.ToOps(),
        Drops = world.Drops.Encode(),
        Sporks = world.Mobs.EncodeSave(),
    };

    /// <summary>
    /// Builds the world this save describes and sets the clock to match. With <paramref name="landmarks"/> (the game
    /// does; tests of the format don't), the structures every world has are put in it if they aren't there yet
    /// (<see cref="Canvas.Landmarks"/>), and players saved where one now stands are moved off it.
    /// </summary>
    public IslandWorld Restore(DayNightClock clock, bool landmarks = false)
    {
        var world = new IslandWorld(Seed);
        if (landmarks)
        {
            Canvas.Landmarks.Raise(world, Edits);
            var hexes = Canvas.Landmarks.AltarHexes(world);
            var (aq, ar) = world.ArrivalTile;
            var (ax, ay) = Hex.Center(aq, ar);
            for (int i = 0; i < Players.Count; i++)
            {
                var p = Players[i];
                if (!hexes.Contains(Hex.FromPixel(p.State.X, p.State.Y))) continue;
                var s = p.State;
                s.X = ax; s.Y = ay; s.SafeX = ax; s.SafeY = ay;
                int top = world.ColumnTop(aq, ar);
                if (top != IslandWorld.NoGround) s.Z = top;
                Players[i] = p with { State = s };
            }
        }
        else foreach (var op in Edits) world.Edits.Apply(op);
        world.Drops.Decode(Drops);
        world.Mobs.DecodeSave(Sporks);
        clock.TimeOfDay = TimeOfDay;
        clock.TotalDays = TotalDays;
        return world;
    }

    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(Magic);
        w.Write(FormatVersion);
        w.Write(Seed);
        w.Write(TimeOfDay);
        w.Write(TotalDays);
        Blob(w, EditOp.EncodeList(Edits));
        Blob(w, Drops);
        w.Write(Players.Count);
        foreach (var p in Players)
        {
            w.Write(p.Name);
            w.Write(p.IsHost);
            var s = p.State;
            w.Write(s.X); w.Write(s.Y); w.Write(s.Z);
            w.Write(s.Health);
            w.Write(s.SafeX); w.Write(s.SafeY);
            w.Write(s.FaceX); w.Write(s.FaceY);
            Blob(w, p.Inventory.Encode());
        }
        // Spawn cots (0.2.4) come after the toolbar, so that goes in (maybe empty) whenever there are any.
        bool spawns = Players.Exists(p => p.State.HasSpawn);
        bool talents = Players.Exists(p => p.State.Talents.Any);   // talents (0.4.1) come after the experience
        bool xp = talents || Players.Exists(p => p.State.Xp > 0);   // experience (0.3.2) comes after the Sporks
        if (Toolbar.Length > 0 || spawns || Sporks.Length > 0 || xp) Blob(w, Toolbar);   // only when needed: a save without any of these is byte for byte what it always was
        if (spawns || Sporks.Length > 0 || xp)
        {
            using var sm = new MemoryStream();
            using var sw = new BinaryWriter(sm);
            for (int i = 0; i < Players.Count; i++)
            {
                var s = Players[i].State;
                if (!s.HasSpawn) continue;
                sw.Write(i); sw.Write(s.SpawnQ); sw.Write(s.SpawnR); sw.Write(s.SpawnLevel);
            }
            sw.Flush();
            Blob(w, sm.ToArray());
        }
        // The Sporks (0.2.4) come after those two, which are then always written, empty or not.
        if (Sporks.Length > 0 || xp) Blob(w, Sporks);
        // Each player's experience (0.3.2): player index, XP; only those who have any.
        if (xp)
        {
            using var xm = new MemoryStream();
            using var xw = new BinaryWriter(xm);
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].State.Xp > 0) { xw.Write(i); xw.Write(Players[i].State.Xp); }
            xw.Flush();
            Blob(w, xm.ToArray());
        }
        // Each player's talent ranks (0.4.1): player index, ranks; only those who have bought any.
        if (talents)
        {
            using var tm = new MemoryStream();
            using var tw = new BinaryWriter(tm);
            for (int i = 0; i < Players.Count; i++)
                if (Players[i].State.Talents.Any) { tw.Write(i); tw.Write(Players[i].State.Talents.Bits); }
            tw.Flush();
            Blob(w, tm.ToArray());
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Null for anything that isn't a save this version can read.</summary>
    public static WorldSave? Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            if (r.ReadUInt32() != Magic || r.ReadInt32() is < OldestReadable or > FormatVersion) return null;
            int seed = r.ReadInt32();
            float tod = r.ReadSingle();
            double days = r.ReadDouble();
            var edits = EditOp.DecodeList(Blob(r));
            var drops = Blob(r);
            if (edits == null) return null;
            int n = r.ReadInt32();
            if (n < 0 || n > 10_000) return null;
            var players = new List<PlayerSave>(n);
            for (int i = 0; i < n; i++)
            {
                string name = r.ReadString();
                bool host = r.ReadBoolean();
                float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadSingle();
                int health = r.ReadInt32();
                float safeX = r.ReadSingle(), safeY = r.ReadSingle(), faceX = r.ReadSingle(), faceY = r.ReadSingle();
                // Everyone comes back standing: a save made mid-fall puts you at your last safe spot.
                var s = PlayerState.SpawnAt(x, y);
                s.Z = z; s.Health = health; s.SafeX = safeX; s.SafeY = safeY; s.FaceX = faceX; s.FaceY = faceY;
                s.OnGround = false;   // let the first tick settle them onto whatever is there now
                var inv = Inventory.Decode(Blob(r));
                if (inv == null) return null;
                players.Add(new PlayerSave(name, host, s, inv));
            }
            // What newer builds add comes after the players; an older save simply ends here.
            byte[] toolbar = Array.Empty<byte>();
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                try { toolbar = Blob(r); }
                catch (Exception e) when (e is EndOfStreamException or FormatException) { }
            }
            // Then where each player last slept (0.2.4): player index, q, r, level.
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                try
                {
                    using var sr = new BinaryReader(new MemoryStream(Blob(r)));
                    while (sr.BaseStream.Length - sr.BaseStream.Position >= 16)
                    {
                        int i = sr.ReadInt32(), q = sr.ReadInt32(), rr = sr.ReadInt32(), level = sr.ReadInt32();
                        if (i < 0 || i >= players.Count) continue;
                        var s = players[i].State;
                        s.HasSpawn = true; s.SpawnQ = q; s.SpawnR = rr; s.SpawnLevel = level;
                        players[i] = players[i] with { State = s };
                    }
                }
                catch (Exception e) when (e is EndOfStreamException or FormatException) { }
            }
            byte[] sporks = Array.Empty<byte>();
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                try { sporks = Blob(r); }
                catch (Exception e) when (e is EndOfStreamException or FormatException) { }
            }
            // Then each player's experience (0.3.2): player index, XP.
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                try
                {
                    using var xr = new BinaryReader(new MemoryStream(Blob(r)));
                    while (xr.BaseStream.Length - xr.BaseStream.Position >= 8)
                    {
                        int i = xr.ReadInt32(), xp = xr.ReadInt32();
                        if (i < 0 || i >= players.Count || xp < 0) continue;
                        var s = players[i].State;
                        s.Xp = xp;
                        players[i] = players[i] with { State = s };
                    }
                }
                catch (Exception e) when (e is EndOfStreamException or FormatException) { }
            }
            // Then each player's talent ranks (0.4.1): player index, ranks.
            if (r.BaseStream.Position < r.BaseStream.Length)
            {
                try
                {
                    using var tr = new BinaryReader(new MemoryStream(Blob(r)));
                    while (tr.BaseStream.Length - tr.BaseStream.Position >= 12)
                    {
                        int i = tr.ReadInt32();
                        ulong bits = tr.ReadUInt64();
                        if (i < 0 || i >= players.Count) continue;
                        var s = players[i].State;
                        s.Talents = new TalentRanks(bits);
                        players[i] = players[i] with { State = s };
                    }
                }
                catch (Exception e) when (e is EndOfStreamException or FormatException) { }
            }
            return new WorldSave { Seed = seed, TimeOfDay = tod, TotalDays = days, Edits = edits, Drops = drops, Players = players, Toolbar = toolbar, Sporks = sporks };
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException or FormatException)
        {
            return null;
        }
    }

    /// <summary>How a player is written: someone caught mid-fall is saved at their last safe spot.</summary>
    public static PlayerSave PlayerOf(string name, bool isHost, PlayerState s, Inventory inv)
    {
        if (s.Mode == PlayerMode.Falling) { s.X = s.SafeX; s.Y = s.SafeY; s.Z = 0; }
        if (s.Mode == PlayerMode.Sleeping) s.Mode = PlayerMode.Walking;   // back up, standing on the cot
        var copy = new Inventory();
        copy.CopyFrom(inv);
        return new PlayerSave(name, isHost, s, copy);
    }

    static void Blob(BinaryWriter w, byte[] data) { w.Write(data.Length); w.Write(data); }

    static byte[] Blob(BinaryReader r)
    {
        int n = r.ReadInt32();
        if (n < 0 || n > 64_000_000) throw new FormatException();
        var b = r.ReadBytes(n);
        if (b.Length != n) throw new EndOfStreamException();
        return b;
    }
}
