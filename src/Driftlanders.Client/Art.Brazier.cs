using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The Aetherium Brazier (Miller, 0.4.2): "an ornately filigreed metal brazier made of the blue and gold minerals found
/// in Aetherite" with "a bright purple flame". A little model like the other furniture: a bowl of pale blue metal laced
/// with gold filigree, a gold rim, three gold legs curling out to their feet, a gold medallion with a blue stone on the
/// side it faces, and a purple flame. Eight facings (Hex.Lines) and two flame frames for each.
/// </summary>
public sealed partial class Art
{
    /// <summary>Facing 0 to 7, flame frame 0 or 1: <see cref="BrazierFrames"/> frames per facing.</summary>
    public readonly Texture2D[] Braziers = new Texture2D[8 * BrazierFrames];
    public const int BrazierFrames = 3;

    static readonly Color BrazierBlue = new(132, 182, 228), BrazierBlueDeep = new(78, 120, 176), BrazierGold = new(226, 186, 76), BrazierGoldDeep = new(170, 128, 44);
    static readonly Color EmberDeep = new(60, 18, 70), Ember = new(130, 40, 150);
    static readonly Color FlameOuter = new(150, 54, 220), FlameMid = new(204, 110, 255), FlameCore = new(250, 214, 255);
    public static readonly Color BrazierLight = new(196, 120, 255);

    /// <summary>The bowl's radius at height z (screen pixels above the floor): it widens from the stem to the rim.</summary>
    static float BowlRadius(float z) => 2.4f + MathF.Pow(Math.Clamp((z - BowlFoot) / (Rim - BowlFoot), 0f, 1f), 0.6f) * 4.4f;
    const float BowlFoot = 4f, Rim = 11f;

