using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// Oak Floor (Miller, 0.2.3): boards laid on a surface. Like walls, a floor's edges run through
/// hex centres, so a tile along an edge is only part covered. Each tile is cut into six pieces by
/// the lines from its centre to its corners (0.4.2; before, kites cut toward the neighbours' centres); piece k is the triangle on the edge toward neighbour k.
/// </summary>
public sealed partial class WorldEdits
{
    /// <summary>Every piece of a tile.</summary>
    public const byte WholeFloor = 0x3F;
    /// <summary>On a PlaceFloor: the pieces it lays are Stone Floor (0.2.4).</summary>
    public const byte StoneFloorBit = 0x40;
    /// <summary>On a PlaceFloor: the pieces it lays are Marble Floor (0.3.3).</summary>
    public const byte MarbleFloorBit = 0x80;
    /// <summary>On a PlaceFloor: the pieces it lays are Cosmium Floor (0.4.2): both make bits at once, which nothing else sends.</summary>
    public const byte CosmiumFloorBits = StoneFloorBit | MarbleFloorBit;

    /// <summary>The bits a PlaceFloor carries for pieces of this make (none for oak).</summary>
    public static byte FloorBitOf(BuildMaterial material) =>
        material == BuildMaterial.Stone ? StoneFloorBit : material == BuildMaterial.Marble ? MarbleFloorBit
        : material == BuildMaterial.Cosmium ? CosmiumFloorBits : (byte)0;

    /// <summary>The make a PlaceFloor's bits say its pieces are.</summary>
    public static BuildMaterial FloorMaterialOf(byte data) => (data & CosmiumFloorBits) switch
    {
        CosmiumFloorBits => BuildMaterial.Cosmium,
        StoneFloorBit => BuildMaterial.Stone,
        MarbleFloorBit => BuildMaterial.Marble,
        _ => BuildMaterial.Oak,
    };

    readonly Dictionary<(int Q, int R, int Level), byte> _boards = new();
    /// <summary>Which pieces of each boarded cell are flagstones (Stone Floor) rather than oak boards.</summary>
    readonly Dictionary<(int Q, int R, int Level), byte> _stoneBoards = new();

    /// <summary>Which pieces are marble (Marble Floor, 0.3.3).</summary>
    readonly Dictionary<(int Q, int R, int Level), byte> _marbleBoards = new();

    /// <summary>Which pieces are Cosmium (0.4.2).</summary>
    readonly Dictionary<(int Q, int R, int Level), byte> _cosmiumBoards = new();

    /// <summary>Which pieces of the floor of cell (q, r, level) are Cosmium Floor: bit k for piece k.</summary>
    public byte CosmiumBoardsAt(int q, int r, int level) => _cosmiumBoards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>Which pieces of the floor of cell (q, r, level) are Stone Floor: bit k for piece k.</summary>
    public byte StoneBoardsAt(int q, int r, int level) => _stoneBoards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>Which pieces of the floor of cell (q, r, level) are Marble Floor: bit k for piece k.</summary>
    public byte MarbleBoardsAt(int q, int r, int level) => _marbleBoards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>The pieces of a cell's floor that are of this make, a bit for each of the six.</summary>
    public byte BoardsOf(int q, int r, int level, BuildMaterial material) =>
        material == BuildMaterial.Stone ? StoneBoardsAt(q, r, level)
        : material == BuildMaterial.Marble ? MarbleBoardsAt(q, r, level)
        : material == BuildMaterial.Cosmium ? CosmiumBoardsAt(q, r, level)
        : (byte)(BoardsAt(q, r, level) & ~StoneBoardsAt(q, r, level) & ~MarbleBoardsAt(q, r, level) & ~CosmiumBoardsAt(q, r, level));

    /// <summary>The pieces of a cell's floor that this kind of tool takes up (a pickaxe: stone and marble).</summary>
    public byte BoardsTakenWith(int q, int r, int level, Driftlanders.Core.Items.ToolKind tool)
    {
        byte m = 0;
        foreach (var made in BuildMaterial.All) if (made.TakenWith == tool && !made.Unbreakable) m |= BoardsOf(q, r, level, made);
        return m;
    }

