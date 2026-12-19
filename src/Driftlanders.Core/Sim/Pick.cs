using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

public enum UseOutcome : byte { Nothing, Hit, Felled, Planted, Placed, TookBlock, DugHit, Dug, Filled, Shimmered }

public readonly record struct UseResult(UseOutcome Outcome, int Q, int R, int Logs = 0, int Acorns = 0);

/// <summary>
/// A face of a solid cell, picked with the mouse: the cell (Q, R, Level) and
/// which face. Side -1 is its top; 0 to 5 is the side toward Hex.Neighbors[Side].
/// </summary>
/// <param name="High">On a side: the mouse was on its top half (0.4.1). A platform put against it goes in the top quarter of the space beside it.</param>
public readonly record struct Pick(int Q, int R, int Level, sbyte Side = -1, bool High = false)
{
    public bool IsTop => Side < 0;

    /// <summary>
    /// As a side: the platform across the bottom of the cell, and not the torch, rock or
    /// block that shares the cell with it. It still counts as a top.
    /// </summary>
    public const sbyte Floor = -2;
    public bool IsFloor => Side == Floor;

    /// <summary>
    /// Sides from WallSide up name a wall section instead of a cell's face: the
    /// one from hex (Q, R) toward neighbour Side - WallSide (0 to 2) at Level.
    /// </summary>
    public const sbyte WallSide = 6;
    /// <summary>The section running due east from hex (Q, R) at Level (0.3, the fourth axis): its line is Hex.East.</summary>
    public const sbyte EastWall = 15;
    /// <summary>The half section running due west from hex (Q, R) at Level (0.3.1): its line is Hex.West.</summary>
    public const sbyte WestWall = 16;
    public bool IsWall => Side >= WallSide && Side < HungTorch || Side is EastWall or WestWall;

    /// <summary>The pick naming the wall section from (q, r) along home line <paramref name="dir"/> (0 to 2, Hex.East or Hex.West).</summary>
    public static Pick Wall(int q, int r, int level, int dir) => new(q, r, level, dir == Hex.East ? EastWall : dir == Hex.West ? WestWall : (sbyte)(WallSide + dir));

    /// <summary>
    /// Sides from HungTorch up name a torch hung on the log or beam in cell (Q, R, Level):
    /// the one on that block's side HungFace (0 to 5).
    /// </summary>
    public const sbyte HungTorch = 9;
    public bool IsHung => Side >= HungTorch && Side < EastWall;
    public int HungFace => Side - HungTorch;
    public int WallDir => Side == EastWall ? Hex.East : Side == WestWall ? Hex.West : Side - WallSide;

    /// <summary>Where a block placed against this face goes: on top, or beside it at the same level. For a wall: the tile it starts in.</summary>
    public (int Q, int R, int Level) PlaceCell =>
        Side < 0 ? (Q, R, Level + 1) : IsWall || IsHung ? (Q, R, Level) : (Q + Hex.Neighbors[Side].Dq, R + Hex.Neighbors[Side].Dr, Level);
}
