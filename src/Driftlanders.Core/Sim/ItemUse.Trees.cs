using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Chopping trees down, planting acorns and saplings growing up.</summary>
public static partial class ItemUse
{
    public static int HitsToFell(TreeSize size) => size switch { TreeSize.Small => 3, TreeSize.Medium => 4, _ => 5 };

    public static int LogsFrom(TreeSize size) => size switch { TreeSize.Small => 2, TreeSize.Medium => 3, _ => 5 };

    /// <summary>The hex a seed would be planted in.</summary>
    public static (int Q, int R) PlantTile(in PlayerState s)
    {
        var (rx, ry) = Reach(s);
        return Hex.FromPixel(rx, ry);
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

    internal static UseResult Chop(IslandWorld world, in PlayerState s, Inventory inv, int peer, List<EditOp> edits)
    {
        if (ChopTarget(world, s) is not { } tree)
        {
            // No tree: take the highest block in front that's no higher than your head.
            var (q, r) = PlantTile(s);
            var blocks = world.Edits.BlocksIn(q, r);
            for (int i = blocks.Count - 1; i >= 0; i--)
                if (blocks[i].Key < s.Z + s.Height && blocks[i].Key >= s.Z - 1)
                    return TakeBlock(world, q, r, blocks[i].Key, inv, edits, peer);
            return default;
        }
        return Fell(world, tree, inv, peer, edits);
    }

    internal static UseResult Fell(IslandWorld world, Tree tree, Inventory inv, int peer, List<EditOp> edits)
    {
        var key = (tree.Q, tree.R);
        int hits = world.Edits.ChopHits.GetValueOrDefault(key) + 1;
        edits.Add(new EditOp(EditKind.ChopHit, tree.Q, tree.R, Peer: peer));
        if (hits < HitsToFell(tree.Size))
        {
            world.Edits.ChopHits[key] = hits;
            return new UseResult(UseOutcome.Hit, tree.Q, tree.R);
        }

        var op = new EditOp(EditKind.RemoveTree, tree.Q, tree.R);
        world.Edits.Apply(op);
        edits.Add(op);
        int logs = LogsFrom(tree.Size);
        // Rolled from the tree's place and the moment it fell: 1 to 3 acorns, 2 to 5 sticks.
        uint roll = Hash.Mix(world.Seed, tree.Q, tree.R, 31 + world.Edits.Version);
        int acorns = 1 + (int)(roll % 3), sticks = 2 + (int)((roll >> 8) % 4);
        // Everything tumbles out in two rings around the stump.
        int ground = world.NaturalHeight(tree.Q, tree.R);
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
        return new UseResult(UseOutcome.Felled, tree.Q, tree.R, logs, acorns);
    }

    internal static UseResult Plant(IslandWorld world, in PlayerState s, Inventory inv, double nowDays, List<EditOp> edits)
    {
        var (tx, ty) = PlantTile(s);
        return PlantAt(world, tx, ty, inv, nowDays, edits);
    }

    internal static UseResult PlantAt(IslandWorld world, int q, int r, Inventory inv, double nowDays, List<EditOp> edits)
    {
        if (!world.CanPlantAt(q, r) || !inv.Remove(ItemId.OakAcorn)) return default;
        var op = new EditOp(EditKind.PlantSapling, q, r, nowDays);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Planted, q, r);
    }

    /// <summary>
    /// Host: grows saplings that are a day old, unless someone is standing
    /// on the spot (they'd be stuck in the trunk); those try again later.
    /// </summary>
    /// <summary>
    /// Host, each tick: cells on Lush Grass that this tick's edits left clear (tall grass cut, a
    /// block taken, Lush Grass put down) get a sprout, due LushRegrowDays from now; sprouts that
    /// are due grow into tall grass where the cell is still clear and still on Lush Grass.
    /// </summary>
    public static void SproutGrass(IslandWorld world, double nowDays, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        int n = edits.Count;
        for (int i = 0; i < n; i++)
        {
            var op = edits[i];
            int level = op.Kind switch { EditKind.RemoveBlock => op.Level, EditKind.FillGround => op.Level + 1, _ => int.MinValue };
            if (level == int.MinValue || world.Edits.Sprouts.ContainsKey((op.Q, op.R, level)) || !LushAndClear(world, op.Q, op.R, level)) continue;
            var sprout = new EditOp(EditKind.SproutGrass, op.Q, op.R, nowDays + SimConfig.LushRegrowDays, Level: level);
            world.Edits.Apply(sprout);
            edits.Add(sprout);
        }
        List<(int, int, int)>? due = null;
        foreach (var (key, day) in world.Edits.Sprouts)
            if (nowDays >= day) (due ??= new()).Add(key);
        if (due == null) return;
        foreach (var (q, r, level) in due)
        {
            if (!LushAndClear(world, q, r, level)) { world.Edits.DropSprout(q, r, level); continue; }
            var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.TallGrass, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
    }

    /// <summary>Is cell (q, r, level) empty, with Lush Grass right under it and the open sky (or at least air) over it?</summary>
    static bool LushAndClear(IslandWorld world, int q, int r, int level) =>
        world.CellKind(q, r, level - 1) == TileKind.GrassDark && !world.GroundAt(q, r, level)
        && world.Edits.BlockAt(q, r, level) == BlockKind.None && !world.Edits.FloorAt(q, r, level) && world.TreeAt(q, r) == null && !world.Edits.HasSapling(q, r);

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
}
