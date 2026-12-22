using System;

namespace Driftlanders.Core.World;

/// <summary>
/// The lie of the land on Rocky islands (0.4.4, Miller: taller hills and ridgelines, sheer cliffs and ravines, and
/// natural caves and tunnels, some of them open to the surface).
/// </summary>
public sealed partial class IslandWorld
{
    /// <summary>The highest natural ground there is, in levels: room is left over it to build (blocks go up to <see cref="MaxLevel"/>).</summary>
    public const int MaxHeight = 11;

    /// <summary>Headroom in a natural tunnel, and in the wide parts of a cave, in levels.</summary>
    const int TunnelHeadroom = 3, CaveHeadroom = 5;

    /// <summary>
    /// How much room an island has for hills and caves: 0 on a Tiny one (only crags), 1 from about Medium up.
    /// </summary>
    static float Relief(Island island) => Smooth(8f, 40f, island.Radius);

    /// <summary>
    /// Slow noise for long shapes (ridges, ravines, tunnels). Plain value noise runs along its own square grid; this turns
    /// the grid by the seed of the noise and bends it, so that long shapes wander every way.
    /// </summary>
    static float Winding(int seed, float u, float v, float scale)
    {
        float angle = Hash.Unit(seed, 0, 0, salt: 408) * MathF.Tau, c = MathF.Cos(angle), s = MathF.Sin(angle);
        float x = u * c - v * s, y = u * s + v * c, bend = scale * 0.45f;
        float dx = ValueNoise.Sample(seed + 5001, x / bend, y / bend) - 0.5f, dy = ValueNoise.Sample(seed + 5002, x / bend, y / bend) - 0.5f;
        return ValueNoise.Fbm(seed, x / scale + dx * 0.45f, y / scale + dy * 0.45f, 2);
    }

    /// <summary>
    /// The height of Rocky ground, in levels. Crags everywhere; away from the coast broad hills, long ridgelines, high
    /// ground cut off in sheer cliffs, and ravines that go down below the level of the coast.
    /// </summary>
    /// <param name="inland">How far in from the coast, in units (about).</param>
    int RockyHeight(Island island, float u, float v, float inland) => RockyHeight(island, u, v, inland, out _);

    /// <param name="ravine">This is the floor of a ravine.</param>
    int RockyHeight(Island island, float u, float v, float inland, out bool ravine)
    {
        ravine = false;
        float crag = ValueNoise.Fbm(Seed + 57, u / 5f, v / 5f, 2);
        float relief = Relief(island);
        if (relief <= 0f) return crag > 0.72f ? 4 : crag > 0.64f ? 3 : crag > 0.55f ? 2 : crag > 0.45f ? 1 : 0;
        float rise = relief * Smooth(1f, 9f, inland);

        float h = Smooth(0.4f, 0.75f, crag) * 2.5f;
        // Hills, broad and rounded.
        h += rise * 5f * Smooth(0.45f, 0.72f, Winding(Seed + 401, u, v, 15f));
        // Ridgelines: the winding lines where a slow noise passes its middle, higher in some places than in others.
        float ridge = 1f - MathF.Abs(2f * Winding(Seed + 402, u, v, 26f) - 1f);
        h += rise * Lerp(3f, 9f, ValueNoise.Sample(Seed + 403, u / 17f, v / 17f)) * Smooth(0.72f, 0.99f, ridge);
        // Cliff country: the same ground cut into great steps, flat on top and sheer at the side.
        if (relief > 0.3f && Winding(Seed + 404, u, v, 22f) > 0.53f) h = MathF.Floor(h / 4f + 0.35f) * 4f + (h % 4f > 3f ? 1f : 0f);
        int height = Math.Clamp((int)h, 0, MaxHeight);

        // Ravines: narrow winding cuts with sheer sides, in some parts of the island only.
        if (relief > 0.4f && inland > 2f && ValueNoise.Sample(Seed + 405, u / 34f, v / 34f) > 0.42f)
        {
            float cut = MathF.Abs(Winding(Seed + 406, u, v, 30f) - 0.5f);
            if (cut < 0.027f)
            {
                int floor = -1 - (int)(3.5f * ValueNoise.Sample(Seed + 407, u / 12f, v / 12f));
                if (floor < height) { height = floor; ravine = true; }
            }
        }
        return height;
    }

