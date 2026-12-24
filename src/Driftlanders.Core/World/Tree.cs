namespace Driftlanders.Core.World;

public enum TreeSize : byte { Small = 0, Medium = 1, Tall = 2 }

/// <summary>What kind of tree: saved with planted ones (only append).</summary>
public enum TreeKind : byte
{
    Oak = 0,
    /// <summary>Maple (Miller, 0.4.4): grows in the Woodlands. Its wood is richer and darker than oak.</summary>
    Maple = 1,
    /// <summary>Pine (Miller, 0.4.4): a triangular tree of the Woodlands. Its wood is paler and less saturated than oak.</summary>
    Pine = 2,
}

public static class TreeKindExtensions
{
    /// <summary>The log a tree of this kind falls into.</summary>
    public static Items.ItemId Log(this TreeKind kind) => kind switch { TreeKind.Maple => Items.ItemId.MapleLog, TreeKind.Pine => Items.ItemId.PineLog, _ => Items.ItemId.OakLog };
    /// <summary>The seed a tree of this kind drops and grows from.</summary>
    public static Items.ItemId Seed(this TreeKind kind) => kind switch { TreeKind.Maple => Items.ItemId.MapleSeed, TreeKind.Pine => Items.ItemId.Pinecone, _ => Items.ItemId.OakAcorn };
}

/// <summary>
/// One tree, standing on a hex (Q, R). X and Y are world
/// pixels of the trunk's base, jittered inside the hex so trees don't line up.
/// </summary>
public readonly record struct Tree(int Q, int R, float X, float Y, TreeSize Size, TreeKind Kind = TreeKind.Oak)
{
    /// <summary>Trunk collision radius in world pixels (3 since 0.3.3, was 4: Miller found Grablins catching on trees).</summary>
    public const float TrunkRadius = 3f;
}
