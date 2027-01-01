using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Digging ground out with a shovel or pickaxe, and putting it back.</summary>
public static partial class ItemUse
{
    /// <summary>
    /// The cell a digging tool works on with no face picked: if you're buried,
    /// the ground your feet are in. Otherwise, in the hex you face, the first of
    /// the cell at head height, at foot height, and the one you'd be standing
    /// on, that this tool can dig.
    /// </summary>
    public static (int Q, int R, int Level)? FacingDigCell(IslandWorld world, ItemId item, in PlayerState s)
    {
        if (GravelFall.BuriedCell(world, s) is { } feet) return CanDig(world, item, feet.Q, feet.R, feet.Level) ? feet : null;
        var (q, r) = PlantTile(s);
        int foot = (int)MathF.Floor(s.Z + 0.01f);
        for (int level = foot + 1; level >= foot - 1; level--)
            if (world.GroundAt(q, r, level)) return CanDig(world, item, q, r, level) ? (q, r, level) : null;
        return null;
    }

    /// <summary>
    /// Can this tool dig the cell of ground at (q, r, level)? A shovel digs
    /// soil, a pickaxe rock; nothing digs Aetherroot. The top of a column can't
    /// be dug from under a tree or a sapling.
    /// </summary>
    public static bool CanDig(IslandWorld world, ItemId item, int q, int r, int level)
    {
        var kind = world.CellKind(q, r, level);
        bool match = ItemCatalog.ToolOf(item) switch { ToolKind.Shovel => kind.IsSoil(), ToolKind.Pickaxe => kind.IsRock(), _ => false };
        if (!match) return false;
        if (ItemCatalog.PickTier(item) < ItemCatalog.PickTierFor(kind)) return false;   // Fero ore: a Sky Ferium Pickaxe or better (0.5.1)
        if (level == world.NaturalHeight(q, r) - 1 && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r))) return false;
        return true;
    }

    /// <summary>Is the ground picked rock too hard for this pickaxe (Fero ore under a Simple Pickaxe; 0.5.1)? The blow only makes it shimmer.</summary>
    public static bool TooHardFor(IslandWorld world, ItemId item, Pick p) =>
        !p.IsHung && !p.IsWall && ItemCatalog.ToolOf(item) == ToolKind.Pickaxe && Picked(world, p) == BlockKind.None && world.GroundAt(p.Q, p.R, p.Level)
        && ItemCatalog.PickTier(item) < ItemCatalog.PickTierFor(world.CellKind(p.Q, p.R, p.Level));

    public static int HitsToDig(TileKind kind) =>
        kind.IsSoil() ? SimConfig.SoilHits : kind is TileKind.Stone or TileKind.Marble or TileKind.Basalt ? SimConfig.RockHits : SimConfig.OreHits;

    /// <summary>How many ore chunks a cell gives: 1 to 3, fixed by the cell so it can't be rerolled.</summary>
    public static int OreChunks(IslandWorld world, int q, int r, int level) => 1 + (int)(Hash.Mix(world.Seed, q, r, 700 + level) % 3);

    /// <summary>One tool hit on a cell of ground. Enough hits dig the cell out, and it drops as a block (plus chunks, for ore).</summary>
    /// <summary>The block a cell of ground leaves when dug out. Ore leaves a block of the rock it lay in: stone, marble or basalt (0.5.1).</summary>
    public static ItemId BlockLeftBy(IslandWorld world, TileKind kind, int q, int r, int level) =>
        ItemCatalog.ItemFor(ItemCatalog.OreIn(kind) != ItemId.None ? world.OreHost(q, r, level) : kind);

    internal static UseResult Dig(IslandWorld world, ItemId item, int q, int r, int level, int peer, List<EditOp> edits)
    {
        if (!CanDig(world, item, q, r, level)) return default;
        var kind = world.CellKind(q, r, level);
        int hits = world.Edits.DigHits.GetValueOrDefault((q, r, level)) + 1;
        edits.Add(new EditOp(EditKind.DigHit, q, r, Peer: peer, Level: level));
        if (hits < HitsToDig(kind))
        {
            world.Edits.DigHits[(q, r, level)] = hits;
            return new UseResult(UseOutcome.DugHit, q, r);
        }
        // A Grub Root or its sprout growing in this cell comes out first.
        if (BlockCatalog.Find(world.Edits.BlockAt(q, r, level + 1)) is PlantBlock) UnearthGrub(world, q, r, level + 1, edits);
        var op = new EditOp(EditKind.DigGround, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (cx, cy) = Hex.Center(q, r);
        // Ore leaves a block of the rock it lay in: stone, marble or basalt (0.5.1).
        world.Drops.Spawn(BlockLeftBy(world, kind, q, r, level), 1, cx, cy, level + 0.3f, 4f);
        if (ItemCatalog.OreIn(kind) is var ore && ore != ItemId.None)
        {
            int n = OreChunks(world, q, r, level);
            for (int i = 0; i < n; i++)
            {
                float a = i * MathF.Tau / n + 0.6f;
                world.Drops.Spawn(ore, 1, cx + MathF.Cos(a) * 5f, cy + MathF.Sin(a) * 5f, level + 0.3f, 5f + i);
            }
        }
        return new UseResult(UseOutcome.Dug, q, r);
    }

    /// <summary>
    /// Whether a cell of ground can be put at (q, r, level): the same rules as
    /// a block (empty, in reach, against something solid, clear of trees), and
    /// not in a hex someone is standing in at that height.
    /// </summary>
    public static bool CanFillAt(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> players, bool held = false, bool near = false)
    {
        if (!CanPlaceAt(world, s, q, r, level, players, held, near)) return false;
        foreach (var p in players)
        {
            if (p.Mode != PlayerMode.Walking) continue;
            if (Hex.FromPixel(p.X, p.Y) == (q, r) && level + 1 > p.Z + 0.01f && level < p.Z + p.Height) return false;
        }
        return true;
    }

    internal static UseResult Fill(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r, int level,
        IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        var kind = ItemCatalog.Get(item).Fills;
        if (kind == TileKind.Sky || !CanFillAt(world, s, q, r, level, players) || !inv.Remove(item)) return default;
        var op = new EditOp(EditKind.FillGround, q, r, Data: (byte)kind, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Filled, q, r);
    }

    /// <summary>
    /// The cell of ground a digging tool works on for a picked face: the picked
    /// cell itself, whichever face of it you pointed at. Buried, it's always the
    /// ground your feet are in.
    /// </summary>
    public static (int Q, int R, int Level)? DigCell(IslandWorld world, ItemId item, in PlayerState s, Pick p)
    {
        if (GravelFall.BuriedCell(world, s) is { } feet) return feet;
        return !p.IsWall && world.GroundAt(p.Q, p.R, p.Level) ? (p.Q, p.R, p.Level) : null;
    }
}
