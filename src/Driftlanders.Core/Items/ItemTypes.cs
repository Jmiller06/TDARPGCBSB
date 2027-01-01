using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Items;

/// <summary>Where and by whom an item is being used: the face the player picked, and who else is about.</summary>
/// <param name="DiggingOut">Buried under gravel with a digging tool in hand: reach doesn't count, only digging does.</param>
public readonly record struct UseTarget(IslandWorld World, PlayerState Player, Pick Pick, IEnumerable<PlayerState> Players, bool DiggingOut);

/// <summary>What the host needs to carry a use out: the user's inventory, the time, who they are, and where the edits go.</summary>
public readonly record struct UseAction(Inventory Inventory, double NowDays, int Peer, List<EditOp> Edits);

/// <summary>
/// A kind of item (0.3): its facts, and what using it does. There is one object for each kind; inventories
/// hold <see cref="ItemId"/> numbers and counts, and <see cref="ItemCatalog.Get"/> gets from a number to its item.
///
/// Each family of item is a class of its own below. A family answers two questions about a face a player has
/// picked: <see cref="WouldActAt"/> (asked by everyone, to colour the selection) and <see cref="UseAt"/> (run
/// by the host). Both come from the same object, so the preview and the rules can't drift apart.
/// </summary>
public abstract class Item
{
    protected Item(ItemId id, string name, string description)
    {
        Id = id;
        Name = name;
        Description = description;
    }

    public ItemId Id { get; }
    public string Name { get; }
    public string Description { get; }

    /// <summary>The inventory filter group it is listed under.</summary>
    public virtual ItemCategory Category => ItemCategory.Material;

    /// <summary>It can be put down in the world (a block, a wall, a floor, or a seed in the ground).</summary>
    public virtual bool IsPlaceable => false;

    /// <summary>Using it eats or drinks it, and it is gone.</summary>
    public virtual bool IsConsumable => false;

    /// <summary>The block this item puts down when used on a hex, or None.</summary>
    public virtual BlockKind Places => BlockKind.None;

    /// <summary>The kind of ground this item puts back on top of the ground, or Sky for none.</summary>
    public virtual TileKind Fills => TileKind.Sky;

    /// <summary>What dragging it out puts down (0.5.2).</summary>
    public virtual DragShape Drags => DragShape.None;

    /// <summary>What kind of tool it is, if any.</summary>
    public virtual ToolKind Tool => ToolKind.None;

    /// <summary>How fast a tool works: 1.2 swings 20% more often than 1.</summary>
    public float Speed { get; init; } = 1f;
    /// <summary>Seconds between uses, where an item sets its own (a hoe, 0.3.1); otherwise it comes from Speed.</summary>
    public float? Cooldown { get; init; }

    /// <summary>Health a swing of it takes off a creature; 0 for something that is no weapon.</summary>
    public int Damage { get; init; }

    /// <summary>Equipment for a hand (Miller, 0.4.1: the Torch): it shows in the hand it is in, and a torch there gives light.</summary>
    public bool HandEquipment { get; init; }

    /// <summary>Goes in a hand slot and shows there: tagged hand equipment, or any tool (Miller, 0.4.1: tools are equipment too).</summary>
    public bool IsHandEquipment => HandEquipment || (Category == ItemCategory.Tool && this is not WearableItem);

    /// <summary>The class of material it belongs to (0.3.3), which recipes may ask for in its place; None for most.</summary>
    public MaterialClass Class { get; init; }

    /// <summary>Health you get back by consuming one.</summary>
    public virtual int Heals => 0;

    /// <summary>Would using it on the picked face do something? The face is already known to be in reach.</summary>
    public virtual bool WouldActAt(in UseTarget t) => false;

    /// <summary>Host: use it on the picked face (already known to be in reach, and the item to be in the inventory).</summary>
    public virtual UseResult UseAt(in UseTarget t, in UseAction a) => default;

    /// <summary>Host: use it with nothing picked, on whatever the player faces.</summary>
    public virtual UseResult UseFacing(IslandWorld world, in PlayerState s, in UseAction a) => default;

    public override string ToString() => Name;
}

/// <summary>Something that is only ever an ingredient or a keepsake: planks, sticks, ore, ingots.</summary>
public sealed class MaterialItem : Item
{
    public MaterialItem(ItemId id, string name, string description) : base(id, name, description) { }
}

/// <summary>Food: hold it and click or press E to eat it and get health back.</summary>
public sealed class ConsumableItem : Item
{
    public ConsumableItem(ItemId id, string name, string description, int heals) : base(id, name, description) => Heals = heals;
    public override bool IsConsumable => true;
    public override int Heals { get; }
}

