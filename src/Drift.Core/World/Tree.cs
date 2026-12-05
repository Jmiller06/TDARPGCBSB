namespace Drift.Core.World;

public enum TreeSize : byte { Small = 0, Medium = 1, Tall = 2 }

/// <summary>
/// One tree, standing on a tile. Positions are world pixels of the trunk's
/// base, which is jittered inside the tile so rows of trees don't line up.
/// </summary>
public readonly record struct Tree(int TileX, int TileY, float X, float Y, TreeSize Size)
{
    /// <summary>Trunk collision radius in world pixels.</summary>
    public const float TrunkRadius = 4f;
}
