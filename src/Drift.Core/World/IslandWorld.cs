using System;

namespace Drift.Core.World;

/// <summary>
/// The Drift: an endless sky with floating islands, generated purely from a
/// seed. Every client runs this same code, so the host only has to send the
/// seed (plus, in later milestones, whatever players changed).
///
/// The ground is a hex grid (see <see cref="Hex"/>); "tile" below means one
/// hex, addressed by axial (q, r). Island shapes are laid out in "units" of
/// 16 world pixels and then sampled at each hex's centre.
///
/// The sky is split into square cells. Each cell holds at most one island,
/// sized from tiny to large, and always kept inside its cell so islands never
/// touch. That keeps lookups cheap: a tile only ever checks its own cell.
/// </summary>
public sealed class IslandWorld
{
    public const float UnitSize = 16f;  // world pixels per island-layout unit
    public const int CellSize = 48;     // units per island cell (each side)
    public const int ChunkSize = 32;    // hexes per render cache chunk (each side, in q and r)

    const float EdgeWobble = 0.30f;     // how ragged coastlines are
    const float MaxReach = 0.85f + EdgeWobble; // furthest land can reach, in radii
    const int CellMargin = 2;           // open sky kept around each cell's island

    public int Seed { get; }

    /// <summary>What players have changed (chopped and planted trees), on top of the seed.</summary>
    public WorldEdits Edits { get; } = new();

    /// <summary>Items lying in the world. The host owns them; clients hold its latest copy.</summary>
    public Sim.Drops Drops { get; } = new();

    public IslandWorld(int seed) => Seed = seed;

    /// <summary>The island every new world starts on, centred in cell (0, 0). In units.</summary>
    public Island StartIsland => new(0, 0, CellSize / 2f, CellSize / 2f, 14f);

    /// <summary>Hex where players first appear.</summary>
    public (int X, int Y) SpawnTile => Hex.FromPixel(StartIsland.CenterX * UnitSize, StartIsland.CenterY * UnitSize);

    /// <summary>World-pixel centre of a hex.</summary>
    public static (float X, float Y) TileCenter(int q, int r) => Hex.Center(q, r);

    /// <summary>A hex's centre in island-layout units.</summary>
    static (float U, float V) Units(int q, int r)
    {
        var (x, y) = Hex.Center(q, r);
        return (x / UnitSize, y / UnitSize);
    }

    /// <summary>The island in a cell, or null if that patch of sky is empty.</summary>
    public Island? IslandInCell(int cellX, int cellY)
    {
        if (cellX == 0 && cellY == 0)
            return StartIsland;

        if (Hash.Unit(Seed, cellX, cellY, salt: 1) > 0.6f)
            return null;

        float sizeRoll = Hash.Unit(Seed, cellX, cellY, salt: 2);
        float sizeT = Hash.Unit(Seed, cellX, cellY, salt: 3);
        float radius = sizeRoll switch
        {
            < 0.35f => Lerp(3f, 5.9f, sizeT),     // tiny
            < 0.70f => Lerp(6f, 10.9f, sizeT),    // small
            < 0.92f => Lerp(11f, 16.9f, sizeT),   // medium
            _ => Lerp(17f, MaxRadius, sizeT),     // large
        };

        float reach = radius * MaxReach;
        float slack = CellSize - 2 * CellMargin - 2 * reach;
        float cx = cellX * CellSize + CellMargin + reach + slack * Hash.Unit(Seed, cellX, cellY, salt: 4);
        float cy = cellY * CellSize + CellMargin + reach + slack * Hash.Unit(Seed, cellX, cellY, salt: 5);
        return new Island(cellX, cellY, cx, cy, radius);
    }

    /// <summary>Largest radius that still fits inside a cell.</summary>
    public static float MaxRadius => (CellSize - 2 * CellMargin) / 2f / MaxReach;

    static int CellOf(float u) => (int)MathF.Floor(u / CellSize);

