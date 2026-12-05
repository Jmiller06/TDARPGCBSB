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
public sealed class Art : IDisposable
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
    /// <summary>A planted acorn, 12x14, base at bottom centre.</summary>
    public readonly Texture2D Sapling;
    /// <summary>32x20 hex outline for the tile you're aiming at.</summary>
    public readonly Texture2D TileOutline;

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
            float dx = (x + 0.5f - 48f) / 48f, dy = (y + 0.5f - 22f) / 18f;
            float d = dx * dx + dy * dy;
            // Lumpy top edge so puffs don't read as plain ellipses.
            float lump = 0.12f * MathF.Sin(x * 0.35f) + 0.08f * MathF.Sin(x * 0.9f + 1f);
            if (dy < 0) d -= lump;
            float a = Math.Clamp((1f - d) * 2.2f, 0f, 1f);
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
        Icons[ItemId.SimpleAxe] = TryLoad("icon_simple_axe.png") ?? MakeAxeIcon(gd);
        Icons[ItemId.OakLog] = TryLoad("icon_oak_log.png") ?? MakeLogIcon(gd);
        Icons[ItemId.OakAcorn] = TryLoad("icon_oak_acorn.png") ?? MakeAcornIcon(gd);
        Sapling = TryLoad("oak_sapling.png") ?? MakeSapling(gd);
        TileOutline = Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y)) return Color.Transparent;
            bool edge = !InHex(x - 1, y) || !InHex(x + 1, y) || !InHex(x, y - 1) || !InHex(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.18f;
        });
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
        TileKind.Stone => new Color(132, 136, 140),
        _ => Color.Magenta,
    };

    /// <summary>Pixel test for the 32x20 pointy-top hex: centre (16, 10), side corners at y 5 and 15.</summary>
    /// <remarks>Grown by a hair (<paramref name="grow"/>) for tile tops so neighbours overlap and no sky shows through the seams.</remarks>
    static bool InHex(int x, int y, float grow = 0f)
    {
        float dx = MathF.Abs(x + 0.5f - 16f), dy = MathF.Abs(y + 0.5f - 10f);
        return dx <= 16f && dy <= 10f + grow - dx * 5f / 16f;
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
    /// A simple pixel-art oak: a short trunk with a root flare under a round,
    /// lumpy canopy built from overlapping blobs, lit from the upper left.
    /// </summary>
    static Texture2D MakeOak(GraphicsDevice gd, int w, int h, int variant)
    {
        float cx = w / 2f;
        float baseY = h - 2;                       // trunk base
        const float Tall = 1.12f;                   // canopy is a little taller than wide
        float canopyR = w * 0.45f;
        float canopyCY = canopyR * Tall + 1;        // canopy centre
        float trunkTop = canopyCY + canopyR * 0.7f;
        float trunkHalf = 1.5f + variant * 0.5f;

        // Blobs that make up the canopy (centre x, centre y, radius).
        var blobs = new System.Collections.Generic.List<(float X, float Y, float R)> { (cx, canopyCY, canopyR * 0.8f) };
        int n = 7 + variant * 2;
        for (int i = 0; i < n; i++)
        {
            float a = i / (float)n * MathF.Tau + variant;
            float d = canopyR * (0.45f + 0.15f * Hash.Unit(variant, i, 0, 61));
            float r = canopyR * (0.38f + 0.14f * Hash.Unit(variant, i, 0, 62));
            blobs.Add((cx + MathF.Cos(a) * d, canopyCY + MathF.Sin(a) * d * Tall, r));
        }

        var leafDark = new Color(34, 78, 40); var leafMid = new Color(56, 112, 52);
        var leafLight = new Color(86, 148, 64); var leafHi = new Color(126, 178, 82);
        var bark = new Color(96, 66, 44); var barkDark = new Color(66, 44, 30);
        var outline = new Color(22, 36, 24);

        bool InCanopy(int x, int y, out float light)
        {
            light = -1f;
            float px = x + 0.5f, py = y + 0.5f;
            foreach (var b in blobs)
            {
                float dx = (px - b.X) / b.R, dy = (py - b.Y) / (b.R * Tall);
                float dd = dx * dx + dy * dy;
                if (dd > 1f) continue;
                // Brighter towards each blob's upper left, and towards the canopy's top.
                float l = (-dx - dy) * 0.5f * (1f - dd * 0.3f) + (canopyCY - py) / canopyR * 0.35f;
                light = MathF.Max(light, l);
            }
            return light > -1f;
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

    static Texture2D MakeLogIcon(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "................",
        "................",
        "................",
        "..oooooooooo....",
        ".oBbBBbBBBBoooo.",
        ".oBBBBBbBBoRRRRo",
        ".obBBBBBBBoRrrRo",
        ".oBBbBBBBBoRrcRo",
        ".oBBBBBbBBoRrrRo",
        ".obBBBBBBBoRRRRo",
        ".oBBBbBBBBBoooo.",
        "..oooooooooo....",
        "................",
        "................",
        "................",
        "................",
    }, new() { ['o'] = Ink, ['B'] = new Color(120, 82, 50), ['b'] = new Color(92, 62, 38), ['R'] = new Color(214, 170, 110), ['r'] = new Color(190, 146, 92), ['c'] = new Color(150, 110, 66) });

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
        Sapling.Dispose(); TileOutline.Dispose();
        TreeShadow.Dispose();
        Pixel.Dispose(); Player.Dispose(); Shadow.Dispose(); Light.Dispose(); Cloud.Dispose(); Lantern.Dispose();
        foreach (var t in Tops) t?.Dispose();
        foreach (var t in LeftFaces) t.Dispose();
        foreach (var t in RightFaces) t.Dispose();
    }
}
