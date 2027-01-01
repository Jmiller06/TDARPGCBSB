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
/// <summary>The woods things are built of (0.4.4): saved and sent with wall stairs, doors and floors (only append).</summary>
public enum Wood : byte { Oak = 0, Maple = 1, Pine = 2 }

public sealed class BuildMaterial
{
    public static readonly BuildMaterial Oak = new("Oak", ToolKind.Axe, "hatchet or axe", HitSound.Wood, ItemId.OakFloor, ItemId.OakFloorA);
    public static readonly BuildMaterial Stone = new("Stone", ToolKind.Pickaxe, "pickaxe", HitSound.Stone, ItemId.StoneFloor, ItemId.StoneFloorA);
    /// <summary>Marble (Miller, 0.3.3): built like stone and taken back the same way, white.</summary>
    public static readonly BuildMaterial Marble = new("Marble", ToolKind.Pickaxe, "pickaxe", HitSound.Stone, ItemId.MarbleFloor, ItemId.MarbleFloorA);

    /// <summary>Maple and Pine (Miller, 0.4.4): every oak building piece again, in the Woodlands' woods. A hatchet takes them back.</summary>
    public static readonly BuildMaterial Maple = new("Maple", ToolKind.Axe, "hatchet or axe", HitSound.Wood, ItemId.MapleFloor, ItemId.MapleFloorA) { Wood = Wood.Maple };
    public static readonly BuildMaterial Pine = new("Pine", ToolKind.Axe, "hatchet or axe", HitSound.Wood, ItemId.PineFloor, ItemId.PineFloorA) { Wood = Wood.Pine };

    /// <summary>Which wood it is (oak for everything that is not maple or pine).</summary>
    public Wood Wood { get; private init; }

    /// <summary>The make that is this wood.</summary>
    public static BuildMaterial Of(Wood wood) => wood == Wood.Maple ? Maple : wood == Wood.Pine ? Pine : Oak;

    /// <summary>
    /// Aetherite (Miller, 0.4.2): indestructible for now. No tool takes it back, and there is no Aetherite floor, so it is
    /// left out of <see cref="All"/>.
    /// </summary>
    public static readonly BuildMaterial Aetherite = new("Aetherite", ToolKind.None, "nothing", HitSound.Stone, ItemId.None, ItemId.None);

    /// <summary>Cosmium (Miller, 0.4.2): a dark purple alloy full of stars, laid as platforms and floors. Indestructible.</summary>
    public static readonly BuildMaterial Cosmium = new("Cosmium", ToolKind.None, "nothing", HitSound.Stone, ItemId.CosmiumFloor, ItemId.CosmiumFloorA);

    /// <summary>
    /// Oathstone (Miller, 0.5.1): "the Aetheric Stone of the Taurians", crushed basalt bound with Amber Camphor resin and
    /// infused with earth aetherite: near black, veined with glowing amber. Intact, it "cannot be destroyed by normal
    /// means". Four finishes, each a make of its own: polished smooth, squared bricks, hex bricks, and looser cobbles.
    /// </summary>
    public static readonly BuildMaterial OathPolished = Oathstone(1, "Polished Oathstone", "polished smooth", ItemId.OathPolishedFloor);
    public static readonly BuildMaterial OathBrick = Oathstone(2, "Oathstone Brick", "laid in squared bricks", ItemId.OathBrickFloor);
    public static readonly BuildMaterial OathHex = Oathstone(3, "Oathstone Hex Brick", "laid in six-sided bricks", ItemId.OathHexFloor);
    public static readonly BuildMaterial OathCobble = Oathstone(4, "Cobbled Oathstone", "loosely cobbled", ItemId.OathCobbleFloor);

    static BuildMaterial Oathstone(int finish, string name, string look, ItemId floor) =>
        new(name, ToolKind.None, "nothing", HitSound.Stone, floor, floor + 1) { Oath = finish, FloorCode = finish, Look = look };

    /// <summary>The Oathstone finishes, in order: <see cref="Oath"/> 1 to 4.</summary>
    public static IReadOnlyList<BuildMaterial> Oathstones { get; } = new[] { OathPolished, OathBrick, OathHex, OathCobble };

    /// <summary>Which Oathstone finish it is, 1 to 4, or 0 for anything else. Saved with floors: only append.</summary>
    public int Oath { get; private init; }

    /// <summary>For Oathstone: how its finish reads in an item's description.</summary>
    public string Look { get; private init; } = "";

    /// <summary>Basalt (Miller, 0.5.1): built like stone and marble and taken back the same way, dark.</summary>
    public static readonly BuildMaterial Basalt = new("Basalt", ToolKind.Pickaxe, "pickaxe", HitSound.Stone, ItemId.BasaltFloor, ItemId.BasaltFloorA) { FloorCode = 5 };

    /// <summary>
    /// What a floor of it carries in bits 3 to 5 of a PlaceFloor's Peer (0.5.1): 1 to 4 the Oathstone finishes, 5 Basalt;
    /// 0 for the makes that came before, which are told apart their own older ways. Saved: only append.
    /// </summary>
    public int FloorCode { get; private init; }

    /// <summary>The make with that floor code, or null.</summary>
    public static BuildMaterial? OfFloorCode(int code)
    {
        if (code > 0) foreach (var m in All) if (m.FloorCode == code) return m;
        return null;
    }

    /// <summary>Every make that has a floor item (Aetherite has none, so it isn't listed).</summary>
    public static IReadOnlyList<BuildMaterial> All { get; } = new[] { Oak, Stone, Marble, Cosmium, Maple, Pine, OathPolished, OathBrick, OathHex, OathCobble, Basalt };

    /// <summary>Nothing breaks what is made of it (a tool striking it only makes it shimmer).</summary>
    public bool Unbreakable => TakenWith == ToolKind.None;

    BuildMaterial(string name, ToolKind takenWith, string toolName, HitSound sound, ItemId floor, ItemId floorA)
    {
        FloorA = floorA;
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

    /// <summary>The floor item made of it, Floor B (kites): what its kite pieces are laid from and come up as.</summary>
    public ItemId Floor { get; }

    /// <summary>Its Floor A (0.4.2, triangles).</summary>
    public ItemId FloorA { get; }

    /// <summary>The floor item of it cut this way.</summary>
    public ItemId FloorOf(FloorShape shape) => shape == FloorShape.Triangle ? FloorA : Floor;

    /// <summary>The make a kind of tool takes back, or null for a tool that takes back nothing built.</summary>
    public static BuildMaterial? TakenBy(ToolKind tool)
    {
        foreach (var m in All) if (m.TakenWith == tool && !m.Unbreakable) return m;
        return null;
    }

    /// <summary>The make of a floor item, or null for anything else.</summary>
    public static BuildMaterial? OfFloor(ItemId item)
    {
        foreach (var m in All) if (m.Floor == item || m.FloorA == item) return m;
        return null;
    }

    public override string ToString() => Name;
}
