namespace Drift.Core.World;

public enum TreeSize : byte { Small = 0, Medium = 1, Tall = 2 }

/// <summary>
/// One tree, standing on a hex (TileX, TileY = q, r). X and Y are world
/// pixels of the trunk's base, jittered inside the hex so trees don't line up.
/// </summary>
public readonly record struct Tree(int TileX, int TileY, float X, float Y, TreeSize Size)
{
    /// <summary>Trunk collision radius in world pixels.</summary>
    public const float TrunkRadius = 4f;
}
