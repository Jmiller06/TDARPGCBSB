using System;
using Drift.Core.Items;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>
/// Placeholder art, drawn in code at startup so the project needs no content
/// pipeline. To use real art later (PixelLab or an asset pack), load PNGs
/// with Texture2D.FromFile in the constructor instead and keep the sizes:
/// tile tops are 32x20 hexes, cliff faces 16 wide, the player 16x24.
/// </summary>
/// <summary>What a level of wall is made of.</summary>
public enum WallKind { GrassTop = 0, Dirt = 1, LogBark = 2 }

public sealed partial class Art : IDisposable
{
    public const int FaceVariants = 4;
    public static readonly int[] FaceDepths = { 12, 20, 30, 42 };
    public const int TileVariants = 3;

    public readonly Texture2D Pixel;
    /// <summary>[kind, variant] hex tops, 32x20 (pointy top and bottom).</summary>
    public readonly Texture2D[,] Tops;
    /// <summary>Left (south-west) and right (south-east) cliff faces, by depth variant.</summary>
    public readonly Texture2D[] LeftFaces, RightFaces;
    public readonly Texture2D Player;
    public readonly Texture2D Shadow;
    public readonly Texture2D Light;
    public readonly Texture2D Cloud;
    public readonly Texture2D Lantern;
    /// <summary>Oak trees by TreeSize (small, medium, tall). Trunk base at the bottom centre.</summary>
    public readonly Texture2D[] Oaks;
    public readonly Texture2D TreeShadow;
    /// <summary>16x16 item icons.</summary>
    public readonly System.Collections.Generic.Dictionary<ItemId, Texture2D> Icons = new();
    /// <summary>Screen pixels per level (one block of height).</summary>
    public const int LevelPx = 12;
    /// <summary>One level of wall under a hex's lower-left / lower-right edge, by WallKind. 16 x (5 + LevelPx).</summary>
    public readonly Texture2D[] WallLeft, WallRight;
    /// <summary>
    /// Placed oak log blocks are half a tile wide (about a trunk's girth) and one level tall:
    /// a 16x10 hex of end grain on top, 8 px bark walls under its lower edges.
    /// </summary>
    public const int LogW = 16, LogH = 10;
    public readonly Texture2D LogTop;
    /// <summary>One level of log bark under the log top's lower-left / lower-right edge. 8 x (3 + LevelPx).</summary>
    public readonly Texture2D LogWallLeft, LogWallRight;
    /// <summary>
    /// A placed oak beam: the same hex block as a log, of planed wood. A 16x10 top with
    /// straight grain, and smooth walls under its lower edges.
    /// </summary>
    public readonly Texture2D BeamTop, BeamWallLeft, BeamWallRight;
    /// <summary>
    /// Oak wall sections, one level tall, running from a hex's centre to a neighbour's: east
    /// (32 x WallTexH), and up to the north-east (16 wide, rising 15 px; mirrored for north-west).
    /// Each has a 2 px lit top edge over a plank face.
    /// </summary>
    public const int WallCap = 2, WallTexH = WallCap + LevelPx, WallRise = 15;
    public readonly Texture2D WallEast, WallNorthEast, WallNorthWest;
    /// <summary>A planted acorn, 12x14, base at bottom centre.</summary>
    public readonly Texture2D Sapling;
    /// <summary>32x20 hex outline for the tile you're aiming at.</summary>
    public readonly Texture2D TileOutline;
    /// <summary>16x10 outline for the top of a log block you're aiming at.</summary>
    public readonly Texture2D LogOutline;
    /// <summary>Outlines for a front wall of a cell of ground (16 x 17) and of a log (8 x 15), left and right.</summary>
    public readonly Texture2D FaceOutlineLeft, FaceOutlineRight, LogFaceOutlineLeft, LogFaceOutlineRight;
    /// <summary>16x10 shadow a floating log casts straight down (black; tint for strength).</summary>
    public readonly Texture2D LogShadow;

    /// <summary>Sizes of the built-in oaks. Replacement PNGs can be any size; the base is assumed bottom centre.</summary>
    public static readonly (int W, int H)[] OakSizes = { (32, 40), (42, 52), (52, 66) };

