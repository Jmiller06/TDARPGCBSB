using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.World;

namespace Drift.Core.Sim;

public enum UseOutcome : byte { Nothing, Hit, Felled, Planted, Placed, TookBlock, DugHit, Dug, Filled }

public readonly record struct UseResult(UseOutcome Outcome, int TileX, int TileY, int Logs = 0, int Acorns = 0);

/// <summary>
/// A face of a solid cell, picked with the mouse: the cell (Q, R, Level) and
/// which face. Side -1 is its top; 0 to 5 is the side toward Hex.Neighbors[Side].
/// </summary>
public readonly record struct Pick(int Q, int R, int Level, sbyte Side = -1)
{
    public bool IsTop => Side < 0;

    /// <summary>
    /// Sides from WallSide up name a wall section instead of a cell's face: the
    /// one from hex (Q, R) toward neighbour Side - WallSide (0 to 2) at Level.
    /// </summary>
    public const sbyte WallSide = 6;
    public bool IsWall => Side >= WallSide;
    public int WallDir => Side - WallSide;

    /// <summary>Where a block placed against this face goes: on top, or beside it at the same level. For a wall: the tile it starts in.</summary>
    public (int Q, int R, int Level) PlaceCell =>
        Side < 0 ? (Q, R, Level + 1) : IsWall ? (Q, R, Level) : (Q + Hex.Neighbors[Side].Dq, R + Hex.Neighbors[Side].Dr, Level);
}