    /// <summary>What piece (0 to 5) of a cell's floor is made of.</summary>
    public BuildMaterial BoardMaterial(int q, int r, int level, int piece) =>
        (StoneBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Stone
        : (MarbleBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Marble
        : (CosmiumBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Cosmium : BuildMaterial.Oak;

    /// <summary>Which pieces of the floor of cell (q, r, level) have boards on: bit k for piece k. 0 for none.</summary>
    public byte BoardsAt(int q, int r, int level) => _boards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>Every boarded cell and its pieces.</summary>
    public IReadOnlyDictionary<(int Q, int R, int Level), byte> Boards => _boards;

    readonly Dictionary<(int, int), List<int>> _boardLevels = new();

    /// <summary>The levels at which a hex has boards (for finding the ones over or under a point).</summary>
    public IReadOnlyList<int> BoardLevels(int q, int r) => _boardLevels.TryGetValue((q, r), out var l) ? l : System.Array.Empty<int>();

    /// <summary>
    /// Which of a tile's six pieces a point is in, from its offset from the tile's centre in world pixels:
    /// piece k is the triangle from the centre to the whole edge the tile shares with neighbour k (0.4.2).
    /// </summary>
    public static int PieceAt(float dx, float dy) => PieceIn(dx, dy, k => Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr));

    /// <summary>
    /// Which piece a point is in, from its offset from the tile's centre, given the neighbours' centres in the same
    /// units (world or screen pixels). Piece k (Miller, 0.4.2: "triangles with the outside edge along an entire side
    /// of the hex") runs from the centre out to the two corners of the edge toward neighbour k; those corners lie
    /// toward neighbours k - 1 and k, and k and k + 1, together.
    /// </summary>
    public static int PieceIn(float dx, float dy, System.Func<int, (float X, float Y)> neighbour)
    {
        for (int k = 0; k < 6; k++)
        {
            var (ax, ay) = PieceCorner(k, 0, neighbour);
            var (bx, by) = PieceCorner(k, 1, neighbour);
            float det = ax * by - ay * bx;
            float s = (dx * by - dy * bx) / det, t = (ax * dy - ay * dx) / det;
            if (s >= 0 && t >= 0) return k;
        }
        return 0;
    }

    /// <summary>A corner of piece k's outer edge (<paramref name="end"/> 0 or 1), from the tile's centre, in the neighbours' units.</summary>
    public static (float X, float Y) PieceCorner(int k, int end, System.Func<int, (float X, float Y)> neighbour)
    {
        var mid = neighbour(k);
        var side = neighbour(end == 0 ? (k + 5) % 6 : (k + 1) % 6);
        return ((mid.X + side.X) / 3f, (mid.Y + side.Y) / 3f);
    }

    /// <summary>The middle of piece k, from the tile's centre, in world pixels: a third of the way toward neighbour k.</summary>
    public static (float X, float Y) PieceMiddle(int k)
    {
        var (x, y) = Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
        return (x / 3f, y / 3f);
    }

    bool ApplyFloor(EditOp op)
    {
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.RemoveFloor)
        {
            _stoneBoards.Remove(key);
            _marbleBoards.Remove(key);
            _cosmiumBoards.Remove(key);
            if (!_boards.Remove(key)) return false;
            if (_boardLevels.TryGetValue((op.Q, op.R), out var gone)) { gone.Remove(op.Level); if (gone.Count == 0) _boardLevels.Remove((op.Q, op.R)); }
            return true;
        }
        byte had = BoardsAt(op.Q, op.R, op.Level), now = (byte)((had | op.Data) & WholeFloor);
        if (now == had) return false;
        _boards[key] = now;
        byte fresh = (byte)(now & ~had);
        var made = FloorMaterialOf(op.Data);
        Mark(_stoneBoards, made == BuildMaterial.Stone);
        Mark(_marbleBoards, made == BuildMaterial.Marble);
        Mark(_cosmiumBoards, made == BuildMaterial.Cosmium);
        void Mark(Dictionary<(int Q, int R, int Level), byte> of, bool these)
        {
            byte m = of.TryGetValue(key, out var was) ? was : (byte)0;
            m = these ? (byte)(m | fresh) : (byte)(m & ~fresh);
            if (m != 0) of[key] = m; else of.Remove(key);
        }
        if (had == 0)
        {
            if (!_boardLevels.TryGetValue((op.Q, op.R), out var levels)) _boardLevels[(op.Q, op.R)] = levels = new();
            levels.Add(op.Level);
        }
        return true;
    }

    void FloorOps(List<EditOp> ops)
    {
        foreach (var ((q, r, level), mask) in _boards)
        {
            // Oak pieces as they always were, then any flagstones (so a save with none is unchanged).
            byte stone = StoneBoardsAt(q, r, level), marble = MarbleBoardsAt(q, r, level), cosmium = CosmiumBoardsAt(q, r, level);
            byte oak = (byte)(mask & ~stone & ~marble & ~cosmium);
            if (oak != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: oak, Level: level));
            if (stone != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: (byte)(stone | StoneFloorBit), Level: level));
            if (marble != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: (byte)(marble | MarbleFloorBit), Level: level));
            if (cosmium != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Data: (byte)(cosmium | CosmiumFloorBits), Level: level));
        }
    }
}