// ---------------------------------------------------------------- tools

/// <summary>
/// A tool. Any tool knocks a loose thing (a torch, a rock, an ore node) off what it is on, but for the few that only
/// one kind breaks (a Fero Node); past that each kind of tool has its own work.
/// </summary>
public abstract class ToolItem : Item
{
    protected ToolItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ItemCategory Category => ItemCategory.Tool;

    /// <summary>What it takes back of the things players build: oak for a hatchet, stone for a pickaxe, nothing for a shovel.</summary>
    public BuildMaterial? TakesBack => BuildMaterial.TakenBy(Tool);

    public sealed override bool WouldActAt(in UseTarget t) =>
        !t.Pick.IsWall && ItemUse.Picked(t.World, t.Pick) is var kind && kind.IsLoose() ? BlockCatalog.Get(kind).GivesWayTo(Tool) || t.DiggingOut && WouldWorkAt(t)
            : WouldWorkAt(t) || !t.DiggingOut && (ItemUse.StrikesUnbreakable(t.World, t.Pick) || ItemUse.TooHardFor(t.World, Id, t.Pick));

    public sealed override UseResult UseAt(in UseTarget t, in UseAction a)
    {
        // (A hoe on crops in tilled soil works the soil under them instead, 0.3.3.)
        if (!t.DiggingOut && !t.Pick.IsWall && ItemUse.Picked(t.World, t.Pick).IsLoose() && !(Tool == ToolKind.Hoe && ItemUse.CanTill(t.World, t.Pick)))
        {
            var kind = ItemUse.Picked(t.World, t.Pick);
            if (!BlockCatalog.Get(kind).GivesWayTo(Tool)) return default;
            if (kind.HidesHermit() && ItemUse.WakeHermit(t.World, t.Pick.Q, t.Pick.R, t.Pick.Level, kind, Damage, a.Peer, a.Edits)) return new UseResult(UseOutcome.DugHit, t.Pick.Q, t.Pick.R);
            return ItemUse.TakeBlock(t.World, t.Pick.Q, t.Pick.R, t.Pick.Level, a.Inventory, a.Edits, a.Peer);
        }
        var done = WorkAt(t, a);
        // Struck something nothing breaks (Miller, 0.4.2): it shimmers blue, so you can see it will never give.
        if (done.Outcome == UseOutcome.Nothing && !t.DiggingOut && (ItemUse.StrikesUnbreakable(t.World, t.Pick) || ItemUse.TooHardFor(t.World, Id, t.Pick)))
        {
            a.Edits.Add(new EditOp(EditKind.Shimmer, t.Pick.Q, t.Pick.R, Peer: a.Peer, Level: t.Pick.Level));
            return new UseResult(UseOutcome.Shimmered, t.Pick.Q, t.Pick.R);
        }
        return done;
    }

    /// <summary>Would this kind of tool's own work do something at the picked face?</summary>
    protected abstract bool WouldWorkAt(in UseTarget t);

    /// <summary>Host: this kind of tool's own work at the picked face.</summary>
    protected abstract UseResult WorkAt(in UseTarget t, in UseAction a);
}

/// <summary>A hatchet: chops down trees and takes back what is built of oak.</summary>
public sealed class AxeItem : ToolItem
{
    public AxeItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ToolKind Tool => ToolKind.Axe;

    protected override bool WouldWorkAt(in UseTarget t) =>
        ItemUse.TakesPlaced(t.World, t.Pick, TakesBack) || (ItemUse.IsGroundTop(t.World, t.Pick) && t.World.TreeAt(t.Pick.Q, t.Pick.R) != null);

    protected override UseResult WorkAt(in UseTarget t, in UseAction a)
    {
        var (world, p) = (t.World, t.Pick);
        if (p.IsWall && world.Edits.WallStairAt(p.Q, p.R, p.WallDir, p.Level) is { } flight) return ItemUse.TakeWallStairs(world, flight, a.Edits);   // the stairs first, then the wall
        if (ItemUse.TakesPlaced(world, p, TakesBack)) return ItemUse.TakeBack(world, p, a.Inventory, a.Edits, a.Peer, TakesBack!);
        if (p.IsWall || ItemUse.Picked(world, p) != BlockKind.None) return default;   // stone: a hatchet can't
        if (ItemUse.IsGroundTop(world, p) && world.TreeAt(p.Q, p.R) is { } tree) return ItemUse.Fell(world, tree, a.Inventory, a.Peer, a.Edits);
        return default;
    }

