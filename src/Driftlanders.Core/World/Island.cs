namespace Driftlanders.Core.World;

/// <summary>
/// One floating land mass. Positions are in island-layout units. CellX and CellY name it: the cell it stands in, or
/// for an island bigger than a cell the first cell of the block it has to itself; the starting island's neighbours
/// carry 100 and up. Every island is one <see cref="Biome"/> (Miller, 0.3.3).
/// </summary>
public readonly record struct Island(int CellX, int CellY, float CenterX, float CenterY, float Radius, Biome Biome = Biome.SkyMeadows)
{
    /// <summary>
    /// Miller's sizes (0.3.3): the starting island is Medium and its neighbours Tiny; Small lies between; Large is
    /// twice a Medium across, Huge twice a Large.
    /// </summary>
    public IslandSize Size => Radius switch
    {
        < 12f => IslandSize.Tiny,
        < 30f => IslandSize.Small,
        < 70f => IslandSize.Medium,
        < 140f => IslandSize.Large,
        _ => IslandSize.Huge,
    };
}

public enum IslandSize { Tiny, Small, Medium, Large, Huge }

/// <summary>What an island is like (Miller, 0.3.3): one biome to an island, for now.</summary>
public enum Biome : byte
{
    /// <summary>Grass, lush grass, flowers and oak groves: the starting island and its neighbours.</summary>
    SkyMeadows = 0,
    /// <summary>Bare stone, gravel and a little dirt, no grass and no trees; marble in the rock.</summary>
    Rocky = 1,
    /// <summary>Woodlands (Miller, 0.4.4): thick woods, mostly maple, over a lot of lush grass; deep soil and only a thin layer of rock.</summary>
    Woodlands = 2,
}

public static class BiomeExtensions
{
    public static string DisplayName(this Biome biome) => biome switch
    {
        Biome.Rocky => "Rocky",
        Biome.Woodlands => "Woodlands",
        _ => "Sky Meadows",
    };
}
