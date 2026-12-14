using System.Collections.Generic;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.World;

/// <summary>Kinds of placeable block. Values are saved and sent over the network: only append, never renumber.</summary>
public enum BlockKind : byte
{
    None = 0, OakLog = 1, OakBeam = 2,
    /// <summary>A torch standing on whatever is under its cell.</summary>
    Torch = 3,
    /// <summary>A torch hung like a sconce on the side of the solid cell next door, toward Hex.Neighbors[0] to [5].</summary>
    TorchSide0 = 4, TorchSide1 = 5, TorchSide2 = 6, TorchSide3 = 7, TorchSide4 = 8, TorchSide5 = 9,
    /// <summary>A loose rock lying on the ground: grown by the seed here and there, or put down by a player.</summary>
    Rock = 10,
    /// <summary>A lump of stone on the surface with Incendium in it. Only the seed grows these.</summary>
    IncendiumNode = 11,
    /// <summary>A flat floor of planks across the bottom of its cell: level with the top of whatever is under or beside it.</summary>
    OakPlatform = 12,
    /// <summary>
    /// A torch hung on a log or beam, kept in that block's own cell: on its side toward
    /// Hex.Neighbors[0] to [5]. (On the side of the ground a hung torch is a TorchSide in the cell next door.)
    /// </summary>
    TorchOn0 = 13, TorchOn1 = 14, TorchOn2 = 15, TorchOn3 = 16, TorchOn4 = 17, TorchOn5 = 18,
    /// <summary>A tuft of tall grass the seed grows on grassy ground. Chop it for Fiber.</summary>
    TallGrass = 19,
    /// <summary>A slim post of sticks: solid like a log, but thinner, so it takes up less room.</summary>
    OakPost = 20,
    /// <summary>
    /// Oak Stairs (0.2.3): a flight filling its cell that climbs one level toward Hex.Neighbors[0] to [5],
    /// from the floor of the cell at the far edge to the top of it at that neighbour's edge.
    /// </summary>
    OakStairs0 = 21, OakStairs1 = 22, OakStairs2 = 23, OakStairs3 = 24, OakStairs4 = 25, OakStairs5 = 26,
    /// <summary>
    /// A Simple Cot (Furniture, 0.2.4): a low bed of sticks and woven fiber lying across its cell, turned one of
    /// three ways (its long side 0, 60 or 120 degrees round from world east). Press E on it to sleep.
    /// </summary>
    SimpleCot0 = 27, SimpleCot1 = 28, SimpleCot2 = 29,
    /// <summary>A Workbench (Furniture and a crafting station, 0.2.4), turned one of three ways like a cot.</summary>
    Workbench0 = 30, Workbench1 = 31, Workbench2 = 32,
    /// <summary>A Stone Pillar (0.2.4): a smooth stone column, solid like a beam.</summary>
    StonePillar = 33,
    /// <summary>A Stone Platform (0.2.4): a flat floor of stone slabs, like an Oak Platform.</summary>
    StonePlatform = 34,
    /// <summary>A Stone Stair Block (0.2.4): like an Oak Stair Block, climbing toward Hex.Neighbors[0] to [5].</summary>
    StoneStairs0 = 35, StoneStairs1 = 36, StoneStairs2 = 37, StoneStairs3 = 38, StoneStairs4 = 39, StoneStairs5 = 40,
    /// <summary>A Masonry Slab (Furniture and a crafting station, 0.2.4), turned one of three ways.</summary>
    MasonrySlab0 = 41, MasonrySlab1 = 42, MasonrySlab2 = 43,
    /// <summary>A Stone Kiln (Furniture and a crafting station, 0.2.4): six-sided and the same all round, so it has one way.</summary>
    StoneKiln = 44,
    /// <summary>A Grub Root (0.2.4): a small white tuber with a leafy top, growing in dirt. Any tool pops it out; Sporks root them up and eat them.</summary>
    GrubRoot = 45,
    /// <summary>Grub Root Seeds planted in dirt: a sprout that becomes a full Grub Root after a day.</summary>
    GrubSprout = 46,
}

