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
            Chain(p, islands, from, aimU, aimV);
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
        if (upright) return true;
        // North to south: in every third column, now and then elsewhere, and always for a cell with no single cell beside it east or west.
        return FloorMod(ex, 3) == 1 || Hash.Unit(Seed, ex, ey, salt: 712) < 0.3f || !BesidePlain(ex, ey - 1) || !BesidePlain(ex, ey);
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

    /// <summary>Lays stones from an island out toward a meeting point on the patch's border, each in sight of the last.</summary>
    void Chain(SkyPatch p, List<Island> islands, Island from, float aimU, float aimV)
    {
        float dx = aimU - from.CenterX, dy = aimV - from.CenterY, len = MathF.Sqrt(dx * dx + dy * dy);
        if (len < 0.01f) return;
        dx /= len; dy /= len;
        // Where land last is along the line: the island's own coast, or a stone some other chain already put there.
        float LastLand(float t0, float t1)
        {
            float last = -1f;
            for (float t = t0; t <= t1; t += 0.25f)
                if (LandOf(islands, from.CenterX + dx * t, from.CenterY + dy * t)) last = t;
            return last;
        }
        float land = LastLand(0f, len);
        int made = 0;
        while (len - land > MeetWithin && made < 40)
        {
            uint h = Hash.Mix(Seed, (int)(aimU * 4) + made * 131, (int)(aimV * 4), 700 + islands.Count);
            float r = Lerp(3f, 6f, (h & 0xFFFF) / 65535f);
            float want = Lerp(4f, StoneGap - 2f, (h >> 16) / 65535f);   // the sky it would leave before it
            bool placed = false;
            // Try it where it would leave that much sky, then a bit nearer and further, then smaller.
            for (int attempt = 0; attempt < 18 && !placed; attempt++)
            {
                // Smaller and smaller where there is little room: down to a rock of an islet.
                float rr = attempt < 6 ? r : attempt < 12 ? MathF.Max(2.5f, r * 0.6f) : 1.8f;
                float gap = want + ((attempt % 6) switch { 0 => 0f, 1 => -1.5f, 2 => 1.5f, 3 => -3f, 4 => 2.5f, _ => -4f });
                if (gap < LeastGap) gap = LeastGap;
                float t = land + gap + rr * 0.85f;
                // The last stone tucks in against the border.
                float tMax = len - CellMargin - rr * MaxReach;
                if (t > tMax) t = tMax;
                var stone = new Island(p.Bx, p.By + 1000 * (islands.Count + 1), from.CenterX + dx * t, from.CenterY + dy * t, rr, from.Biome);
                if (!Fits(p, islands, stone)) continue;
                float near = -1f, far = -1f;
                for (float s = land; s <= len; s += 0.25f)
                    if (CoastMargin(stone, from.CenterX + dx * s, from.CenterY + dy * s) > 0f) { if (near < 0) near = s; far = s; }
                if (near < 0 || near - land > StoneGap || near - land < LeastGap) continue;
                islands.Add(stone);
                land = MathF.Max(far, LastLand(far, len));
                placed = true;
            }
            if (!placed) break;
            made++;
        }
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
        float lo = p.Bx * (float)CellSize + CellMargin, hiU = (p.Bx + p.Span) * (float)CellSize - CellMargin;
        float loV = p.By * (float)CellSize + CellMargin, hiV = (p.By + p.Span) * (float)CellSize - CellMargin;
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
