using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// The two ways a tile's floor is cut into six pieces (Miller, 0.4.2). Each boarded tile is all one or all the other.
/// A PlaceFloor carries it in Peer, so floors laid before there were two are kites, as they were.
/// </summary>
public enum FloorShape : byte
{
    /// <summary>Floor B, the first floors (0.2.3): cut by the lines from the centre to the neighbours' centres, so edges
    /// line up with walls. Piece k lies between neighbours k and k + 1, round the corner there.</summary>
    Kite = 0,
    /// <summary>Floor A (0.4.2): cut by the lines from the centre to the corners. Piece k is the triangle on the whole edge
    /// toward neighbour k.</summary>
    Triangle = 1,
}

/// <summary>
/// Oak Floor (Miller, 0.2.3): boards laid on a surface. Each tile is cut into six pieces, kites (Floor B, edges on the
/// wall lines through hex centres) or, since 0.4.2, triangles on the tile's edges (Floor A): see <see cref="FloorShape"/>.
/// </summary>
public sealed partial class WorldEdits
{
    /// <summary>The boarded cells whose pieces are triangles (Floor A); every other boarded cell is kites.</summary>
    readonly HashSet<(int Q, int R, int Level)> _triangles = new();

    /// <summary>How the floor of cell (q, r, level) is cut: what is down there, or kites where nothing is.</summary>
    public FloorShape ShapeAt(int q, int r, int level) => _triangles.Contains((q, r, level)) ? FloorShape.Triangle : FloorShape.Kite;

    /// <summary>The shape a PlaceFloor lays.</summary>
    public static FloorShape ShapeOf(EditOp op) => (FloorShape)(op.Peer & 1);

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

    /// <summary>The make a PlaceFloor says its pieces are: by its Data bits, and for wood by bits 1 and 2 of its Peer (0.4.4: maple, pine).</summary>
    public static BuildMaterial FloorMaterialOf(EditOp op) => (op.Data & CosmiumFloorBits) switch
    {
        CosmiumFloorBits => BuildMaterial.Cosmium,
        StoneFloorBit => BuildMaterial.Stone,
        MarbleFloorBit => BuildMaterial.Marble,
        _ => BuildMaterial.Of((Wood)Math.Min((op.Peer >> 1) & 3, 2)),
    };

    /// <summary>What a PlaceFloor carries in Peer: the shape in bit 0, the wood in bits 1 and 2.</summary>
    public static int FloorPeer(BuildMaterial material, FloorShape shape) => (int)shape | (int)material.Wood << 1;