/// <summary>How a block sits in its cell.</summary>
public enum BlockForm : byte
{
    /// <summary>
    /// A Core Block (Miller's word, 0.2.4, for logs, beams, pillars and posts as a kind): fills its hex one level high;
    /// it stops you, holds you up, and other things rest on it.
    /// </summary>
    Solid,
    /// <summary>A small thing lying on what is under it. You walk through it, and it comes away when its support goes.</summary>
    Loose,
    /// <summary>Loose, and either standing on what is under it or hung on the side of the cell next door.</summary>
    Torch,
    /// <summary>
    /// A thin floor a whole hex wide, lying across the bottom of its cell. You stand on it and
    /// can't pass up or down through it, but it takes up no room: you walk under it where there is height to.
    /// </summary>
    Platform,
    /// <summary>A slope you walk up and down (see <see cref="BlockKind.OakStairs0"/>). It never stops you: your feet ride up it.</summary>
    Stairs,
    /// <summary>
    /// Furniture (0.2.4): something low that stands on the floor of its cell. It takes the cell for itself; its top
    /// is a little step you can stand on, and nothing rests on it.
    /// </summary>
    Furniture,
}

/// <summary>What a block gives off in the dark.</summary>
public enum BlockLight : byte
{
    None,
    /// <summary>A small pool of its own colour.</summary>
    Glow,
    /// <summary>Lights the ground around it.</summary>
    Lamp,
}

/// <summary>
/// The facts about one kind of block that the rules and the drawing go by.
/// </summary>
/// <param name="Item">The item it comes back as when knocked loose (and is placed from), or None.</param>
/// <param name="Hits">Tool hits to knock it loose.</param>
/// <param name="BreaksInto">Instead of coming back whole it breaks into 1 to 3 of this item and (with <paramref name="BreaksRocks"/>) 1 to 3 rocks.</param>
/// <param name="Radius">For a solid block: how far its post reaches from the hex's centre, in world pixels.</param>
/// <param name="Stone">Built of stone (0.2.4): a pickaxe takes it back, not a hatchet.</param>
public sealed record BlockDef(BlockKind Kind, string Name, BlockForm Form, ItemId Item = ItemId.None, int Hits = 1,
    ItemId BreaksInto = ItemId.None, BlockLight Light = BlockLight.None, bool BreaksRocks = true, float Radius = 5f, bool Stone = false);

/// <summary>
/// The block catalogue. To add a block: append a value to <see cref="BlockKind"/>,
/// add its line here, give its item a line in ItemCatalog (with Places set to
/// it), and give it a picture in the game's Art.
/// </summary>
public static class BlockCatalog
{
    static readonly Dictionary<BlockKind, BlockDef> Defs = Build(
        new(BlockKind.OakLog, "Oak Log", BlockForm.Solid, ItemId.OakLog),
        new(BlockKind.OakBeam, "Oak Beam", BlockForm.Solid, ItemId.OakBeam),
        new(BlockKind.Torch, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide0, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide1, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide2, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide3, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide4, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchSide5, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.Rock, "Rock", BlockForm.Loose, ItemId.Rock),
        new(BlockKind.IncendiumNode, "Incendium Node", BlockForm.Loose, Hits: 3, BreaksInto: ItemId.Incendium, Light: BlockLight.Glow),
        new(BlockKind.OakPlatform, "Oak Platform", BlockForm.Platform, ItemId.OakPlatform),
        new(BlockKind.TorchOn0, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchOn1, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchOn2, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchOn3, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchOn4, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TorchOn5, "Torch", BlockForm.Torch, ItemId.Torch, Light: BlockLight.Lamp),
        new(BlockKind.TallGrass, "Tall Grass", BlockForm.Loose, BreaksInto: ItemId.Fiber, BreaksRocks: false),
        new(BlockKind.OakPost, "Oak Post", BlockForm.Solid, ItemId.OakPost, Radius: 2.5f),
        new(BlockKind.OakStairs0, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.OakStairs1, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.OakStairs2, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.OakStairs3, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.OakStairs4, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.OakStairs5, "Oak Stair Block", BlockForm.Stairs, ItemId.OakStairs),
        new(BlockKind.SimpleCot0, "Simple Cot", BlockForm.Furniture, ItemId.SimpleCot),
        new(BlockKind.SimpleCot1, "Simple Cot", BlockForm.Furniture, ItemId.SimpleCot),
        new(BlockKind.SimpleCot2, "Simple Cot", BlockForm.Furniture, ItemId.SimpleCot),
        new(BlockKind.Workbench0, "Workbench", BlockForm.Furniture, ItemId.Workbench),
        new(BlockKind.Workbench1, "Workbench", BlockForm.Furniture, ItemId.Workbench),
        new(BlockKind.Workbench2, "Workbench", BlockForm.Furniture, ItemId.Workbench),
        new(BlockKind.StonePillar, "Stone Pillar", BlockForm.Solid, ItemId.StonePillar, Stone: true),
        new(BlockKind.StonePlatform, "Stone Platform", BlockForm.Platform, ItemId.StonePlatform, Stone: true),
        new(BlockKind.StoneStairs0, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.StoneStairs1, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.StoneStairs2, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.StoneStairs3, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.StoneStairs4, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.StoneStairs5, "Stone Stair Block", BlockForm.Stairs, ItemId.StoneStairs, Stone: true),
        new(BlockKind.MasonrySlab0, "Masonry Slab", BlockForm.Furniture, ItemId.MasonrySlab, Stone: true),
        new(BlockKind.MasonrySlab1, "Masonry Slab", BlockForm.Furniture, ItemId.MasonrySlab, Stone: true),
        new(BlockKind.MasonrySlab2, "Masonry Slab", BlockForm.Furniture, ItemId.MasonrySlab, Stone: true),
        new(BlockKind.StoneKiln, "Stone Kiln", BlockForm.Furniture, ItemId.StoneKiln, Stone: true),
        new(BlockKind.GrubRoot, "Grub Root", BlockForm.Loose, ItemId.GrubRoot),
        new(BlockKind.GrubSprout, "Grub Root Sprout", BlockForm.Loose, ItemId.GrubRootSeeds));

