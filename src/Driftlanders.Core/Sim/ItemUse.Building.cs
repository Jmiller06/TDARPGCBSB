using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Placing and taking blocks, loose rocks and ore nodes, and running walls.</summary>
public static partial class ItemUse
{
    /// <summary>Tool hits it takes to break a surface ore node open.</summary>
    public static int NodeHits => BlockCatalog.Get(BlockKind.IncendiumNode).Hits;

    /// <summary>
    /// A tool knocks a block loose: it drops where it stood, as an item to pick
    /// up. An ore node takes a few hits, then breaks into ore and rocks.
    /// </summary>
    internal static UseResult TakeBlock(IslandWorld world, int q, int r, int level, Inventory inv, List<EditOp> edits, int peer = 0, BlockKind which = BlockKind.None)
    {
        // which: that very thing where the cell holds more than one (the platform from under what stands on it, a torch off a beam).
        var kind = which != BlockKind.None ? which : world.Edits.BlockAt(q, r, level);
        if (kind == BlockKind.None) return default;
        var def = BlockCatalog.Find(kind);
        if (def is { Hits: > 1 })
        {
            int hits = world.Edits.DigHits.GetValueOrDefault((q, r, level)) + 1;
            edits.Add(new EditOp(EditKind.DigHit, q, r, Peer: peer, Level: level));
            if (hits < def.Hits)
            {
                world.Edits.DigHits[(q, r, level)] = hits;
                return new UseResult(UseOutcome.DugHit, q, r);
            }
            world.Edits.DigHits.Remove((q, r, level));
        }
        if (kind == BlockKind.StoneKiln) SpillKilnFuel(world, q, r, level);   // the fuel not yet lit comes out with it
        int crops = BlockCatalog.Find(kind) is PlantBlock ? world.Edits.CropsAt(q, r, level) : 1;   // every plant in the cell (0.3.3)
        var op = new EditOp(EditKind.RemoveBlock, q, r, Data: (byte)which, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        SpillBlock(world, kind, q, r, level, crops);
        return new UseResult(UseOutcome.TookBlock, q, r);
    }

    /// <summary>
    /// How many pieces, how many rocks and how many of its bonus (and of what) a thing that breaks holds on a hex, fixed
    /// by the spot; for one that has grown back there, by <paramref name="again"/> too.
    /// </summary>
    public static (int Ore, int Rocks, int Bonus, ItemId BonusItem) NodeYield(IslandWorld world, BlockType node, int q, int r, int again = 0)
    {
        int seed = world.Seed ^ again;
        uint roll = Hash.Mix(seed, q, r, 61);
        var (least, most) = node.Rocks;
        var (few, many) = node.Pieces;
        int bonus = 0;
        var item = ItemId.None;
        if (node.Bonus is { } b)
        {
            float luck = Hash.Unit(seed, q, r, salt: 67);
            bonus = luck < b.Two ? 2 : luck < b.Two + b.One ? 1 : 0;
            if (bonus > 0) item = b.Items[(int)(Hash.Mix(seed, q, r, 69) % (uint)b.Items.Length)];
        }
        return (few + (int)(roll % (uint)(many - few + 1)), least + (int)((roll >> 8) % (uint)(most - least + 1)), bonus, item);
    }

    /// <summary>Drops what a block that just came away turns into: itself as an item, or for one that breaks (an ore node) its ore and rocks.</summary>
    /// <param name="count">How many of it (a cell of tilled soil holding several plants, 0.3.3).</param>
    public static void SpillBlock(IslandWorld world, BlockKind kind, int q, int r, float level, int count = 1)
    {
        var (cx, cy) = Hex.Center(q, r);
        // A Stone Hermit with the ground gone from under it comes out (0.4.4). In a world with no room for one it was just a stone.
        if (kind.HidesHermit() && world.Mobs.AddHermit(cx, cy, level, kind == BlockKind.BigHermitNode) != 0) return;
        if (BlockCatalog.Find(kind) is { BreaksInto: not ItemId.None } breaking)
        {
            // One the seed grew always holds the same; one that grew back holds something new each time.
            int again = kind.IsNode() && world.Edits.Regrown.Remove((q, r)) ? Random.Shared.Next(1, int.MaxValue) : 0;
            var (ore, rocks, bonus, extra) = NodeYield(world, breaking, q, r, again);
            int all = ore + rocks + bonus;
            for (int i = 0; i < all; i++)
            {
                float a = i * MathF.Tau / all + 0.4f;
                world.Drops.Spawn(i < ore ? breaking.BreaksInto : i < ore + rocks ? ItemId.Rock : extra, 1, cx + MathF.Cos(a) * 5f, cy + MathF.Sin(a) * 5f, level + 0.2f, 4f + i % 3);
            }
        }
        else if (ItemCatalog.ItemFor(kind) is var item && item != ItemId.None)
            world.Drops.Spawn(item, count, cx, cy, level + 0.2f, 3f);
    }

    /// <summary>
    /// Host: a pickaxe strikes a Stone Hermit that was passing for a Stone Node (Miller, 0.4.4). The blow counts, the
    /// stone gets up, and it goes for whoever struck it. False when the world has no room for another creature: then it
    /// is a stone like any other.
    /// </summary>
    internal static bool WakeHermit(IslandWorld world, int q, int r, int level, BlockKind kind, int damage, int peer, List<EditOp> edits)
    {
        var (cx, cy) = Hex.Center(q, r);
        if (world.Mobs.AddHermit(cx, cy, level, kind == BlockKind.BigHermitNode, peer, damage) == 0) return false;
        edits.Add(new EditOp(EditKind.DigHit, q, r, Peer: peer, Level: level));
        var gone = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
        world.Edits.Apply(gone);
        edits.Add(gone);
        return true;
    }

    /// <summary>
    /// Host, at midnight (Miller, 0.4.4): each node broken on a Rocky island has a 16% chance to be back, where its spot is
    /// still free and has ground under it. The ore is what it was; a stone one may be a Stone Hermit this time.
    /// </summary>
    public static void RegrowNodes(IslandWorld world, Random rng, List<EditOp> edits)
    {
        List<EditOp>? back = null;
        foreach (var ((q, r), level) in world.Edits.Taken)
        {
            if (world.NaturalFeature(q, r) is not { } was || !was.Kind.IsNode() || world.Gen(q, r).Biome != Biome.Rocky) continue;
            if (!NodeSpotFree(world, q, r, level) || rng.NextDouble() >= SimConfig.NodeRegrowChance) continue;
            var kind = was.Kind.IsStoneNode() ? IslandWorld.StoneNodeOrHermit((float)rng.NextDouble()) : was.Kind;
            (back ??= new()).Add(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        }
        if (back == null) return;
        foreach (var op in back) { world.Edits.Apply(op); edits.Add(op); }
    }

    /// <summary>Is the cell empty, with solid ground (not something built) under it, and no floor or wall in it?</summary>
    static bool NodeSpotFree(IslandWorld world, int q, int r, int level) =>
        world.GroundAt(q, r, level - 1) && !world.GroundAt(q, r, level) && world.Edits.BlockAt(q, r, level) == BlockKind.None
        && !world.Edits.FloorAt(q, r, level) && !world.Edits.WallTouches(q, r, level);

    /// <summary>The axe takes one section of wall down; it drops as an Oak Wall.</summary>
    internal static UseResult TakeWall(IslandWorld world, Pick p, List<EditOp> edits)
    {
        var kind = world.Edits.WallKindAt(p.Q, p.R, p.WallDir, p.Level);
        var op = new EditOp(EditKind.RemoveWall, p.Q, p.R, Data: (byte)WorldEdits.WallData(p.WallDir), Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (ax, ay) = Hex.Center(p.Q, p.R);
        var (bx, by) = Hex.LineEnd(p.Q, p.R, p.WallDir);
        world.Drops.Spawn(WallItem(kind), 1, (ax + bx) / 2, (ay + by) / 2, p.Level + 0.3f, 3f);
        return new UseResult(UseOutcome.TookBlock, p.Q, p.R);
    }

    /// <summary>
    /// The cell a wall starts or ends in when you pick a face: the block's own
    /// cell if you pick a log or beam (the wall joins it), else the cell a block
    /// would go in (on top of the ground, or beside the face).
    /// </summary>
    public static (int Q, int R, int Level) WallCell(IslandWorld world, Pick p) =>
        !p.IsWall && world.Edits.BlockAt(p.Q, p.R, p.Level).IsSolid() ? (p.Q, p.R, p.Level) : BlockCell(world, p);

    /// <summary>Longest wall one placement can make: both ends have to be within reach.</summary>
    public const int MaxWallLength = SimConfig.PlaceRange * 2;

    /// <summary>Longest wall one placement can make in this world (on a Creator Canvas, much longer).</summary>
    public static int MaxWallLengthIn(IslandWorld world) => Math.Min(world.PlaceRange * 2, 250);   // (a wall's length travels as one byte)

    /// <summary>
    /// Why a wall can't run from cell (q, r, level) for <paramref name="length"/>
    /// steps toward neighbour <paramref name="dir"/> (0 to 5), or null if it can.
    /// It must be a straight run with both ends in reach, through tiles whose
    /// ground is no higher than the wall's foot and clear of trees; one end
    /// starts from something (the rest may hang in the air); and you need a Wall per new section.
    /// </summary>
    public static string? WallProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length, WallKind kind = WallKind.OakWall)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (dir < 0 || dir > 7 || length < 1 || length > MaxWallLengthIn(world)) return "Pick a second tile in a straight line.";
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel) return "Too high or too low.";
        var (eq, er) = Hex.RunEndHex(q, r, dir, length);
        // Due east or west an odd number of halves ends between two hexes (0.3.1).
        bool endsBetween = dir >= Hex.East && length % 2 == 1;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || Hex.Distance(pq, pr, eq, er) > world.PlaceRange
            || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";

        string? Clear(int hq, int hr)
        {
            int ground = world.NaturalHeight(hq, hr);
            if (ground != IslandWorld.NoGround && ground > level) return "The ground is in the way.";
            if (ground != IslandWorld.NoGround && world.TreeAt(hq, hr) != null && level < ground + IslandWorld.TreeSpan) return "A tree is in the way.";
            return null;
        }
        if (Clear(q, r) is { } first) return first;
        for (int i = 0; i < length; i++)
        {
            var (hq, hr, hd) = Hex.RunSection(q, r, dir, i);
            if (Clear(hq, hr) is { } why) return why;
            // An east-west half also runs along the edge between the two hexes of the next column (0.3).
            if (hd >= Hex.East)
            {
                var (n, so) = Hex.Between(hq, hr, hd);
                if ((Clear(n.Q, n.R) ?? Clear(so.Q, so.R)) is { } between) return between;
            }
        }
        if (!endsBetween && Clear(eq, er) is { } last) return last;
        // One end has to start from something: ground, a block or a platform under it, a block in its
        // tile, or a wall already there or under it. From there it may run out over nothing (Miller, 2026-12-10).
        bool WallAt(int hq, int hr, int lv)
        {
            for (int d = 0; d < 8; d++) if (world.Edits.HasWall(hq, hr, d, lv)) return true;
            return false;
        }
        bool Held(int hq, int hr) => world.IsSolid(hq, hr, level - 1) || world.Edits.BlockAt(hq, hr, level).IsSolid() || world.Edits.FloorAt(hq, hr, level)
            || WallAt(hq, hr, level) || WallAt(hq, hr, level - 1);
        bool EndHeld()
        {
            if (!endsBetween) return Held(eq, er);
            // Between two hexes: held by either of them, or by the half already standing on from the hex beyond.
            var (lq, lr, ld) = Hex.RunSection(q, r, dir, length - 1);
            var (n, so) = Hex.Between(lq, lr, ld);
            var (bq, br) = (lq + Hex.Lines[ld].Dq, lr + Hex.Lines[ld].Dr);
            return Held(n.Q, n.R) || Held(so.Q, so.R) || world.Edits.HasWall(bq, br, Hex.OppositeLine(ld), level);
        }
        if (!Held(q, r) && !EndHeld()) return "A wall needs something to start from.";

        for (int i = 0; i < length; i++)
        {
            var (hq, hr, hd) = Hex.RunSection(q, r, dir, i);
            if (world.Edits.DoorAt(hq, hr, hd, level) != null) return "A door is in the way.";
        }
        int cost = WallCost(world, q, r, level, dir, length);
        if (cost == 0) return "There's already a wall there.";
        if (inv.Count(WallItem(kind)) < cost) return $"Needs {cost} {ItemCatalog.Get(WallItem(kind)).Name}{(cost == 1 ? "" : "s")}.";
        return null;
    }

