using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// What an eye can see of the ground around it (0.4, Miller: "any part of any block that you can
/// draw a line to from their eyes without an obstructing block"). Worked out face by face: a face
/// of a cell of ground is seen when the eye is on the outer side of it and a straight line from the
/// eye reaches some point of it through open cells alone. Logs, beams and walls do not block it.
/// The underground view draws by this and nothing else, so what stands between the player and the
/// camera (the near walls, the roof) is left out without any rule of its own: the sides of it that
/// face the camera are never sides the player can see.
/// </summary>
public sealed class SightMap
{
    /// <summary>Side numbers for a face: 0 to 5 as Hex.Neighbors, then the top and the bottom.</summary>
    public const int Top = 6, Bottom = 7;

    readonly HashSet<(int, int, int)> _open = new();
    readonly HashSet<(int, int, int)> _cells = new();
    readonly HashSet<(int, int, int, int)> _faces = new();
    readonly Queue<(int, int, int)> _queue = new();
    readonly HashSet<(int, int, int)> _tried = new();
    readonly Dictionary<(int, int), (int Lo, int Hi, bool Edited)> _cols = new();

    /// <summary>Open cells some part of which the eye can see.</summary>
    public IReadOnlySet<(int Q, int R, int Level)> Open => _open;
    /// <summary>Cells of ground with at least one face the eye can see.</summary>
    public IReadOnlySet<(int Q, int R, int Level)> Cells => _cells;
    public int FaceCount => _faces.Count;

    /// <summary>Is this face of this cell of ground in sight?</summary>
    public bool Sees(int q, int r, int level, int side) => _faces.Contains((q, r, level, side));

    /// <summary>A number that changes when what is seen does.</summary>
    public long Sum { get; private set; }

    public void Clear() { _open.Clear(); _cells.Clear(); _faces.Clear(); Sum = 0; }

    const float Apothem = Hex.Width / 2f;

