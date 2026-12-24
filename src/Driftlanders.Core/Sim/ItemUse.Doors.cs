using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Oak Doors: hung like a wall section, two levels tall, opened and shut with E (Miller, 0.2.3).</summary>
public static partial class ItemUse
{
    /// <summary>
    /// Why a door can't hang on the section from cell (q, r, level) along line
    /// <paramref name="dir"/> (0 to 7: the six neighbours, or due east or west since 0.3.1), or null if it can. Like one step of wall, but two
    /// levels tall: the ground and trees must leave room for both, no door may already be
    /// there (a wall or fence is taken out to make room: Miller, 0.2.3), and one end must start from something.
    /// </summary>
    public static string? DoorProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, DoorKind kind = DoorKind.OakDoor)
    {
        int tall = new Door(0, 0, 0, 0, false, 0, kind).Tall;
        if (s.Mode != PlayerMode.Walking) return "You can't build right now.";
        if (dir < 0 || dir >= Hex.Lines.Length) return "Pick the tile next to the first one.";
        if (level < IslandWorld.MinLevel || level + tall > IslandWorld.MaxLevel) return "Too high or too low.";
        var (dq, dr) = Hex.Lines[dir];
        // A due east or west half (0.3.1) ends between the two hexes of the next column, on the edge they share.
        bool half = dir >= Hex.East;
        var (eq, er) = half ? Hex.Between(q, r, dir).North : (q + dq, r + dr);
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > world.PlaceRange || Hex.Distance(pq, pr, eq, er) > world.PlaceRange
            || MathF.Abs(level - s.Z) > world.PlaceRange) return "Out of reach.";
        var cells = new List<(int, int)> { (q, r), (eq, er) };
        if (half) cells.Add(Hex.Between(q, r, dir).South);
        foreach (var (hq, hr) in cells)
        {
            int ground = world.NaturalHeight(hq, hr);
            if (ground != IslandWorld.NoGround && ground > level) return "The ground is in the way.";
            for (int lv = level; lv < level + tall; lv++)
                if (world.GroundAt(hq, hr, lv)) return "The ground is in the way.";
            if (ground != IslandWorld.NoGround && world.TreeAt(hq, hr) != null && level < ground + IslandWorld.TreeSpan) return "A tree is in the way.";
        }
        for (int lv = level; lv < level + tall; lv++)
        {
            if (world.Edits.DoorAt(q, r, dir, lv) != null) return "A door is already there.";
        }
        bool WallAt(int hq, int hr, int lv)
        {
            for (int d = 0; d < 8; d++) if (world.Edits.HasWall(hq, hr, d, lv)) return true;
            return false;
        }
        bool Held(int hq, int hr) => world.IsSolid(hq, hr, level - 1) || world.Edits.BlockAt(hq, hr, level).IsSolid() || world.Edits.FloorAt(hq, hr, level)
            || WallAt(hq, hr, level) || WallAt(hq, hr, level - 1);
        bool FarHeld()
        {
            if (!half) return Held(eq, er);
            var (n, so) = Hex.Between(q, r, dir);
            return Held(n.Q, n.R) || Held(so.Q, so.R) || world.Edits.HasWall(q + dq, r + dr, Hex.OppositeLine(dir), level);
        }
        if (!Held(q, r) && !FarHeld()) return "A door needs something to hang from.";
        if (!inv.Has(DoorItem(kind))) return $"Needs {(ItemCatalog.Get(DoorItem(kind)).Name is var n && "AEIOU".Contains(n[0]) ? "an" : "a")} {ItemCatalog.Get(DoorItem(kind)).Name}.";
        return null;
    }

    /// <summary>
    /// Host: hangs a door from cell (q, r, level) toward dir, if allowed. It hinges at the end
    /// that has a wall, log or beam to turn on; failing that, at the tile picked first.
    /// </summary>
    /// <summary>The item a kind of door is hung from and comes back as.</summary>
    public static ItemId DoorItem(DoorKind kind) => ItemCatalog.First<DoorItem>(i => i.Door == kind)?.Id ?? ItemId.OakDoor;

    /// <summary>The kind of door an item hangs, if it hangs one.</summary>
    public static DoorKind? DoorKindOf(ItemId item) => (ItemCatalog.Find(item) as DoorItem)?.Door;

    public static UseResult PlaceDoor(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, int dir, List<EditOp> edits, DoorKind kind = DoorKind.OakDoor)
    {
        if (DoorProblem(world, s, inv, q, r, level, dir, kind) != null) return default;
        var (dq, dr) = Hex.Lines[dir];
        bool Post(int hq, int hr)
        {
            if (world.Edits.BlockAt(hq, hr, level).IsSolid()) return true;
            for (int d = 0; d < 8; d++) if (world.Edits.HasWall(hq, hr, d, level)) return true;
            return false;
        }
        // At the far end of an east or west half, the wall to hang on is the half standing on from the hex beyond.
        bool farPost = dir >= Hex.East ? world.Edits.HasWall(q + dq, r + dr, Hex.OppositeLine(dir), level) : Post(q + dq, r + dr);
        bool hingeAtEnd = !Post(q, r) && farPost;
        var (hx, hy, hd) = WorldEdits.WallHome(q, r, dir);
        // The home end is the first tile when dir is a home line (0 to 2, due east or due west), else the second.
        bool hingeFar = (dir < 3 || dir >= Hex.East) == hingeAtEnd;
        // A wall or fence already on the section comes out to make room, and drops as its item.
        int tall = new Door(0, 0, 0, 0, false, 0, kind).Tall;
        for (int lv = level; lv < level + tall; lv++)
        {
            if (!world.Edits.HasWall(hx, hy, hd, lv)) continue;
            var was = world.Edits.WallKindAt(hx, hy, hd, lv);
            var off = new EditOp(EditKind.RemoveWall, hx, hy, Data: (byte)WorldEdits.WallData(hd), Level: lv);
            world.Edits.Apply(off);
            edits.Add(off);
            var (ax, ay) = Hex.Center(q, r);
            var (bx, by) = Hex.LineEnd(q, r, dir);
            world.Drops.Spawn(WallItem(was), 1, (ax + bx) / 2, (ay + by) / 2, lv + 0.3f, 3f);
        }
        var op = new EditOp(EditKind.PlaceDoor, hx, hy, Data: new Door(hx, hy, (byte)hd, level, hingeFar, 0, kind).PlaceData, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        inv.Remove(DoorItem(kind));
        return new UseResult(UseOutcome.Placed, q, r);
    }

    /// <summary>Can this player reach the door: its middle within PlaceRange hexes, and within PlaceRange levels?</summary>
    public static bool CanReachDoor(in PlayerState s, Door d, int range = SimConfig.PlaceRange)
    {
        if (s.Mode != PlayerMode.Walking) return false;
        var (a, b) = d.Ends;
        var (mq, mr) = Hex.FromPixel((a.X + b.X) / 2 + 0.01f, (a.Y + b.Y) / 2 + 0.01f);
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, mq, mr) > range) return false;
        return s.Z < d.Level + d.Tall + range && s.Z > d.Level - range;
    }

    /// <summary>
    /// Host: a player works a door. Shut, it swings open away from them; open, it shuts.
    /// With <paramref name="take"/> and a hatchet in their bag, it comes down as an Oak Door instead.
    /// </summary>
    public static bool UseDoor(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int dir, int level, bool take, List<EditOp> edits)
    {
        if (world.Edits.DoorAt(q, r, dir, level) is not { } d || d.Level != level || !CanReachDoor(s, d, world.PlaceRange)) return false;
        if (take)
        {
            bool axe = false;
            foreach (var row in inv.Rows) if (row.Count > 0 && ItemCatalog.ToolOf(row.Id) == ToolKind.Axe) axe = true;
            if (!axe) return false;
            var off = new EditOp(EditKind.RemoveDoor, d.Q, d.R, Data: d.LineData, Level: d.Level);
            world.Edits.Apply(off);
            edits.Add(off);
            var (a, b) = d.Ends;
            world.Drops.Spawn(DoorItem(d.Kind), 1, (a.X + b.X) / 2, (a.Y + b.Y) / 2, d.Level + 0.3f, 3f);
            return true;
        }
        // Away from whoever opens it (Miller): to the other side of the line from them.
        sbyte swing = d.IsOpen ? (sbyte)0 : (sbyte)-d.SideOf(s.X, s.Y);
        var op = new EditOp(EditKind.SetDoor, d.Q, d.R, Data: (d with { Swing = swing }).SwingData, Level: d.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        return true;
    }
}
