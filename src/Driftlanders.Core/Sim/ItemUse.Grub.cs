using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Grub Roots (Miller, 0.2.4): planting their seeds in dirt, the day they take to grow, and pulling them up.</summary>
public static partial class ItemUse
{
    /// <summary>
    /// Can Grub Root Seeds go in at this pick? It must be the top of a cell of Tilled Soil (Miller, 0.3.1; dirt before),
    /// with the cell over it empty: no ground, block, platform, boards, tree or sapling there.
    /// </summary>
    public static bool CanPlantGrub(IslandWorld world, Pick p) => PlotFor(world, p) is not null;

    /// <summary>
    /// The cell over tilled soil that seeds at this pick go into (Miller, 0.3.3): the top of the soil, or the sprouts
    /// already in it, which take up to <see cref="WorldEdits.MaxCrops"/> plants, filled from the middle out. Null when
    /// they can't go in: not tilled soil, something else there, the sprouts full up, or the roots there ripe.
    /// </summary>
    public static (int Q, int R, int Level)? PlotFor(IslandWorld world, Pick p)
    {
        if (!p.IsTop || p.IsWall || p.IsHung) return null;
        // Picked on the sprouts themselves: the soil is under them.
        if (world.Edits.BlockAt(p.Q, p.R, p.Level) == BlockKind.GrubSprout) p = p with { Level = p.Level - 1 };
        if (!world.CellKind(p.Q, p.R, p.Level).IsTilled()) return null;
        int level = p.Level + 1;
        if (world.Edits.BlockAt(p.Q, p.R, level) == BlockKind.GrubSprout)
            return world.Edits.CropsAt(p.Q, p.R, level) < WorldEdits.MaxCrops ? (p.Q, p.R, level) : null;
        return OpenTop(world, p) ? (p.Q, p.R, level) : null;
    }


    /// <summary>
    /// Can a hoe work the picked top: grass or dirt with nothing on it, to till it (Miller, 0.3.1), or tilled soil,
    /// bare or planted, to turn it back to dirt (0.3.3)? Picked on the plants, it is the soil under them.
    /// </summary>
    public static bool CanTill(IslandWorld world, Pick p) => TillCell(world, p) is not null;

    static Pick? TillCell(IslandWorld world, Pick p)
    {
        if (!p.IsTop || p.IsWall || p.IsHung || p.Side == Pick.Floor) return null;
        if (BlockCatalog.Find(world.Edits.BlockAt(p.Q, p.R, p.Level)) is PlantBlock && world.CellKind(p.Q, p.R, p.Level - 1).IsTilled())
            return p with { Level = p.Level - 1 };
        var k = world.CellKind(p.Q, p.R, p.Level);
        if (k.IsTilled())
            return OpenTop(world, p) || BlockCatalog.Find(world.Edits.BlockAt(p.Q, p.R, p.Level + 1)) is PlantBlock ? p : null;
        return (k.IsGrass() || k == TileKind.Dirt) && OpenTop(world, p) ? p : null;
    }

