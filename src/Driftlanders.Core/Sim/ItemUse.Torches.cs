using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Torches: standing on the floor or hung on a side, picked up again, and coming loose when their support goes.</summary>
public static partial class ItemUse
{
    /// <summary>
    /// Where a torch goes when you point at a face, and how it is fixed: standing
    /// on the top of a solid cell, or hung on one of its sides like a sconce (in
    /// the cell beside it). Null if the face isn't one a torch can hold on to.
    /// </summary>
    /// <remarks>A rock (<paramref name="placing"/>) only lies on a top.</remarks>
    public static (int Q, int R, int Level, BlockKind Kind)? TorchSpot(IslandWorld world, Pick p, BlockKind placing = BlockKind.Torch)
    {
        // On a platform it stands in the platform's own cell.
        if (OnPlatformTop(world, p)) return (p.Q, p.R, p.Level, placing.IsTorch() ? BlockKind.Torch : placing);
        if (p.IsWall || p.IsHung || !world.IsSolid(p.Q, p.R, p.Level)) return null;
        // On the side of a log or beam it hangs in that block's own cell, and leaves the space beside it free.
        if (!p.IsTop && placing.IsTorch() && !world.GroundAt(p.Q, p.R, p.Level) && world.Edits.BlockAt(p.Q, p.R, p.Level).IsSolid())
            return (p.Q, p.R, p.Level, BlockKindExtensions.TorchOn(p.Side));
        var (q, r, level) = p.PlaceCell;
        if (!placing.IsTorch()) return p.IsTop ? (q, r, level, placing) : null;
        return (q, r, level, p.IsTop ? BlockKind.Torch : BlockKindExtensions.SideTorch((p.Side + 3) % 6));
    }

    /// <summary>
    /// The side face mirrored front to back (Miller, 0.4.1: Shift with a torch in hand): front left (south-west) is back
    /// left (north-west), front middle (south) is back middle (north), front right (south-east) is back right (north-east),
    /// and the other way round. Tops, walls and hung torches are left as they are.
    /// </summary>
    public static Pick MirrorFace(Pick p) =>
        p.Side is >= 0 and < 6 ? p with { Side = (sbyte)((7 - p.Side) % 6) } : p;

    /// <summary>Whether a torch fits in cell (q, r, level): empty, in reach, and clear of trees. It may share a cell with a player.</summary>
    public static bool CanPlaceTorch(IslandWorld world, in PlayerState s, int q, int r, int level, BlockKind kind = BlockKind.Torch)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (kind.TorchFace() is >= 0 and var face)
        {
            // Hung on the block in this cell: that side must be bare, and not up against ground or another block.
            var (dq, dr) = Hex.Neighbors[face];
            if (!world.Edits.BlockAt(q, r, level).IsSolid() || world.Edits.Has(q, r, level, kind) || world.IsSolid(q + dq, r + dr, level)
                || world.Edits.HasWall(q, r, face, level)) return false;   // nor where a wall joins the block
            var (hq, hr) = Hex.FromPixel(s.X, s.Y);
            return Hex.Distance(hq, hr, q, r) <= world.PlaceRange && MathF.Abs(level - s.Z) <= world.PlaceRange;
        }
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.IsSolid(q, r, level)) return false;
        if (world.Edits.BlockAt(q, r, level) is var there && there != BlockKind.None && !there.IsPlatform()) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || MathF.Abs(level - s.Z) > world.PlaceRange) return false;
        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        return !(inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r)));
    }

    internal static UseResult PlaceTorch(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, Pick p, List<EditOp> edits)
    {
        if (TorchSpot(world, p, ItemCatalog.Get(item).Places) is not { } spot || !CanPlaceTorch(world, s, spot.Q, spot.R, spot.Level, spot.Kind) || !inv.Remove(item)) return default;
        var op = new EditOp(EditKind.PlaceBlock, spot.Q, spot.R, Data: (byte)spot.Kind, Level: spot.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, spot.Q, spot.R);
    }

    /// <summary>Is the picked cell a torch or a rock the player can reach? Those lift straight off into the inventory.</summary>
    public static bool CanPickUpTorch(IslandWorld world, in PlayerState s, Pick p) =>
        !p.IsWall && Picked(world, p) is var k && (k.IsTorch() || k == BlockKind.Rock) && InReach(world, s, p);

    /// <summary>Host: takes the picked torch off its spot, straight into the player's inventory.</summary>
    public static UseResult PickUpTorch(IslandWorld world, in PlayerState s, Inventory inv, Pick p, List<EditOp> edits)
    {
        if (!CanPickUpTorch(world, s, p)) return default;
        var kind = Picked(world, p);
        var item = ItemCatalog.ItemFor(kind);
        var op = new EditOp(EditKind.RemoveBlock, p.Q, p.R, Data: p.IsHung ? (byte)kind : (byte)0, Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        inv.Add(item, 1);
        return new UseResult(UseOutcome.TookBlock, p.Q, p.R);
    }

    /// <summary>Does the torch in cell (q, r, level) still have what it was fixed to?</summary>
    public static bool TorchHeld(IslandWorld world, int q, int r, int level, BlockKind kind)
    {
        if (kind.TorchFace() >= 0) return world.Edits.BlockAt(q, r, level).IsSolid();   // hung on the block in its own cell
        int mount = kind.TorchMount();
        return mount < 0 ? world.IsSolid(q, r, level - 1) || world.Edits.FloorAt(q, r, level) : world.IsSolid(q + Hex.Neighbors[mount].Dq, r + Hex.Neighbors[mount].Dr, level);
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
                // (A ladder with nothing left to hang from comes down too, and then the ones that hung from it.)
                if (kind.IsLadder() ? LadderHeld(world, tq, tr, level, kind) : !kind.IsLoose() || TorchHeld(world, tq, tr, level, kind)) continue;
                var op = new EditOp(EditKind.RemoveBlock, tq, tr, Data: kind.TorchFace() >= 0 ? (byte)kind : (byte)0, Level: level);
                world.Edits.Apply(op);
                edits.Add(op);
                SpillBlock(world, kind, tq, tr, level);
                broke++;
            }
        }
        return broke;
    }
}
