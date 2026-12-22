using System.Linq;
using System.Collections.Generic;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.World;

/// <summary>
/// A type of block (0.3): the facts and the rules that every placed block of that type shares. There is one
/// object for each type, however many are placed; the world itself keeps only a <see cref="BlockKind"/> byte
/// in each cell, and <see cref="BlockCatalog.Find"/> gets from that byte to the type.
///
/// A block that can be turned is one type with several kinds, one for each way it faces: <see cref="TurnOf"/>
/// and <see cref="Turned"/> go between the two. Each family of block is a class of its own below.
/// </summary>
public abstract class BlockType
{
    protected BlockType(string name, ItemId item, IReadOnlyList<BlockKind> kinds)
    {
        Name = name;
        Item = item;
        Kinds = kinds;
    }

    public string Name { get; }

    /// <summary>The item it comes back as when knocked loose (and is placed from), or None.</summary>
    public ItemId Item { get; }

    /// <summary>The numbers this type is saved as: one for each way it can be turned (or hung).</summary>
    public IReadOnlyList<BlockKind> Kinds { get; }

    /// <summary>The first of its kinds: the one to name the type by.</summary>
    public BlockKind Kind => Kinds[0];

    /// <summary>How it sits in its cell.</summary>
    public abstract BlockForm Form { get; }

    /// <summary>Tool hits to knock it loose.</summary>
    public int Hits { get; init; } = 1;

    /// <summary>Instead of coming back whole it breaks into some <see cref="Pieces"/> of this item and some <see cref="Rocks"/>.</summary>
    public ItemId BreaksInto { get; init; } = ItemId.None;
    /// <summary>The fewest and the most of what it breaks into.</summary>
    public (int Least, int Most) Pieces { get; init; } = (1, 3);
    /// <summary>The fewest and the most rocks that come out with what it breaks into.</summary>
    public (int Least, int Most) Rocks { get; init; } = (1, 3);
    /// <summary>Something more that now and then comes out with what it breaks into (0.4.4).</summary>
    public BonusDrop? Bonus { get; init; }

    /// <summary>The only kind of tool that breaks it (0.4.4: a pickaxe for a Fero Node); None if any will do.</summary>
    public ToolKind OnlyWith { get; init; } = ToolKind.None;

    /// <summary>Does a tool of this kind knock it loose, as far as the kind of tool goes?</summary>
    public bool GivesWayTo(ToolKind tool) => OnlyWith == ToolKind.None || OnlyWith == tool;

    public BlockLight Light { get; init; } = BlockLight.None;

    /// <summary>How far its post reaches from the hex's centre, in world pixels (what matters for a Core Block).</summary>
    public float Radius { get; init; } = 5f;

    /// <summary>What it is made of: that settles which tool takes it back (a pickaxe for stone, a hatchet for oak).</summary>
    public BuildMaterial Material { get; init; } = BuildMaterial.Oak;

    /// <summary>Built of stone or marble (0.2.4, marble 0.3.3): a pickaxe takes it back.</summary>
    public bool Stone => Material.TakenWith == Driftlanders.Core.Items.ToolKind.Pickaxe;

    readonly HitSound? _sound;

    /// <summary>What it sounds like when hit or put down: that of what it is made of, unless its family or its own line says otherwise.</summary>
    public HitSound Sound { get => _sound ?? FamilySound; init => _sound = value; }

    /// <summary>The sound for this family of block when a type doesn't name its own.</summary>
    protected virtual HitSound FamilySound => Material.Sound;

    /// <summary>How many ways it can be turned.</summary>
    public virtual int Turns => Kinds.Count;

    /// <summary>Which way this kind of it is turned, 0 to <see cref="Turns"/> - 1; -1 if the kind isn't one of its own.</summary>
    public virtual int TurnOf(BlockKind kind)
    {
        for (int i = 0; i < Turns; i++) if (Kinds[i] == kind) return i;
        return -1;
    }

    /// <summary>The kind of it turned that way. Turns wrap round, either way.</summary>
    public virtual BlockKind Turned(int turn) => Kinds[(turn % Turns + Turns) % Turns];

    public override string ToString() => Name;

