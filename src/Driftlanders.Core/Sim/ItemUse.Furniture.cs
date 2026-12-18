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

    /// <summary>How far the clock must run on, as a fraction of a day, to reach the next dawn. A whole day when it is dawn now.</summary>
    public static float UntilDawn(float timeOfDay)
    {
        float d = SimConfig.DawnTime - timeOfDay;
        d -= MathF.Floor(d);
        return d < 0.0005f ? 1f : d;
    }

    /// <summary>Are enough players asleep to sleep the night away? At least one, and at least half of everyone (Miller, 0.2.4).</summary>
    public static bool EnoughAsleep(int sleeping, int players) => sleeping > 0 && sleeping * 2 >= players;
}
