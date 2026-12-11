using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Every kind of creature. Values go over the network: only append.</summary>
public enum MobKind : byte { Spork = 1 }

/// <summary>What a creature is doing right now. Values go over the network: only append.</summary>
public enum MobAct : byte
{
    Idle = 0, Wander = 1, Root = 2, Flee = 3,
    /// <summary>Lunging at whoever just hit it from the front; it runs as soon as this is over.</summary>
    Strike = 4,
}

/// <summary>A creature in the world. Position is its feet, in world pixels; Z in levels.</summary>
public struct Mob
{
    public int Id;
    public MobKind Kind;
    public float X, Y, Z;
    /// <summary>Which way it looks and walks. Unit vector.</summary>
    public float FaceX, FaceY;
    public int Health;
    public MobAct Act;
    /// <summary>Seconds left of what it is doing.</summary>
    public float ActTime;
    /// <summary>Walks still to take before it settles down to root.</summary>
    public int WandersLeft;
    /// <summary>Seconds since it was last hit (large if never), for the flash.</summary>
    public float Hurt;
}

/// <summary>
/// The creatures in the world. Only the host runs <see cref="Step"/> and
/// <see cref="Attack"/>; it sends the whole list to the others a few times a
/// second and they just draw it. Creatures are not saved: a loaded world
/// fills up again by itself.
///
/// Sporks: six-legged wild pigs. They turn up in clumps of one to three
/// during the day, amble about, root in the ground, and run for a few
/// seconds when hit. One that is hit while it faces its attacker gores
/// them first.
/// </summary>
public sealed class Mobs
{
    /// <summary>The list is sent in one packet that must not be split up, so it stays short.</summary>
    public const int MaxMobs = 40;
    public const int SporkHealth = 50;
    public const float WanderSpeed = 20f, FleeSpeed = 72f;
    public const float FleeSeconds = 3f;
    /// <summary>Health a Spork takes off someone who hits it while it is facing them.</summary>
    public const int CounterDamage = 10;
    /// <summary>How far, in world pixels, that blow shoves them back.</summary>
    public const float CounterKnockback = 6f;
    /// <summary>It counts as facing its attacker when they are within this angle of where it looks.</summary>
    public const float CounterHalfAngle = 60f * MathF.PI / 180f;
    /// <summary>The lunge that goes with the counterattack: how long it lasts and how fast it goes.</summary>
    public const float StrikeSeconds = 0.25f, StrikeSpeed = 36f;
    /// <summary>How far a swing reaches from the player, and how wide it is to each side of where they aim.</summary>
    public const float AttackReach = 24f, AttackHalfAngle = 65f * MathF.PI / 180f;
    /// <summary>Anything this close is hit wherever the swing points.</summary>
    public const float AttackPointBlank = 7f;
    const float BodyRadius = 4f, BodyHeight = 0.8f;
    /// <summary>Creatures this near a player count toward their share; fewer than <see cref="NearTarget"/> and more turn up.</summary>
    public const float NearRange = 700f;
    public const int NearTarget = 5;
    /// <summary>A creature this far from everyone is forgotten.</summary>
    public const float ForgetRange = 1100f;
    /// <summary>New clumps appear at least this far off to the side, or this far up or down, so nobody sees them pop in.</summary>
    const float SpawnMinX = 340f, SpawnMinY = 400f, SpawnMax = 560f;
    const float SpawnEvery = 1f;

    readonly List<Mob> _list = new();
    readonly Random _rng;
    int _nextId = 1;
    float _spawnTimer;

    public IReadOnlyList<Mob> All => _list;

    public Mobs(int seed = 0) { _rng = new Random(seed ^ 0x5907C); }

    /// <summary>Sporks come out from dawn to dusk.</summary>
    public static bool IsDaylight(DayNightClock clock) => clock.TimeOfDay >= 0.25f && clock.TimeOfDay < 0.75f;

