using System;

namespace Driftlanders.Core.World;

/// <summary>Growing the world from the seed: where islands are, the starting island and its neighbours, each column of ground, loose rocks and ore nodes.</summary>
public sealed partial class IslandWorld
{
    readonly System.Collections.Generic.Dictionary<(int, int), (int Level, BlockKind Kind)?> _features = new();

    /// <summary>
    /// What the seed left lying on a hex: loose rocks (a few on grass and dirt,
    /// a lot on gravel and bare stone) and, far fewer, lumps of stone with
    /// Incendium in them. Never where a tree grows or on the spawn hex.
    /// </summary>
    public (int Level, BlockKind Kind)? NaturalFeature(int q, int r)
    {
        if (_features.TryGetValue((q, r), out var known)) return known;
        if (_features.Count > 400_000) _features.Clear();
        return _features[(q, r)] = GrowFeature(q, r);
    }

    /// <summary>Chance of a rock, and of an ore node, on each kind of surface.</summary>
    public const float GrassOnGrass = 0.12f;
    /// <summary>Chance of a Grub Root on each hex of bare dirt (0.2.4).</summary>
    public const float GrubOnDirt = 0.12f;
    public const float RockOnGrass = 0.02f, RockOnStone = 0.30f, NodeOnGrass = 0.004f, NodeOnStone = 0.03f;

