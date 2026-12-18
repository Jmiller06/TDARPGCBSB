using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Stepping stones (Miller, 0.3.3): every island has another in sight of its coast, so there is always somewhere
/// to explore toward. Each patch of sky is linked to the patches next to it: from its island a chain of little
/// islands runs out to a meeting point on the border they share, and the patch on the other side runs its own
/// chain to the same point, so the two meet with only a short gap of sky between. Each patch puts its stones only
/// in its own sky, so a tile still only asks its own patch what is there.
/// </summary>
public sealed partial class IslandWorld
{
    /// <summary>Most open sky between two islands on a chain, in units: well inside half a screen (about 14).</summary>
    public const float StoneGap = 9f;

    /// <summary>Least open sky between any two islands, in units.</summary>
    const float LeastGap = 2f;

    /// <summary>A chain is done once its land comes this near the meeting point on the border.</summary>
    const float MeetWithin = 5f;

    /// <summary>The starting area is guarded: nothing new within this many hexes (q and r each) of the spawn point, so it grows as it always did.</summary>
    const int StartKept = 44;

    readonly Dictionary<SkyPatch, Island[]> _layouts = new();

    /// <summary>Every island in a patch of sky: its main island first (the starting island and its neighbours for the start), then the stepping stones.</summary>
    internal Island[] Layout(SkyPatch p)
    {
        if (_layouts.TryGetValue(p, out var known)) return known;
        if (_layouts.Count > 20_000) _layouts.Clear();
        var islands = new List<Island>();
        if (p.Start) { islands.Add(StartIsland); islands.AddRange(StartNeighbours); }
        else islands.Add(MainIsland(p));
        int mains = islands.Count;
        foreach (var (aimU, aimV) in Links(p))
        {
            // From whichever of the patch's own islands lies nearest the meeting point.
            var from = islands[0];
            float best = float.MaxValue;
            for (int i = 0; i < mains; i++)
            {
                float d = MathF.Sqrt(Sq(islands[i].CenterX - aimU) + Sq(islands[i].CenterY - aimV)) - islands[i].Radius * 0.85f;
                if (d < best) { best = d; from = islands[i]; }
            }
            // A wandering chain first; if it can't reach the border (no room on its curve), a straight one instead.
            int before = islands.Count;
            if (!Chain(p, islands, from, aimU, aimV, curved: true))
            {
                islands.RemoveRange(before, islands.Count - before);
                Chain(p, islands, from, aimU, aimV, curved: false);
            }
        }
        var result = islands.ToArray();
        _layouts[p] = result;
        return result;
    }

    /// <summary>Every island in the patch of sky a cell belongs to, main island(s) first, then its stepping stones.</summary>
    public IReadOnlyList<Island> IslandsAround(int cellX, int cellY) => Layout(OwnerOf(cellX, cellY));

    /// <summary>The island whose land covers a point given in island-layout units, if any.</summary>
    public Island? IslandAt(float u, float v) => IslandAtUnits(u, v);

    static float Sq(float x) => x * x;

    /// <summary>
    /// The meeting points on a patch's border, one for each link to a patch next to it. Two single cells are linked
    /// across every edge they share; along a bigger patch's side there is a link in the middle of every three cells
    /// (big patches line up on a grid of three, so every patch along it gets one). Both sides work this out alike.
    /// </summary>
    IEnumerable<(float U, float V)> Links(SkyPatch p)
    {
        int x0 = p.Bx, y0 = p.By, n = p.Span;
        for (int k = 0; k < n; k++)
        {
            // West, east, north and south sides: the cell outside, the edge between (named by the cell on its
            // east or south side, and whether it runs north-south), and where along it the cell is.
            foreach (var (ox, oy, ex, ey, upright, along) in new[]
            {
                (x0 - 1, y0 + k, x0, y0 + k, true, y0 + k),
                (x0 + n, y0 + k, x0 + n, y0 + k, true, y0 + k),
                (x0 + k, y0 - 1, x0 + k, y0, false, x0 + k),
                (x0 + k, y0 + n, x0 + k, y0 + n, false, x0 + k),
            })
            {
                var other = OwnerOf(ox, oy);
                if (other == p || !Linked(p, other, ex, ey, upright, along)) continue;
                // Somewhere along the middle half of the edge, the same from both sides.
                float at = 0.25f + 0.5f * Hash.Unit(Seed, ex, ey, salt: upright ? 710 : 711);
                yield return upright ? (ex * (float)CellSize, (ey + at) * CellSize) : ((ex + at) * CellSize, ey * (float)CellSize);
            }
        }
    }