    /// <summary>
    /// Works out what is seen from an eye at (ex, ey) world pixels and ez levels, out to
    /// <paramref name="radius"/> hexes and <paramref name="levels"/> levels up and down.
    /// <paramref name="enter"/> may refuse open cells (the sky under the island, say).
    /// </summary>
    public void Build(IslandWorld world, float ex, float ey, float ez, int radius, int levels, Func<int, int, int, bool>? enter = null, int cap = 6000)
    {
        Clear();
        var (eq, er) = Hex.FromPixel(ex, ey);
        int el = (int)MathF.Floor(ez);
        // Each column's ground looked up once: sight is thousands of short walks through the same few columns.
        _cols.Clear();
        _tried.Clear();
        bool Ground(int q, int r, int level)
        {
            if (!_cols.TryGetValue((q, r), out var c))
            {
                var (lo, hi) = world.GroundSpan(q, r);
                _cols[(q, r)] = c = (lo, hi, world.Edits.Cells(q, r) != null);
            }
            return level >= c.Lo && level < c.Hi && (!c.Edited || world.GroundAt(q, r, level));
        }
        // As IslandWorld.ClearLine: is the straight line from the eye to a point free of ground?
        bool Free(float x, float y, float z)
        {
            float dx = x - ex, dy = y - ey, dz = z - ez;
            int steps = (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy + dz * dz * 225f) / 2f);
            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                var (q, r) = Hex.FromPixel(ex + dx * t, ey + dy * t);
                if (Ground(q, r, (int)MathF.Floor(ez + dz * t))) return false;
            }
            return true;
        }

        // The eye's own cell, or the one under it when its head is in the ground.
        if (Ground(eq, er, el)) { el--; ez = el + 0.9f; }
        if (Ground(eq, er, el)) return;
        _open.Add((eq, er, el));
        _queue.Clear();
        _queue.Enqueue((eq, er, el));

        bool InRange(int q, int r, int level) => Hex.Distance(q, r, eq, er) <= radius && Math.Abs(level - el) <= levels;

        // Walks a clear line again and takes in every open cell it passes through.
        void Through(float x, float y, float z)
        {
            float dx = x - ex, dy = y - ey, dz = z - ez;
            int steps = (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy + dz * dz * 225f) / 4f);
            for (int i = 1; i < steps; i++)
            {
                float t = i / (float)steps;
                var (q, r) = Hex.FromPixel(ex + dx * t, ey + dy * t);
                int level = (int)MathF.Floor(ez + dz * t);
                if (_open.Add((q, r, level))) _queue.Enqueue((q, r, level));
            }
        }
        bool Ray(float x, float y, float z)
        {
            if (!Free(x, y, z)) return false;
            Through(x, y, z);
            return true;
        }

        bool OpenSeen(int q, int r, int level)
        {
            var (cx, cy) = Hex.Center(q, r);
            if (Free(cx, cy, level + 0.5f)) return true;   // the usual case, and the cells on the way are found by their own
            if (Ray(cx, cy, level + 0.15f) || Ray(cx, cy, level + 0.85f)) return true;
            foreach (var (dq, dr) in Hex.Neighbors)
            {
                var (nx, ny) = Hex.Center(dq, dr);
                if (Ray(cx + nx * 0.3f, cy + ny * 0.3f, level + 0.5f)) return true;
            }
            return false;
        }

        // The face of ground cell (q, r, level) on its side toward an open cell.
        bool FaceSeen(int q, int r, int level, int side)
        {
            var (cx, cy) = Hex.Center(q, r);
            if (side == Top || side == Bottom)
            {
                float z = side == Top ? level + 1.04f : level - 0.04f;
                if (side == Top ? ez <= level + 1.02f : ez >= level - 0.02f) return false;
                if (Ray(cx, cy, z)) return true;
                foreach (var (dq, dr) in Hex.Neighbors)
                {
                    var (nx, ny) = Hex.Center(dq, dr);
                    if (Ray(cx + nx * 0.33f, cy + ny * 0.33f, z)) return true;
                }
                return false;
            }
            var (sx, sy) = Hex.Center(Hex.Neighbors[side].Dq, Hex.Neighbors[side].Dr);
            float ux = sx / Hex.Width, uy = sy / Hex.Width;   // unit normal of the side
            if ((ex - cx) * ux + (ey - cy) * uy <= Apothem + 0.3f) return false;   // the eye is behind it, or edge on
            float px = cx + ux * (Apothem + 0.6f), py = cy + uy * (Apothem + 0.6f);
            for (int a = 0; a < 3; a++)
            {
                float along = a == 0 ? 0f : a == 1 ? 4f : -4f;
                float x = px - uy * along, y = py + ux * along;
                if (Ray(x, y, level + 0.5f) || Ray(x, y, level + 0.12f) || Ray(x, y, level + 0.88f)) return true;
            }
            return false;
        }

        while (_queue.Count > 0)
        {
            var (q, r, level) = _queue.Dequeue();
            for (int d = 0; d < 8; d++)
            {
                int nq = q, nr = r, nl = level;
                if (d == Top) nl++;
                else if (d == Bottom) nl--;
                else { nq += Hex.Neighbors[d].Dq; nr += Hex.Neighbors[d].Dr; }
                if (!InRange(nq, nr, nl)) continue;
                if (Ground(nq, nr, nl))
                {
                    // Its face toward the cell we came from.
                    int side = d == Top ? Bottom : d == Bottom ? Top : (d + 3) % 6;
                    if (_faces.Contains((nq, nr, nl, side))) continue;
                    if (FaceSeen(nq, nr, nl, side)) { _faces.Add((nq, nr, nl, side)); _cells.Add((nq, nr, nl)); }
                }
                else if (_open.Count < cap && !_open.Contains((nq, nr, nl)) && _tried.Add((nq, nr, nl)) && (enter == null || enter(nq, nr, nl)) && OpenSeen(nq, nr, nl))
                {
                    if (_open.Add((nq, nr, nl))) _queue.Enqueue((nq, nr, nl));
                }
            }
        }
        long sum = _faces.Count * 31L + _open.Count;
        foreach (var f in _faces) sum += f.GetHashCode();
        foreach (var o in _open) sum += o.GetHashCode() * 3L;
        Sum = sum;
    }
}
