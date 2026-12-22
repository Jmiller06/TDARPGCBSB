using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Ladders (Miller, 0.4.4): hung in the cell beside a wall or a block, and one under another as far down as there is
/// room, so that a chain of them can be let down a cliff from the top.
/// </summary>
public static partial class ItemUse
{
    /// <summary>The kind of ladder that hangs against the neighbour toward <paramref name="side"/> (0 to 5).</summary>
    public static BlockKind LadderOn(int side) => BlockCatalog.RopeLadder.Turned(side);

    /// <summary>
    /// Where a ladder goes when you point at something with one in hand, and how it hangs. On the side of ground or of a
    /// Core Block: in the cell beside it, against that side. On a ladder, or on a side that has one already: under the
    /// lowest ladder of that chain. Null if there is nowhere.
    /// </summary>
    public static (int Q, int R, int Level, BlockKind Kind)? LadderSpot(IslandWorld world, Pick p)
    {
        if (p.IsWall || p.IsHung) return null;
        (int Q, int R, int Level, int Side) top;
        if (world.Edits.BlockAt(p.Q, p.R, p.Level) is var here && here.IsLadder() && !p.IsFloor) top = (p.Q, p.R, p.Level, here.LadderSide());
        else if (p.Side is >= 0 and < 6 && world.IsSolid(p.Q, p.R, p.Level))
        {
            var (q, r, level) = p.PlaceCell;
            int side = (p.Side + 3) % 6;
            if (world.Edits.BlockAt(q, r, level) is var there && there.IsLadder() && there.LadderSide() == side) top = (q, r, level, side);
            else return (q, r, level, LadderOn(side));
        }
        else return null;
        int foot = top.Level;
        while (world.Edits.BlockAt(top.Q, top.R, foot - 1) is var under && under.IsLadder() && under.LadderSide() == top.Side) foot--;
        return (top.Q, top.R, foot - 1, LadderOn(top.Side));
    }

    /// <summary>Does the ladder in cell (q, r, level) have something to hang from: the solid cell it is against, or a ladder like it over it?</summary>
    public static bool LadderHeld(IslandWorld world, int q, int r, int level, BlockKind kind)
    {
        int side = kind.LadderSide();
        if (side < 0) return false;
        if (world.IsSolid(q + Hex.Neighbors[side].Dq, r + Hex.Neighbors[side].Dr, level)) return true;
        return world.Edits.BlockAt(q, r, level + 1) == kind;
    }

    /// <summary>
    /// Whether a ladder can hang in cell (q, r, level): what was pointed at is in reach (the foot of a long chain need not
    /// be), the cell is empty, it has something to hang from, and no tree stands there.
    /// </summary>
    public static bool CanPlaceLadder(IslandWorld world, in PlayerState s, Pick p, int q, int r, int level, BlockKind kind)
    {
        if (s.Mode != PlayerMode.Walking || !InReach(world, s, p)) return false;
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.IsSolid(q, r, level)) return false;
        if (world.Edits.BlockAt(q, r, level) != BlockKind.None || world.Edits.FloorAt(q, r, level) || world.Edits.BoardsAt(q, r, level) != 0) return false;
        if (!LadderHeld(world, q, r, level, kind)) return false;
        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        return !(inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r)));
    }

    internal static UseResult PlaceLadder(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, Pick p, List<EditOp> edits)
    {
        if (LadderSpot(world, p) is not { } spot || !CanPlaceLadder(world, s, p, spot.Q, spot.R, spot.Level, spot.Kind) || !inv.Remove(item)) return default;
        var op = new EditOp(EditKind.PlaceBlock, spot.Q, spot.R, Data: (byte)spot.Kind, Level: spot.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, spot.Q, spot.R);
    }
}
