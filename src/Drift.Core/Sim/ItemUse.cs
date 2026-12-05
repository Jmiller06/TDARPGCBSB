using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.World;

namespace Drift.Core.Sim;

public enum UseOutcome : byte { Nothing, Hit, Felled, Planted, Placed, TookBlock }

public readonly record struct UseResult(UseOutcome Outcome, int TileX, int TileY, int Logs = 0, int Acorns = 0);

/// <summary>
/// What happens when a player uses an item. Only the host calls this; it
/// changes the world and the player's inventory, and the caller sends the
/// resulting edits and inventory out.
/// </summary>
public static class ItemUse
{
    public static int HitsToFell(TreeSize size) => size switch { TreeSize.Small => 3, TreeSize.Medium => 4, _ => 5 };
    public static int LogsFrom(TreeSize size) => size switch { TreeSize.Small => 2, TreeSize.Medium => 3, _ => 5 };

    /// <summary>The hex a seed would be planted in.</summary>
    public static (int Q, int R) PlantTile(in PlayerState s)
    {
        var (rx, ry) = Reach(s);
        return Hex.FromPixel(rx, ry);
    }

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
        return item switch
        {
            ItemId.SimpleAxe => Chop(world, s, inv, peer, edits),
            ItemId.OakAcorn => Plant(world, s, inv, nowDays, edits),
            _ => default,
        };
    }

    /// <summary>The tree an axe swing would hit, if any.</summary>
    public static Tree? ChopTarget(IslandWorld world, in PlayerState s)
    {
        var (rx, ry) = Reach(s);
        var (hq, hr) = Hex.FromPixel(rx, ry);
        Tree? best = null;
        float bestD = float.MaxValue;
        for (int i = -1; i < 6; i++)
        {
            int q = hq, r = hr;
            if (i >= 0) { q += Hex.Neighbors[i].Dq; r += Hex.Neighbors[i].Dr; }
            if (world.TreeAt(q, r) is not { } t) continue;
            float dr = Dist(rx, ry, t.X, t.Y), dp = Dist(s.X, s.Y, t.X, t.Y);
            if (dr > 12f && dp > 16f) continue;
            if (dr < bestD) { bestD = dr; best = t; }
        }
        return best;
    }

    static UseResult Chop(IslandWorld world, in PlayerState s, Inventory inv, int peer, List<EditOp> edits)
    {
        if (ChopTarget(world, s) is not { } tree)
        {
            var (q, r) = PlantTile(s);
            return TakeBlock(world, q, r, inv, edits);
        }
        return Fell(world, tree, inv, peer, edits);
    }

    static UseResult Fell(IslandWorld world, Tree tree, Inventory inv, int peer, List<EditOp> edits)
    {
        var key = (tree.TileX, tree.TileY);
        int hits = world.Edits.ChopHits.GetValueOrDefault(key) + 1;
        edits.Add(new EditOp(EditKind.ChopHit, tree.TileX, tree.TileY, Peer: peer));
        if (hits < HitsToFell(tree.Size))
        {
            world.Edits.ChopHits[key] = hits;
            return new UseResult(UseOutcome.Hit, tree.TileX, tree.TileY);
        }

        var op = new EditOp(EditKind.RemoveTree, tree.TileX, tree.TileY);
        world.Edits.Apply(op);
        edits.Add(op);
        int logs = LogsFrom(tree.Size);
        inv.Add(ItemId.OakLog, logs);
        inv.Add(ItemId.OakAcorn, 1);
        return new UseResult(UseOutcome.Felled, tree.TileX, tree.TileY, logs, 1);
    }

    /// <summary>With no tree in reach, the axe takes the top placed block off the hex in front.</summary>
    static UseResult TakeBlock(IslandWorld world, int q, int r, Inventory inv, List<EditOp> edits)
    {
        var blocks = world.Edits.BlocksAt(q, r);
        if (blocks.Count == 0) return default;
        var item = ItemCatalog.ItemFor(blocks[^1]);
        var op = new EditOp(EditKind.RemoveBlock, q, r);
        world.Edits.Apply(op);
        edits.Add(op);
        inv.Add(item);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>
    /// A hex the player can reach with the mouse: at most PlaceRange steps
    /// away, with its top at most PlaceRange levels above or below them.
    /// </summary>
    public static bool InReach(IslandWorld world, in PlayerState s, int q, int r)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        int top = world.ColumnTop(q, r);
        if (top == IslandWorld.NoGround) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        return Hex.Distance(pq, pr, q, r) <= SimConfig.PlaceRange && MathF.Abs(top - s.Z) <= SimConfig.PlaceRange;
    }

    /// <summary>
    /// Whether using the item on a selected hex would do something: chop its
    /// tree or take its top block (axe), plant (acorn), place (blocks).
    /// </summary>
    public static bool WouldActAt(IslandWorld world, ItemId item, in PlayerState s, int q, int r, IEnumerable<PlayerState> players)
    {
        if (!InReach(world, s, q, r)) return false;
        return item switch
        {
            ItemId.SimpleAxe => world.TreeAt(q, r) != null || world.Edits.BlockCount(q, r) > 0,
            ItemId.OakAcorn => world.CanPlantAt(q, r),
            _ => ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places != BlockKind.None && CanPlaceAt(world, s, q, r, players),
        };
    }

    /// <summary>Host: use an item on a hex the player selected with the mouse.</summary>
    public static UseResult UseAt(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r,
        double nowDays, int peer, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        if (!ItemCatalog.Exists(item) || !inv.Has(item) || !InReach(world, s, q, r)) return default;
        if (ItemCatalog.Get(item).Places != BlockKind.None) return Place(world, item, s, inv, q, r, players, edits);
        return item switch
        {
            ItemId.SimpleAxe => world.TreeAt(q, r) is { } tree ? Fell(world, tree, inv, peer, edits) : TakeBlock(world, q, r, inv, edits),
            ItemId.OakAcorn => PlantAt(world, q, r, inv, nowDays, edits),
            _ => default,
        };
    }

    /// <summary>
    /// Whether a block can go on top of hex (q, r): within PlaceRange hexes of
    /// the player, its top within PlaceRange levels of the player's height,
    /// nothing growing there, below the build limit, and nobody standing on it.
    /// </summary>
    public static bool CanPlaceAt(IslandWorld world, in PlayerState s, int q, int r, IEnumerable<PlayerState> players)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        int top = world.ColumnTop(q, r);
        if (top == IslandWorld.NoGround || top >= IslandWorld.MaxLevel) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > SimConfig.PlaceRange) return false;
        if (MathF.Abs(top - s.Z) > SimConfig.PlaceRange) return false;
        if (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r)) return false;
        foreach (var p in players)
            if (p.Mode == PlayerMode.Walking && Hex.FromPixel(p.X, p.Y) == (q, r) && p.Z < top + 1.5f) return false;
        return true;
    }

    /// <summary>Host: puts the item's block on top of hex (q, r), if allowed.</summary>
    public static UseResult Place(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r,
        IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        if (!ItemCatalog.Exists(item)) return default;
        var block = ItemCatalog.Get(item).Places;
        if (block == BlockKind.None || !inv.Has(item) || !CanPlaceAt(world, s, q, r, players)) return default;
        inv.Remove(item);
        var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)block);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, q, r);
    }

    static UseResult Plant(IslandWorld world, in PlayerState s, Inventory inv, double nowDays, List<EditOp> edits)
    {
        var (tx, ty) = PlantTile(s);
        return PlantAt(world, tx, ty, inv, nowDays, edits);
    }

    static UseResult PlantAt(IslandWorld world, int tx, int ty, Inventory inv, double nowDays, List<EditOp> edits)
    {
        if (!world.CanPlantAt(tx, ty) || !inv.Remove(ItemId.OakAcorn)) return default;
        var op = new EditOp(EditKind.PlantSapling, tx, ty, nowDays);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Planted, tx, ty);
    }

    /// <summary>
    /// Host: grows saplings that are a day old, unless someone is standing
    /// on the spot (they'd be stuck in the trunk); those try again later.
    /// </summary>
    public static void GrowSaplings(IslandWorld world, double nowDays, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        List<(int, int)>? due = null;
        foreach (var (key, planted) in world.Edits.Saplings)
            if (nowDays - planted >= SimConfig.AcornGrowDays) (due ??= new()).Add(key);
        if (due == null) return;

        foreach (var (x, y) in due)
        {
            var (cx, cy) = Hex.Center(x, y);
            bool blocked = false;
            foreach (var p in players)
                if (Dist(p.X, p.Y, cx, cy) < Tree.TrunkRadius + SimConfig.BodyRadius + 1f) { blocked = true; break; }
            if (blocked) continue;
            var op = new EditOp(EditKind.GrowTree, x, y);
            world.Edits.Apply(op);
            edits.Add(op);
        }
    }

    static float Dist(float ax, float ay, float bx, float by)
    {
        float dx = ax - bx, dy = ay - by;
        return MathF.Sqrt(dx * dx + dy * dy);
    }
}