    /// <summary>Rocky ground as the hills and ravines alone leave it at a hex, before any way out is cut: its height, and whether it is a ravine's floor. Null off Rocky land.</summary>
    (int Height, bool Ravine)? RockyBase(int q, int r)
    {
        var (u, v) = Units(q, r);
        if (IslandAt(u, v) is not { Biome: Biome.Rocky } island) return null;
        float margin = CoastMargin(island, u, v);
        if (margin <= 0f) return null;
        int height = RockyHeight(island, u, v, margin * island.Radius, out bool ravine);
        return (height, ravine);
    }

    /// <summary>Is this hex the floor of a natural ravine?</summary>
    public bool IsRavine(int q, int r) => RockyBase(q, r) is { Ravine: true };

    /// <summary>
    /// A way out of a ravine (Miller, 0.4.4: every ravine gets one): from the floor hex (Q, R) a gully one hex wide goes
    /// off toward neighbour Dir through the ravine's wall, a level higher with each hex, until it comes out on the ground
    /// above. Steps is how many hexes are cut, Floor the height of the ravine's floor where it starts.
    /// </summary>
    readonly record struct RavineExit(int Q, int R, int Dir, int Floor, int Steps);

    /// <summary>Ravine exits are worked out for squares of hexes this size: each square with any ravine floor in it gets one.</summary>
    const int ExitGrid = 10;
    /// <summary>The longest gully there is, in hexes: a ravine's wall is never higher than this.</summary>
    const int ExitReach = 18;

    readonly System.Collections.Generic.Dictionary<(int, int), RavineExit[]> _exits = new();

    /// <summary>
    /// The ways out cut for the ravine floor in a square of the exit grid: one for each stretch of floor there that you
    /// can walk the length of (and that needs one).
    /// </summary>
    RavineExit[] ExitsOf(int cx, int cy)
    {
        if (_exits.TryGetValue((cx, cy), out var known)) return known;
        // The floor hexes of the square, and the stretch each belongs to.
        var floors = new System.Collections.Generic.Dictionary<(int Q, int R), int>();
        for (int r = cy * ExitGrid; r < (cy + 1) * ExitGrid; r++)
            for (int q = cx * ExitGrid; q < (cx + 1) * ExitGrid; q++)
                if (RockyBase(q, r) is { Ravine: true } f) floors[(q, r)] = f.Height;
        var exits = new System.Collections.Generic.List<RavineExit>();
        var done = new System.Collections.Generic.HashSet<(int, int)>();
        var stretch = new System.Collections.Generic.List<(int Q, int R)>();
        foreach (var first in floors.Keys)
        {
            if (!done.Add(first)) continue;
            stretch.Clear();
            stretch.Add(first);
            for (int at = 0; at < stretch.Count; at++)
            {
                var (q, r) = stretch[at];
                foreach (var (dq, dr) in Hex.Neighbors)
                    if (floors.TryGetValue((q + dq, r + dr), out int h) && Math.Abs(h - floors[(q, r)]) <= 1 && done.Add((q + dq, r + dr))) stretch.Add((q + dq, r + dr));
            }
            // The shortest climb from any of its hexes, any of the six ways: up a level a hex until the ground is no higher.
            RavineExit? exit = null;
            int least = int.MaxValue;
            foreach (var (q, r) in stretch)
            {
                int floor = floors[(q, r)];
                for (int dir = 0; dir < 6; dir++)
                {
                    var (dq, dr) = Hex.Neighbors[dir];
                    for (int i = 1; i <= ExitReach + 1; i++)
                    {
                        if (RockyBase(q + dq * i, r + dr * i) is not { } wall) break;   // off the island's edge: no way out there
                        if (i == 1 && wall.Ravine && wall.Height <= floor + 1) break;   // more of the floor: start from its last hex
                        if (wall.Height > floor + i) continue;
                        // Out onto open ground if there is any way, else up onto a higher stretch of floor, which has its own way out; by the seed among equals.
                        int cost = i - 1 + (wall.Ravine ? 100 : 0);
                        if (cost < least || cost == least && exit is { } had && Hash.Mix(Seed, q, r, 409 + dir) < Hash.Mix(Seed, had.Q, had.R, 409 + had.Dir))
                        { exit = new RavineExit(q, r, dir, floor, i - 1); least = cost; }
                        break;
                    }
                }
            }
            if (exit is { Steps: > 0 } cut) exits.Add(cut);
        }
        if (_exits.Count > 20_000) _exits.Clear();
        return _exits[(cx, cy)] = exits.ToArray();
    }

