using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// The creatures in the world, as a herd: the list, who comes and goes, and what goes between the host and
/// everyone else. What each kind of creature does is in its own class (<see cref="Spork"/>,
/// <see cref="DoomDropper"/>), and new ones come from <see cref="MobFactory"/>.
///
/// Only the host runs <see cref="Step"/> and <see cref="Attack"/>; it sends the whole list to the others a few
/// times a second and they just draw it. Sporks are saved with the world (0.2.4); Doom Droppers are not.
/// </summary>
public sealed class Mobs
{
    /// <summary>The list is sent in one packet that must not be split up, so it stays short.</summary>
    public const int MaxMobs = 40;
    /// <summary>How far a swing reaches from the player, and how wide it is to each side of where they aim.</summary>
    public const float AttackReach = 24f, AttackHalfAngle = 65f * MathF.PI / 180f;
    /// <summary>Anything this close is hit wherever the swing points.</summary>
    public const float AttackPointBlank = 7f;
    /// <summary>A creature this far from everyone is forgotten.</summary>
    public const float ForgetRange = 1100f;
    const float SpawnEvery = 1f;

    /// <summary>A Doom Dropper comes for each player out in the open about this often, in game days.</summary>
    public float DoomMinDays = 0.5f, DoomMaxDays = 2f;   // Miller, 0.3.3: half a day to two days apart
    /// <summary>No Doom Dropper before this (days since the world began): the world starts at 0.30, so the first full day is quiet (Miller, 0.3.3).</summary>
    public double DoomQuietUntil = 1.3;
    readonly Dictionary<int, float> _doomIn = new();

    readonly List<MobKind> _kills = new();
    /// <summary>The kinds of creature the last <see cref="Attack"/> killed (for experience, 0.3.2).</summary>
    public IReadOnlyList<MobKind> Kills => _kills;
    /// <summary>The experience the creatures the last <see cref="Attack"/> killed are worth, in all (a boar is worth more than a sow).</summary>
    public int KillExperience { get; private set; }

    /// <summary>How far the blows that came back in the last <see cref="Attack"/> shove the player, in world pixels.</summary>
    public float CounterKnockback { get; private set; }

    readonly List<MobHit> _hits = new();
    /// <summary>The players creatures hurt in the last <see cref="Step"/>.</summary>
    public IReadOnlyList<MobHit> Hits => _hits;

    readonly List<EditOp> _edits = new();
    /// <summary>What creatures changed in the world in the last <see cref="Step"/> (a Grub Root rooted up): the host sends these on.</summary>
    public IReadOnlyList<EditOp> Edits => _edits;
    /// <summary>Babies born in the last <see cref="Step"/>, by id.</summary>
    public int Born { get; internal set; }

    readonly List<Mob> _list = new();
    readonly Random _rng;
    int _nextId = 1;
    float _spawnTimer, _grablinTimer;

    /// <summary>Do Grablins turn up at night? (Off in tests and set-up scenes that want none.)</summary>
    public bool GrablinsOut = true;
    /// <summary>Do creatures turn up by themselves (Sporks by day, Grablins by night, Doom Droppers from the sky)? Not in a dungeon area (0.5.1).</summary>
    public bool Wild = true;

    public IReadOnlyList<Mob> All => _list;

    public Mobs(int seed = 0) { _rng = new Random(seed ^ 0x5907C); }

    // What a creature needs of the herd while it takes its turn.
    internal Random Rng => _rng;
    internal float Range(float lo, float hi) => lo + (float)_rng.NextDouble() * (hi - lo);
    internal List<EditOp> EditsOut => _edits;
    internal void Hurts(MobHit hit) => _hits.Add(hit);

    /// <summary>Sporks come out from dawn to dusk.</summary>
    public static bool IsDaylight(DayNightClock clock) => clock.TimeOfDay >= 0.25f && clock.TimeOfDay < 0.75f;

    /// <summary>Puts a creature at a spot (spawning, tests and set-up). Returns its id, or 0 when the world is full.</summary>
    public int Add(MobKind kind, float x, float y, float z)
    {
        if (_list.Count >= MaxMobs || MobFactory.Create(kind) is not { } m) return 0;
        float a = (float)(_rng.NextDouble() * Math.PI * 2);
        m.Id = _nextId++; m.X = x; m.Y = y; m.Z = z; m.FaceX = MathF.Cos(a); m.FaceY = MathF.Sin(a);
        m.ActTime = Range(0.3f, 1.5f);
        int wanders = _rng.Next(1, 4);   // drawn for every kind, so the same seed gives the same creatures as in 0.2
        if (m is Spork spork) spork.WandersLeft = wanders;
        _list.Add(m);
        return m.Id;
    }