    /// <summary>
    /// Is there a link across this edge? Single cells: always east to west; north to south in every third column
    /// and now and then elsewhere, so the stones don't lie in a grid. Along anything bigger, in the middle of every
    /// three cells (big patches line up on a grid of three). Every patch ends up joined to the rest.
    /// </summary>
    bool Linked(SkyPatch a, SkyPatch b, int ex, int ey, bool upright, int along) =>
        BaseLinked(a, b, ex, ey, upright, along) || a.Plain && Unlinked(a.Bx, a.By) || b.Plain && Unlinked(b.Bx, b.By);

    bool BaseLinked(SkyPatch a, SkyPatch b, int ex, int ey, bool upright, int along)
    {
        if (!a.Plain || !b.Plain) return FloorMod(along, 3) == 1;
        // Single cells come in groups of three by three. Inside a group they are joined by a random tree (and now and
        // then one link more); groups are joined in the middle of each side.
        int ax = a.Bx, ay = a.By, bx2 = b.Bx, by2 = b.By;
        if (FloorDiv(ax, 3) != FloorDiv(bx2, 3) || FloorDiv(ay, 3) != FloorDiv(by2, 3)) return FloorMod(along, 3) == 1;
        return GroupTree(FloorDiv(ax, 3), FloorDiv(ay, 3)).Contains((ex, ey, upright)) || Hash.Unit(Seed, ex, ey, salt: upright ? 712 : 713) < 0.12f;
    }

    readonly Dictionary<(int, int), HashSet<(int, int, bool)>> _groupTrees = new();

    /// <summary>The links of a random tree joining the single cells of a three-by-three group (by the seed).</summary>
    HashSet<(int X, int Y, bool Upright)> GroupTree(int gx, int gy)
    {
        if (_groupTrees.TryGetValue((gx, gy), out var known)) return known;
        if (_groupTrees.Count > 20_000) _groupTrees.Clear();
        var edges = new List<(uint Order, int X, int Y, bool Upright, int A, int B)>();
        for (int j = 0; j < 3; j++)
            for (int i = 0; i < 3; i++)
            {
                int x = gx * 3 + i, y = gy * 3 + j;
                if (!OwnerOf(x, y).Plain) continue;
                if (i < 2 && OwnerOf(x + 1, y).Plain) edges.Add((Hash.Mix(Seed, x + 1, y, 714), x + 1, y, true, j * 3 + i, j * 3 + i + 1));
                if (j < 2 && OwnerOf(x, y + 1).Plain) edges.Add((Hash.Mix(Seed, x, y + 1, 715), x, y + 1, false, j * 3 + i, (j + 1) * 3 + i));
            }
        edges.Sort((m, n) => m.Order.CompareTo(n.Order));
        var root = new int[9];
        for (int k = 0; k < 9; k++) root[k] = k;
        int Find(int k) { while (root[k] != k) k = root[k] = root[root[k]]; return k; }
        var tree = new HashSet<(int, int, bool)>();
        foreach (var e in edges)
        {
            int ra = Find(e.A), rb = Find(e.B);
            if (ra == rb) continue;
            root[ra] = rb;
            tree.Add((e.X, e.Y, e.Upright));
        }
        _groupTrees[(gx, gy)] = tree;
        return tree;
    }

    bool BesidePlain(int x, int y) => OwnerOf(x - 1, y).Plain || OwnerOf(x + 1, y).Plain;

