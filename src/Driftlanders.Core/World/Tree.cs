namespace Driftlanders.Core.World;

public enum TreeSize : byte { Small = 0, Medium = 1, Tall = 2 }

/// <summary>
/// One tree, standing on a hex (Q, R). X and Y are world
/// pixels of the trunk's base, jittered inside the hex so trees don't line up.
/// </summary>
public readonly record struct Tree(int Q, int R, float X, float Y, TreeSize Size)
{
    /// <summary>Trunk collision radius in world pixels (3 since 0.3.3, was 4: Miller found Grablins catching on trees).</summary>
    public const float TrunkRadius = 3f;
}