    public Art(GraphicsDevice gd)
    {
        _gd = gd;
        Pixel = Make(gd, 1, 1, (_, _) => Color.White);

        int kinds = Enum.GetValues<TileKind>().Length;
        Tops = new Texture2D[kinds, TileVariants];
        for (int k = 1; k < kinds; k++)
            for (int v = 0; v < TileVariants; v++)
                Tops[k, v] = MakeTop(gd, (TileKind)k, v);

        LeftFaces = new Texture2D[FaceVariants];
        RightFaces = new Texture2D[FaceVariants];
        for (int v = 0; v < FaceVariants; v++)
        {
            LeftFaces[v] = MakeFace(gd, FaceDepths[v], left: true, v);
            RightFaces[v] = MakeFace(gd, FaceDepths[v], left: false, v);
        }

        Player = MakePlayer(gd);
        Shadow = Make(gd, 14, 6, (x, y) =>
        {
            float dx = (x + 0.5f - 7f) / 7f, dy = (y + 0.5f - 3f) / 3f;
            return dx * dx + dy * dy <= 1f ? new Color(0, 0, 0, 90) : Color.Transparent;
        });
        Light = Make(gd, 128, 128, (x, y) =>
        {
            float dx = (x + 0.5f - 64f) / 64f, dy = (y + 0.5f - 64f) / 64f;
            float d = MathF.Sqrt(dx * dx + dy * dy);
            float a = Math.Clamp(1f - d, 0f, 1f);
            a = a * a * (3f - 2f * a);
            // Light map is additive, so colour (not alpha) is what counts.
            return new Color(a, a, a, 1f);
        });
        Cloud = Make(gd, 96, 40, (x, y) =>
        {
            // A wide, soft, rounded hexagon (flat top, pointed ends), squashed for the view.
            float dx = x + 0.5f - 48f, dy = (y + 0.5f - 22f) * 2.4f;
            float lump = 2.5f * MathF.Sin(x * 0.35f) + 1.5f * MathF.Sin(x * 0.9f + 1f);
            float sd = SdHexPointy(dy, dx, 36f) - 6f;   // swapped back: flat top and bottom
            if (dy < 0) sd -= lump;
            float a = Math.Clamp(-sd / 10f, 0f, 1f);
            // Quantise alpha to a few steps to keep it pixel-art looking.
            a = MathF.Round(a * 4f) / 4f;
            return new Color(1f, 1f, 1f) * a;
        });
        Oaks = new Texture2D[3];
        string[] oakFiles = { "oak_small.png", "oak_medium.png", "oak_tall.png" };
        for (int i = 0; i < 3; i++)
            Oaks[i] = TryLoad(oakFiles[i]) ?? MakeOak(gd, OakSizes[i].W, OakSizes[i].H, i);
        TreeShadow = Make(gd, 28, 12, (x, y) =>
        {
            float dx = (x + 0.5f - 14f) / 14f, dy = (y + 0.5f - 6f) / 6f;
            return dx * dx + dy * dy <= 1f ? new Color(0, 0, 0, 70) : Color.Transparent;
        });
        int wallKinds = Enum.GetValues<WallKind>().Length;
        WallLeft = new Texture2D[wallKinds];
        WallRight = new Texture2D[wallKinds];
        for (int k = 0; k < wallKinds; k++)
        {
            WallLeft[k] = MakeWall(gd, true, (WallKind)k);
            WallRight[k] = MakeWall(gd, false, (WallKind)k);
        }
        LogTop = TryLoad("block_oak_log_top.png") ?? MakeLogTop(gd);
        LogWallLeft = MakeLogWall(gd, true);
        LogWallRight = MakeLogWall(gd, false);
        Icons[ItemId.SimpleAxe] = TryLoad("icon_simple_axe.png") ?? MakeAxeIcon(gd);
        BuildTerrainArt(gd);
        Icons[ItemId.OakLog] = TryLoad("icon_oak_log.png") ?? MakeLogIcon(gd);
        BeamTop = TryLoad("block_oak_beam_top.png") ?? MakeBeamTop(gd);
        BeamWallLeft = MakeLogWall(gd, true, planed: true);
        BeamWallRight = MakeLogWall(gd, false, planed: true);
        Icons[ItemId.OakBeam] = TryLoad("icon_oak_beam.png") ?? MakeLogIcon(gd, planed: true);
        WallEast = Make(gd, 32, WallTexH, (x, y) => WallPixel(x, y, 0.78f));
        WallNorthEast = MakeSlopedWall(gd, mirror: false);
        WallNorthWest = MakeSlopedWall(gd, mirror: true);
        Icons[ItemId.OakWall] = TryLoad("icon_oak_wall.png") ?? MakeWallIcon(gd);
        Icons[ItemId.OakAcorn] = TryLoad("icon_oak_acorn.png") ?? MakeAcornIcon(gd);
        Sapling = TryLoad("oak_sapling.png") ?? MakeSapling(gd);
        TileOutline = Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y)) return Color.Transparent;
            bool edge = !InHex(x - 1, y) || !InHex(x + 1, y) || !InHex(x, y - 1) || !InHex(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.18f;
        });
        LogOutline = Make(gd, LogW, LogH, (x, y) =>
        {
            if (!InLogHex(x, y)) return Color.Transparent;
            bool edge = !InLogHex(x - 1, y) || !InLogHex(x + 1, y) || !InLogHex(x, y - 1) || !InLogHex(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.18f;
        });
        FaceOutlineLeft = MakeFaceOutline(gd, Iso.HexW / 2, true);
        FaceOutlineRight = MakeFaceOutline(gd, Iso.HexW / 2, false);
        LogFaceOutlineLeft = MakeFaceOutline(gd, LogW / 2, true);
        LogFaceOutlineRight = MakeFaceOutline(gd, LogW / 2, false);
        LogShadow = Make(gd, LogW, LogH, (x, y) => InLogHex(x, y) ? Color.Black : Color.Transparent);
        Lantern = Make(gd, 4, 5, (x, y) =>
        {
            if (y == 0) return x is 1 or 2 ? new Color(60, 50, 40) : Color.Transparent;
            if (x == 0 || x == 3 || y == 4) return new Color(70, 55, 40);
            return new Color(255, 214, 120);
        });
    }

    readonly GraphicsDevice _gd;

    /// <summary>
    /// Folder checked for replacement art, next to the game's exe. Files that
    /// exist there win over the built-in placeholders: oak_small.png,
    /// oak_medium.png, oak_tall.png.
    /// </summary>
    public static string ArtFolder => System.IO.Path.Combine(AppContext.BaseDirectory, "art");

    Texture2D? TryLoad(string name)
    {
        var path = System.IO.Path.Combine(ArtFolder, name);
        if (!System.IO.File.Exists(path)) return null;
        var tex = Texture2D.FromFile(_gd, path);
        // PNGs have straight alpha; SpriteBatch expects premultiplied.
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        for (int i = 0; i < data.Length; i++)
            data[i] = Color.FromNonPremultiplied(data[i].R, data[i].G, data[i].B, data[i].A);
        tex.SetData(data);
        Console.WriteLine($"[drift] using art/{name}");
        return tex;
    }

    static Color TileColor(TileKind k) => k switch
    {
        TileKind.Grass => new Color(98, 168, 80),
        TileKind.GrassDark => new Color(70, 138, 66),
        TileKind.Flowers => new Color(98, 168, 80),
        TileKind.Dirt => new Color(150, 116, 78),
        TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre => new Color(132, 136, 140),
        TileKind.Gravel => new Color(150, 144, 134),
        TileKind.Aetherroot => new Color(66, 60, 96),
        _ => Color.Magenta,
    };

    /// <summary>Pixel test for the 32x20 pointy-top hex: centre (16, 10), side corners at y 5 and 15.</summary>
    /// <remarks>Grown by a hair (<paramref name="grow"/>) for tile tops so neighbours overlap and no sky shows through the seams.</remarks>
    static bool InHex(int x, int y, float grow = 0f)
    {
        float dx = MathF.Abs(x + 0.5f - 16f), dy = MathF.Abs(y + 0.5f - 10f);
        return dx <= 16f && dy <= 10f + grow - dx * 5f / 16f;
    }

    /// <summary>Pixel test for the 16x10 hex on top of a log block.</summary>
    static bool InLogHex(int x, int y)
    {
        float dx = MathF.Abs(x + 0.5f - LogW / 2f), dy = MathF.Abs(y + 0.5f - LogH / 2f);
        return dx <= LogW / 2f && dy <= LogH / 2f + 0.4f - dx * 5f / 16f;
    }

    Texture2D MakeTop(GraphicsDevice gd, TileKind kind, int variant)
    {
        var baseC = TileColor(kind);
        return Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y, 0.75f)) return Color.Transparent;
            // A faint darker rim on the lower edges, so the hex grid reads on plain grass.
            bool rim = !InHex(x, y + 1) || !InHex(x + 1, y);
            float r = Hash.Unit(variant * 31 + (int)kind, x, y, 77);
            var c = baseC;
            if (r < 0.12f) c = Shade(c, 0.88f);
            else if (r > 0.92f) c = Shade(c, 1.10f);
            if (kind == TileKind.Flowers && r > 0.965f)
                c = (x + y) % 2 == 0 ? new Color(240, 220, 90) : new Color(235, 120, 150);
            if (kind == TileKind.Stone && (x + y * 3 + variant) % 11 == 0) c = Shade(baseC, 0.8f);
            // Lumps two pixels across: pebbles, ore showing in the rock, veins in the Aetherroot.
            float blob = Hash.Unit(variant * 31 + (int)kind, x / 2, y / 2, 78);
            if (kind == TileKind.Gravel) c = blob < 0.3f ? new Color(166, 160, 150) : blob > 0.82f ? new Color(128, 122, 114) : c;
            if (kind == TileKind.IncendiumOre && blob < 0.2f) c = r < 0.5f ? IncendiumCore : IncendiumHot;
            if (kind == TileKind.FeroOre && blob < 0.22f) c = r < 0.5f ? FeroRust : FeroDark;
            if (kind == TileKind.Aetherroot && (x + y / 2 + variant * 3) % 7 == 3 && y % 4 != 0) c = AetherVein;
            if (rim) c = Shade(c, 0.93f);
            return c;
        });
    }

    /// <summary>
    /// A cliff face hanging under one of a hex's two lower edges. The
    /// texture's top-left is placed at the hex's lower-left corner (left face)
    /// or bottom point (right face). Grass lip, then earth, then rock, with a
    /// ragged bottom.
    /// </summary>
    Texture2D MakeFace(GraphicsDevice gd, int depth, bool left, int variant)
    {
        int h = 5 + depth;
        float light = left ? 0.78f : 0.60f; // light comes from the upper left
        return Make(gd, 16, h, (x, y) =>
        {
            float top = left ? x * 5f / 16f : 5f - (x + 1) * 5f / 16f;
            float ry = y - top;
            if (ry < 0) return Color.Transparent;
            // Ragged bottom: each pair of columns ends at its own depth.
            float ragged = depth - 2 - Hash.Unit(variant + (left ? 0 : 50), x / 2, 0, 13) * MathF.Min(10f, depth * 0.4f);
            if (ry >= ragged) return Color.Transparent;
            Color c;
            if (ry < 2) c = new Color(70, 130, 60);
            else if (ry < 2 + depth * 0.35f) c = new Color(120, 88, 60);
            else c = new Color(104, 100, 108);
            float n = Hash.Unit(variant, x, y, left ? 21 : 22);
            if (n < 0.15f) c = Shade(c, 0.85f);
            else if (n > 0.9f) c = Shade(c, 1.1f);
            // Darker towards the bottom, as if fading into the clouds' shadow.
            float fade = 1f - 0.35f * (ry / depth);
            return Shade(c, light * fade);
        });
    }

    static Texture2D MakePlayer(GraphicsDevice gd)
    {
        // 16x24, drawn light so it can be tinted per player. Feet at (8, 23).
        string[] rows =
        {
            "................",
            "................",
            "......oooo......",
            ".....oHHHHo.....",
            "....oHHHHHHo....",
            "....oHSSSSHo....",
            "....oSSeSeSo....",
            "....oSSSSSSo....",
            ".....oSSSSo.....",
            "....ooBBBBoo....",
            "...oBBBBBBBBo...",
            "...oBBBBBBBBo...",
            "...oSoBBBBoSo...",
            "...oSoBBBBoSo...",
            "....ooBBBBoo....",
            ".....oBBBBo.....",
            ".....oLLLLo.....",
            ".....oLooLo.....",
            ".....oLooLo.....",
            ".....oLooLo.....",
            ".....oDooDo.....",
            "....oDDooDDo....",
            "....oooooooo....",
            "................",
        };
        return Make(gd, 16, 24, (x, y) => rows[y][x] switch
        {
            'o' => new Color(30, 28, 40),
            'H' => new Color(200, 200, 205),   // hood, tinted
            'S' => new Color(250, 222, 196),   // skin
            'e' => new Color(30, 28, 40),
            'B' => new Color(235, 235, 240),   // body, tinted
            'L' => new Color(150, 150, 160),
            'D' => new Color(110, 90, 70),
            _ => Color.Transparent,
        });
    }

    /// <summary>
    /// Signed distance to a pointy-top hexagon with inradius r (negative inside).
    /// Inigo Quilez's sdHexagon, with x and y swapped to stand the hex on a point.
    /// </summary>
    static float SdHexPointy(float x, float y, float r)
    {
        const float kx = -0.8660254f, ky = 0.5f, kz = 0.57735027f;
        float px = MathF.Abs(y), py = MathF.Abs(x);
        float dot = MathF.Min(kx * px + ky * py, 0f) * 2f;
        px -= dot * kx; py -= dot * ky;
        px -= Math.Clamp(px, -kz * r, kz * r);
        py -= r;
        return MathF.Sqrt(px * px + py * py) * MathF.Sign(py);
    }

    /// <summary>
    /// A pixel-art oak with a hexagonal crown: a pointy-top hexagon with
    /// rounded corners and a rough, leafy edge, lit from the upper left, on a
    /// short trunk.
    /// </summary>
    static Texture2D MakeOak(GraphicsDevice gd, int w, int h, int variant)
    {
        float cx = w / 2f;
        float baseY = h - 2;                        // trunk base
        float inR = w * 0.44f;                      // crown's half width (hex inradius)
        float halfH = inR * 1.1547f;                // crown's half height (point to centre)
        float canopyCY = halfH + 1;                 // crown centre
        float trunkTop = canopyCY + halfH * 0.6f;
        float trunkHalf = 1.5f + variant * 0.5f;
        float round = 2.5f + variant * 0.5f;

        var leafDark = new Color(34, 78, 40); var leafMid = new Color(56, 112, 52);
        var leafLight = new Color(86, 148, 64); var leafHi = new Color(126, 178, 82);
        var bark = new Color(96, 66, 44); var barkDark = new Color(66, 44, 30);
        var outline = new Color(22, 36, 24);

        // Rough edge: a bumpy offset that varies around the crown, smoothly.
        float Rough(float angle)
        {
            const int Buckets = 28;
            float t = (angle + MathF.PI) / MathF.Tau * Buckets;
            int b0 = (int)MathF.Floor(t);
            float f = t - b0;
            float a = Hash.Unit(variant, ((b0 % Buckets) + Buckets) % Buckets, 0, 64);
            float b = Hash.Unit(variant, (((b0 + 1) % Buckets) + Buckets) % Buckets, 0, 64);
            return (a + (b - a) * f - 0.5f) * 2.6f;
        }

        bool InCanopy(int x, int y, out float light)
        {
            float dx = x + 0.5f - cx, dy = y + 0.5f - canopyCY;
            float d = SdHexPointy(dx, dy, inR - round) - round + Rough(MathF.Atan2(dy, dx));
            // Lighter to the upper left, darker to the lower right, like a hex prism catching light.
            light = (-dx / inR) * 0.5f + (-dy / halfH) * 0.45f;
            return d <= 0f;
        }

        return Make(gd, w, h, (x, y) =>
        {
            if (InCanopy(x, y, out float l))
            {
                // Outline where a canopy pixel touches empty space.
                if (!InCanopy(x - 1, y, out _) || !InCanopy(x + 1, y, out _) || !InCanopy(x, y - 1, out _) || !InCanopy(x, y + 1, out _))
                    return outline;
                l += (Hash.Unit(variant, x, y, 63) - 0.5f) * 0.25f;   // leafy dither
                return l > 0.45f ? leafHi : l > 0.12f ? leafLight : l > -0.2f ? leafMid : leafDark;
            }
            float px = x + 0.5f;
            if (y >= trunkTop - 2 && y <= baseY)
            {
                float flare = y > baseY - 3 ? (y - (baseY - 3)) * 0.8f : 0f;
                float half = trunkHalf + flare;
                float dx = px - cx;
                if (MathF.Abs(dx) <= half + 1f)
                {
                    if (MathF.Abs(dx) > half) return outline;
                    if (y == (int)baseY) return outline;
                    return dx > half * 0.2f ? barkDark : bark;
                }
            }
            return Color.Transparent;
        });
    }

    /// <summary>
    /// One level of wall under a hex's lower edge. Same placement as a cliff
    /// face: top-left at the lower-left corner (left) or bottom point (right).
    /// </summary>
    static Texture2D MakeWall(GraphicsDevice gd, bool left, WallKind kind)
    {
        float light = left ? 0.80f : 0.62f;
        return Make(gd, 16, 5 + LevelPx, (x, y) =>
        {
            float top = left ? x * 5f / 16f : 5f - (x + 1) * 5f / 16f;
            float ry = y - top;
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            Color c;
            float n = Hash.Unit((int)kind, x, y, left ? 31 : 32);
            switch (kind)
            {
                case WallKind.GrassTop:
                    c = ry < 2 ? new Color(70, 130, 60) : new Color(126, 92, 62);
                    break;
                case WallKind.Dirt:
                    c = new Color(118, 86, 58);
                    break;
                default: // log bark: vertical grain, darker seam at the bottom of each block
                    c = (x % 4 == 1) ? new Color(84, 58, 38) : new Color(110, 78, 50);
                    if (ry >= LevelPx - 1) c = new Color(56, 38, 26);
                    if (ry < 1) c = new Color(150, 112, 70);
                    break;
            }
            if (n < 0.15f) c = Shade(c, 0.88f);
            else if (n > 0.9f) c = Shade(c, 1.08f);
            return Shade(c, light);
        });
    }

    /// <summary>End grain: light wood with hexagonal growth rings and a bark rim. 16x10.</summary>
    static Texture2D MakeLogTop(GraphicsDevice gd) => Make(gd, LogW, LogH, (x, y) =>
    {
        float dx = MathF.Abs(x + 0.5f - LogW / 2f) / (LogW / 2f), dy = MathF.Abs(y + 0.5f - LogH / 2f) / (LogH / 2f);
        float n = MathF.Max(dx, dy + dx * 0.5f);   // 0 at the centre, 1 on the hex's edge: rings are hexes
        if (n > 1.04f) return Color.Transparent;
        if (n > 0.78f) return new Color(96, 66, 42);                    // bark rim
        var wood = new Color(206, 164, 104);
        if (n > 0.38f && n < 0.56f) wood = new Color(176, 132, 80);     // one growth ring
        if (n < 0.16f) wood = new Color(160, 116, 68);                  // pith
        return Shade(wood, 1f - 0.08f * (y / (float)LogH));
    });

    /// <summary>Bark for one level of a half-width log, under the top's lower-left or lower-right edge.</summary>
    static Texture2D MakeLogWall(GraphicsDevice gd, bool left, bool planed = false)
    {
        float light = left ? 0.80f : 0.62f;
        const int w = LogW / 2;
        float slope = (LogH / 4f) / w;   // same edge slope as a full hex
        return Make(gd, w, 3 + LevelPx, (x, y) =>
        {
            float top = left ? x * slope : LogH / 4f - (x + 1) * slope;
            float ry = y - top;
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            if (planed)
            {
                // Smooth cut wood: long grain running up the beam, a seam where blocks stack.
                var b = (x % 4 == (left ? 2 : 1)) ? new Color(196, 154, 98) : new Color(226, 188, 128);
                if (ry >= LevelPx - 1) b = new Color(150, 112, 70);
                if (ry < 1) b = new Color(244, 214, 160);
                return Shade(b, left ? 0.88f : 0.70f);
            }
            var c = (x % 3 == 1) ? new Color(84, 58, 38) : new Color(110, 78, 50);
            if (ry >= LevelPx - 1) c = new Color(56, 38, 26);   // seam between stacked logs
            if (ry < 1) c = new Color(150, 112, 70);
            if (Hash.Unit(7, x, y, left ? 33 : 34) < 0.15f) c = Shade(c, 0.88f);
            return Shade(c, light);
        });
    }

    /// <summary>Planed oak seen from above: pale wood, straight grain, a slightly darker cut edge. 16x10.</summary>
    static Texture2D MakeBeamTop(GraphicsDevice gd) => Make(gd, LogW, LogH, (x, y) =>
    {
        float dx = MathF.Abs(x + 0.5f - LogW / 2f) / (LogW / 2f), dy = MathF.Abs(y + 0.5f - LogH / 2f) / (LogH / 2f);
        float n = MathF.Max(dx, dy + dx * 0.5f);
        if (n > 1.04f) return Color.Transparent;
        if (n > 0.84f) return new Color(190, 148, 94);                  // the cut edge
        var wood = y % 3 == 1 ? new Color(214, 174, 114) : new Color(236, 200, 142);   // grain runs across
        if (Hash.Unit(9, x, y, 35) < 0.12f) wood = Shade(wood, 0.94f);
        return wood;
    });

    /// <summary>
    /// One pixel of an oak wall's face: a lit top edge, then three planks running
    /// along the wall with a butt joint here and there. u is along the wall (0 to 31).
    /// </summary>
    static Color WallPixel(int u, int v, float light)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        if (v < WallCap) return v == 0 ? new Color(244, 214, 160) : new Color(226, 190, 132);
        int f = v - WallCap, plank = f / 4;
        var c = new Color(214, 174, 114);
        if (f % 4 == 3) c = new Color(140, 102, 62);                         // gap between planks
        else if ((u + plank * 11) % 16 == 5) c = new Color(160, 120, 76);    // butt joint
        else if (Hash.Unit(11, u, f, 36) < 0.14f) c = new Color(198, 158, 100);
        if (f >= LevelPx - 1) c = new Color(112, 80, 50);                    // foot
        return Shade(c, light);
    }

    /// <summary>A wall section climbing 15 px over 16 (toward the north-east), or its mirror image.</summary>
    static Texture2D MakeSlopedWall(GraphicsDevice gd, bool mirror) => Make(gd, 16, WallRise + WallTexH, (x, y) =>
    {
        int col = mirror ? 15 - x : x;
        int top = (int)MathF.Round(WallRise - (col + 0.5f) * WallRise / 16f);
        // The north-west run shows its south-west side, which catches more light.
        return WallPixel(mirror ? 31 - col * 2 : col * 2, y - top, mirror ? 0.90f : 0.64f);
    });

    static Texture2D MakeWallIcon(GraphicsDevice gd) => Make(gd, 16, 16, (x, y) =>
    {
        if (x < 1 || x > 14 || y < 2 || y > 13) return Color.Transparent;
        if (x == 1 || x == 14 || y == 2 || y == 13) return Ink;
        if (y == 3) return new Color(244, 214, 160);
        int f = y - 4, plank = f / 3;
        if (f % 3 == 2) return new Color(140, 102, 62);
        if ((x + plank * 5) % 8 == 3) return new Color(160, 120, 76);
        return new Color(214, 174, 114);
    });

    /// <summary>
    /// The outline of one level of wall under a hex's lower-left or lower-right
    /// edge, w wide: a parallelogram that slopes 5 in 16, with a faint fill.
    /// </summary>
    static Texture2D MakeFaceOutline(GraphicsDevice gd, int w, bool left)
    {
        const float slope = 5f / 16f;
        int drop = (int)MathF.Ceiling(w * slope);
        bool In(int x, int y)
        {
            if (x < 0 || x >= w) return false;
            float top = left ? x * slope : w * slope - (x + 1) * slope;
            return y - top >= 0 && y - top < LevelPx;
        }
        return Make(gd, w, drop + LevelPx, (x, y) =>
        {
            if (!In(x, y)) return Color.Transparent;
            bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.22f;
        });
    }

    static readonly Color Ink = new(28, 24, 30);

    static Texture2D FromRows(GraphicsDevice gd, string[] rows, System.Collections.Generic.Dictionary<char, Color> palette)
    {
        int w = 0;
        foreach (var r in rows) w = Math.Max(w, r.Length);
        return Make(gd, w, rows.Length, (x, y) =>
            x < rows[y].Length && palette.TryGetValue(rows[y][x], out var c) ? c : Color.Transparent);
    }

    static Texture2D MakeAxeIcon(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "................",
        "..........oooo..",
        ".........oSSSSo.",
        "........oSWSSSSo",
        "........oSSSSSSo",
        ".......oHoSSSSo.",
        "......oHHooooo..",
        ".....oHHo.......",
        "....oHHo........",
        "...oHHo.........",
        "..oHHo..........",
        ".oHHo...........",
        "oHHo............",
        "oHo.............",
        ".o..............",
        "................",
    }, new() { ['o'] = Ink, ['S'] = new Color(170, 176, 186), ['W'] = new Color(230, 236, 240), ['H'] = new Color(150, 104, 62) });

    /// <summary>A little hex block of oak: end-grain top over bark sides.</summary>
    static Texture2D MakeLogIcon(GraphicsDevice gd, bool planed = false) => Make(gd, 16, 16, (x, y) =>
    {
        float px = x + 0.5f - 8f, py = y + 0.5f;
        // Top hex: centre (8, 5), 14 wide, 8 tall (pointy top and bottom).
        float tdy = MathF.Abs(py - 5f), adx = MathF.Abs(px);
        bool inTop = adx <= 7f && tdy <= 4f - adx * 2f / 7f;
        // Sides: from the top hex's lower edges down 6 px.
        float lower = 5f + 4f - adx * 2f / 7f;           // y of the lower edge at this x
        bool inSide = adx <= 7f && py > lower - 0.5f && py <= lower + 6f;
        if (inTop)
        {
            bool edge = adx > 6f || tdy > 3.2f - adx * 2f / 7f;
            if (planed) return edge ? new Color(190, 148, 94) : y % 2 == 0 ? new Color(236, 200, 142) : new Color(214, 174, 114);
            if (edge) return new Color(96, 66, 42);
            float n = MathF.Max(adx / 7f, adx / 14f + tdy / 4f * 0.5f + tdy / 8f);
            return (int)(n * 5f) % 2 == 0 ? new Color(206, 164, 104) : new Color(176, 132, 80);
        }
        if (inSide)
        {
            bool outline = adx > 6.4f || py > lower + 5.2f;
            if (outline) return Ink;
            if (planed) return Shade((x % 4 == 1) ? new Color(196, 154, 98) : new Color(226, 188, 128), px < 0 ? 0.88f : 0.70f);
            var c = (x % 3 == 0) ? new Color(84, 58, 38) : new Color(112, 80, 52);
            return px < 0 ? c : Shade(c, 0.8f);
        }
        return Color.Transparent;
    });

    static Texture2D MakeAcornIcon(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "................",
        ".......oo.......",
        "......oSo.......",
        "....oooooooo....",
        "...oCcCcCcCco...",
        "..oCcCcCcCcCco..",
        "..oooooooooooo..",
        "...oNNNNNNnno...",
        "...oNWNNNNNno...",
        "...oNWNNNNNno...",
        "....oNNNNNno....",
        "....oNNNNNno....",
        ".....oNNNno.....",
        "......onno......",
        ".......oo.......",
        "................",
    }, new() { ['o'] = Ink, ['S'] = new Color(96, 66, 40), ['C'] = new Color(120, 86, 52), ['c'] = new Color(96, 66, 40), ['N'] = new Color(196, 144, 74), ['n'] = new Color(160, 110, 52), ['W'] = new Color(232, 196, 128) });

    static Texture2D MakeSapling(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "............",
        "....oo......",
        "...oLLo.oo..",
        "...oLlLoLLo.",
        "....oLlolLo.",
        ".oo..oolLo..",
        "oLLo..oSo...",
        "oLlLooSo....",
        ".oLllSSo....",
        "..oooSo.....",
        ".....So.....",
        "....oSo.....",
        "...oDDDo....",
        "..oDDDDDo...",
    }, new() { ['o'] = new Color(24, 40, 26), ['L'] = new Color(110, 176, 76), ['l'] = new Color(76, 140, 58), ['S'] = new Color(96, 70, 44), ['D'] = new Color(110, 84, 56) });

    static Color Shade(Color c, float f) =>
        new((byte)Math.Clamp(c.R * f, 0, 255), (byte)Math.Clamp(c.G * f, 0, 255), (byte)Math.Clamp(c.B * f, 0, 255), c.A);

    static Texture2D Make(GraphicsDevice gd, int w, int h, Func<int, int, Color> pixel)
    {
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                data[y * w + x] = pixel(x, y);
        var tex = new Texture2D(gd, w, h);
        tex.SetData(data);
        return tex;
    }

    public void Dispose()
    {
        foreach (var t in Oaks) t.Dispose();
        foreach (var t in Icons.Values) t.Dispose();
        DisposeTerrainArt();
        Sapling.Dispose(); TileOutline.Dispose(); LogOutline.Dispose(); FaceOutlineLeft.Dispose(); FaceOutlineRight.Dispose(); LogFaceOutlineLeft.Dispose(); LogFaceOutlineRight.Dispose(); LogShadow.Dispose(); LogTop.Dispose(); BeamTop.Dispose(); BeamWallLeft.Dispose(); BeamWallRight.Dispose(); WallEast.Dispose(); WallNorthEast.Dispose(); WallNorthWest.Dispose(); LogWallLeft.Dispose(); LogWallRight.Dispose();
        foreach (var t in WallLeft) t.Dispose();
        foreach (var t in WallRight) t.Dispose();
        TreeShadow.Dispose();
        Pixel.Dispose(); Player.Dispose(); Shadow.Dispose(); Light.Dispose(); Cloud.Dispose(); Lantern.Dispose();
        foreach (var t in Tops) t?.Dispose();
        foreach (var t in LeftFaces) t.Dispose();
        foreach (var t in RightFaces) t.Dispose();
    }
}
