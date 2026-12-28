using System;
using System.Collections.Generic;
using Driftlanders.Core.World;

namespace Driftlanders.Client;

/// <summary>
/// Remembers generated tiles in chunks so drawing doesn't re-run the noise
/// for every tile every frame. Chunks far from the camera are forgotten.
/// </summary>
public sealed class TerrainCache
{
    const int N = IslandWorld.ChunkSize;
    readonly IslandWorld _world;
    readonly Dictionary<(int, int), TileKind[]> _chunks = new();
    readonly Dictionary<(int, int), Tree?[]> _trees = new();
    readonly Dictionary<(int, int), ColInfo[]> _spans = new();

    /// <summary>
    /// A column of ground as it is now: its lowest level and one past its
    /// highest (equal if there's none), and whether there may be holes in between
    /// (someone has dug or filled it, or there is a natural cave), so that each cell has to be asked for.
    /// </summary>
    public readonly record struct ColInfo(sbyte Lo, sbyte Hi, bool Holes)
    {
        public bool Any => Lo < Hi;
    }
    readonly List<(int, int)> _evict = new();

    public TerrainCache(IslandWorld world) => _world = world;

    public int ChunkCount => _chunks.Count;

    int _terrainVersion;

    /// <summary>Someone dug or filled the ground: forget surfaces and heights, they're cheap to ask for again.</summary>
    void CheckTerrain()
    {
        if (_terrainVersion == _world.Edits.TerrainVersion) return;
        _terrainVersion = _world.Edits.TerrainVersion;
        _chunks.Clear();
        _spans.Clear();
    }

    public TileKind Get(int q, int r)
    {
        CheckTerrain();
        int cx = IslandWorld.FloorDiv(q, N), cy = IslandWorld.FloorDiv(r, N);
        if (!_chunks.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new TileKind[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                    chunk[ly * N + lx] = _world.GetTile(cx * N + lx, cy * N + ly);
            _chunks[(cx, cy)] = chunk;
        }
        return chunk[(r - cy * N) * N + (q - cx * N)];
    }

    public bool IsGround(int q, int r) => Get(q, r) != TileKind.Sky;

    public ColInfo Span(int q, int r)
    {
        CheckTerrain();
        int cx = IslandWorld.FloorDiv(q, N), cy = IslandWorld.FloorDiv(r, N);
        if (!_spans.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new ColInfo[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                {
                    var (lo, hi) = _world.GroundSpan(cx * N + lx, cy * N + ly);
                    chunk[ly * N + lx] = new ColInfo((sbyte)lo, (sbyte)hi, !_world.IsWhole(cx * N + lx, cy * N + ly));
                }
            _spans[(cx, cy)] = chunk;
        }
        return chunk[(r - cy * N) * N + (q - cx * N)];
    }

    /// <summary>Is there ground in this cell? Quick for columns in one piece.</summary>
    public bool GroundAt(ColInfo col, int q, int r, int level) =>
        level >= col.Lo && level < col.Hi && (!col.Holes || _world.GroundAt(q, r, level));

    /// <summary>The top of the ground as it is now (no blocks), or NoGround for sky.</summary>
    public int NaturalHeight(int q, int r)
    {
        var col = Span(q, r);
        return col.Any ? col.Hi : IslandWorld.NoGround;
    }

    /// <summary>Highest surface in the column, ground or block, or NoGround.</summary>
    public int ColumnTop(int q, int r)
    {
        int h = NaturalHeight(q, r);
        var blocks = _world.Edits.BlocksIn(q, r);
        for (int i = blocks.Count - 1; i >= 0; i--)
            if (blocks[i].Value.IsSolid()) return Math.Max(h, blocks[i].Key + 1);
        return h;
    }

    /// <summary>
    /// The top of the highest thing in the column, ground or anything built: Core Blocks, platforms, stairs,
    /// furniture, torches, floor boards. Asked when a column stands below the bottom of the view, to know whether
    /// it reaches up into it (0.5: asked of Core Blocks alone, a tower lost its floors there and kept its pillars).
    /// </summary>
    public int BuiltTop(int q, int r)
    {
        int h = NaturalHeight(q, r);
        var blocks = _world.Edits.BlocksIn(q, r);
        if (blocks.Count > 0) h = Math.Max(h, blocks[^1].Key + 1);
        foreach (int level in _world.Edits.BoardLevels(q, r)) h = Math.Max(h, level + 1);
        return h;
    }

    int _treesVersion = -1;

    public Tree? TreeAt(int q, int r)
    {
        // Someone chopped or grew a tree: regenerate tree chunks as they're needed.
        if (_treesVersion != _world.Edits.Version) { _trees.Clear(); _treesVersion = _world.Edits.Version; }
        int cx = IslandWorld.FloorDiv(q, N), cy = IslandWorld.FloorDiv(r, N);
        if (!_trees.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new Tree?[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                    chunk[ly * N + lx] = _world.TreeAt(cx * N + lx, cy * N + ly);
            _trees[(cx, cy)] = chunk;
        }
        return chunk[(r - cy * N) * N + (q - cx * N)];
    }

    /// <summary>Drops chunks more than <paramref name="keep"/> chunks from the given tile.</summary>
    public void Trim(int centerTileX, int centerTileY, int keep)
    {
        int ccx = IslandWorld.FloorDiv(centerTileX, N), ccy = IslandWorld.FloorDiv(centerTileY, N);
        _evict.Clear();
        foreach (var key in _chunks.Keys)
            if (System.Math.Abs(key.Item1 - ccx) > keep || System.Math.Abs(key.Item2 - ccy) > keep)
                _evict.Add(key);
        foreach (var key in _trees.Keys)
            if (System.Math.Abs(key.Item1 - ccx) > keep || System.Math.Abs(key.Item2 - ccy) > keep)
                _evict.Add(key);
        foreach (var key in _evict) { _chunks.Remove(key); _trees.Remove(key); _spans.Remove(key); }
    }
}
