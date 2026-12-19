using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// A Doom Dropper (Miller, 0.2.3): a stone skull that falls on whoever is out under the open sky, then hops
/// after the nearest player and slams down on them. Only a pickaxe hurts it; anything else sends it sliding.
/// Doom Droppers are not saved with the world.
/// </summary>
public sealed class DoomDropper : Mob
{
    /// <summary>Health in pickaxe blows: a Simple Pickaxe (8) breaks one in 5, a Fero Pickaxe (10, 25% more) in 4.</summary>
    public const int MaxHealth = 40;
    /// <summary>How long it whistles down, and from how high (world pixels).</summary>
    public const float FallSeconds = 5f, FallHeight = 900f;
    /// <summary>It drifts after its target at half a player's walk while it falls.</summary>
    public const float FallSpeed = SimConfig.WalkSpeed * 0.5f;
    public const int LandDamage = 25, SlamDamage = 10;
    /// <summary>Anyone this near where it comes down is hit.</summary>
    public const float HitRadius = 9f;
    public const float LandKnockback = 14f, SlamKnockback = 22f;
    public const float StunSeconds = 3f;
    /// <summary>A hop: how far at most, how long in the air, how high, and the pause before the next. About half a walk overall.</summary>
    public const float HopReach = 34f, HopSeconds = 0.5f, HopHeight = 12f, HopPause = 0.35f;
    /// <summary>It goes for the nearest player within this.</summary>
    public const float ChaseRange = 420f;
    /// <summary>A blow that cannot hurt it sends it this far, this fast.</summary>
    public const float KnockDistance = 30f, KnockSeconds = 0.25f;
    const float Radius = 5f, Height = 0.9f;

    public override MobKind Kind => MobKind.DoomDropper;
    public override int FullHealth => MaxHealth;

    /// <summary>The player it is after.</summary>
    public int Target;
    /// <summary>Seconds of daze it still has to sit out.</summary>
    public float Stun;
    /// <summary>The hop it is in the air of: how far it goes (to an eighth of a pixel), and whether it comes down as a slam.</summary>
    public float HopLength;
    public bool HopSlams;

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

    /// <summary>Sets it falling on a player from the top of the sky.</summary>
    internal void StartFall(int player)
    {
        Act = MobAct.Fall; ActTime = FallSeconds; Air = FallHeight; Target = player; FaceX = 0; FaceY = 1;
    }

    /// <summary>Sits it on the ground, about to go for whoever is nearest (tests and set-up).</summary>
    internal void StartOnGround()
    {
        ActTime = HopPause; FaceX = 0; FaceY = 1;
    }

    /// <summary>Leaves it sitting dazed, as after a miss (tests and set-up).</summary>
    internal void Daze()
    {
        Act = MobAct.Stunned; Stun = ActTime = StunSeconds; Air = 0f;
    }

    static bool CanLand(IslandWorld world, float x, float y, float z)
    {
        int floor = world.FloorBelowAtPixel(x, y, z, 1f);
        if (floor == IslandWorld.NoGround || floor < z - 1.001f) return false;
        if (Canvas.Landmarks.Shelters(world, x, y, floor)) return false;   // it won't hop onto the altar (0.4.3)
        return !world.BodyBlockedAtPixel(x, y, z, Radius, Height, 1f) && !world.HitsTree(x, y, Radius, z);
    }

    /// <summary>Everyone close enough to where it just came down is hurt and shoved away. Returns whether anyone was.</summary>
    bool LandsOn(Mobs herd, IReadOnlyDictionary<int, PlayerState> players, int damage, float knock)
    {
        bool any = false;
        foreach (var (id, p) in players)
        {
            if (p.Mode != PlayerMode.Walking) continue;
            float dx = p.X - X, dy = p.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
            if (dist > HitRadius || MathF.Abs(p.Z - Z) > 1.2f) continue;
            // Shoved away from it; from dead centre, the way it was heading.
            if (dist > 0.5f) herd.Hurts(new MobHit(id, damage, dx / dist, dy / dist, knock));
            else herd.Hurts(new MobHit(id, damage, FaceX, FaceY, knock));
            any = true;
        }
        return any;
    }

