using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

public enum UseOutcome : byte { Nothing, Hit, Felled, Planted, Placed, TookBlock, DugHit, Dug, Filled }

public readonly record struct UseResult(UseOutcome Outcome, int Q, int R, int Logs = 0, int Acorns = 0);

/// <summary>
/// A face of a solid cell, picked with the mouse: the cell (Q, R, Level) and
/// which face. Side -1 is its top; 0 to 5 is the side toward Hex.Neighbors[Side].
/// </summary>
public readonly record struct Pick(int Q, int R, int Level, sbyte Side = -1)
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
    public bool IsWall => Side >= WallSide && Side < HungTorch;

    /// <summary>
    /// Sides from HungTorch up name a torch hung on the log or beam in cell (Q, R, Level):
    /// the one on that block's side HungFace (0 to 5).
    /// </summary>
    public const sbyte HungTorch = 9;
    public bool IsHung => Side >= HungTorch;
    public int HungFace => Side - HungTorch;
    public int WallDir => Side - WallSide;

    /// <summary>Where a block placed against this face goes: on top, or beside it at the same level. For a wall: the tile it starts in.</summary>
    public (int Q, int R, int Level) PlaceCell =>
        Side < 0 ? (Q, R, Level + 1) : IsWall || IsHung ? (Q, R, Level) : (Q + Hex.Neighbors[Side].Dq, R + Hex.Neighbors[Side].Dr, Level);
}
