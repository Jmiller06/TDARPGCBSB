using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// A Night Grablin (Miller, 0.3.2): a small, green-furred, feral thing that comes out in the dark. It prowls where
/// no torch shines, and keeps out of torch light. Finding an item on the ground, it squeals with delight, grabs it
/// and runs round in circles with it until morning or until it is hit. Finding a player, it cackles and creeps
/// round to their back to strike: 20 damage from behind, 10 from the front. Hit, it squeals and bolts every which
/// way. At dawn the ones not fighting vanish in a puff of dust. Killed, it drops 0-2 Grablin Fur and whatever it
/// was holding. Grablins are not saved with the world.
/// </summary>
public sealed class Grablin : Mob
{
    /// <summary>Three hatchet blows (10 each).</summary>
    public const int MaxHealth = 30;
    public const int BackDamage = 20, FrontDamage = 10;
    /// <summary>A strike counts as from behind when it comes from the back half of where the player looks, and a bit more (120 degrees).</summary>
    public const float BehindCos = -0.5f;
    public const float StrikeKnockback = 8f;
    /// <summary>Speeds in world pixels a second (a player walks 88, sprints 132).</summary>
    public const float ProwlSpeed = 30f, SeekSpeed = 80f, StalkSpeed = 84f, CircleSpeed = 70f, PanicSpeed = 100f, ShunSpeed = 70f;
    /// <summary>How far it notices a player or an item lying about.</summary>
    public const float SightRange = 150f;
    /// <summary>It circles a player this far off while working round to their back, and goes in when it is within this angle of it.</summary>
    public const float CircleRadius = 34f, BackCos = 0.77f;
    /// <summary>It lunges from this close, the lunge lasts this long, and it lands the blow if still within reach at the end.</summary>
    public const float LungeFrom = 13f, LungeSeconds = 0.22f, LungeSpeed = 70f, StrikeReach = 15f;
    /// <summary>After a blow it backs off for this long, then comes round again.</summary>
    public const float RetreatSeconds = 1.2f;
    /// <summary>At least this long between one strike and the next from the same Grablin.</summary>
    public const float StrikeEvery = 4f;
    /// <summary>Circling this long without getting round the back, it loses patience and goes for the front.</summary>
    public const float Patience = 7f;
    /// <summary>A hit Grablin runs this long, changing its mind about which way every so often.</summary>
    public const float PanicSeconds = 3.5f;
    /// <summary>Torch light reaches this far (world pixels) and this many levels up or down, as far as Grablins are concerned.</summary>
    public const float LitRange = 64f;
    public const int LitLevels = 3;
    /// <summary>Running in circles with a prize: the circle's radius.</summary>
    public const float JoyRadius = 16f;
    /// <summary>Seconds of fighting (hitting or being hit) that still count as being in combat, so it stays past dawn.</summary>
    public const float CombatSeconds = 8f;
    /// <summary>How long the puff of dust takes at dawn.</summary>
    public const float PoofSeconds = 0.6f;
    /// <summary>The squeal of delight before it runs off with a prize.</summary>
    public const float GrabSeconds = 0.7f;
    /// <summary>Night spawning: this many near each player, within this range, turning up this far off.</summary>
    public const int NearTarget = 3;
    public const float NearRange = 600f, SpawnMin = 260f, SpawnMax = 480f, SpawnEvery = 3f;
    internal const float BodyRadius = 3f, BodyHeight = 0.5f;

    public override MobKind Kind => MobKind.Grablin;
    public override int FullHealth => MaxHealth;

    /// <summary>What it is after: a player's id (stalking, striking) or a drop's id (going for it).</summary>
    public int Target;
    /// <summary>The item it is clutching, and how many, dropped when it dies.</summary>
    public ItemId Held;
    public int HeldCount;
    /// <summary>The middle of the circle it runs round with a prize.</summary>
    public float CircleX, CircleY;
    /// <summary>Seconds since it last fought (hit or was hit).</summary>
    public float SinceFight = 99f;
    /// <summary>Seconds it has spent working round to its target's back.</summary>
    public float Circling;
    /// <summary>Which way round it circles (+1 or -1).</summary>
    public float Spin = 1f;
    /// <summary>The way it was running from when hit, so the bolting stays roughly away from that.</summary>
    float _fromX, _fromY;
    /// <summary>Seconds since its last lunge.</summary>
    float _sinceLunge = 99f;
    /// <summary>Did its lunge start from behind its target?</summary>
    bool _lungeBehind;
    /// <summary>Seconds until it looks about again for players and prizes.</summary>
    float _look;
    /// <summary>Seconds still to wait at dawn before the puff (so a crowd doesn't all go at once).</summary>
    float _dawnWait = -1f;

