using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Oak Floor (Miller, 0.2.3): boards laid on a surface. Like walls, a floor's edges run through
/// hex centres, so a tile along an edge is only part covered. Each tile is cut into six pieces by
/// the lines from its centre to its neighbours' centres; piece k lies between neighbours k and k + 1.
/// </summary>
public sealed partial class WorldEdits
{
    /// <summary>Every piece of a tile.</summary>
    public const byte WholeFloor = 0x3F;

    readonly Dictionary<(int Q, int R, int Level), byte> _boards = new();

    /// <summary>Which pieces of the floor of cell (q, r, level) have boards on: bit k for piece k. 0 for none.</summary>
    public byte BoardsAt(int q, int r, int level) => _boards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>Every boarded cell and its pieces.</summary>
    public IReadOnlyDictionary<(int Q, int R, int Level), byte> Boards => _boards;

    bool ApplyFloor(EditOp op)
    {
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.RemoveFloor) return _boards.Remove(key);
        byte had = BoardsAt(op.Q, op.R, op.Level), now = (byte)((had | op.Data) & WholeFloor);
        if (now == had) return false;
        _boards[key] = now;
        return true;
    }

    void FloorOps(List<EditOp> ops)
    {
        foreach (var ((q, r, level), mask) in _boards) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: mask, Level: level));
    }
}