    public override UseResult UseFacing(IslandWorld world, in PlayerState s, in UseAction a) => ItemUse.Chop(world, s, a.Inventory, a.Peer, a.Edits);
}

/// <summary>A tool that digs the ground out: a shovel for soil, a pickaxe for rock.</summary>
public abstract class DiggingToolItem : ToolItem
{
    protected DiggingToolItem(ItemId id, string name, string description) : base(id, name, description) { }

    protected override bool WouldWorkAt(in UseTarget t) =>
        ItemUse.TakesPlaced(t.World, t.Pick, TakesBack)
        || ItemUse.DigCell(t.World, Id, t.Player, t.Pick) is { } cell && ItemUse.CanDig(t.World, Id, cell.Q, cell.R, cell.Level);

    protected override UseResult WorkAt(in UseTarget t, in UseAction a)
    {
        if (!t.DiggingOut && ItemUse.TakesPlaced(t.World, t.Pick, TakesBack))
            return ItemUse.TakeBack(t.World, t.Pick, a.Inventory, a.Edits, a.Peer, TakesBack!);   // stone that was built (0.2.4) comes back to a pickaxe
        return ItemUse.DigCell(t.World, Id, t.Player, t.Pick) is { } cell ? ItemUse.Dig(t.World, Id, cell.Q, cell.R, cell.Level, a.Peer, a.Edits) : default;
    }

    /// <summary>
    /// With nothing picked a shovel or pickaxe digs nothing (Miller, 0.3.3: tools break only what is picked), except
    /// to dig its way out when buried.
    /// </summary>
    public override UseResult UseFacing(IslandWorld world, in PlayerState s, in UseAction a) =>
        GravelFall.BuriedCell(world, s) is not null && ItemUse.FacingDigCell(world, Id, s) is { } cell ? ItemUse.Dig(world, Id, cell.Q, cell.R, cell.Level, a.Peer, a.Edits) : default;
}

/// <summary>A hoe (Miller, 0.3.1): tills a top of grass or dirt into Tilled Soil, one tile at a time with a long wait between.</summary>
public sealed class HoeItem : ToolItem
{
    public HoeItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ToolKind Tool => ToolKind.Hoe;

    protected override bool WouldWorkAt(in UseTarget t) => ItemUse.CanTill(t.World, t.Pick);

    protected override UseResult WorkAt(in UseTarget t, in UseAction a) => ItemUse.Till(t.World, t.Pick, a.Edits);
}

public sealed class ShovelItem : DiggingToolItem
{
    public ShovelItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ToolKind Tool => ToolKind.Shovel;
}

public sealed class PickaxeItem : DiggingToolItem
{
    public PickaxeItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ToolKind Tool => ToolKind.Pickaxe;
    /// <summary>How hard a rock it breaks: 0 a Simple Pickaxe, 1 a Sky Ferium one (Fero ore needs 1; 0.5.1).</summary>
    public int Tier { get; init; }
}

// ---------------------------------------------------------------- things you put down

/// <summary>Something that can be put down in the world.</summary>
public abstract class PlaceableItem : Item
{
    protected PlaceableItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override bool IsPlaceable => true;
}

/// <summary>An item that puts down one type of block. Each family of block goes down its own way (the classes below).</summary>
public abstract class BlockItem : PlaceableItem
{
    protected BlockItem(ItemId id, string name, string description, BlockType block) : base(id, name, description) => Block = block;

    /// <summary>The type of block it puts down.</summary>
    public BlockType Block { get; }

    public override BlockKind Places => Block.Kind;
}

/// <summary>A Core Block (log, beam, pillar, post): goes on top of or against the face picked.</summary>
public class CoreBlockItem : BlockItem
{
    public CoreBlockItem(ItemId id, string name, string description, BlockType block) : base(id, name, description, block) { }
    public override DragShape Drags => DragShape.Pillar;

    public override bool WouldActAt(in UseTarget t)
    {
        var (q, r, level) = ItemUse.BlockCell(t.World, t.Pick);
        return CanStandAt(t.World, q, r, level) && ItemUse.CanPlaceAt(t.World, t.Player, q, r, level, t.Players);
    }

    public override UseResult UseAt(in UseTarget t, in UseAction a)
    {
        var (q, r, level) = ItemUse.BlockCell(t.World, t.Pick);
        return ItemUse.Place(t.World, Id, t.Player, a.Inventory, q, r, level, t.Players, a.Edits);
    }

