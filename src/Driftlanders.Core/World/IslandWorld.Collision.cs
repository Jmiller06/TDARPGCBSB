using System;

namespace Driftlanders.Core.World;

/// <summary>What a body can stand on, bump into and see past: floors, blocks, walls and lines of sight.</summary>
public sealed partial class IslandWorld
{
    /// <summary>World pixels that count as one level of height when measuring a line through the air.</summary>
    const float LevelSpan = 15f;

    /// <summary>
    /// Is the straight line between two points (world pixels, heights in levels)
    /// free of ground? Logs and beams are thin posts and don't count.
    /// </summary>
    public bool ClearLine(float x0, float y0, float z0, float x1, float y1, float z1)
    {
        float dx = x1 - x0, dy = y1 - y0, dz = (z1 - z0) * LevelSpan;
        int steps = (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy + dz * dz) / 2f);
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            var (q, r) = Hex.FromPixel(x0 + dx * t, y0 + dy * t);
            if (GroundAt(q, r, (int)MathF.Floor(z0 + (z1 - z0) * t))) return false;
        }
        return true;
    }

    /// <summary>
    /// Can an eye at this point see the cell: is there a clear line to just
    /// outside any of its eight faces (six sides, top, bottom) that is open?
    /// </summary>
    public bool CanSeeCell(float ex, float ey, float ez, int q, int r, int level)
    {
        var (cx, cy) = Hex.Center(q, r);
        if (!GroundAt(q, r, level + 1) && ClearLine(ex, ey, ez, cx, cy, level + 1.1f)) return true;
        if (!GroundAt(q, r, level - 1) && ClearLine(ex, ey, ez, cx, cy, level - 0.1f)) return true;
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            if (GroundAt(q + dq, r + dr, level)) continue;
            var (nx, ny) = Hex.Center(dq, dr);
            const float Out = 0.5f + 1.5f / Hex.Width;   // just past the shared side
            if (ClearLine(ex, ey, ez, cx + nx * Out, cy + ny * Out, level + 0.5f)) return true;
        }
        return false;
    }

    /// <summary>The top of the highest cell of ground in a column that is no higher than <paramref name="limit"/>, or NoGround.</summary>
    int GroundFloor(int q, int r, float limit)
    {
        var g = Gen(q, r);
        if (Edits.Cells(q, r) == null)
        {
            if (!g.Ground) return NoGround;
            if (g.Height <= limit) return g.Height;
            int inside = (int)MathF.Floor(limit);
            return inside > g.Bottom ? inside : NoGround;
        }
        var (lo, hi) = GroundSpan(q, r);
        for (int h = Math.Min((int)MathF.Floor(limit), hi); h > lo; h--)
            if (GroundAt(q, r, h - 1)) return h;
        return NoGround;
    }

    /// <summary>Is there ground in a column anywhere between two heights?</summary>
    bool GroundBetween(int q, int r, float from, float to)
    {
        var g = Gen(q, r);
        if (Edits.Cells(q, r) == null) return g.Ground && g.Height > from && g.Bottom < to - 0.001f;
        var (lo, hi) = GroundSpan(q, r);
        for (int level = Math.Max(lo, (int)MathF.Floor(from)); level < hi && level < to - 0.001f; level++)
            if (level + 1 > from && GroundAt(q, r, level)) return true;
        return false;
    }

    /// <summary>
    /// A placed block's footprint: a post half a hex wide, about a tree
    /// trunk's girth, at its hex's centre (world px). You can walk between two.
    /// </summary>
    public const float BlockRadius = 5f;

    /// <summary>How far a solid block's post reaches: a log or beam BlockRadius, an Oak Post less.</summary>
    public static float RadiusOf(BlockKind kind) => BlockCatalog.Find(kind)?.Radius ?? BlockRadius;

    /// <summary>
    /// How far from a block's centre you can stand on its top: half a hex, so
    /// posts next to each other join up into something you can walk along.
    /// </summary>
    public const float BlockTopReach = Hex.Width / 2f;

    /// <summary>
    /// The surface someone at (px, py) and height z would stand on: the
    /// ground of that hex, or the top of a block whose post they're over,
    /// whichever is highest but no more than <paramref name="stepUp"/> above z.
    /// NoGround if there's only sky below.
    /// </summary>
    /// <summary>
    /// How far up a flight of stairs a point is, 0 at its foot to 1 at its head: the stairs climb toward
    /// neighbour <paramref name="dir"/>, and (dx, dy) is the point's offset from the hex's centre in world pixels.
    /// </summary>
    public static float StairRise(float dx, float dy, int dir)
    {
        var (nx, ny) = Hex.Center(Hex.Neighbors[dir].Dq, Hex.Neighbors[dir].Dr);
        return Math.Clamp(0.5f + (dx * nx + dy * ny) / (nx * nx + ny * ny), 0f, 1f);
    }

    /// <summary>
    /// The height of the stairs under a point: the highest flight in that hex whose tread there is no more
    /// than <paramref name="stepUp"/> above z. Null where there is none.
    /// </summary>
    public float? StairsBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        var blocks = Edits.BlocksIn(q, r);
        if (blocks.Count == 0) return null;
        float? best = null;
        var (cx, cy) = Hex.Center(q, r);
        foreach (var (level, kind) in blocks)
        {
            if (!kind.IsStairs()) continue;
            float h = level + StairRise(px - cx, py - cy, kind.StairDir());
            if (h <= z + stepUp + 0.001f && (best == null || h > best)) best = h;
        }
        return best;
    }

    /// <summary>The tread of wall stairs under a point, like <see cref="StairsBelowAtPixel"/>.</summary>
    public float? WallStairsBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        if (Edits.WallStairCount == 0) return null;
        float? best = null;
        var (q, r) = Hex.FromPixel(px, py);
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            foreach (var st in Edits.WallStairsFrom(hq, hr))
            {
                if (st.RiseAt(px, py) is not { } rise) continue;
                float h = st.Level + rise;
                if (h <= z + stepUp + 0.001f && (best == null || h > best)) best = h;
            }
        }
        return best;
    }

    public int FloorBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        int best = GroundFloor(q, r, z + stepUp + 0.001f);
        // A platform is a floor across its whole hex, at the bottom of its cell.
        foreach (var (level, kind) in Edits.BlocksIn(q, r))
            if (kind.IsPlatform() && level <= z + stepUp + 0.001f && level > best) best = level;
        // Oak Floor boards hold you too, piece by piece: they can run out over nothing (Miller, 0.2.3).
        var boarded = Edits.BoardLevels(q, r);
        if (boarded.Count > 0)
        {
            var (cx, cy) = Hex.Center(q, r);
            int bit = 1 << WorldEdits.PieceAt(px - cx, py - cy);
            foreach (int level in boarded)
                if (level <= z + stepUp + 0.001f && level > best && (Edits.BoardsAt(q, r, level) & bit) != 0) best = level;
        }
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0 || DistToCenter(px, py, bq, br) > BlockTopReach) continue;
            // Only a top with nothing standing on it is a floor: the middle of a stack isn't a step.
            foreach (var (level, kind) in blocks)
                if (kind.IsSolid() && level + 1 <= z + stepUp + 0.001f && level + 1 > best && !IsSolid(bq, br, level + 1)) best = level + 1;
        }
        return best;
    }

    /// <summary>
    /// Would a round body at (px, py), standing at height z and
    /// <paramref name="height"/> levels tall, overlap anything solid? Ground
    /// counts by hex; blocks by their post. Anything lower than z + stepUp is
    /// something to step onto, not a wall.
    /// </summary>
    public bool BodyBlockedAtPixel(float px, float py, float z, float radius, float height, float stepUp)
    {
        var (q, r) = Hex.FromPixel(px, py);
        if (GroundBetween(q, r, z + stepUp, z + height)) return true;
        // A platform anywhere between a step above the feet and the top of the head is in the way.
        foreach (var (level, kind) in Edits.BlocksIn(q, r))
            if (kind.IsPlatform() && level > z + stepUp + 0.001f && level < z + height - 0.001f) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0) continue;
            float dist = DistToCenter(px, py, bq, br);
            if (dist >= BlockRadius + radius) continue;
            foreach (var (level, kind) in blocks)
                if (kind.IsSolid() && level + 1 > z + stepUp && level < z + height - 0.001f && dist < RadiusOf(kind) + radius) return true;
        }
        return false;
    }

    /// <summary>Is there something solid at this level right over a round body at (px, py)? For head bumps.</summary>
    public bool SolidOverAtPixel(float px, float py, int level, float radius)
    {
        var (q, r) = Hex.FromPixel(px, py);
        if (GroundAt(q, r, level) || Edits.FloorAt(q, r, level)) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var block = Edits.BlockAt(bq, br, level);
            if (block.IsSolid() && DistToCenter(px, py, bq, br) < RadiusOf(block) + radius) return true;
        }
        return false;
    }

    /// <summary>Half a wall's thickness, in world pixels.</summary>
    public const float WallHalfWidth = 1.5f;

    /// <summary>
    /// How close a point is to the nearest wall section standing anywhere
    /// between height z and z + height (levels). float.MaxValue if none is near.
    /// </summary>
    public float WallDistance(float px, float py, float z, float height) => WallDistance(px, py, z, height, out _, out _);

    /// <summary>The same, and which way the nearest section runs (a unit vector along it).</summary>
    public float WallDistance(float px, float py, float z, float height, out float alongX, out float alongY)
    {
        alongX = alongY = 0f;
        float best = float.MaxValue;
        // Doors stand like walls: shut, along their section; open, out from the hinge.
        foreach (var door in Edits.Doors)
        {
            if (door.Level + door.Tall <= z + 0.01f || door.Level >= z + height - 0.001f) continue;
            foreach (var (ax, ay, bx, by) in door.LeavesNow)
            {
                if (MathF.Abs(px - ax) > 30 || MathF.Abs(py - ay) > 30) continue;
                float dx = bx - ax, dy = by - ay;
                float t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
                float ex = px - (ax + dx * t), ey = py - (ay + dy * t);
                float dist = MathF.Sqrt(ex * ex + ey * ey);
                if (dist >= best) continue;
                best = dist;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                alongX = dx / len; alongY = dy / len;
            }
        }
        if (Edits.WallCount == 0) return best;
        var (q, r) = Hex.FromPixel(px, py);
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var walls = Edits.WallsFrom(hq, hr);
            if (walls.Count == 0) continue;
            var (ax, ay) = Hex.Center(hq, hr);
            foreach (var (dir, level) in walls)
            {
                if (level + 1 <= z + 0.01f || level >= z + height - 0.001f) continue;
                var (bx, by) = Hex.Center(hq + Hex.Neighbors[dir].Dq, hr + Hex.Neighbors[dir].Dr);
                float dx = bx - ax, dy = by - ay;
                float t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
                float ex = px - (ax + dx * t), ey = py - (ay + dy * t);
                float dist = MathF.Sqrt(ex * ex + ey * ey);
                if (dist >= best) continue;
                best = dist;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                alongX = dx / len; alongY = dy / len;
            }
        }
        return best;
    }

    /// <summary>How far to either side of a wall's line its top holds your feet, in world pixels.</summary>
    public const float WallTopReach = WallHalfWidth + 2f;

    /// <summary>
    /// The top of a wall, fence or window frame under a point, as a floor: the highest one whose top is no
    /// more than <paramref name="stepUp"/> above z. NoGround if there is none. (Miller, 0.2.3: you can stand on them.)
    /// </summary>
    public int WallTopBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        int best = NoGround;
        if (Edits.WallCount == 0) return best;
        var (q, r) = Hex.FromPixel(px, py);
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var walls = Edits.WallsFrom(hq, hr);
            if (walls.Count == 0) continue;
            var (ax, ay) = Hex.Center(hq, hr);
            foreach (var (dir, level) in walls)
            {
                if (level + 1 > z + stepUp + 0.001f || (best != NoGround && level + 1 <= best)) continue;
                var (bx, by) = Hex.Center(hq + Hex.Neighbors[dir].Dq, hr + Hex.Neighbors[dir].Dr);
                float dx = bx - ax, dy = by - ay;
                float t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
                float ex = px - (ax + dx * t), ey = py - (ay + dy * t);
                if (ex * ex + ey * ey <= WallTopReach * WallTopReach) best = level + 1;
            }
        }
        return best;
    }

    /// <summary>
    /// Does a wall stop a body moving from one point to another at height z? It
    /// does if the move ends touching a wall and closer to it than it began, so
    /// you can always back away from one (or out of one built through you).
    /// Walls are too thin to step up onto: go round, or jump over.
    /// </summary>
    public bool WallBlocksMove(float fromX, float fromY, float toX, float toY, float z, float radius, float height)
    {
        float to = WallDistance(toX, toY, z, height);
        if (to >= WallHalfWidth + radius) return false;
        return to < WallDistance(fromX, fromY, z, height) - 0.001f;
    }

    public static float DistToCenter(float px, float py, int q, int r)
    {
        var (cx, cy) = Hex.Center(q, r);
        float dx = px - cx, dy = py - cy;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