    /// <summary>Has it fought lately? Then dawn does not send it off.</summary>
    public bool InCombat => SinceFight < CombatSeconds;

    // ---------------------------------------------------------------- light

    /// <summary>Is a torch shining on this spot? Grablins keep out of such places, and do not turn up in them.</summary>
    public static bool LitAt(IslandWorld world, float x, float y, float z)
    {
        var (hq, hr) = Hex.FromPixel(x, y);
        int span = (int)MathF.Ceiling(LitRange / 16f) + 1;
        for (int dq = -span; dq <= span; dq++)
            for (int dr = -span; dr <= span; dr++)
            {
                if (Hex.Distance(0, 0, dq, dr) > span) continue;
                int q = hq + dq, r = hr + dr;
                var blocks = world.Edits.BlocksIn(q, r);
                if (blocks.Count == 0) continue;
                foreach (var b in blocks)
                {
                    if (!b.Value.IsTorch() || MathF.Abs(b.Key - z) > LitLevels) continue;
                    var (cx, cy) = Hex.Center(q, r);
                    if ((cx - x) * (cx - x) + (cy - y) * (cy - y) <= LitRange * LitRange) return true;
                }
            }
        return false;
    }

    /// <summary>The nearest torch shining on this spot, or null.</summary>
    static (float X, float Y)? NearestTorch(IslandWorld world, float x, float y, float z)
    {
        var (hq, hr) = Hex.FromPixel(x, y);
        int span = (int)MathF.Ceiling(LitRange / 16f) + 1;
        (float, float)? best = null;
        float bestD = LitRange * LitRange;
        for (int dq = -span; dq <= span; dq++)
            for (int dr = -span; dr <= span; dr++)
            {
                int q = hq + dq, r = hr + dr;
                foreach (var b in world.Edits.BlocksIn(q, r))
                {
                    if (!b.Value.IsTorch() || MathF.Abs(b.Key - z) > LitLevels) continue;
                    var (cx, cy) = Hex.Center(q, r);
                    float d = (cx - x) * (cx - x) + (cy - y) * (cy - y);
                    if (d <= bestD) { bestD = d; best = (cx, cy); }
                }
            }
        return best;
    }

    // ---------------------------------------------------------------- tick

