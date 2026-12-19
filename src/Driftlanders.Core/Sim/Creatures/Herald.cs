using System;
using System.Linq;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// The Herald of Serenity (Miller, 0.4.3), the Drift's first NPC: a pale celestial being with a golden halo and wings
/// of crystal, floating in prayer over the middle Cosmium platform of the Altar of Serenity. Six limbs, as every living
/// thing of the Drift has: two arms, two legs that taper to a point, two wings.
///
/// For now it only hovers there, facing south, and nothing can hurt or move it. It is not saved: the host puts it back
/// on the altar each time a world starts, as long as the altar's middle platform is there.
/// </summary>
public sealed class Herald : Mob
{
    public const int MaxHealth = 100;

    public override MobKind Kind => MobKind.Herald;
    public override int FullHealth => MaxHealth;
    public override int Experience => 0;
    /// <summary>It stays on the altar however far away everyone goes.</summary>
    public override bool Kept => true;

    /// <summary>Where the Herald floats in a world: over the middle of the altar's middle Cosmium platform, or null with no altar there.</summary>
    public static (float X, float Y, float Z)? Spot(IslandWorld world)
    {
        if (world.IsCanvas) return null;
        var (q, r, foot) = Canvas.Landmarks.AltarSpot(world);
        // The altar's highest Cosmium platform on its middle hex (a low one, two levels up as Miller built it).
        foreach (var (level, kind) in world.Edits.BlocksIn(q, r).OrderByDescending(b => b.Key))
            if (level >= foot && kind.IsPlatform() && BlockCatalog.Find(kind)?.Material == BuildMaterial.Cosmium)
            {
                var (x, y) = Hex.Center(q, r);
                return (x, y, kind.IsLowPlatform() ? level + WorldEdits.PlatformThick : level);
            }
        return null;
    }

    /// <summary>Host: puts the Herald on the altar if it isn't in the world yet. Returns its id, or 0 when there is no altar for it.</summary>
    public static int Summon(IslandWorld world)
    {
        if (world.Mobs.All.FirstOrDefault(m => m is Herald) is { } there) return there.Id;
        return Spot(world) is { } at ? world.Mobs.Add(MobKind.Herald, at.X, at.Y, at.Z) : 0;
    }

    internal override bool Step(Mobs herd, in MobTick t)
    {
        Act = MobAct.Idle;
        FaceX = 0f; FaceY = 1f;   // it looks out over the altar's steps, to the south
        Hurt += t.Dt;
        return true;
    }

    /// <summary>Blows pass through it as through light.</summary>
    internal override BlowResult TakeBlow(Mobs herd, ref Blow blow) => BlowResult.Untouched;
}