    /// <summary>The height of Rocky ground at a hex once the ways out of ravines near it are cut: no higher than <paramref name="height"/>.</summary>
    int WithRavineExits(int q, int r, int height)
    {
        int cx = FloorDiv(q, ExitGrid), cy = FloorDiv(r, ExitGrid), far = (ExitReach + ExitGrid - 1) / ExitGrid;
        for (int y = cy - far; y <= cy + far; y++)
            for (int x = cx - far; x <= cx + far; x++)
            {
                foreach (var exit in ExitsOf(x, y))
                {
                    var (dq, dr) = Hex.Neighbors[exit.Dir];
                    // Is this hex on its line?
                    int i = dq != 0 ? (q - exit.Q) / dq : (r - exit.R) / dr;
                    if (i < 1 || i > exit.Steps || q != exit.Q + dq * i || r != exit.R + dr * i) continue;
                    height = Math.Min(height, exit.Floor + i);
                }
            }
        return height;
    }

    /// <summary>
    /// The natural hollows in a column of Rocky ground: a bit for each open cell, counted from <paramref name="bottom"/>.
    /// Two networks of winding tunnels, one shallow and one deep, whose floors rise and fall gently enough to walk and
    /// that widen into caves here and there. Where a shallow one comes up to the surface it runs out into the open, as a
    /// ramp into the ground or as a cave mouth in a hillside; <paramref name="height"/> is then lowered to its floor.
    /// </summary>
    uint RockyHollows(Island island, float u, float v, float inland, int bottom, ref int height, bool keepFloor = false)
    {
        // The rock by the coast stays whole, so that no tunnel drops you out of the island's side.
        if (Relief(island) < 0.25f || inland < 3f) return 0;
        uint open = 0;
        for (int net = 0; net < 2; net++)
        {
            int seed = Seed + 420 + net * 10;
            float line = MathF.Abs(Winding(seed, u, v, 19f) - 0.5f);
            float cave = Smooth(0.60f, 0.74f, ValueNoise.Fbm(seed + 3, u / 11f, v / 11f, 2));
            if (line > 0.036f + 0.075f * cave) continue;
            // The floor, in levels: the shallow net from under the ground to over the coast, the deep one well down.
            float swell = Smooth(0.25f, 0.75f, ValueNoise.Sample(seed + 5, u / 24f, v / 24f));
            int floor = Math.Max((int)MathF.Floor(net == 0 ? Lerp(-6f, 2f, swell) : Lerp(-9f, -2f, swell)), bottom + 3);
            int roof = floor + (int)Lerp(TunnelHeadroom, CaveHeadroom, cave);   // the first level over the open part
            if (floor >= height) continue;                                        // up in the air: open ground here already
            if (roof >= height && keepFloor) continue;                             // (the floor of a ravine and the way out of it stay whole: no pit in them)
            if (roof >= height) { height = floor; continue; }                      // no roof left: it comes out into the open
            for (int level = floor; level < roof; level++) open |= 1u << (level - bottom);
        }
        // Where one net came out into the open right over a cave of the other, there is no floor between them: down to that one's.
        while ((open >> (height - 1 - bottom) & 1) != 0) height--;
        return open & ((1u << (height - bottom)) - 1);
    }
}
