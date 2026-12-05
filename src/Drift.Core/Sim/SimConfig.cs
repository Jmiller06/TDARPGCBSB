namespace Drift.Core.Sim;

/// <summary>Tuning numbers in one place. All distances in pixels, times in seconds.</summary>
public static class SimConfig
{
    /// <summary>Fixed simulation rate, separate from the render frame rate.</summary>
    public const int TicksPerSecond = 30;
    public const float TickSeconds = 1f / TicksPerSecond;

    public const float WalkSpeed = 88f;
    /// <summary>Player's collision radius against solid things like tree trunks.</summary>
    public const float BodyRadius = 3f;
    public const int MaxHealth = 100;

    /// <summary>How long the fall-into-the-clouds animation lasts before the player reappears.</summary>
    public const float FallDuration = 0.9f;
    /// <summary>Health lost for falling off an island.</summary>
    public const int FallDamage = 15;

    /// <summary>
    /// A spot only counts as safe for respawning when ground extends this far
    /// around the player, so you never reappear right on a cliff lip.
    /// </summary>
    public const float SafeGroundMargin = 10f;

    /// <summary>Shortest time between two swings or plantings.</summary>
    public const float UseCooldown = 0.35f;
    /// <summary>How far in front of the player a tool or seed reaches, in pixels.</summary>
    public const float UseReach = 12f;
    /// <summary>Days from planting an acorn to a full tree.</summary>
    public const double AcornGrowDays = 1.0;

    /// <summary>Length of one full day and night cycle.</summary>
    public const float DayLengthSeconds = 8f * 60f;
}
