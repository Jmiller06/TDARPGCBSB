using System;

namespace Driftlanders.Core.World;

/// <summary>Growing the world from the seed: where islands are, the starting island and its neighbours, each column of ground, loose rocks and ore nodes.</summary>
public sealed partial class IslandWorld
{
    readonly System.Collections.Generic.Dictionary<(int, int), (int Level, BlockKind Kind)?> _features = new();

    /// <summary>
    /// What the seed left lying on a hex: loose rocks (a few on grass and dirt,
    /// a lot on gravel and bare stone) and, far fewer, lumps of stone with
    /// Incendium (on Rocky islands also Fero, or nothing) in them. Never where a tree grows or on the spawn hex.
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

    /// <summary>Chance of a node of any kind on a Rocky island, on bare rock and on dirt (Miller, 0.4.4; my numbers).</summary>
    public const float RockyNodeOnStone = 2 * NodeOnStone, RockyNodeOnDirt = 2 * NodeOnGrass;
    /// <summary>How the nodes of Rocky islands divide (Miller, 0.4.4: 50/33/16): the rest are Incendium.</summary>
    public const float StoneNodeShare = 3f / 6f, FeroNodeShare = 2f / 6f;
    /// <summary>How many Stone Nodes are really a Stone Hermit (Miller, 0.4.4).</summary>
    public const float HermitShare = 0.16f;

    /// <summary>Which node grows on a hex of a Rocky island that has one.</summary>
    BlockKind RockyNode(int q, int r)
    {
        float roll = Hash.Unit(Seed, q, r, salt: 65);
        return roll < StoneNodeShare ? StoneNodeOrHermit(Hash.Unit(Seed, q, r, salt: 68))
            : roll < StoneNodeShare + FeroNodeShare ? BlockKind.FeroNode : BlockKind.IncendiumNode;
    }

    /// <summary>A Stone Node, or by its share a Stone Hermit passing for one: half of them small, half big.</summary>
    /// <param name="roll">From 0 up to 1.</param>
    public static BlockKind StoneNodeOrHermit(float roll) =>
        roll >= HermitShare ? BlockKind.StoneNode : roll < HermitShare / 2f ? BlockKind.SmallHermitNode : BlockKind.BigHermitNode;

