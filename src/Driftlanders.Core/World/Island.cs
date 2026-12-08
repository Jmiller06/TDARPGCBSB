namespace Driftlanders.Core.World;

/// <summary>One floating land mass. Positions are in tiles.</summary>
public readonly record struct Island(int CellX, int CellY, float CenterX, float CenterY, float Radius)
{
    public IslandSize Size => Radius switch
    {
        < 6f => IslandSize.Tiny,
        < 11f => IslandSize.Small,
        < 17f => IslandSize.Medium,
        _ => IslandSize.Large,
    };
}

public enum IslandSize { Tiny, Small, Medium, Large }
