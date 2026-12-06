using System;
using Drift.Core.World;
using Microsoft.Xna.Framework;

namespace Drift.Iso;

/// <summary>
/// The camera projection, and nothing else. Drift.Core works on a flat
/// ground plane in world pixels with a hex grid on it (see Hex). On screen we
/// look at that plane from the south at an angle, so it is squashed
/// vertically: a pointy-top hex becomes 32 pixels wide and 20 tall, and rows
/// are 15 pixels apart.
///
/// Screen coordinates here are unzoomed pixels in the 640x360 view.
/// (The class keeps its old name; the view is now a 3/4 hex view.)
/// </summary>
public static class Iso
{
    public const int HexW = 32;       // hex width on screen (flat side to flat side)
    public const int HexH = 20;       // hex height on screen (point to point)
    public const int RowH = 15;       // screen distance between rows
    const float SX = HexW / Hex.Width;      // 1.6
    const float SY = RowH / Hex.RowStep;    // ~0.866

    /// <summary>World pixels (core coordinates) to screen pixels.</summary>
    public static Vector2 ToScreen(float wx, float wy) => new(wx * SX, wy * SY);

    /// <summary>Screen pixels back to world pixels (on the ground plane).</summary>
    public static Vector2 ToWorld(float sx, float sy) => new(sx / SX, sy / SY);

    /// <summary>Screen position of a hex's centre. Whole pixels.</summary>
    public static Vector2 HexCenter(int q, int r) => new(HexW * q + HexW / 2 * r, RowH * r);

    /// <summary>
    /// Turns a stick or WASD direction, as the player sees it on screen, into
    /// a world-space direction for PlayerSim. The view isn't rotated, so up is
    /// up; the length is kept so a half-tilted stick walks at half speed.
    /// </summary>
    public static Vector2 ScreenDirToWorld(Vector2 screenDir)
    {
        float len = screenDir.Length();
        if (len < 0.0001f) return Vector2.Zero;
        return screenDir / len * MathF.Min(len, 1f);
    }

    /// <summary>Draw order for things standing on the ground: further back (smaller y) first. In rows.</summary>
    public static float Depth(float wx, float wy) => wy / Hex.RowStep;
}