    /// <summary>Which pieces are maple or pine boards (0.4.4).</summary>
    readonly Dictionary<(int Q, int R, int Level), byte> _mapleBoards = new(), _pineBoards = new();
    public byte MapleBoardsAt(int q, int r, int level) => _mapleBoards.TryGetValue((q, r, level), out var m) ? m : (byte)0;
    public byte PineBoardsAt(int q, int r, int level) => _pineBoards.TryGetValue((q, r, level), out var m) ? m : (byte)0;
    /// <summary>Which pieces are anything but oak.</summary>
    byte NotOakAt(int q, int r, int level) =>
        (byte)(StoneBoardsAt(q, r, level) | MarbleBoardsAt(q, r, level) | CosmiumBoardsAt(q, r, level) | MapleBoardsAt(q, r, level) | PineBoardsAt(q, r, level));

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
        : material == BuildMaterial.Maple ? MapleBoardsAt(q, r, level)
        : material == BuildMaterial.Pine ? PineBoardsAt(q, r, level)
        : (byte)(BoardsAt(q, r, level) & ~NotOakAt(q, r, level));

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
        : (CosmiumBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Cosmium
        : (MapleBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Maple
        : (PineBoardsAt(q, r, level) & 1 << piece) != 0 ? BuildMaterial.Pine : BuildMaterial.Oak;

    /// <summary>Which pieces of the floor of cell (q, r, level) have boards on: bit k for piece k. 0 for none.</summary>
    public byte BoardsAt(int q, int r, int level) => _boards.TryGetValue((q, r, level), out var m) ? m : (byte)0;

    /// <summary>Every boarded cell and its pieces.</summary>
    public IReadOnlyDictionary<(int Q, int R, int Level), byte> Boards => _boards;

    readonly Dictionary<(int, int), List<int>> _boardLevels = new();

    /// <summary>The levels at which a hex has boards (for finding the ones over or under a point).</summary>
    public IReadOnlyList<int> BoardLevels(int q, int r) => _boardLevels.TryGetValue((q, r), out var l) ? l : System.Array.Empty<int>();

    /// <summary>Which of a tile's six pieces a point is in, from its offset from the tile's centre in world pixels.</summary>
    public static int PieceAt(float dx, float dy, FloorShape shape) => PieceIn(dx, dy, WorldNeighbour, shape);

    static (float X, float Y) WorldNeighbour(int k) => Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);

    /// <summary>
    /// Which piece a point is in, from its offset from the tile's centre, given the neighbours' centres in the same
    /// units (world or screen pixels). Each piece is the wedge between two rays from the centre (<see cref="PieceRay"/>).
    /// </summary>
    public static int PieceIn(float dx, float dy, System.Func<int, (float X, float Y)> neighbour, FloorShape shape)
    {
        for (int k = 0; k < 6; k++)
        {
            var (ax, ay) = PieceRay(k, 0, neighbour, shape);
            var (bx, by) = PieceRay(k, 1, neighbour, shape);
            float det = ax * by - ay * bx;
            float s = (dx * by - dy * bx) / det, t = (ax * dy - ay * dx) / det;
            if (s >= 0 && t >= 0) return k;
        }
        return 0;
    }

    /// <summary>
    /// One side of piece k (<paramref name="end"/> 0 or 1), from the tile's centre, in the neighbours' units. A kite runs
    /// from neighbour k's centre to neighbour k + 1's. A triangle (Miller, 0.4.2: "triangles with the outside edge along
    /// an entire side of the hex") runs to the two corners of the edge toward neighbour k; those corners lie toward
    /// neighbours k - 1 and k, and k and k + 1, together.
    /// </summary>
    public static (float X, float Y) PieceRay(int k, int end, System.Func<int, (float X, float Y)> neighbour, FloorShape shape)
    {
        if (shape == FloorShape.Kite) return neighbour(end == 0 ? k : (k + 1) % 6);
        var mid = neighbour(k);
        var side = neighbour(end == 0 ? (k + 5) % 6 : (k + 1) % 6);
        return ((mid.X + side.X) / 3f, (mid.Y + side.Y) / 3f);
    }

    /// <summary>The middle of piece k, from the tile's centre, in world pixels.</summary>
    public static (float X, float Y) PieceMiddle(int k, FloorShape shape)
    {
        if (shape == FloorShape.Triangle)
        {
            var (x, y) = WorldNeighbour(k);
            return (x / 3f, y / 3f);
        }
        var (ax, ay) = WorldNeighbour(k);
        var (bx, by) = WorldNeighbour((k + 1) % 6);
        return ((ax + bx) * 0.2f, (ay + by) * 0.2f);
    }

    bool ApplyFloor(EditOp op)
    {
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.RemoveFloor)
        {
            _stoneBoards.Remove(key);
            _marbleBoards.Remove(key);
            _cosmiumBoards.Remove(key);
            _mapleBoards.Remove(key);
            _pineBoards.Remove(key);
            _triangles.Remove(key);
            if (!_boards.Remove(key)) return false;
            if (_boardLevels.TryGetValue((op.Q, op.R), out var gone)) { gone.Remove(op.Level); if (gone.Count == 0) _boardLevels.Remove((op.Q, op.R)); }
            return true;
        }
        byte had = BoardsAt(op.Q, op.R, op.Level), now = (byte)((had | op.Data) & WholeFloor);
        if (now == had) return false;
        // A tile's floor is all one shape (0.4.2): pieces of the other shape don't go in among it.
        var shape = ShapeOf(op);
        if (had != 0 && ShapeAt(op.Q, op.R, op.Level) != shape) return false;
        if (shape == FloorShape.Triangle) _triangles.Add(key); else _triangles.Remove(key);
        _boards[key] = now;
        byte fresh = (byte)(now & ~had);
        var made = FloorMaterialOf(op);
        Mark(_stoneBoards, made == BuildMaterial.Stone);
        Mark(_marbleBoards, made == BuildMaterial.Marble);
        Mark(_cosmiumBoards, made == BuildMaterial.Cosmium);
        Mark(_mapleBoards, made == BuildMaterial.Maple);
        Mark(_pineBoards, made == BuildMaterial.Pine);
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
            byte maple = MapleBoardsAt(q, r, level), pine = PineBoardsAt(q, r, level);
            byte oak = (byte)(mask & ~NotOakAt(q, r, level));
            int shape = (int)ShapeAt(q, r, level);   // 0, kites, for every floor laid before Floor A: their saves are unchanged
            if (oak != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape, Data: oak, Level: level));
            if (stone != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape, Data: (byte)(stone | StoneFloorBit), Level: level));
            if (marble != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape, Data: (byte)(marble | MarbleFloorBit), Level: level));
            if (cosmium != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape, Data: (byte)(cosmium | CosmiumFloorBits), Level: level));
            if (maple != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape | (int)Wood.Maple << 1, Data: maple, Level: level));
            if (pine != 0) ops.Add(new EditOp(EditKind.PlaceFloor, q, r, Peer: shape | (int)Wood.Pine << 1, Data: pine, Level: level));
        }
    }
}
