namespace Driftlanders.Core.World;

public enum TileKind : byte
{
    Sky = 0,
    Grass,
    /// <summary>Lush Grass (0.2.3; was just a darker look of grass): tall grass grows back on it.</summary>
    GrassDark,
    Flowers,
    Dirt,
    Stone,
    // Values are saved and sent over the network: only append.
    Gravel,
    /// <summary>Stone with fiery orange ore in it. Glows in the dark.</summary>
    IncendiumOre,
    /// <summary>Stone with rusty iron ore in it.</summary>
    FeroOre,
    /// <summary>The bottom layer of every island. Nothing breaks it yet.</summary>
    Aetherroot,
    /// <summary>Tilled Soil (Miller, 0.3.1): dirt or grass worked with a hoe into ridges. Grub Root Seeds grow only in it.</summary>
    TilledSoil,
    /// <summary>Marble (Miller, 0.3.3): white stone veined grey, found in Rocky islands. A pickaxe digs it.</summary>
    Marble,
    /// <summary>Fertile Tilled Soil (Miller, 0.3.3): tilled soil worked with Fertilizer, darker and richer. Crops grow 50% faster in it.</summary>
    FertileTilledSoil,
    /// <summary>Aetherite (Miller, 0.4.2): marble-like stone veined pale blue and gold. Never generated; nothing breaks it yet.</summary>
    Aetherite,
    /// <summary>Oathstone (Miller, 0.5.1) as ground, a kind for each finish: polished, squared bricks, hex bricks, cobbles. Never generated; nothing breaks it.</summary>
    OathPolished, OathBrick, OathHex, OathCobble,
    /// <summary>Basalt (Miller, 0.5.1): dark stone standing in many-sided columns, like the Giant's Causeway. A pickaxe digs it. Not generated yet.</summary>
    Basalt,
}

public static class TileKindExtensions
{
    /// <summary>True for any tile a player can stand on.</summary>
    public static bool IsGround(this TileKind kind) => kind != TileKind.Sky;

    /// <summary>Grass of any look: where trees grow.</summary>
    public static bool IsGrass(this TileKind kind) => kind is TileKind.Grass or TileKind.GrassDark or TileKind.Flowers;

    /// <summary>Soft ground a shovel digs.</summary>
    public static bool IsSoil(this TileKind kind) => kind.IsGrass() || kind is TileKind.Dirt or TileKind.Gravel or TileKind.TilledSoil or TileKind.FertileTilledSoil;

    /// <summary>Worked with a hoe: where Grub Root Seeds grow (plain or fertile).</summary>
    public static bool IsTilled(this TileKind kind) => kind is TileKind.TilledSoil or TileKind.FertileTilledSoil;

    /// <summary>For Oathstone ground: its finish, 1 to 4 (see <see cref="BuildMaterial.Oath"/>). Else 0.</summary>
    public static int Oath(this TileKind kind) => kind is >= TileKind.OathPolished and <= TileKind.OathCobble ? kind - TileKind.OathPolished + 1 : 0;

    /// <summary>Rock a pickaxe digs.</summary>
    public static bool IsRock(this TileKind kind) => kind is TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre or TileKind.Marble or TileKind.Basalt;
}
