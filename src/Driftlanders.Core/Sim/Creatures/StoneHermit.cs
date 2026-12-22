using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// A Stone Hermit (Miller, 0.4.4): a crab that lives in a lump of stone. At rest it is no creature at all but a block in
/// the world that looks like a Stone Node, a twentieth smaller or bigger (<see cref="BlockKind.SmallHermitNode"/>).
/// Struck with a pickaxe it puts out four legs, two eyes on stalks and two pincer claws and charges through whoever
/// struck it, then scuttles about them in short bursts, keeping its face to them. A pickaxe in the face makes it snap
/// back. Only a pickaxe hurts it. Once up it is not saved with the world, like other hostile creatures.
/// </summary>
public sealed class StoneHermit : Mob
{
    /// <summary>Eight blows of a Simple Pickaxe (8), the one that wakes it included; seven of a Fero one (10).</summary>
    public const int MaxHealth = 64;
    /// <summary>How much smaller or bigger than a Stone Node it is.</summary>
    public const float SizeOff = 0.05f;
    /// <summary>A claw snapping back: the health it costs, and how far it shoves (a medium shove, like a Doom Dropper's slam).</summary>
    public const int SnapDamage = 15;
    public const float SnapKnockback = 22f, ChargeKnockback = 22f;
    /// <summary>A blow counts as in its face from within this of where it looks.</summary>
    public const float FrontHalfAngle = 60f * MathF.PI / 180f;
    /// <summary>Seconds to get up; the charge's speed, how far past its foe it goes, and the longest it runs.</summary>
    public const float RiseSeconds = 0.7f, ChargeSpeed = 170f, ChargePast = 44f, ChargeSeconds = 1.6f;
    /// <summary>Anyone this near it as it charges is hit.</summary>
    public const float HitRadius = 10f;
    /// <summary>Short bursts sideways, and how fast it can turn to keep facing someone (radians a second): run round it and you get behind it.</summary>
    public const float ScuttleSpeed = 72f, TurnSpeed = 2f;
    /// <summary>It keeps about this far from its foe.</summary>
    public const float KeepsOff = 34f;
    public const float SnapSeconds = 0.35f;
    /// <summary>It minds players this near; past it, it stays where it is.</summary>
    public const float SightRange = 220f;
    const float Radius = 5f, Height = 0.8f;

    public override MobKind Kind => MobKind.StoneHermit;
    public override int FullHealth => MaxHealth;

    /// <summary>A twentieth bigger than a Stone Node, rather than smaller.</summary>
    public bool Big;
    /// <summary>The player it is after (0: whoever is nearest).</summary>
    public int Target;
    /// <summary>Which way its burst goes (it runs sideways, not the way it faces).</summary>
    float _runX, _runY;
    bool _struck;

    /// <summary>Its size beside a Stone Node.</summary>
    public float Scale => Big ? 1f + SizeOff : 1f - SizeOff;

    /// <summary>Gets it up, after whoever struck it.</summary>
    internal void Rise(bool big, int struckBy, int damage)
    {
        Big = big; Target = struckBy;
        Health = Math.Max(1, MaxHealth - damage);
        if (damage > 0) Hurt = 0f;
        Act = MobAct.Rise; ActTime = RiseSeconds;
        FaceX = 0f; FaceY = 1f;
    }

    internal override bool Step(Mobs herd, in MobTick t)
    {
        var world = t.World;
        float dt = t.Dt;
        int floor = world.FloorBelowAtPixel(X, Y, Z, 1f);
        if (floor == IslandWorld.NoGround) return false;   // the ground went from under it: lost to the sky
        Z = floor;
        Hurt = MathF.Min(Hurt + dt, 99f);
        ActTime -= dt;

        bool seen = Foe(t, out var foe);
        float dx = foe.X - X, dy = foe.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);

        switch (Act)
        {
            case MobAct.Rise:
                if (seen && dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                if (ActTime > 0f) break;
                if (!seen) { Rest(herd); break; }
                // Straight at where they are now, and on past them.
                Act = MobAct.Charge; ActTime = MathF.Min((dist + ChargePast) / ChargeSpeed, ChargeSeconds);
                _struck = false;
                break;

            case MobAct.Charge:
                // Everyone it runs into is knocked back, once in a charge.
                if (!_struck)
                    foreach (var (id, p) in t.Players)
                    {
                        float px = p.X - X, py = p.Y - Y;
                        if (p.Mode != PlayerMode.Walking || MathF.Abs(p.Z - Z) > 1f || px * px + py * py > HitRadius * HitRadius) continue;
                        herd.Hurts(new MobHit(id, 0, FaceX, FaceY, ChargeKnockback));
                        _struck = true;
                    }
                if (!Walk(world, FaceX, FaceY, ChargeSpeed * dt) || ActTime <= 0f) Rest(herd);
                break;

            case MobAct.Scuttle:
                if (seen) TurnTo(dx, dy, dt);
                if (!Walk(world, _runX, _runY, ScuttleSpeed * dt) || ActTime <= 0f) Rest(herd);
                break;

            case MobAct.Snap:
                if (ActTime <= 0f) Rest(herd);
                break;

            default:
                if (!seen) { Act = MobAct.Idle; if (ActTime <= 0f) ActTime = 0.5f; break; }
                TurnTo(dx, dy, dt);
                if (ActTime > 0f) break;
                // Off sideways, round one way or the other, in or out a little to keep its distance.
                float side = herd.Rng.Next(2) == 0 ? 1f : -1f, inward = Math.Clamp((dist - KeepsOff) / KeepsOff, -1f, 1f);
                float ux = dist > 0.01f ? dx / dist : FaceX, uy = dist > 0.01f ? dy / dist : FaceY;
                float rx = -uy * side + ux * inward, ry = ux * side + uy * inward, len = MathF.Sqrt(rx * rx + ry * ry);
                _runX = rx / len; _runY = ry / len;
                Act = MobAct.Scuttle; ActTime = herd.Range(0.25f, 0.55f);
                break;
        }
        return true;
    }

