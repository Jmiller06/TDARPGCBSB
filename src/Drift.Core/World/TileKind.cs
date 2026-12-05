namespace Drift.Core.World;

public enum TileKind : byte
{
    Sky = 0,
    Grass,
    GrassDark,
    Flowers,
    Dirt,
    Stone,
}

public static class TileKindExtensions
{
    /// <summary>True for any tile a player can stand on.</summary>
    public static bool IsGround(this TileKind kind) => kind != TileKind.Sky;
}
