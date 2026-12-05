using System;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>
/// Placeholder art, drawn in code at startup so the project needs no content
/// pipeline. To use real art later (PixelLab or an asset pack), load PNGs
/// with Texture2D.FromFile in the constructor instead and keep the sizes:
/// tile tops are 32x16 diamonds, cliff faces 16 wide, the player 16x24.
/// </summary>
public sealed class Art : IDisposable
{
    public const int FaceVariants = 4;
    public static readonly int[] FaceDepths = { 12, 20, 30, 42 };
    public const int TileVariants = 3;

    public readonly Texture2D Pixel;
    /// <summary>[kind, variant] diamond tops, 32x16.</summary>
    public readonly Texture2D[,] Tops;
    /// <summary>Left (south-west) and right (south-east) cliff faces, by depth variant.</summary>
    public readonly Texture2D[] LeftFaces, RightFaces;
    public readonly Texture2D Player;
    public readonly Texture2D Shadow;
    public readonly Texture2D Light;
    public readonly Texture2D Cloud;
    public readonly Texture2D Lantern;

    public Art(GraphicsDevice gd)
    {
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
        Lantern = Make(gd, 4, 5, (x, y) =>
        {
            if (y == 0) return x is 1 or 2 ? new Color(60, 50, 40) : Color.Transparent;
            if (x == 0 || x == 3 || y == 4) return new Color(70, 55, 40);
            return new Color(255, 214, 120);
        });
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

    static bool InDiamond(int x, int y)
    {
        float dx = MathF.Abs(x + 0.5f - 16f) / 16f, dy = MathF.Abs(y + 0.5f - 8f) / 8f;
        return dx + dy <= 1.0f;
    }

    Texture2D MakeTop(GraphicsDevice gd, TileKind kind, int variant)
    {
        var baseC = TileColor(kind);
        return Make(gd, Iso.TileW, Iso.TileH, (x, y) =>
        {
            if (!InDiamond(x, y)) return Color.Transparent;
            float r = Hash.Unit(variant * 31 + (int)kind, x, y, 77);
            var c = baseC;
            if (r < 0.12f) c = Shade(c, 0.88f);
            else if (r > 0.92f) c = Shade(c, 1.10f);
            if (kind == TileKind.Flowers && r > 0.965f)
                c = (x + y) % 2 == 0 ? new Color(240, 220, 90) : new Color(235, 120, 150);
            if (kind == TileKind.Stone && (x + y * 3 + variant) % 11 == 0) c = Shade(baseC, 0.8f);
            return c;
        });
    }

    /// <summary>
    /// A cliff face hanging under one edge of a tile. The texture's top-left
    /// is placed at the tile's left corner (left face) or bottom corner (right
    /// face). Grass lip, then earth, then rock, with a ragged bottom.
    /// </summary>
    Texture2D MakeFace(GraphicsDevice gd, int depth, bool left, int variant)
    {
        int h = 8 + depth;
        float light = left ? 0.78f : 0.60f; // light comes from the upper left
        return Make(gd, 16, h, (x, y) =>
        {
            float top = left ? x / 2f : 8f - (x + 1) / 2f;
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
        Pixel.Dispose(); Player.Dispose(); Shadow.Dispose(); Light.Dispose(); Cloud.Dispose(); Lantern.Dispose();
        foreach (var t in Tops) t?.Dispose();
        foreach (var t in LeftFaces) t.Dispose();
        foreach (var t in RightFaces) t.Dispose();
    }
}
