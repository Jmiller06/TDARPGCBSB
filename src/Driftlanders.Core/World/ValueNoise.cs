using System;

namespace Driftlanders.Core.World;

/// <summary>Seeded 2D value noise with smooth interpolation and octaves.</summary>
public static class ValueNoise
{
    /// <summary>Single octave, roughly in [0, 1].</summary>
    public static float Sample(int seed, float x, float y)
    {
        int x0 = (int)MathF.Floor(x), y0 = (int)MathF.Floor(y);
        float tx = x - x0, ty = y - y0;
        float sx = tx * tx * (3f - 2f * tx);
        float sy = ty * ty * (3f - 2f * ty);

        float a = Hash.Unit(seed, x0, y0);
        float b = Hash.Unit(seed, x0 + 1, y0);
        float c = Hash.Unit(seed, x0, y0 + 1);
        float d = Hash.Unit(seed, x0 + 1, y0 + 1);

        float top = a + (b - a) * sx;
        float bottom = c + (d - c) * sx;
        return top + (bottom - top) * sy;
    }

    /// <summary>Fractal sum of octaves, normalised to roughly [0, 1].</summary>
    public static float Fbm(int seed, float x, float y, int octaves = 3)
    {
        float sum = 0f, amp = 1f, norm = 0f, freq = 1f;
        for (int i = 0; i < octaves; i++)
        {
            sum += Sample(seed + i * 1013, x * freq, y * freq) * amp;
            norm += amp;
            amp *= 0.5f;
            freq *= 2f;
        }
        return sum / norm;
    }
}
