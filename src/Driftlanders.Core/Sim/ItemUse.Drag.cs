using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>What a press, drag and release puts down of an item: an area on one level, or a pillar up or down from the first cell.</summary>
public enum DragShape : byte { None, Area, Pillar }

/// <summary>
/// Click and drag placing (Miller, 0.5.2): platforms and ground over the area between two tiles, as floors go, and
/// core blocks in a pillar. The client previews <see cref="DragCells"/> and the host lays the same cells.
/// </summary>
public static partial class ItemUse
{
    /// <summary>
    /// The whole tiles between tile a and tile b: those with their middle in the rectangle that has the two middles at
    /// its corners. Neighbouring columns sit half a tile apart, so between two tiles level with each other the
    /// columns in between take the tile half a step south.
    /// </summary>
    public static List<(int Q, int R)> TileArea(int aq, int ar, int bq, int br)
    {
        var area = new List<(int, int)>();
        // Heights in half tiles: 2r + q.
        int lo = Math.Min(2 * ar + aq, 2 * br + bq), hi = Math.Max(2 * ar + aq, 2 * br + bq);
        if (lo == hi) hi++;
        int step = Math.Sign(bq - aq);
        for (int q = aq; ; q += step)
        {
            for (int h = lo; h <= hi; h++)
                if (((h - q) & 1) == 0) area.Add((q, (h - q) / 2));
            if (q == bq) break;
        }
        return area;
    }

    /// <summary>
    /// The cells a drag from cell a to cell b would fill, from the first outward. An area lies all at a's level, skips
    /// tiles with something in the way and, like a floor, runs out over open air from whatever holds it. A pillar stands
    /// in a's tile, to b's level, and ends early at the first cell that is taken or out of reach.
    /// </summary>
    public static List<(int Q, int R, int Level)> DragCells(IslandWorld world, in PlayerState s, ItemId item, bool high,
        int aq, int ar, int level, int bq, int br, int toLevel, IEnumerable<PlayerState> players)
    {
        var cells = new List<(int, int, int)>();
        if (ItemCatalog.Find(item) is not { Drags: not DragShape.None } def) return cells;
        var kind = def.Places.IsPlatform() ? def.Places.AsPlatform(high) : def.Places;
        if (def.Drags == DragShape.Pillar)
        {
            if (!CanPlaceAt(world, s, aq, ar, level, players)) return cells;
            int step = toLevel < level ? -1 : 1;
            for (int lv = level; ; lv += step)
            {
                if (lv != level && !CanPlaceAt(world, s, aq, ar, lv, players, held: true)) break;
                cells.Add((aq, ar, lv));
                if (lv == toLevel) break;
            }
            return cells;
        }
        var open = new HashSet<(int, int)>();
        var next = new Queue<(int Q, int R)>();
        foreach (var (q, r) in TileArea(aq, ar, bq, br))
        {
            if (!(kind.IsPlatform() ? CanPlacePlatformAt(world, s, q, r, level, players, kind, held: true, near: true)
                : CanFillAt(world, s, q, r, level, players, held: true, near: true))) continue;
            if (kind.IsPlatform() ? PlatformHeld(world, q, r, level) : BlockHeld(world, q, r, level)) next.Enqueue((q, r));
            else open.Add((q, r));
        }
        while (next.TryDequeue(out var at))
        {
            cells.Add((at.Q, at.R, level));
            foreach (var (dq, dr) in Hex.Neighbors)
                if (open.Remove((at.Q + dq, at.R + dr))) next.Enqueue((at.Q + dq, at.R + dr));
        }
        return cells;
    }

    /// <summary>Why a drag that would fill these cells can't be laid, or null if it can. One item a cell.</summary>
    public static string? DragProblem(IslandWorld world, in PlayerState s, Inventory inv, ItemId item, int cells, int aq, int ar, int level, int bq, int br)
    {
        if (ItemCatalog.Find(item) is not { Drags: not DragShape.None } def) return "That is put down one at a time.";
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, aq, ar) > world.PlaceRange || def.Drags == DragShape.Area && Hex.Distance(pq, pr, bq, br) > world.PlaceRange
            || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        if (cells == 0) return "There is no room there.";
        return !world.IsCanvas && inv.Count(item) < cells ?   // (a builder's kit never runs out)
             $"Needs {cells} {def.Name}." : null;
    }

    /// <summary>Host: lays a drag, if allowed.</summary>
    public static UseResult PlaceDrag(IslandWorld world, in PlayerState s, Inventory inv, ItemId item, bool high,
        int aq, int ar, int level, int bq, int br, int toLevel, IEnumerable<PlayerState> players, List<EditOp> edits)
    {
        // Reach first: what comes over the network could name tiles any distance apart.
        if (DragProblem(world, s, inv, item, 1, aq, ar, level, bq, br) != null) return default;
        var cells = DragCells(world, s, item, high, aq, ar, level, bq, br, toLevel, players);
        if (DragProblem(world, s, inv, item, cells.Count, aq, ar, level, bq, br) != null) return default;
        var def = ItemCatalog.Get(item);
        bool ground = def.Fills != TileKind.Sky;
        byte data = ground ? (byte)def.Fills : (byte)(def.Places.IsPlatform() ? def.Places.AsPlatform(high) : def.Places);
        foreach (var (q, r, lv) in cells)
        {
            var op = new EditOp(ground ? EditKind.FillGround : EditKind.PlaceBlock, q, r, Data: data, Level: lv);
            world.Edits.Apply(op);
            edits.Add(op);
        }
        inv.Remove(item, Math.Min(cells.Count, inv.Count(item)));
        return new UseResult(ground ? UseOutcome.Filled : UseOutcome.Placed, aq, ar);
    }
}
