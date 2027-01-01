using System;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.Sim;

/// <summary>
/// The talents of the Drifter tree (Miller, 0.4.1). Values go over the network and into saves: only append.
/// </summary>
public enum Talent : byte
{
    Acclimation = 0,
    MightOfArms = 1,
    Conditioning = 2,
    Handiness = 3,
    HatchetSpecialist = 4,
    Fortitude = 5,
    Craftiness = 6,
    FleetOfFoot = 7,
}

/// <summary>Where a talent's button sits on the carved glyph of the Drifter.</summary>
public enum GlyphSpot : byte { Head, LeftArm, Torso, RightArm, Hatchet, Torch, Legs }

/// <summary>One talent: its name, tier, what it needs first, and what each rank gives.</summary>
public sealed record TalentDef(Talent Id, string Name, int Tier, GlyphSpot Spot, string PerRank, string? AtMax = null, Talent? Needs = null);

/// <summary>The trees a player has (Miller, 0.4.1): the Drifter now; a class at level 10 and a specialization at 20 later.</summary>
public enum TalentTreeKind : byte { Drifter, Class, Specialization }

/// <summary>A player's class (Miller, 0.4.1). Everyone starts a Drifter; the classes chosen at level 10 come later.</summary>
public enum PlayerClass : byte { Drifter }

public static class PlayerClasses
{
    public static string Name(PlayerClass c) => c switch { PlayerClass.Drifter => "Drifter", _ => c.ToString() };
}

/// <summary>
/// The Drifter talent tree (Miller, 0.4.1). Every level above the first gives one point. A point buys a rank in a
/// talent; each talent has five. Tier 0 is open from the start; tier N needs 5 x N points already spent in the tree,
/// and the tier 2 talents also need the talent under them at 5/5.
/// </summary>
public static class TalentTree
{
    public const int MaxRank = 5;
    public const int PointsPerTier = 5;
    public const int ClassLevel = 10, SpecializationLevel = 20;

    public static readonly TalentDef[] Drifter =
    {
        new(Talent.Acclimation, "Acclimation", 0, GlyphSpot.Head, "+10 max health"),
        new(Talent.MightOfArms, "Might of Arms", 1, GlyphSpot.LeftArm, "+5% damage"),
        new(Talent.Conditioning, "Conditioning", 1, GlyphSpot.Torso, "+10 max health", "Wear medium armor without penalty"),
        new(Talent.Handiness, "Handiness", 1, GlyphSpot.RightArm, "+5% tool speed"),
        new(Talent.HatchetSpecialist, "Hatchet Specialist", 2, GlyphSpot.Hatchet, "Hatchets and axes deal 5% more damage, and chop and swing 5% faster", Needs: Talent.MightOfArms),
        new(Talent.Fortitude, "Fortitude", 2, GlyphSpot.Torso, "+20 max health", "Wear heavy armor without penalty", Talent.Conditioning),
        new(Talent.Craftiness, "Craftiness", 2, GlyphSpot.Torch, "+20% chance to craft double of anything that is not equipment", Needs: Talent.Handiness),
        new(Talent.FleetOfFoot, "Fleet of Foot", 3, GlyphSpot.Legs, "+10% movement speed"),
    };

    public static TalentDef Get(Talent t) => Drifter[(int)t];
    public static bool Exists(byte t) => t < Drifter.Length;

    /// <summary>Points it takes, already spent in the tree, to open a tier.</summary>
    public static int TierNeeds(int tier) => tier * PointsPerTier;

    /// <summary>Points a level gives in all: one for each level above the first.</summary>
    public static int PointsAt(int level) => Math.Max(0, level - 1);

    public static int FreePoints(in PlayerState s) => Math.Max(0, PointsAt(s.Level) - s.Talents.Spent);

