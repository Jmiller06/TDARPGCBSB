using System.Collections.Generic;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.World;

/// <summary>What something sounds like when a tool hits it.</summary>
public enum HitSound : byte { None, Wood, Stone }

/// <summary>
/// What a built thing is made of (0.3): Oak or Stone. Blocks, walls and floors each carry one, and it settles
/// what is the same for everything of that make: the tool that takes it back, the sound it makes, the floor
/// item its boards come up as. A new make (Fero, brick, glass) is one more line here.
/// </summary>
public sealed class BuildMaterial
{
    public static readonly BuildMaterial Oak = new("Oak", ToolKind.Axe, "hatchet", HitSound.Wood, ItemId.OakFloor);
    public static readonly BuildMaterial Stone = new("Stone", ToolKind.Pickaxe, "pickaxe", HitSound.Stone, ItemId.StoneFloor);
    /// <summary>Marble (Miller, 0.3.3): built like stone and taken back the same way, white.</summary>
    public static readonly BuildMaterial Marble = new("Marble", ToolKind.Pickaxe, "pickaxe", HitSound.Stone, ItemId.MarbleFloor);

    /// <summary>
    /// Aetherite (Miller, 0.4.2): indestructible for now. No tool takes it back, and there is no Aetherite floor, so it is
    /// left out of <see cref="All"/>.
    /// </summary>
    public static readonly BuildMaterial Aetherite = new("Aetherite", ToolKind.None, "nothing", HitSound.Stone, ItemId.None);

    /// <summary>Cosmium (Miller, 0.4.2): a dark purple alloy full of stars, laid as platforms and floors. Indestructible.</summary>
    public static readonly BuildMaterial Cosmium = new("Cosmium", ToolKind.None, "nothing", HitSound.Stone, ItemId.CosmiumFloor);

    /// <summary>Every make that has a floor item (Aetherite has none, so it isn't listed).</summary>
    public static IReadOnlyList<BuildMaterial> All { get; } = new[] { Oak, Stone, Marble, Cosmium };

    /// <summary>Nothing breaks what is made of it (a tool striking it only makes it shimmer).</summary>
    public bool Unbreakable => TakenWith == ToolKind.None;

    BuildMaterial(string name, ToolKind takenWith, string toolName, HitSound sound, ItemId floor)
    {
        Name = name;
        TakenWith = takenWith;
        ToolName = toolName;
        Sound = sound;
        Floor = floor;
    }

    public string Name { get; }

    /// <summary>The kind of tool that takes back what is built of it.</summary>
    public ToolKind TakenWith { get; }

    /// <summary>What players call that tool.</summary>
    public string ToolName { get; }

    public HitSound Sound { get; }

    /// <summary>The floor item made of it: what its floor pieces are laid from and come up as.</summary>
    public ItemId Floor { get; }

    /// <summary>The make a kind of tool takes back, or null for a tool that takes back nothing built.</summary>
    public static BuildMaterial? TakenBy(ToolKind tool)
    {
        foreach (var m in All) if (m.TakenWith == tool && !m.Unbreakable) return m;
        return null;
    }

    /// <summary>The make of a floor item, or null for anything else.</summary>
    public static BuildMaterial? OfFloor(ItemId item)
    {
        foreach (var m in All) if (m.Floor == item) return m;
        return null;
    }

    public override string ToString() => Name;
}
