using System;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// The camera projection, and nothing else. Driftlanders.Core works on a flat
/// ground plane in world pixels with a hex grid on it (see Hex). On screen we
/// look at that plane from the south at an angle, so it is squashed
/// vertically: a flat-top hex becomes 32 pixels wide (corner to corner) and
/// 16 tall, columns are 24 pixels apart and each is half a hex (8 pixels)
/// lower than the one to its left.
///
/// Things are drawn back to front by "half row": h = 2r + q, which is a
/// hex centre's screen y divided by 8.
///
/// Screen coordinates here are unzoomed pixels in the 640x360 view.
/// (The class keeps its old name; the view is now a 3/4 hex view.)
/// </summary>
public static class Iso
{
    public const int HexW = 32;       // hex width on screen (corner to corner)
    public const int HexH = 16;       // hex height on screen (flat side to flat side)
    public const int ColW = 24;       // screen distance between columns
    public const int HalfRow = HexH / 2;
    const float SX = ColW / Hex.ColStep;    // ~1.386
    const float SY = HexH / Hex.Width;      // 0.8

    /// <summary>World pixels (core coordinates) to screen pixels.</summary>
    public static Vector2 ToScreen(float wx, float wy) => new(wx * SX, wy * SY);

    /// <summary>Screen pixels back to world pixels (on the ground plane).</summary>
    public static Vector2 ToWorld(float sx, float sy) => new(sx / SX, sy / SY);

    /// <summary>Screen position of a hex's centre. Whole pixels.</summary>
    public static Vector2 HexCenter(int q, int r) => new(ColW * q, HexH * r + HalfRow * q);

    /// <summary>The half row a hex is drawn in: further back first.</summary>
    public static int HalfRowOf(int q, int r) => 2 * r + q;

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

    /// <summary>
    /// The unit direction from a hex to its neighbour on the side two held keys point (only the signs of x and y count),
    /// so walking on a diagonal follows the hex axis (Miller, 0.3).
    /// </summary>
    public static Vector2 HexDiagonal(float x, float y)
    {
        var (cx, cy) = Hex.Center(Math.Sign(x), y < 0 ? (x > 0 ? -1 : 0) : (x > 0 ? 0 : 1));
        return Vector2.Normalize(new Vector2(cx, cy));
    }

    /// <summary>Draw order for things standing on the ground: further back (smaller y) first. In half rows.</summary>
    public static float Depth(float wx, float wy) => wy * SY / HalfRow;
}