    /// <summary>The creature with that id, of that kind, or null.</summary>
    public T? Find<T>(int id) where T : Mob
    {
        foreach (var m in _list) if (m.Id == id) return m as T;
        return null;
    }

    /// <summary>Turns a creature to look along (fx, fy) (tests and set-up). False when there is none with that id.</summary>
    public bool Face(int id, float fx, float fy)
    {
        float len = MathF.Sqrt(fx * fx + fy * fy);
        if (Find<Mob>(id) is not { } m || !(len > 0.001f)) return false;
        m.FaceX = fx / len; m.FaceY = fy / len;
        return true;
    }

    /// <summary>Changes a creature outright (tests and set-up). False when there is none of that kind with that id.</summary>
    public bool Change<T>(int id, Action<T> change) where T : Mob
    {
        if (Find<T>(id) is not { } m) return false;
        change(m);
        m.Id = id;
        return true;
    }

    /// <summary>
    /// A player holds a Grub Root out to a Spork (Miller, 0.2.4): a grown one in reach takes it and goes into mating
    /// mode. False when there is no such Spork, or it is already in that mood, running, or a baby.
    /// </summary>
    public bool Feed(int id, in PlayerState s, double nowDays = 0) => Find<Spork>(id)?.Feed(s, nowDays) ?? false;

    /// <summary>Makes a Spork a baby, due to grow up on that day (tests and set-up).</summary>
    public void MakeBaby(int id, double growAt) => Find<Spork>(id)?.MakeBaby(growAt);

    // ---------------------------------------------------------------- tick

    /// <summary>One tick on the host: new clumps turn up by day, and everyone does their thing.</summary>
    /// <param name="held">What each player has in hand (Sporks follow a Grub Root), if known.</param>
    /// <param name="nowDays">The clock, for babies growing up.</param>
    public void Step(IslandWorld world, float dt, IReadOnlyDictionary<int, PlayerState> players, bool daylight,
        IReadOnlyDictionary<int, ItemId>? held = null, double nowDays = 0, bool night = false)
    {
        _edits.Clear();
        Born = 0;
        _spawnTimer -= dt;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = SpawnEvery;
            if (daylight && Wild) foreach (var p in players.Values) Spork.TrySpawnNear(this, world, p);
        }
        // Night Grablins creep out of the dark (Miller, 0.3.2).
        _grablinTimer -= dt;
        if (_grablinTimer <= 0f)
        {
            _grablinTimer = Grablin.SpawnEvery;
            if (night && GrablinsOut && Wild) foreach (var p in players.Values) Grablin.TrySpawnNear(this, world, p);
        }
        _hits.Clear();
        if (Wild) StepDoom(world, dt, players, nowDays);