    /// <summary>Puts a creature at a spot (spawning, tests and set-up). Returns its id, or 0 when the world is full.</summary>
    public int Add(MobKind kind, float x, float y, float z)
    {
        if (_list.Count >= MaxMobs) return 0;
        float a = (float)(_rng.NextDouble() * Math.PI * 2);
        _list.Add(new Mob
        {
            Id = _nextId++, Kind = kind, X = x, Y = y, Z = z, FaceX = MathF.Cos(a), FaceY = MathF.Sin(a),
            Health = SporkHealth, Act = MobAct.Idle, ActTime = Range(0.3f, 1.5f), WandersLeft = _rng.Next(1, 4), Hurt = 99f,
        });
        return _nextId - 1;
    }

    /// <summary>Turns a creature to look along (fx, fy) (tests and set-up). False when there is none with that id.</summary>
    public bool Face(int id, float fx, float fy)
    {
        float len = MathF.Sqrt(fx * fx + fy * fy);
        int i = _list.FindIndex(m => m.Id == id);
        if (i < 0 || !(len > 0.001f)) return false;
        var m = _list[i];
        m.FaceX = fx / len; m.FaceY = fy / len;
        _list[i] = m;
        return true;
    }

    float Range(float lo, float hi) => lo + (float)_rng.NextDouble() * (hi - lo);

    // ---------------------------------------------------------------- tick

