using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Every kind of creature. Values go over the network: only append.</summary>
public enum MobKind : byte { Spork = 1, DoomDropper = 2 }

/// <summary>What a creature is doing right now. Values go over the network: only append.</summary>
public enum MobAct : byte
{
    Idle = 0, Wander = 1, Root = 2, Flee = 3,
    /// <summary>Lunging at whoever just hit it from the front; it runs as soon as this is over.</summary>
    Strike = 4,
    /// <summary>Doom Dropper: coming down out of the sky on someone.</summary>
    Fall = 5,
    /// <summary>Doom Dropper: dazed after landing on nobody.</summary>
    Stunned = 6,
    /// <summary>Doom Dropper: in the air of a hop.</summary>
    Hop = 7,
    /// <summary>Doom Dropper: sent sliding by a blow that could not hurt it.</summary>
    Knocked = 8,
    /// <summary>Doom Dropper: gone over an edge, dropping out of the world.</summary>
    Plunge = 9,
}

/// <summary>A creature hurt a player this tick: the host takes the health off and shoves them.</summary>
public readonly record struct MobHit(int Player, int Damage, float DirX, float DirY, float Knockback);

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
    /// <summary>How far it is up in the air, in world pixels above the ground at Z (a Doom Dropper falling or hopping).</summary>
    public float Air;
    /// <summary>The player a Doom Dropper is after.</summary>
    public int Target;
    /// <summary>Seconds of daze a Doom Dropper still has to sit out.</summary>
    public float Stun;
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

    // ---- Doom Droppers (Miller, 0.2.3): stone skulls that fall on whoever is out under the open sky.
    /// <summary>Health in pickaxe blows: a Simple Pickaxe (8) breaks one in 5, a Fero Pickaxe (10, 25% more) in 4.</summary>
    public const int DoomHealth = 40;
    /// <summary>How long it whistles down, and from how high (world pixels).</summary>
    public const float DoomFallSeconds = 5f, DoomFallHeight = 900f;
    /// <summary>It drifts after its target at half a player's walk while it falls.</summary>
    public const float DoomFallSpeed = SimConfig.WalkSpeed * 0.5f;
    public const int DoomLandDamage = 25, DoomSlamDamage = 10;
    /// <summary>Anyone this near where it comes down is hit.</summary>
    public const float DoomHitRadius = 9f;
    public const float DoomLandKnockback = 14f, DoomSlamKnockback = 22f;
    public const float DoomStunSeconds = 3f;
    /// <summary>A hop: how far at most, how long in the air, how high, and the pause before the next. About half a walk overall.</summary>
    public const float DoomHopReach = 34f, DoomHopSeconds = 0.5f, DoomHopHeight = 12f, DoomHopPause = 0.35f;
    /// <summary>It goes for the nearest player within this.</summary>
    public const float DoomChaseRange = 420f;
    /// <summary>A blow that cannot hurt it sends it this far, this fast.</summary>
    public const float DoomKnockDistance = 30f, DoomKnockSeconds = 0.25f;
    const float DoomRadius = 5f, DoomHeight = 0.9f;
    /// <summary>One comes for each player out in the open about this often, in game days.</summary>
    public float DoomMinDays = 1f, DoomMaxDays = 3f;
    readonly Dictionary<int, float> _doomIn = new();
    readonly List<MobHit> _hits = new();
    /// <summary>The players creatures hurt in the last <see cref="Step"/>.</summary>
    public IReadOnlyList<MobHit> Hits => _hits;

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
            Health = kind == MobKind.DoomDropper ? DoomHealth : SporkHealth, Act = MobAct.Idle, ActTime = Range(0.3f, 1.5f), WandersLeft = _rng.Next(1, 4), Hurt = 99f,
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
        _hits.Clear();
        StepDoom(world, dt, players);

        for (int i = _list.Count - 1; i >= 0; i--)
        {
            var m = _list[i];
            if (!Near(players, m.X, m.Y, ForgetRange)) { _list.RemoveAt(i); continue; }
            if (m.Kind == MobKind.DoomDropper)
            {
                if (StepDropper(world, dt, players, ref m)) _list[i] = m; else _list.RemoveAt(i);
                continue;
            }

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
            if (m.Kind == MobKind.Spork && (m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y) <= NearRange * NearRange) near++;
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

    // ---------------------------------------------------------------- Doom Droppers

    /// <summary>
    /// Is there nothing over this spot: no ground, block, platform or boards above it? Under a roof
    /// or down a tunnel there is, and a Doom Dropper does not come for you there.
    /// </summary>
    public static bool UnderOpenSky(IslandWorld world, float x, float y, float z)
    {
        var (q, r) = Hex.FromPixel(x, y);
        int from = (int)MathF.Floor(z + 0.001f) + 1;
        for (int level = from; level < IslandWorld.MaxLevel; level++)
            if (world.GroundAt(q, r, level)) return false;
        foreach (var b in world.Edits.BlocksIn(q, r))
            if (b.Key >= from && (b.Value.IsSolid() || b.Value.IsPlatform())) return false;
        foreach (int level in world.Edits.BoardLevels(q, r))
            if (level >= from) return false;
        return true;
    }

    /// <summary>Each player's wait runs down; when it is up and they are out in the open, one starts to fall on them.</summary>
    void StepDoom(IslandWorld world, float dt, IReadOnlyDictionary<int, PlayerState> players)
    {
        foreach (var (id, p) in players)
        {
            if (!_doomIn.TryGetValue(id, out float left)) left = Range(DoomMinDays, DoomMaxDays) * SimConfig.DayLengthSeconds;
            left -= dt;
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
        if (p.Mode != PlayerMode.Walking || !UnderOpenSky(world, p.X, p.Y, p.Z)) return false;
        int id = Add(MobKind.DoomDropper, p.X, p.Y, p.Z);
        if (id == 0) return false;
        int i = _list.Count - 1;
        var m = _list[i];
        m.Act = MobAct.Fall; m.ActTime = DoomFallSeconds; m.Air = DoomFallHeight; m.Target = player; m.FaceX = 0; m.FaceY = 1;
        _list[i] = m;
        return true;
    }

    /// <summary>Puts a Doom Dropper on the ground, already after whoever is nearest (tests and set-up).</summary>
    public int AddDropper(float x, float y, float z)
    {
        int id = Add(MobKind.DoomDropper, x, y, z);
        if (id == 0) return 0;
        var m = _list[^1];
        m.ActTime = DoomHopPause; m.FaceX = 0; m.FaceY = 1;
        _list[^1] = m;
        return id;
    }

    /// <summary>Leaves a Doom Dropper sitting dazed, as after a miss (tests and set-up).</summary>
    public void Daze(int id)
    {
        int i = _list.FindIndex(m => m.Id == id && m.Kind == MobKind.DoomDropper);
        if (i < 0) return;
        var m = _list[i];
        m.Act = MobAct.Stunned; m.Stun = m.ActTime = DoomStunSeconds; m.Air = 0f;
        _list[i] = m;
    }

    static bool DoomCanLand(IslandWorld world, float x, float y, float z)
    {
        int floor = world.FloorBelowAtPixel(x, y, z, 1f);
        if (floor == IslandWorld.NoGround || floor < z - 1.001f) return false;
        return !world.BodyBlockedAtPixel(x, y, z, DoomRadius, DoomHeight, 1f) && !world.HitsTree(x, y, DoomRadius, z);
    }

    /// <summary>Everyone close enough to where it just came down is hurt and shoved away. Returns whether anyone was.</summary>
    bool DoomLandsOn(IReadOnlyDictionary<int, PlayerState> players, in Mob m, int damage, float knock)
    {
        bool any = false;
        foreach (var (id, p) in players)
        {
            if (p.Mode != PlayerMode.Walking) continue;
            float dx = p.X - m.X, dy = p.Y - m.Y, dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > DoomHitRadius || MathF.Abs(p.Z - m.Z) > 1.2f) continue;
            // Shoved away from it; from dead centre, the way it was heading.
            if (dist > 0.5f) _hits.Add(new MobHit(id, damage, dx / dist, dy / dist, knock));
            else _hits.Add(new MobHit(id, damage, m.FaceX, m.FaceY, knock));
            any = true;
        }
        return any;
    }

    /// <summary>One tick of a Doom Dropper. False when it is gone (over an edge, or it came down on nothing).</summary>
    bool StepDropper(IslandWorld world, float dt, IReadOnlyDictionary<int, PlayerState> players, ref Mob m)
    {
        m.Hurt = MathF.Min(m.Hurt + dt, 99f);
        m.ActTime -= dt;
        switch (m.Act)
        {
            case MobAct.Fall:
            {
                // It steers for its target, slower than they walk: keep moving and it comes down behind you.
                if (players.TryGetValue(m.Target, out var t) && t.Mode == PlayerMode.Walking)
                {
                    float dx = t.X - m.X, dy = t.Y - m.Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > 0.01f)
                    {
                        float step = MathF.Min(dist, DoomFallSpeed * dt);
                        m.X += dx / dist * step; m.Y += dy / dist * step;
                        m.FaceX = dx / dist; m.FaceY = dy / dist;
                    }
                }
                int under = world.FloorBelowAtPixel(m.X, m.Y, IslandWorld.MaxLevel);
                if (under != IslandWorld.NoGround) m.Z = under;
                float gone = 1f - MathF.Max(m.ActTime, 0f) / DoomFallSeconds;
                m.Air = DoomFallHeight * (1f - gone * gone);   // gathering speed all the way down
                if (m.ActTime > 0f) break;
                m.Air = 0f;
                if (under == IslandWorld.NoGround) return false;   // nothing there: it falls on through the sky
                if (DoomLandsOn(players, m, DoomLandDamage, DoomLandKnockback)) { m.Act = MobAct.Idle; m.ActTime = 0.8f; }
                else { m.Act = MobAct.Stunned; m.Stun = m.ActTime = DoomStunSeconds; }
                break;
            }
            case MobAct.Stunned:
                m.Stun = MathF.Max(m.ActTime, 0f);
                if (m.ActTime <= 0f) { m.Act = MobAct.Idle; m.ActTime = DoomHopPause; }
                if (!DoomSettle(world, ref m)) return true;
                break;
            case MobAct.Idle:
            {
                if (!DoomSettle(world, ref m)) return true;
                if (m.ActTime > 0f) break;
                // The nearest player it can get at: a hop toward them, or onto them when they are in reach.
                float best = DoomChaseRange;
                PlayerState? target = null;
                foreach (var (id, p) in players)
                {
                    float d = MathF.Sqrt((p.X - m.X) * (p.X - m.X) + (p.Y - m.Y) * (p.Y - m.Y));
                    if (p.Mode != PlayerMode.Walking || d >= best) continue;
                    best = d; target = p; m.Target = id;
                }
                m.ActTime = 0.5f;
                if (target is not { } go) break;
                float ux = best > 0.01f ? (go.X - m.X) / best : m.FaceX, uy = best > 0.01f ? (go.Y - m.Y) / best : m.FaceY;
                m.FaceX = ux; m.FaceY = uy;
                // Not off an edge or into a wall of its own accord: a shorter hop if the full one will not do.
                foreach (float part in new[] { 1f, 0.5f, 0.25f })
                {
                    float reach = MathF.Min(best, DoomHopReach) * part;
                    float lx = m.X + ux * reach, ly = m.Y + uy * reach;
                    if (!DoomCanLand(world, lx, ly, m.Z) || world.WallBlocksMove(m.X, m.Y, lx, ly, m.Z, DoomRadius, DoomHeight)) continue;
                    m.Act = MobAct.Hop; m.ActTime = DoomHopSeconds;
                    m.WandersLeft = (int)MathF.Round(reach * 8f) * 2 + (best <= DoomHopReach && part == 1f ? 1 : 0);   // how far, and whether it is a slam
                    break;
                }
                break;
            }
            case MobAct.Hop:
            {
                float reach = (m.WandersLeft >> 1) / 8f;
                bool slam = (m.WandersLeft & 1) != 0;
                float step = reach / DoomHopSeconds * MathF.Min(dt, dt + m.ActTime);
                float nx = m.X + m.FaceX * step, ny = m.Y + m.FaceY * step;
                if (!world.BodyBlockedAtPixel(nx, ny, m.Z, DoomRadius, DoomHeight, 1f) && !world.WallBlocksMove(m.X, m.Y, nx, ny, m.Z, DoomRadius, DoomHeight)) { m.X = nx; m.Y = ny; }
                float k = 1f - MathF.Max(m.ActTime, 0f) / DoomHopSeconds;
                m.Air = DoomHopHeight * 4f * k * (1f - k);
                if (m.ActTime > 0f) break;
                m.Air = 0f;
                if (!DoomSettle(world, ref m)) return true;
                if (!slam) { m.Act = MobAct.Idle; m.ActTime = DoomHopPause; }
                else if (DoomLandsOn(players, m, DoomSlamDamage, DoomSlamKnockback)) { m.Act = MobAct.Idle; m.ActTime = 0.7f; }
                else { m.Act = MobAct.Stunned; m.Stun = m.ActTime = DoomStunSeconds; }
                break;
            }
            case MobAct.Knocked:
            {
                // Sliding from a blow: walls and rises stop it, an edge does not.
                float step = DoomKnockDistance / DoomKnockSeconds * dt;
                float nx = m.X + m.FaceX * step, ny = m.Y + m.FaceY * step;
                if (!world.BodyBlockedAtPixel(nx, ny, m.Z, DoomRadius, DoomHeight, 0.3f) && !world.HitsTree(nx, ny, DoomRadius, m.Z)
                    && !world.WallBlocksMove(m.X, m.Y, nx, ny, m.Z, DoomRadius, DoomHeight)) { m.X = nx; m.Y = ny; }
                else m.ActTime = 0f;
                if (m.ActTime > 0f) break;
                // It looks back at whoever hit it, and sits out what daze it had left.
                m.FaceX = -m.FaceX; m.FaceY = -m.FaceY;
                if (m.Stun > 0f) { m.Act = MobAct.Stunned; m.ActTime = m.Stun; }
                else { m.Act = MobAct.Idle; m.ActTime = 0.6f; }
                DoomSettle(world, ref m);
                break;
            }
            case MobAct.Plunge:
                m.Z -= 14f * dt;
                if (m.ActTime <= 0f) return false;
                break;
            default:
                m.Act = MobAct.Idle; m.ActTime = DoomHopPause;
                break;
        }
        return true;
    }

    /// <summary>Stands it on whatever is under it. With nothing there it goes over the edge (false): the long drop kills it, and it leaves nothing.</summary>
    static bool DoomSettle(IslandWorld world, ref Mob m)
    {
        int floor = world.FloorBelowAtPixel(m.X, m.Y, m.Z, 1f);
        if (floor != IslandWorld.NoGround) { m.Z = floor; return true; }
        m.Act = MobAct.Plunge; m.ActTime = 1.6f; m.Air = 0f; m.Stun = 0f;
        return false;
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
    /// <param name="tool">What is swung. Only a pickaxe hurts a Doom Dropper; anything else just sends it sliding.</param>
    public int Attack(IslandWorld world, in PlayerState s, float dirX, float dirY, int damage, out int counter, out float knockX, out float knockY, ToolKind tool = ToolKind.Axe)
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
            if (m.Kind == MobKind.DoomDropper)
            {
                if (m.Act is MobAct.Fall or MobAct.Plunge || m.Air > 16f) continue;   // still up out of reach, or already gone
                hits++;
                m.Hurt = 0f;
                if (tool == ToolKind.Pickaxe)
                {
                    m.Health -= damage;
                    if (m.Health <= 0)
                    {
                        // Broken up on land: its stone, the Incendium that lit its eyes, and its core.
                        _list.RemoveAt(i);
                        world.Drops.Spawn(ItemId.StoneBlock, _rng.Next(3, 11), m.X, m.Y, m.Z + 0.4f, 6f);
                        world.Drops.Spawn(ItemId.Incendium, 2, m.X, m.Y, m.Z + 0.4f, 6f);
                        world.Drops.Spawn(ItemId.DoomCore, 1, m.X, m.Y, m.Z + 0.5f, 3f);
                        continue;
                    }
                }
                else
                {
                    if (m.Act == MobAct.Stunned) m.Stun = MathF.Max(m.ActTime, 0f);
                    m.Act = MobAct.Knocked; m.ActTime = DoomKnockSeconds; m.Air = 0f;
                    m.FaceX = dist > 0.5f ? dx / dist : dirX; m.FaceY = dist > 0.5f ? dy / dist : dirY;
                }
                _list[i] = m;
                continue;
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
            w.Write((byte)m.Act);
            w.Write((byte)Math.Clamp(m.Health, 0, 255));
            w.Write((byte)Math.Clamp((int)(m.Hurt * 30f), 0, 255));
            w.Write((ushort)Math.Clamp((int)MathF.Round(m.Air), 0, ushort.MaxValue));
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
                m.Air = r.ReadUInt16();
                if (m.Kind is MobKind.Spork or MobKind.DoomDropper && !float.IsNaN(m.X) && !float.IsNaN(m.Y) && list.Count < MaxMobs) list.Add(m);
            }
            _list.Clear();
            _list.AddRange(list);
            return true;
        }
        catch (EndOfStreamException) { return false; }
    }
}