    static void PaintBrazier(Splat s, int frame)
    {
        const float bowlFoot = BowlFoot, rim = Rim;
        // Three legs, gold, curling out from under the bowl to scrolled feet: one at the back, two at the front corners.
        s.Part = 1;
        for (int leg = 0; leg < 3; leg++)
        {
            float a = MathF.PI + leg * MathF.Tau / 3f;
            float cu = MathF.Cos(a), cv = MathF.Sin(a);
            var top = new Vector3(cu * 2.6f, cv * 2.6f, bowlFoot + 1f);
            var knee = new Vector3(cu * 5.4f, cv * 5.4f, 2.6f);
            var foot = new Vector3(cu * 5.0f, cv * 5.0f, 0.4f);
            s.Stick(top, knee, 0.55f, t => Color.Lerp(BrazierGold, BrazierGoldDeep, t * 0.5f));
            s.Stick(knee, foot, 0.55f, _ => BrazierGoldDeep);
            s.Blob(foot + new Vector3(cu * 0.6f, cv * 0.6f, 0), new Vector3(0.9f, 0.9f, 0.7f), _ => BrazierGold);
        }
        // The bowl: pale blue metal laced with gold, scrolls crossing each other round it.
        s.Part = 2;
        for (float z = bowlFoot; z <= rim; z += 0.12f)
        {
            float r = BowlRadius(z);
            for (float a = 0; a < MathF.Tau; a += 0.03f)
            {
                float cu = MathF.Cos(a), cv = MathF.Sin(a);
                float lace = MathF.Min(MathF.Abs(MathF.Sin(a * 4f + z * 0.9f)), MathF.Abs(MathF.Sin(a * 4f - z * 0.9f)));
                var c = lace < 0.22f ? BrazierGold : (z < bowlFoot + 1.2f ? BrazierBlueDeep : BrazierBlue);
                // Slope of the bowl's side, for the light.
                float slope = (BowlRadius(z + 0.2f) - r) / 0.2f;
                s.Point(cu * r, cv * r, z, cu, cv, -slope * 0.6f, c);
            }
        }
        // The rim, a gold band, and the medallion on the side it faces.
        s.Part = 3;
        for (float a = 0; a < MathF.Tau; a += 0.03f)
            for (float t = 0; t < MathF.Tau; t += 0.6f)
            {
                float cu = MathF.Cos(a), cv = MathF.Sin(a);
                float r = BowlRadius(rim) + 0.5f * MathF.Cos(t), z = rim + 0.5f * MathF.Sin(t);
                s.Point(cu * r, cv * r, z, cu * MathF.Cos(t), cv * MathF.Cos(t), MathF.Sin(t), BrazierGold);
            }
        s.Blob(new Vector3(BowlRadius(7.5f) + 0.3f, 0, 7.5f), new Vector3(0.7f, 1.6f, 1.6f), n => n.X > 0.6f && MathF.Abs(n.Y) < 0.45f && MathF.Abs(n.Z) < 0.45f ? BrazierBlueDeep : BrazierGold);
        // Embers filling the bowl.
        s.Part = 0;
        for (float r = 0; r < BowlRadius(rim) - 0.3f; r += 0.3f)
            for (float a = 0; a < MathF.Tau; a += 0.1f)
                s.Point(MathF.Cos(a) * r, MathF.Sin(a) * r, rim - 1.2f, 0, 0, 1, Hash.Unit(7, (int)(a * 10), (int)(r * 3), 1) > 0.6f ? Ember : EmberDeep);
        // The flame: a purple tongue, white-hot at its heart, swaying a little from frame to frame.
        s.Unlit = true;
        float sway = frame switch { 0 => 0f, 1 => 0.9f, _ => -0.8f };
        float tall = frame switch { 0 => 9f, 1 => 10.5f, _ => 8f };
        for (float h = 0; h <= tall; h += 0.15f)
        {
            float f = h / tall;
            float w = 4.4f * MathF.Sin(MathF.PI * MathF.Min(1f, 0.3f + f * 0.8f)) * (1f - f * 0.55f);
            float off = sway * f * f;
            for (float a = 0; a < MathF.Tau; a += 0.08f)
            {
                float u = MathF.Cos(a) * w, v = MathF.Sin(a) * w + off;
                // Seen from the front, the middle of the tongue is hottest: by how far across it the point shows.
                float mid = w < 0.01f ? 0f : MathF.Abs(s.Across(u, v - off)) / w;
                var c = mid > 0.75f || f > 0.8f ? FlameOuter : mid > 0.4f || f > 0.55f ? FlameMid : FlameCore;
                s.Point(u, v, rim - 0.6f + h, 0, 0, 1, c);
            }
        }
        s.Unlit = false;
    }

    void LoadBraziers(GraphicsDevice gd)
    {
        var ink = new Color(40, 30, 60);
        for (int turn = 0; turn < 8; turn++)
            for (int frame = 0; frame < BrazierFrames; frame++)
            {
                var s = new Splat(FurnitureW, FurnitureH, FurnitureAnchor, IslandWorld.FacingVector(turn));
                PaintBrazier(s, frame);
                s.PartLines(ink);
                s.Outline(ink);
                Braziers[turn * BrazierFrames + frame] = s.ToTexture(gd);
            }
        if (TryLoad("icon_aetherium_brazier.png") is { } icon) Icons[ItemId.AetheriumBrazier] = icon;
        else
        {
            var small = new Splat(16, 16, new Vector2(8, 15), IslandWorld.FacingVector(5), 0.55f);
            PaintBrazier(small, 0);
            small.Outline(Ink);
            Icons[ItemId.AetheriumBrazier] = small.ToTexture(gd);
        }
        if (Environment.GetEnvironmentVariable("DRIFT_DUMP_FURNITURE") is { Length: > 0 } dump)
            for (int i = 0; i < Braziers.Length; i++)
                using (var f = System.IO.File.Create(System.IO.Path.Combine(dump, $"brazier_{i / BrazierFrames}_{i % BrazierFrames}.png"))) Braziers[i].SaveAsPng(f, FurnitureW, FurnitureH);
    }

    void DisposeBraziers() { foreach (var t in Braziers) t?.Dispose(); }
}
