using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// What happens when a player uses an item. Only the host calls this; it
/// changes the world and the player's inventory, and the caller sends the
/// resulting edits and inventory out.
/// </summary>
public static partial class ItemUse
{
    /// <summary>How far from the stump a felled tree's logs land, in world pixels.</summary>
    public const float DropScatter = 9f;

    /// <summary>The point a tool or seed reaches, in front of the player's feet.</summary>
    public static (float X, float Y) Reach(in PlayerState s)
    {
        float fx = s.FaceX, fy = s.FaceY;
        if (fx == 0 && fy == 0) fy = 1;
        return (s.X + fx * SimConfig.UseReach, s.Y + fy * SimConfig.UseReach);
    }

    /// <param name="peer">Who is using it, for effects.</param>
    /// <param name="edits">Receives the changes to broadcast.</param>
    public static UseResult Use(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, double nowDays, int peer, List<EditOp> edits)
    {
        if (s.Mode != PlayerMode.Walking || !inv.Has(item)) return default;
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe: return Chop(world, s, inv, peer, edits);
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return FacingDigCell(world, item, s) is { } cell ? Dig(world, item, cell.Q, cell.R, cell.Level, peer, edits) : default;
        }
        return item == ItemId.OakAcorn ? Plant(world, s, inv, nowDays, edits) : default;
    }

    /// <summary>
    /// Whether the player can reach a picked face: its cell is solid, at most
    /// PlaceRange hexes away, with its top at most PlaceRange levels above or
    /// below their feet.
    /// </summary>
    public static bool InReach(IslandWorld world, in PlayerState s, Pick p)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (p.IsHung) { if (Picked(world, p) == BlockKind.None) return false; }
        else if (p.IsWall)
        {
            if (p.WallDir > 2 || !world.Edits.HasWall(p.Q, p.R, p.WallDir, p.Level)) return false;
        }
        else if (!world.IsSolid(p.Q, p.R, p.Level) && world.Edits.BlockAt(p.Q, p.R, p.Level) == BlockKind.None
            && !(p.IsTop && (world.Edits.WallTouches(p.Q, p.R, p.Level) || world.Edits.BoardsAt(p.Q, p.R, p.Level + 1) != 0))) return false;   // the top of a wall that ends in that tile, or boards laid over nothing
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        return Hex.Distance(pq, pr, p.Q, p.R) <= SimConfig.PlaceRange && MathF.Abs(p.Level + 1 - s.Z) <= SimConfig.PlaceRange;
    }

    /// <summary>
    /// What a pick points at in its cell: the block, torch or rock there, or the platform
    /// under it when the pick names the floor (<see cref="Pick.IsFloor"/>).
    /// </summary>
    public static BlockKind Picked(IslandWorld world, Pick p) =>
        p.IsHung ? (world.Edits.Has(p.Q, p.R, p.Level, BlockKindExtensions.TorchOn(p.HungFace)) ? BlockKindExtensions.TorchOn(p.HungFace) : BlockKind.None)
        : p.IsWall ? BlockKind.None : PicksFloor(world, p) ? world.Edits.PlatformAt(p.Q, p.R, p.Level) : world.Edits.BlockAt(p.Q, p.R, p.Level);

    /// <summary>
    /// Is there something placed at a pick that a tool takes back: a wall, floor pieces or a block made of stone
    /// for a pickaxe (<paramref name="stone"/>), or of wood for a hatchet (0.2.4)? Loose things are not counted here.
    /// </summary>
    public static bool TakesPlaced(IslandWorld world, Pick p, bool stone)
    {
        if (p.IsHung) return false;
        if (p.IsWall) return world.Edits.HasWall(p.Q, p.R, p.WallDir, p.Level) && world.Edits.WallKindAt(p.Q, p.R, p.WallDir, p.Level).IsStone() == stone;
        if (FloorPicked(world, p) is { } c)
        {
            byte flags = world.Edits.StoneBoardsAt(c.Q, c.R, c.Level), all = world.Edits.BoardsAt(c.Q, c.R, c.Level);
            if (stone ? flags != 0 : (all & ~flags) != 0) return true;
        }
        var kind = Picked(world, p);
        return kind != BlockKind.None && !kind.IsLoose() && kind.IsStone() == stone;
    }

    /// <summary>
    /// Does the pick name the platform of its cell and not what shares the cell with it? Its
    /// middle says so itself; one of its six outer pieces does unless a log or beam stands there,
    /// whose sides those picks then are.
    /// </summary>
    public static bool PicksFloor(IslandWorld world, Pick p) =>
        !p.IsWall && !p.IsHung && world.Edits.FloorAt(p.Q, p.R, p.Level) && (p.IsFloor || !p.IsTop && !world.Edits.BlockAt(p.Q, p.R, p.Level).IsSolid());

    /// <summary>Is the picked cell the ground surface itself (not a block, not deeper ground)?</summary>
    static bool IsGroundTop(IslandWorld world, Pick p) =>
        !p.IsWall && p.Level == world.NaturalHeight(p.Q, p.R) - 1 && world.Edits.BlockAt(p.Q, p.R, p.Level) == BlockKind.None;

    /// <summary>
    /// Whether using the item on a picked face would do something: take that
    /// block or chop the tree on that ground (axe), plant (acorn, on a ground
    /// top), place a block against it (blocks).
    /// </summary>
    public static bool WouldActAt(IslandWorld world, ItemId item, in PlayerState s, Pick p, IEnumerable<PlayerState> players)
    {
        bool diggingOut = ItemCatalog.ToolOf(item) is ToolKind.Shovel or ToolKind.Pickaxe && GravelFall.BuriedCell(world, s) != null;
        if (!diggingOut && !InReach(world, s, p)) return false;
        if (p.IsHung) return ItemCatalog.ToolOf(item) != ToolKind.None;   // a torch on a beam: any tool knocks it off, nothing goes against it
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsLoose())
            return TorchSpot(world, p, ItemCatalog.Get(item).Places) is { } spot && CanPlaceTorch(world, s, spot.Q, spot.R, spot.Level, spot.Kind);
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsPlatform())
            return PlatformCell(world, p) is { } at && CanPlacePlatformAt(world, s, at.Q, at.R, at.Level, players);
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places != BlockKind.None)
        {
            var (q, r, level) = BlockCell(world, p);
            bool furniture = ItemCatalog.Get(item).Places.IsFurniture();
            if ((ItemCatalog.Get(item).Places.IsStairs() || furniture) && world.Edits.WallTouches(q, r, level)) return false;   // a stair block or furniture keeps out of wall tiles
            if (furniture && !world.FurnitureFloor(q, r, level)) return false;   // furniture needs a floor under it
            return CanPlaceAt(world, s, q, r, level, players);
        }
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Fills != TileKind.Sky)
        {
            var (q, r, level) = p.PlaceCell;
            return CanFillAt(world, s, q, r, level, players);
        }
        // Any tool knocks a torch or a rock off, and breaks an ore node.
        if (ItemCatalog.ToolOf(item) != ToolKind.None && !p.IsWall && Picked(world, p).IsLoose()) return true;
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe:
                return TakesPlaced(world, p, stone: false) || (IsGroundTop(world, p) && world.TreeAt(p.Q, p.R) != null);
            case ToolKind.Pickaxe when TakesPlaced(world, p, stone: true):
                return true;   // stone that was built (0.2.4) comes back to a pickaxe
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return DigCell(world, item, s, p) is { } cell && CanDig(world, item, cell.Q, cell.R, cell.Level);
        }
        if (item == ItemId.GrubRootSeeds) return CanPlantGrub(world, p);
        return item == ItemId.OakAcorn && p.IsTop && IsGroundTop(world, p) && world.CanPlantAt(p.Q, p.R);
    }

    /// <summary>Host: use an item on a face the player picked with the mouse.</summary>
    public static UseResult UseAt(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, Pick p,
        double nowDays, int peer, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        if (!ItemCatalog.Exists(item) || !inv.Has(item)) return default;
        bool diggingOut = ItemCatalog.ToolOf(item) is ToolKind.Shovel or ToolKind.Pickaxe && GravelFall.BuriedCell(world, s) != null;
        if (!diggingOut && !InReach(world, s, p)) return default;
        if (p.IsHung) return ItemCatalog.ToolOf(item) != ToolKind.None && !diggingOut ? TakeBlock(world, p.Q, p.R, p.Level, inv, edits, peer, Picked(world, p)) : default;
        if (ItemCatalog.Get(item).Places.IsLoose()) return PlaceTorch(world, item, s, inv, p, edits);
        if (ItemCatalog.Get(item).Places.IsPlatform())
            return PlatformCell(world, p) is { } at ? Place(world, item, s, inv, at.Q, at.R, at.Level, players, edits) : default;
        if (ItemCatalog.Get(item).Places.IsFurniture())
        {
            var (q, r, level) = BlockCell(world, p);
            return PlaceStairs(world, s, inv, q, r, level, 0, players, edits, item);
        }
        if (ItemCatalog.Get(item).Places != BlockKind.None)
        {
            var (q, r, level) = BlockCell(world, p);
            return Place(world, item, s, inv, q, r, level, players, edits);
        }
        if (ItemCatalog.Get(item).Fills != TileKind.Sky)
        {
            var (q, r, level) = p.PlaceCell;
            return Fill(world, item, s, inv, q, r, level, players, edits);
        }
        if (ItemCatalog.ToolOf(item) != ToolKind.None && !diggingOut && !p.IsWall && Picked(world, p).IsLoose())
            return TakeBlock(world, p.Q, p.R, p.Level, inv, edits, peer);
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe:
                if (p.IsWall && world.Edits.WallStairAt(p.Q, p.R, p.WallDir, p.Level) is { } flight) return TakeWallStairs(world, flight, edits);   // the stairs first, then the wall
                if (TakesPlaced(world, p, stone: false)) return TakeBack(world, p, inv, edits, peer, ItemId.OakFloor);
                if (p.IsWall || Picked(world, p) != BlockKind.None) return default;   // stone: a hatchet can't
                if (IsGroundTop(world, p) && world.TreeAt(p.Q, p.R) is { } tree) return Fell(world, tree, inv, peer, edits);
                return default;
            case ToolKind.Pickaxe when !diggingOut && TakesPlaced(world, p, stone: true):
                return TakeBack(world, p, inv, edits, peer, ItemId.StoneFloor);
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return DigCell(world, item, s, p) is { } cell ? Dig(world, item, cell.Q, cell.R, cell.Level, peer, edits) : default;
        }
        if (item == ItemId.GrubRootSeeds) return PlantGrub(world, inv, p, nowDays, edits);
        return item == ItemId.OakAcorn && p.IsTop && IsGroundTop(world, p) ? PlantAt(world, p.Q, p.R, inv, nowDays, edits) : default;
    }

    /// <summary>Host: takes back the wall, floor pieces or block at a pick (floors: only those of <paramref name="floor"/>).</summary>
    static UseResult TakeBack(IslandWorld world, Pick p, Inventory inv, List<EditOp> edits, int peer, ItemId floor)
    {
        if (p.IsWall) return TakeWall(world, p, edits);
        if (FloorPicked(world, p) is { } boards && TakeFloor(world, boards.Q, boards.R, boards.Level, edits, floor) is { Outcome: not UseOutcome.Nothing } took) return took;
        return TakeBlock(world, p.Q, p.R, p.Level, inv, edits, peer, PicksFloor(world, p) ? world.Edits.PlatformAt(p.Q, p.R, p.Level) : BlockKind.None);
    }

    static float Dist(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx, dy = ay - by;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
