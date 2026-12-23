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
        if (IsWhole(q, r))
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
        if (IsWhole(q, r)) return g.Ground && g.Height > from && g.Bottom < to - 0.001f;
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

    /// <summary>How far a solid block's post reaches: a log or beam BlockRadius, an Wooden Post less.</summary>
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
    public static float StairRise(float dx, float dy, int dir) =>
        Math.Clamp(0.5f + StairSpot(dx, dy, dir).Along / (2 * StairHalfLength), 0f, 1f);

    /// <summary>
    /// Half the width of a flight of stairs, in world pixels (0.3, Miller: stairs are rectangles, not hexes). A flight
    /// runs from the side of its hex it starts at to the side opposite, and is as wide as one of those sides.
    /// </summary>
    public const float StairHalfWidth = Hex.Width / 3.4641016f;   // Width / (2 sqrt 3): half a side of the hex

    /// <summary>Half the length of a flight, foot to head, in world pixels: from the middle of its hex to a side.</summary>
    public const float StairHalfLength = Hex.Width / 2f;

    /// <summary>How high a stair rail stands over the tread beside it, in levels (0.3).</summary>
    public const float RailHeight = 0.75f;

    /// <summary>How close to a rail's line your middle may come, in world pixels: a rail stops your middle, not the edge of your body, or the flight would be too narrow to walk.</summary>
    public const float RailReach = WallHalfWidth;

    /// <summary>
    /// A point given as an offset from a hex's centre, in the frame of a flight climbing toward neighbour
    /// <paramref name="dir"/>: how far along the climb from the middle (foot at -StairHalfLength) and how far to the side.
    /// </summary>
    public static (float Along, float Across) StairSpot(float dx, float dy, int dir)
    {
        // Due east and west (0.3) climb along the grid's fourth axis, toward a corner of the hex; the flight is as long as the others.
        var (nx, ny) = Hex.Center(Hex.Lines[dir].Dq, Hex.Lines[dir].Dr);
        float len = MathF.Sqrt(nx * nx + ny * ny);
        float ux = nx / len, uy = ny / len;
        return (dx * ux + dy * uy, dy * ux - dx * uy);
    }

    /// <summary>Is a point (offset from its hex's centre) on the flight's rectangle?</summary>
    public static bool OnFlight(float dx, float dy, int dir)
    {
        var (along, across) = StairSpot(dx, dy, dir);
        return MathF.Abs(across) <= StairHalfWidth && MathF.Abs(along) <= StairHalfLength + 0.5f;
    }

    /// <summary>
    /// The nearest rail of railed stairs to a point that stands somewhere between height z and z + height, as for walls:
    /// its distance from the rail's line, made larger by what a rail lets your body overlap, and which way the rail runs.
    /// float.MaxValue if none is near.
    /// </summary>
    float RailDistance(float px, float py, float z, float height, out float alongX, out float alongY)
    {
        alongX = alongY = 0f;
        float best = float.MaxValue;
        var (q, r) = Hex.FromPixel(px, py);
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(hq, hr);
            if (blocks.Count == 0) continue;
            var (cx, cy) = Hex.Center(hq, hr);
            foreach (var (level, kind) in blocks)
            {
                if (!kind.IsRailedStairs() || level >= z + height - 0.001f) continue;
                int dir = kind.StairDir();
                var (along, across) = StairSpot(px - cx, py - cy, dir);
                float t = Math.Clamp(along, -StairHalfLength, StairHalfLength);
                float top = level + Math.Clamp(0.5f + t / (2 * StairHalfLength), 0f, 1f) + RailHeight;
                if (top <= z + 0.01f) continue;
                float side = MathF.Abs(across) - StairHalfWidth;
                float ends = MathF.Abs(along - t);   // past an end of the rail
                float dist = MathF.Sqrt(side * side + ends * ends) + (Sim.SimConfig.BodyRadius + WallHalfWidth - RailReach);
                if (dist >= best) continue;
                best = dist;
                var (nx, ny) = Hex.Center(Hex.Lines[dir].Dq, Hex.Lines[dir].Dr);
                float len = MathF.Sqrt(nx * nx + ny * ny);
                alongX = nx / len; alongY = ny / len;
            }
        }
        return best;
    }

    /// <summary>
    /// The top of a stair rail under a point, as a floor, like <see cref="WallTopBelowAtPixel"/>: the highest one
    /// no more than <paramref name="stepUp"/> above z. Null if there is none. (0.3, Miller: you can jump onto them.)
    /// </summary>
    public float? RailTopBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        float? best = null;
        var (q, r) = Hex.FromPixel(px, py);
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(hq, hr);
            if (blocks.Count == 0) continue;
            var (cx, cy) = Hex.Center(hq, hr);
            foreach (var (level, kind) in blocks)
            {
                if (!kind.IsRailedStairs()) continue;
                int dir = kind.StairDir();
                var (along, across) = StairSpot(px - cx, py - cy, dir);
                if (MathF.Abs(along) > StairHalfLength || MathF.Abs(MathF.Abs(across) - StairHalfWidth) > WallTopReach) continue;
                float top = level + StairRise(px - cx, py - cy, dir) + RailHeight;
                if (top <= z + stepUp + 0.001f && (best == null || top > best)) best = top;
            }
        }
        return best;
    }

    /// <summary>
    /// The height of the stairs under a point: the highest flight in that hex whose tread there is no more
    /// than <paramref name="stepUp"/> above z. Null where there is none.
    /// </summary>
    public float? StairsBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        float? best = null;
        // A flight climbing due east or west reaches a little out past its hex's corners, into the neighbours': look there too.
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(hq, hr);
            if (blocks.Count == 0) continue;
            var (cx, cy) = Hex.Center(hq, hr);
            foreach (var (level, kind) in blocks)
            {
                if (!kind.IsStairs()) continue;
                int dir = kind.StairDir();
                if (i >= 0 && dir < Hex.East || !OnFlight(px - cx, py - cy, dir)) continue;
                float h = level + Edits.RiseAt(hq, hr, level) + StairRise(px - cx, py - cy, dir);
                if (h <= z + stepUp + 0.001f && (best == null || h > best)) best = h;
            }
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

    /// <summary>The bottom and top of the platform kept in cell <paramref name="level"/> (0.4.1: a quarter thick).</summary>
    public static (float Bottom, float Top) PlatformSlab(int level, BlockKind kind) =>
        kind.IsLowPlatform() ? (level, level + WorldEdits.PlatformThick) : (level - WorldEdits.PlatformThick, level);

    /// <summary>
    /// The ladder someone with their feet at z at a point can hold on to (0.4.4): the side (0 to 5) it hangs against, or -1.
    /// It is the one in their hex. Against a Core Block, which is a post you can walk up to, it is also the one hanging on
    /// the side of the block they are nearest, once they are in the block's own hex.
    /// </summary>
    public int LadderAtPixel(float px, float py, float z)
    {
        var (q, r) = Hex.FromPixel(px, py);
        int level = (int)MathF.Floor(z + 0.01f);
        var here = Edits.BlockAt(q, r, level);
        if (here.IsLadder()) return here.LadderSide();
        if (!here.IsSolid()) return -1;
        var (cx, cy) = Hex.Center(q, r);
        int best = -1;
        float nearest = 0f;
        for (int side = 0; side < 6; side++)
        {
            var (dq, dr) = Hex.Neighbors[side];
            if (Edits.BlockAt(q + dq, r + dr, level).LadderSide() != (side + 3) % 6) continue;
            var (nx, ny) = Hex.Center(dq, dr);
            float toward = (px - cx) * nx + (py - cy) * ny;
            if (toward > nearest) { nearest = toward; best = (side + 3) % 6; }
        }
        return best;
    }

    /// <summary>
    /// The top of a low platform under a point (0.4.1), a quarter up from the bottom of its cell, no more than
    /// <paramref name="stepUp"/> above z; like <see cref="StairsBelowAtPixel"/>. (<see cref="FloorBelowAtPixel"/>
    /// counts it as the bottom of its cell.)
    /// </summary>
    public float? PlatformTopBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        float? best = null;
        foreach (var (level, kind) in Edits.BlocksIn(q, r))
            if (kind.IsLowPlatform() && level + WorldEdits.PlatformThick is var h && h <= z + stepUp + 0.001f && (best == null || h > best)) best = h;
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
            foreach (int level in boarded)
                if (level <= z + stepUp + 0.001f && level > best
                    && (Edits.BoardsAt(q, r, level) & 1 << WorldEdits.PieceAt(px - cx, py - cy, Edits.ShapeAt(q, r, level))) != 0) best = level;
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
        // A platform anywhere between a step above the feet and the top of the head is in the way: a quarter thick, on the
        // bottom of its cell if low, else the top quarter of the cell under the one it is kept in (0.4.1).
        foreach (var (level, kind) in Edits.BlocksIn(q, r))
            if (kind.IsPlatform() && PlatformSlab(level, kind) is var (bottom, top) && top > z + stepUp + 0.001f && bottom < z + height - 0.001f) return true;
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
        // Rails along railed stairs stand like walls too (0.3).
        float rail = RailDistance(px, py, z, height, out float railX, out float railY);
        if (rail < best) { best = rail; alongX = railX; alongY = railY; }
        if (Edits.WallCount == 0) return best;
        var (q, r) = Hex.FromPixel(px, py);
        foreach (var (hq, hr) in Edits.WallHomesNear(q, r))
        {
            var walls = Edits.WallsFrom(hq, hr);
            if (walls.Count == 0) continue;
            var (ax, ay) = Hex.Center(hq, hr);
            foreach (var (dir, level) in walls)
            {
                if (level + 1 <= z + 0.01f || level >= z + height - 0.001f) continue;
                var (bx, by) = Hex.LineEnd(hq, hr, dir);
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
        foreach (var (hq, hr) in Edits.WallHomesNear(q, r))
        {
            var walls = Edits.WallsFrom(hq, hr);
            if (walls.Count == 0) continue;
            var (ax, ay) = Hex.Center(hq, hr);
            foreach (var (dir, level) in walls)
            {
                if (level + 1 > z + stepUp + 0.001f || (best != NoGround && level + 1 <= best)) continue;
                var (bx, by) = Hex.LineEnd(hq, hr, dir);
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