    /// <summary>Walls this run uses up: one per step, less any sections already standing.</summary>
    public static int WallCost(IslandWorld world, int q, int r, int level, int dir, int length)
    {
        if (dir < 0 || dir > 7) return 0;
        int cost = 0;
        for (int i = 0; i < length; i++)
        {
            var (hq, hr, hd) = Hex.RunSection(q, r, dir, i);
            if (!world.Edits.HasWall(hq, hr, hd, level)) cost++;
        }
        return cost;
    }

    /// <summary>
    /// Can the section from cell (q, r, level) toward dir be swapped for a section of <paramref name="kind"/>
    /// (Miller, 0.2.3: a wall for a window and back)? It has to be a standing section of another kind, with
    /// no Oak Wall Stairs built into it.
    /// </summary>
    public static bool WallSwappable(IslandWorld world, int q, int r, int level, int dir, WallKind kind)
    {
        if (dir < 0 || dir > 7 || !world.Edits.HasWall(q, r, dir, level)) return false;
        var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
        var was = world.Edits.WallKindAt(hq, hr, hd, level);
        if (was.Material().Unbreakable && !world.IsCanvas) return false;   // nothing takes an Oathstone wall out, but a builder on a canvas (0.5.1)
        return was != kind && world.Edits.WallStairAt(hq, hr, hd, level) == null;
    }