    /// <summary>
    /// Host: a hoe turns the picked top of grass or dirt into Tilled Soil, or tilled soil back into dirt (Miller, 0.3.3),
    /// and then whatever was sown in it pops out: the seeds of sprouts, the roots of ripe ones.
    /// </summary>
    public static UseResult Till(IslandWorld world, Pick picked, List<EditOp> edits)
    {
        if (TillCell(world, picked) is not { } p) return default;
        bool untill = world.CellKind(p.Q, p.R, p.Level).IsTilled();   // fertile too: worked back to plain dirt
        if (untill) UnearthGrub(world, p.Q, p.R, p.Level + 1, edits);
        var op = new EditOp(EditKind.FillGround, p.Q, p.R, Data: (byte)(untill ? TileKind.Dirt : TileKind.TilledSoil), Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        return new UseResult(UseOutcome.Filled, p.Q, p.R);
    }

    /// <summary>Is the picked cell ground with the cell over it empty: no ground, block, platform, boards, tree or sapling?</summary>
    static bool OpenTop(IslandWorld world, Pick p)
    {
        if (!world.GroundAt(p.Q, p.R, p.Level)) return false;
        int level = p.Level + 1;
        if (level >= IslandWorld.MaxLevel || world.GroundAt(p.Q, p.R, level) || world.Edits.BlockAt(p.Q, p.R, level) != BlockKind.None
            || world.Edits.FloorAt(p.Q, p.R, level) || world.Edits.BoardsAt(p.Q, p.R, level) != 0) return false;
        return level != world.NaturalHeight(p.Q, p.R) || (world.TreeAt(p.Q, p.R) == null && !world.Edits.HasSapling(p.Q, p.R));
    }

    /// <summary>
    /// Host: plants one lot of seeds. In bare soil a sprout goes in; where sprouts are already growing, one more joins
    /// them (up to seven). Either way the whole cell is due to be full Grub Roots a day from now: one timer for the
    /// cell, put back to the newest seed (Miller, 0.3.3).
    /// </summary>
    internal static UseResult PlantGrub(IslandWorld world, Inventory inv, Pick p, double nowDays, List<EditOp> edits)
    {
        if (PlotFor(world, p) is not var (q, r, level) || !inv.Remove(ItemId.GrubRootSeeds)) return default;
        Sow(world, q, r, level, nowDays, edits);
        return new UseResult(UseOutcome.Planted, q, r);
    }

    /// <summary>Puts one plant in the plot over tilled soil at (q, r, level): a seed, or Spork Droppings landing there.</summary>
    static void Sow(IslandWorld world, int q, int r, int level, double nowDays, List<EditOp> edits)
    {
        bool joining = world.Edits.BlockAt(q, r, level) == BlockKind.GrubSprout;
        int count = joining ? world.Edits.CropsAt(q, r, level) + 1 : 1;
        if (!joining)
        {
            var put = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubSprout, Level: level);
            world.Edits.Apply(put); edits.Add(put);
        }
        var due = new EditOp(EditKind.GrubSprout, q, r, nowDays + GrowDays(world, q, r, level - 1), Level: level);
        var many = new EditOp(EditKind.CropCount, q, r, Data: (byte)count, Level: level);
        world.Edits.Apply(due); world.Edits.Apply(many);
        edits.Add(due); edits.Add(many);
    }

    /// <summary>How long a Grub Root takes to grow in the cell of soil at (q, r, level): a day, two thirds of one in fertile soil (50% faster, Miller 0.3.3).</summary>
    public static double GrowDays(IslandWorld world, int q, int r, int level) =>
        world.CellKind(q, r, level) == TileKind.FertileTilledSoil ? SimConfig.GrubGrowDays / FertileSpeed : SimConfig.GrubGrowDays;

    /// <summary>How much faster things grow in fertile soil.</summary>
    public const double FertileSpeed = 1.5;

    /// <summary>
    /// Can Fertilizer go on at this pick (Miller, 0.3.3)? Plain Tilled Soil, bare or planted (picked on the plants, it is
    /// the soil under them).
    /// </summary>
    public static bool CanFertilize(IslandWorld world, Pick p) => FertilizeCell(world, p) is not null;

    static Pick? FertilizeCell(IslandWorld world, Pick p)
    {
        if (!p.IsTop || p.IsWall || p.IsHung || p.Side == Pick.Floor) return null;
        if (BlockCatalog.Find(world.Edits.BlockAt(p.Q, p.R, p.Level)) is PlantBlock && world.CellKind(p.Q, p.R, p.Level - 1) == TileKind.TilledSoil)
            return p with { Level = p.Level - 1 };
        return world.CellKind(p.Q, p.R, p.Level) == TileKind.TilledSoil && world.GroundAt(p.Q, p.R, p.Level) ? p : null;
    }

    /// <summary>
    /// Host: works one Fertilizer into tilled soil, which becomes Fertile Tilled Soil. Sprouts already in it grow the
    /// rest of their way 50% faster too (mine).
    /// </summary>
    internal static UseResult Fertilize(IslandWorld world, Inventory inv, Pick picked, double nowDays, List<EditOp> edits)
    {
        if (FertilizeCell(world, picked) is not { } p || !inv.Remove(ItemId.Fertilizer)) return default;
        var op = new EditOp(EditKind.FillGround, p.Q, p.R, Data: (byte)TileKind.FertileTilledSoil, Level: p.Level);
        world.Edits.Apply(op);
        edits.Add(op);
        if (world.Edits.GrubSprouts.TryGetValue((p.Q, p.R, p.Level + 1), out double due) && due > nowDays)
        {
            var sooner = new EditOp(EditKind.GrubSprout, p.Q, p.R, nowDays + (due - nowDays) / FertileSpeed, Level: p.Level + 1);
            world.Edits.Apply(sooner);
            edits.Add(sooner);
        }
        return new UseResult(UseOutcome.Filled, p.Q, p.R);
    }

