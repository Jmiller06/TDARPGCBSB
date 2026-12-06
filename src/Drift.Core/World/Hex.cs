using System;

namespace Drift.Core.World;

/// <summary>
/// The hex grid: pointy-top hexagons in axial coordinates (q, r). Rows run
/// left to right; each row is shifted half a hex from the one above.
///
///   neighbours: east (+1, 0), west (-1, 0), north-east (+1, -1),
///   north-west (0, -1), south-east (0, +1), south-west (-1, +1)
///
/// Positions are world pixels on the flat ground plane. Players move freely
/// in pixels; the grid is only used to look up what the ground is.
/// See https://www.redblobgames.com/grids/hexagons/ for the maths.
/// </summary>
public static class Hex
{
    /// <summary>Distance between opposite flat sides, in world pixels (also the distance between neighbouring centres).</summary>
    public const float Width = 20f;
    /// <summary>Centre to corner. Width / sqrt(3).</summary>
    public const float Radius = 11.547005f;
    /// <summary>Vertical distance between rows. 1.5 * Radius.</summary>
    public const float RowStep = 17.320508f;

    public static readonly (int Dq, int Dr)[] Neighbors = { (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1) };

    public static (float X, float Y) Center(int q, int r) => (Width * (q + r * 0.5f), RowStep * r);

    /// <summary>The hex containing a world pixel.</summary>
    public static (int Q, int R) FromPixel(float x, float y)
    {
        float qf = (x * 0.57735027f - y / 3f) / Radius;   // sqrt(3)/3
        float rf = (2f / 3f * y) / Radius;
        return Round(qf, rf);
    }

    /// <summary>Rounds fractional axial coordinates to the nearest hex (via cube coordinates).</summary>
    public static (int Q, int R) Round(float qf, float rf)
    {
        float sf = -qf - rf;
        int q = (int)MathF.Round(qf), r = (int)MathF.Round(rf), s = (int)MathF.Round(sf);
        float dq = MathF.Abs(q - qf), dr = MathF.Abs(r - rf), ds = MathF.Abs(s - sf);
        if (dq > dr && dq > ds) q = -r - s;
        else if (dr > ds) r = -q - s;
        return (q, r);
    }

    /// <summary>Steps between two hexes.</summary>
    public static int Distance(int q1, int r1, int q2, int r2)
    {
        int dq = q1 - q2, dr = r1 - r2;
        return (Math.Abs(dq) + Math.Abs(dq + dr) + Math.Abs(dr)) / 2;
    }
}