    (int Level, BlockKind Kind)? GrowFeature(int q, int r)
    {
        var gen = Gen(q, r);
        if (IsArea || !gen.Ground || (q, r) == SpawnTile) return null;
        bool stony = gen.Surface is TileKind.Stone or TileKind.Gravel or TileKind.Marble or TileKind.Basalt;
        float roll = Hash.Unit(Seed, q, r, salt: 60);
        bool rocky = gen.Biome == Biome.Rocky;
        float node = rocky ? stony ? RockyNodeOnStone : RockyNodeOnDirt : stony ? NodeOnStone : NodeOnGrass, rock = stony ? RockOnStone : RockOnGrass;
        if (NaturalTreeAt(q, r) != null) return null;
        if (roll < node + rock) return (gen.Height, roll >= node ? BlockKind.Rock : rocky ? RockyNode(q, r) : BlockKind.IncendiumNode);
        if (rocky)
        {
            // Nothing on top: something may lie on the floor of a cave under it, by the same chances. (One thing to a hex.)
            if (gen.CaveFloor is { } floor)
            {
                float cave = Hash.Unit(Seed, q, r, salt: 66);
                if (cave < RockyNodeOnStone) return (floor, RockyNode(q, r));
                if (cave < RockyNodeOnStone + RockOnStone) return (floor, BlockKind.Rock);
            }
            if (gen.Surface != TileKind.Dirt) return null;
        }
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

    /// <summary>Open sky between the starting island's coast and each neighbour's, in units: near enough to see across.</summary>
    public const float NeighbourGap = 6f;

    /// <summary>The island every new world starts on, centred in cell (0, 0). In units.</summary>
    public Island StartIsland => new(0, 0, CellSize / 2f, CellSize / 2f, StartRadius);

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

    /// <summary>A hex's centre in island-layout units.</summary>
    static (float U, float V) Units(int q, int r)
    {
        var (x, y) = Hex.Center(q, r);
        return (x / UnitSize, y / UnitSize);
    }

    /// <summary>How likely an island away from the start is Rocky rather than Sky Meadows (my number).</summary>
    public const float RockyChance = 0.35f;
    /// <summary>How likely it is Woodlands: as common as Rocky (Miller, 0.4.4). The rest are Sky Meadows.</summary>
    public const float WoodlandsChance = 0.35f;

    /// <summary>The biome of an island away from the start, by its roll (0 up to 1). Rocky islands keep the rolls they had.</summary>
    public static Biome BiomeFor(float roll) => roll < RockyChance ? Biome.Rocky : roll < RockyChance + WoodlandsChance ? Biome.Woodlands : Biome.SkyMeadows;

    static int CellOf(float u) => (int)MathF.Floor(u / CellSize);

    public Island? IslandAtTile(int q, int r)
    {
        var (u, v) = Units(q, r);
        return IslandAt(u, v);
    }

    /// <summary>
    /// What the seed grows in one hex column, before anyone digs: a stack of
    /// cells from Bottom up to Height - 1. The top cell is the Surface kind,
    /// then Soil cells of dirt, then stone (with ore here and there), and the
    /// lowest cell is always Aetherroot. Natural caves (0.4.4) leave some cells
    /// open: Hollows has a bit for each, counted from Bottom.
    /// </summary>
    public readonly record struct ColumnGen(bool Ground, sbyte Height, sbyte Bottom, TileKind Surface, byte Soil, Biome Biome = Biome.SkyMeadows, uint Hollows = 0)
    {
        /// <summary>Is the cell at this level part of a natural cave?</summary>
        public bool Hollow(int level) => Hollows != 0 && level >= Bottom && level < Height && (Hollows >> (level - Bottom) & 1) != 0;

        /// <summary>The level of the floor of the highest natural cave under the surface, or null if there is none.</summary>
        public int? CaveFloor
        {
            get
            {
                if (Hollows == 0) return null;
                int level = Bottom + 31 - System.Numerics.BitOperations.LeadingZeroCount(Hollows);
                while (Hollow(level - 1)) level--;
                return level;
            }
        }
    }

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
        if (IsArea) return CanvasColumn(q, r);
        var (u, v) = Units(q, r);
        if (IslandAt(u, v) is not { } island) return default;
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
            if (surface is TileKind.Stone or TileKind.Marble && BasaltField(u, v)) surface = TileKind.Basalt;
        }
        else if (island.Biome == Biome.Woodlands)
        {
            // Woodlands (Miller, 0.4.4): a lot of lush grass under the trees, glades of plain grass and flowers, and hardly any bare rock.
            if (n > 0.9f) surface = TileKind.Stone;
            else if (n > 0.86f) surface = TileKind.Dirt;
            else if (n < 0.62f) surface = Hash.Unit(Seed, q, r, salt: 9) < 0.03f ? TileKind.Flowers : TileKind.GrassDark;
            else if (Hash.Unit(Seed, q, r, salt: 9) < 0.08f) surface = TileKind.Flowers;
            else surface = TileKind.Grass;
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
            float inland = margin * island.Radius;
            height = RockyHeight(island, u, v, inland, out bool ravine);
            // Every ravine has a way out (Miller, 0.4.4): a stepped gully through its wall.
            int uncut = height;
            if (Relief(island) > 0.4f) height = WithRavineExits(q, r, height);
            bool keepFloor = ravine || height < uncut;
            // A ravine leaves some rock under it.
            depth = Math.Clamp(depth, Math.Min(MaxDepth, 3 - height), MaxDepth);
            int whole = height;
            uint hollows = RockyHollows(island, u, v, inland, -depth, ref height, keepFloor);
            // The floor of a tunnel that comes out into the open is bare rock, and gravel never lies straight over a cave (it would fall in).
            if (height < whole || surface == TileKind.Gravel && hollows >> Math.Max(0, height - 2 - soil + depth) != 0) { surface = TileKind.Stone; soil = 0; }
            return new ColumnGen(true, (sbyte)height, (sbyte)-depth, surface, (byte)soil, island.Biome, hollows);
        }
        // Woodlands (Miller, 0.4.4): a thinner rock layer. Deep soil all the way down to one or two cells of rock over the Aetherroot.
        if (island.Biome == Biome.Woodlands && surface != TileKind.Stone)
            soil = Math.Max(soil, height + depth - 2 - WoodlandsRock - (int)(Hash.Mix(Seed, q, r, 41) & 1));
        return new ColumnGen(true, (sbyte)height, (sbyte)-depth, surface, (byte)soil, island.Biome);
    }

    /// <summary>
    /// Basalt in the Rocky biome (Miller, 0.5.1: "Mix the basalt terrain into the rocky biome"): fields of it among the
    /// stone and marble. Basalt stands in columns, so a field is basalt from its top down to the Aetherroot (ore aside):
    /// a cliff or ravine cut through one shows the columns all the way down.
    /// </summary>
    bool BasaltField(float u, float v) => ValueNoise.Fbm(Seed + 223, u / 5f, v / 5f, 2) > BasaltOver;

    /// <summary>How high the noise must be for basalt: about a fifth of Rocky rock.</summary>
    public const float BasaltOver = 0.6f;

    /// <summary>How many cells of rock lie under a Woodlands island's soil at least (one more in places).</summary>
    public const int WoodlandsRock = 1;

    /// <summary>The kind of cell the seed grows at a level of a column (Sky outside it, and in a natural cave).</summary>
    public TileKind GeneratedCell(int q, int r, int level)
    {
        var g = Gen(q, r);
        if (!g.Ground || level < g.Bottom || level >= g.Height) return TileKind.Sky;
        if (g.Hollow(level)) return TileKind.Sky;
        if (level == g.Bottom) return TileKind.Aetherroot;
        if (level == g.Height - 1) return g.Surface;
        if (level >= g.Height - 1 - g.Soil) return g.Biome == Biome.Rocky && g.Surface == TileKind.Gravel ? TileKind.Gravel : TileKind.Dirt;
        if (IsArea) return TileKind.Stone;   // a canvas or dungeon area: plain rock, no ore
        float ore = Hash.Unit(Seed, q, r, salt: 300 + level);
        if (ore < 0.035f) return TileKind.IncendiumOre;
        if (ore < 0.10f) return TileKind.FeroOre;
        return RockAt(g, q, r, level);
    }

    /// <summary>The rock the seed grows at a level of a column where it grows rock, ore aside: stone, or on a Rocky island marble in seams and basalt in fields.</summary>
    TileKind RockAt(ColumnGen g, int q, int r, int level)
    {
        if (IsArea || g.Biome != Biome.Rocky) return TileKind.Stone;
        var (u, v) = Units(q, r);
        if (BasaltField(u, v)) return TileKind.Basalt;
        // Rocky islands (0.3.3): big seams of marble through the stone.
        return ValueNoise.Fbm(Seed + 211, u / 4f + level * 0.37f, v / 4f - level * 0.23f, 2) > 0.58f ? TileKind.Marble : TileKind.Stone;
    }

    /// <summary>
    /// The rock an ore cell lies in (Miller, 0.5.1: ore "variants... to make them blend in better with the other stone
    /// types"): the rock the seed would have grown there had there been no ore. Ore in a seam of marble is marble with
    /// ore in it, ore in a field of basalt is basalt with ore in it, and digging it leaves that rock's block.
    /// </summary>
    public TileKind OreHost(int q, int r, int level) => RockAt(Gen(q, r), q, r, level);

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
