using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Oak Floor (Miller, 0.2.3): boards laid a piece at a time or over the area between two picked tiles, cut in kites
/// (Floor B) or, since 0.4.2, triangles (Floor A). See <see cref="FloorArea"/>.
/// </summary>
public static partial class ItemUse
{
    /// <summary>
    /// The tiles a floor from tile a to tile b lies on, each with the pieces of it covered (see <see cref="WorldEdits.BoardsAt"/>).
    /// Floor B (kites): the four-sided shape with the two tiles' centres at opposite corners and its sides along two hex
    /// directions, so it lines up with walls and only half covers the tiles along its edges; empty when b is a itself or
    /// in line with it. Floor A (triangles, 0.4.2): a rectangle with both end tiles whole.
    /// </summary>
    public static List<(int Q, int R, byte Mask)> FloorArea(int aq, int ar, int bq, int br, FloorShape shape = FloorShape.Kite) =>
        shape == FloorShape.Triangle ? TriangleArea(aq, ar, bq, br) : KiteArea(aq, ar, bq, br);

    /// <summary>Floor B (kites): see <see cref="FloorArea"/>.</summary>
    static List<(int Q, int R, byte Mask)> KiteArea(int aq, int ar, int bq, int br)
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

    /// <summary>
    /// Floor A (triangles, 0.4.2): the area is a rectangle on the ground: from the top edge of the higher
    /// of the two tiles to the bottom edge of the lower, and across from one tile to the other, both wholly in. A piece
    /// is in when its middle is. The top and bottom come out straight (tile edges run east-west); the ends are zigzags.
    /// </summary>
    static List<(int Q, int R, byte Mask)> TriangleArea(int aq, int ar, int bq, int br)
    {
        var area = new List<(int, int, byte)>();
        var (ax, ay) = Hex.Center(aq, ar);
        var (bx, by) = Hex.Center(bq, br);
        // Half a tile's height takes in a tile's own north and south pieces and none of the next tile's; a third of its
        // width does the same east and west.
        float padY = Hex.Width / 2f, padX = Hex.Width / 2.5f;
        float x0 = MathF.Min(ax, bx) - padX, x1 = MathF.Max(ax, bx) + padX, y0 = MathF.Min(ay, by) - padY, y1 = MathF.Max(ay, by) + padY;
        int reach = Hex.Distance(aq, ar, bq, br) + 1;
        for (int q = Math.Min(aq, bq) - 1; q <= Math.Max(aq, bq) + 1; q++)
            for (int r = Math.Min(ar, br) - reach; r <= Math.Max(ar, br) + reach; r++)
            {
                var (cx, cy) = Hex.Center(q, r);
                if (cx < x0 - Hex.Width || cx > x1 + Hex.Width || cy < y0 - Hex.Width || cy > y1 + Hex.Width) continue;
                byte mask = 0;
                for (int k = 0; k < 6; k++)
                {
                    var (mx, my) = WorldEdits.PieceMiddle(k, FloorShape.Triangle);
                    float px = cx + mx, py = cy + my;
                    if (px > x0 && px < x1 && py > y0 && py < y1) mask |= (byte)(1 << k);
                }
                if (mask != 0) area.Add((q, r, mask));
            }
        return area;
    }

    /// <summary>Can boards lie in cell (q, r, level): open, with the ground, a block or a platform right under it?</summary>
    public static bool FloorHeld(IslandWorld world, int q, int r, int level) =>
        !world.GroundAt(q, r, level) && (world.IsSolid(q, r, level - 1) || world.Edits.FloorAt(q, r, level));

    /// <summary>Is cell (q, r, level) open, so boards could lie across the bottom of it?</summary>
    public static bool FloorRoom(IslandWorld world, int q, int r, int level) =>
        level >= IslandWorld.MinLevel && level < IslandWorld.MaxLevel && !world.GroundAt(q, r, level);

    /// <summary>Something a floor can start from in this tile: a surface under it, or boards already there.</summary>
    public static bool FloorStart(IslandWorld world, int q, int r, int level) =>
        FloorHeld(world, q, r, level) || world.Edits.BoardsAt(q, r, level) != 0 || FloorOnWall(world, q, r, level);

    /// <summary>Does the top of a wall, fence or window frame end in this tile, just under the floor (Miller, 0.2.3: floors start from wall tops)?</summary>
    public static bool FloorOnWall(IslandWorld world, int q, int r, int level) =>
        !world.GroundAt(q, r, level) && world.Edits.WallTouches(q, r, level - 1);

    /// <summary>
    /// Can a single piece be boarded in this tile: on a surface, or out over nothing next to a tile that
    /// has a surface or boards (Miller, 0.2.3: floors may run over voids as long as they start from something solid)?
    /// </summary>
    public static bool FloorReach(IslandWorld world, int q, int r, int level)
    {
        if (!FloorRoom(world, q, r, level)) return false;
        if (FloorStart(world, q, r, level)) return true;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (FloorStart(world, q + dq, r + dr, level)) return true;
        return false;
    }

