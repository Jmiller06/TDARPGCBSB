using System;

namespace Driftlanders.Core.World;

/// <summary>Furniture (0.2.4): the Simple Cot's shape, and standing on it.</summary>
public sealed partial class IslandWorld
{
    /// <summary>How high a cot's top is above the floor it stands on, in levels.</summary>
    public const float CotTop = 0.4f;
    /// <summary>Half a cot's length and half its width, in world pixels: it runs nearly corner to corner across its hex.</summary>
    public const float CotHalfLength = 10f, CotHalfWidth = 4.5f;

    /// <summary>The unit world direction a cot's long side runs along (axis 0 to 2: 0, 60 or 120 degrees round from east). The head is at the far end of minus this.</summary>
    public static (float X, float Y) CotAxisVector(int axis)
    {
        float a = (((axis % 3) + 3) % 3) * MathF.PI / 3f;
        return (MathF.Cos(a), MathF.Sin(a));
    }

    /// <summary>Is a point (world pixels) over the cot of this axis whose centre is (cx, cy)?</summary>
    public static bool OverCot(float px, float py, float cx, float cy, int axis)
    {
        var (ax, ay) = CotAxisVector(axis);
        float dx = px - cx, dy = py - cy;
        float along = dx * ax + dy * ay, across = -dx * ay + dy * ax;
        return MathF.Abs(along) <= CotHalfLength && MathF.Abs(across) <= CotHalfWidth;
    }

    /// <summary>
    /// The top of a cot under a point, no more than <paramref name="stepUp"/> above z, or null. A cot can reach a
    /// little past its own hex at its ends, so the neighbours are looked at too.
    /// </summary>
    public float? CotBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        float? best = null;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0) continue;
            var (cx, cy) = Hex.Center(bq, br);
            foreach (var (level, kind) in blocks)
            {
                if (!kind.IsCot()) continue;
                float h = level + CotTop;
                if (h <= z + stepUp + 0.001f && (best == null || h > best) && OverCot(px, py, cx, cy, kind.CotAxis())) best = h;
            }
        }
        return best;
    }

    /// <summary>Is there a floor for furniture to stand on in cell (q, r, level): solid under it, a platform, or Oak Floor boards?</summary>
    public bool FurnitureFloor(int q, int r, int level) =>
        IsSolid(q, r, level - 1) || Edits.FloorAt(q, r, level) || Edits.BoardsAt(q, r, level) != 0;
}
