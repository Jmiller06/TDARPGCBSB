using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.World;

namespace Drift.Core.Sim;

/// <summary>
/// Gravel doesn't hold itself up. When what's under it goes, it drops straight
/// down to the next solid thing, and it hurts to be underneath. Only the host
/// runs this; the falls go out as ordinary dig and fill edits.
/// </summary>
public static class GravelFall
{
    /// <summary>Health lost per cell of gravel that lands on you.</summary>
    public const int DamagePerCell = 10;
    /// <summary>Health lost each second while buried.</summary>
    public const int SuffocationDamage = 10;

    /// <summary>A stack of gravel that fell: Count cells whose lowest went from level From down to To (To is null if it fell out of the world).</summary>
    public readonly record struct Fall(int Q, int R, int From, int? To, int Count);

    /// <summary>
    /// Drops every unsupported stack of gravel in a column until nothing is
    /// left hanging. Gravel with only sky under it falls away for good. A torch
    /// it lands on is knocked loose.
    /// </summary>
    public static List<Fall> Settle(IslandWorld world, int q, int r, List<EditOp> edits)
    {
        var falls = new List<Fall>();
        for (int guard = 0; guard < 64; guard++)
        {
            var (lo, hi) = world.GroundSpan(q, r);
            int from = int.MinValue;
            for (int level = lo; level < hi; level++)
                if (world.CellKind(q, r, level) == TileKind.Gravel && !world.IsSolid(q, r, level - 1)) { from = level; break; }
            if (from == int.MinValue) break;

            int count = 1;
            while (world.CellKind(q, r, from + count) == TileKind.Gravel) count++;

            // Where it lands: on the highest solid thing below, ground or block.
            int floorMin = lo;
            var blocks = world.Edits.BlocksIn(q, r);
            if (blocks.Count > 0) floorMin = Math.Min(floorMin, blocks[0].Key);
            int? to = null;
            for (int level = from - 1; level > floorMin; level--)
                if (world.IsSolid(q, r, level - 1)) { to = level; break; }
            if (to == null && from - 1 >= floorMin && world.IsSolid(q, r, floorMin)) to = floorMin + 1;

            for (int i = 0; i < count; i++) Do(world, edits, new EditOp(EditKind.DigGround, q, r, Level: from + i));
            for (int i = 0; to is { } t && i < count; i++)
            {
                if (world.Edits.BlockAt(q, r, t + i) is var b && b != BlockKind.None)
                {
                    Do(world, edits, new EditOp(EditKind.RemoveBlock, q, r, Level: t + i));
                    var (cx, cy) = Hex.Center(q, r);
                    world.Drops.Spawn(ItemCatalog.ItemFor(b), 1, cx, cy, t + count + 0.2f, 3f);
                }
                Do(world, edits, new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Gravel, Level: t + i));
            }
            falls.Add(new Fall(q, r, from, to, count));
        }
        return falls;
    }

    static void Do(IslandWorld world, List<EditOp> edits, EditOp op)
    {
        world.Edits.Apply(op);
        edits.Add(op);
    }

    /// <summary>
    /// What a fall does to one player. If it came down on them from above their
    /// head they lose 10 health per cell in the stack. Either way, if it now
    /// fills the space they stand in, they're pushed to the nearest hex beside
    /// them that has room; with none, they stay put, buried. True if hurt or moved.
    /// </summary>
    public static bool Hit(IslandWorld world, ref PlayerState s, Fall f)
    {
        if (s.Mode != PlayerMode.Walking || f.To is not { } to || Hex.FromPixel(s.X, s.Y) != (f.Q, f.R)) return false;
        if (s.Z >= f.From || s.Z + SimConfig.BodyHeight <= to) return false;

        bool hurt = f.From >= s.Z + SimConfig.BodyHeight - 0.01f;
        if (hurt) s.Health -= DamagePerCell * f.Count;
        if (s.Health <= 0) { PlayerSim.Respawn(ref s, world); return true; }
        if (!world.BodyBlockedAtPixel(s.X, s.Y, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f)) return hurt;

        int best = -1;
        float bestDist = float.MaxValue, bestFloor = 0;
        for (int i = 0; i < 6; i++)
        {
            int nq = f.Q + Hex.Neighbors[i].Dq, nr = f.R + Hex.Neighbors[i].Dr;
            var (cx, cy) = Hex.Center(nq, nr);
            int floor = world.FloorBelowAtPixel(cx, cy, s.Z, SimConfig.WalkStepUp);
            if (floor == IslandWorld.NoGround) continue;                       // never knocked off into the sky
            float stand = MathF.Max(floor, s.Z);
            if (world.BodyBlockedAtPixel(cx, cy, stand, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f)) continue;
            if (world.HitsTree(cx, cy, SimConfig.BodyRadius, stand)) continue;
            float d = IslandWorld.DistToCenter(s.X, s.Y, nq, nr);
            if (d < bestDist) { bestDist = d; best = i; bestFloor = stand; }
        }
        if (best < 0) return true;   // buried
        (s.X, s.Y) = Hex.Center(f.Q + Hex.Neighbors[best].Dq, f.R + Hex.Neighbors[best].Dr);
        s.Z = bestFloor;
        s.VZ = 0;
        s.OnGround = false;          // drops to the floor there if it's lower
        return true;
    }

    /// <summary>The cell of ground a player's feet are inside, if they're buried.</summary>
    public static (int Q, int R, int Level)? BuriedCell(IslandWorld world, in PlayerState s)
    {
        if (s.Mode != PlayerMode.Walking) return null;
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        int level = (int)MathF.Floor(s.Z + 0.01f);
        return world.GroundAt(q, r, level) ? (q, r, level) : null;
    }

    /// <summary>
    /// Host, every tick: a buried player loses 10 health for each full second
    /// they stay buried. <paramref name="timer"/> is theirs to keep between calls.
    /// True if their state changed.
    /// </summary>
    public static bool Suffocate(IslandWorld world, ref PlayerState s, ref float timer, float dt)
    {
        if (BuriedCell(world, s) == null) { timer = 0; return false; }
        timer += dt;
        if (timer < 1f) return false;
        timer -= 1f;
        s.Health -= SuffocationDamage;
        if (s.Health <= 0) { PlayerSim.Respawn(ref s, world); timer = 0; }
        return true;
    }
}