    /// <summary>A single cell the usual rules leave with no link at all (hemmed in by big patches): it is linked every way.</summary>
    bool Unlinked(int x, int y)
    {
        var me = OwnerOf(x, y);
        return !BaseLinked(me, OwnerOf(x - 1, y), x, y, true, y) && !BaseLinked(me, OwnerOf(x + 1, y), x + 1, y, true, y)
            && !BaseLinked(me, OwnerOf(x, y - 1), x, y, false, x) && !BaseLinked(me, OwnerOf(x, y + 1), x, y + 1, false, x);
    }

    static int FloorMod(int a, int b) => ((a % b) + b) % b;

    /// <summary>
    /// Lays stones from an island out toward a meeting point on the patch's border, each in sight of the last. The
    /// chain bows out to one side and back (the seed says which way and how far), so chains wander rather than run
    /// as straight lines.
    /// </summary>
    bool Chain(SkyPatch p, List<Island> islands, Island from, float aimU, float aimV, bool curved)
    {
        float bx = aimU - from.CenterX, by = aimV - from.CenterY, len = MathF.Sqrt(bx * bx + by * by);
        if (len < 0.01f) return true;
        bx /= len; by /= len;
        uint bend = Hash.Mix(Seed, (int)(aimU * 4), (int)(aimV * 4), 720);
        float bow = curved ? ((bend & 0xFFFF) / 65535f * 2f - 1f) * MathF.Min(len * 0.3f, 22f) : 0f;
        float wiggle = (bend >> 16) / 65535f * MathF.PI * 2f;
        (float U, float V) Along(float s)
        {
            float t = s / len, off = bow * MathF.Sin(MathF.PI * t) + (curved ? 2.5f : 0f) * MathF.Sin(t * 9f + wiggle) * MathF.Sin(MathF.PI * t);
            return (from.CenterX + bx * s - by * off, from.CenterY + by * s + bx * off);
        }
        var prev = from;
        float sAt = 0f;
        for (int made = 0; made < 40; made++)
        {
            // Done once land (this chain's or any other) comes near enough the meeting point.
            if (SkyBefore(islands, prev.CenterX, prev.CenterY, aimU, aimV) <= MeetWithin) return true;
            uint h = Hash.Mix(Seed, (int)(aimU * 4) + made * 131, (int)(aimV * 4), 700 + islands.Count);
            float r = Lerp(3f, 6f, (h & 0xFFFF) / 65535f);
            float want = Lerp(4f, StoneGap - 2f, (h >> 16) / 65535f);   // the sky it would leave before it
            Island? chosen = null;
            float chosenS = 0f;
            foreach (float rr in new[] { r, MathF.Max(2.5f, r * 0.6f), 1.8f, 1.4f })
            {
                // Further and further along the curve until it leaves at least the sky wanted, and while it leaves no more than a chain may.
                for (float s = sAt + 1f; s <= len && chosen == null; s += 0.75f)
                {
                    var (cu, cv) = Along(s);
                    var stone = new Island(p.Bx, p.By + 1000 * (islands.Count + 1), cu, cv, rr, from.Biome);
                    float gap = Between(prev, stone);
                    if (gap < MathF.Min(want, LeastGap + 0.5f) || gap < LeastGap) continue;
                    if (gap > StoneGap) break;
                    if (gap >= MathF.Min(want, StoneGap) - 1.5f && Fits(p, islands, stone)) { chosen = stone; chosenS = s; }
                    else if (Fits(p, islands, stone) && s + 0.75f > len) { chosen = stone; chosenS = s; }
                }
                if (chosen != null) break;
                // Nothing at the sky wanted: take the first spot that fits at all.
                for (float s = sAt + 1f; s <= len && chosen == null; s += 0.75f)
                {
                    var (cu, cv) = Along(s);
                    var stone = new Island(p.Bx, p.By + 1000 * (islands.Count + 1), cu, cv, rr, from.Biome);
                    float gap = Between(prev, stone);
                    if (gap > StoneGap) break;
                    if (gap >= LeastGap && Fits(p, islands, stone)) { chosen = stone; chosenS = s; }
                }
                if (chosen != null) break;
            }
            if (chosen is not { } next) return false;
            islands.Add(next);
            prev = next;
            sAt = chosenS;
        }
        return false;
    }

