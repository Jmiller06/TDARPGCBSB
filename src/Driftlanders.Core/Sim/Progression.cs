using System;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Experience and levels (Miller, 0.3.2). Everyone starts at level 1 with no experience. Level 2 takes 10 XP, and
/// each level after takes 25% more than the one before (rounded to whole points: 10, 13, 16, 20, 24, ...). Each level
/// above the first adds one point of maximum health. Creatures are worth: Spork 1, Night Grablin 2, Stone Hermit 3, Doom Dropper 5.
/// A player's experience is one running total (<see cref="PlayerState.Xp"/>); the level comes from it.
/// </summary>
public static class Progression
{
    public const int FirstLevelXp = 10;
    public const float Growth = 1.25f;
    /// <summary>Levels stop here (far beyond anything reachable), so the sums stay in range.</summary>
    public const int MaxLevel = 999;

    /// <summary>XP it takes to go from this level to the next.</summary>
    public static int XpToNext(int level) => (int)Math.Round(FirstLevelXp * Math.Pow(Growth, Math.Max(0, level - 1)), MidpointRounding.AwayFromZero);

    /// <summary>The level a running total of XP makes, and how far into that level it is, out of how much.</summary>
    public static (int Level, int Into, int Need) Progress(int xp)
    {
        int level = 1;
        xp = Math.Max(0, xp);
        while (level < MaxLevel)
        {
            int need = XpToNext(level);
            if (xp < need) return (level, xp, need);
            xp -= need;
            level++;
        }
        return (level, 0, XpToNext(level));
    }

    public static int LevelOf(int xp) => Progress(xp).Level;

    /// <summary>Maximum health at a level: the base, plus one for each level above the first.</summary>
    public static int MaxHealthAt(int level) => SimConfig.MaxHealth + Math.Max(0, level - 1);

    /// <summary>What killing one of these is worth.</summary>
    public static int XpFor(MobKind kind) => kind switch
    {
        MobKind.Spork => 1,
        MobKind.Grablin => 2,
        MobKind.StoneHermit => 3,
        MobKind.DoomDropper => 5,
        _ => 0,
    };

    /// <summary>
    /// Gives a player experience. Each level gained raises their maximum health by one, and their health with it.
    /// Returns how many levels they went up.
    /// </summary>
    public static int Award(ref PlayerState s, int xp)
    {
        if (xp <= 0) return 0;
        int before = s.Level;
        s.Xp = (int)Math.Min(int.MaxValue, (long)s.Xp + xp);
        int gained = s.Level - before;
        if (gained > 0 && s.Mode != PlayerMode.Dead) s.Health += gained;
        return gained;
    }
}
