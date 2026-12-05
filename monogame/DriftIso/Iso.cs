using System;
using Drift.Core.World;
using Microsoft.Xna.Framework;

namespace Drift.Iso;

/// <summary>
/// The isometric projection, and nothing else. Drift.Core works on a flat
/// square grid in "world pixels" (16 per tile); this turns that grid into
/// 2:1 diamonds on screen and back.
///
///   tile (1,0) is down-right of tile (0,0) on screen
///   tile (0,1) is down-left
///
/// Screen coordinates here are unzoomed pixels in the 640x360 view.
/// </summary>
public static class Iso
{
    public const int TileW = 32;          // diamond width in screen pixels
    public const int TileH = 16;          // diamond height
    const float HalfW = TileW / 2f, HalfH = TileH / 2f;
    const float WorldTile = IslandWorld.TileSize;

    /// <summary>World pixels (core coordinates) to screen pixels.</summary>
    public static Vector2 ToScreen(float wx, float wy)
    {
        float tx = wx / WorldTile, ty = wy / WorldTile;
        return new Vector2((tx - ty) * HalfW, (tx + ty) * HalfH);
    }

    /// <summary>Screen pixels back to world pixels (on the ground plane).</summary>
    public static Vector2 ToWorld(float sx, float sy)
    {
        float a = sx / HalfW, b = sy / HalfH;     // a = tx - ty, b = tx + ty
        return new Vector2((a + b) / 2f * WorldTile, (b - a) / 2f * WorldTile);
    }

    /// <summary>Screen position of a tile's top corner.</summary>
    public static Vector2 TileTop(int tx, int ty) => new((tx - ty) * HalfW, (tx + ty) * HalfH);

    /// <summary>
    /// Turns a stick or WASD direction, as the player sees it on screen, into
    /// a world-space direction for PlayerSim. Pressing "up" walks straight up
    /// the screen, not along a diagonal tile axis. The result keeps the input's
    /// length, so a half-tilted stick still walks at half speed.
    /// </summary>
    public static Vector2 ScreenDirToWorld(Vector2 screenDir)
    {
        float len = screenDir.Length();
        if (len < 0.0001f) return Vector2.Zero;
        // Undo the 2:1 squash so screen up/down covers the same ground as left/right.
        var w = ToWorld(screenDir.X, screenDir.Y * 0.5f);
        w.Normalize();
        return w * MathF.Min(len, 1f);
    }

    /// <summary>
    /// Draw order for things that stand on the ground: further back (smaller
    /// tx + ty) first. Measured in tiles.
    /// </summary>
    public static float Depth(float wx, float wy) => (wx + wy) / WorldTile;
}
