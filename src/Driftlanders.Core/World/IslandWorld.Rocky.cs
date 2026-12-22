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
    int RockyHeight(Island island, float u, float v, float inland)
    {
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
            if (cut < 0.027f) height = Math.Min(height, -1 - (int)(3.5f * ValueNoise.Sample(Seed + 407, u / 12f, v / 12f)));
        }
        return height;
    }

    /// <summary>
    /// The natural hollows in a column of Rocky ground: a bit for each open cell, counted from <paramref name="bottom"/>.
    /// Two networks of winding tunnels, one shallow and one deep, whose floors rise and fall gently enough to walk and
    /// that widen into caves here and there. Where a shallow one comes up to the surface it runs out into the open, as a
    /// ramp into the ground or as a cave mouth in a hillside; <paramref name="height"/> is then lowered to its floor.
    /// </summary>
    uint RockyHollows(Island island, float u, float v, float inland, int bottom, ref int height)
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
            if (roof >= height) { height = floor; continue; }                      // no roof left: it comes out into the open
            for (int level = floor; level < roof; level++) open |= 1u << (level - bottom);
        }
        // Where one net came out into the open right over a cave of the other, there is no floor between them: down to that one's.
        while ((open >> (height - 1 - bottom) & 1) != 0) height--;
        return open & ((1u << (height - bottom)) - 1);
    }
}
