using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Oak Wall Stairs (Miller, 0.2.3): built into the side of an Oak Wall section, sharing its space.</summary>
public static partial class ItemUse
{
    /// <summary>
    /// Why wall stairs can't go on the section from home hex (q, r) toward dir (0 to 2) at this level, or null if they can:
    /// an Oak Wall has to stand there with no stairs on it yet, in reach, and you need the item.
    /// </summary>
    public static string? WallStairsProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int dir, int level)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (dir < 0 || dir > 2 || !world.Edits.HasWall(q, r, dir, level)) return "Wall stairs go on the side of a wall.";
        if (world.Edits.WallKindAt(q, r, dir, level) != WallKind.OakWall) return "Wall stairs need an Oak Wall.";
        if (world.Edits.WallStairAt(q, r, dir, level) != null) return "There are stairs on that wall already.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        int eq = q + Hex.Neighbors[dir].Dq, er = r + Hex.Neighbors[dir].Dr;
        if (Math.Min(Hex.Distance(pq, pr, q, r), Hex.Distance(pq, pr, eq, er)) > SimConfig.PlaceRange
            || MathF.Abs(level - s.Z) > SimConfig.PlaceRange) return "Out of reach.";
        if (!inv.Has(ItemId.OakWallStairs)) return "Needs Oak Wall Stairs.";
        return null;
    }

    /// <summary>Host: builds wall stairs into a wall section. up: climbing from the home hex to the neighbour; left: on that walker's left.</summary>
    public static UseResult PlaceWallStairs(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int dir, int level, bool up, bool left, List<EditOp> edits)
    {
        if (WallStairsProblem(world, s, inv, q, r, dir, level) != null) return default;
        inv.Remove(ItemId.OakWallStairs);
        var op = new EditOp(EditKind.PlaceWallStairs, q, r, Data: (byte)(dir | (up ? 4 : 0) | (left ? 8 : 0)), Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>Host: takes wall stairs off their wall; they drop as the item.</summary>
    static UseResult TakeWallStairs(IslandWorld world, WallStair st, List<EditOp> edits)
    {
        var op = new EditOp(EditKind.RemoveWallStairs, st.Q, st.R, Data: st.Dir, Level: st.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (ax, ay) = Hex.Center(st.Q, st.R);
        var (bx, by) = Hex.Center(st.Q + Hex.Neighbors[st.Dir].Dq, st.R + Hex.Neighbors[st.Dir].Dr);
        world.Drops.Spawn(ItemId.OakWallStairs, 1, (ax + bx) / 2, (ay + by) / 2, st.Level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, st.Q, st.R);
    }

    /// <summary>Host, each tick: wall stairs whose wall has gone (taken down, or swapped for a door) come off as the item.</summary>
    public static void SettleWallStairs(IslandWorld world, List<EditOp> edits)
    {
        if (world.Edits.WallStairCount == 0) return;
        List<WallStair>? loose = null;
        foreach (var st in world.Edits.WallStairs)
            if (!world.Edits.HasWall(st.Q, st.R, st.Dir, st.Level)) (loose ??= new()).Add(st);
        if (loose == null) return;
        foreach (var st in loose) TakeWallStairs(world, st, edits);
    }
}