    /// <summary>One tick. False when it is gone (over an edge, or it came down on nothing).</summary>
    internal override bool Step(Mobs herd, in MobTick t)
    {
        var (world, dt, players) = (t.World, t.Dt, t.Players);
        Hurt = MathF.Min(Hurt + dt, 99f);
        ActTime -= dt;
        switch (Act)
        {
            case MobAct.Fall:
            {
                // It steers for its target, slower than they walk: keep moving and it comes down behind you.
                if (players.TryGetValue(Target, out var aim) && aim.Mode == PlayerMode.Walking)
                {
                    float dx = aim.X - X, dy = aim.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > 0.01f)
                    {
                        float step = MathF.Min(dist, FallSpeed * dt);
                        X += dx / dist * step; Y += dy / dist * step;
                        FaceX = dx / dist; FaceY = dy / dist;
                    }
                }
                int under = world.FloorBelowAtPixel(X, Y, IslandWorld.MaxLevel);
                if (under != IslandWorld.NoGround) Z = under;
                float gone = 1f - MathF.Max(ActTime, 0f) / FallSeconds;
                Air = FallHeight * (1f - gone * gone);   // gathering speed all the way down
                if (ActTime > 0f) break;
                Air = 0f;
                if (under == IslandWorld.NoGround) return false;   // nothing there: it falls on through the sky
                if (LandsOn(herd, players, LandDamage, LandKnockback)) { Act = MobAct.Idle; ActTime = 0.8f; }
                else { Act = MobAct.Stunned; Stun = ActTime = StunSeconds; }
                break;
            }
            case MobAct.Stunned:
                Stun = MathF.Max(ActTime, 0f);
                if (ActTime <= 0f) { Act = MobAct.Idle; ActTime = HopPause; }
                if (!Settle(world)) return true;
                break;
            case MobAct.Idle:
            {
                if (!Settle(world)) return true;
                if (ActTime > 0f) break;
                // The nearest player it can get at: a hop toward them, or onto them when they are in reach.
                float best = ChaseRange;
                PlayerState? target = null;
                foreach (var (id, p) in players)
                {
                    float d = MathF.Sqrt((p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y));
                    if (p.Mode != PlayerMode.Walking || d >= best || Canvas.Landmarks.Shelters(world, p)) continue;
                    best = d; target = p; Target = id;
                }
                ActTime = 0.5f;
                if (target is not { } go) break;
                float ux = best > 0.01f ? (go.X - X) / best : FaceX, uy = best > 0.01f ? (go.Y - Y) / best : FaceY;
                FaceX = ux; FaceY = uy;
                // Not off an edge or into a wall of its own accord: a shorter hop if the full one will not do.
                foreach (float part in new[] { 1f, 0.5f, 0.25f })
                {
                    float reach = MathF.Min(best, HopReach) * part;
                    float lx = X + ux * reach, ly = Y + uy * reach;
                    if (!CanLand(world, lx, ly, Z) || world.WallBlocksMove(X, Y, lx, ly, Z, Radius, Height)) continue;
                    Act = MobAct.Hop; ActTime = HopSeconds;
                    HopLength = (int)MathF.Round(reach * 8f) / 8f;   // how far, and whether it is a slam
                    HopSlams = best <= HopReach && part == 1f;
                    break;
                }
                break;
            }
            case MobAct.Hop:
            {
                float step = HopLength / HopSeconds * MathF.Min(dt, dt + ActTime);
                float nx = X + FaceX * step, ny = Y + FaceY * step;
                if (!world.BodyBlockedAtPixel(nx, ny, Z, Radius, Height, 1f) && !world.WallBlocksMove(X, Y, nx, ny, Z, Radius, Height)) { X = nx; Y = ny; }
                float k = 1f - MathF.Max(ActTime, 0f) / HopSeconds;
                Air = HopHeight * 4f * k * (1f - k);
                if (ActTime > 0f) break;
                Air = 0f;
                if (!Settle(world)) return true;
                if (!HopSlams) { Act = MobAct.Idle; ActTime = HopPause; }
                else if (LandsOn(herd, players, SlamDamage, SlamKnockback)) { Act = MobAct.Idle; ActTime = 0.7f; }
                else { Act = MobAct.Stunned; Stun = ActTime = StunSeconds; }
                break;
            }
            case MobAct.Knocked:
            {
                // Sliding from a blow: walls and rises stop it, an edge does not.
                float step = KnockDistance / KnockSeconds * dt;
                float nx = X + FaceX * step, ny = Y + FaceY * step;
                if (!world.BodyBlockedAtPixel(nx, ny, Z, Radius, Height, 0.3f) && !world.HitsTree(nx, ny, Radius, Z)
                    && !world.WallBlocksMove(X, Y, nx, ny, Z, Radius, Height)) { X = nx; Y = ny; }
                else ActTime = 0f;
                if (ActTime > 0f) break;
                // It looks back at whoever hit it, and sits out what daze it had left.
                FaceX = -FaceX; FaceY = -FaceY;
                if (Stun > 0f) { Act = MobAct.Stunned; ActTime = Stun; }
                else { Act = MobAct.Idle; ActTime = 0.6f; }
                Settle(world);
                break;
            }
            case MobAct.Plunge:
                Z -= 14f * dt;
                if (ActTime <= 0f) return false;
                break;
            default:
                Act = MobAct.Idle; ActTime = HopPause;
                break;
        }
        return true;
    }

    /// <summary>Stands it on whatever is under it. With nothing there it goes over the edge (false): the long drop kills it, and it leaves nothing.</summary>
    bool Settle(IslandWorld world)
    {
        int floor = world.FloorBelowAtPixel(X, Y, Z, 1f);
        if (floor != IslandWorld.NoGround) { Z = floor; return true; }
        Act = MobAct.Plunge; ActTime = 1.6f; Air = 0f; Stun = 0f;
        return false;
    }

    internal override BlowResult TakeBlow(Mobs herd, ref Blow blow)
    {
        if (Act is MobAct.Fall or MobAct.Plunge || Air > 16f) return BlowResult.Untouched;   // still up out of reach, or already gone
        Hurt = 0f;
        if (blow.Tool == ToolKind.Pickaxe)
        {
            Health -= blow.Damage;
            if (Health <= 0)
            {
                // Broken up on land: its stone, the Incendium that lit its eyes, and its core.
                blow.World.Drops.Spawn(ItemId.StoneBlock, herd.Rng.Next(3, 11), X, Y, Z + 0.4f, 6f);
                blow.World.Drops.Spawn(ItemId.Incendium, 2, X, Y, Z + 0.4f, 6f);
                blow.World.Drops.Spawn(ItemId.DoomCore, 1, X, Y, Z + 0.5f, 3f);
                return BlowResult.Killed;
            }
        }
        else
        {
            if (Act == MobAct.Stunned) Stun = MathF.Max(ActTime, 0f);
            Act = MobAct.Knocked; ActTime = KnockSeconds; Air = 0f;
            (FaceX, FaceY) = blow.Away;
        }
        return BlowResult.Hit;
    }
}