    /// <summary>
    /// The tiles a floor from a to b at this level would newly cover, with the new pieces of each. If either corner
    /// has something to start from, the floor runs over open air too; if not, only the tiles with a surface are boarded.
    /// </summary>
    public static List<(int Q, int R, byte Mask)> NewFloor(IslandWorld world, int aq, int ar, int bq, int br, int level, FloorShape shape = FloorShape.Kite)
    {
        var fresh = new List<(int, int, byte)>();
        bool anchored = FloorStart(world, aq, ar, level) || FloorStart(world, bq, br, level);
        foreach (var (q, r, mask) in FloorArea(aq, ar, bq, br, shape))
        {
            // Tiles already floored the other way are left as they are (0.4.2: a tile is all one shape).
            byte there = world.Edits.BoardsAt(q, r, level);
            if (there != 0 && world.Edits.ShapeAt(q, r, level) != shape) continue;
            byte add = (byte)(mask & ~there);
            if (add != 0 && (FloorHeld(world, q, r, level) || anchored && FloorRoom(world, q, r, level))) fresh.Add((q, r, add));
        }
        return fresh;
    }

    /// <summary>
    /// What laying a floor from a to b costs: one Oak Floor for each new piece of a tile, so six for a whole tile
    /// (Miller, 0.2.3: an Oak Floor is one piece, and a platform makes six).
    /// </summary>
    public static int FloorCost(IslandWorld world, int aq, int ar, int bq, int br, int level, FloorShape shape = FloorShape.Kite)
    {
        int cost = 0;
        foreach (var (_, _, mask) in NewFloor(world, aq, ar, bq, br, level, shape)) cost += System.Numerics.BitOperations.PopCount(mask);
        return cost;
    }

    /// <summary>
    /// Which of a tile's six pieces a point is in, from its offset from the tile's centre (in world or screen
    /// pixels alike, given the neighbours' offsets in the same units): see <see cref="WorldEdits.PieceIn"/>.
    /// </summary>
    public static int FloorPiece(float dx, float dy, Func<int, (float X, float Y)> neighbour, FloorShape shape = FloorShape.Kite) =>
        WorldEdits.PieceIn(dx, dy, neighbour, shape);

    /// <summary>How a floor item cuts a tile: kites (Floor B, and anything that is not a floor) or triangles (Floor A).</summary>
    public static FloorShape ShapeOf(ItemId item) => ItemCatalog.Find(item) is FloorItem f ? f.Shape : FloorShape.Kite;

    /// <summary>Is this item a floor (Oak Floor or, since 0.2.4, Stone Floor)?</summary>
    public static bool IsFloorItem(ItemId item) => ItemCatalog.Find(item) is FloorItem;

    /// <summary>The bits a PlaceFloor of this floor item carries besides its pieces.</summary>
    static byte FloorBits(ItemId item) => BuildMaterial.OfFloor(item) is { } made ? WorldEdits.FloorBitOf(made) : (byte)0;

    /// <summary>What a PlaceFloor of this floor item carries in Peer: its shape and its wood.</summary>
    static int FloorPeer(ItemId item) => WorldEdits.FloorPeer(BuildMaterial.OfFloor(item) ?? BuildMaterial.Oak, ShapeOf(item));

    /// <summary>As a piece: every piece of the tile not yet boarded, at one floor each (Miller, 0.4.1: Shift + click).</summary>
    public const int WholeTile = 6;

    /// <summary>The pieces of cell (q, r, level) that <paramref name="piece"/> would board: that one, or with <see cref="WholeTile"/> all still bare.</summary>
    public static byte FloorPieceMask(IslandWorld world, int q, int r, int level, int piece) =>
        piece == WholeTile ? (byte)(WorldEdits.WholeFloor & ~world.Edits.BoardsAt(q, r, level)) : (byte)(1 << piece);