    /// <summary>Why this player cannot put a point in this talent now, or null when they can.</summary>
    public static string? Problem(in PlayerState s, Talent t)
    {
        var def = Get(t);
        if (s.Talents[t] >= MaxRank) return "Already at its highest rank.";
        if (s.Talents.Spent < TierNeeds(def.Tier)) return $"Tier {def.Tier} needs {TierNeeds(def.Tier)} points spent in the tree.";
        if (def.Needs is { } need && s.Talents[need] < MaxRank) return $"Needs {Get(need).Name} at {MaxRank}/{MaxRank}.";
        if (FreePoints(s) <= 0) return "No talent points left. Each level gives one.";
        return null;
    }

    /// <summary>Puts a point in a talent if the rules allow it. Health talents raise health with the maximum.</summary>
    public static bool Learn(ref PlayerState s, Talent t)
    {
        if (Problem(s, t) != null) return false;
        int before = s.MaxHealth;
        s.Talents = s.Talents.With(t, s.Talents[t] + 1);
        if (s.Mode != PlayerMode.Dead) s.Health += s.MaxHealth - before;
        return true;
    }
}

/// <summary>A player's rank in each talent, one byte each, packed so <see cref="PlayerState"/> stays a plain struct.</summary>
public readonly record struct TalentRanks(ulong Bits)
{
    public int this[Talent t] => (int)((Bits >> ((int)t * 8)) & 0xFF);

    public TalentRanks With(Talent t, int rank)
    {
        int shift = (int)t * 8;
        ulong b = (Bits & ~(0xFFUL << shift)) | ((ulong)Math.Clamp(rank, 0, TalentTree.MaxRank) << shift);
        return new TalentRanks(b);
    }

    public int Spent
    {
        get { int n = 0; for (int i = 0; i < TalentTree.Drifter.Length; i++) n += this[(Talent)i]; return n; }
    }

    public bool Any => Bits != 0;

    /// <summary>Max health the talents add.</summary>
    public int Health => 10 * this[Talent.Acclimation] + 10 * this[Talent.Conditioning] + 20 * this[Talent.Fortitude];

    static bool IsHatchet(ItemId item) => ItemCatalog.Find(item)?.Tool == ToolKind.Axe;

    /// <summary>A swing's damage with this item: +5% a rank of Might of Arms, and with a hatchet +5% a rank of Hatchet Specialist.</summary>
    public int Damage(ItemId item, int baseDamage)
    {
        float bonus = 0.05f * this[Talent.MightOfArms] + (IsHatchet(item) ? 0.05f * this[Talent.HatchetSpecialist] : 0f);
        return (int)MathF.Round(baseDamage * (1f + bonus), MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// How much quicker uses of this item come: a tool +5% a rank of Handiness, a hatchet another 5% a rank of
    /// Hatchet Specialist (for chopping and swinging both). 1 for anything else.
    /// </summary>
    public float UseSpeed(ItemId item)
    {
        if (ItemCatalog.Find(item) is not { } def) return 1f;
        float bonus = 0f;
        if (def.Category == ItemCategory.Tool && def is not WearableItem) bonus += 0.05f * this[Talent.Handiness];
        if (def.Tool == ToolKind.Axe) bonus += 0.05f * this[Talent.HatchetSpecialist];
        return 1f + bonus;
    }

    /// <summary>Walking speed: +10% a rank of Fleet of Foot.</summary>
    public float SpeedFactor => 1f + 0.1f * this[Talent.FleetOfFoot];

    /// <summary>The chance that one craft of an item that is not equipment makes double: 20% a rank of Craftiness.</summary>
    public float DoubleCraftChance(ItemId output) =>
        ItemCatalog.Find(output) is { } def && def is not WearableItem && !def.IsHandEquipment ? 0.2f * this[Talent.Craftiness] : 0f;

    /// <summary>Armour of this class is worn without penalty: light always, medium with Conditioning 5/5, heavy with Fortitude 5/5.</summary>
    public bool CanWear(ArmorClass c) => c switch
    {
        ArmorClass.Light => true,
        ArmorClass.Medium => this[Talent.Conditioning] >= TalentTree.MaxRank,
        _ => this[Talent.Fortitude] >= TalentTree.MaxRank,
    };
}