    /// <summary>
    /// Host: a Spork leaves Spork Droppings where it stands (Miller, 0.3.3). Over tilled soil with room in its plot they
    /// plant themselves there like a seed; otherwise they lie on the flat ground, and in a day they are a Grub Root.
    /// Its own hex first, then the ones round it; never a tile a fence or wall runs through (0.4.2). False when there was
    /// nowhere to put them: then they drop at its feet as an item (0.4.2).
    /// </summary>
    public static bool LeaveDroppings(IslandWorld world, float x, float y, float z, double nowDays, List<EditOp> edits)
    {
        var (cq, cr) = Hex.FromPixel(x, y);
        int feet = (int)System.MathF.Round(z);
        for (int i = -1; i < 6; i++)
        {
            int q = i < 0 ? cq : cq + Hex.Neighbors[i].Dq, r = i < 0 ? cr : cr + Hex.Neighbors[i].Dr;
            var ground = new Pick(q, r, feet - 1);
            // Never in a tile a fence, wall or window frame runs through (Miller, 0.4.2): only open tiles.
            if (world.Edits.WallTouches(q, r, feet) || world.Edits.DoorEndAt(q, r, feet)) continue;
            if (PlotFor(world, ground) is var (pq, pr, pl))
            {
                Sow(world, pq, pr, pl, nowDays, edits);
                return true;
            }
            if (!world.GroundAt(q, r, feet - 1) || world.CellKind(q, r, feet - 1).IsTilled() || !OpenTop(world, ground)) continue;
            var put = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.SporkDroppings, Level: feet);
            var due = new EditOp(EditKind.GrubSprout, q, r, nowDays + SimConfig.GrubGrowDays, Level: feet);
            world.Edits.Apply(put); world.Edits.Apply(due);
            edits.Add(put); edits.Add(due);
            return true;
        }
        // Nowhere it may lie within a step (Miller, 0.4.2): it drops at the Spork's feet as an item to pick up.
        world.Drops.Spawn(ItemId.SporkDroppings, 1, x, y, z + 0.3f, 3f);
        return false;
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
                    // Ripe Grub Roots come up, every one in the cell; sprouts still growing are passed over (Miller, 0.3.3).
                    if (!Slashable(kind)) continue;
                    int count = kind == BlockKind.GrubRoot ? world.Edits.CropsAt(q, r, level) : 1;
                    var op = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
                    world.Edits.Apply(op);
                    edits.Add(op);
                    SpillBlock(world, kind, q, r, level, count);
                    cut++;
                }
            }
        return cut;
    }

    /// <summary>
    /// Host: the Grub Roots or sprouts in a cell come out of the ground and lie there as items. Returns the drop's id
    /// (0: there were none). <paramref name="one"/>: only one comes out (a Spork rooting), the rest stay in the ground.
    /// </summary>
    public static int UnearthGrub(IslandWorld world, int q, int r, int level, List<EditOp> edits, bool one = false)
    {
        var kind = world.Edits.BlockAt(q, r, level);
        if (BlockCatalog.Find(kind) is not PlantBlock) return 0;
        int count = world.Edits.CropsAt(q, r, level);
        var (cx, cy) = Hex.Center(q, r);
        if (one && count > 1)
        {
            var fewer = new EditOp(EditKind.CropCount, q, r, Data: (byte)(count - 1), Level: level);
            world.Edits.Apply(fewer);
            edits.Add(fewer);
            return world.Drops.Spawn(ItemCatalog.ItemFor(kind), 1, cx, cy, level + 0.2f, 3f);
        }
        var op = new EditOp(EditKind.RemoveBlock, q, r, Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
        return world.Drops.Spawn(ItemCatalog.ItemFor(kind), count, cx, cy, level + 0.2f, 3f);
    }
}