    public Island? IslandAtTile(int x, int y)
    {
        var (u, v) = Units(x, y);
        var island = IslandInCell(CellOf(u), CellOf(v));
        if (island is null) return null;
        return IsInside(island.Value, u, v) ? island : null;
    }

    public TileKind GetTile(int x, int y)
    {
        var (u, v) = Units(x, y);
        var island = IslandInCell(CellOf(u), CellOf(v));
        if (island is null || !IsInside(island.Value, u, v))
            return TileKind.Sky;

        float n = ValueNoise.Fbm(Seed + 7, u / 6f, v / 6f);
        if (n > 0.74f) return TileKind.Stone;
        if (n > 0.67f) return TileKind.Dirt;
        if (n < 0.33f) return TileKind.GrassDark;
        if (Hash.Unit(Seed, x, y, salt: 9) < 0.05f) return TileKind.Flowers;
        return TileKind.Grass;
    }

    public bool IsGround(int x, int y) => GetTile(x, y).IsGround();

    /// <summary>Marks a column with no ground at all (open sky).</summary>
    public const int NoGround = -1000;

    /// <summary>Blocks can go from MinLevel (a little below the islands' surface, for bridges) up to MaxLevel - 1.</summary>
    public const int MinLevel = -3, MaxLevel = 16;

    /// <summary>Levels above its ground that a tree takes up: no blocks go there.</summary>
    public const int TreeSpan = 6;

    /// <summary>
    /// The ground's own height on a hex, in levels (blocks): gentle plateaus of
    /// 0, 1 or 2. The area around the spawn point is kept flat at 0.
    /// </summary>
    public int NaturalHeight(int x, int y)
    {
        if (!IsGround(x, y)) return NoGround;
        var (sx, sy) = SpawnTile;
        int fromSpawn = Hex.Distance(x, y, sx, sy);
        if (fromSpawn <= SpawnClearing + 1) return 0;
        var (u, v) = Units(x, y);
        float n = ValueNoise.Fbm(Seed + 55, u / 7f, v / 7f, 2);
        int h = n > 0.66f ? 2 : n > 0.55f ? 1 : 0;
        // Ease up out of the flat spawn area rather than jumping straight to 2.
        return Math.Min(h, fromSpawn - SpawnClearing - 1);
    }

    /// <summary>
    /// Is the cell (x, y, level) solid? Natural ground fills every level below
    /// its height; placed blocks fill their own level.
    /// </summary>
    public bool IsSolid(int x, int y, int level)
    {
        int h = NaturalHeight(x, y);
        if (h != NoGround && level < h) return true;
        return Edits.BlockAt(x, y, level) != BlockKind.None;
    }

    /// <summary>Highest standing surface in a hex column (ground or the top of its highest block). NoGround if none.</summary>
    public int ColumnTop(int x, int y)
    {
        int h = NaturalHeight(x, y);
        var blocks = Edits.BlocksIn(x, y);
        if (blocks.Count > 0) h = Math.Max(h, blocks[blocks.Count - 1].Key + 1);
        return h;
    }

    public int ColumnTopAtPixel(float px, float py)
    {
        var (q, r) = Hex.FromPixel(px, py);
        return ColumnTop(q, r);
    }

    /// <summary>
    /// A placed block's footprint: a post half a hex wide, about a tree
    /// trunk's girth, at its hex's centre (world px). You can walk between two.
    /// </summary>
    public const float BlockRadius = 5f;

    /// <summary>
    /// How far from a block's centre you can stand on its top: half a hex, so
    /// posts next to each other join up into something you can walk along.
    /// </summary>
    public const float BlockTopReach = Hex.Width / 2f;

