using System;

namespace Drift.Core.World;

/// <summary>
/// The Drift: an endless sky with floating islands, generated purely from a
/// seed. Every client runs this same code, so the host only has to send the
/// seed (plus, in later milestones, whatever players changed).
///
/// The sky is split into square cells. Each cell holds at most one island,
/// sized from tiny to large, and always kept inside its cell so islands never
/// touch. That keeps lookups cheap: a tile only ever checks its own cell.
/// </summary>
public sealed class IslandWorld
{
    public const int TileSize = 16;     // pixels per tile
    public const int CellSize = 48;     // tiles per island cell (each side)
    public const int ChunkSize = 32;    // tiles per render/network chunk (each side)

    const float EdgeWobble = 0.30f;     // how ragged coastlines are
    const float MaxReach = 0.85f + EdgeWobble; // furthest land can reach, in radii
    const int CellMargin = 2;           // open sky kept around each cell's island

    public int Seed { get; }

    /// <summary>What players have changed (chopped and planted trees), on top of the seed.</summary>
    public WorldEdits Edits { get; } = new();

    public IslandWorld(int seed) => Seed = seed;

    /// <summary>The island every new world starts on, centred in cell (0, 0).</summary>
    public Island StartIsland => new(0, 0, CellSize / 2f, CellSize / 2f, 14f);

    /// <summary>Tile where players first appear.</summary>
    public (int X, int Y) SpawnTile => ((int)StartIsland.CenterX, (int)StartIsland.CenterY);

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

    public Island? IslandAtTile(int x, int y)
    {
        var island = IslandInCell(FloorDiv(x, CellSize), FloorDiv(y, CellSize));
        if (island is null) return null;
        return IsInside(island.Value, x, y) ? island : null;
    }

    public TileKind GetTile(int x, int y)
    {
        var island = IslandInCell(FloorDiv(x, CellSize), FloorDiv(y, CellSize));
        if (island is null || !IsInside(island.Value, x, y))
            return TileKind.Sky;

        float n = ValueNoise.Fbm(Seed + 7, x / 6f, y / 6f);
        if (n > 0.74f) return TileKind.Stone;
        if (n > 0.67f) return TileKind.Dirt;
        if (n < 0.33f) return TileKind.GrassDark;
        if (Hash.Unit(Seed, x, y, salt: 9) < 0.05f) return TileKind.Flowers;
        return TileKind.Grass;
    }

    public bool IsGround(int x, int y) => GetTile(x, y).IsGround();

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
            return new Tree(x, y, (x + 0.5f) * TileSize, (y + 0.5f) * TileSize, PlantedTreeSize(x, y));
        if (Edits.IsRemoved(x, y)) return null;
        return NaturalTreeAt(x, y);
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
        return IsGround(x + 1, y) && IsGround(x - 1, y) && IsGround(x, y + 1) && IsGround(x, y - 1);
    }

    /// <summary>An acorn can go here: fertile, and no tree or sapling already.</summary>
    public bool CanPlantAt(int x, int y) => IsFertile(x, y) && TreeAt(x, y) == null && !Edits.HasSapling(x, y);

    Tree? NaturalTreeAt(int x, int y)
    {
        var kind = GetTile(x, y);
        if (kind is not (TileKind.Grass or TileKind.GrassDark or TileKind.Flowers)) return null;

        var (sx, sy) = SpawnTile;
        if (System.Math.Abs(x - sx) <= SpawnClearing && System.Math.Abs(y - sy) <= SpawnClearing) return null;

        float grove = ValueNoise.Fbm(Seed + 101, x / 9f, y / 9f, 2);
        float chance = grove > 0.62f ? 0.45f : grove > 0.5f ? 0.12f : 0.025f;
        if (Hash.Unit(Seed, x, y, salt: 20) >= chance) return null;

        // Keep a full ring of ground around the trunk so trees never hang off cliffs.
        if (!IsGround(x + 1, y) || !IsGround(x - 1, y) || !IsGround(x, y + 1) || !IsGround(x, y - 1)) return null;

        float jx = (Hash.Unit(Seed, x, y, salt: 21) - 0.5f) * 6f;
        float jy = (Hash.Unit(Seed, x, y, salt: 22) - 0.5f) * 6f;
        float roll = Hash.Unit(Seed, x, y, salt: 23);
        var size = roll < 0.3f ? TreeSize.Small : roll < 0.75f ? TreeSize.Medium : TreeSize.Tall;
        return new Tree(x, y, (x + 0.5f) * TileSize + jx, (y + 0.5f) * TileSize + jy, size);
    }

    /// <summary>True if a body of the given radius at (px, py) would overlap a tree trunk.</summary>
    public bool HitsTree(float px, float py, float radius)
    {
        int tx = (int)MathF.Floor(px / TileSize), ty = (int)MathF.Floor(py / TileSize);
        float reach = radius + Tree.TrunkRadius;
        for (int y = ty - 1; y <= ty + 1; y++)
            for (int x = tx - 1; x <= tx + 1; x++)
            {
                if (TreeAt(x, y) is not { } t) continue;
                float dx = px - t.X, dy = py - t.Y;
                if (dx * dx + dy * dy < reach * reach) return true;
            }
        return false;
    }

    /// <summary>Ground check for a point in world pixels.</summary>
    public bool IsGroundAtPixel(float px, float py)
        => IsGround((int)MathF.Floor(px / TileSize), (int)MathF.Floor(py / TileSize));

    /// <summary>
    /// How dangerous the sky is here, from 0 at the start island upward.
    /// Measured in island cells from the origin; later milestones scale
    /// enemies and loot by it.
    /// </summary>
    public float DifficultyAtTile(int x, int y)
    {
        float dx = x - StartIsland.CenterX, dy = y - StartIsland.CenterY;
        return MathF.Sqrt(dx * dx + dy * dy) / CellSize;
    }

    bool IsInside(Island island, int x, int y)
    {
        float dx = x + 0.5f - island.CenterX;
        float dy = y + 0.5f - island.CenterY;
        float d = MathF.Sqrt(dx * dx + dy * dy) / island.Radius;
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
