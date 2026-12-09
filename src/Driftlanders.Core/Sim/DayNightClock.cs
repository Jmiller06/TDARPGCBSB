using System;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Time of day in the Drift. There is no sun to place, only how bright the
/// upper sky is, so the whole cycle boils down to one brightness value.
/// TimeOfDay runs 0..1: 0 is midnight, 0.25 dawn, 0.5 noon, 0.75 dusk.
/// </summary>
public sealed class DayNightClock
{
    public float TimeOfDay { get; set; }

    /// <summary>
    /// Days since the world began, counting the time of day as the fraction.
    /// Used for things that take days, like an acorn growing.
    /// </summary>
    public double TotalDays { get; set; }

    public DayNightClock(float startTime = 0.30f) { TimeOfDay = startTime; TotalDays = startTime; }

    public void Advance(float seconds)
    {
        TotalDays += seconds / SimConfig.DayLengthSeconds;
        TimeOfDay += seconds / SimConfig.DayLengthSeconds;
        TimeOfDay -= MathF.Floor(TimeOfDay);
    }

    /// <summary>0 = starless night, 1 = broad daylight.</summary>
    public float SkyBrightness => BrightnessAt(TimeOfDay);

    public static float BrightnessAt(float t)
    {
        t -= MathF.Floor(t);
        // Full daylight from 0.30 to 0.70, full dark from 0.85 to 0.15,
        // with smooth dawn and dusk in between.
        if (t >= 0.30f && t <= 0.70f) return 1f;
        if (t >= 0.85f || t <= 0.15f) return 0f;
        float u = t < 0.5f ? (t - 0.15f) / 0.15f : (0.85f - t) / 0.15f;
        return u * u * (3f - 2f * u);
    }

    public bool IsNight => SkyBrightness < 0.2f;

    /// <summary>Clock-face time like "06:30", for the HUD.</summary>
    public string ClockText
    {
        get
        {
            int minutes = (int)(TimeOfDay * 24f * 60f) % (24 * 60);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }
    }
}
