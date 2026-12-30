using System;
using System.Collections.Generic;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Furniture (0.2.4): lying down on a Simple Cot.</summary>
public static partial class ItemUse
{
    /// <summary>Why a player can't lie down on the cot in cell (q, r, level), or null if they can.</summary>
    public static string? SleepProblem(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> others)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't lie down now.";
        if (!world.Edits.BlockAt(q, r, level).IsCot()) return "There is no cot there.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > SimConfig.SleepReach || MathF.Abs(level - s.Z) > 1.5f) return "That cot is too far away.";
        foreach (var o in others)
            if (o.Mode == PlayerMode.Sleeping && PlayerSim.CotUnder(world, o) is { } taken && taken.Q == q && taken.R == r && taken.Level == level)
                return "Someone is already asleep on that cot.";
        return null;
    }

    /// <summary>
    /// Host: the player lies down on the cot in cell (q, r, level), on their back along it with their head at its
    /// back end. Returns false if they can't (see <see cref="SleepProblem"/>).
    /// </summary>
    public static bool Sleep(IslandWorld world, ref PlayerState s, int q, int r, int level, IEnumerable<PlayerState> others)
    {
        if (SleepProblem(world, s, q, r, level, others) != null) return false;
        var (cx, cy) = Hex.Center(q, r);
        var (ax, ay) = IslandWorld.CotAxisVector(world.Edits.BlockAt(q, r, level).CotAxis());
        s.Mode = PlayerMode.Sleeping;
        s.X = cx; s.Y = cy;
        s.Z = level + world.Edits.RiseAt(q, r, level) + IslandWorld.CotTop;
        s.VZ = 0;
        s.OnGround = true;
        s.Crouched = false;
        s.Sprinting = false;
        s.FaceX = -ax; s.FaceY = -ay;   // toward the head
        // The cot you sleep on is where you come back when you die (Miller, 0.2.4).
        s.HasSpawn = true; s.SpawnQ = q; s.SpawnR = r; s.SpawnLevel = level;
        return true;
    }

    /// <summary>
    /// When sleepers wake (Miller, 0.5.1: "If used during the day, it will take you to the next dusk, if used at night,
    /// to the next dawn"). Day runs from dawn up to dusk; from dusk round to dawn is night.
    /// </summary>
    public static float WakeTime(float timeOfDay)
    {
        timeOfDay -= MathF.Floor(timeOfDay);
        return timeOfDay >= SimConfig.DawnTime && timeOfDay < SimConfig.DuskTime ? SimConfig.DuskTime : SimConfig.DawnTime;
    }

    /// <summary>How far the clock must run on, as a fraction of a day, for the sleepers to wake: never more than half a day.</summary>
    public static float UntilWake(float timeOfDay)
    {
        float d = WakeTime(timeOfDay) - timeOfDay;
        return d - MathF.Floor(d);
    }

    /// <summary>Are enough players asleep to sleep the night away? At least one, and at least half of everyone (Miller, 0.2.4).</summary>
    public static bool EnoughAsleep(int sleeping, int players) => sleeping > 0 && sleeping * 2 >= players;
}
