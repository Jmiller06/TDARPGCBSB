using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>0.2.3 art: tall grass and Fiber, the Oak Fence and the Wooden Post. All placeholders drawn in code.</summary>
public sealed partial class Art
{
    /// <summary>Tufts of tall grass (two looks) and their shapes for outlines and picking.</summary>
    public Texture2D[] GrassSprites = null!, GrassMasks = null!;
    /// <summary>A fence section seen at a slant (falling to the south-east, rising to the north-east) and end on: same sizes as the wall pictures.</summary>
    public Texture2D FenceSouthEast = null!, FenceNorthEast = null!, FenceNorth = null!;
    /// <summary>The sloped fence pictures without their end sticks, rails running to either end.</summary>
    public Texture2D FenceSouthEastBare = null!, FenceNorthEastBare = null!;
    /// <summary>One level of an Wooden Post: its three front sides and its top, laid out like a log's so it draws the same way.</summary>
    public Texture2D PostWalls = null!, PostTop = null!;
    /// <summary>Half of an Oak Fence Gate, hinge edge at the left: GateTexW along it, one level tall plus its top edge.</summary>
    /// <summary>A Wood Window Frame, laid out like a wall's three pictures.</summary>
    public Texture2D WindowSouthEast = null!, WindowNorthEast = null!, WindowNorth = null!;
    /// <summary>
    /// A wall section running due east (0.3, the fourth axis), square on to the camera: <see cref="EastRun"/> across,
    /// flat, its face's bottom row a pixel under the line between the two centres. One for each wall kind.
    /// </summary>
    public Texture2D WallEast = null!, FenceEast = null!, FenceEastBare = null!, WindowEast = null!, StoneWallEast = null!;
    /// <summary>How far an east or west half section runs on screen: one column.</summary>
    public const int EastRun = Iso.ColW;   // half what it was in 0.3.0: centre to the middle of the edge beyond (Miller, 0.3.1)
    /// <summary>
    /// Oak Stairs climbing toward each of the six neighbours: a tile wide and a level tall, its top-left a
    /// level above the top-left of the tile top it stands on.
    /// </summary>
    public Texture2D[] Stairs = new Texture2D[8];
    /// <summary>
    /// The rails of railed stairs (0.3): [climb direction, side], side 0 on the left going up, 1 on the right. Each is
    /// laid out like <see cref="Stairs"/> but <see cref="RailLift"/> taller, so its top-left is that much higher.
    /// </summary>
    public Texture2D[,] StairRails = new Texture2D[8, 2];
    public const int RailLift = LevelPx;
    /// <summary>
    /// Oak Wall Stairs: for a section direction (0 to 2) and WallStair.Flags (0 to 3), the four steps along it,
    /// nearest the home hex first. Each picture's point <see cref="WallStairOrigin"/> goes on the home hex's centre.
    /// </summary>
    public Texture2D[,,] WallStairSteps = new Texture2D[3, 4, 4];
    public static readonly Point WallStairOrigin = new(48, 40);
    public Texture2D GateFace = null!;
    /// <summary>
    /// Oak Floor boards on a hex top, one picture for each of the six pieces a floor can cover of a tile
    /// (piece k lies between the lines from the centre to neighbours k and k + 1). Each is a whole top in size.
    /// </summary>
    /// <summary>
    /// The six pieces of a tile's floor, as kites (0 to 5, Floor B) and then as triangles (6 to 11, Floor A, 0.4.2):
    /// piece k of a shape is at k + <see cref="FloorPieceBase"/>.
    /// </summary>
    public Texture2D[] FloorPieces = new Texture2D[12];

    /// <summary>Where a shape's six pieces start in the floor piece pictures.</summary>
    public static int FloorPieceBase(FloorShape shape) => shape == FloorShape.Triangle ? 6 : 0;
    public const int GateTexW = 12;

    /// <summary>The post's width on screen (a log is LogW).</summary>
    public const int PostW = 8;

    static readonly Color GrassLight = new(150, 206, 92), GrassMid = new(104, 168, 64), GrassDark = new(66, 118, 44);