    /// <summary>One tick on the host: new clumps turn up by day, and everyone does their thing.</summary>
    public void Step(IslandWorld world, float dt, IReadOnlyDictionary<int, PlayerState> players, bool daylight)
    {
        _spawnTimer -= dt;
        if (_spawnTimer <= 0f)
        {
            _spawnTimer = SpawnEvery;
            if (daylight) foreach (var p in players.Values) TrySpawnNear(world, p);
        }

        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            if (!Near(players, m.X, m.Y, ForgetRange)) { _list.RemoveAt(i); continue; }

            // The ground went from under it: it drops to what is below, or is lost to the sky.
            int floor = world.FloorBelowAtPixel(m.X, m.Y, m.Z, 1f);
            if (floor == IslandWorld.NoGround) { _list.RemoveAt(i); continue; }
            m.Z = floor;

            m.Hurt = MathF.Min(m.Hurt + dt, 99f);
            m.ActTime -= dt;
            switch (m.Act)
            {
                case MobAct.Idle:
                    if (m.ActTime <= 0f)
                    {
                        if (m.WandersLeft > 0)
                        {
                            m.WandersLeft--;
                            float a = (float)(_rng.NextDouble() * Math.PI * 2);
                            m.FaceX = MathF.Cos(a); m.FaceY = MathF.Sin(a);
                            m.Act = MobAct.Wander; m.ActTime = Range(0.8f, 2.2f);
                        }
                        else
                        {
                            m.Act = MobAct.Root; m.ActTime = Range(2.5f, 5f);
                            m.WandersLeft = _rng.Next(1, 4);
                        }
                    }
                    break;
                case MobAct.Wander:
                    if (!Walk(world, ref m, m.FaceX, m.FaceY, WanderSpeed * dt) || m.ActTime <= 0f)
                    { m.Act = MobAct.Idle; m.ActTime = Range(0.4f, 1.5f); }
                    break;
                case MobAct.Root:
                    if (m.ActTime <= 0f) { m.Act = MobAct.Idle; m.ActTime = Range(0.5f, 1.5f); }
                    break;
                case MobAct.Strike:
                    // A short lunge at whoever hit it, then it turns tail.
                    Walk(world, ref m, m.FaceX, m.FaceY, StrikeSpeed * dt);
                    if (m.ActTime <= 0f) { m.Act = MobAct.Flee; m.ActTime = FleeSeconds; m.FaceX = -m.FaceX; m.FaceY = -m.FaceY; }
                    break;
                case MobAct.Flee:
                    if (!Walk(world, ref m, m.FaceX, m.FaceY, FleeSpeed * dt))
                    {
                        // Cornered by a cliff or a tree: it veers off to one side or the other.
                        float turn = (_rng.Next(2) == 0 ? 1f : -1f) * Range(0.9f, 2.2f);
                        float c = MathF.Cos(turn), s = MathF.Sin(turn);
                        (m.FaceX, m.FaceY) = (m.FaceX * c - m.FaceY * s, m.FaceX * s + m.FaceY * c);
                    }
                    if (m.ActTime <= 0f) { m.Act = MobAct.Idle; m.ActTime = Range(0.6f, 1.6f); m.WandersLeft = _rng.Next(1, 4); }
                    break;
            }
            _list[i] = m;
        }
    }

    /// <summary>Can a creature stand at (x, y) coming from height z? Ground to stand on within a block up or down, and nothing in the way.</summary>
    static bool CanStand(IslandWorld world, float x, float y, float z)
    {
        int floor = world.FloorBelowAtPixel(x, y, z, 1f);
        if (floor == IslandWorld.NoGround || floor < z - 1.001f) return false;
        return !world.BodyBlockedAtPixel(x, y, z, BodyRadius, BodyHeight, 1f) && !world.HitsTree(x, y, BodyRadius, z);
    }

    /// <summary>Moves a creature a step if the way is clear, also a little further on, so it turns before an edge instead of at it.</summary>
    static bool Walk(IslandWorld world, ref Mob m, float dx, float dy, float dist)
    {
        float nx = m.X + dx * dist, ny = m.Y + dy * dist;
        if (!CanStand(world, nx, ny, m.Z) || !CanStand(world, nx + dx * 7f, ny + dy * 7f, m.Z)) return false;
        if (world.WallBlocksMove(m.X, m.Y, nx, ny, m.Z, BodyRadius, BodyHeight)) return false;
        m.X = nx; m.Y = ny;
        m.Z = world.FloorBelowAtPixel(nx, ny, m.Z, 1f);
        return true;
    }

    static bool Near(IReadOnlyDictionary<int, PlayerState> players, float x, float y, float range)
    {
        foreach (var p in players.Values)
            if ((p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) <= range * range) return true;
        return false;
    }

    // ---------------------------------------------------------------- spawning

    /// <summary>Open natural grass with ground all round it: no tree, nothing built or dug there.</summary>
    public static bool CanSpawnAt(IslandWorld world, int q, int r)
    {
        if (!world.IsGround(q, r) || world.GetTile(q, r) is not (TileKind.Grass or TileKind.GrassDark or TileKind.Flowers)) return false;
        if (world.ColumnTop(q, r) != world.NaturalHeight(q, r) || world.Edits.BlocksIn(q, r).Count > 0 || world.TreeAt(q, r) != null) return false;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!world.IsGround(q + dq, r + dr) || Math.Abs(world.ColumnTop(q + dq, r + dr) - world.ColumnTop(q, r)) > 1) return false;
        return true;
    }

    void TrySpawnNear(IslandWorld world, in PlayerState p)
    {
        if (p.Mode != PlayerMode.Walking || _list.Count >= MaxMobs) return;
        int near = 0;
        foreach (var m in _list)
            if ((m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y) <= NearRange * NearRange) near++;
        if (near >= NearTarget) return;

        for (int attempt = 0; attempt < 6; attempt++)
        {
            float dx = Range(-SpawnMax, SpawnMax), dy = Range(-SpawnMax, SpawnMax);
            if (MathF.Abs(dx) < SpawnMinX && MathF.Abs(dy) < SpawnMinY) continue;
            var (q, r) = Hex.FromPixel(p.X + dx, p.Y + dy);
            if (!CanSpawnAt(world, q, r)) continue;
            // A clump of one to three: the first in that hex, the others in hexes beside it.
            int count = _rng.Next(1, 4), start = _rng.Next(6);
            Place(world, q, r);
            for (int k = 0, placed = 1; k < 6 && placed < count; k++)
            {
                var (dq, dr) = Hex.Neighbors[(start + k) % 6];
                if (!CanSpawnAt(world, q + dq, r + dr)) continue;
                Place(world, q + dq, r + dr);
                placed++;
            }
            return;
        }
    }

    void Place(IslandWorld world, int q, int r)
    {
        var (cx, cy) = Hex.Center(q, r);
        Add(MobKind.Spork, cx + Range(-4f, 4f), cy + Range(-3f, 3f), world.ColumnTop(q, r));
    }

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
    public int Attack(IslandWorld world, in PlayerState s, float dirX, float dirY, int damage, out int counter, out float knockX, out float knockY)
    {
        counter = 0; knockX = 0; knockY = 0;
        if (damage <= 0) return 0;
        int hits = 0;
        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            float dx = m.X - s.X, dy = m.Y - s.Y;
            float dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > AttackReach + BodyRadius || MathF.Abs(m.Z - s.Z) > 1.5f) continue;
            if (dist > AttackPointBlank)
            {
                float dot = (dx * dirX + dy * dirY) / dist;
                if (dot < MathF.Cos(AttackHalfAngle)) continue;
            }
            hits++;
            m.Health -= damage;
            if (m.Health <= 0)
            {
                _list.RemoveAt(i);
                world.Drops.Spawn(ItemId.RawSpam, 1, m.X, m.Y, m.Z + 0.4f, 4f);
                continue;
            }
            m.Hurt = 0f;
            // Away from the player; straight down the swing when they stand on top of it.
            float awayX = dist > 0.5f ? dx / dist : dirX, awayY = dist > 0.5f ? dy / dist : dirY;
            // Looking at the one who hit it (and not already running or mid-lunge): it gores them first.
            bool facing = m.Act is not (MobAct.Flee or MobAct.Strike)
                && -(m.FaceX * awayX + m.FaceY * awayY) >= MathF.Cos(CounterHalfAngle);
            if (facing)
            {
                counter += CounterDamage;
                knockX -= awayX; knockY -= awayY;
                m.Act = MobAct.Strike; m.ActTime = StrikeSeconds;
                m.FaceX = -awayX; m.FaceY = -awayY;
            }
            else
            {
                m.Act = MobAct.Flee; m.ActTime = FleeSeconds;
                m.FaceX = awayX; m.FaceY = awayY;
            }
            _list[i] = m;
        }
        float knock = MathF.Sqrt(knockX * knockX + knockY * knockY);
        if (knock > 0.001f) { knockX /= knock; knockY /= knock; } else { knockX = 0; knockY = 0; }
        return hits;
    }

    // ---------------------------------------------------------------- wire

    /// <summary>The list as the host sends it: 17 bytes a creature, so a full world still fits one packet.</summary>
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
            w.Write((byte)m.Act);
            w.Write((byte)Math.Clamp(m.Health, 0, 255));
            w.Write((byte)Math.Clamp((int)(m.Hurt * 30f), 0, 255));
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
                var m = new Mob { Id = r.ReadUInt16(), Kind = (MobKind)r.ReadByte(), X = r.ReadSingle(), Y = r.ReadSingle(), Z = r.ReadInt16() / 64f };
                float a = r.ReadByte() / 255f * 2 * MathF.PI - MathF.PI;
                m.FaceX = MathF.Cos(a); m.FaceY = MathF.Sin(a);
                m.Act = (MobAct)r.ReadByte();
                m.Health = r.ReadByte();
                m.Hurt = r.ReadByte() / 30f;
                if (m.Kind == MobKind.Spork && !float.IsNaN(m.X) && !float.IsNaN(m.Y) && list.Count < MaxMobs) list.Add(m);
            }
            _list.Clear();
            _list.AddRange(list);
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }
}