    /// <summary>Anything about the cell itself that keeps this family of block out of it.</summary>
    protected virtual bool CanStandAt(IslandWorld world, int q, int r, int level) => true;
}

/// <summary>A Stair Block: needs a tile of its own, clear of walls. (R turns it; the client sends which way with the placing.)</summary>
public sealed class StairsItem : CoreBlockItem
{
    public StairsItem(ItemId id, string name, string description, StairBlock block) : base(id, name, description, block) { }
    public override DragShape Drags => DragShape.None;
    protected override bool CanStandAt(IslandWorld world, int q, int r, int level) => !world.Edits.WallTouches(q, r, level);
}

/// <summary>Furniture: needs a floor under it and a tile clear of walls.</summary>
public sealed class FurnitureItem : CoreBlockItem
{
    public FurnitureItem(ItemId id, string name, string description, FurnitureBlock block) : base(id, name, description, block) { }
    public override ItemCategory Category => ItemCategory.Furniture;
    public override DragShape Drags => DragShape.None;

    protected override bool CanStandAt(IslandWorld world, int q, int r, int level) =>
        !world.Edits.WallTouches(q, r, level) && world.FurnitureFloor(q, r, level);

    public override UseResult UseAt(in UseTarget t, in UseAction a)
    {
        var (q, r, level) = ItemUse.BlockCell(t.World, t.Pick);
        return ItemUse.PlaceStairs(t.World, t.Player, a.Inventory, q, r, level, 0, t.Players, a.Edits, Id);
    }
}

/// <summary>A platform: laid on top of a block, or out over empty space from something that holds it up.</summary>
public sealed class PlatformItem : BlockItem
{
    public PlatformItem(ItemId id, string name, string description, PlatformBlock block) : base(id, name, description, block) { }
    public override DragShape Drags => DragShape.Area;

    public override bool WouldActAt(in UseTarget t) =>
        ItemUse.PlatformCell(t.World, t.Pick) is { } at && ItemUse.CanPlacePlatformAt(t.World, t.Player, at.Q, at.R, at.Level, t.Players, Places.AsPlatform(at.High));

    public override UseResult UseAt(in UseTarget t, in UseAction a) =>
        ItemUse.PlatformCell(t.World, t.Pick) is { } at ? ItemUse.Place(t.World, Id, t.Player, a.Inventory, at.Q, at.R, at.Level, t.Players, a.Edits, Places.AsPlatform(at.High)) : default;
}

/// <summary>A loose thing (a torch, a rock): set on top of something, or for a torch hung on its side.</summary>
public sealed class LooseItem : BlockItem
{
    public LooseItem(ItemId id, string name, string description, BlockType block) : base(id, name, description, block) { }

    public override bool WouldActAt(in UseTarget t) =>
        ItemUse.TorchSpot(t.World, t.Pick, Places) is { } spot && ItemUse.CanPlaceTorch(t.World, t.Player, spot.Q, spot.R, spot.Level, spot.Kind);

    public override UseResult UseAt(in UseTarget t, in UseAction a) => ItemUse.PlaceTorch(t.World, Id, t.Player, a.Inventory, t.Pick, a.Edits);
}

/// <summary>A ladder (0.4.4): hung against the side picked, or under the ladder picked.</summary>
public sealed class LadderItem : BlockItem
{
    public LadderItem(ItemId id, string name, string description, LadderBlock block) : base(id, name, description, block) { }

    public override bool WouldActAt(in UseTarget t) =>
        ItemUse.LadderSpot(t.World, t.Pick) is { } spot && ItemUse.CanPlaceLadder(t.World, t.Player, t.Pick, spot.Q, spot.R, spot.Level, spot.Kind);

    public override UseResult UseAt(in UseTarget t, in UseAction a) => ItemUse.PlaceLadder(t.World, Id, t.Player, a.Inventory, t.Pick, a.Edits);
}

/// <summary>A block of ground (dirt, grass, gravel, stone) put back on top of the ground.</summary>
public sealed class GroundItem : PlaceableItem
{
    public GroundItem(ItemId id, string name, string description, TileKind fills) : base(id, name, description) => Fills = fills;
    public override TileKind Fills { get; }
    public override DragShape Drags => DragShape.Area;

    public override bool WouldActAt(in UseTarget t)
    {
        var (q, r, level) = t.Pick.PlaceCell;
        return ItemUse.CanFillAt(t.World, t.Player, q, r, level, t.Players);
    }