    void BuildFenceArt(GraphicsDevice gd)
    {
        var grass = new Dictionary<char, Color> { ['o'] = new Color(40, 70, 30), ['L'] = GrassLight, ['M'] = GrassMid, ['D'] = GrassDark };
        GrassSprites = new[] { TryLoad("tall_grass.png") ?? FromRows(gd, GrassRowsA, grass), TryLoad("tall_grass_2.png") ?? FromRows(gd, GrassRowsB, grass) };
        GrassMasks = new[] { MaskOf(gd, GrassSprites[0]), MaskOf(gd, GrassSprites[1]) };
        Icons[ItemId.Fiber] = TryLoad("icon_fiber.png") ?? FromRows(gd, FiberRows,
            new() { ['o'] = Ink, ['L'] = new Color(214, 206, 140), ['M'] = new Color(176, 164, 98), ['D'] = new Color(132, 120, 70) });
        FenceSouthEast = MakeSlopedFence(gd, rising: false);
        FenceNorthEast = MakeSlopedFence(gd, rising: true);
        FenceSouthEastBare = MakeSlopedFence(gd, rising: false, ends: false);
        FenceNorthEastBare = MakeSlopedFence(gd, rising: true, ends: false);
        FenceNorth = Make(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
        {
            // End on: the rails make short bars, with a post down the middle where a quarter starts.
            if (y < WallNorthStep) return x == WallNorthW / 2 ? new Color(196, 158, 104) : Color.Transparent;
            int f = y - WallNorthStep - WallCap;
            if (y - WallNorthStep < WallCap) return x == WallNorthW / 2 ? new Color(232, 196, 138) : Color.Transparent;
            if (FenceRail(f)) return Shade(new Color(196, 152, 96), x == 0 || x == WallNorthW - 1 ? 0.8f : 1f);
            return x == WallNorthW / 2 ? Shade(new Color(170, 126, 78), 0.9f) : Color.Transparent;
        });
        Icons[ItemId.OakFence] = TryLoad("icon_oak_fence.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            bool post = (x is >= 1 and <= 3 or >= 12 and <= 14) && y >= 2 && y <= 14;
            bool rail = (y is >= 5 and <= 6 or >= 10 and <= 11) && x >= 1 && x <= 14;
            if (!post && !rail) return Color.Transparent;
            if (post && (x == 1 || x == 3 || x == 12 || x == 14 || y == 2 || y == 14)) return Ink;
            if (rail && !post && (y == 5 || y == 11)) return Shade(new Color(196, 152, 96), y == 5 ? 1.1f : 0.8f);
            return post ? new Color(176, 130, 80) : new Color(196, 152, 96);
        });
        PostWalls = Make(gd, LogW, LogW / 4 + LevelPx, (x, y) =>
        {
            int px = x - (LogW - PostW) / 2;
            if (px < 0 || px >= PostW) return Color.Transparent;
            int ry = y - WallTop(px, PostW), face = WallFace(px, PostW);
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            // Sticks bound with fiber: three upright sticks, a band of fiber round them a third of the way up.
            var c = (px % 3 == 1) ? new Color(150, 104, 62) : new Color(122, 84, 50);
            if (ry is 3 or 4 || ry is 8) c = new Color(200, 186, 120);
            if (ry >= LevelPx - 1) c = new Color(80, 56, 34);
            return Shade(c, FaceLight[face]);
        });
        PostTop = Make(gd, LogW, LogH, (x, y) =>
        {
            int px = x - (LogW - PostW) / 2, py = y - (LogH - PostW / 2) / 2;
            if (px < 0 || px >= PostW || py < 0 || py >= PostW / 2 || !InFlatHex(px, py, PostW)) return Color.Transparent;
            return (px + py) % 3 == 0 ? new Color(150, 104, 62) : new Color(206, 164, 104);
        });
        for (int i = 0; i < 12; i++)
        {
            // Piece k is the wedge between two rays from the middle: kites toward two neighbours' centres (Floor B),
            // triangles toward the two corners of the edge toward neighbour k (Floor A, 0.4.2).
            int k = i % 6;
            var shape = i < 6 ? FloorShape.Kite : FloorShape.Triangle;
            var ac = WorldEdits.PieceRay(k, 0, ScreenNeighbour, shape);
            var bc = WorldEdits.PieceRay(k, 1, ScreenNeighbour, shape);
            var a = new Vector2(ac.X, ac.Y);
            var b = new Vector2(bc.X, bc.Y);
            float det = a.X * b.Y - a.Y * b.X;
            FloorPieces[i] = Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
            {
                if (!InHex(x, y)) return Color.Transparent;
                float px = x + 0.5f - Iso.HexW / 2f, py = y + 0.5f - Iso.HexH / 2f;
                float s = (px * b.Y - py * b.X) / det, t = (a.X * py - a.Y * px) / det;
                if (s < 0 || t < 0) return Color.Transparent;
                return FloorPixel(x, y);
            });
        }
        Icons[ItemId.OakFloor] = TryLoad("icon_oak_floor.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            // Floor B: one piece of a tile, the kite at its right-hand corner, as it lies on the ground: from the tile's
            // middle (left) out to the middles of two edges and the corner between them (right). A dark edge under it.
            bool In(int px, int py)
            {
                float fx = px + 0.5f, fy = py + 0.5f - 7f;
                return px >= 0 && fx <= 16f - MathF.Abs(fy) && MathF.Abs(fy) <= fx / 3f + 0.5f;
            }
            if (In(x, y)) return !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1) ? Ink : FloorPixel(x + 3, y + 1);
            return In(x, y - 1) || In(x, y - 2) ? new Color(96, 68, 42) : Color.Transparent;
        });
        Icons[ItemId.OakFloorA] = TryLoad("icon_oak_floor_a.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            // Floor A (0.4.2): one piece of a tile, a triangle, as it lies on the ground: the point at the tile's middle
            // (top), its outer side a whole edge of the tile (bottom). A dark edge under it.
            bool In(int px, int py)
            {
                float fx = px + 0.5f - 8f, fy = py + 0.5f;
                return fy >= 3f && fy <= 12f && MathF.Abs(fx) <= (fy - 3f) * 0.8f + 0.5f;
            }
            if (In(x, y)) return !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1) ? Ink : FloorPixel(x + 3, y + 1);
            return In(x, y - 1) || In(x, y - 2) ? new Color(96, 68, 42) : Color.Transparent;
        });
        // Square on to the camera, facing south: lit a little less than the south-east runs (light comes from the south-west).
        const float EastLight = 0.80f;
        WallEast = Make(gd, EastRun, WallTexH, (x, y) => WallPixel(x * 32 / WallRun, y, EastLight));   // planks the same size as on the other runs
        FenceEast = Make(gd, EastRun, WallTexH, (x, y) => FencePixel(x * 32 / EastRun, y, EastLight));
        FenceEastBare = Make(gd, EastRun, WallTexH, (x, y) => FencePixel(x * 32 / EastRun, y, EastLight, ends: false));
        WindowEast = Make(gd, EastRun, WallTexH, (x, y) => WindowPixel(x * 32 / EastRun, y, EastLight));
        StoneWallEast = Make(gd, EastRun, WallTexH, (x, y) => StoneWallPixel(x * 32 / WallRun, y, EastLight));
        WindowSouthEast = Make(gd, WallRun, WallRise + WallTexH, (x, y) => WindowPixel(x * 32 / WallRun, y - (int)MathF.Round(WallRise * ((x + 0.5f) / WallRun) - 0.5f), 0.90f));
        WindowNorthEast = Make(gd, WallRun, WallRise + WallTexH, (x, y) => WindowPixel(x * 32 / WallRun, y - (int)MathF.Round(WallRise * (1f - (x + 0.5f) / WallRun) - 0.5f), 0.64f));
        WindowNorth = Make(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
        {
            // End on: the top stick running away, then the frame's end stick with the ends of the three cross sticks on it.
            if (y < WallNorthStep) return x == WallNorthW / 2 || x == WallNorthW / 2 - 1 ? new Color(172, 124, 76) : Color.Transparent;
            int v = y - WallNorthStep;
            bool stick = x == WallNorthW / 2 || x == WallNorthW / 2 - 1;
            if (v < WallCap) return stick ? new Color(186, 140, 88) : Color.Transparent;
            int f = v - WallCap;
            if (WindowBar(f)) return Shade(new Color(150, 104, 62), x == 0 || x == WallNorthW - 1 ? 0.8f : 1f);
            return stick ? Shade(new Color(122, 84, 50), 0.9f) : Color.Transparent;
        });
        Icons[ItemId.WoodWindowFrame] = TryLoad("icon_wood_window_frame.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            if (x < 2 || x > 13 || y < 2 || y > 13) return Color.Transparent;
            bool frame = x <= 3 || x >= 12 || y <= 3 || y >= 12, cross = x is 7 or 8 || y is 7 or 8;
            if (!frame && !cross) return Color.Transparent;
            if (x == 2 || x == 13 || y == 2 || y == 13) return Ink;
            // Fiber lashings where the sticks cross.
            if ((x is 7 or 8) && (y is 7 or 8) || (x is 3 or 12) && (y is 3 or 12)) return new Color(200, 186, 120);
            return cross && !frame ? new Color(112, 78, 46) : (x + y) % 2 == 0 ? new Color(150, 104, 62) : new Color(122, 84, 50);
        });
        for (int d = 0; d < 8; d++) Stairs[d] = MakeStairs(gd, d);   // six ways toward the neighbours, then due east and west (0.3)
        for (int d = 0; d < 8; d++)
            for (int side = 0; side < 2; side++) StairRails[d, side] = MakeStairRail(gd, d, side);
        for (int d = 0; d < 3; d++)
            for (int f = 0; f < 4; f++)
                for (int k = 0; k < 4; k++) WallStairSteps[d, f, k] = MakeWallStairStep(gd, d, (f & 1) != 0, (f & 2) != 0, k);
        Icons[ItemId.OakWallStairs] = TryLoad("icon_oak_wall_stairs.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            // From the side: the wall on the left, three planks sticking out of it, a brace under their ends.
            if (x <= 2) return y is >= 1 and <= 14 ? (x == 0 || y == 1 || y == 14 ? Ink : (y % 4 == 2 ? new Color(150, 112, 70) : new Color(226, 188, 128))) : Color.Transparent;
            for (int k = 0; k < 3; k++)
            {
                int ty = 11 - k * 4, x0 = 3 + k * 4;
                if (x >= x0 && x <= x0 + 4 && y == ty) return new Color(244, 214, 160);
                if (x >= x0 && x <= x0 + 4 && y == ty + 1) return new Color(150, 108, 64);
            }
            int by = 15 - x;   // the brace, rising to the right under the plank ends
            if (x >= 3 && x <= 14 && (y == by + 1 || y == by + 2) && y <= 14) return y == by + 1 ? new Color(176, 130, 80) : new Color(112, 78, 46);
            return Color.Transparent;
        });
        Icons[ItemId.OakStairs] = TryLoad("icon_oak_stairs.png") ?? Make(gd, 16, 16, StairIconPixel);
        Icons[ItemId.OakRailStairs] = TryLoad("icon_oak_rail_stairs.png") ?? Make(gd, 16, 16, (x, y) => RailIconPixel(x, y) ?? StairIconPixel(x, y));
        GateFace = TryLoad("gate_oak.png") ?? Make(gd, GateTexW, WallTexH, (u, v) =>
        {
            bool stile = u <= 1 || u >= GateTexW - 2;
            if (v < WallCap) return stile ? (v == 0 ? new Color(244, 214, 160) : new Color(226, 190, 132)) : Color.Transparent;
            int f = v - WallCap;
            if (f >= LevelPx - 1) return stile ? new Color(96, 66, 40) : Color.Transparent;
            if (stile) return u is 1 or GateTexW - 1 ? new Color(132, 92, 54) : new Color(168, 120, 72);
            if (f is 0 or 1 or 8 or 9) return f is 0 or 8 ? new Color(196, 148, 92) : new Color(150, 104, 62);   // rails
            // A brace from the foot of the hinge stile up to the top of the free one.
            int bu = 2 + (int)MathF.Round((8 - f) / 6f * (GateTexW - 5));
            if (f > 1 && f < 8 && (u == bu || u == bu + 1)) return u == bu ? new Color(184, 138, 86) : new Color(140, 98, 58);
            return Color.Transparent;
        });
        Icons[ItemId.OakFenceGate] = TryLoad("icon_oak_fence_gate.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            bool post = (x is >= 0 and <= 1 or >= 14 and <= 15) && y >= 3 && y <= 14;
            bool stile = (x is 6 or 9) && y >= 5 && y <= 13;
            bool rail = (y is 5 or 6 or 11 or 12) && x >= 1 && x <= 14 && x != 7 && x != 8;
            bool brace = y > 6 && y < 11 && (x == 2 + (11 - y) || x == 13 - (11 - y));
            if (post) return x is 0 or 15 || y is 3 or 14 ? Ink : new Color(176, 130, 80);
            if (stile) return new Color(150, 104, 62);
            if (rail) return y is 5 or 11 ? new Color(196, 148, 92) : new Color(150, 104, 62);
            if (brace) return new Color(184, 138, 86);
            return Color.Transparent;
        });
        Icons[ItemId.OakPost] = TryLoad("icon_oak_post.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            if (x < 5 || x > 10 || y < 1 || y > 15) return Color.Transparent;
            if (x == 5 || x == 10 || y == 1 || y == 15) return Ink;
            if (y is 5 or 6 or 11) return new Color(200, 186, 120);
            return x % 2 == 0 ? new Color(150, 104, 62) : new Color(122, 84, 50);
        });
    }

    void DisposeFenceArt()
    {
        foreach (var t in GrassSprites) t.Dispose();
        foreach (var t in GrassMasks) t.Dispose();
        FenceSouthEast.Dispose(); FenceNorthEast.Dispose(); FenceNorth.Dispose(); FenceSouthEastBare.Dispose(); FenceNorthEastBare.Dispose(); WindowSouthEast.Dispose(); WindowNorthEast.Dispose(); WindowNorth.Dispose(); WallEast.Dispose(); FenceEast.Dispose(); FenceEastBare.Dispose(); WindowEast.Dispose(); StoneWallEast.Dispose(); PostWalls.Dispose(); PostTop.Dispose(); GateFace.Dispose();
        foreach (var t in WallStairSteps) t.Dispose();
        foreach (var t in FloorPieces) t.Dispose();
        foreach (var t in Stairs) t.Dispose();
        foreach (var t in StairRails) t.Dispose();
    }

    /// <summary>
    /// A flight of four plank steps filling a hex, climbing a level toward neighbour <paramref name="dir"/>. Worked
    /// out a pixel at a time: for each one, the highest part of the flight that shows there, its tread or its side.
    /// </summary>
    /// <summary>
    /// One step of Oak Wall Stairs (Miller, 0.2.3): a plank sticking out of the wall's side, and under its outer
    /// end the piece of the diagonal brace that runs from the foot of the flight to its head.
    /// </summary>
    static Texture2D MakeWallStairStep(GraphicsDevice gd, int dir, bool up, bool left, int k)
    {
        const int W = 96, H = 72, Steps = 4;
        var colors = new Color[W * H];
        var depth = new float[W * H];
        Array.Fill(depth, float.MinValue);
        var (bx, by) = Hex.Center(Hex.Neighbors[dir].Dq, Hex.Neighbors[dir].Dr);
        float len = MathF.Sqrt(bx * bx + by * by), ux = bx / len, uy = by / len;
        float nx = left ? uy : -uy, ny = left ? -ux : ux;
        int step = up ? k : Steps - 1 - k;
        int h = (step + 1) * LevelPx / Steps;
        void Put(float sx, float sy, Color c, float d)
        {
            int x = (int)MathF.Round(sx) + WallStairOrigin.X, y = (int)MathF.Round(sy) + WallStairOrigin.Y;
            if (x < 0 || y < 0 || x >= W || y >= H || d < depth[y * W + x]) return;
            depth[y * W + x] = d; colors[y * W + x] = c;
        }
        for (float t = k / (float)Steps; t < (k + 1) / (float)Steps; t += 0.004f)
        {
            float along = t * Steps - k;                      // 0 to 1 across this plank
            bool gap = along < 0.06f || along > 0.94f;        // a sliver of air between planks
            for (float d = 0.5f; d <= WallStair.Width; d += 0.2f)
            {
                var g = Iso.ToScreen(ux * t * len + nx * d, uy * t * len + ny * d);
                if (d >= WallStair.Width - 2.2f)
                {
                    // The brace: a plank on edge under the outer ends, climbing with the flight.
                    float hs = (up ? t : 1f - t) * LevelPx;
                    for (int hh = 0; hh < 4; hh++)
                        if (hs - hh >= 0) Put(g.X, g.Y - (hs - hh), hh == 0 ? new Color(196, 152, 96) : hh == 3 ? new Color(104, 72, 44) : new Color(150, 108, 64), g.Y - 0.05f);
                }
                if (gap) continue;
                bool lip = d > WallStair.Width - 1f || along < 0.16f || along > 0.84f;
                Put(g.X, g.Y - h, lip ? new Color(244, 214, 160) : ((int)(d * 2) % 5 == 0 ? new Color(204, 164, 104) : new Color(222, 184, 124)), g.Y);
                Put(g.X, g.Y - h + 1, new Color(160, 116, 70), g.Y - 0.01f);
                Put(g.X, g.Y - h + 2, new Color(118, 82, 50), g.Y - 0.02f);
            }
        }
        return Make(gd, W, H, (x, y) => colors[y * W + x]);
    }

    /// <summary>The Oak Stair Block icon: three steps seen from the side, climbing to the right.</summary>
    static Color StairIconPixel(int x, int y)
    {
        int step = x < 1 || x > 14 ? -1 : (x - 1) * 3 / 14;
        if (step < 0 || y > 14) return Color.Transparent;
        int top = 11 - step * 4;
        if (y < top) return Color.Transparent;
        bool edge = y == top || x == 1 || x == 14 || y == 14 || (step > 0 && (x - 1) * 3 / 14 != (x - 2) * 3 / 14 && y < top + 4);
        if (edge) return Ink;
        return y == top + 1 ? new Color(226, 188, 128) : (y - top) % 4 == 0 ? new Color(150, 108, 64) : new Color(190, 146, 92);
    }

    /// <summary>The rail over the steps of the railed stairs icon: a top rail rising with the steps on three posts. Null where there is none.</summary>
    static Color? RailIconPixel(int x, int y)
    {
        if (x < 1 || x > 14) return null;
        int rail = (int)MathF.Round(8f - (x - 1) * 8f / 13f);
        int step = 11 - (x - 1) * 3 / 14 * 4;
        if (y == rail) return new Color(214, 170, 110);
        if (y == rail + 1) return new Color(112, 78, 46);
        if ((x is 2 or 8 or 13) && y > rail + 1 && y < step) return x == 2 ? new Color(150, 104, 62) : new Color(122, 84, 50);
        return null;
    }

    /// <summary>
    /// One rail of railed stairs: a top rail and a lower one following the slope, on posts at the foot, the middle and the
    /// head, along one long side of the flight. Painted point by point with a depth test, nearest the viewer wins.
    /// </summary>
    static Texture2D MakeStairRail(GraphicsDevice gd, int dir, int side)
    {
        int W = Iso.HexW, H = Iso.HexH + LevelPx + RailLift;
        var colors = new Color[W * H];
        var depth = new float[W * H];
        Array.Fill(depth, float.MinValue);
        float ox = W / 2f, oy = RailLift + LevelPx + Iso.HexH / 2f;   // the tile's centre, at the foot of the flight's level
        var (nx, ny) = Hex.Center(Hex.Lines[dir].Dq, Hex.Lines[dir].Dr);
        float len = MathF.Sqrt(nx * nx + ny * ny), ux = nx / len, uy = ny / len;
        float sgn = side == 0 ? -1f : 1f;
        // Across to this side: (-uy, ux) is to the right of the climb.
        float ax = -uy * sgn * IslandWorld.StairHalfWidth, ay = ux * sgn * IslandWorld.StairHalfWidth;
        // Facing the light (south-west) is brighter; a rail that faces away is darker.
        float lit = (-uy * sgn) * -0.6f + (ux * sgn) * 0.8f > 0 ? 1f : 0.82f;
        void Put(float wx, float wy, float h, Color c)
        {
            var g = Iso.ToScreen(wx, wy);
            int x = (int)MathF.Floor(ox + g.X), y = (int)MathF.Floor(oy + g.Y - h);
            if (x < 0 || y < 0 || x >= W || y >= H) return;
            float d = wy;   // further south is nearer the viewer
            if (d < depth[y * W + x]) return;
            depth[y * W + x] = d;
            colors[y * W + x] = Shade(c, lit);
        }
        float railPx = IslandWorld.RailHeight * LevelPx;
        const float L = IslandWorld.StairHalfLength;
        for (float a = -L; a <= L; a += 0.2f)
        {
            float rise = (a + L) / (2 * L) * LevelPx;
            float wx = ux * a + ax, wy = uy * a + ay;
            Put(wx, wy, rise + railPx, new Color(222, 180, 118));          // the top rail: a lit edge
            Put(wx, wy, rise + railPx - 1, new Color(132, 92, 54));        // and its shaded side
            Put(wx, wy, rise + railPx / 2f, new Color(168, 120, 72));      // the lower rail
        }
        foreach (float a in new[] { -L + 1f, 0f, L - 1f })
        {
            float rise = (a + L) / (2 * L) * LevelPx;
            for (float h = 0; h <= railPx; h += 0.5f)
                for (float w = -0.6f; w <= 0.6f; w += 0.6f)
                    Put(ux * (a + w) + ax, uy * (a + w) + ay, rise + h, w < 0 ? new Color(150, 104, 62) : new Color(116, 80, 48));
        }
        return Make(gd, W, H, (x, y) => colors[y * W + x]);
    }

    static Texture2D MakeStairs(GraphicsDevice gd, int dir)
    {
        const int Steps = 4;
        // How high the flight stands (in pixels) over a point of the tile, given as an offset on screen from its centre. -1 off the tile.
        float Height(float sx, float sy)
        {
            // A rectangle from the side of the tile it starts at to the side opposite (0.3, Miller), not the whole hex.
            var w = Iso.ToWorld(sx, sy);
            if (!IslandWorld.OnFlight(w.X, w.Y, dir)) return -1;
            float t = IslandWorld.StairRise(w.X, w.Y, dir);
            return MathF.Min(Steps, MathF.Floor(t * Steps) + 1) * LevelPx / Steps;
        }
        // Light falls from the south-west: a side facing that way is brighter than one facing south-east.
        var toward = Iso.HexCenter(Hex.Lines[dir].Dq, Hex.Lines[dir].Dr);
        return Make(gd, Iso.HexW, Iso.HexH + LevelPx, (x, y) =>
        {
            float sx = x + 0.5f - Iso.HexW / 2f, sy = y + 0.5f - LevelPx - Iso.HexH / 2f;
            for (int up = LevelPx; up >= 0; up--)
            {
                // The point of the tile that would show here if the flight were this high there.
                float h = Height(sx, sy + up);
                if (h < up || h <= 0) continue;
                if (h - up < 1f)
                {
                    // A tread: lighter along its front edge, where the next one down begins.
                    bool lip = Height(sx, sy + up + 1) < h && Height(sx, sy + up + 1) >= 0;
                    return lip ? new Color(240, 206, 148) : ((x + (int)h) % 5 == 0 ? new Color(204, 164, 104) : new Color(216, 176, 116));
                }
                // A riser or a side: darker, more so facing away from the light, with a line at each board.
                float shade = toward.Y > 0 ? 0.92f : sx < 0 ? 0.80f : 0.66f;
                var c = (int)(h - up) % 3 == 0 ? new Color(150, 108, 64) : new Color(176, 130, 80);
                return Shade(c, shade);
            }
            return Color.Transparent;
        });
    }

    /// <summary>A neighbour's centre from a tile's centre, in screen pixels.</summary>
    static (float X, float Y) ScreenNeighbour(int k)
    {
        var n = Iso.HexCenter(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
        return (n.X, n.Y);
    }

    /// <summary>One pixel of floorboards on a hex top: boards four pixels deep running across the screen, their ends staggered.</summary>
    static Color FloorPixel(int x, int y)
    {
        int row = y / 4;
        if (y % 4 == 3) return new Color(150, 108, 64);                                   // the gap between two boards
        if ((x + row * 13) % 22 == 0) return new Color(162, 118, 72);                    // where two boards butt end to end
        var c = y % 4 == 0 ? new Color(226, 188, 128) : new Color(208, 168, 108);
        return (x * 7 + row * 5) % 11 == 0 ? Shade(c, 0.93f) : c;                        // a little grain
    }

    /// <summary>Rows of a window frame's face (counted from under its top edge) that are sticks running along it: top, middle and sill.</summary>
    static bool WindowBar(int f) => f is 0 or 1 || f is 5 or 6 || f >= LevelPx - 2;

    /// <summary>
    /// One pixel of a Wood Window Frame's face: a frame of sticks round the section with a cross in the middle,
    /// four empty panes between them, lashed with fiber where the sticks meet. u along it, 0 to 31.
    /// </summary>
    static Color WindowPixel(int u, int v, float light)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        if (v < WallCap) return v == 0 ? new Color(186, 140, 88) : new Color(168, 120, 72);   // the top stick, seen from above
        int f = v - WallCap;
        bool upright = u is <= 1 or >= 30 or 15 or 16, bar = WindowBar(f);
        if (!upright && !bar) return Color.Transparent;
        if (f >= LevelPx - 1) return Shade(new Color(80, 56, 34), light);
        if (upright && bar && f < LevelPx - 2) return Shade(new Color(200, 186, 120), light);       // fiber lashing
        if (upright) return Shade(u is 1 or 16 or 31 ? new Color(112, 78, 46) : new Color(150, 104, 62), light);
        return Shade(f is 0 or 5 ? new Color(164, 116, 70) : new Color(122, 84, 50), light);
    }

    /// <summary>Rows of a fence's face (counted from under its top edge) that are rails.</summary>
    static bool FenceRail(int f) => f is 1 or 2 or 6 or 7;

    /// <summary>
    /// One pixel of an Oak Fence's face: a post at each end and one in the middle, two rails
    /// between them, and nothing else (so what is behind shows through). u along it, 0 to 31.
    /// </summary>
    static Color FencePixel(int u, int v, float light, bool ends = true)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        // Without its end sticks the rails run right to either end: for an end at an Wooden Post, or one sharing the next section's stick.
        bool post = u is 15 or 16 || (ends && u is <= 1 or >= 30);
        if (v < WallCap) return post ? (v == 0 ? new Color(244, 214, 160) : new Color(226, 190, 132)) : Color.Transparent;
        int f = v - WallCap;
        if (post) return Shade(f >= LevelPx - 1 ? new Color(112, 80, 50) : u is 1 or 16 or 31 ? new Color(150, 108, 64) : new Color(182, 136, 84), light);
        if (FenceRail(f)) return Shade(f is 1 or 6 ? new Color(214, 174, 114) : new Color(170, 128, 80), light);
        return Color.Transparent;
    }

    static Texture2D MakeSlopedFence(GraphicsDevice gd, bool rising, bool ends = true) => Make(gd, WallRun, WallRise + WallTexH, (x, y) =>
    {
        float t = (x + 0.5f) / WallRun;
        int top = (int)MathF.Round(rising ? WallRise * (1f - t) - 0.5f : WallRise * t - 0.5f);
        return FencePixel(x * 32 / WallRun, y - top, rising ? 0.64f : 0.90f, ends);
    });

    static readonly string[] GrassRowsA =
    {
        "...o.....o..",
        "..oLo...oLo.",
        "..oLo.o.oMo.",
        ".oLMooLooMo.",
        ".oMoLoMoMDo.",
        ".oMoMMoLMo..",
        "oLMoMDoMDo..",
        "oMDoMDMMDo..",
        "oMDMDDMDDoo.",
        ".oDDDDDDDDo.",
    };

    static readonly string[] GrassRowsB =
    {
        ".....o......",
        ".o..oLo..o..",
        "oLo.oMo.oLo.",
        "oMooLMo.oMo.",
        ".oMoMDooLMo.",
        ".oMDMDoMMDo.",
        ".oMDDMoMDo..",
        "..oDDMDMDo..",
        "..oDDDDDDDo.",
        "...oooooooo.",
    };

    static readonly string[] FiberRows =
    {
        "................",
        "....oo..........",
        "...oLMo.....oo..",
        "...oMLMo...oLMo.",
        "....oMLMo.oMLo..",
        ".....oMLMoMLo...",
        "......oMLMLo....",
        ".......oMLMo....",
        "......oLMLMo....",
        ".....oLMoMLMo...",
        "....oLMo.oMLMo..",
        "...oLMo...oMLMo.",
        "..oMDo.....oDDo.",
        "..ooo.......oo..",
        "................",
        "................",
    };
}