    /// <summary>The kinds numbered on from <paramref name="first"/>: a block turned <paramref name="count"/> ways has that many values in a row.</summary>
    protected static BlockKind[] Run(BlockKind first, int count)
    {
        var kinds = new BlockKind[count];
        for (int i = 0; i < count; i++) kinds[i] = (BlockKind)((int)first + i);
        return kinds;
    }
}

/// <summary>
/// A Core Block (Miller's word, 0.2.4, for logs, beams, pillars and posts as a kind): fills its hex one level
/// high; it stops you, holds you up, and other things rest on it.
/// </summary>
public sealed class CoreBlock : BlockType
{
    public CoreBlock(string name, ItemId item, BlockKind kind) : base(name, item, new[] { kind }) { }
    public override BlockForm Form => BlockForm.Solid;
}

/// <summary>
/// A floor a whole hex wide, a quarter level thick (0.4.1): you stand on it and walk under it. Two kinds: the first fills
/// the top quarter of a cell and is kept in the cell above (its top is that cell's floor, as platforms always were);
/// the low one lies on the bottom of its own cell.
/// </summary>
public sealed class PlatformBlock : BlockType
{
    public PlatformBlock(string name, ItemId item, BlockKind kind, BlockKind low) : base(name, item, new[] { kind, low }) { Low = low; }
    public override BlockForm Form => BlockForm.Platform;
    /// <summary>The kind lying on the bottom of its own cell.</summary>
    public BlockKind Low { get; }
}

/// <summary>
/// A flight of stairs in its cell, turned six ways: turn N climbs toward Hex.Neighbors[N]. Since 0.3 (Miller) the flight
/// is a rectangle, from the side of the hex it starts at to the side opposite, as wide as a side of the hex
/// (see IslandWorld.StairSpot). A railed one has a fence rail along each long side that you can't walk through.
/// </summary>
public sealed class StairBlock : BlockType
{
    /// <param name="first">The first of the six kinds climbing toward the neighbours.</param>
    /// <param name="east">The first of the two climbing due east and due west (0.3).</param>
    public StairBlock(string name, ItemId item, BlockKind first, BlockKind east) : base(name, item, Run(first, 6).Concat(Run(east, 2)).ToArray()) { }
    public override BlockForm Form => BlockForm.Stairs;
    /// <summary>A rail along each side (0.3): stops you walking off, or on, sideways; you can jump onto it or over it.</summary>
    public bool Railed { get; init; }
}

/// <summary>
/// A torch: standing on what is under its cell, hung like a sconce on the side of the solid cell next door
/// (six ways), or hung on a side of the Core Block in its own cell (six ways). Thirteen kinds in all.
/// </summary>
public sealed class TorchBlock : BlockType
{
    readonly BlockKind _side0, _on0;

    public TorchBlock(string name, ItemId item, BlockKind standing, BlockKind side0, BlockKind on0)
        : base(name, item, Join(standing, Run(side0, 6), Run(on0, 6)))
    {
        _side0 = side0;
        _on0 = on0;
    }

    public override BlockForm Form => BlockForm.Torch;
    protected override HitSound FamilySound => HitSound.None;

    /// <summary>What it hangs on: -1 for the cell under it, else the neighbour (0 to 5) whose side it is fixed to.</summary>
    public int MountOf(BlockKind kind) => kind >= _side0 && kind < _side0 + 6 ? kind - _side0 : -1;

    /// <summary>For one hung on the block in its own cell: which of that block's sides (0 to 5). Else -1.</summary>
    public int FaceOf(BlockKind kind) => kind >= _on0 && kind < _on0 + 6 ? kind - _on0 : -1;

    /// <summary>The torch fixed to the side of the neighbour in direction <paramref name="dir"/> (0 to 5).</summary>
    public BlockKind OnSideOf(int dir) => (BlockKind)((int)_side0 + dir);

    /// <summary>The torch hung on side <paramref name="face"/> (0 to 5) of the block in its own cell.</summary>
    public BlockKind On(int face) => (BlockKind)((int)_on0 + face);

    static BlockKind[] Join(BlockKind standing, BlockKind[] sides, BlockKind[] ons)
    {
        var all = new List<BlockKind> { standing };
        all.AddRange(sides);
        all.AddRange(ons);
        return all.ToArray();
    }
}