    /// <summary>
    /// Why one piece (0 to 5) of the floor of cell (q, r, level), or with <see cref="WholeTile"/> the rest of the tile,
    /// can't be boarded, or null if it can. It costs one Oak (or Stone) Floor a piece.
    /// </summary>
    public static string? FloorPieceProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int piece, ItemId item = ItemId.OakFloor)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (piece < 0 || piece > WholeTile) return "Pick a part of a tile.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        if (!FloorReach(world, q, r, level)) return "A floor needs something to start from.";
        int need = System.Numerics.BitOperations.PopCount((uint)FloorPieceMask(world, q, r, level, piece));
        if (need == 0 || piece < WholeTile && (world.Edits.BoardsAt(q, r, level) & 1 << piece) != 0) return "Floor is already there.";
        if (world.Edits.BoardsAt(q, r, level) != 0 && world.Edits.ShapeAt(q, r, level) != ShapeOf(item))
            return world.Edits.ShapeAt(q, r, level) == FloorShape.Triangle ? "That tile is laid with Floor A." : "That tile is laid with Floor B.";
        if (!IsFloorItem(item) || inv.Count(item) < need) return $"Needs {need} {ItemCatalog.Get(IsFloorItem(item) ? item : ItemId.OakFloor).Name}.";
        return null;
    }

    /// <summary>Host: boards one piece of a tile, or the rest of it, if allowed.</summary>
    public static UseResult PlaceFloorPiece(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int piece, List<EditOp> edits, ItemId item = ItemId.OakFloor)
    {
        if (FloorPieceProblem(world, s, inv, q, r, level, piece, item) != null) return default;
        byte mask = FloorPieceMask(world, q, r, level, piece);
        var op = new EditOp(EditKind.PlaceFloor, q, r, Peer: FloorPeer(item), Data: (byte)(mask | FloorBits(item)), Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        inv.Remove(item, System.Numerics.BitOperations.PopCount((uint)mask));
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>Why a floor can't be laid from cell a to tile b at a's level, or null if it can. One Oak Floor per new piece.</summary>
    public static string? FloorProblem(IslandWorld world, in PlayerState s, Inventory inv, int aq, int ar, int level, int bq, int br, ItemId item = ItemId.OakFloor)
    {
        if (!IsFloorItem(item)) return "That is not a floor.";
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, aq, ar) > world.PlaceRange || Hex.Distance(pq, pr, bq, br) > world.PlaceRange
            || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        var shape = ShapeOf(item);
        var area = FloorArea(aq, ar, bq, br, shape);
        if (area.Count == 0) return "Pick a corner that is not in line with the first.";
        int cost = FloorCost(world, aq, ar, bq, br, level, shape);
        if (NewFloor(world, aq, ar, bq, br, level, shape).Count == 0)
        {
            foreach (var (q, r, _) in area) if (world.Edits.BoardsAt(q, r, level) != 0) return "Floor is already there.";
            return "A floor needs something to start from.";
        }
        if (inv.Count(item) < cost) return $"Needs {cost} {ItemCatalog.Get(item).Name}.";
        return null;
    }

    /// <summary>Host: lays the floor, if allowed.</summary>
    public static UseResult PlaceFloor(IslandWorld world, in PlayerState s, Inventory inv, int aq, int ar, int level, int bq, int br, List<EditOp> edits, ItemId item = ItemId.OakFloor)
    {
        if (FloorProblem(world, s, inv, aq, ar, level, bq, br, item) != null) return default;
        var shape = ShapeOf(item);
        var fresh = NewFloor(world, aq, ar, bq, br, level, shape);
        int cost = FloorCost(world, aq, ar, bq, br, level, shape);
        foreach (var (q, r, mask) in fresh)
        {
            var op = new EditOp(EditKind.PlaceFloor, q, r, Peer: FloorPeer(item), Data: (byte)(mask | FloorBits(item)), Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
        if (cost > 0) inv.Remove(item, cost);
        return new UseResult(UseOutcome.Placed, aq, ar);
    }

    /// <summary>The boarded cell a pick is on: the top of the ground, a block or a platform with boards on it.</summary>
    public static (int Q, int R, int Level)? FloorPicked(IslandWorld world, Pick p)
    {
        if (p.IsWall || !p.IsTop) return null;
        var cell = BlockCell(world, p);
        return world.Edits.BoardsAt(cell.Q, cell.R, cell.Level) != 0 ? cell : null;
    }

    /// <summary>Why a hatchet can't take up one piece of a tile's boards, or null if it can (Miller, 0.2.3: single pieces come up).</summary>
    public static string? TakeFloorPieceProblem(IslandWorld world, in PlayerState s, Inventory inv, ItemId tool, int q, int r, int level, int piece)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't do that right now.";
        if (piece < 0 || piece > 5 || (world.Edits.BoardsAt(q, r, level) & 1 << piece) == 0) return "No floor there.";
        var made = world.Edits.BoardMaterial(q, r, level, piece);
        if (made.Unbreakable) return "Nothing can break it.";
        if (ItemCatalog.ToolOf(tool) != made.TakenWith || !inv.Has(tool)) return $"Needs a {made.ToolName}.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        return null;
    }

    /// <summary>Host: a hatchet takes up one piece of a tile's boards, which drops as one Oak Floor.</summary>
    public static UseResult TakeFloorPiece(IslandWorld world, in PlayerState s, Inventory inv, ItemId tool, int q, int r, int level, int piece, List<EditOp> edits)
    {
        if (TakeFloorPieceProblem(world, s, inv, tool, q, r, level, piece) != null) return default;
        var made = world.Edits.BoardMaterial(q, r, level, piece);
        var shape = world.Edits.ShapeAt(q, r, level);
        Relay(world, q, r, level, (byte)(world.Edits.BoardsAt(q, r, level) & ~(1 << piece)), edits);
        var (x, y) = Hex.Center(q, r);
        var (mx, my) = WorldEdits.PieceMiddle(piece, shape);
        world.Drops.Spawn(made.FloorOf(shape), 1, x + mx, y + my, level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>Host: the floor of a cell becomes just these pieces, each keeping what it is made of.</summary>
    static void Relay(IslandWorld world, int q, int r, int level, byte keep, List<EditOp> edits)
    {
        var masks = new System.Collections.Generic.List<(byte Mask, byte Bit, int Peer)>();
        var shape = world.Edits.ShapeAt(q, r, level);
        foreach (var made in BuildMaterial.All) masks.Add(((byte)(world.Edits.BoardsOf(q, r, level, made) & keep), WorldEdits.FloorBitOf(made), WorldEdits.FloorPeer(made, shape)));
        var off = new EditOp(EditKind.RemoveFloor, q, r, Level: level);
        world.Edits.Apply(off); edits.Add(off);
        foreach (var (mask, bit, peer) in masks)
            if (mask != 0) { var on = new EditOp(EditKind.PlaceFloor, q, r, Peer: peer, Data: (byte)(mask | bit), Level: level); world.Edits.Apply(on); edits.Add(on); }
    }

    /// <summary>
    /// Host: takes up the floor of one tile, which drops as an Oak or Stone Floor for each piece that was down. With
    /// <paramref name="only"/> set, only the pieces made of that (a hatchet takes boards, a pickaxe flagstones).
    /// </summary>
    internal static UseResult TakeFloor(IslandWorld world, int q, int r, int level, List<EditOp> edits, BuildMaterial? only = null)
    {
        byte all = world.Edits.BoardsAt(q, r, level);
        byte take = only == null ? all : world.Edits.BoardsTakenWith(q, r, level, only.TakenWith);
        if (take == 0) return default;
        var drops = new System.Collections.Generic.List<(ItemId Item, int Count)>();
        var shape = world.Edits.ShapeAt(q, r, level);
        foreach (var made in BuildMaterial.All)
            drops.Add((made.FloorOf(shape), System.Numerics.BitOperations.PopCount((uint)(take & world.Edits.BoardsOf(q, r, level, made)))));
        if (take == all)
        {
            var op = new EditOp(EditKind.RemoveFloor, q, r, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
        else Relay(world, q, r, level, (byte)(all & ~take), edits);
        var (x, y) = Hex.Center(q, r);
        foreach (var (item, count) in drops)
            if (count > 0) world.Drops.Spawn(item, count, x, y, level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>
    /// Host, each tick: boards that no longer hang together with anything solid come up as Oak Floor, one for each
    /// piece. Boards stay while they have a surface under them or beside them, or join, tile to tile at the same level, boards that do.
    /// </summary>
    public static void SettleFloors(IslandWorld world, List<EditOp> edits)
    {
        if (world.Edits.Boards.Count == 0) return;
        bool anyLoose = false;
        foreach (var (cell, _) in world.Edits.Boards)
            if (!FloorHeld(world, cell.Q, cell.R, cell.Level)) { anyLoose = true; break; }
        if (!anyLoose) return;
        // On a surface, or right next to a tile that has one (a single piece can be laid there: see FloorReach).
        bool Anchored(int q, int r, int level)
        {
            if (FloorHeld(world, q, r, level) || FloorOnWall(world, q, r, level)) return true;
            foreach (var (dq, dr) in Hex.Neighbors)
                if (FloorHeld(world, q + dq, r + dr, level) || FloorOnWall(world, q + dq, r + dr, level)) return true;
            return false;
        }
        var held = new HashSet<(int Q, int R, int Level)>();
        var queue = new Queue<(int Q, int R, int Level)>();
        foreach (var (cell, _) in world.Edits.Boards)
            if (Anchored(cell.Q, cell.R, cell.Level) && held.Add(cell)) queue.Enqueue(cell);
        while (queue.Count > 0)
        {
            var (q, r, level) = queue.Dequeue();
            foreach (var (dq, dr) in Hex.Neighbors)
            {
                var next = (q + dq, r + dr, level);
                if (world.Edits.BoardsAt(next.Item1, next.Item2, level) != 0 && held.Add(next)) queue.Enqueue(next);
            }
        }
        List<(int Q, int R, int Level)>? loose = null;
        foreach (var (cell, _) in world.Edits.Boards)
            if (!held.Contains(cell)) (loose ??= new()).Add(cell);
        if (loose == null) return;
        foreach (var (q, r, level) in loose) TakeFloor(world, q, r, level, edits);
    }
}
