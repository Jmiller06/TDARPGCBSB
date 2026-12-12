using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Oak Floor (Miller, 0.2.3): boards laid over the area between two picked tiles. The area is the
/// four-sided shape with those tiles' centres at opposite corners and its sides along two hex
/// directions, so it lines up with walls and only half covers the tiles along its edges.
/// </summary>
public static partial class ItemUse
{
    /// <summary>
    /// The tiles a floor from tile a to tile b lies on, each with the pieces of it covered
    /// (see <see cref="WorldEdits.BoardsAt"/>). Empty when b is a itself or in line with it: that has no area.
    /// </summary>
    public static List<(int Q, int R, byte Mask)> FloorArea(int aq, int ar, int bq, int br)
    {
        var area = new List<(int, int, byte)>();
        int dq = bq - aq, dr = br - ar;
        for (int i = 0; i < 6; i++)
        {
            // b = a + m steps one way + n steps the next way round: true for just one pair of neighbouring directions.
            var (uq, ur) = Hex.Neighbors[i];
            var (vq, vr) = Hex.Neighbors[(i + 1) % 6];
            int det = uq * vr - ur * vq;
            int m = (dq * vr - dr * vq) / det, n = (uq * dr - ur * dq) / det;
            if (m < 1 || n < 1) continue;
            for (int a = 0; a <= m; a++)
                for (int b = 0; b <= n; b++)
                {
                    byte mask = 0;
                    for (int k = 0; k < 6; k++)
                    {
                        // The middle of piece k, a quarter of the way toward each of the two neighbours it lies between.
                        var (kq, kr) = Hex.Neighbors[k];
                        var (lq, lr) = Hex.Neighbors[(k + 1) % 6];
                        float pq = a * uq + b * vq + 0.25f * (kq + lq), pr = a * ur + b * vr + 0.25f * (kr + lr);
                        float s = (pq * vr - pr * vq) / det, t = (uq * pr - ur * pq) / det;
                        if (s > 0 && s < m && t > 0 && t < n) mask |= (byte)(1 << k);
                    }
                    if (mask != 0) area.Add((aq + a * uq + b * vq, ar + a * ur + b * vr, mask));
                }
            break;
        }
        return area;
    }

    /// <summary>Can boards lie in cell (q, r, level): open, with the ground, a block or a platform right under it?</summary>
    public static bool FloorHeld(IslandWorld world, int q, int r, int level) =>
        !world.GroundAt(q, r, level) && (world.IsSolid(q, r, level - 1) || world.Edits.FloorAt(q, r, level));

    /// <summary>The tiles a floor from a to b at this level would newly cover, with the new pieces of each.</summary>
    public static List<(int Q, int R, byte Mask)> NewFloor(IslandWorld world, int aq, int ar, int bq, int br, int level)
    {
        var fresh = new List<(int, int, byte)>();
        foreach (var (q, r, mask) in FloorArea(aq, ar, bq, br))
        {
            byte add = (byte)(mask & ~world.Edits.BoardsAt(q, r, level));
            if (add != 0 && FloorHeld(world, q, r, level)) fresh.Add((q, r, add));
        }
        return fresh;
    }

    /// <summary>Why a floor can't be laid from cell a to tile b at a's level, or null if it can. One Oak Floor per tile it newly covers.</summary>
    public static string? FloorProblem(IslandWorld world, in PlayerState s, Inventory inv, int aq, int ar, int level, int bq, int br)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, aq, ar) > SimConfig.PlaceRange || Hex.Distance(pq, pr, bq, br) > SimConfig.PlaceRange
            || MathF.Abs(level - s.Z) > SimConfig.PlaceRange) return "Out of reach.";
        var area = FloorArea(aq, ar, bq, br);
        if (area.Count == 0) return "Pick a corner that is not in line with the first.";
        int cost = NewFloor(world, aq, ar, bq, br, level).Count;
        if (cost == 0)
        {
            foreach (var (q, r, _) in area) if (FloorHeld(world, q, r, level)) return "Floor is already there.";
            return "A floor needs a surface to lie on.";
        }
        if (inv.Count(ItemId.OakFloor) < cost) return $"Needs {cost} Oak Floor.";
        return null;
    }

    /// <summary>Host: lays the floor, if allowed.</summary>
    public static UseResult PlaceFloor(IslandWorld world, in PlayerState s, Inventory inv, int aq, int ar, int level, int bq, int br, List<EditOp> edits)
    {
        if (FloorProblem(world, s, inv, aq, ar, level, bq, br) != null) return default;
        var fresh = NewFloor(world, aq, ar, bq, br, level);
        foreach (var (q, r, mask) in fresh)
        {
            var op = new EditOp(EditKind.PlaceFloor, q, r, Data: mask, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
        inv.Remove(ItemId.OakFloor, fresh.Count);
        return new UseResult(UseOutcome.Placed, aq, ar);
    }

    /// <summary>The boarded cell a pick is on: the top of the ground, a block or a platform with boards on it.</summary>
    public static (int Q, int R, int Level)? FloorPicked(IslandWorld world, Pick p)
    {
        if (p.IsWall || !p.IsTop) return null;
        var cell = BlockCell(world, p);
        return world.Edits.BoardsAt(cell.Q, cell.R, cell.Level) != 0 ? cell : null;
    }

    /// <summary>Host: takes up the boards of one tile, which drop as one Oak Floor.</summary>
    static UseResult TakeFloor(IslandWorld world, int q, int r, int level, List<EditOp> edits)
    {
        var op = new EditOp(EditKind.RemoveFloor, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (x, y) = Hex.Center(q, r);
        world.Drops.Spawn(ItemId.OakFloor, 1, x, y, level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>Host, each tick: boards whose surface has gone (dug out, or the block or platform taken) come up as an Oak Floor.</summary>
    public static void SettleFloors(IslandWorld world, List<EditOp> edits)
    {
        if (world.Edits.Boards.Count == 0) return;
        List<(int Q, int R, int Level)>? loose = null;
        foreach (var (cell, _) in world.Edits.Boards)
            if (!FloorHeld(world, cell.Q, cell.R, cell.Level)) (loose ??= new()).Add(cell);
        if (loose == null) return;
        foreach (var (q, r, level) in loose) TakeFloor(world, q, r, level, edits);
    }
}
