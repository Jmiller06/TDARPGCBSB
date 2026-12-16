using System;

namespace Driftlanders.Core.World;

/// <summary>
/// The hex grid: flat-top hexagons in axial coordinates (q, r). Columns (one
/// q) run north to south; each column is shifted half a hex down from the one
/// to its west.
///
///   neighbours: south-east (+1, 0), north-east (+1, -1), north (0, -1),
///   north-west (-1, 0), south-west (-1, +1), south (0, +1)
///
/// Seen from the south, a block shows three sides: south-west, south and
/// south-east. Positions are world pixels on the flat ground plane. Players
/// move freely in pixels; the grid is only used to look up what the ground is.
/// See https://www.redblobgames.com/grids/hexagons/ for the maths.
/// </summary>
public static class Hex
{
    /// <summary>Distance between opposite flat sides, in world pixels (also the distance between neighbouring centres).</summary>
    public const float Width = 20f;
    /// <summary>Centre to corner. Width / sqrt(3).</summary>
    public const float Radius = 11.547005f;
    /// <summary>Horizontal distance between columns. 1.5 * Radius.</summary>
    public const float ColStep = 17.320508f;

    /// <summary>Indexes of the three sides that face the camera.</summary>
    public const int SouthEast = 0, SouthWest = 4, South = 5;

    public static readonly (int Dq, int Dr)[] Neighbors = { (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1) };

    /// <summary>
    /// The lines a wall can run along from a hex (0.3): toward each of the six neighbours (0 to 5, as
    /// <see cref="Neighbors"/>), and due east (6) and due west (7), the grid's fourth axis, square on to the camera.
    /// East and west reach the hex two columns over on the same row, running along the flat edge between the two
    /// hexes of the column in between.
    /// </summary>
    public static readonly (int Dq, int Dr)[] Lines = { (1, 0), (1, -1), (0, -1), (-1, 0), (-1, 1), (0, 1), (2, -1), (-2, 1) };
    public const int East = 6, West = 7;

    /// <summary>The same line run the other way.</summary>
    public static int OppositeLine(int line) => line < 6 ? (line + 3) % 6 : line == East ? West : East;

    /// <summary>
    /// Where a wall section from the centre of (q, r) along <paramref name="line"/> ends: the neighbour's centre, or for due
    /// east and west (Miller, 0.3.1) halfway to the hex two columns over, the middle of the edge the two hexes of the
    /// column in between share. An east-west section is half as long as it was in 0.3.0, about as long as the others.
    /// </summary>
    public static (float X, float Y) LineEnd(int q, int r, int line)
    {
        var (ax, ay) = Center(q, r);
        var (bx, by) = Center(q + Lines[line].Dq, r + Lines[line].Dr);
        return line >= East ? ((ax + bx) / 2, (ay + by) / 2) : (bx, by);
    }

    /// <summary>
    /// The i-th section of a straight wall run from (q, r) along a line: its home hex and its line from there. Along the
    /// six hex directions each step is a hex; due east or west (0.3.1) it takes two half sections to reach the hex two
    /// columns over: out from a centre to the edge between, then in from there to the next centre, which owns that one.
    /// </summary>
    public static (int Q, int R, int Line) RunSection(int q, int r, int line, int i)
    {
        var (dq, dr) = Lines[line];
        if (line < East) return (q + dq * i, r + dr * i, line);
        int hop = (i + 1) / 2;
        return (q + dq * hop, r + dr * hop, i % 2 == 0 ? line : OppositeLine(line));
    }

    /// <summary>The hex a run of this many sections ends nearest: for east and west, a half section past it ends between hexes.</summary>
    public static (int Q, int R) RunEndHex(int q, int r, int line, int length)
    {
        var (dq, dr) = Lines[line];
        int hops = line < East ? length : length / 2;
        return (q + dq * hops, r + dr * hops);
    }

    /// <summary>For an east or west line from (q, r): the two hexes of the column in between, north one first. They share the edge the line runs along.</summary>
    public static ((int Q, int R) North, (int Q, int R) South) Between(int q, int r, int line) =>
        line == East ? ((q + 1, r - 1), (q + 1, r)) : ((q - 1, r), (q - 1, r + 1));

    public static (float X, float Y) Center(int q, int r) => (ColStep * q, Width * (r + q * 0.5f));

    /// <summary>The hex containing a world pixel.</summary>
    public static (int Q, int R) FromPixel(float x, float y)
    {
        float qf = (2f / 3f * x) / Radius;
        float rf = (y * 0.57735027f - x / 3f) / Radius;   // sqrt(3)/3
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

    /// <summary>
    /// Is b in a straight line from a along one of the grid's three axes? If so,
    /// which neighbour direction (index into Neighbors) leads there, and how many steps.
    /// </summary>
    public static bool TryLine(int aq, int ar, int bq, int br, out int dir, out int length)
    {
        int dq = bq - aq, dr = br - ar;
        dir = -1;
        // Due east or west, along the fourth axis (0.3): two columns a step.
        if (dq != 0 && dq % 2 == 0 && dr == -dq / 2) { dir = dq > 0 ? East : West; length = Math.Abs(dq) / 2; return true; }
        length = Distance(aq, ar, bq, br);
        if (length == 0 || !(dq == 0 || dr == 0 || dq == -dr)) return false;
        var step = (Math.Sign(dq), Math.Sign(dr));
        dir = Array.IndexOf(Neighbors, step);
        return dir >= 0;
    }

    /// <summary>Steps between two hexes.</summary>
    public static int Distance(int q1, int r1, int q2, int r2)
    {
        int dq = q1 - q2, dr = r1 - r2;
        return (Math.Abs(dq) + Math.Abs(dq + dr) + Math.Abs(dr)) / 2;
    }
}
