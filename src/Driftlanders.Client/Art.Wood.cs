using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>The pictures of every building piece made of one wood (0.4.4): oak's own, or oak's in maple or pine.</summary>
public sealed class WoodArt
{
    public Texture2D Platform = null!, PlatformTop = null!, PlatformEdge = null!;
    public Texture2D WallSouthEast = null!, WallNorthEast = null!, WallNorth = null!, WallEast = null!;
    public Texture2D FenceSouthEast = null!, FenceNorthEast = null!, FenceNorth = null!, FenceEast = null!;
    public Texture2D FenceSouthEastBare = null!, FenceNorthEastBare = null!, FenceEastBare = null!;
    public Texture2D GateFace = null!, DoorFace = null!;
    public Texture2D[] Stairs = new Texture2D[8], FloorPieces = new Texture2D[12];
    public Texture2D[,] StairRails = new Texture2D[8, 2];
    public Texture2D[,,] WallStairSteps = new Texture2D[3, 4, 4];
}

/// <summary>
/// Maple and Pine building pieces (Miller, 0.4.4): "maple and pine counterparts for any oak building blocks", the floors
/// with "different patterns from the oak and each other. Pine can be longer, wider cuts, maple can be parquet".
/// Everything but the floors is the oak picture in the wood's colours.
/// </summary>
public sealed partial class Art
{
    /// <summary>Building pieces by <see cref="Wood"/>: oak, maple, pine.</summary>
    public readonly WoodArt[] Woods = new WoodArt[3];

    public WoodArt Of(Wood wood) => Woods[(int)wood];

    /// <summary>The twelve floor pieces (six kites, six triangles) of a make.</summary>
    public Texture2D[] FloorPiecesOf(BuildMaterial made) =>
        OathOf(made) is { } oath ? oath.FloorPieces
        : made == BuildMaterial.Stone ? StoneFloorPieces
        : made == BuildMaterial.Marble ? MarbleFloorPieces
        : made == BuildMaterial.Basalt ? Basalt.FloorPieces
        : made == BuildMaterial.Cosmium ? CosmiumFloorPieces
        : Of(made.Wood).FloorPieces;

    void BuildWoodArt(GraphicsDevice gd)
    {
        var oak = Woods[0] = new WoodArt
        {
            Platform = Platform, PlatformTop = PlatformTop, PlatformEdge = PlatformEdge,
            WallSouthEast = WallSouthEast, WallNorthEast = WallNorthEast, WallNorth = WallNorth, WallEast = WallEast,
            FenceSouthEast = FenceSouthEast, FenceNorthEast = FenceNorthEast, FenceNorth = FenceNorth, FenceEast = FenceEast,
            FenceSouthEastBare = FenceSouthEastBare, FenceNorthEastBare = FenceNorthEastBare, FenceEastBare = FenceEastBare,
            GateFace = GateFace, DoorFace = DoorFace,
            Stairs = Stairs, FloorPieces = FloorPieces, StairRails = StairRails, WallStairSteps = WallStairSteps,
        };
        var woods = new (Wood Wood, string Name, Func<Color, Color> Of, Func<int, int, Color> Floor)[]
        {
            (Wood.Maple, "maple", MapleOf, MapleFloorPixel), (Wood.Pine, "pine", PineOf, PineFloorPixel),
        };
        foreach (var (wood, name, of, floor) in woods)
        {
            Texture2D Re(Texture2D t) => Recolor(gd, t, of);
            var w = Woods[(int)wood] = new WoodArt
            {
                Platform = Re(oak.Platform), PlatformTop = Re(oak.PlatformTop), PlatformEdge = Re(oak.PlatformEdge),
                WallSouthEast = Re(oak.WallSouthEast), WallNorthEast = Re(oak.WallNorthEast), WallNorth = Re(oak.WallNorth), WallEast = Re(oak.WallEast),
                FenceSouthEast = Re(oak.FenceSouthEast), FenceNorthEast = Re(oak.FenceNorthEast), FenceNorth = Re(oak.FenceNorth), FenceEast = Re(oak.FenceEast),
                FenceSouthEastBare = Re(oak.FenceSouthEastBare), FenceNorthEastBare = Re(oak.FenceNorthEastBare), FenceEastBare = Re(oak.FenceEastBare),
                GateFace = Re(oak.GateFace), DoorFace = Re(oak.DoorFace),
            };
            for (int d = 0; d < 8; d++)
            {
                w.Stairs[d] = Re(oak.Stairs[d]);
                for (int side = 0; side < 2; side++) w.StairRails[d, side] = Re(oak.StairRails[d, side]);
            }
            for (int d = 0; d < 3; d++)
                for (int f = 0; f < 4; f++)
                    for (int k = 0; k < 4; k++) w.WallStairSteps[d, f, k] = Re(oak.WallStairSteps[d, f, k]);
            w.FloorPieces = MakeFloorPieces(gd, floor);

            // Icons: oak's in the wood's colours; the floors show their own pattern.
            var items = wood == Wood.Maple
                ? new[] { ItemId.MaplePlanks, ItemId.MapleWall, ItemId.MaplePlatform, ItemId.MapleDoor, ItemId.MapleFence, ItemId.MapleFenceGate, ItemId.MapleStairs, ItemId.MapleWallStairs, ItemId.MapleRailStairs }
                : new[] { ItemId.PinePlanks, ItemId.PineWall, ItemId.PinePlatform, ItemId.PineDoor, ItemId.PineFence, ItemId.PineFenceGate, ItemId.PineStairs, ItemId.PineWallStairs, ItemId.PineRailStairs };
            var oaks = new[] { ItemId.OakPlanks, ItemId.OakWall, ItemId.OakPlatform, ItemId.OakDoor, ItemId.OakFence, ItemId.OakFenceGate, ItemId.OakStairs, ItemId.OakWallStairs, ItemId.OakRailStairs };
            string[] files = { "planks", "wall", "platform", "door", "fence", "fence_gate", "stairs", "wall_stairs", "rail_stairs" };
            for (int i = 0; i < items.Length; i++) Icons[items[i]] = TryLoad($"icon_{name}_{files[i]}.png") ?? Re(Icons[oaks[i]]);
            var under = of(new Color(96, 68, 42));
            Icons[wood == Wood.Maple ? ItemId.MapleFloor : ItemId.PineFloor] = TryLoad($"icon_{name}_floor.png") ?? MakeFloorIcon(gd, triangle: false, floor, under);
            Icons[wood == Wood.Maple ? ItemId.MapleFloorA : ItemId.PineFloorA] = TryLoad($"icon_{name}_floor_a.png") ?? MakeFloorIcon(gd, triangle: true, floor, under);
        }
    }

