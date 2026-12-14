using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Grub Roots (Miller, 0.2.4): planting their seeds in dirt, the day they take to grow, and pulling them up.</summary>
public static partial class ItemUse
{
    /// <summary>
    /// Can Grub Root Seeds go in at this pick? It must be the top of a cell of dirt, with the cell over it empty:
    /// no ground, block, platform, boards, tree or sapling there.
    /// </summary>
    public static bool CanPlantGrub(IslandWorld world, Pick p)
    {
        if (!p.IsTop || p.IsWall || p.IsHung || !world.GroundAt(p.Q, p.R, p.Level) || world.CellKind(p.Q, p.R, p.Level) != TileKind.Dirt) return false;
        int level = p.Level + 1;
        if (level >= IslandWorld.MaxLevel || world.GroundAt(p.Q, p.R, level) || world.Edits.BlockAt(p.Q, p.R, level) != BlockKind.None
            || world.Edits.FloorAt(p.Q, p.R, level) || world.Edits.BoardsAt(p.Q, p.R, level) != 0) return false;
        return level != world.NaturalHeight(p.Q, p.R) || (world.TreeAt(p.Q, p.R) == null && !world.Edits.HasSapling(p.Q, p.R));
    }

    /// <summary>Host: plants one lot of seeds: a sprout goes in, due to be a full Grub Root a day from now.</summary>
    static UseResult PlantGrub(IslandWorld world, Inventory inv, Pick p, double nowDays, List<EditOp> edits)
    {
        if (!CanPlantGrub(world, p) || !inv.Remove(ItemId.GrubRootSeeds)) return default;
        var put = new EditOp(EditKind.PlaceBlock, p.Q, p.R, Data: (byte)BlockKind.GrubSprout, Level: p.Level + 1);
        var due = new EditOp(EditKind.GrubSprout, p.Q, p.R, nowDays + SimConfig.GrubGrowDays, Level: p.Level + 1);
        world.Edits.Apply(put); world.Edits.Apply(due);
        edits.Add(put); edits.Add(due);
        return new UseResult(UseOutcome.Planted, p.Q, p.R);
    }

    /// <summary>Host, each tick: sprouts that are a day old become full Grub Roots.</summary>
    public static void GrowGrubs(IslandWorld world, double nowDays, List<EditOp> edits)
    {
        List<(int, int, int)>? due = null;
        foreach (var (key, day) in world.Edits.GrubSprouts)
            if (nowDays >= day) (due ??= new()).Add(key);
        if (due == null) return;
        foreach (var (q, r, level) in due)
        {
            // Placing the root in the sprout's cell takes the sprout's place, and its due day with it.
            var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
    }

    /// <summary>What a swing through the air harvests as it passes (Miller, 0.2.4): tall grass, Grub Roots and loose rocks.</summary>
    public static bool Slashable(BlockKind kind) => kind is BlockKind.TallGrass or BlockKind.GrubRoot or BlockKind.Rock;

    /// <summary>
    /// Host: a weapon swung along (dirX, dirY) knocks loose every slashable thing in its arc, the same arc that hurts
    /// creatures: within <see cref="Mobs.AttackReach"/> and <see cref="Mobs.AttackHalfAngle"/> of the aim (anything
    /// right at the feet whichever way), on the level of the feet or one either side. Returns how many came away.
    /// </summary>
    public static int Slash(IslandWorld world, in PlayerState s, float dirX, float dirY, List<EditOp> edits)
    {
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        int feet = (int)System.MathF.Round(s.Z), cut = 0;
        for (int dq = -2; dq <= 2; dq++)
            for (int dr = -2; dr <= 2; dr++)
            {
                int q = pq + dq, r = pr + dr;
                if (Hex.Distance(pq, pr, q, r) > 2) continue;
                var (cx, cy) = Hex.Center(q, r);
                float dx = cx - s.X, dy = cy - s.Y, dist = System.MathF.Sqrt(dx * dx + dy * dy);
                if (dist > Mobs.AttackReach + 4f) continue;
                if (dist > Mobs.AttackPointBlank && (dx * dirX + dy * dirY) / dist < System.MathF.Cos(Mobs.AttackHalfAngle)) continue;
                for (int level = feet - 1; level <= feet + 1; level++)
                {
                    var kind = world.Edits.BlockAt(q, r, level);
                    if (!Slashable(kind)) continue;
                    var op = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
                    world.Edits.Apply(op);
                    edits.Add(op);
                    SpillBlock(world, kind, q, r, level);
                    cut++;
                }
            }
        return cut;
    }

    /// <summary>Host: the Grub Root or sprout in a cell comes out of the ground and lies there as an item. Returns the drop's id (0: there was none).</summary>
    public static int UnearthGrub(IslandWorld world, int q, int r, int level, List<EditOp> edits)
    {
        var kind = world.Edits.BlockAt(q, r, level);
        if (kind is not (BlockKind.GrubRoot or BlockKind.GrubSprout)) return 0;
        var op = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        var (cx, cy) = Hex.Center(q, r);
        return world.Drops.Spawn(ItemCatalog.ItemFor(kind), 1, cx, cy, level + 0.2f, 3f);
    }
}
