using System;
using System.Collections.Generic;
using Drift.Core.World;
using Godot;

namespace Drift.Game;

/// <summary>
/// Draws the islands near the camera into a TileMapLayer, a chunk at a time.
/// The world is endless, so chunks stream in around the camera and are
/// dropped again once far away. Open sky is left empty so the clouds show.
/// </summary>
public partial class IslandRenderer : Node2D
{
    // Column in art/tiles.png for each kind of tile.
    const int AtlasGrass = 0, AtlasGrassDark = 1, AtlasFlowers = 2, AtlasDirt = 3, AtlasStone = 4;
    const int AtlasCliff = 5, AtlasCliffLower = 6;

    int _loadRadius = 1;           // chunks around the camera's chunk to keep drawn
    const int UnloadRadius = 3;
    const int ChunksPerFrame = 2;  // spread generation over frames to avoid hitches

    readonly IslandWorld _world;
    readonly HashSet<Vector2I> _loaded = new();
    TileMapLayer _layer = null!;
    int _source;

    public IslandRenderer(IslandWorld world) => _world = world;

    public override void _Ready()
    {
        var tileSet = new TileSet { TileSize = new Vector2I(IslandWorld.TileSize, IslandWorld.TileSize) };
        var atlas = new TileSetAtlasSource
        {
            Texture = GD.Load<Texture2D>("res://art/tiles.png"),
            TextureRegionSize = new Vector2I(IslandWorld.TileSize, IslandWorld.TileSize),
        };
        for (int i = 0; i <= AtlasCliffLower; i++)
            atlas.CreateTile(new Vector2I(i, 0));
        _source = tileSet.AddSource(atlas);

        _layer = new TileMapLayer { TileSet = tileSet, Name = "Ground" };
        AddChild(_layer);
    }

    public void SetLoadRadius(int chunks) => _loadRadius = Math.Clamp(chunks, 1, UnloadRadius - 1);

    /// <summary>Call every frame with the camera's position in world pixels.</summary>
    public void UpdateAround(Vector2 focus)
    {
        var center = new Vector2I(
            IslandWorld.FloorDiv((int)Mathf.Floor(focus.X / IslandWorld.TileSize), IslandWorld.ChunkSize),
            IslandWorld.FloorDiv((int)Mathf.Floor(focus.Y / IslandWorld.TileSize), IslandWorld.ChunkSize));

        int budget = ChunksPerFrame;
        // Nearest chunks first.
        for (int r = 0; r <= _loadRadius && budget > 0; r++)
            for (int cy = -r; cy <= r && budget > 0; cy++)
                for (int cx = -r; cx <= r && budget > 0; cx++)
                {
                    if (Mathf.Max(Mathf.Abs(cx), Mathf.Abs(cy)) != r) continue;
                    var chunk = center + new Vector2I(cx, cy);
                    if (_loaded.Add(chunk)) { DrawChunk(chunk); budget--; }
                }

        List<Vector2I>? stale = null;
        foreach (var chunk in _loaded)
        {
            var d = chunk - center;
            if (Mathf.Max(Mathf.Abs(d.X), Mathf.Abs(d.Y)) > UnloadRadius)
                (stale ??= new()).Add(chunk);
        }
        if (stale != null)
            foreach (var chunk in stale) { EraseChunk(chunk); _loaded.Remove(chunk); }
    }

    void DrawChunk(Vector2I chunk)
    {
        int x0 = chunk.X * IslandWorld.ChunkSize, y0 = chunk.Y * IslandWorld.ChunkSize;
        for (int y = y0; y < y0 + IslandWorld.ChunkSize; y++)
            for (int x = x0; x < x0 + IslandWorld.ChunkSize; x++)
            {
                int atlasX = AtlasFor(x, y);
                if (atlasX >= 0)
                    _layer.SetCell(new Vector2I(x, y), _source, new Vector2I(atlasX, 0));
            }
    }

    void EraseChunk(Vector2I chunk)
    {
        int x0 = chunk.X * IslandWorld.ChunkSize, y0 = chunk.Y * IslandWorld.ChunkSize;
        for (int y = y0; y < y0 + IslandWorld.ChunkSize; y++)
            for (int x = x0; x < x0 + IslandWorld.ChunkSize; x++)
                _layer.EraseCell(new Vector2I(x, y));
    }

    int AtlasFor(int x, int y)
    {
        switch (_world.GetTile(x, y))
        {
            case TileKind.Grass: return AtlasGrass;
            case TileKind.GrassDark: return AtlasGrassDark;
            case TileKind.Flowers: return AtlasFlowers;
            case TileKind.Dirt: return AtlasDirt;
            case TileKind.Stone: return AtlasStone;
        }
        // Open sky. Just south of an island edge we see its earthy underside
        // (the 3/4 view shows south-facing cliffs), otherwise nothing.
        if (_world.IsGround(x, y - 1)) return AtlasCliff;
        if (_world.IsGround(x, y - 2)) return AtlasCliffLower;
        return -1;
    }
}
