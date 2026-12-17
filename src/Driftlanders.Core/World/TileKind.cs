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
}

public static class TileKindExtensions
{
    /// <summary>True for any tile a player can stand on.</summary>
    public static bool IsGround(this TileKind kind) => kind != TileKind.Sky;

    /// <summary>Grass of any look: where trees grow.</summary>
    public static bool IsGrass(this TileKind kind) => kind is TileKind.Grass or TileKind.GrassDark or TileKind.Flowers;

    /// <summary>Soft ground a shovel digs.</summary>
    public static bool IsSoil(this TileKind kind) => kind.IsGrass() || kind is TileKind.Dirt or TileKind.Gravel or TileKind.TilledSoil;

    /// <summary>Rock a pickaxe digs.</summary>
    public static bool IsRock(this TileKind kind) => kind is TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre or TileKind.Marble;
}