    /// <summary>The twelve pieces of a tile's floor (six kites, then six triangles), cut from a pattern.</summary>
    static Texture2D[] MakeFloorPieces(GraphicsDevice gd, Func<int, int, Color> pattern)
    {
        var pieces = new Texture2D[12];
        for (int i = 0; i < 12; i++)
        {
            int k = i % 6;
            var shape = i < 6 ? FloorShape.Kite : FloorShape.Triangle;
            var ac = WorldEdits.PieceRay(k, 0, ScreenNeighbour, shape);
            var bc = WorldEdits.PieceRay(k, 1, ScreenNeighbour, shape);
            var a = new Vector2(ac.X, ac.Y);
            var b = new Vector2(bc.X, bc.Y);
            float det = a.X * b.Y - a.Y * b.X;
            pieces[i] = Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
            {
                if (!InHex(x, y)) return Color.Transparent;
                float px = x + 0.5f - Iso.HexW / 2f, py = y + 0.5f - Iso.HexH / 2f;
                float s = (px * b.Y - py * b.X) / det, t = (a.X * py - a.Y * px) / det;
                if (s < 0 || t < 0) return Color.Transparent;
                return pattern(x, y);
            });
        }
        return pieces;
    }

    /// <summary>A floor item's icon: one piece of a tile in its pattern (a kite for Floor B, a triangle for Floor A), a dark edge under it.</summary>
    static Texture2D MakeFloorIcon(GraphicsDevice gd, bool triangle, Func<int, int, Color> pattern, Color under) => Make(gd, 16, 16, (x, y) =>
    {
        bool In(int px, int py)
        {
            if (triangle)
            {
                float tx = px + 0.5f - 8f, ty = py + 0.5f;
                return ty >= 3f && ty <= 12f && MathF.Abs(tx) <= (ty - 3f) * 0.8f + 0.5f;
            }
            float fx = px + 0.5f, fy = py + 0.5f - 7f;
            return px >= 0 && fx <= 16f - MathF.Abs(fy) && MathF.Abs(fy) <= fx / 3f + 0.5f;
        }
        if (In(x, y)) return !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1) ? Ink : pattern(x + 3, y + 1);
        return In(x, y - 1) || In(x, y - 2) ? under : Color.Transparent;
    });

    /// <summary>
    /// Maple Floor: parquet. Blocks twelve pixels wide and six deep (square on the ground, seen at this slant), each of
    /// short strips, laid turn and turn about: across in one block, away from you in the next.
    /// </summary>
    static Color MapleFloorPixel(int x, int y)
    {
        var light = new Color(188, 112, 66); var mid = new Color(166, 94, 54); var dark = new Color(140, 74, 44); var gap = new Color(104, 52, 34);
        int bx = x / 12, by = y / 6, u = x % 12, v = y % 6;
        if (((bx + by) & 1) == 0)
        {
            // Strips running across: three to a block.
            if (u == 11) return gap;
            return v % 2 == 1 ? (v == 5 ? dark : mid) : light;
        }
        // Strips running away from you: three to a block.
        if (v == 5) return gap;
        if (u % 4 == 3) return u == 11 ? gap : dark;
        return u / 4 == 1 ? light : mid;
    }

    /// <summary>Pine Floor: long, wide boards. Twice as deep as oak's and twice as long, pale, with a knot here and there.</summary>
    static Color PineFloorPixel(int x, int y)
    {
        int row = y >> 3, v = y & 7;
        if (v == 7) return new Color(168, 150, 120);                                      // the gap between two boards
        if ((x + row * 23) % 44 == 0) return new Color(180, 162, 130);                    // where two boards butt end to end
        if ((x + row * 23) % 44 == 17 && v is 2 or 3 && ((x + row * 23) / 44 & 1) == 0) return new Color(170, 138, 100);   // a knot
        var c = v is 0 or 4 ? new Color(236, 222, 190) : new Color(222, 206, 172);
        return (x * 5 + y * 3) % 13 == 0 ? Shade(c, 0.95f) : c;                           // a little grain
    }
}