    /// <summary>A pause before its next burst.</summary>
    void Rest(Mobs herd) { Act = MobAct.Idle; ActTime = herd.Range(0.3f, 0.8f); }

    /// <summary>Whoever it is after: the one who struck it while they are about, else the nearest player in sight.</summary>
    bool Foe(in MobTick t, out PlayerState foe)
    {
        if (t.Players.TryGetValue(Target, out foe) && Minds(t.World, foe)) return true;
        foe = default;
        float best = float.MaxValue;
        foreach (var (id, p) in t.Players)
        {
            float d = (p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y);
            if (d >= best || !Minds(t.World, p)) continue;
            best = d; foe = p; Target = id;
        }
        return best < float.MaxValue;
    }

    bool Minds(IslandWorld world, in PlayerState p) =>
        p.Mode == PlayerMode.Walking && MathF.Abs(p.Z - Z) <= 3f && !Canvas.Landmarks.Shelters(world, p)
        && (p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y) <= SightRange * SightRange;

    /// <summary>Turns its face toward (dx, dy), as far as it can in this time.</summary>
    void TurnTo(float dx, float dy, float dt)
    {
        if (dx * dx + dy * dy < 0.01f) return;
        float now = MathF.Atan2(FaceY, FaceX), turn = MathF.IEEERemainder(MathF.Atan2(dy, dx) - now, MathF.Tau);
        now += Math.Clamp(turn, -TurnSpeed * dt, TurnSpeed * dt);
        FaceX = MathF.Cos(now); FaceY = MathF.Sin(now);
    }

    static bool CanStand(IslandWorld world, float x, float y, float z)
    {
        int f = world.FloorBelowAtPixel(x, y, z, 1f);
        if (f == IslandWorld.NoGround || f < z - 1f) return false;
        if (Canvas.Landmarks.Shelters(world, x, y, f)) return false;   // hostile creatures keep off the altar (0.4.3)
        return !world.BodyBlockedAtPixel(x, y, z, Radius, Height, 1f) && !world.HitsTree(x, y, Radius, z);
    }

    /// <summary>A step if the way is clear, looking a little further on so it stops short of an edge.</summary>
    bool Walk(IslandWorld world, float dx, float dy, float dist)
    {
        float nx = X + dx * dist, ny = Y + dy * dist;
        if (!CanStand(world, nx, ny, Z) || !CanStand(world, nx + dx * 5f, ny + dy * 5f, Z)) return false;
        if (world.WallBlocksMove(X, Y, nx, ny, Z, Radius, Height)) return false;
        X = nx; Y = ny;
        Z = world.FloorBelowAtPixel(nx, ny, Z, 1f);
        return true;
    }

    // ---------------------------------------------------------------- fighting

    internal override BlowResult TakeBlow(Mobs herd, ref Blow blow)
    {
        if (blow.Tool != ToolKind.Pickaxe) { Hurt = 0f; return BlowResult.Hit; }   // it glances off the stone
        Health -= blow.Damage;
        if (Health <= 0)
        {
            blow.World.Drops.Spawn(ItemId.StoneBlock, herd.Rng.Next(2, 6), X, Y, Z + 0.4f, 6f);
            blow.World.Drops.Spawn(ItemId.RawHermitMeat, herd.Rng.Next(1, 3), X, Y, Z + 0.4f, 4f);
            return BlowResult.Killed;
        }
        Hurt = 0f;
        if (blow.Player != 0) Target = blow.Player;
        var (awayX, awayY) = blow.Away;
        bool front = -(FaceX * awayX + FaceY * awayY) >= MathF.Cos(FrontHalfAngle);
        if (front && Act != MobAct.Rise)
        {
            blow.Counter += SnapDamage;
            blow.KnockX -= awayX; blow.KnockY -= awayY;
            blow.KnockDistance = MathF.Max(blow.KnockDistance, SnapKnockback);
            Act = MobAct.Snap; ActTime = SnapSeconds;
        }
        return BlowResult.Hit;
    }

    // ---------------------------------------------------------------- wire

    protected internal override int WireFlags => Big ? 0x40 : 0;
    protected internal override void ReadWireFlags(int flags) => Big = (flags & 0x40) != 0;
}
