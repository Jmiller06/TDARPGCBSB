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

    readonly Dictionary<(int, int), List<int>> _boardLevels = new();

    /// <summary>The levels at which a hex has boards (for finding the ones over or under a point).</summary>
    public IReadOnlyList<int> BoardLevels(int q, int r) => _boardLevels.TryGetValue((q, r), out var l) ? l : System.Array.Empty<int>();

    /// <summary>
    /// Which of a tile's six pieces a point is in, from its offset from the tile's centre in world pixels:
    /// piece k lies between neighbours k and k + 1.
    /// </summary>
    public static int PieceAt(float dx, float dy)
    {
        for (int k = 0; k < 6; k++)
        {
            var (ax, ay) = Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
            var (bx, by) = Hex.Center(Hex.Neighbors[(k + 1) % 6].Dq, Hex.Neighbors[(k + 1) % 6].Dr);
            float det = ax * by - ay * bx;
            float s = (dx * by - dy * bx) / det, t = (ax * dy - ay * dx) / det;
            if (s >= 0 && t >= 0) return k;
        }
        return 0;
    }

    bool ApplyFloor(EditOp op)
    {
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.RemoveFloor)
        {
            if (!_boards.Remove(key)) return false;
            if (_boardLevels.TryGetValue((op.Q, op.R), out var gone)) { gone.Remove(op.Level); if (gone.Count == 0) _boardLevels.Remove((op.Q, op.R)); }
            return true;
        }
        byte had = BoardsAt(op.Q, op.R, op.Level), now = (byte)((had | op.Data) & WholeFloor);
        if (now == had) return false;
        _boards[key] = now;
        if (had == 0)
        {
            if (!_boardLevels.TryGetValue((op.Q, op.R), out var levels)) _boardLevels[(op.Q, op.R)] = levels = new();
            levels.Add(op.Level);
        }
        return true;
    }

    void FloorOps(List<EditOp> ops)
    {
        foreach (var ((q, r, level), mask) in _boards) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: mask, Level: level));
    }
}
