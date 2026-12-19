using System;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.World;

/// <summary>Furniture (0.2.4): the shapes of the Simple Cot and the Workbench, standing on them, and crafting stations near you.</summary>
public sealed partial class IslandWorld
{
    /// <summary>How high a cot's top is above the floor it stands on, in levels.</summary>
    public const float CotTop = 0.4f;
    /// <summary>Half a cot's length and half its width, in world pixels: it runs nearly corner to corner across its hex.</summary>
    public const float CotHalfLength = 10f, CotHalfWidth = 4.5f;
    /// <summary>A Workbench: its top's height in levels, and half its length and width in world pixels.</summary>
    public const float WorkbenchTop = 0.75f, WorkbenchHalfLength = 9f, WorkbenchHalfWidth = 5f;
    /// <summary>A Masonry Slab: like a workbench, a little lower and stockier. A Stone Kiln: round-ish, nearly a block high.</summary>
    public const float SlabTop = 0.7f, SlabHalfLength = 9f, SlabHalfWidth = 5.5f, KilnTop = 0.9f, KilnRadius = 7.5f;
    /// <summary>An Aetherium Brazier (0.4.2): round, a little under a level to the rim of its bowl.</summary>
    public const float BrazierTop = 0.8f, BrazierRadius = 6f;
    /// <summary>The unit world direction an Aetherium Brazier of turn 0 to 7 faces: toward Hex.Lines[turn].</summary>
    public static (float X, float Y) FacingVector(int turn)
    {
        var (dq, dr) = Hex.Lines[((turn % 8) + 8) % 8];
        var (x, y) = Hex.Center(dq, dr);
        float len = MathF.Sqrt(x * x + y * y);
        return (x / len, y / len);
    }

    /// <summary>How far from a crafting station (in hexes) you can use it.</summary>
    public const int StationReach = 2;

    /// <summary>A piece of furniture's footprint along and across its long side, and the height of its top (levels).</summary>
    public static (float HalfLength, float HalfWidth, float Top) FurnitureShape(BlockKind kind) =>
        (BlockCatalog.Find(kind) as FurnitureBlock ?? BlockCatalog.SimpleCot) is var f ? (f.HalfLength, f.HalfWidth, f.Top) : default;

    /// <summary>
    /// The unit world direction a piece of furniture's long side runs along (axis 0 to 2: 0, 60 or 120 degrees round
    /// from east; 3, added in 0.3: 90, north to south). A cot's head is at the far end of minus this.
    /// </summary>
    public static (float X, float Y) CotAxisVector(int axis)
    {
        float a = axis == 3 ? MathF.PI / 2f : (((axis % 3) + 3) % 3) * MathF.PI / 3f;
        return (MathF.Cos(a), MathF.Sin(a));
    }

    /// <summary>Is a point (world pixels) over the piece of furniture of this kind whose centre is (cx, cy)?</summary>
    public static bool OverFurniture(float px, float py, float cx, float cy, BlockKind kind) =>
        (BlockCatalog.Find(kind) as FurnitureBlock ?? BlockCatalog.SimpleCot).Covers(kind, px - cx, py - cy);

    /// <summary>
    /// The top of a piece of furniture under a point, no more than <paramref name="stepUp"/> above z, or null. It can
    /// reach a little past its own hex at its ends, so the neighbours are looked at too.
    /// </summary>
    public float? FurnitureBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        float? best = null;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0) continue;
            var (cx, cy) = Hex.Center(bq, br);
            foreach (var (level, kind) in blocks)
            {
                if (!kind.IsFurniture()) continue;
                float h = level + Edits.RiseAt(bq, br, level) + FurnitureShape(kind).Top;
                if (h <= z + stepUp + 0.001f && (best == null || h > best) && OverFurniture(px, py, cx, cy, kind)) best = h;
            }
        }
        return best;
    }

    /// <summary>Is there a floor for furniture to stand on in cell (q, r, level): solid under it, a platform, or Oak Floor boards?</summary>
    public bool FurnitureFloor(int q, int r, int level) =>
        IsSolid(q, r, level - 1) || Edits.FloorAt(q, r, level) || Edits.BoardsAt(q, r, level) != 0;

    /// <summary>
    /// Is a crafting station of this kind within <see cref="StationReach"/> hexes of a point, and within a level and a
    /// half of height z? Always true for <see cref="CraftStation.None"/>.
    /// </summary>
    public bool StationNear(CraftStation station, float px, float py, float z) =>
        station == CraftStation.None || StationsNear(station, px, py, z).GetEnumerator().MoveNext();

    /// <summary>Every crafting station of this kind in reach of a point (see <see cref="StationNear"/>), nearest first.</summary>
    public System.Collections.Generic.List<(int Q, int R, int Level)> StationsNear(CraftStation station, float px, float py, float z)
    {
        var found = new System.Collections.Generic.List<(int Q, int R, int Level)>();
        if (station == CraftStation.None) return found;
        var (pq, pr) = Hex.FromPixel(px, py);
        for (int dq = -StationReach; dq <= StationReach; dq++)
            for (int dr = -StationReach; dr <= StationReach; dr++)
            {
                int q = pq + dq, r = pr + dr;
                if (Hex.Distance(pq, pr, q, r) > StationReach) continue;
                foreach (var (level, kind) in Edits.BlocksIn(q, r))
                    if (kind.StationOf() == station && MathF.Abs(level - z) <= 1.5f) found.Add((q, r, level));
            }
        found.Sort((a, b) => Hex.Distance(pq, pr, a.Q, a.R).CompareTo(Hex.Distance(pq, pr, b.Q, b.R)));
        return found;
    }
}