/// <summary>
/// What happens when a player uses an item. Only the host calls this; it
/// changes the world and the player's inventory, and the caller sends the
/// resulting edits and inventory out.
/// </summary>
public static class ItemUse
{
    /// <summary>How far from the stump a felled tree's logs land, in world pixels.</summary>
    public const float DropScatter = 9f;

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
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe: return Chop(world, s, inv, peer, edits);
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return FacingDigCell(world, item, s) is { } cell ? Dig(world, item, cell.Q, cell.R, cell.Level, peer, edits) : default;
        }
        return item == ItemId.OakAcorn ? Plant(world, s, inv, nowDays, edits) : default;
    }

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
        if (level == world.NaturalHeight(q, r) - 1 && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r))) return false;
        return true;
    }

    public static int HitsToDig(TileKind kind) =>
        kind.IsSoil() ? SimConfig.SoilHits : kind == TileKind.Stone ? SimConfig.RockHits : SimConfig.OreHits;

    /// <summary>How many ore chunks a cell gives: 1 to 3, fixed by the cell so it can't be rerolled.</summary>
    public static int OreChunks(IslandWorld world, int q, int r, int level) => 1 + (int)(Hash.Mix(world.Seed, q, r, 700 + level) % 3);

    /// <summary>One tool hit on a cell of ground. Enough hits dig the cell out, and it drops as a block (plus chunks, for ore).</summary>
    static UseResult Dig(IslandWorld world, ItemId item, int q, int r, int level, int peer, List<EditOp> edits)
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
        var op = new EditOp(EditKind.DigGround, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (cx, cy) = Hex.Center(q, r);
        world.Drops.Spawn(ItemCatalog.ItemFor(kind), 1, cx, cy, level + 0.3f, 4f);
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
    public static bool CanFillAt(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> players)
    {
        if (!CanPlaceAt(world, s, q, r, level, players)) return false;
        foreach (var p in players)
        {
            if (p.Mode != PlayerMode.Walking) continue;
            if (Hex.FromPixel(p.X, p.Y) == (q, r) && level + 1 > p.Z + 0.01f && level < p.Z + SimConfig.BodyHeight) return false;
        }
        return true;
    }

    static UseResult Fill(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r, int level,
        IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        var kind = ItemCatalog.Get(item).Fills;
        if (kind == TileKind.Sky || !CanFillAt(world, s, q, r, level, players) || !inv.Remove(item)) return default;
        var op = new EditOp(EditKind.FillGround, q, r, Data: (byte)kind, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Filled, q, r);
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
            // No tree: take the highest block in front that's no higher than your head.
            var (q, r) = PlantTile(s);
            var blocks = world.Edits.BlocksIn(q, r);
            for (int i = blocks.Count - 1; i >= 0; i--)
                if (blocks[i].Key < s.Z + SimConfig.BodyHeight && blocks[i].Key >= s.Z - 1)
                    return TakeBlock(world, q, r, blocks[i].Key, inv, edits, peer);
            return default;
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
        // Rolled from the tree's place and the moment it fell: 1 to 3 acorns, 2 to 5 sticks.
        uint roll = Hash.Mix(world.Seed, tree.TileX, tree.TileY, 31 + world.Edits.Version);
        int acorns = 1 + (int)(roll % 3), sticks = 2 + (int)((roll >> 8) % 4);
        // Everything tumbles out in two rings around the stump.
        int ground = world.NaturalHeight(tree.TileX, tree.TileY);
        int total = logs + acorns + sticks;
        float turn = (roll >> 16) / 65536f * MathF.Tau;
        for (int i = 0; i < total; i++)
        {
            var item = i < logs ? ItemId.OakLog : i < logs + acorns ? ItemId.OakAcorn : ItemId.Stick;
            float a = turn + i * MathF.Tau / total, d = i % 2 == 0 ? DropScatter : DropScatter + 6f;
            float x = tree.X + MathF.Cos(a) * d, y = tree.Y + MathF.Sin(a) * d;
            if (world.FloorBelowAtPixel(x, y, ground + 1f) == IslandWorld.NoGround) { x = tree.X; y = tree.Y; }
            world.Drops.Spawn(item, 1, x, y, ground + 0.5f, 4f + (i % 3));
        }
        return new UseResult(UseOutcome.Felled, tree.TileX, tree.TileY, logs, acorns);
    }

    /// <summary>Tool hits it takes to break a surface ore node open.</summary>
    public const int NodeHits = 3;

    /// <summary>
    /// A tool knocks a block loose: it drops where it stood, as an item to pick
    /// up. An ore node takes a few hits, then breaks into ore and rocks.
    /// </summary>
    static UseResult TakeBlock(IslandWorld world, int q, int r, int level, Inventory inv, List<EditOp> edits, int peer = 0)
    {
        var kind = world.Edits.BlockAt(q, r, level);
        if (kind == BlockKind.None) return default;
        if (kind == BlockKind.IncendiumNode)
        {
            int hits = world.Edits.DigHits.GetValueOrDefault((q, r, level)) + 1;
            edits.Add(new EditOp(EditKind.DigHit, q, r, Peer: peer, Level: level));
            if (hits < NodeHits)
            {
                world.Edits.DigHits[(q, r, level)] = hits;
                return new UseResult(UseOutcome.DugHit, q, r);
            }
            world.Edits.DigHits.Remove((q, r, level));
        }
        var op = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        SpillBlock(world, kind, q, r, level);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>How many chunks of ore, and how many rocks, the node on a hex holds: 1 to 3 of each, fixed by the spot.</summary>
    public static (int Ore, int Rocks) NodeYield(IslandWorld world, int q, int r)
    {
        uint roll = Hash.Mix(world.Seed, q, r, 61);
        return (1 + (int)(roll % 3), 1 + (int)((roll >> 8) % 3));
    }

    /// <summary>Drops what a block that just came away turns into: itself as an item, or for an ore node its ore and rocks.</summary>
    public static void SpillBlock(IslandWorld world, BlockKind kind, int q, int r, float level)
    {
        var (cx, cy) = Hex.Center(q, r);
        if (kind == BlockKind.IncendiumNode)
        {
            var (ore, rocks) = NodeYield(world, q, r);
            for (int i = 0; i < ore + rocks; i++)
            {
                float a = i * MathF.Tau / (ore + rocks) + 0.4f;
                world.Drops.Spawn(i < ore ? ItemId.Incendium : ItemId.Rock, 1, cx + MathF.Cos(a) * 5f, cy + MathF.Sin(a) * 5f, level + 0.2f, 4f + i % 3);
            }
        }
        else if (ItemCatalog.ItemFor(kind) is var item && item != ItemId.None)
            world.Drops.Spawn(item, 1, cx, cy, level + 0.2f, 3f);
    }

    /// <summary>
    /// Whether the player can reach a picked face: its cell is solid, at most
    /// PlaceRange hexes away, with its top at most PlaceRange levels above or
    /// below their feet.
    /// </summary>
    public static bool InReach(IslandWorld world, in PlayerState s, Pick p)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (p.IsWall)
        {
            if (p.WallDir > 2 || !world.Edits.HasWall(p.Q, p.R, p.WallDir, p.Level)) return false;
        }
        else if (!world.IsSolid(p.Q, p.R, p.Level) && world.Edits.BlockAt(p.Q, p.R, p.Level) == BlockKind.None) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        return Hex.Distance(pq, pr, p.Q, p.R) <= SimConfig.PlaceRange && MathF.Abs(p.Level + 1 - s.Z) <= SimConfig.PlaceRange;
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
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsLoose())
            return TorchSpot(world, p, ItemCatalog.Get(item).Places) is { } spot && CanPlaceTorch(world, s, spot.Q, spot.R, spot.Level);
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places != BlockKind.None)
        {
            var (q, r, level) = p.PlaceCell;
            return CanPlaceAt(world, s, q, r, level, players);
        }
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Fills != TileKind.Sky)
        {
            var (q, r, level) = p.PlaceCell;
            return CanFillAt(world, s, q, r, level, players);
        }
        // Any tool knocks a torch or a rock off, and breaks an ore node.
        if (ItemCatalog.ToolOf(item) != ToolKind.None && !p.IsWall && world.Edits.BlockAt(p.Q, p.R, p.Level).IsLoose()) return true;
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe:
                return p.IsWall || world.Edits.BlockAt(p.Q, p.R, p.Level) != BlockKind.None || (IsGroundTop(world, p) && world.TreeAt(p.Q, p.R) != null);
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return DigCell(world, item, s, p) is { } cell && CanDig(world, item, cell.Q, cell.R, cell.Level);
        }
        return item == ItemId.OakAcorn && p.IsTop && IsGroundTop(world, p) && world.CanPlantAt(p.Q, p.R);
    }

    /// <summary>Host: use an item on a face the player picked with the mouse.</summary>
    public static UseResult UseAt(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, Pick p,
        double nowDays, int peer, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        if (!ItemCatalog.Exists(item) || !inv.Has(item)) return default;
        bool diggingOut = ItemCatalog.ToolOf(item) is ToolKind.Shovel or ToolKind.Pickaxe && GravelFall.BuriedCell(world, s) != null;
        if (!diggingOut && !InReach(world, s, p)) return default;
        if (ItemCatalog.Get(item).Places.IsLoose()) return PlaceTorch(world, item, s, inv, p, edits);
        if (ItemCatalog.Get(item).Places != BlockKind.None)
        {
            var (q, r, level) = p.PlaceCell;
            return Place(world, item, s, inv, q, r, level, players, edits);
        }
        if (ItemCatalog.Get(item).Fills != TileKind.Sky)
        {
            var (q, r, level) = p.PlaceCell;
            return Fill(world, item, s, inv, q, r, level, players, edits);
        }
        if (ItemCatalog.ToolOf(item) != ToolKind.None && !diggingOut && !p.IsWall && world.Edits.BlockAt(p.Q, p.R, p.Level).IsLoose())
            return TakeBlock(world, p.Q, p.R, p.Level, inv, edits, peer);
        switch (ItemCatalog.ToolOf(item))
        {
            case ToolKind.Axe:
                if (p.IsWall) return TakeWall(world, p, edits);
                if (world.Edits.BlockAt(p.Q, p.R, p.Level) != BlockKind.None) return TakeBlock(world, p.Q, p.R, p.Level, inv, edits, peer);
                if (IsGroundTop(world, p) && world.TreeAt(p.Q, p.R) is { } tree) return Fell(world, tree, inv, peer, edits);
                return default;
            case ToolKind.Shovel or ToolKind.Pickaxe:
                return DigCell(world, item, s, p) is { } cell ? Dig(world, item, cell.Q, cell.R, cell.Level, peer, edits) : default;
        }
        return item == ItemId.OakAcorn && p.IsTop && IsGroundTop(world, p) ? PlantAt(world, p.Q, p.R, inv, nowDays, edits) : default;
    }

    /// <summary>The axe takes one section of wall down; it drops as an Oak Wall.</summary>
    static UseResult TakeWall(IslandWorld world, Pick p, List<EditOp> edits)
    {
        var op = new EditOp(EditKind.RemoveWall, p.Q, p.R, Data: (byte)p.WallDir, Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (ax, ay) = Hex.Center(p.Q, p.R);
        var (bx, by) = Hex.Center(p.Q + Hex.Neighbors[p.WallDir].Dq, p.R + Hex.Neighbors[p.WallDir].Dr);
        world.Drops.Spawn(ItemId.OakWall, 1, (ax + bx) / 2, (ay + by) / 2, p.Level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, p.Q, p.R);
    }

    /// <summary>
    /// The cell a wall starts or ends in when you pick a face: the block's own
    /// cell if you pick a log or beam (the wall joins it), else the cell a block
    /// would go in (on top of the ground, or beside the face).
    /// </summary>
    public static (int Q, int R, int Level) WallCell(IslandWorld world, Pick p) =>
        !p.IsWall && world.Edits.BlockAt(p.Q, p.R, p.Level).IsSolid() ? (p.Q, p.R, p.Level) : p.PlaceCell;

    /// <summary>Longest wall one placement can make: both ends have to be within reach.</summary>
    public const int MaxWallLength = SimConfig.PlaceRange * 2;

    /// <summary>
    /// Why a wall can't run from cell (q, r, level) for <paramref name="length"/>
    /// steps toward neighbour <paramref name="dir"/> (0 to 5), or null if it can.
    /// It must be a straight run with both ends in reach, through tiles whose
    /// ground is no higher than the wall's foot and clear of trees; each end
    /// stands on something, or joins a block; and you need a Wall per new section.
    /// </summary>
    public static string? WallProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (dir < 0 || dir > 5 || length < 1 || length > MaxWallLength) return "Pick a second tile in a straight line.";
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel) return "Too high or too low.";
        var (dq, dr) = Hex.Neighbors[dir];
        int eq = q + dq * length, er = r + dr * length;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > SimConfig.PlaceRange || Hex.Distance(pq, pr, eq, er) > SimConfig.PlaceRange
            || MathF.Abs(level - s.Z) > SimConfig.PlaceRange) return "Out of reach.";

        for (int i = 0; i <= length; i++)
        {
            int hq = q + dq * i, hr = r + dr * i;
            int ground = world.NaturalHeight(hq, hr);
            if (ground != IslandWorld.NoGround && ground > level) return "The ground is in the way.";
            if (ground != IslandWorld.NoGround && world.TreeAt(hq, hr) != null && level < ground + IslandWorld.TreeSpan) return "A tree is in the way.";
        }
        bool Held(int hq, int hr) => world.IsSolid(hq, hr, level - 1) || world.Edits.BlockAt(hq, hr, level).IsSolid();
        if (!Held(q, r) || !Held(eq, er)) return "Each end needs something to stand on.";

        int cost = WallCost(world, q, r, level, dir, length);
        if (cost == 0) return "There's already a wall there.";
        if (inv.Count(ItemId.OakWall) < cost) return $"Needs {cost} Oak Walls.";
        return null;
    }

    /// <summary>Walls this run uses up: one per step, less any sections already standing.</summary>
    public static int WallCost(IslandWorld world, int q, int r, int level, int dir, int length)
    {
        if (dir < 0 || dir > 5) return 0;
        var (dq, dr) = Hex.Neighbors[dir];
        int cost = 0;
        for (int i = 0; i < length; i++)
            if (!world.Edits.HasWall(q + dq * i, r + dr * i, dir, level)) cost++;
        return cost;
    }

    /// <summary>Host: runs a wall from cell (q, r, level) for length steps toward dir, if allowed.</summary>
    public static UseResult PlaceWall(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length, List<EditOp> edits)
    {
        if (WallProblem(world, s, inv, q, r, level, dir, length) != null) return default;
        var (dq, dr) = Hex.Neighbors[dir];
        for (int i = 0; i < length; i++)
        {
            int hq = q + dq * i, hr = r + dr * i;
            if (world.Edits.HasWall(hq, hr, dir, level)) continue;
            var (wx, wy, wd) = WorldEdits.WallHome(hq, hr, dir);
            var op = new EditOp(EditKind.PlaceWall, wx, wy, Data: (byte)wd, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
            inv.Remove(ItemId.OakWall);
        }
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>
    /// Whether a block can go in cell (q, r, level): empty, within PlaceRange
    /// hexes and levels of the player, inside the build limits, against
    /// something solid (on top of, under, or beside it), clear of trees and
    /// saplings, and not inside anyone.
    /// </summary>
    public static bool CanPlaceAt(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> players)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.IsSolid(q, r, level)) return false;
        if (world.Edits.BlockAt(q, r, level) != BlockKind.None) return false;   // a torch is there
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > SimConfig.PlaceRange) return false;
        if (MathF.Abs(level - s.Z) > SimConfig.PlaceRange) return false;

        bool against = world.IsSolid(q, r, level - 1) || world.IsSolid(q, r, level + 1);
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!against && world.IsSolid(q + dq, r + dr, level)) against = true;
        if (!against) return false;

        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        if (inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r))) return false;

        foreach (var p in players)
            if (p.Mode == PlayerMode.Walking && IslandWorld.DistToCenter(p.X, p.Y, q, r) < IslandWorld.BlockRadius + SimConfig.BodyRadius + 0.5f
                && level + 1 > p.Z + 0.01f && level < p.Z + SimConfig.BodyHeight) return false;
        return true;
    }

    /// <summary>Host: puts the item's block in cell (q, r, level), if allowed.</summary>
    public static UseResult Place(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r, int level,
        IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        if (!ItemCatalog.Exists(item)) return default;
        var block = ItemCatalog.Get(item).Places;
        if (block == BlockKind.None || !inv.Has(item) || !CanPlaceAt(world, s, q, r, level, players)) return default;
        inv.Remove(item);
        var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)block, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>
    /// Where a torch goes when you point at a face, and how it is fixed: standing
    /// on the top of a solid cell, or hung on one of its sides like a sconce (in
    /// the cell beside it). Null if the face isn't one a torch can hold on to.
    /// </summary>
    /// <remarks>A rock (<paramref name="placing"/>) only lies on a top.</remarks>
    public static (int Q, int R, int Level, BlockKind Kind)? TorchSpot(IslandWorld world, Pick p, BlockKind placing = BlockKind.Torch)
    {
        if (p.IsWall || !world.IsSolid(p.Q, p.R, p.Level)) return null;
        var (q, r, level) = p.PlaceCell;
        if (!placing.IsTorch()) return p.IsTop ? (q, r, level, placing) : null;
        return (q, r, level, p.IsTop ? BlockKind.Torch : BlockKindExtensions.SideTorch((p.Side + 3) % 6));
    }

    /// <summary>Whether a torch fits in cell (q, r, level): empty, in reach, and clear of trees. It may share a cell with a player.</summary>
    public static bool CanPlaceTorch(IslandWorld world, in PlayerState s, int q, int r, int level)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.IsSolid(q, r, level)) return false;
        if (world.Edits.BlockAt(q, r, level) != BlockKind.None) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > SimConfig.PlaceRange || MathF.Abs(level - s.Z) > SimConfig.PlaceRange) return false;
        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        return !(inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r)));
    }

    static UseResult PlaceTorch(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, Pick p, List<EditOp> edits)
    {
        if (TorchSpot(world, p, ItemCatalog.Get(item).Places) is not { } spot || !CanPlaceTorch(world, s, spot.Q, spot.R, spot.Level) || !inv.Remove(item)) return default;
        var op = new EditOp(EditKind.PlaceBlock, spot.Q, spot.R, Data: (byte)spot.Kind, Level: spot.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, spot.Q, spot.R);
    }

    /// <summary>Is the picked cell a torch or a rock the player can reach? Those lift straight off into the inventory.</summary>
    public static bool CanPickUpTorch(IslandWorld world, in PlayerState s, Pick p) =>
        !p.IsWall && world.Edits.BlockAt(p.Q, p.R, p.Level) is var k && (k.IsTorch() || k == BlockKind.Rock) && InReach(world, s, p);

    /// <summary>Host: takes the picked torch off its spot, straight into the player's inventory.</summary>
    public static UseResult PickUpTorch(IslandWorld world, in PlayerState s, Inventory inv, Pick p, List<EditOp> edits)
    {
        if (!CanPickUpTorch(world, s, p)) return default;
        var item = ItemCatalog.ItemFor(world.Edits.BlockAt(p.Q, p.R, p.Level));
        var op = new EditOp(EditKind.RemoveBlock, p.Q, p.R, Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        inv.Add(item, 1);
        return new UseResult(UseOutcome.TookBlock, p.Q, p.R);
    }

    /// <summary>Does the torch in cell (q, r, level) still have what it was fixed to?</summary>
    public static bool TorchHeld(IslandWorld world, int q, int r, int level, BlockKind kind)
    {
        int mount = kind.TorchMount();
        return mount < 0 ? world.IsSolid(q, r, level - 1) : world.IsSolid(q + Hex.Neighbors[mount].Dq, r + Hex.Neighbors[mount].Dr, level);
    }

    /// <summary>
    /// Host: after something in column (q, r) was dug or taken away, any torch
    /// that stood on it or hung on its side comes loose and drops as an item.
    /// </summary>
    public static int BreakLooseTorches(IslandWorld world, int q, int r, List<EditOp> edits)
    {
        int broke = 0;
        for (int i = -1; i < 6; i++)
        {
            int tq = q, tr = r;
            if (i >= 0) { tq += Hex.Neighbors[i].Dq; tr += Hex.Neighbors[i].Dr; }
            var blocks = world.Edits.BlocksIn(tq, tr);
            for (int b = blocks.Count - 1; b >= 0; b--)
            {
                var (level, kind) = (blocks[b].Key, blocks[b].Value);
                if (!kind.IsLoose() || TorchHeld(world, tq, tr, level, kind)) continue;
                var op = new EditOp(EditKind.RemoveBlock, tq, tr, Level: level);
                world.Edits.Apply(op);
                edits.Add(op);
                SpillBlock(world, kind, tq, tr, level);
                broke++;
            }
        }
        return broke;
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
