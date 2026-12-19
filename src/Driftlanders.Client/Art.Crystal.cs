using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The Aether Crystal (Miller, 0.4.2): "a big blue faceted crystal that floats gently up and down with a golden metal
/// hexagonal ring around its midsection that stays put and makes no contact with the crystal, with the same diameter as a
/// core block." A little model like the brazier: a six-sided double point of blue crystal, and a flat gold hex band round
/// it with a gap all the way round. <see cref="CrystalFrames"/> pictures, the crystal a little higher or lower in each.
/// </summary>
public sealed partial class Art
{
    public const int CrystalFrames = 8;
    /// <summary>Seconds for one rise and fall.</summary>
    public const double CrystalPeriod = 3.2;
    public readonly Texture2D[] Crystals = new Texture2D[CrystalFrames];
    /// <summary>Its pictures are taller than other furniture's: it floats well up off the floor.</summary>
    public const int CrystalW = 40, CrystalH = 50;
    public static readonly Vector2 CrystalAnchor = new(20, 40);

    static readonly Color CrystalPale = new(176, 226, 255), CrystalBlue = new(96, 170, 246), CrystalDeep = new(44, 102, 206), CrystalCore = new(214, 242, 255);

    // Sizes: u, v in world pixels (a core block's top is a hex about 5.8 across from middle to corner), z in screen pixels.
    const float RingOuter = 5.8f, RingInner = 5.2f, RingZ = 14f, RingHalfH = 0.9f;
    const float CrystalWide = 3.0f, CrystalLow = 3f, CrystalMid = 14f, CrystalHigh = 30f;

    /// <summary>How far a hex reaches at angle a, for a corner distance of 1: flat sides face 30 degrees off the corners.</summary>
    static float HexReach(float a)
    {
        float sector = MathF.PI / 3f;
        float off = a - sector * MathF.Floor(a / sector) - sector / 2f;
        return MathF.Cos(sector / 2f) / MathF.Cos(off);
    }

    static void PaintCrystal(Splat s, float bob)
    {
        // The ring: a flat band of gold, hexagonal, as wide as a core block, standing still at the crystal's middle.
        s.Part = 1;
        for (float a = 0; a < MathF.Tau; a += 0.015f)
        {
            float k = HexReach(a), cu = MathF.Cos(a), cv = MathF.Sin(a);
            // The outer face of the side this angle is on: its normal points out from the side's middle.
            float side = MathF.PI / 3f * MathF.Floor(a / (MathF.PI / 3f)) + MathF.PI / 6f;
            float nu = MathF.Cos(side), nv = MathF.Sin(side);
            for (float z = RingZ - RingHalfH; z <= RingZ + RingHalfH; z += 0.1f)
            {
                var gold = MathF.Abs(z - RingZ) > RingHalfH - 0.35f ? BrazierGoldDeep : BrazierGold;
                s.Point(cu * k * RingOuter, cv * k * RingOuter, z, nu, nv, 0, gold);
                s.Point(cu * k * RingInner, cv * k * RingInner, z, -nu, -nv, 0, BrazierGoldDeep);
            }
            for (float r = RingInner; r <= RingOuter; r += 0.1f)
            {
                s.Point(cu * k * r, cv * k * r, RingZ + RingHalfH, 0, 0, 1, BrazierGold);
                s.Point(cu * k * r, cv * k * r, RingZ - RingHalfH, 0, 0, -1, BrazierGoldDeep);
            }
        }
        // The crystal: six facets up to a point and six down to a point, widest just above the ring's middle.
        s.Part = 2;
        float low = CrystalLow + bob, mid = CrystalMid + bob, high = CrystalHigh + bob;
        for (float z = low; z <= high; z += 0.08f)
        {
            bool upper = z >= mid;
            float t = upper ? (high - z) / (high - mid) : (z - low) / (mid - low);   // 1 at the widest, 0 at the points
            float w = CrystalWide * t;
            for (float a = 0; a < MathF.Tau; a += 0.03f)
            {
                float k = HexReach(a);
                int facet = (int)MathF.Floor(a / (MathF.PI / 3f));
                float side = MathF.PI / 3f * facet + MathF.PI / 6f;
                float slope = CrystalWide / (upper ? high - mid : mid - low);
                float nu = MathF.Cos(side), nv = MathF.Sin(side), nz = upper ? slope : -slope;
                // Lighter toward the top and on every other facet, with a bright seam down the edges between facets.
                float edge = MathF.Abs(k - 1f) < 0.004f ? 1f : 0f;
                var c = upper ? Color.Lerp(CrystalBlue, CrystalPale, (z - mid) / (high - mid) * 0.8f) : Color.Lerp(CrystalDeep, CrystalBlue, t);
                if (facet % 2 == 1) c = Color.Lerp(c, CrystalDeep, 0.18f);
                if (edge > 0 || MathF.Abs(z - mid) < 0.1f) c = CrystalCore;
                s.Point(MathF.Cos(a) * k * w, MathF.Sin(a) * k * w, z, nu, nv, nz, c);
            }
        }
    }

    void LoadCrystals(GraphicsDevice gd)
    {
        var ink = new Color(30, 40, 80);
        for (int f = 0; f < CrystalFrames; f++)
        {
            var s = new Splat(CrystalW, CrystalH, CrystalAnchor, IslandWorld.FacingVector(0));
            PaintCrystal(s, 1.6f * MathF.Sin(MathF.Tau * f / CrystalFrames));
            s.PartLines(ink);
            s.Outline(ink);
            Crystals[f] = s.ToTexture(gd);
        }
        if (TryLoad("icon_aether_crystal.png") is { } icon) Icons[ItemId.AetherCrystal] = icon;
        else
        {
            var small = new Splat(16, 16, new Vector2(8, 16), IslandWorld.FacingVector(0), 0.5f);
            PaintCrystal(small, 0f);
            small.Outline(Ink);
            Icons[ItemId.AetherCrystal] = small.ToTexture(gd);
        }
        if (Environment.GetEnvironmentVariable("DRIFT_DUMP_FURNITURE") is { Length: > 0 } dump)
            for (int i = 0; i < Crystals.Length; i++)
                using (var f = System.IO.File.Create(System.IO.Path.Combine(dump, $"crystal_{i}.png"))) Crystals[i].SaveAsPng(f, CrystalW, CrystalH);
    }

    void DisposeCrystals() { foreach (var t in Crystals) t?.Dispose(); }
}
