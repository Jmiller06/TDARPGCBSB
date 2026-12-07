using System;
using System.Collections.Generic;
using Drift.Core.World;

namespace Drift.Iso;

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
    readonly Dictionary<(int, int), sbyte[]> _heights = new();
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
        _heights.Clear();
    }

    public TileKind Get(int x, int y)
    {
        CheckTerrain();
        int cx = IslandWorld.FloorDiv(x, N), cy = IslandWorld.FloorDiv(y, N);
        if (!_chunks.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new TileKind[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                    chunk[ly * N + lx] = _world.GetTile(cx * N + lx, cy * N + ly);
            _chunks[(cx, cy)] = chunk;
        }
        return chunk[(y - cy * N) * N + (x - cx * N)];
    }

    public bool IsGround(int x, int y) => Get(x, y) != TileKind.Sky;

    /// <summary>The ground's height as it is now (no blocks), or NoGround for sky.</summary>
    public int NaturalHeight(int x, int y)
    {
        CheckTerrain();
        if (!IsGround(x, y)) return IslandWorld.NoGround;
        int cx = IslandWorld.FloorDiv(x, N), cy = IslandWorld.FloorDiv(y, N);
        if (!_heights.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new sbyte[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                {
                    int h = _world.NaturalHeight(cx * N + lx, cy * N + ly);
                    chunk[ly * N + lx] = (sbyte)(h == IslandWorld.NoGround ? 0 : h);
                }
            _heights[(cx, cy)] = chunk;
        }
        return chunk[(y - cy * N) * N + (x - cx * N)];
    }

    /// <summary>Highest surface in the column, ground or block, or NoGround.</summary>
    public int ColumnTop(int x, int y)
    {
        int h = NaturalHeight(x, y);
        var blocks = _world.Edits.BlocksIn(x, y);
        return blocks.Count > 0 ? Math.Max(h, blocks[blocks.Count - 1].Key + 1) : h;
    }

    int _treesVersion = -1;

    public Tree? TreeAt(int x, int y)
    {
        // Someone chopped or grew a tree: regenerate tree chunks as they're needed.
        if (_treesVersion != _world.Edits.Version) { _trees.Clear(); _treesVersion = _world.Edits.Version; }
        int cx = IslandWorld.FloorDiv(x, N), cy = IslandWorld.FloorDiv(y, N);
        if (!_trees.TryGetValue((cx, cy), out var chunk))
        {
            chunk = new Tree?[N * N];
            for (int ly = 0; ly < N; ly++)
                for (int lx = 0; lx < N; lx++)
                    chunk[ly * N + lx] = _world.TreeAt(cx * N + lx, cy * N + ly);
            _trees[(cx, cy)] = chunk;
        }
        return chunk[(y - cy * N) * N + (x - cx * N)];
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
        foreach (var key in _evict) { _chunks.Remove(key); _trees.Remove(key); _heights.Remove(key); }
    }
}
