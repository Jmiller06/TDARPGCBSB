using System;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// Where a ladder (0.4.4) is on screen: a strip standing one level high on the edge of its hex toward the side it hangs
/// against. Worked out from the layout numbers alone, for the picture and for the mouse.
/// </summary>
public static class LadderLayout
{
    /// <summary>The picture's size, and where the middle of the cell's floor is in it.</summary>
    public const int W = Iso.HexW, H = Iso.HexH + Art.LevelPx;
    public static readonly Vector2 Anchor = new(Iso.HexW / 2, Iso.HexH / 2 + Art.LevelPx);

    static readonly Vector2[] Corners = { new(16, 0), new(8, 8), new(-8, 8), new(-16, 0), new(-8, -8), new(8, -8) };

    /// <summary>The two ends of the hex edge toward a side, left one first, from the middle of the hex.</summary>
    static (Vector2 A, Vector2 B) Edge(int side)
    {
        var n = Iso.HexCenter(Hex.Neighbors[side].Dq, Hex.Neighbors[side].Dr);
        int best = 0;
        float most = float.MinValue;
        for (int i = 0; i < 6; i++)
        {
            float dot = Vector2.Dot(Corners[i] + Corners[(i + 1) % 6], n);
            if (dot > most) { most = dot; best = i; }
        }
        var (a, b) = (Corners[best], Corners[(best + 1) % 6]);
        return a.X <= b.X ? (a, b) : (b, a);
    }

    /// <summary>
    /// Is this offset from the middle of a hex top on one of the two rope ends that come up over its edge toward
    /// <paramref name="side"/>, where the top ladder of a chain hangs from it?
    /// </summary>
    public static bool OnRopeEnd(int side, float dx, float dy)
    {
        var (a, b) = Edge(side);
        float inset = b.X - a.X > 10f ? 0.25f : 0.1f;
        var mid = (a + b) / 2f;
        var inward = -mid / mid.Length();
        foreach (float t in new[] { inset + 0.5f / (b.X - a.X), 1f - inset - 0.5f / (b.X - a.X) })
        {
            var from = a + (b - a) * t;
            var d = new Vector2(dx, dy) - from;
            float along = Vector2.Dot(d, inward);
            if (along >= -0.5f && along <= 3.5f && (d - inward * along).Length() <= 0.75f) return true;
        }
        return false;
    }

    /// <summary>
    /// What of a ladder hanging against <paramref name="side"/> is at an offset from the middle of its cell's floor:
    /// 0 nothing, 1 the open space between its ropes, 2 a rung, 3 a rope.
    /// </summary>
    public static int At(int side, float dx, float dy)
    {
        var (a, b) = Edge(side);
        float t = (dx - a.X) / (b.X - a.X);
        // Seen face on it is half the edge wide; seen at a slant, nearly the whole of the short run it has.
        float inset = b.X - a.X > 10f ? 0.25f : 0.1f;
        if (t < inset || t > 1f - inset) return 0;
        float up = a.Y + (b.Y - a.Y) * t - dy;
        if (up <= 0f || up > Art.LevelPx) return 0;
        float px = (b.X - a.X) * (t - inset), width = (b.X - a.X) * (1f - 2f * inset);
        if (px < 1f || px >= width - 1f) return 3;
        return (int)up % 3 == 1 ? 2 : 1;
    }
}