    static Dictionary<BlockKind, BlockDef> Build(params BlockDef[] defs)
    {
        var d = new Dictionary<BlockKind, BlockDef>();
        foreach (var def in defs) d[def.Kind] = def;
        return d;
    }

    /// <summary>The facts about a block, or null for None and for values this version doesn't know.</summary>
    public static BlockDef? Find(BlockKind kind) => Defs.GetValueOrDefault(kind);

    public static BlockDef Get(BlockKind kind) => Defs[kind];
    public static IEnumerable<BlockDef> All => Defs.Values;
}

public static class BlockKindExtensions
{
    /// <summary>Does this block stop you and hold you up? A torch doesn't.</summary>
    public static bool IsSolid(this BlockKind kind) => BlockCatalog.Find(kind)?.Form == BlockForm.Solid;

    /// <summary>Small things that lie or hang on something else and come away when it goes: torches, rocks, ore nodes.</summary>
    public static bool IsLoose(this BlockKind kind) => BlockCatalog.Find(kind) is { Form: BlockForm.Loose or BlockForm.Torch };

    /// <summary>A thin floor across the bottom of its cell (see <see cref="BlockForm.Platform"/>).</summary>
    public static bool IsPlatform(this BlockKind kind) => BlockCatalog.Find(kind)?.Form == BlockForm.Platform;

    /// <summary>A loose thing that just lies there (a rock, an ore node), not a torch.</summary>
    public static bool LiesLoose(this BlockKind kind) => BlockCatalog.Find(kind)?.Form == BlockForm.Loose;

    public static bool IsTorch(this BlockKind kind) => BlockCatalog.Find(kind)?.Form == BlockForm.Torch;

    /// <summary>What a torch hangs on: -1 for the cell under it, else the neighbour (0 to 5) whose side it is fixed to.</summary>
    public static int TorchMount(this BlockKind kind) => kind is >= BlockKind.TorchSide0 and <= BlockKind.TorchSide5 ? kind - BlockKind.TorchSide0 : -1;

    /// <summary>For a torch hung on the block in its own cell: which of that block's sides (0 to 5) it is on. Else -1.</summary>
    public static int TorchFace(this BlockKind kind) => kind is >= BlockKind.TorchOn0 and <= BlockKind.TorchOn5 ? kind - BlockKind.TorchOn0 : -1;

    public static bool IsStairs(this BlockKind kind) => kind is >= BlockKind.OakStairs0 and <= BlockKind.OakStairs5 or >= BlockKind.StoneStairs0 and <= BlockKind.StoneStairs5;

    public static bool IsStoneStairs(this BlockKind kind) => kind is >= BlockKind.StoneStairs0 and <= BlockKind.StoneStairs5;

    /// <summary>For stairs: the neighbour (0 to 5) they climb toward. Else -1.</summary>
    public static int StairDir(this BlockKind kind) => kind.IsStoneStairs() ? kind - BlockKind.StoneStairs0 : kind.IsStairs() ? kind - BlockKind.OakStairs0 : -1;

    /// <summary>The oak stairs that climb toward neighbour <paramref name="dir"/> (0 to 5).</summary>
    public static BlockKind Stairs(int dir) => (BlockKind)((int)BlockKind.OakStairs0 + ((dir % 6) + 6) % 6);