    /// <summary>Open sky between two islands along the line joining their middles (negative if they touch there).</summary>
    float Between(Island a, Island b)
    {
        float dx = b.CenterX - a.CenterX, dy = b.CenterY - a.CenterY, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 0.01f) return -1f;
        dx /= d; dy /= d;
        float lastA = 0f, firstB = d;
        for (float t = 0f; t <= d; t += 0.25f)
        {
            float u = a.CenterX + dx * t, v = a.CenterY + dy * t;
            if (CoastMargin(a, u, v) > 0f) lastA = t;
        }
        for (float t = d; t >= 0f; t -= 0.25f)
        {
            float u = a.CenterX + dx * t, v = a.CenterY + dy * t;
            if (CoastMargin(b, u, v) > 0f) firstB = t; else if (t < d - b.Radius * MaxReach) break;
        }
        return firstB - lastA;
    }

    /// <summary>Open sky between the last land on the line from (u0, v0) to (u1, v1) and its end.</summary>
    float SkyBefore(List<Island> islands, float u0, float v0, float u1, float v1)
    {
        float dx = u1 - u0, dy = v1 - v0, d = MathF.Sqrt(dx * dx + dy * dy);
        if (d < 0.01f) return 0f;
        for (float t = d; t >= 0f; t -= 0.25f)
            if (LandOf(islands, u0 + dx / d * t, v0 + dy / d * t)) return d - t;
        return d;
    }

    /// <summary>Is the point on land of any of these islands?</summary>
    bool LandOf(List<Island> islands, float u, float v)
    {
        foreach (var i in islands)
        {
            float reach = i.Radius * MaxReach;
            if (MathF.Abs(u - i.CenterX) <= reach && MathF.Abs(v - i.CenterY) <= reach && CoastMargin(i, u, v) > 0f) return true;
        }
        return false;
    }

    /// <summary>A stone may go here: inside its patch with sky round it, clear of the others, and (in the starting block) away from the starting area.</summary>
    bool Fits(SkyPatch p, List<Island> islands, Island stone)
    {
        float reach = stone.Radius * MaxReach;
        // Half the usual margin: a stone on each side of a border still leaves the least gap between them.
        const float m = LeastGap / 2f;
        float lo = p.Bx * (float)CellSize + m, hiU = (p.Bx + p.Span) * (float)CellSize - m;
        float loV = p.By * (float)CellSize + m, hiV = (p.By + p.Span) * (float)CellSize - m;
        if (stone.CenterX - reach < lo || stone.CenterX + reach > hiU || stone.CenterY - reach < loV || stone.CenterY + reach > hiV) return false;
        if (p.Start)
        {
            // None of it may reach the guarded area round the spawn hex (CompatTests look at the axial square ±40).
            var (spq, spr) = SpawnTile;
            for (int a = -1; a < 16; a++)
            {
                float au = stone.CenterX + (a < 0 ? 0f : MathF.Cos(a * MathF.PI / 8f) * reach), av = stone.CenterY + (a < 0 ? 0f : MathF.Sin(a * MathF.PI / 8f) * reach);
                var (nq, nr) = Hex.FromPixel(au * UnitSize, av * UnitSize);
                if (Math.Abs(nq - spq) <= StartKept && Math.Abs(nr - spr) <= StartKept) return false;
            }
        }
        foreach (var other in islands)
        {
            float d = MathF.Sqrt(Sq(other.CenterX - stone.CenterX) + Sq(other.CenterY - stone.CenterY));
            if (d > reach + other.Radius * MaxReach + LeastGap) continue;
            if (TooClose(stone, other, LeastGap)) return false;
        }
        return true;
    }
}
