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

    public IslandWorld(int seed)
    {
        Seed = seed;
        Edits.Natural = NaturalFeature;
    }

    readonly System.Collections.Generic.Dictionary<(int, int), (int Level, BlockKind Kind)?> _features = new();

    /// <summary>
    /// What the seed left lying on a hex: loose rocks (a few on grass and dirt,
    /// a lot on gravel and bare stone) and, far fewer, lumps of stone with
    /// Incendium in them. Never where a tree grows or on the spawn hex.
    /// </summary>
    public (int Level, BlockKind Kind)? NaturalFeature(int x, int y)
    {
        if (_features.TryGetValue((x, y), out var known)) return known;
        if (_features.Count > 400_000) _features.Clear();
        return _features[(x, y)] = GrowFeature(x, y);
    }

    /// <summary>Chance of a rock, and of an ore node, on each kind of surface.</summary>
    public const float RockOnGrass = 0.02f, RockOnStone = 0.30f, NodeOnGrass = 0.004f, NodeOnStone = 0.03f;

    (int Level, BlockKind Kind)? GrowFeature(int x, int y)
    {
        var gen = Gen(x, y);
        if (!gen.Ground || (x, y) == SpawnTile) return null;
        bool stony = gen.Surface is TileKind.Stone or TileKind.Gravel;
        float roll = Hash.Unit(Seed, x, y, salt: 60);
        float node = stony ? NodeOnStone : NodeOnGrass, rock = stony ? RockOnStone : RockOnGrass;
        if (roll >= node + rock || NaturalTreeAt(x, y) != null) return null;
        return (gen.Height, roll < node ? BlockKind.IncendiumNode : BlockKind.Rock);
    }

    /// <summary>Radius of the starting island, in units: several times any other island.</summary>
    public const float StartRadius = 48f;

    /// <summary>
    /// The starting island has a block of cells to itself and its neighbours:
    /// cells -StartBlock to +StartBlock each way. The ordinary scatter of
    /// islands begins outside it.
    /// </summary>
    public const int StartBlock = 2;

    /// <summary>Open sky between the starting island's coast and each neighbour's, in units: near enough to see across.</summary>
    public const float NeighbourGap = 6f;

    /// <summary>The island every new world starts on, centred in cell (0, 0). In units.</summary>
    public Island StartIsland => new(0, 0, CellSize / 2f, CellSize / 2f, StartRadius);

    static bool InStartBlock(int cellX, int cellY) => Math.Abs(cellX) <= StartBlock && Math.Abs(cellY) <= StartBlock;

    Island[]? _neighbours;

    /// <summary>
    /// One to five islands (the seed says how many) standing just off the
    /// starting island's coast, each in its own direction, so that there is
    /// always somewhere to see and to build toward from its edges.
    /// </summary>
    public System.Collections.Generic.IReadOnlyList<Island> StartNeighbours => _neighbours ??= PlaceNeighbours();

    Island[] PlaceNeighbours()
    {
        var start = StartIsland;
        int count = 1 + (int)(Hash.Mix(Seed, 0, 0, 90) % 5);
        // Six directions to choose from, in an order the seed shuffles.
        var sectors = new int[] { 0, 1, 2, 3, 4, 5 };
        for (int i = 5; i > 0; i--)
        {
            int j = (int)(Hash.Mix(Seed, i, 0, 91) % (uint)(i + 1));
            (sectors[i], sectors[j]) = (sectors[j], sectors[i]);
        }
        var placed = new System.Collections.Generic.List<Island>();
        for (int i = 0; i < count; i++)
        {
            float angle = (sectors[i] + 0.5f + (Hash.Unit(Seed, i, 1, salt: 92) - 0.5f) * 0.6f) * MathF.PI / 3f;
            float dx = MathF.Cos(angle), dy = MathF.Sin(angle);
            float radius = Lerp(5f, 11f, Hash.Unit(Seed, i, 2, salt: 93));
            // Where the starting island's land ends this way.
            float coast = 0f;
            for (float t = 0f; t <= start.Radius * MaxReach + 1f; t += 0.25f)
                if (CoastMargin(start, start.CenterX + dx * t, start.CenterY + dy * t) > 0f) coast = t;
            // Push the neighbour out until the sky between the two coasts is wide enough, along the line and all round it.
            for (float d = coast + NeighbourGap; d < coast + NeighbourGap + radius * 3f; d += 0.5f)
            {
                var island = new Island(100 + i, 100, start.CenterX + dx * d, start.CenterY + dy * d, radius);
                float near = float.MaxValue;   // its first land along the line from the starting island
                for (float t = coast; t <= d; t += 0.25f)
                    if (CoastMargin(island, start.CenterX + dx * t, start.CenterY + dy * t) > 0f) { near = t; break; }
                if (near == float.MaxValue || near - coast < NeighbourGap || TooClose(island, start, NeighbourGap * 0.6f)) continue;
                placed.Add(island);
                break;
            }
        }
        return placed.ToArray();
    }

    /// <summary>Does any of this island's land come within <paramref name="gap"/> units of the other's?</summary>
    bool TooClose(Island island, Island other, float gap)
    {
        float reach = island.Radius * MaxReach;
        for (float y = -reach; y <= reach; y += 1f)
            for (float x = -reach; x <= reach; x += 1f)
            {
                float px = island.CenterX + x, py = island.CenterY + y;
                if (CoastMargin(island, px, py) <= 0f) continue;
                for (int a = 0; a < 8; a++)
                    if (CoastMargin(other, px + MathF.Cos(a * MathF.PI / 4f) * gap, py + MathF.Sin(a * MathF.PI / 4f) * gap) > 0f) return true;
            }
        return false;
    }

    /// <summary>The island whose land covers a point (in units), if any.</summary>
    Island? IslandAtUnits(float u, float v)
    {
        int cx = CellOf(u), cy = CellOf(v);
        if (!InStartBlock(cx, cy)) return IslandInCell(cx, cy) is { } one && CoastMargin(one, u, v) > 0f ? one : null;
        if (CoastMargin(StartIsland, u, v) > 0f) return StartIsland;
        foreach (var n in StartNeighbours)
            if (CoastMargin(n, u, v) > 0f) return n;
        return null;
    }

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
        // The rest of the starting island's block holds only it and its neighbours (see StartNeighbours).
        if (InStartBlock(cellX, cellY)) return null;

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
        return IslandAtUnits(u, v);
    }

    /// <summary>
    /// What the seed grows in one hex column, before anyone digs: a stack of
    /// cells from Bottom up to Height - 1. The top cell is the Surface kind,
    /// then Soil cells of dirt, then stone (with ore here and there), and the
    /// lowest cell is always Aetherroot.
    /// </summary>
    public readonly record struct ColumnGen(bool Ground, sbyte Height, sbyte Bottom, TileKind Surface, byte Soil);

    readonly System.Collections.Generic.Dictionary<(int, int), ColumnGen> _gen = new();

    /// <summary>The generated column at a hex. Remembered, since everything asks for it constantly.</summary>
    public ColumnGen Gen(int x, int y)
    {
        if (_gen.TryGetValue((x, y), out var g)) return g;
        if (_gen.Count > 400_000) _gen.Clear();
        return _gen[(x, y)] = Generate(x, y);
    }

    /// <summary>Thinnest and thickest an island gets, in cells below level 0.</summary>
    public const int MinDepth = 3, MaxDepth = 12;

    ColumnGen Generate(int x, int y)
    {
        var (u, v) = Units(x, y);
        if (IslandAtUnits(u, v) is not { } island) return default;
        float margin = CoastMargin(island, u, v);

        // What lies on top.
        float n = ValueNoise.Fbm(Seed + 7, u / 6f, v / 6f);
        TileKind surface;
        if (n > 0.74f) surface = TileKind.Stone;
        else if (n > 0.67f) surface = TileKind.Dirt;
        else if (ValueNoise.Fbm(Seed + 13, u / 3f, v / 3f, 2) > 0.76f) surface = TileKind.Gravel;
        else if (n < 0.33f) surface = TileKind.GrassDark;
        else if (Hash.Unit(Seed, x, y, salt: 9) < 0.05f) surface = TileKind.Flowers;
        else surface = TileKind.Grass;

        // Gentle plateaus of 0, 1 or 2, flat around the spawn point.
        int height = 0;
        var (sx, sy) = SpawnTile;
        int fromSpawn = Hex.Distance(x, y, sx, sy);
        if (fromSpawn > SpawnClearing + 1)
        {
            float hn = ValueNoise.Fbm(Seed + 55, u / 7f, v / 7f, 2);
            int h = hn > 0.66f ? 2 : hn > 0.55f ? 1 : 0;
            // Ease up out of the flat spawn area rather than jumping straight to 2.
            height = Math.Min(h, fromSpawn - SpawnClearing - 1);
        }

        // Islands are thin at the coast and deep in the middle, deeper the bigger they are, and never even.
        float rough = ValueNoise.Fbm(Seed + 77, u / 3f, v / 3f, 2) * 2.5f;
        int depth = Math.Clamp(MinDepth + (int)(margin * island.Radius * 0.6f + rough), MinDepth, MaxDepth);

        int soil = surface == TileKind.Stone ? 0 : 2 + (int)(Hash.Mix(Seed, x, y, 40) & 1);
        return new ColumnGen(true, (sbyte)height, (sbyte)-depth, surface, (byte)soil);
    }

    /// <summary>The kind of cell the seed grows at a level of a column (Sky outside it).</summary>
    public TileKind GeneratedCell(int x, int y, int level)
    {
        var g = Gen(x, y);
        if (!g.Ground || level < g.Bottom || level >= g.Height) return TileKind.Sky;
        if (level == g.Bottom) return TileKind.Aetherroot;
        if (level == g.Height - 1) return g.Surface;
        if (level >= g.Height - 1 - g.Soil) return TileKind.Dirt;
        float ore = Hash.Unit(Seed, x, y, salt: 300 + level);
        if (ore < 0.035f) return TileKind.IncendiumOre;
        if (ore < 0.10f) return TileKind.FeroOre;
        return TileKind.Stone;
    }

    /// <summary>The kind of ground in a cell as it is now, after digging and filling. Sky if there's none.</summary>
    public TileKind CellKind(int x, int y, int level)
    {
        var c = Edits.Cells(x, y);
        if (c != null && c.TryGetValue(level, out var kind)) return kind;
        return GeneratedCell(x, y, level);
    }

    /// <summary>
    /// The levels a column's ground lies between as it is now: its lowest
    /// cell, and one past its highest. There can be holes in between. Lo equals
    /// Hi where there is no ground at all.
    /// </summary>
    public (int Lo, int Hi) GroundSpan(int x, int y)
    {
        var g = Gen(x, y);
        var c = Edits.Cells(x, y);
        if (c == null) return g.Ground ? (g.Bottom, g.Height) : (0, 0);
        int lo = g.Ground ? g.Bottom : int.MaxValue, hi = g.Ground ? g.Height : int.MinValue;
        if (c.Count > 0) { lo = Math.Min(lo, c.Keys[0]); hi = Math.Max(hi, c.Keys[c.Count - 1] + 1); }
        while (hi > lo && CellKind(x, y, hi - 1) == TileKind.Sky) hi--;
        while (lo < hi && CellKind(x, y, lo) == TileKind.Sky) lo++;
        return lo < hi ? (lo, hi) : (0, 0);
    }

    /// <summary>The surface of a hex as it is now: the kind of its top cell of ground, or Sky.</summary>
    public TileKind GetTile(int x, int y)
    {
        int top = NaturalHeight(x, y);
        return top == NoGround ? TileKind.Sky : CellKind(x, y, top - 1);
    }

    /// <summary>Whether a hex is part of an island (it always keeps at least its Aetherroot).</summary>
    public bool IsGround(int x, int y) => Gen(x, y).Ground;

    /// <summary>Marks a column with no ground at all (open sky).</summary>
    public const int NoGround = -1000;

    /// <summary>Blocks can go from MinLevel (below the deepest island, so you can build in tunnels and under overhangs) up to MaxLevel - 1.</summary>
    public const int MinLevel = -(MaxDepth + 4), MaxLevel = 16;

    /// <summary>Levels above its ground that a tree takes up: no blocks go there.</summary>
    public const int TreeSpan = 6;

    /// <summary>
    /// The height of the ground on a hex as it is now, in levels (blocks): what
    /// the seed grew (plateaus of 0, 1 or 2), less what was dug off, plus what
    /// was put back on. Placed blocks such as logs don't count.
    /// </summary>
    public int NaturalHeight(int x, int y)
    {
        var (lo, hi) = GroundSpan(x, y);
        return lo == hi ? NoGround : hi;
    }

    /// <summary>The level of a column's lowest cell of ground (its Aetherroot, on an island), or NoGround.</summary>
    public int GroundBottom(int x, int y)
    {
        var (lo, hi) = GroundSpan(x, y);
        return lo == hi ? NoGround : lo;
    }

    /// <summary>Is there ground in the cell (x, y, level)?</summary>
    public bool GroundAt(int x, int y, int level) => CellKind(x, y, level) != TileKind.Sky;

    /// <summary>
    /// Is the cell (x, y, level) solid? Ground fills its own cells (there can be
    /// hollows dug under it); placed blocks fill their own level.
    /// </summary>
    public bool IsSolid(int x, int y, int level) => GroundAt(x, y, level) || Edits.BlockAt(x, y, level).IsSolid();

    /// <summary>World pixels that count as one level of height when measuring a line through the air.</summary>
    const float LevelSpan = 15f;

    /// <summary>
    /// Is the straight line between two points (world pixels, heights in levels)
    /// free of ground? Logs and beams are thin posts and don't count.
    /// </summary>
    public bool ClearLine(float x0, float y0, float z0, float x1, float y1, float z1)
    {
        float dx = x1 - x0, dy = y1 - y0, dz = (z1 - z0) * LevelSpan;
        int steps = (int)MathF.Ceiling(MathF.Sqrt(dx * dx + dy * dy + dz * dz) / 2f);
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            var (q, r) = Hex.FromPixel(x0 + dx * t, y0 + dy * t);
            if (GroundAt(q, r, (int)MathF.Floor(z0 + (z1 - z0) * t))) return false;
        }
        return true;
    }

    /// <summary>
    /// Can an eye at this point see the cell: is there a clear line to just
    /// outside any of its eight faces (six sides, top, bottom) that is open?
    /// </summary>
    public bool CanSeeCell(float ex, float ey, float ez, int q, int r, int level)
    {
        var (cx, cy) = Hex.Center(q, r);
        if (!GroundAt(q, r, level + 1) && ClearLine(ex, ey, ez, cx, cy, level + 1.1f)) return true;
        if (!GroundAt(q, r, level - 1) && ClearLine(ex, ey, ez, cx, cy, level - 0.1f)) return true;
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            if (GroundAt(q + dq, r + dr, level)) continue;
            var (nx, ny) = Hex.Center(dq, dr);
            const float Out = 0.5f + 1.5f / Hex.Width;   // just past the shared side
            if (ClearLine(ex, ey, ez, cx + nx * Out, cy + ny * Out, level + 0.5f)) return true;
        }
        return false;
    }

    /// <summary>The top of the highest cell of ground in a column that is no higher than <paramref name="limit"/>, or NoGround.</summary>
    int GroundFloor(int q, int r, float limit)
    {
        var g = Gen(q, r);
        if (Edits.Cells(q, r) == null)
        {
            if (!g.Ground) return NoGround;
            if (g.Height <= limit) return g.Height;
            int inside = (int)MathF.Floor(limit);
            return inside > g.Bottom ? inside : NoGround;
        }
        var (lo, hi) = GroundSpan(q, r);
        for (int h = Math.Min((int)MathF.Floor(limit), hi); h > lo; h--)
            if (GroundAt(q, r, h - 1)) return h;
        return NoGround;
    }

    /// <summary>Is there ground in a column anywhere between two heights?</summary>
    bool GroundBetween(int q, int r, float from, float to)
    {
        var g = Gen(q, r);
        if (Edits.Cells(q, r) == null) return g.Ground && g.Height > from && g.Bottom < to - 0.001f;
        var (lo, hi) = GroundSpan(q, r);
        for (int level = Math.Max(lo, (int)MathF.Floor(from)); level < hi && level < to - 0.001f; level++)
            if (level + 1 > from && GroundAt(q, r, level)) return true;
        return false;
    }

    /// <summary>Highest standing surface in a hex column (ground or the top of its highest block). NoGround if none.</summary>
    public int ColumnTop(int x, int y)
    {
        int h = NaturalHeight(x, y);
        var blocks = Edits.BlocksIn(x, y);
        for (int i = blocks.Count - 1; i >= 0; i--)
            if (blocks[i].Value.IsSolid()) { h = Math.Max(h, blocks[i].Key + 1); break; }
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
        int best = GroundFloor(q, r, z + stepUp + 0.001f);
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0 || DistToCenter(px, py, bq, br) > BlockTopReach) continue;
            // Only a top with nothing standing on it is a floor: the middle of a stack isn't a step.
            foreach (var (level, kind) in blocks)
                if (kind.IsSolid() && level + 1 <= z + stepUp + 0.001f && level + 1 > best && !IsSolid(bq, br, level + 1)) best = level + 1;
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
        if (GroundBetween(q, r, z + stepUp, z + height)) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            var blocks = Edits.BlocksIn(bq, br);
            if (blocks.Count == 0 || DistToCenter(px, py, bq, br) >= BlockRadius + radius) continue;
            foreach (var (level, kind) in blocks)
                if (kind.IsSolid() && level + 1 > z + stepUp && level < z + height - 0.001f) return true;
        }
        return false;
    }

    /// <summary>Is there something solid at this level right over a round body at (px, py)? For head bumps.</summary>
    public bool SolidOverAtPixel(float px, float py, int level, float radius)
    {
        var (q, r) = Hex.FromPixel(px, py);
        if (GroundAt(q, r, level)) return true;
        for (int i = -1; i < 6; i++)
        {
            int bq = q, br = r;
            if (i >= 0) { bq += Hex.Neighbors[i].Dq; br += Hex.Neighbors[i].Dr; }
            if (Edits.BlockAt(bq, br, level).IsSolid() && DistToCenter(px, py, bq, br) < BlockRadius + radius) return true;
        }
        return false;
    }

    /// <summary>Half a wall's thickness, in world pixels.</summary>
    public const float WallHalfWidth = 1.5f;

    /// <summary>
    /// How close a point is to the nearest wall section standing anywhere
    /// between height z and z + height (levels). float.MaxValue if none is near.
    /// </summary>
    public float WallDistance(float px, float py, float z, float height) => WallDistance(px, py, z, height, out _, out _);

    /// <summary>The same, and which way the nearest section runs (a unit vector along it).</summary>
    public float WallDistance(float px, float py, float z, float height, out float alongX, out float alongY)
    {
        alongX = alongY = 0f;
        if (Edits.WallCount == 0) return float.MaxValue;
        var (q, r) = Hex.FromPixel(px, py);
        float best = float.MaxValue;
        for (int i = -1; i < 6; i++)
        {
            int hq = q, hr = r;
            if (i >= 0) { hq += Hex.Neighbors[i].Dq; hr += Hex.Neighbors[i].Dr; }
            var walls = Edits.WallsFrom(hq, hr);
            if (walls.Count == 0) continue;
            var (ax, ay) = Hex.Center(hq, hr);
            foreach (var (dir, level) in walls)
            {
                if (level + 1 <= z + 0.01f || level >= z + height - 0.001f) continue;
                var (bx, by) = Hex.Center(hq + Hex.Neighbors[dir].Dq, hr + Hex.Neighbors[dir].Dr);
                float dx = bx - ax, dy = by - ay;
                float t = Math.Clamp(((px - ax) * dx + (py - ay) * dy) / (dx * dx + dy * dy), 0f, 1f);
                float ex = px - (ax + dx * t), ey = py - (ay + dy * t);
                float dist = MathF.Sqrt(ex * ex + ey * ey);
                if (dist >= best) continue;
                best = dist;
                float len = MathF.Sqrt(dx * dx + dy * dy);
                alongX = dx / len; alongY = dy / len;
            }
        }
        return best;
    }

    /// <summary>
    /// Does a wall stop a body moving from one point to another at height z? It
    /// does if the move ends touching a wall and closer to it than it began, so
    /// you can always back away from one (or out of one built through you).
    /// Walls are too thin to step up onto: go round, or jump over.
    /// </summary>
    public bool WallBlocksMove(float fromX, float fromY, float toX, float toY, float z, float radius, float height)
    {
        float to = WallDistance(toX, toY, z, height);
        if (to >= WallHalfWidth + radius) return false;
        return to < WallDistance(fromX, fromY, z, height) - 0.001f;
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
        if (!GetTile(x, y).IsGrass()) return false;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!IsGround(x + dq, y + dr)) return false;
        return true;
    }

    /// <summary>An acorn can go here: fertile, no blocks where the tree would grow, and no tree or sapling already.</summary>
    public bool CanPlantAt(int x, int y) => IsFertile(x, y) && !BlocksInTreeSpace(x, y) && TreeAt(x, y) == null && !Edits.HasSapling(x, y)
        && Edits.BlockAt(x, y, NaturalHeight(x, y)) == BlockKind.None;

    Tree? NaturalTreeAt(int x, int y)
    {
        // Decided by what the seed grew, not by what's there now, so digging nearby never conjures a tree.
        if (!Gen(x, y).Surface.IsGrass()) return null;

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

    /// <summary>
    /// How far inside the island's coast a point (in units) is, in radii:
    /// above 0 on land, growing toward the middle; 0 or less over open sky.
    /// </summary>
    float CoastMargin(Island island, float x, float y)
    {
        float dx = MathF.Abs(x - island.CenterX);
        float dy = MathF.Abs(y - island.CenterY);
        // Hexagonal distance (flat-top like the grid, corners at one radius) so
        // islands are hex-shaped, like everything else the world grows.
        float d = MathF.Max(dy, 0.5f * dy + 0.8660254f * dx) / (0.8660254f * island.Radius);
        if (d > MaxReach) return 0f;
        // Ragged coastline: noise at a scale tied to the island, so small
        // islands get chunky outlines and big ones get bays and headlands.
        // The coast sits between 0.55 and MaxReach (1.15) radii, so the core is always solid.
        float scale = MathF.Max(3f, island.Radius * 0.45f);
        float wobble = ValueNoise.Fbm(Seed + 31 + island.CellX * 7 + island.CellY * 13, x / scale, y / scale, 2);
        return 0.85f + EdgeWobble * (wobble - 0.5f) * 2f - d;
    }

    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
