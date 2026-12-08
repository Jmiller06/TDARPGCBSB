namespace Driftlanders.Core.World;

/// <summary>
/// Small, stable integer hashing. Every machine must produce the same world
/// from the same seed, so nothing here may depend on System.Random or
/// string.GetHashCode (both can differ between runtimes).
/// </summary>
public static class Hash
{
    public static uint Mix(int seed, int x, int y, int salt = 0)
    {
        unchecked
        {
            uint h = (uint)seed * 0x9E3779B1u;
            h ^= (uint)x * 0x85EBCA77u;
            h = Rotl(h, 13) * 0xC2B2AE3Du;
            h ^= (uint)y * 0x27D4EB2Fu;
            h = Rotl(h, 15) * 0x165667B1u;
            h ^= (uint)salt * 0xD3A2646Cu;
            h ^= h >> 15;
            h *= 0x2C1B3C6Du;
            h ^= h >> 12;
            h *= 0x297A2D39u;
            h ^= h >> 15;
            return h;
        }
    }

    /// <summary>Uniform float in [0, 1).</summary>
    public static float Unit(int seed, int x, int y, int salt = 0)
        => (Mix(seed, x, y, salt) >> 8) * (1f / 16777216f);

    static uint Rotl(uint v, int r) => (v << r) | (v >> (32 - r));
}