    /// <summary>How many sections of a run would be swapped for <paramref name="kind"/>: one of that item each.</summary>
    public static int WallSwapCount(IslandWorld world, int q, int r, int level, int dir, int length, WallKind kind)
    {
        if (dir < 0 || dir > 7) return 0;
        int n = 0;
        for (int i = 0; i < length; i++)
        {
            var (hq, hr, hd) = Hex.RunSection(q, r, dir, i);
            if (WallSwappable(world, hq, hr, level, hd, kind)) n++;
        }
        return n;
    }

    /// <summary>Why the sections of a run can't be swapped for another kind, or null if they can.</summary>
    public static string? WallSwapProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length, WallKind kind)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (dir < 0 || dir > 7 || length < 1 || length > MaxWallLengthIn(world)) return "Pick sections in a straight line.";
        var (eq, er) = Hex.RunEndHex(q, r, dir, length);
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || Hex.Distance(pq, pr, eq, er) > world.PlaceRange
            || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        int n = WallSwapCount(world, q, r, level, dir, length, kind);
        if (n == 0) return "Nothing to replace there.";
        if (inv.Count(WallItem(kind)) < n) return $"Needs {n} {ItemCatalog.Get(WallItem(kind)).Name}{(n == 1 ? "" : "s")}.";
        return null;
    }

    /// <summary>
    /// Host: swaps the sections of a run that are of another kind for <paramref name="kind"/>. Each takes one
    /// of the new item and the old piece goes back into the bag. Sections already of that kind, gaps and
    /// sections with stairs built in are left as they are.
    /// </summary>
    public static UseResult SwapWalls(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length, WallKind kind, List<EditOp> edits)
    {
        if (WallSwapProblem(world, s, inv, q, r, level, dir, length, kind) != null) return default;
        for (int i = 0; i < length; i++)
        {
            var (cq, cr, cd) = Hex.RunSection(q, r, dir, i);
            if (!WallSwappable(world, cq, cr, level, cd, kind)) continue;
            var (hq, hr, hd) = WorldEdits.WallHome(cq, cr, cd);
            var was = world.Edits.WallKindAt(hq, hr, hd, level);
            var off = new EditOp(EditKind.RemoveWall, hq, hr, Data: (byte)WorldEdits.WallData(hd), Level: level);
            var on = new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(WorldEdits.WallData(hd) | (int)kind << 2), Level: level);
            world.Edits.Apply(off); edits.Add(off);
            world.Edits.Apply(on); edits.Add(on);
            inv.Remove(WallItem(kind));
            inv.Add(WallItem(was), 1);
        }
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>Host: runs a wall from cell (q, r, level) for length steps toward dir, if allowed.</summary>
    /// <summary>The item a kind of wall section is placed from and comes back as.</summary>
    public static ItemId WallItem(WallKind kind) => ItemCatalog.First<RunItem>(i => i.Wall == kind)?.Id ?? ItemId.OakWall;

    /// <summary>
    /// The item that builds what is picked, or None (Miller, 0.5.1: in the builders the middle mouse button copies the
    /// block selected to the hotbar): wall stairs or the wall section, the floor's make and cut, the block, or else the
    /// ground itself. What no item makes (a rock, a node, a tree) gives None.
    /// </summary>
    public static ItemId ItemOf(IslandWorld world, Pick p)
    {
        if (p.IsWall)
        {
            if (world.Edits.WallStairAt(p.Q, p.R, p.WallDir, p.Level) is { } flight)
                return flight.Wood switch { Wood.Maple => ItemId.MapleWallStairs, Wood.Pine => ItemId.PineWallStairs, _ => ItemId.OakWallStairs };
            return world.Edits.HasWall(p.Q, p.R, p.WallDir, p.Level) ? WallItem(world.Edits.WallKindAt(p.Q, p.R, p.WallDir, p.Level)) : ItemId.None;
        }
        var kind = Picked(world, p);
        if (!p.IsHung && kind == BlockKind.None && FloorPicked(world, p) is { } boards)
        {
            var shape = world.Edits.ShapeAt(boards.Q, boards.R, boards.Level);
            foreach (var made in BuildMaterial.All)
                if (world.Edits.BoardsOf(boards.Q, boards.R, boards.Level, made) != 0) return made.FloorOf(shape);
            return ItemId.None;
        }
        if (kind != BlockKind.None) return ItemCatalog.ItemFor(kind);
        return world.GroundAt(p.Q, p.R, p.Level) ? ItemCatalog.ItemFor(world.CellKind(p.Q, p.R, p.Level)) : ItemId.None;
    }

    /// <summary>The kind of wall section an item runs, if it runs one.</summary>
    public static WallKind? WallKindOf(ItemId item) => (ItemCatalog.Find(item) as RunItem)?.Wall;

    public static UseResult PlaceWall(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, int length, List<EditOp> edits, WallKind kind = WallKind.OakWall)
    {
        if (WallProblem(world, s, inv, q, r, level, dir, length, kind) != null) return default;
        for (int i = 0; i < length; i++)
        {
            var (hq, hr, hd) = Hex.RunSection(q, r, dir, i);
            if (world.Edits.HasWall(hq, hr, hd, level)) continue;
            var (wx, wy, wd) = WorldEdits.WallHome(hq, hr, hd);
            var op = new EditOp(EditKind.PlaceWall, wx, wy, Data: (byte)(WorldEdits.WallData(wd) | (int)kind << 2), Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
            inv.Remove(WallItem(kind));
        }
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>
    /// Whether a block can go in cell (q, r, level): empty, within PlaceRange
    /// hexes and levels of the player, inside the build limits, against
    /// something solid (on top of, under, or beside it), clear of trees and
    /// saplings, and not inside anyone.
    /// </summary>
    /// <param name="held">Something put down with it holds it up (a drag, 0.5.2), so it needn't be against anything yet.</param>
    /// <param name="near">Reach is already settled (by the corners of a drag).</param>
    public static bool CanPlaceAt(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> players, bool held = false, bool near = false)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.IsSolid(q, r, level)) return false;
        var there = world.Edits.BlockAt(q, r, level);
        if (there == BlockKind.TallGrass) there = BlockKind.None;   // tall grass is trampled flat by whatever goes there
        if (there != BlockKind.None && !there.IsPlatform()) return false;   // a torch is there
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (!near && Hex.Distance(pq, pr, q, r) > world.PlaceRange) return false;
        if (MathF.Abs(level - s.Z) > world.PlaceRange) return false;
        if (!held && !BlockHeld(world, q, r, level)) return false;

        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        if (inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r))) return false;

        foreach (var p in players)
            if (p.Mode == PlayerMode.Walking && IslandWorld.DistToCenter(p.X, p.Y, q, r) < IslandWorld.BlockRadius + SimConfig.BodyRadius + 0.5f
                && level + 1 > p.Z + 0.01f && level < p.Z + p.Height) return false;
        return true;
    }

    /// <summary>Is there something for a block in cell (q, r, level) to go against: under it, over it or beside it?</summary>
    public static bool BlockHeld(IslandWorld world, int q, int r, int level)
    {
        if (world.IsSolid(q, r, level - 1) || world.IsSolid(q, r, level + 1)
            || world.Edits.BlockAt(q, r, level).IsPlatform()   // a platform is something to stand on
            || world.Edits.WallTouches(q, r, level - 1)   // on top of a wall or fence
            || world.Edits.BoardsAt(q, r, level) != 0) return true;   // and so is Oak Floor, out over a void or up on wall tops too (Miller, 0.4.1)
        foreach (var (dq, dr) in Hex.Neighbors)
            if (world.IsSolid(q + dq, r + dr, level)) return true;
        return false;
    }

    /// <summary>
    /// The top of whatever is under a player's feet, up to three levels down: what Ctrl aims at in the air, so a
    /// block can be put under you as you jump (Miller, 0.2.4). Null over a drop.
    /// </summary>
    public static Pick? UnderFeet(IslandWorld world, in PlayerState s)
    {
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        int feet = (int)MathF.Floor(s.Z + 0.001f);
        for (int level = feet; level >= feet - 3; level--)
        {
            if (world.IsSolid(q, r, level)) return new Pick(q, r, level);
            if (world.Edits.BlockAt(q, r, level).IsPlatform()) return new Pick(q, r, level, Pick.Floor);
        }
        return null;
    }

    /// <summary>
    /// Where a block, torch or wall goes when you pick a face: as <see cref="Pick.PlaceCell"/>, but
    /// on the top of a platform it is the platform's own cell, since a platform is that cell's floor.
    /// </summary>
    public static (int Q, int R, int Level) BlockCell(IslandWorld world, Pick p) =>
        OnPlatformTop(world, p) ? (p.Q, p.R, p.Level) : p.PlaceCell;

    /// <summary>Is this pick the top of a platform (and not of something standing on it)?</summary>
    public static bool OnPlatformTop(IslandWorld world, Pick p) =>
        !p.IsWall && p.IsTop && world.Edits.FloorAt(p.Q, p.R, p.Level) && !world.IsSolid(p.Q, p.R, p.Level);

    /// <summary>
    /// Where a platform goes when you pick a face with one in hand (Miller, 0.4.1), and whether it is the high kind.
    /// Platforms are a quarter thick and lie in a space (a cell): on the bottom of it, or in its top quarter. On a
    /// top it lies on the bottom of the space above. Against a side it goes in the space beside it: in the top
    /// quarter if you pointed at the top half of the side, else on the bottom. The sides of a platform are those of
    /// the whole space it is in, so platforms chain off each other the same way. A high platform is kept in the
    /// cell above its space (its top is that cell's floor), so <c>Level</c> is that cell.
    /// </summary>
    public static (int Q, int R, int Level, bool High)? PlatformCell(IslandWorld world, Pick p)
    {
        if (p.IsWall || p.IsHung) return null;
        bool onPlatform = PicksFloor(world, p);
        var deck = onPlatform ? world.Edits.PlatformAt(p.Q, p.R, p.Level) : BlockKind.None;
        // The space a platform lies in: its own cell if low, else the one under it.
        int space = onPlatform && !deck.IsLowPlatform() ? p.Level - 1 : p.Level;
        if (p.IsTop)
        {
            if (onPlatform && !deck.IsLowPlatform()) return null;   // the space over a high platform is the cell it is kept in: no room for another
            return (p.Q, p.R, space + 1, false);
        }
        if (p.Side is < 0 or > 5) return null;
        var (dq, dr) = Hex.Neighbors[p.Side];
        return (p.Q + dq, p.R + dr, p.High ? space + 1 : space, p.High);
    }

    /// <summary>
    /// Is a platform in cell (q, r, level) held up? It is on top of something solid, beside the top
    /// of something solid, against the side of something solid, or next to another platform at
    /// the same height.
    /// </summary>
    public static bool PlatformHeld(IslandWorld world, int q, int r, int level)
    {
        if (world.IsSolid(q, r, level - 1) || world.Edits.WallTouches(q, r, level - 1)) return true;
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            int nq = q + dq, nr = r + dr;
            if (world.IsSolid(nq, nr, level - 1) || world.IsSolid(nq, nr, level) || world.Edits.FloorAt(nq, nr, level)) return true;
            // A platform next door in the same space, low or high (0.4.1), holds it too.
            if (world.Edits.FloorAt(nq, nr, level + 1) || world.Edits.FloorAt(nq, nr, level - 1)) return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a platform can go in cell (q, r, level): empty, in reach, inside the build limits,
    /// held up (see <see cref="PlatformHeld"/>), clear of trees and saplings, and not through anyone.
    /// </summary>
    public static bool CanPlacePlatformAt(IslandWorld world, in PlayerState s, int q, int r, int level, IEnumerable<PlayerState> players, BlockKind kind = BlockKind.OakPlatform,
        bool held = false, bool near = false)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        // Ground fills its cell; a log, beam, torch or rock does not, and a floor can go in round it.
        if (level < IslandWorld.MinLevel || level >= IslandWorld.MaxLevel || world.GroundAt(q, r, level)) return false;
        if (!kind.IsLowPlatform() && world.GroundAt(q, r, level - 1)) return false;   // a high one lies in the top of the cell under
        if (world.Edits.FloorAt(q, r, level)) return false;
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (!near && Hex.Distance(pq, pr, q, r) > world.PlaceRange || MathF.Abs(level - s.Z) > world.PlaceRange) return false;
        if (!held && !PlatformHeld(world, q, r, level)) return false;

        int ground = world.NaturalHeight(q, r);
        bool inTreeSpace = ground != IslandWorld.NoGround && level >= ground && level < ground + IslandWorld.TreeSpan;
        if (inTreeSpace && (world.TreeAt(q, r) != null || world.Edits.HasSapling(q, r))) return false;

        // Not through a body: someone in that hex with the floor between their feet and their head.
        foreach (var p in players)
        {
            if (p.Mode != PlayerMode.Walking) continue;
            var (bq, br) = Hex.FromPixel(p.X, p.Y);
            var (bottom, top) = IslandWorld.PlatformSlab(level, kind);
            if (bq == q && br == r && top > p.Z + SimConfig.StepUp && bottom < p.Z + p.Height) return false;   // (a low one under your feet you just stand on)
        }
        return true;
    }

    /// <summary>Host: puts the item's block in cell (q, r, level), if allowed.</summary>
    /// <summary>
    /// Host: puts something that is turned before it goes down in a cell: Oak Stairs climbing toward neighbour
    /// <paramref name="dir"/> (0 to 5), or a piece of furniture turned that many sixths (0.2.4), under the rules for any block.
    /// </summary>
    public static UseResult PlaceStairs(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir,
        IEnumerable<PlayerState> players, List<EditOp> edits, ItemId item = ItemId.OakStairs)
    {
        bool furniture = ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsFurniture();
        bool stairs = ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsStairs();
        if (dir < 0 || dir > 7 || !stairs && !furniture || !inv.Has(item) || !CanPlaceAt(world, s, q, r, level, players)) return default;   // stairs turn 8 ways (0.3); a turn past what furniture has wraps round
        if (world.Edits.WallTouches(q, r, level)) return default;   // not in a tile a wall runs into (Miller, 0.2.3); logs, beams and posts already fill theirs
        if (furniture && !world.FurnitureFloor(q, r, level)) return default;
        inv.Remove(item);
        var block = furniture ? BlockKindExtensions.Furniture(ItemCatalog.Get(item).Places, dir) : BlockKindExtensions.Stairs(ItemCatalog.Get(item).Places, dir);
        var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)block, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, q, r);
    }

    public static UseResult Place(IslandWorld world, ItemId item, in PlayerState s, Inventory inv, int q, int r, int level,
        IEnumerable<PlayerState> players, List<EditOp> edits, BlockKind kind = BlockKind.None)
    {
        if (!ItemCatalog.Exists(item)) return default;
        var block = ItemCatalog.Get(item).Places;
        if (kind != BlockKind.None && BlockCatalog.Find(kind) is { } k && k.Item == item) block = kind;   // the low platform (0.4.1)
        if (block == BlockKind.None || !inv.Has(item)) return default;
        if (!(block.IsPlatform() ? CanPlacePlatformAt(world, s, q, r, level, players, block) : CanPlaceAt(world, s, q, r, level, players))) return default;
        inv.Remove(item);
        var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)block, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Placed, q, r);
    }
}