/// <summary>
/// Furniture (0.2.4): something low that stands on the floor of its cell. It takes the cell for itself; its top
/// is a little step you can stand on, and nothing rests on it. Most furniture looks the same end for end, so it
/// turns three ways (Miller: the standard for furniture); something the same all round turns one way.
/// </summary>
public abstract class FurnitureBlock : BlockType
{
    /// <param name="fourth">For furniture turned three ways, its fourth way (0.3): long side north to south. Turn 3.</param>
    protected FurnitureBlock(string name, ItemId item, BlockKind first, int turns, BlockKind? fourth = null)
        : base(name, item, fourth is { } f ? Run(first, turns).Append(f).ToArray() : Run(first, turns)) { }
    public override BlockForm Form => BlockForm.Furniture;

    /// <summary>Half its length along its long side and half its width across it, in world pixels.</summary>
    public float HalfLength { get; init; } = IslandWorld.CotHalfLength;
    public float HalfWidth { get; init; } = IslandWorld.CotHalfWidth;

    /// <summary>How high its top is above the floor it stands on, in levels.</summary>
    public float Top { get; init; } = IslandWorld.CotTop;

    /// <summary>Round, the same all ways: its footprint is a circle of radius <see cref="HalfLength"/>.</summary>
    public bool Round { get; init; }

    /// <summary>Is a point this far (world pixels) from the centre of one of these, turned as <paramref name="kind"/> is, over it?</summary>
    public bool Covers(BlockKind kind, float dx, float dy)
    {
        if (Round) return dx * dx + dy * dy <= HalfLength * HalfLength;
        var (ax, ay) = IslandWorld.CotAxisVector(TurnOf(kind));
        float along = dx * ax + dy * ay, across = -dx * ay + dy * ax;
        return System.MathF.Abs(along) <= HalfLength && System.MathF.Abs(across) <= HalfWidth;
    }
}

/// <summary>A bed: press E on it to sleep until dawn, and it becomes where you come back to.</summary>
public sealed class CotBlock : FurnitureBlock
{
    public CotBlock(string name, ItemId item, BlockKind first, int turns, BlockKind? fourth = null) : base(name, item, first, turns, fourth) { }
}

/// <summary>Furniture that only stands there to be looked at (0.4.2: the Aetherium Brazier): no sleeping on it, no crafting at it.</summary>
public sealed class OrnamentBlock : FurnitureBlock
{
    public OrnamentBlock(string name, ItemId item, BlockKind first, int turns) : base(name, item, first, turns) { }
}

/// <summary>Furniture that is a crafting station: recipes that need its station can be made near it.</summary>
public sealed class StationBlock : FurnitureBlock
{
    public StationBlock(string name, ItemId item, CraftStation station, BlockKind first, int turns, BlockKind? fourth = null) : base(name, item, first, turns, fourth) => Station = station;
    public CraftStation Station { get; }
}

/// <summary>
/// Something a block now and then breaks into besides the usual (0.4.4): the chance of one, and of two. Where there is
/// more than one item it can be, each is as likely as the others.
/// </summary>
public sealed record BonusDrop(float One, float Two, params ItemId[] Items);

/// <summary>
/// A ladder (0.4.4) hanging in its cell against the side of the solid cell next door, six ways: turn N hangs against
/// Hex.Neighbors[N]. One hangs from another over it too. You walk through it; pushing toward what it hangs on climbs it.
/// </summary>
public sealed class LadderBlock : BlockType
{
    public LadderBlock(string name, ItemId item, BlockKind first) : base(name, item, Run(first, 6)) { }
    public override BlockForm Form => BlockForm.Ladder;
    protected override HitSound FamilySound => HitSound.None;
}

/// <summary>A small thing lying on what is under it. You walk through it, and it comes away when its support goes.</summary>
public class LooseBlock : BlockType
{
    public LooseBlock(string name, ItemId item, params BlockKind[] kinds) : base(name, item, kinds) { }
    public override BlockForm Form => BlockForm.Loose;
    protected override HitSound FamilySound => HitSound.None;
}

/// <summary>A loose thing that grows in the ground.</summary>
public sealed class PlantBlock : LooseBlock
{
    public PlantBlock(string name, ItemId item, BlockKind kind) : base(name, item, kind) { }
}