    /// <summary>
    /// The surface someone at (px, py) and height z would stand on: the
    /// ground of that hex, or the top of a block whose post they're over,
    /// whichever is highest but no more than <paramref name="stepUp"/> above z.
    /// NoGround if there's only sky below.
    /// </summary>
    public int FloorBelowAtPixel(float px, float py, float z, float stepUp = 0f)
    {
        var (q, r) = Hex.FromPixel(px, py);
        int best = NoGround;
        int h = NaturalHeight(q, r);
        if (h != NoGround && h <= z + stepUp + 0.001f) best = h;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0 || DistToCenter(px, py, bq, br) > BlockTopReach) continue;
            foreach (var (level, _) in blocks)
                if (level + 1 <= z + stepUp + 0.001f && level + 1 > best) best = level + 1;
        }
        return best;
    }

    /// <summary>
    /// Would a round body at (px, py), standing at height z and
    /// <paramref name="height"/> levels tall, overlap anything solid? Ground
    /// counts by hex; blocks by their post. Anything lower than z + stepUp is
    /// something to step onto, not a wall.
    /// </summary>
    public bool BodyBlockedAtPixel(float px, float py, float z, float radius, float height, float stepUp)
    {
        var (q, r) = Hex.FromPixel(px, py);
        int h = NaturalHeight(q, r);
        if (h != NoGround && h > z + stepUp) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0 || DistToCenter(px, py, bq, br) >= BlockRadius + radius) continue;
            foreach (var (level, _) in blocks)
                if (level + 1 > z + stepUp && level < z + height - 0.001f) return true;
        }
        return false;
    }

    /// <summary>Is there something solid at this level right over a round body at (px, py)? For head bumps.</summary>
    public bool SolidOverAtPixel(float px, float py, int level, float radius)
    {
        var (q, r) = Hex.FromPixel(px, py);
        int h = NaturalHeight(q, r);
        if (h != NoGround && level < h) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            if (Edits.BlockAt(bq, br, level) != BlockKind.None && DistToCenter(px, py, bq, br) < BlockRadius + radius) return true;
        }
        return false;
    }

    public static float DistToCenter(float px, float py, int q, int r)
    {
        var (cx, cy) = Hex.Center(q, r);
        float dx = px - cx, dy = py - cy;
        return MathF.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Trees stay this many tiles away from the spawn point, so arrivals have room.</summary>
    public const int SpawnClearing = 5;

    /// <summary>
    /// The tree on a tile, if any. Oaks grow on grass, never on a tile at the
    /// island's edge, and cluster into groves where a slow noise field is high.
    /// Like the terrain, this is a pure function of the seed.
    /// </summary>
    public Tree? TreeAt(int x, int y)
    {
        if (Edits.IsGrown(x, y))
        {
            var (cx, cy) = Hex.Center(x, y);
            return new Tree(x, y, cx, cy, PlantedTreeSize(x, y));
        }
        if (Edits.IsRemoved(x, y) || BlocksInTreeSpace(x, y)) return null;
        return NaturalTreeAt(x, y);
    }

    /// <summary>Whether blocks fill any of the space a tree on this hex would take up.</summary>
    public bool BlocksInTreeSpace(int x, int y)
    {
        int h = NaturalHeight(x, y);
        return h != NoGround && Edits.AnyBlockIn(x, y, h, h + TreeSpan);
    }

    /// <summary>How big a planted acorn grows. Decided by the spot, so everyone agrees.</summary>
    public TreeSize PlantedTreeSize(int x, int y)
    {
        float roll = Hash.Unit(Seed, x, y, salt: 30);
        return roll < 0.4f ? TreeSize.Small : roll < 0.85f ? TreeSize.Medium : TreeSize.Tall;
    }

    /// <summary>True for grass tiles away from the island's edge: where oaks can grow.</summary>
    public bool IsFertile(int x, int y)
    {
        var kind = GetTile(x, y);
        if (kind is not (TileKind.Grass or TileKind.GrassDark or TileKind.Flowers)) return false;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!IsGround(x + dq, y + dr)) return false;
        return true;
    }

    /// <summary>An acorn can go here: fertile, no blocks where the tree would grow, and no tree or sapling already.</summary>
    public bool CanPlantAt(int x, int y) => IsFertile(x, y) && !BlocksInTreeSpace(x, y) && TreeAt(x, y) == null && !Edits.HasSapling(x, y);

    Tree? NaturalTreeAt(int x, int y)
    {
        var kind = GetTile(x, y);
        if (kind is not (TileKind.Grass or TileKind.GrassDark or TileKind.Flowers)) return null;

        var (sx, sy) = SpawnTile;
        if (Hex.Distance(x, y, sx, sy) <= SpawnClearing) return null;

        var (u, v) = Units(x, y);
        float grove = ValueNoise.Fbm(Seed + 101, u / 9f, v / 9f, 2);
        float chance = grove > 0.62f ? 0.45f : grove > 0.5f ? 0.12f : 0.025f;
        if (Hash.Unit(Seed, x, y, salt: 20) >= chance) return null;

        // Keep a full ring of ground around the trunk so trees never hang off cliffs.
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!IsGround(x + dq, y + dr)) return null;

        float jx = (Hash.Unit(Seed, x, y, salt: 21) - 0.5f) * 6f;
        float jy = (Hash.Unit(Seed, x, y, salt: 22) - 0.5f) * 6f;
        float roll = Hash.Unit(Seed, x, y, salt: 23);
        var size = roll < 0.3f ? TreeSize.Small : roll < 0.75f ? TreeSize.Medium : TreeSize.Tall;
        var (cx, cy) = Hex.Center(x, y);
        return new Tree(x, y, cx + jx, cy + jy, size);
    }

    /// <summary>
    /// True if a body of the given radius at (px, py), standing at height
    /// <paramref name="z"/> (levels), would overlap a tree trunk. You can pass
    /// over a tree if you're high enough above its base.
    /// </summary>
    public bool HitsTree(float px, float py, float radius, float z = float.NaN)
    {
        var (hq, hr) = Hex.FromPixel(px, py);
        float reach = radius + Tree.TrunkRadius;
        for (int i = -1; i < 6; i++)
        {
            int q = hq, r = hr;
            if (i >= 0) { q += Hex.Neighbors[i].Dq; r += Hex.Neighbors[i].Dr; }
            if (TreeAt(q, r) is not { } t) continue;
            if (!float.IsNaN(z) && z >= NaturalHeight(q, r) + 2.5f) continue;
            float dx = px - t.X, dy = py - t.Y;
            if (dx * dx + dy * dy < reach * reach) return true;
        }
        return false;
    }

    /// <summary>Ground check for a point in world pixels.</summary>
    public bool IsGroundAtPixel(float px, float py)
    {
        var (q, r) = Hex.FromPixel(px, py);
        return IsGround(q, r);
    }

    /// <summary>
    /// How dangerous the sky is here, from 0 at the start island upward.
    /// Measured in island cells from the origin; later milestones scale
    /// enemies and loot by it.
    /// </summary>
    public float DifficultyAtTile(int x, int y)
    {
        var (u, v) = Units(x, y);
        float dx = u - StartIsland.CenterX, dy = v - StartIsland.CenterY;
        return MathF.Sqrt(dx * dx + dy * dy) / CellSize;
    }

    /// <summary>Whether a point (in units) is on the island.</summary>
    bool IsInside(Island island, float x, float y)
    {
        float dx = MathF.Abs(x - island.CenterX);
        float dy = MathF.Abs(y - island.CenterY);
        // Hexagonal distance (pointy-top, corners at one radius) so islands are
        // hex-shaped, like everything else the world grows.
        float d = MathF.Max(dx, 0.5f * dx + 0.8660254f * dy) / (0.8660254f * island.Radius);
        if (d < 0.5f) return true;      // solid core, never holes in the middle
        if (d > MaxReach) return false;
        // Ragged coastline: noise at a scale tied to the island, so small
        // islands get chunky outlines and big ones get bays and headlands.
        float scale = MathF.Max(3f, island.Radius * 0.45f);
        float wobble = ValueNoise.Fbm(Seed + 31 + island.CellX * 7 + island.CellY * 13, x / scale, y / scale, 2);
        // Threshold ranges from 0.55 to MaxReach (1.15) radii.
        return d < 0.85f + EdgeWobble * (wobble - 0.5f) * 2f;
    }

    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
