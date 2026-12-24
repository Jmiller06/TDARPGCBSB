using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Oak Wall Stairs (Miller, 0.2.3): a flight built into the side of a wall section. It shares the
/// section's space: steps stick out of one side of the wall and climb one level along it.
/// </summary>
/// <param name="Dir">The section's direction from its home hex, 0 to 2.</param>
/// <param name="Up">True if it climbs from the home hex toward the neighbour; false the other way.</param>
/// <param name="Left">Which side of the wall the steps stick out of: the left of someone walking from home to neighbour, or their right.</param>
/// <param name="Wood">What they are made of (0.4.4): bits 4 and 5 of the edit's Data.</param>
public readonly record struct WallStair(int Q, int R, byte Dir, int Level, bool Up, bool Left, Wood Wood = Wood.Oak)
{
    /// <summary>How far the steps stick out from the wall's line, in world pixels.</summary>
    public const float Width = 9f;

    /// <summary>Up and Left packed in two bits, as they travel in an edit after the direction.</summary>
    public byte Flags => (byte)((Up ? 1 : 0) | (Left ? 2 : 0));

    /// <summary>
    /// The height of its treads above Level under a point (0 at the foot to 1 at the head), or null
    /// where the point is not over the flight.
    /// </summary>
    public float? RiseAt(float px, float py)
    {
        var (ax, ay) = Hex.Center(Q, R);
        var (bx, by) = Hex.Center(Q + Hex.Neighbors[Dir].Dq, R + Hex.Neighbors[Dir].Dr);
        float ux = bx - ax, uy = by - ay, len = MathF.Sqrt(ux * ux + uy * uy);
        ux /= len; uy /= len;
        float t = ((px - ax) * ux + (py - ay) * uy) / len;
        if (t < 0f || t > 1f) return null;
        // The left of (ux, uy) with y running down the map is (uy, -ux).
        float d = (px - ax) * uy - (py - ay) * ux;
        if (!Left) d = -d;
        if (d < -IslandWorld.WallHalfWidth || d > Width) return null;
        return Up ? t : 1f - t;
    }
}

public sealed partial class WorldEdits
{
    readonly Dictionary<(int, int), List<WallStair>> _wallStairs = new();

    /// <summary>Wall stairs on sections whose home end is this hex.</summary>
    public IReadOnlyList<WallStair> WallStairsFrom(int q, int r) =>
        _wallStairs.TryGetValue((q, r), out var l) ? l : Array.Empty<WallStair>();

    public int WallStairCount { get; private set; }

    /// <summary>Every flight of wall stairs.</summary>
    public IEnumerable<WallStair> WallStairs
    {
        get { foreach (var l in _wallStairs.Values) foreach (var s in l) yield return s; }
    }

    /// <summary>The wall stairs on the section from home hex (q, r) toward dir (0 to 2) at this level, if any.</summary>
    public WallStair? WallStairAt(int q, int r, int dir, int level)
    {
        foreach (var s in WallStairsFrom(q, r)) if (s.Dir == dir && s.Level == level) return s;
        return null;
    }

    bool ApplyWallStairs(EditOp op)
    {
        byte dir = (byte)(op.Data & 3);
        if (dir > 2) return false;
        var key = (op.Q, op.R);
        if (op.Kind == EditKind.RemoveWallStairs)
        {
            if (!_wallStairs.TryGetValue(key, out var had) || had.RemoveAll(s => s.Dir == dir && s.Level == op.Level) == 0) return false;
            if (had.Count == 0) _wallStairs.Remove(key);
            WallStairCount--;
            return true;
        }
        if (WallStairAt(op.Q, op.R, dir, op.Level) != null) return false;
        if (!_wallStairs.TryGetValue(key, out var l)) _wallStairs[key] = l = new();
        l.Add(new WallStair(op.Q, op.R, dir, op.Level, (op.Data & 4) != 0, (op.Data & 8) != 0, (Wood)Math.Min((op.Data >> 4) & 3, 2)));
        WallStairCount++;
        return true;
    }

    void WallStairOps(List<EditOp> ops)
    {
        foreach (var s in WallStairs) ops.Add(new EditOp(EditKind.PlaceWallStairs, s.Q, s.R, Data: (byte)(s.Dir | s.Flags << 2 | (int)s.Wood << 4), Level: s.Level));
    }
}