    public override UseResult UseAt(in UseTarget t, in UseAction a)
    {
        var (q, r, level) = t.Pick.PlaceCell;
        return ItemUse.Fill(t.World, Id, t.Player, a.Inventory, q, r, level, t.Players, a.Edits);
    }
}

/// <summary>
/// Something run along a line between two tiles: a wall, a fence, a window frame. The game takes the two clicks
/// and sends the run itself (see ItemUse.PlaceWall), so a single use on a face does nothing.
/// </summary>
public sealed class RunItem : PlaceableItem
{
    public RunItem(ItemId id, string name, string description, WallKind wall) : base(id, name, description) => Wall = wall;

    /// <summary>The kind of wall section it runs.</summary>
    public WallKind Wall { get; }
}

/// <summary>A door or gate, hung in a wall line between two tiles (see ItemUse.PlaceDoor).</summary>
public sealed class DoorItem : PlaceableItem
{
    public DoorItem(ItemId id, string name, string description, DoorKind door) : base(id, name, description) => Door = door;

    /// <summary>The kind of door it hangs.</summary>
    public DoorKind Door { get; }
}

/// <summary>Floor pieces, laid a part of a tile at a time or dragged out over an area (see ItemUse.PlaceFloor).</summary>
public sealed class FloorItem : PlaceableItem
{
    public FloorItem(ItemId id, string name, string description, BuildMaterial material, FloorShape shape = FloorShape.Kite) : base(id, name, description)
    {
        Material = material;
        Shape = shape;
    }

    /// <summary>What the floor is made of.</summary>
    public BuildMaterial Material { get; }

    /// <summary>How it cuts a tile (0.4.2): kites (Floor B) or triangles (Floor A).</summary>
    public FloorShape Shape { get; }
}

/// <summary>Steps built into the side of a wall (see ItemUse.PlaceWallStairs).</summary>
public sealed class WallStairsItem : PlaceableItem
{
    public WallStairsItem(ItemId id, string name, string description, Wood wood = Wood.Oak) : base(id, name, description) => Wood = wood;
    /// <summary>What they are made of (0.4.4).</summary>
    public Wood Wood { get; }
}

/// <summary>A seed: planted in the right ground, it grows after a day.</summary>
public abstract class SeedItem : PlaceableItem
{
    protected SeedItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override ItemCategory Category => ItemCategory.Seed;
}

/// <summary>An acorn: planted on open inland grass, it grows into an oak.</summary>
public sealed class AcornItem : SeedItem
{
    public AcornItem(ItemId id, string name, string description, TreeKind grows = TreeKind.Oak) : base(id, name, description) => Grows = grows;

    /// <summary>The kind of tree it grows into (0.4.4: a Maple Seed grows a maple).</summary>
    public TreeKind Grows { get; }

    public override bool WouldActAt(in UseTarget t) =>
        t.Pick.IsTop && ItemUse.IsGroundTop(t.World, t.Pick) && t.World.CanPlantAt(t.Pick.Q, t.Pick.R);

    public override UseResult UseAt(in UseTarget t, in UseAction a) =>
        t.Pick.IsTop && ItemUse.IsGroundTop(t.World, t.Pick) ? ItemUse.PlantAt(t.World, t.Pick.Q, t.Pick.R, a.Inventory, a.NowDays, a.Edits, Grows) : default;

    public override UseResult UseFacing(IslandWorld world, in PlayerState s, in UseAction a) => ItemUse.Plant(world, s, a.Inventory, a.NowDays, a.Edits, Grows);
}

/// <summary>Fertilizer (Miller, 0.3.3): worked into Tilled Soil it makes Fertile Tilled Soil. Kept with the seeds.</summary>
public sealed class FertilizerItem : SeedItem
{
    public FertilizerItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override bool WouldActAt(in UseTarget t) => ItemUse.CanFertilize(t.World, t.Pick);
    public override UseResult UseAt(in UseTarget t, in UseAction a) => ItemUse.Fertilize(t.World, a.Inventory, t.Pick, a.NowDays, a.Edits);
}

/// <summary>Grub Root Seeds: planted on a dirt block, they grow into a Grub Root.</summary>
public sealed class GrubSeedsItem : SeedItem
{
    public GrubSeedsItem(ItemId id, string name, string description) : base(id, name, description) { }
    public override bool WouldActAt(in UseTarget t) => ItemUse.CanPlantGrub(t.World, t.Pick);
    public override UseResult UseAt(in UseTarget t, in UseAction a) => ItemUse.PlantGrub(t.World, a.Inventory, t.Pick, a.NowDays, a.Edits);
}