    internal override bool Step(Mobs herd, in MobTick t)
    {
        var world = t.World;
        float dt = t.Dt;
        int floor = world.FloorBelowAtPixel(X, Y, Z, 1f);
        if (floor == IslandWorld.NoGround) return false;   // lost to the sky
        Z = floor;
        Hurt = MathF.Min(Hurt + dt, 99f);
        SinceFight = MathF.Min(SinceFight + dt, 99f);
        _sinceLunge = MathF.Min(_sinceLunge + dt, 99f);
        ActTime -= dt;

        if (Act == MobAct.Poof) return ActTime > 0f;   // the dust settles, and it is gone

        // Morning: one not fighting waits a moment, then vanishes in a puff of dust.
        if (t.Daylight && !InCombat && Act != MobAct.Grab)
        {
            if (_dawnWait < 0f) _dawnWait = herd.Range(0f, 3f);
            _dawnWait -= dt;
            if (_dawnWait <= 0f) { Act = MobAct.Poof; ActTime = PoofSeconds; return true; }
        }

        // Caught in torch light (a torch put down beside it): it scurries out of it, unless it is fighting or bolting.
        if (Act is MobAct.Wander or MobAct.Idle or MobAct.Seek or MobAct.Shun && LitAt(world, X, Y, Z))
        {
            if (NearestTorch(world, X, Y, Z) is { } torch)
            {
                float ax = X - torch.X, ay = Y - torch.Y, al = MathF.Sqrt(ax * ax + ay * ay);
                if (al > 0.01f) { FaceX = ax / al; FaceY = ay / al; }
            }
            Act = MobAct.Shun; ActTime = 0.5f;
        }

        _look -= dt;
        switch (Act)
        {
            case MobAct.Idle:
            case MobAct.Wander:
                if (_look <= 0f)
                {
                    _look = 0.25f;
                    if (Notice(herd, t)) break;
                }
                if (Act == MobAct.Wander)
                {
                    if (!Walk(world, FaceX, FaceY, ProwlSpeed * dt, avoidLight: true) || ActTime <= 0f) { Act = MobAct.Idle; ActTime = herd.Range(0.4f, 1.4f); }
                }
                else if (ActTime <= 0f)
                {
                    float a = (float)(herd.Rng.NextDouble() * Math.PI * 2);
                    FaceX = MathF.Cos(a); FaceY = MathF.Sin(a);
                    Act = MobAct.Wander; ActTime = herd.Range(0.8f, 2.4f);
                }
                break;

            case MobAct.Shun:
                if (!Walk(world, FaceX, FaceY, ShunSpeed * dt, avoidLight: false)) Veer(herd);
                if (ActTime <= 0f && !LitAt(world, X, Y, Z)) { Act = MobAct.Idle; ActTime = herd.Range(0.3f, 0.8f); }
                break;

            case MobAct.Seek:
                // Going for an item on the ground.
                if (world.Drops.Find(Target) is not { } drop || LitAt(world, drop.X, drop.Y, drop.Z)) { Act = MobAct.Idle; ActTime = 0.2f; break; }
                {
                    float dx = drop.X - X, dy = drop.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                    if (dist <= 6f && MathF.Abs(drop.Z - Z) < 1.5f)
                    {
                        if (world.Drops.Take(Target))
                        {
                            Held = drop.Item; HeldCount = drop.Count;
                            Act = MobAct.Grab; ActTime = GrabSeconds;
                        }
                        else { Act = MobAct.Idle; ActTime = 0.2f; }
                    }
                    else if (!Walk(world, FaceX, FaceY, MathF.Min(SeekSpeed * dt, dist), avoidLight: true)) { Act = MobAct.Idle; ActTime = herd.Range(0.5f, 1f); }
                }
                break;

            case MobAct.Grab:
                // Squealing with delight over its prize; then it is off round in circles.
                if (ActTime <= 0f) StartJoy(herd);
                break;

            case MobAct.Joy:
            {
                // Round and round, prize held high. It doesn't care about anything else now.
                float rx = X - CircleX, ry = Y - CircleY, rl = MathF.Sqrt(rx * rx + ry * ry);
                if (rl < 0.5f) { rx = 1f; ry = 0f; rl = 1f; }
                // Along the circle, and back onto it if it drifted off.
                float tx = -ry / rl * Spin, ty = rx / rl * Spin;
                float pull = (JoyRadius - rl) / JoyRadius;
                float mx = tx + rx / rl * pull, my = ty + ry / rl * pull, ml = MathF.Sqrt(mx * mx + my * my);
                FaceX = mx / ml; FaceY = my / ml;
                if (!Walk(world, FaceX, FaceY, CircleSpeed * dt, avoidLight: true))
                {
                    // Something in the way: a new circle, the other way round.
                    Spin = -Spin;
                    CircleX = X - rx / rl * JoyRadius * 0.2f; CircleY = Y - ry / rl * JoyRadius * 0.2f;
                    CircleX = 2 * X - CircleX; CircleY = 2 * Y - CircleY;
                }
                break;
            }

            case MobAct.Stalk:
                Stalk(herd, t);
                break;

            case MobAct.Lunge:
            {
                // Straight at them, stopping at their body rather than going through.
                if (t.Players.TryGetValue(Target, out var aim))
                {
                    float ax = aim.X - X, ay = aim.Y - Y, al = MathF.Sqrt(ax * ax + ay * ay);
                    if (al > 0.01f) { FaceX = ax / al; FaceY = ay / al; }
                    if (al > 5f) Walk(world, FaceX, FaceY, MathF.Min(LungeSpeed * dt, al - 5f), avoidLight: false);
                }
                if (ActTime > 0f) break;
                // The blow lands if they are still in reach: twice as hard from behind.
                if (t.Players.TryGetValue(Target, out var p) && p.Mode == PlayerMode.Walking && MathF.Abs(p.Z - Z) < 1.5f)
                {
                    float dx = p.X - X, dy = p.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist <= StrikeReach)
                    {
                        float ux = dist > 0.01f ? dx / dist : FaceX, uy = dist > 0.01f ? dy / dist : FaceY;
                        herd.Hurts(new MobHit(Target, _lungeBehind || FromBehind(p, X, Y) ? BackDamage : FrontDamage, ux, uy, StrikeKnockback));
                        SinceFight = 0f;
                    }
                }
                Act = MobAct.Retreat; ActTime = RetreatSeconds;
                FaceX = -FaceX; FaceY = -FaceY;
                break;
            }

            case MobAct.Retreat:
                if (!Walk(world, FaceX, FaceY, StalkSpeed * dt, avoidLight: true)) Veer(herd);
                if (ActTime <= 0f) { Act = MobAct.Stalk; ActTime = 1f; Circling = 0f; Spin = herd.Rng.Next(2) == 0 ? 1f : -1f; }
                break;

            case MobAct.Flee:
                // Bolting every which way, mostly away from whoever hit it.
                if (!Walk(world, FaceX, FaceY, PanicSpeed * dt, avoidLight: false) || herd.Rng.NextDouble() < dt * 3.5)
                {
                    float away = MathF.Atan2(_fromY, _fromX) + herd.Range(-1.9f, 1.9f);
                    FaceX = MathF.Cos(away); FaceY = MathF.Sin(away);
                }
                if (ActTime <= 0f)
                {
                    if (Held != ItemId.None) StartJoy(herd);
                    else { Act = MobAct.Idle; ActTime = herd.Range(0.3f, 1f); _look = 0f; }
                }
                break;
        }
        return true;
    }

    /// <summary>Looks about for a player or an item on the ground, nearest first. True when it found something to do.</summary>
    bool Notice(Mobs herd, in MobTick t)
    {
        float best = SightRange * SightRange;
        int player = 0, drop = 0;
        foreach (var (id, p) in t.Players)
        {
            if (p.Mode != PlayerMode.Walking || MathF.Abs(p.Z - Z) > 2.5f || Canvas.Landmarks.Shelters(t.World, p)) continue;
            float d = (p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y);
            if (d < best) { best = d; player = id; }
        }
        foreach (var d in t.World.Drops.All)
        {
            if (MathF.Abs(d.Z - Z) > 2.5f) continue;
            float dd = (d.X - X) * (d.X - X) + (d.Y - Y) * (d.Y - Y);
            if (dd < best && !LitAt(t.World, d.X, d.Y, d.Z)) { best = dd; drop = d.Id; player = 0; }
        }
        if (drop != 0) { Act = MobAct.Seek; Target = drop; ActTime = 1f; return true; }
        if (player != 0) { Act = MobAct.Stalk; Target = player; ActTime = 1f; Circling = 0f; Spin = herd.Rng.Next(2) == 0 ? 1f : -1f; return true; }
        return false;
    }

    /// <summary>
    /// Creeping round a player to get at their back: it keeps to a ring round them, works its way round to behind
    /// them, then darts in. Out of patience, it goes in from wherever it is.
    /// </summary>
    void Stalk(Mobs herd, in MobTick t)
    {
        var world = t.World;
        float dt = t.Dt;
        if (!t.Players.TryGetValue(Target, out var p) || p.Mode != PlayerMode.Walking || MathF.Abs(p.Z - Z) > 2.5f
            || Canvas.Landmarks.Shelters(world, p)
            || (p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y) > SightRange * SightRange * 2.25f)
        {
            // Lost them. A prize lying about will do instead.
            Act = MobAct.Idle; ActTime = herd.Range(0.3f, 0.8f); _look = 0f;
            return;
        }
        // Something lying about is worth more than a fight, as long as it is not fighting already.
        if (!InCombat && _look <= 0f)
        {
            _look = 0.25f;
            foreach (var d in world.Drops.All)
                if (MathF.Abs(d.Z - Z) < 2.5f && (d.X - X) * (d.X - X) + (d.Y - Y) * (d.Y - Y) < 60f * 60f && !LitAt(world, d.X, d.Y, d.Z))
                { Act = MobAct.Seek; Target = d.Id; ActTime = 1f; return; }
        }
        Circling += dt;
        float rx = X - p.X, ry = Y - p.Y, dist = MathF.Sqrt(rx * rx + ry * ry);
        if (dist < 0.01f) { rx = -p.FaceX; ry = -p.FaceY; dist = 1f; }
        float ux = rx / dist, uy = ry / dist;
        // Where their back is.
        float bx = -p.FaceX, by = -p.FaceY;
        float bl = MathF.Sqrt(bx * bx + by * by);
        if (bl < 0.01f) { bx = 0; by = -1; } else { bx /= bl; by /= bl; }
        bool behind = ux * bx + uy * by >= BackCos;
        if ((behind || Circling > Patience) && _sinceLunge >= StrikeEvery)
        {
            // In for the strike.
            if (dist <= LungeFrom)
            {
                FaceX = -ux; FaceY = -uy;
                Act = MobAct.Lunge; ActTime = LungeSeconds;
                _lungeBehind = FromBehind(p, X, Y);   // where it sprang from decides how hard it hits
                _sinceLunge = 0f;
                return;
            }
            Head(world, p.X, p.Y, StalkSpeed * dt, dist - LungeFrom * 0.6f);
            return;
        }
        // Round the ring, the short way to their back.
        float cross = ux * by - uy * bx;
        Spin = cross >= 0 ? 1f : -1f;
        float a = MathF.Atan2(uy, ux) + Spin * MathF.Min(0.9f, MathF.Acos(Math.Clamp(ux * bx + uy * by, -1f, 1f)));
        float gx = p.X + MathF.Cos(a) * CircleRadius, gy = p.Y + MathF.Sin(a) * CircleRadius;
        float gdx = gx - X, gdy = gy - Y, gd = MathF.Sqrt(gdx * gdx + gdy * gdy);
        Head(world, gx, gy, StalkSpeed * dt, gd);
    }

    /// <summary>Moves toward a point, as far as <paramref name="most"/>; around torch light and obstacles as best it can.</summary>
    void Head(IslandWorld world, float x, float y, float step, float most)
    {
        float dx = x - X, dy = y - Y, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 0.01f || most <= 0f) return;
        FaceX = dx / d; FaceY = dy / d;
        step = MathF.Min(step, most);
        if (Walk(world, FaceX, FaceY, step, avoidLight: true)) return;
        // Blocked or lit straight ahead: try slanting off to either side.
        foreach (float turn in new[] { 0.7f, -0.7f, 1.4f, -1.4f })
        {
            float c = MathF.Cos(turn), s = MathF.Sin(turn);
            float fx = FaceX * c - FaceY * s, fy = FaceX * s + FaceY * c;
            if (Walk(world, fx, fy, step, avoidLight: true)) { FaceX = fx; FaceY = fy; return; }
        }
    }

    void StartJoy(Mobs herd)
    {
        Act = MobAct.Joy; ActTime = 1f;
        Spin = herd.Rng.Next(2) == 0 ? 1f : -1f;
        // The circle passes through where it stands.
        float a = (float)(herd.Rng.NextDouble() * Math.PI * 2);
        CircleX = X + MathF.Cos(a) * JoyRadius; CircleY = Y + MathF.Sin(a) * JoyRadius;
    }

    void Veer(Mobs herd)
    {
        float turn = (herd.Rng.Next(2) == 0 ? 1f : -1f) * herd.Range(0.9f, 2.2f);
        float c = MathF.Cos(turn), s = MathF.Sin(turn);
        (FaceX, FaceY) = (FaceX * c - FaceY * s, FaceX * s + FaceY * c);
    }

    /// <summary>Is a point at (x, y) behind this player: in the back 120 degrees of where they look?</summary>
    public static bool FromBehind(in PlayerState p, float x, float y)
    {
        float dx = x - p.X, dy = y - p.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        float fl = MathF.Sqrt(p.FaceX * p.FaceX + p.FaceY * p.FaceY);
        if (d < 0.01f || fl < 0.01f) return false;
        return (dx * p.FaceX + dy * p.FaceY) / (d * fl) <= BehindCos;
    }

    static bool CanStand(IslandWorld world, float x, float y, float z)
    {
        int f = world.FloorBelowAtPixel(x, y, z, 1f);
        if (f == IslandWorld.NoGround || f < z - 1f) return false;
        if (Canvas.Landmarks.Shelters(world, x, y, f)) return false;   // hostile creatures keep off the altar (Miller, 0.4.3)
        return !world.BodyBlockedAtPixel(x, y, z, BodyRadius, BodyHeight, 1f) && !world.HitsTree(x, y, BodyRadius, z);
    }

    /// <summary>A step if the way is clear (and, when asked, not into torch light), looking a little further on so it turns before an edge.</summary>
    bool Walk(IslandWorld world, float dx, float dy, float dist, bool avoidLight)
    {
        // A trunk ahead turns it round the side instead of stopping it (0.3.3).
        world.SteerAroundTrees(X, Y, BodyRadius, Z, dist + 6f, ref dx, ref dy);
        float nx = X + dx * dist, ny = Y + dy * dist;
        if (!CanStand(world, nx, ny, Z) || !CanStand(world, nx + dx * 6f, ny + dy * 6f, Z)) return false;
        if (world.WallBlocksMove(X, Y, nx, ny, Z, BodyRadius, BodyHeight)) return false;
        if (avoidLight && LitAt(world, nx + dx * 4f, ny + dy * 4f, Z)) return false;
        X = nx; Y = ny;
        Z = world.FloorBelowAtPixel(nx, ny, Z, 1f);
        return true;
    }

    // ---------------------------------------------------------------- spawning

    /// <summary>Somewhere dark on solid ground under the night sky, with room to stand.</summary>
    public static bool CanSpawnAt(IslandWorld world, int q, int r)
    {
        if (!world.IsGround(q, r)) return false;
        int top = world.ColumnTop(q, r);
        var (cx, cy) = Hex.Center(q, r);
        if (world.Edits.BlocksIn(q, r).Count > 0 || world.TreeAt(q, r) != null) return false;
        if (!CanStand(world, cx, cy, top)) return false;
        return !LitAt(world, cx, cy, top);
    }

    /// <summary>Host, at night: a Grablin creeps out of the dark somewhere off screen, if a player has fewer than their share near them.</summary>
    internal static void TrySpawnNear(Mobs herd, IslandWorld world, in PlayerState p)
    {
        if (p.Mode != PlayerMode.Walking || herd.All.Count >= Mobs.MaxMobs) return;
        int near = 0;
        foreach (var m in herd.All)
            if (m.Kind == MobKind.Grablin && (m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y) <= NearRange * NearRange) near++;
        if (near >= NearTarget) return;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            float a = (float)(herd.Rng.NextDouble() * Math.PI * 2), d = herd.Range(SpawnMin, SpawnMax);
            var (q, r) = Hex.FromPixel(p.X + MathF.Cos(a) * d, p.Y + MathF.Sin(a) * d);
            if (!CanSpawnAt(world, q, r)) continue;
            var (cx, cy) = Hex.Center(q, r);
            herd.Add(MobKind.Grablin, cx, cy, world.ColumnTop(q, r));
            return;
        }
    }

    // ---------------------------------------------------------------- fighting

    internal override BlowResult TakeBlow(Mobs herd, ref Blow blow)
    {
        if (Act == MobAct.Poof) return BlowResult.Untouched;
        Health -= blow.Damage;
        if (Health <= 0)
        {
            int fur = herd.Rng.Next(0, 3);
            if (fur > 0) blow.World.Drops.Spawn(ItemId.GrablinFur, fur, X, Y, Z + 0.4f, 4f);
            if (Held != ItemId.None) blow.World.Drops.Spawn(Held, HeldCount, X, Y, Z + 0.4f, 5f);
            return BlowResult.Killed;
        }
        Hurt = 0f; SinceFight = 0f;
        var (awayX, awayY) = blow.Away;
        _fromX = awayX; _fromY = awayY;
        FaceX = awayX; FaceY = awayY;
        Act = MobAct.Flee; ActTime = PanicSeconds;
        return BlowResult.Hit;
    }

    // ---------------------------------------------------------------- wire

    /// <summary>What it holds goes in the slot other creatures use for how high up they are, so everyone sees the prize.</summary>
    protected internal override ushort WireAux => (ushort)Held;

    protected internal override void ReadWireAux(ushort value) { Held = (ItemId)value; Air = 0f; }

    /// <summary>Puts a Grablin somewhere already after a player (tests and set-up).</summary>
    internal void StartStalking(int player) { Act = MobAct.Stalk; Target = player; ActTime = 1f; Circling = 0f; }
}
