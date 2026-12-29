namespace Driftlanders.Core.Sim;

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

    /// <summary>Downward pull, in levels per second squared.</summary>
    public const float Gravity = 32f;
    /// <summary>Jump take-off speed. Peaks at v^2 / 2g = 1.3 levels: a little over one block.</summary>
    public const float JumpVelocity = 9.12f;
    /// <summary>Ledges up to this many levels can be walked up without jumping.</summary>
    public const float StepUp = 0.3f;
    /// <summary>
    /// While walking (feet on something), you step straight up onto anything
    /// next to you that's no more than this much higher: one block.
    /// </summary>
    public const float WalkStepUp = 1f;
    /// <summary>On a ladder (0.4.4): how fast you climb and how fast you slide down when you let go, in levels a second, and the step you can take off it onto a ledge.</summary>
    public const float ClimbSpeed = 3.2f, LadderSlide = 4f, LadderStepUp = 0.75f;
    /// <summary>Over open sky, how far below level 0 you drop before the fall into the clouds starts.</summary>
    public const float SkyDropLevels = 1.5f;
    /// <summary>How many hexes away, and how many levels up or down, you can place a block.</summary>
    public const int PlaceRange = 3;
    /// <summary>How many hexes around you your view reaches underground: the cut-away in front of you goes this far.</summary>
    public const int ViewRadius = 5;
    /// <summary>How tall a player is, in levels: fits under a two-block gap, not a one-block one.</summary>
    public const float BodyHeight = 1.6f;
    /// <summary>Crouched (Ctrl held), how tall a player is: fits through a one-block gap (Miller, 0.2.2).</summary>
    public const float CrouchHeight = 0.9f;
    /// <summary>Sprinting (Shift held) is this much faster than walking, so jumps carry further too (Miller: about 50%).</summary>
    public const float SprintFactor = 1.5f;
    /// <summary>Crouched, you move at this fraction of walking speed (Miller: 50% slower).</summary>
    public const float CrouchFactor = 0.5f;

    /// <summary>Shortest time between two swings or plantings.</summary>
    public const float UseCooldown = 0.35f;
    /// <summary>How far in front of the player a tool or seed reaches, in pixels.</summary>
    public const float UseReach = 12f;
    /// <summary>Tool hits to dig out a cell of soil, of stone, and of ore.</summary>
    public const int SoilHits = 3, RockHits = 5, OreHits = 6;
    /// <summary>Days from planting an acorn to a full tree.</summary>
    public const double AcornGrowDays = 1.0;
    /// <summary>How long tall grass takes to grow back on Lush Grass once its cell is clear.</summary>
    public const double LushRegrowDays = 0.5;

    /// <summary>
    /// Grass spreading onto dirt (Miller, 0.3.1): once a minute, each bare dirt top beside grass has this chance, for each
    /// grass top beside it, of turning to grass. Only ground within GrassSpreadRadius hexes of a player is looked at.
    /// </summary>
    public const float GrassSpreadChance = 0.16f;
    public const int GrassSpreadTicks = TicksPerSecond * 60, GrassSpreadRadius = 24;
    /// <summary>The chance each broken node on a Rocky island has of being back, every midnight (Miller, 0.4.4).</summary>
    public const double NodeRegrowChance = 0.16;
    /// <summary>Days from planting Grub Root Seeds to a full Grub Root (Miller, 0.2.4).</summary>
    public const double GrubGrowDays = 1.0;

    /// <summary>Length of one full day and night cycle.</summary>
    public const float DayLengthSeconds = 24f * 60f;

    /// <summary>Time of day sleepers wake at: dawn (0.2.4).</summary>
    public const float DawnTime = 0.25f;
    /// <summary>Time of day a sleeper who lay down by day wakes at: dusk (Miller, 0.5.1).</summary>
    public const float DuskTime = 0.75f;
    /// <summary>Seconds the screen takes to fade out once enough players are asleep, before the night is skipped.</summary>
    public const float SleepFadeSeconds = 2.5f;
    /// <summary>How far from a cot (in hexes) you can lie down on it.</summary>
    public const int SleepReach = 2;
}
