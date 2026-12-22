using System;

namespace Driftlanders.Core.World;

/// <summary>
/// The Drift: an endless sky with floating islands, generated purely from a
/// seed. Every client runs this same code, so the host only has to send the
/// seed (plus, in later milestones, whatever players changed).
///
/// The ground is a hex grid (see <see cref="Hex"/>); "tile" below means one
/// hex, addressed by axial (q, r). Island shapes are laid out in "units" of
/// 16 world pixels and then sampled at each hex's centre.
///
/// Islands of every size are scattered over the sky and never touch (see
/// IslandWorld.Layout.cs). To keep lookups cheap the islands near each square
/// cell of sky are remembered: a tile only ever asks its own cell.
/// </summary>
public sealed partial class IslandWorld
{
    public const float UnitSize = 16f;  // world pixels per island-layout unit

    public const int CellSize = 48;     // units per cell of sky (each side)

    public const int ChunkSize = 32;    // hexes per render cache chunk (each side, in q and r)

    const float EdgeWobble = 0.30f;     // how ragged coastlines are

    const float MaxReach = 0.85f + EdgeWobble; // furthest land can reach, in radii

    public int Seed { get; }

    /// <summary>What players have changed (chopped and planted trees), on top of the seed.</summary>
    public WorldEdits Edits { get; } = new();

    /// <summary>Items lying in the world. The host owns them; clients hold its latest copy.</summary>
    public Sim.Drops Drops { get; } = new();

    /// <summary>The creatures in the world. The host runs them; they are not saved.</summary>
    public Sim.Mobs Mobs { get; }

    public IslandWorld(int seed)
    {
        Seed = seed;
        Mobs = new Sim.Mobs(seed);
        Edits.Natural = NaturalFeature;
    }

    /// <summary>Hex where players first appear.</summary>
    public (int Q, int R) SpawnTile => Hex.FromPixel(StartIsland.CenterX * UnitSize, StartIsland.CenterY * UnitSize);

    (int Q, int R)? _arrival;

    /// <summary>The hexes the Altar of Serenity stands on, and its foot, once it has been found in this world (0.4.3, see <see cref="Canvas.Landmarks.Shelters"/>).</summary>
    internal (System.Collections.Generic.HashSet<(int Q, int R)> Hexes, int Foot)? AltarArea;

    /// <summary>
    /// Hex where players are put when they arrive or respawn: the spawn hex, or, once the Altar of Serenity stands on
    /// it (0.4.2, Canvas.Landmarks), the open ground just in front of the altar.
    /// </summary>
    public (int Q, int R) ArrivalTile { get => _arrival ?? SpawnTile; set => _arrival = value; }

    /// <summary>World-pixel centre of a hex.</summary>
    public static (float X, float Y) TileCenter(int q, int r) => Hex.Center(q, r);

    /// <summary>The kind of ground in a cell as it is now, after digging and filling. Sky if there's none.</summary>
    public TileKind CellKind(int q, int r, int level)
    {
        var c = Edits.Cells(q, r);
        if (c != null && c.TryGetValue(level, out var kind)) return kind;
        return GeneratedCell(q, r, level);
    }

    /// <summary>
    /// Is a column's ground all one piece from its lowest cell to its highest, so that there is no need to ask cell by
    /// cell? Not where anyone has dug or filled it, nor over a natural cave (0.4.4).
    /// </summary>
    public bool IsWhole(int q, int r) => Edits.Cells(q, r) == null && Gen(q, r).Hollows == 0;

    /// <summary>
    /// The levels a column's ground lies between as it is now: its lowest
    /// cell, and one past its highest. There can be holes in between. Lo equals
    /// Hi where there is no ground at all.
    /// </summary>
    public (int Lo, int Hi) GroundSpan(int q, int r)
    {
        var g = Gen(q, r);
        var c = Edits.Cells(q, r);
        if (c == null) return g.Ground ? (g.Bottom, g.Height) : (0, 0);
        int lo = g.Ground ? g.Bottom : int.MaxValue, hi = g.Ground ? g.Height : int.MinValue;
        if (c.Count > 0) { lo = Math.Min(lo, c.Keys[0]); hi = Math.Max(hi, c.Keys[c.Count - 1] + 1); }
        while (hi > lo && CellKind(q, r, hi - 1) == TileKind.Sky) hi--;
        while (lo < hi && CellKind(q, r, lo) == TileKind.Sky) lo++;
        return lo < hi ? (lo, hi) : (0, 0);
    }

    /// <summary>The surface of a hex as it is now: the kind of its top cell of ground, or Sky.</summary>
    public TileKind GetTile(int q, int r)
    {
        int top = NaturalHeight(q, r);
        return top == NoGround ? TileKind.Sky : CellKind(q, r, top - 1);
    }

    /// <summary>Whether a hex is part of an island (it always keeps at least its Aetherroot).</summary>
    public bool IsGround(int q, int r) => Gen(q, r).Ground;

    /// <summary>Marks a column with no ground at all (open sky).</summary>
    public const int NoGround = -1000;

    /// <summary>Blocks can go from MinLevel (below the deepest island, so you can build in tunnels and under overhangs) up to MaxLevel - 1.</summary>
    public const int MinLevel = -(MaxDepth + 4), MaxLevel = 16;

    /// <summary>
    /// The height of the ground on a hex as it is now, in levels (blocks): what
    /// the seed grew (plateaus of 0, 1 or 2; far more on Rocky islands), less what was dug off, plus what
    /// was put back on. Placed blocks such as logs don't count.
    /// </summary>
    public int NaturalHeight(int q, int r)
    {
        var (lo, hi) = GroundSpan(q, r);
        return lo == hi ? NoGround : hi;
    }

    /// <summary>The level of a column's lowest cell of ground (its Aetherroot, on an island), or NoGround.</summary>
    public int GroundBottom(int q, int r)
    {
        var (lo, hi) = GroundSpan(q, r);
        return lo == hi ? NoGround : lo;
    }

    /// <summary>Is there ground in the cell (q, r, level)?</summary>
    public bool GroundAt(int q, int r, int level) => CellKind(q, r, level) != TileKind.Sky;

    /// <summary>
    /// Is the cell (q, r, level) solid? Ground fills its own cells (there can be
    /// hollows dug under it); placed blocks fill their own level.
    /// </summary>
    public bool IsSolid(int q, int r, int level) => GroundAt(q, r, level) || Edits.BlockAt(q, r, level).IsSolid();

    /// <summary>Highest standing surface in a hex column (ground or the top of its highest block). NoGround if none.</summary>
    public int ColumnTop(int q, int r)
    {
        int h = NaturalHeight(q, r);
        var blocks = Edits.BlocksIn(q, r);
        for (int i = blocks.Count - 1; i >= 0; i--)
            if (blocks[i].Value.IsSolid()) { h = Math.Max(h, blocks[i].Key + 1); break; }
        return h;
    }

    public int ColumnTopAtPixel(float px, float py)
    {
        var (q, r) = Hex.FromPixel(px, py);
        return ColumnTop(q, r);
    }

    /// <summary>Ground check for a point in world pixels.</summary>
    public bool IsGroundAtPixel(float px, float py)
    {
        var (q, r) = Hex.FromPixel(px, py);
        return IsGround(q, r);
    }

    public static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);

    static float Lerp(float a, float b, float t) => a + (b - a) * t;
}