        var tick = new MobTick(world, dt, players, held, nowDays, daylight);
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            if (!m.Kept && !Near(players, m.X, m.Y, ForgetRange)) { _list.RemoveAt(i); continue; }
            if (!m.Step(this, tick)) _list.RemoveAt(i);
        }
        Spork.KeepApart(_list, world, dt);
    }

    static bool Near(IReadOnlyDictionary<int, PlayerState> players, float x, float y, float range)
    {
        foreach (var p in players.Values)
            if ((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= range * range) return true;
        return false;
    }

    // ---------------------------------------------------------------- Doom Droppers coming

    /// <summary>Each player's wait runs down; when it is up and they are out in the open, one starts to fall on them.
    /// The wait only starts running once the world's first day is over.</summary>
    void StepDoom(IslandWorld world, float dt, IReadOnlyDictionary<int, PlayerState> players, double nowDays)
    {
        foreach (var (id, p) in players)
        {
            if (!_doomIn.TryGetValue(id, out float left)) left = Range(DoomMinDays, DoomMaxDays) * SimConfig.DayLengthSeconds;
            if (nowDays >= DoomQuietUntil) left -= dt;
            if (left <= 0f)
                left = DropOn(world, id, p) ? Range(DoomMinDays, DoomMaxDays) * SimConfig.DayLengthSeconds : Range(20f, 60f);   // under cover: it looks again shortly
            _doomIn[id] = left;
        }
    }

    /// <summary>
    /// Starts a Doom Dropper falling on a player, if they are walking about under the open sky. Returns whether it did.
    /// </summary>
    public bool DropOn(IslandWorld world, int player, in PlayerState p)
    {
        if (p.Mode != PlayerMode.Walking || !DoomDropper.UnderOpenSky(world, p.X, p.Y, p.Z)) return false;
        if (Canvas.Landmarks.Shelters(world, p)) return false;   // none come for you on the altar (Miller, 0.4.3)
        int id = Add(MobKind.DoomDropper, p.X, p.Y, p.Z);
        if (id == 0) return false;
        Find<DoomDropper>(id)!.StartFall(player);
        return true;
    }

    /// <summary>Puts a Doom Dropper on the ground, already after whoever is nearest (tests and set-up).</summary>
    public int AddDropper(float x, float y, float z)
    {
        int id = Add(MobKind.DoomDropper, x, y, z);
        if (id != 0) Find<DoomDropper>(id)!.StartOnGround();
        return id;
    }

    /// <summary>Puts a Night Grablin at a spot, already creeping up on a player (tests and set-up).</summary>
    public int AddGrablin(float x, float y, float z, int stalking = 0)
    {
        int id = Add(MobKind.Grablin, x, y, z);
        if (id != 0 && stalking != 0) Find<Grablin>(id)!.StartStalking(stalking);
        return id;
    }

    /// <summary>
    /// A Stone Hermit gets up where it was passing for a stone (0.4.4). Struck by a player, it goes for them, and that
    /// blow has already told; with the ground dug from under it, for whoever is nearest. Its id, or 0 when the world is full.
    /// </summary>
    public int AddHermit(float x, float y, float z, bool big, int struckBy = 0, int damage = 0)
    {
        int id = Add(MobKind.StoneHermit, x, y, z);
        if (id != 0) Find<StoneHermit>(id)!.Rise(big, struckBy, damage);
        return id;
    }

    /// <summary>Leaves a Doom Dropper sitting dazed, as after a miss (tests and set-up).</summary>
    public void Daze(int id) => Find<DoomDropper>(id)?.Daze();

    // ---------------------------------------------------------------- fighting

    /// <summary>
    /// A player swings a weapon: every creature in the arc in front of them
    /// is hurt and runs from them. One that dies leaves its drop where it
    /// stood. One that was facing the player when hit, and lives, strikes
    /// back before it runs: <paramref name="counter"/> is the health that
    /// costs the player in all. Returns how many were hit.
    /// </summary>
    public int Attack(IslandWorld world, in PlayerState s, float dirX, float dirY, int damage) => Attack(world, s, dirX, dirY, damage, out _, out _, out _);

    public int Attack(IslandWorld world, in PlayerState s, float dirX, float dirY, int damage, out int counter) => Attack(world, s, dirX, dirY, damage, out counter, out _, out _);

    /// <param name="knockX">With <paramref name="knockY"/>: which way the blows that came back shove the player (unit vector, or zero).</param>
    /// <param name="tool">What is swung. Only a pickaxe hurts a Doom Dropper; anything else just sends it sliding.</param>
    public int Attack(IslandWorld world, in PlayerState s, float dirX, float dirY, int damage, out int counter, out float knockX, out float knockY, ToolKind tool = ToolKind.Axe, int player = 0, int target = 0)
    {
        counter = 0; knockX = 0; knockY = 0;
        _kills.Clear(); KillExperience = 0;
        if (damage <= 0) return 0;
        var blow = new Blow { World = world, Damage = damage, Tool = tool, DirX = dirX, DirY = dirY, Player = player };
        int hits = 0;
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            float dx = m.X - s.X, dy = m.Y - s.Y;
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > AttackReach + Spork.BodyRadius || MathF.Abs(m.Z - s.Z) > 1.5f) continue;
            // A swing through the air passes over babies: only one aimed at the baby itself hits it (Miller, 0.3.3).
            if (m is Spork { Baby: true } && m.Id != target) continue;
            if (dist > AttackPointBlank)
            {
                float dot = (dx * dirX + dy * dirY) / dist;
                if (dot < MathF.Cos(AttackHalfAngle)) continue;
            }
            (blow.Dx, blow.Dy, blow.Dist) = (dx, dy, dist);
            var result = m.TakeBlow(this, ref blow);
            if (result == BlowResult.Untouched) continue;
            hits++;
            if (result == BlowResult.Killed) { _kills.Add(m.Kind); KillExperience += m.Experience; _list.RemoveAt(i); }
        }
        CounterKnockback = MathF.Max(blow.KnockDistance, Spork.CounterKnockback);
        counter = blow.Counter; knockX = blow.KnockX; knockY = blow.KnockY;
        float knock = MathF.Sqrt(knockX * knockX + knockY * knockY);
        if (knock > 0.001f) { knockX /= knock; knockY /= knock; } else { knockX = 0; knockY = 0; }
        return hits;
    }

    // ---------------------------------------------------------------- wire

    /// <summary>
    /// The Sporks as a saved world keeps them (Miller, 0.2.4): where each is, what it is doing, and whether it is a
    /// baby, in mating mode, or one the players have a hand in. Empty when there are none.
    /// </summary>
    public byte[] EncodeSave()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        int n = 0;
        foreach (var m in _list) if (m is Spork) n++;
        if (n == 0) return Array.Empty<byte>();
        w.Write((byte)2);   // layout version (2 since 0.3.3: boars and the breeding wait)
        w.Write((ushort)n);
        foreach (var m in _list) if (m is Spork spork) spork.WriteSave(w);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Puts saved Sporks back in the world (in place of any there). False if the data is not what <see cref="EncodeSave"/> writes.</summary>
    public bool DecodeSave(byte[] data)
    {
        if (data.Length == 0) return true;
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int layout = r.ReadByte();
            if (layout is not (1 or 2)) return false;
            int n = r.ReadUInt16();
            var list = new List<Mob>(n);
            for (int i = 0; i < n; i++)
            {
                var m = MobFactory.Create<Spork>();
                if (m.ReadSave(r, layout, _rng) && list.Count < MaxMobs) { m.Id = _nextId++; list.Add(m); }
            }
            _list.RemoveAll(m => m is Spork);
            _list.AddRange(list);
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }

    /// <summary>The list as the host sends it: 19 bytes a creature, so a full world still fits one packet.</summary>
    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)_list.Count);
        foreach (var m in _list)
        {
            w.Write((ushort)m.Id); w.Write((byte)m.Kind); w.Write(m.X); w.Write(m.Y);
            w.Write((short)Math.Clamp(MathF.Round(m.Z * 64f), short.MinValue, short.MaxValue));
            w.Write((byte)(int)MathF.Round((MathF.Atan2(m.FaceY, m.FaceX) + MathF.PI) / (2 * MathF.PI) * 255f));
            w.Write((byte)((int)m.Act | m.WireFlags));   // the act, and the kind's two flags in its top bits (0.2.4)
            w.Write((byte)Math.Clamp(m.Health, 0, 255));
            w.Write((byte)Math.Clamp((int)(m.Hurt * 30f), 0, 255));
            w.Write(m.WireAux);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Client: replace the list with the host's. False (and no change) if the data is malformed.</summary>
    public bool Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int n = r.ReadByte();
            var list = new List<Mob>(n);
            for (int i = 0; i < n; i++)
            {
                int id = r.ReadUInt16();
                var kind = (MobKind)r.ReadByte();
                float x = r.ReadSingle(), y = r.ReadSingle(), z = r.ReadInt16() / 64f;
                float a = r.ReadByte() / 255f * 2 * MathF.PI - MathF.PI;
                int act = r.ReadByte();
                int health = r.ReadByte();
                float hurt = r.ReadByte() / 30f;
                ushort aux = r.ReadUInt16();
                if (MobFactory.Create(kind) is not { } m) continue;   // a kind from a newer version: its bytes are read and it is left out
                m.Id = id; m.X = x; m.Y = y; m.Z = z;
                m.FaceX = MathF.Cos(a); m.FaceY = MathF.Sin(a);
                m.Act = (MobAct)(act & 0x3F); m.ReadWireFlags(act);
                m.Health = health; m.Hurt = hurt; m.ReadWireAux(aux);
                if (!float.IsNaN(m.X) && !float.IsNaN(m.Y) && list.Count < MaxMobs) list.Add(m);
            }
            _list.Clear();
            _list.AddRange(list);
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }
}
