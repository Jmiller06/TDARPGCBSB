using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Where the islands are (0.4.4, Miller: randomized island sizes instead of chains of tiny islands, still with areas of
/// empty sky, and the early islands not too isolated).
///
/// The starting island, its neighbours and a Rocky island near them come first. Every other island is scattered, biggest
/// first: each size has its own loose grid with at most one island to a square, anywhere in it, and an island is only
/// kept where it stays clear of everything bigger and of those of its own size with a better roll. Where the sky is
/// "busy" (a slow noise, and always round the start) there are many of the smaller ones; between lie stretches of
/// empty sky. A Tiny island left with nothing in sight is
/// dropped; a bigger one gets a few stepping stones of mixed sizes toward the nearest other.
///
/// All of it is worked out from the seed for any spot on its own, in whatever order it is asked for.
/// </summary>
public sealed partial class IslandWorld
{
    /// <summary>Most open sky an island may have round it before stepping stones are laid to the nearest other, in units: well inside half a screen (about 14).</summary>
    public const float SightGap = 9f;

    /// <summary>Least open sky between any two islands, in units.</summary>
    public const float LeastGap = 2.5f;

    /// <summary>The starting area is guarded: nothing new within this many hexes (q and r each) of the spawn point, so it grows as it always did.</summary>
    const int StartKept = 42;

    /// <summary>One size of scattered island: the side of its squares and its radius (units), and how likely a square has one in empty and in busy sky.</summary>
    readonly record struct Scatter(int Grid, float Lo, float Hi, float Quiet, float Busy);

    /// <summary>Biggest first: each is placed clear of all those before it.</summary>
    static readonly Scatter[] Scatters =
    {
        new(576, 176f, 208f, 0.15f, 0.15f),   // Huge: twice a Large across
        new(288, 88f, 104f, 0.22f, 0.22f),    // Large: twice a Medium across
        new(144, 34f, 62f, 0.20f, 0.42f),     // Medium: about the starting island's size (48)
        new(68, 13f, 28f, 0.12f, 0.75f),      // Small
        new(34, 5f, 12f, 0.05f, 0.75f),       // Tiny
        new(20, 2f, 5f, 0.02f, 0.50f),        // islets
    };

    /// <summary>Nothing Large or Huge comes nearer the middle of the starting island than this, in units.</summary>
    const float NoGiantsWithin = 230f;

    /// <summary>The sky is always busy this near the middle of the starting island, easing off to twice as far, in units.</summary>
    const float BusyStart = 200f;

    /// <summary>Furthest stepping stones are laid from the island they start at, in units.</summary>
    const float LongestTrail = 110f;

    readonly Dictionary<(int Kind, int X, int Y), Island?> _scattered = new();
    readonly Dictionary<Island, (float U, float V)[]> _coasts = new();
    readonly Dictionary<Island, Island[]> _trails = new();
    readonly Dictionary<Island, bool> _lonely = new();
    readonly Dictionary<(int, int), Island[]> _cells = new();
    Island[]? _startArea;

    /// <summary>The starting island, its neighbours, the Rocky island near them and the stones on the way to it.</summary>
    internal Island[] StartArea => _startArea ??= PlaceStartArea();

    /// <summary>The Rocky island every world has near its starting island (Miller, 0.4.4): Medium, its coast within 50 hexes of the starting island's.</summary>
    public Island NearRocky => StartArea[1 + StartNeighbours.Count];

    int _nearWoodlands;
    /// <summary>The Woodlands island every world has near its starting island, like the Rocky one (Miller, 0.4.4).</summary>
    public Island NearWoodlands => StartArea[_nearWoodlands];

    /// <summary>The island whose land covers a point given in island-layout units, if any.</summary>
    public Island? IslandAt(float u, float v)
    {
        foreach (var island in IslandsAround(CellOf(u), CellOf(v)))
            if (OnLand(island, u, v)) return island;
        return null;
    }

    /// <summary>Every island that may have land in a cell of sky (<see cref="CellSize"/> units each side).</summary>
    public IReadOnlyList<Island> IslandsAround(int cellX, int cellY)
    {
        if (_cells.TryGetValue((cellX, cellY), out var known)) return known;
        if (_cells.Count > 20_000) { _cells.Clear(); _scattered.Clear(); _coasts.Clear(); _trails.Clear(); _lonely.Clear(); }
        float u = (cellX + 0.5f) * CellSize, v = (cellY + 0.5f) * CellSize, half = CellSize / 2f;
        bool Touches(Island i) => MathF.Abs(i.CenterX - u) <= half + i.Radius * MaxReach && MathF.Abs(i.CenterY - v) <= half + i.Radius * MaxReach;
        var found = new List<Island>();
        foreach (var i in MainIslands(u, v, half * 1.5f)) if (Touches(i) && !Stranded(i)) found.Add(i);
        foreach (var from in MainIslands(u, v, LongestTrail + half * 1.5f))
            foreach (var stone in Trail(from)) if (Touches(stone)) found.Add(stone);
        return _cells[(cellX, cellY)] = found.ToArray();
    }

    static float Sq(float x) => x * x;

    static float Smooth(float lo, float hi, float x)
    {
        float t = Math.Clamp((x - lo) / (hi - lo), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    static float Middles(Island a, Island b) => MathF.Sqrt(Sq(a.CenterX - b.CenterX) + Sq(a.CenterY - b.CenterY));

    bool OnLand(Island i, float u, float v)
    {
        float reach = i.Radius * MaxReach;
        return MathF.Abs(u - i.CenterX) <= reach && MathF.Abs(v - i.CenterY) <= reach && CoastMargin(i, u, v) > 0f;
    }

    // ---------------------------------------------------------------- the scatter

    /// <summary>The islands of the starting area and the scattered ones that reach within <paramref name="near"/> units of a point (stepping stones not counted).</summary>
    IEnumerable<Island> MainIslands(float u, float v, float near)
    {
        bool Near(Island i) => Sq(i.CenterX - u) + Sq(i.CenterY - v) <= Sq(near + i.Radius * MaxReach);
        foreach (var i in StartArea) if (Near(i)) yield return i;
        for (int kind = 0; kind < Scatters.Length; kind++)
            foreach (var i in Scattered(kind, u, v, near)) if (Near(i)) yield return i;
    }

    IEnumerable<Island> Scattered(int kind, float u, float v, float near)
    {
        var s = Scatters[kind];
        float reach = near + s.Hi * MaxReach;
        for (int y = (int)MathF.Floor((v - reach) / s.Grid); y <= (int)MathF.Floor((v + reach) / s.Grid); y++)
            for (int x = (int)MathF.Floor((u - reach) / s.Grid); x <= (int)MathF.Floor((u + reach) / s.Grid); x++)
                if (ScatteredIn(kind, x, y) is { } i) yield return i;
    }

    /// <summary>The island that would like to stand in a square, before looking at what else is there.</summary>
    Island? Candidate(int kind, int x, int y)
    {
        var s = Scatters[kind];
        int salt = 800 + kind * 10;
        float u = (x + Hash.Unit(Seed, x, y, salt)) * s.Grid, v = (y + Hash.Unit(Seed, x, y, salt + 1)) * s.Grid;
        float fromStart = MathF.Sqrt(Sq(u - StartIsland.CenterX) + Sq(v - StartIsland.CenterY));
        if (kind < 2 && fromStart < NoGiantsWithin) return null;
        float busy = MathF.Max(Smooth(0.47f, 0.61f, ValueNoise.Fbm(Seed + 91, u / 130f, v / 130f, 2)), 1f - Smooth(BusyStart, BusyStart * 2f, fromStart));
        if (Hash.Unit(Seed, x, y, salt + 2) >= Lerp(s.Quiet, s.Busy, busy)) return null;
        float size = Hash.Unit(Seed, x, y, salt + 3);
        var biome = BiomeFor(Hash.Unit(Seed, x, y, salt + 4));
        return new Island(1000 * (kind + 1) + x, 1000 * (kind + 1) + y, u, v, Lerp(s.Lo, s.Hi, size), biome);
    }

    /// <summary>The island that stands in a square of its size's grid, if any.</summary>
    Island? ScatteredIn(int kind, int x, int y)
    {
        if (_scattered.TryGetValue((kind, x, y), out var known)) return known;
        var island = Candidate(kind, x, y);
        if (island is { } i && !HasRoom(i, kind, x, y)) island = null;
        return _scattered[(kind, x, y)] = island;
    }

    bool HasRoom(Island island, int kind, int x, int y)
    {
        if (InGuard(island)) return false;
        foreach (var other in StartArea) if (!Clear(island, other)) return false;
        float near = island.Radius * MaxReach + LeastGap;
        for (int k = 0; k < kind; k++)
            foreach (var other in Scattered(k, island.CenterX, island.CenterY, near)) if (!Clear(island, other)) return false;
        // Of two the same size too near each other, the one with the lower roll stays (squares alone could not say which).
        uint roll = Hash.Mix(Seed, x, y, 809 + kind * 10);
        int span = (int)MathF.Ceiling((near + Scatters[kind].Hi * MaxReach) / Scatters[kind].Grid);
        for (int dy = -span; dy <= span; dy++)
            for (int dx = -span; dx <= span; dx++)
            {
                if (dx == 0 && dy == 0) continue;
                uint theirs = Hash.Mix(Seed, x + dx, y + dy, 809 + kind * 10);
                if (theirs > roll || theirs == roll && (dy > 0 || dy == 0 && dx > 0)) continue;
                if (Candidate(kind, x + dx, y + dy) is not { } rival || Clear(island, rival)) continue;
                if (ScatteredIn(kind, x + dx, y + dy) != null) return false;
            }
        return true;
    }

    // ---------------------------------------------------------------- coasts and gaps

    /// <summary>Points on an island's coast, all the way round it at even angles: the furthest out it has land each way.</summary>
    (float U, float V)[] Coast(Island i)
    {
        if (_coasts.TryGetValue(i, out var known)) return known;
        var coast = new (float, float)[Math.Clamp((int)(i.Radius * 2.2f), 24, 360)];
        // Land never ends nearer the middle than this (see CoastMargin), so there is no need to look further in.
        float least = i.Radius * 0.45f;
        for (int a = 0; a < coast.Length; a++)
        {
            float dx = MathF.Cos(a * MathF.Tau / coast.Length), dy = MathF.Sin(a * MathF.Tau / coast.Length);
            float t = i.Radius * MaxReach;
            while (t > least && CoastMargin(i, i.CenterX + dx * t, i.CenterY + dy * t) <= 0f) t -= 0.5f;
            coast[a] = (i.CenterX + dx * t, i.CenterY + dy * t);
        }
        return _coasts[i] = coast;
    }

    /// <summary>About how much open sky lies between two islands' coasts at the nearest, in units; no more is worked out than <paramref name="enough"/>.</summary>
    float Gap(Island a, Island b, float enough)
    {
        if (Middles(a, b) - (a.Radius + b.Radius) * MaxReach >= enough) return enough;
        if (OnLand(b, a.CenterX, a.CenterY) || OnLand(a, b.CenterX, b.CenterY)) return 0f;
        var cb = Coast(b);
        float best = Sq(enough);
        foreach (var (u, v) in Coast(a))
        {
            if (Sq(u - b.CenterX) + Sq(v - b.CenterY) > Sq(b.Radius * MaxReach + enough)) continue;
            if (OnLand(b, u, v)) return 0f;
            foreach (var (bu, bv) in cb) best = MathF.Min(best, Sq(bu - u) + Sq(bv - v));
        }
        return MathF.Sqrt(best);
    }

    /// <summary>Is there sky enough between the two? (A little over the least: coasts are measured at points, not all along.)</summary>
    bool Clear(Island a, Island b) => Gap(a, b, LeastGap + 1f) >= LeastGap + 1f;

    /// <summary>Could any of its land lie in the guarded area round the spawn hex? (CompatTests look at the axial square of 40 hexes.)</summary>
    bool InGuard(Island island)
    {
        float reach = island.Radius * MaxReach + 1.5f;
        if (Sq(island.CenterX - StartIsland.CenterX) + Sq(island.CenterY - StartIsland.CenterY) > Sq(reach + 100f)) return false;
        var (sq, sr) = SpawnTile;
        for (int r = -StartKept; r <= StartKept; r += 2)
            for (int q = -StartKept; q <= StartKept; q += 2)
            {
                var (u, v) = Units(sq + q, sr + r);
                if (Sq(u - island.CenterX) + Sq(v - island.CenterY) <= Sq(reach)) return true;
            }
        return false;
    }

    // ---------------------------------------------------------------- the Rocky island near the start

    Island[] PlaceStartArea()
    {
        var area = new List<Island> { StartIsland };
        area.AddRange(StartNeighbours);
        PlaceNear(area, Biome.Rocky, 200, 780);
        // A Woodlands island the same way (Miller, 0.4.4), clear of the Rocky one and the stones laid to it.
        _nearWoodlands = area.Count;
        PlaceNear(area, Biome.Woodlands, 201, 790);
        return area.ToArray();
    }

    /// <summary>Adds a Medium island of a biome near the starting island, and the stones on the way to it, clear of everything in <paramref name="area"/>.</summary>
    void PlaceNear(List<Island> area, Biome biome, int id, int salt)
    {
        // All the ways round, each as near as the island can come; one of the nearer ways, by the seed.
        float radius = Lerp(42f, 60f, Hash.Unit(Seed, 0, 0, salt: salt));
        var spots = new List<(float Gap, Island Island)>();
        for (int a = 0; a < 24; a++)
        {
            float angle = (a + Hash.Unit(Seed, a, 0, salt: salt + 1)) * MathF.Tau / 24f;
            float want = Lerp(5f, 16f, Hash.Unit(Seed, a, 0, salt: salt + 2));
            for (float d = StartRadius + radius * 0.5f; d < StartRadius * 2f + radius * 2f; d += 2f)
            {
                var island = new Island(id, id, StartIsland.CenterX + MathF.Cos(angle) * d, StartIsland.CenterY + MathF.Sin(angle) * d, radius, biome);
                if (InGuard(island)) continue;
                float gap = Gap(island, StartIsland, 80f);
                if (gap < want) continue;
                bool clear = true;
                foreach (var n in area) if (n != StartIsland) clear &= Clear(island, n);
                if (!clear) continue;
                spots.Add((gap, island));
                break;
            }
        }
        spots.Sort((m, n) => m.Gap.CompareTo(n.Gap));
        // The guarded area may leave no room for stones on some ways: then the next spot is tried.
        int first = (int)(Hash.Mix(Seed, 0, 0, salt + 3) % (uint)Math.Min(8, spots.Count)), mains = area.Count;
        for (int n = 0; n < spots.Count; n++)
        {
            area.RemoveRange(mains, area.Count - mains);
            var rocky = spots[(first + n) % spots.Count].Island;
            area.Add(rocky);
            // Toward the starting island, or a neighbour of it if one is nearer.
            var goal = StartIsland;
            // (For a second such island that is anything already placed: it can all be reached.)
            for (int i = 1; i < mains; i++) if (Gap(rocky, area[i], 80f) < Gap(rocky, goal, 80f)) goal = area[i];
            LayStones(rocky, goal, area, area);
            if (Gap(area[^1], goal, SightGap + 2f) < SightGap + 2f) break;
        }
    }

    // ---------------------------------------------------------------- stepping stones

    /// <summary>
    /// The stepping stones laid from an island that would otherwise have nothing in sight, toward the nearest other: none
    /// for most islands. (Tiny ones with nothing in sight are left out instead: see Stranded.) Each such island lays only in the sky that is nearer to it than to any other such island, so
    /// that nobody's stones can run into another's, and none has to ask what the others have laid.
    /// </summary>
    Island[] Trail(Island from)
    {
        if (_trails.TryGetValue(from, out var known)) return known;
        if (Array.IndexOf(StartArea, from) >= 0 || from.Size == IslandSize.Tiny || !Lonely(from)) return _trails[from] = Array.Empty<Island>();

        var near = new List<Island>();
        var rivals = new List<Island>();
        foreach (var other in MainIslands(from.CenterX, from.CenterY, from.Radius * MaxReach + LongestTrail * 2f))
        {
            if (other == from) continue;
            if (Stranded(other)) continue;
            if (Array.IndexOf(StartArea, other) < 0 && other.Size != IslandSize.Tiny && Lonely(other)) rivals.Add(other);
            near.Add(other);
        }
        bool Mine(Island stone)
        {
            float mine = Middles(from, stone) - from.Radius + 2f * stone.Radius * MaxReach + LeastGap;
            foreach (var rival in rivals) if (Middles(rival, stone) - rival.Radius < mine) return false;
            return true;
        }

        Island? target = null;
        float best = LongestTrail;
        foreach (var other in near)
        {
            float gap = Gap(from, other, best);
            if (gap < best) { best = gap; target = other; }
        }
        var laid = new List<Island>();
        near.Add(from);
        // (Nothing anywhere near: a stone or two on their own.)
        LayStones(from, target ?? @from with { CenterX = from.CenterX + from.Radius * 2.3f + 30f }, near, laid, Mine);
        return _trails[from] = laid.ToArray();
    }

    /// <summary>
    /// A Tiny island with nothing in sight is left out rather than given stones: every island has another in sight
    /// (Miller, 0.3.3), and the sky does not fill up with crumbs.
    /// </summary>
    bool Stranded(Island i) => i.Size == IslandSize.Tiny && Array.IndexOf(StartArea, i) < 0 && Lonely(i);

    /// <summary>Has a scattered island no other in sight of its coast (stepping stones not counted)?</summary>
    bool Lonely(Island island)
    {
        if (_lonely.TryGetValue(island, out bool known)) return known;
        bool lonely = true;
        foreach (var other in MainIslands(island.CenterX, island.CenterY, island.Radius * MaxReach + SightGap))
            if (other != island && Gap(island, other, SightGap) < SightGap) { lonely = false; break; }
        return _lonely[island] = lonely;
    }

    /// <summary>
    /// Lays stones of mixed sizes from one island toward another until the next is in sight, each in sight of the last and
    /// wandering off the straight line (if there is no room that way at all, a single stone any way there is), only where
    /// <paramref name="allowed"/>. They keep clear of every island in <paramref name="others"/> (which gets them added).
    /// </summary>
    void LayStones(Island from, Island to, List<Island> others, List<Island> laid, Func<Island, bool>? allowed = null)
    {
        var prev = from;
        float travelled = 0f;
        for (int n = 0; n < 24; n++)
        {
            float left = Gap(prev, to, 400f);
            if (left <= SightGap || travelled > LongestTrail - 30f) return;
            Island? next = null;
            bool strayed = false;
            for (int attempt = 0; attempt < 40 && next == null; attempt++)
            {
                int hx = (int)(prev.CenterX * 8), hy = (int)(prev.CenterY * 8), salt = 900 + attempt * 5;
                bool anyWay = laid.Count == 0 && attempt >= 20 && allowed != null;
                // Mostly little, now and then a good size; smaller when it is hard to find room.
                float t = Hash.Unit(Seed, hx, hy, salt);
                float radius = MathF.Min(Lerp(3f, 19f, t * t), MathF.Max(2f, (left - LeastGap * 2f) / 2f)) * MathF.Max(0.15f, 1f - attempt * 0.04f);
                radius = MathF.Max(radius, 1.6f);
                float wander = (Hash.Unit(Seed, hx, hy, salt + 1) - 0.5f) * (anyWay ? MathF.Tau : 1.5f);
                float angle = MathF.Atan2(to.CenterY - prev.CenterY, to.CenterX - prev.CenterX) + wander;
                float want = attempt < 20 ? Lerp(LeastGap + 1f, SightGap - 1.5f, Hash.Unit(Seed, hx, hy, salt + 2)) : LeastGap + 1f;
                var biome = BiomeFor(Hash.Unit(Seed, hx, hy, salt + 3));
                for (float d = prev.Radius * 0.5f + radius * 0.5f; d < (prev.Radius + radius) * MaxReach + SightGap; d += 0.75f)
                {
                    var stone = new Island(7000 + n, 7000 + attempt, prev.CenterX + MathF.Cos(angle) * d, prev.CenterY + MathF.Sin(angle) * d, radius, biome);
                    float gap = Gap(prev, stone, SightGap + 1f);
                    if (gap < want) continue;
                    if (gap <= SightGap && allowed?.Invoke(stone) != false && !InGuard(stone) && others.TrueForAll(o => o == prev || Clear(stone, o))) { next = stone; strayed = anyWay; }
                    break;
                }
            }
            if (next is not { } made) return;
            laid.Add(made);
            if (!ReferenceEquals(laid, others)) others.Add(made);
            travelled += Middles(prev, made);
            prev = made;
            if (strayed) return;
        }
    }
}