    /// <summary>Stairs of the same make as <paramref name="any"/> (oak or stone), climbing toward neighbour <paramref name="dir"/>.</summary>
    public static BlockKind Stairs(BlockKind any, int dir) =>
        (BlockKind)((int)(any.IsStoneStairs() ? BlockKind.StoneStairs0 : BlockKind.OakStairs0) + ((dir % 6) + 6) % 6);

    /// <summary>Made of stone: a pickaxe takes it back (0.2.4).</summary>
    public static bool IsStone(this BlockKind kind) => BlockCatalog.Find(kind)?.Stone == true;

    public static bool IsFurniture(this BlockKind kind) => BlockCatalog.Find(kind)?.Form == BlockForm.Furniture;

    public static bool IsCot(this BlockKind kind) => kind is >= BlockKind.SimpleCot0 and <= BlockKind.SimpleCot2;

    public static bool IsWorkbench(this BlockKind kind) => kind is >= BlockKind.Workbench0 and <= BlockKind.Workbench2;

    public static bool IsMasonrySlab(this BlockKind kind) => kind is >= BlockKind.MasonrySlab0 and <= BlockKind.MasonrySlab2;

    /// <summary>How many ways a piece of furniture can be turned: three, or one for the kiln, which is the same all round.</summary>
    public static int FurnitureTurns(this BlockKind kind) => kind == BlockKind.StoneKiln ? 1 : 3;

    /// <summary>
    /// Furniture comes in three positions (Miller, 0.2.4: the standard for furniture): the first of a piece's three
    /// kinds. None for anything that isn't furniture.
    /// </summary>
    public static BlockKind FurnitureBase(this BlockKind kind) =>
        kind.IsCot() ? BlockKind.SimpleCot0 : kind.IsWorkbench() ? BlockKind.Workbench0 : kind.IsMasonrySlab() ? BlockKind.MasonrySlab0
        : kind == BlockKind.StoneKiln ? BlockKind.StoneKiln : BlockKind.None;

    /// <summary>For furniture: which way its long side runs, 0 to 2 (0, 60 or 120 degrees round from world east). Else -1.</summary>
    public static int FurnitureAxis(this BlockKind kind) => kind.FurnitureBase() is var b && b != BlockKind.None ? kind - b : -1;

    /// <summary>For a cot: which way its long side runs (see <see cref="FurnitureAxis"/>). Else -1.</summary>
    public static int CotAxis(this BlockKind kind) => kind.IsCot() ? kind.FurnitureAxis() : -1;

    /// <summary>
    /// A piece of furniture (any of its kinds) turned <paramref name="turn"/> sixths of a turn: it looks the same end
    /// for end, so only three ways differ. None for anything that isn't furniture.
    /// </summary>
    public static BlockKind Furniture(BlockKind any, int turn) =>
        any.FurnitureBase() is var b && b != BlockKind.None ? (BlockKind)((int)b + ((turn % b.FurnitureTurns()) + b.FurnitureTurns()) % b.FurnitureTurns()) : BlockKind.None;

    /// <summary>The cot turned <paramref name="turn"/> sixths of a turn.</summary>
    public static BlockKind Cot(int turn) => Furniture(BlockKind.SimpleCot0, turn);

    /// <summary>The crafting station a block is, if any.</summary>
    public static CraftStation StationOf(this BlockKind kind) => kind.IsWorkbench() ? CraftStation.Workbench
        : kind.IsMasonrySlab() ? CraftStation.MasonrySlab : kind == BlockKind.StoneKiln ? CraftStation.Kiln : CraftStation.None;

    /// <summary>The block that is that crafting station (the first of its ways).</summary>
    public static BlockKind StationBlock(CraftStation station) => station switch
    {
        CraftStation.Workbench => BlockKind.Workbench0, CraftStation.MasonrySlab => BlockKind.MasonrySlab0,
        CraftStation.Kiln => BlockKind.StoneKiln, _ => BlockKind.None,
    };

    /// <summary>The torch hung on side <paramref name="face"/> (0 to 5) of the block in its own cell.</summary>
    public static BlockKind TorchOn(int face) => (BlockKind)((int)BlockKind.TorchOn0 + face);

    /// <summary>The torch fixed to the side of the neighbour in direction <paramref name="dir"/> (0 to 5).</summary>
    public static BlockKind SideTorch(int dir) => (BlockKind)((int)BlockKind.TorchSide0 + dir);
}