    (int Level, BlockKind Kind)? GrowFeature(int q, int r)
    {
        var gen = Gen(q, r);
        if (IsCanvas || !gen.Ground || (q, r) == SpawnTile) return null;
        bool stony = gen.Surface is TileKind.Stone or TileKind.Gravel or TileKind.Marble;
        float roll = Hash.Unit(Seed, q, r, salt: 60);
        float node = stony ? NodeOnStone : NodeOnGrass, rock = stony ? RockOnStone : RockOnGrass;
        if (NaturalTreeAt(q, r) != null) return null;
        if (roll < node + rock) return (gen.Height, roll < node ? BlockKind.IncendiumNode : BlockKind.Rock);
        // Tall grass on grassy ground (0.2.3), rolled on its own so rocks and nodes stay where they were.
        if (gen.Surface is TileKind.Grass or TileKind.GrassDark or TileKind.Flowers && Hash.Unit(Seed, q, r, salt: 63) < GrassOnGrass)
            return (gen.Height, BlockKind.TallGrass);
        // Grub Roots in patches of bare dirt (0.2.4), rolled on their own too.
        if (gen.Surface == TileKind.Dirt && Hash.Unit(Seed, q, r, salt: 64) < GrubOnDirt)
            return (gen.Height, BlockKind.GrubRoot);
        return null;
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

    /// <summary>The island whose land covers a point (in units), if any: the main island of the sky it is in, or one of the stepping stones round it.</summary>
    Island? IslandAtUnits(float u, float v)
    {
        foreach (var island in Layout(OwnerOf(CellOf(u), CellOf(v))))
        {
            float reach = island.Radius * MaxReach;
            if (MathF.Abs(u - island.CenterX) > reach || MathF.Abs(v - island.CenterY) > reach) continue;
            if (CoastMargin(island, u, v) > 0f) return island;
        }
        return null;
    }

    /// <summary>A hex's centre in island-layout units.</summary>
    static (float U, float V) Units(int q, int r)
    {
        var (x, y) = Hex.Center(q, r);
        return (x / UnitSize, y / UnitSize);
    }

    /// <summary>
    /// The island that owns a cell, or null if that patch of sky is empty. Since 0.3.3 (Miller: Tiny, Small, Medium,
    /// Large and Huge islands) the sky is cut into blocks of cells, each the right size for one island of a size:
    /// 12 by 12 cells for a Huge island, 6 by 6 for a Large, 3 by 3 for a Medium, a single cell for a Small or Tiny.
    /// A block first rolls for its own size of island; if it gets none, each of the blocks inside it rolls in turn.
    /// Nothing big goes in a block that touches the starting island's own block.
    /// </summary>
    public Island? IslandInCell(int cellX, int cellY)
    {
        if (cellX == 0 && cellY == 0)
            return StartIsland;
        // The rest of the starting island's block holds only it and its neighbours (see StartNeighbours).
        if (InStartBlock(cellX, cellY)) return null;
        return Layout(OwnerOf(cellX, cellY))[0];
    }

    /// <summary>
    /// The patch of sky a cell belongs to: the starting island's block, a block of cells a big island has to itself,
    /// or the cell alone. Every patch outside the starting block has its main island (since 0.3.3 none is left empty,
    /// Miller: every island in sight of another).
    /// </summary>
    internal readonly record struct SkyPatch(int Bx, int By, int Span, bool Start)
    {
        public bool Plain => Span == 1 && !Start;
    }

    internal SkyPatch OwnerOf(int cellX, int cellY)
    {
        if (InStartBlock(cellX, cellY)) return new SkyPatch(-StartBlock, -StartBlock, 2 * StartBlock + 1, true);
        foreach (var (span, chance, _, _, salt) in BigIslands)
        {
            int bx = FloorDiv(cellX, span) * span, by = FloorDiv(cellY, span) * span;
            if (BlockTouchesStart(bx, by, span)) continue;
            if (Hash.Unit(Seed, bx, by, salt: salt) < chance) return new SkyPatch(bx, by, span, false);
        }
        return new SkyPatch(cellX, cellY, 1, false);
    }

    /// <summary>The main island of a patch outside the starting block.</summary>
    Island MainIsland(SkyPatch p)
    {
        foreach (var (span, _, lo, hi, salt) in BigIslands)
            if (span == p.Span) return PlaceIsland(p.Bx, p.By, span, Lerp(lo, hi, Hash.Unit(Seed, p.Bx, p.By, salt: salt + 1)));
        float sizeT = Hash.Unit(Seed, p.Bx, p.By, salt: 3);
        float roll = Hash.Unit(Seed, p.Bx, p.By, salt: 2);
        // About a third of single cells hold only a little islet the chains pass through, so the sky is uneven.
        if (roll < 0.35f) return PlaceIsland(p.Bx, p.By, 1, Lerp(2f, 3.5f, sizeT));
        float radius = roll < 0.65f
            ? Lerp(4f, 11f, sizeT)              // tiny, like the starting island's neighbours
            : Lerp(13f, MaxRadius, sizeT);      // small
        return PlaceIsland(p.Bx, p.By, 1, radius);
    }

    /// <summary>Block side in cells, the chance a block has its island, the radius range in units, the hash salt: Huge, Large, Medium.</summary>
    static readonly (int Span, float Chance, float Lo, float Hi, int Salt)[] BigIslands =
    {
        (12, 0.15f, 176f, 208f, 500),   // Huge: twice a Large across
        (6, 0.20f, 88f, 104f, 510),     // Large: twice a Medium across
        (3, 0.25f, 40f, 54f, 520),      // Medium: about the starting island's size (48)
    };

    /// <summary>How likely an island away from the start is Rocky rather than Sky Meadows (my number).</summary>
    public const float RockyChance = 0.35f;

    static bool BlockTouchesStart(int bx, int by, int span) =>
        bx <= StartBlock && bx + span - 1 >= -StartBlock && by <= StartBlock && by + span - 1 >= -StartBlock;

    /// <summary>An island of this radius somewhere inside a block of cells, leaving sky all round, with its biome.</summary>
    Island PlaceIsland(int bx, int by, int span, float radius)
    {
        float reach = radius * MaxReach, size = span * CellSize;
        float slack = MathF.Max(0f, size - 2 * CellMargin - 2 * reach);
        float cx = bx * CellSize + CellMargin + reach + slack * Hash.Unit(Seed, bx, by, salt: 4);
        float cy = by * CellSize + CellMargin + reach + slack * Hash.Unit(Seed, bx, by, salt: 5);
        var biome = Hash.Unit(Seed, bx, by, salt: 6) < RockyChance ? Biome.Rocky : Biome.SkyMeadows;
        return new Island(bx, by, cx, cy, radius, biome);
    }

    /// <summary>Largest radius that still fits inside a cell.</summary>
    public static float MaxRadius => (CellSize - 2 * CellMargin) / 2f / MaxReach;

    static int CellOf(float u) => (int)MathF.Floor(u / CellSize);

    public Island? IslandAtTile(int q, int r)
    {
        var (u, v) = Units(q, r);
        return IslandAtUnits(u, v);
    }

    /// <summary>
    /// What the seed grows in one hex column, before anyone digs: a stack of
    /// cells from Bottom up to Height - 1. The top cell is the Surface kind,
    /// then Soil cells of dirt, then stone (with ore here and there), and the
    /// lowest cell is always Aetherroot.
    /// </summary>
    public readonly record struct ColumnGen(bool Ground, sbyte Height, sbyte Bottom, TileKind Surface, byte Soil, Biome Biome = Biome.SkyMeadows);

    readonly System.Collections.Generic.Dictionary<(int, int), ColumnGen> _gen = new();

    /// <summary>The generated column at a hex. Remembered, since everything asks for it constantly.</summary>
    public ColumnGen Gen(int q, int r)
    {
        if (_gen.TryGetValue((q, r), out var g)) return g;
        if (_gen.Count > 400_000) _gen.Clear();
        return _gen[(q, r)] = Generate(q, r);
    }

    /// <summary>Thinnest and thickest an island gets, in cells below level 0.</summary>
    public const int MinDepth = 3, MaxDepth = 12;

    ColumnGen Generate(int q, int r)
    {
        if (IsCanvas) return CanvasColumn(q, r);
        var (u, v) = Units(q, r);
        if (IslandAtUnits(u, v) is not { } island) return default;
        float margin = CoastMargin(island, u, v);

        // What lies on top.
        float n = ValueNoise.Fbm(Seed + 7, u / 6f, v / 6f);
        TileKind surface;
        if (island.Biome == Biome.Rocky)
        {
            // Rocky (Miller, 0.3.3): no grass, no lush grass, no trees. Bare stone with fields of marble,
            // gravel beds and a few patches of dirt.
            if (ValueNoise.Fbm(Seed + 13, u / 3f, v / 3f, 2) > 0.68f) surface = TileKind.Gravel;
            else if (n > 0.6f) surface = TileKind.Marble;
            else if (n < 0.3f) surface = TileKind.Dirt;
            else surface = TileKind.Stone;
        }
        else if (n > 0.74f) surface = TileKind.Stone;
        else if (n > 0.67f) surface = TileKind.Dirt;
        else if (ValueNoise.Fbm(Seed + 13, u / 3f, v / 3f, 2) > 0.76f) surface = TileKind.Gravel;
        else if (n < 0.33f) surface = TileKind.GrassDark;
        else if (Hash.Unit(Seed, q, r, salt: 9) < 0.05f) surface = TileKind.Flowers;
        else surface = TileKind.Grass;

        // Gentle plateaus of 0, 1 or 2, flat around the spawn point.
        int height = 0;
        var (sx, sy) = SpawnTile;
        int fromSpawn = Hex.Distance(q, r, sx, sy);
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

        int soil = surface == TileKind.Stone ? 0 : 2 + (int)(Hash.Mix(Seed, q, r, 40) & 1);
        if (island.Biome == Biome.Rocky)
        {
            // Rocky ground is mostly rock to the top; dirt lies one cell thick, gravel two.
            soil = surface switch { TileKind.Dirt => 1, TileKind.Gravel => 2, _ => 0 };
            // And it is rougher: crags up to four levels high.
            if (fromSpawn > SpawnClearing + 1)
            {
                float crag = ValueNoise.Fbm(Seed + 57, u / 5f, v / 5f, 2);
                height = crag > 0.72f ? 4 : crag > 0.64f ? 3 : crag > 0.55f ? 2 : crag > 0.45f ? 1 : 0;
            }
        }
        return new ColumnGen(true, (sbyte)height, (sbyte)-depth, surface, (byte)soil, island.Biome);
    }

    /// <summary>The kind of cell the seed grows at a level of a column (Sky outside it).</summary>
    public TileKind GeneratedCell(int q, int r, int level)
    {
        var g = Gen(q, r);
        if (!g.Ground || level < g.Bottom || level >= g.Height) return TileKind.Sky;
        if (level == g.Bottom) return TileKind.Aetherroot;
        if (level == g.Height - 1) return g.Surface;
        if (level >= g.Height - 1 - g.Soil) return g.Biome == Biome.Rocky && g.Surface == TileKind.Gravel ? TileKind.Gravel : TileKind.Dirt;
        float ore = Hash.Unit(Seed, q, r, salt: 300 + level);
        if (ore < 0.035f) return TileKind.IncendiumOre;
        if (ore < 0.10f) return TileKind.FeroOre;
        // Rocky islands (0.3.3): big seams of marble through the stone.
        if (g.Biome == Biome.Rocky)
        {
            var (u, v) = Units(q, r);
            if (ValueNoise.Fbm(Seed + 211, u / 4f + level * 0.37f, v / 4f - level * 0.23f, 2) > 0.58f) return TileKind.Marble;
        }
        return TileKind.Stone;
    }

    /// <summary>
    /// How dangerous the sky is here, from 0 at the start island upward.
    /// Measured in island cells from the origin; later milestones scale
    /// enemies and loot by it.
    /// </summary>
    public float DifficultyAtTile(int q, int r)
    {
        var (u, v) = Units(q, r);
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
}
