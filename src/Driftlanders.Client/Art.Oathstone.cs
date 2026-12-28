using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>The pictures of every piece built of one stony make: what a pillar, platform, stair block, floor and wall are drawn from.</summary>
public sealed class StoneSet
{
    public Texture2D BlockWalls = null!, BlockTop = null!, Platform = null!, PlatformTop = null!, PlatformEdge = null!;
    public Texture2D[] Stairs = new Texture2D[8], FloorPieces = new Texture2D[12];
    public Texture2D WallSouthEast = null!, WallNorthEast = null!, WallNorth = null!, WallEast = null!;
}

/// <summary>
/// Oathstone (Miller, 0.5.1): "the Aetheric Stone of the Taurians", near-black basalt veined with glowing amber, in four
/// finishes: polished, squared bricks, hex bricks, cobbles. Each finish is a tiling texture from PixelLab
/// (art/terrain/oathstone_*.png); the pieces are the stone ones' shapes and light with that texture laid over them, and
/// the walls are the texture itself. The amber always looks lit (a glow mask, as Cosmium has for all of itself).
/// </summary>
public sealed partial class Art
{
    /// <summary>The pieces of each Oathstone finish, in the order of <see cref="BuildMaterial.Oathstones"/>.</summary>
    public readonly StoneSet[] Oathstones = new StoneSet[4];

    /// <summary>The pieces of an Oathstone make, or null for any other make.</summary>
    public StoneSet? OathOf(BuildMaterial made) => made.Oath > 0 ? Oathstones[made.Oath - 1] : null;

    static readonly string[] OathFiles = { "oathstone_polished.png", "oathstone_brick.png", "oathstone_hex.png", "oathstone_cobble.png" };
    static readonly Color OathDark = new(40, 39, 44), OathAmber = new(230, 150, 40);

    /// <summary>Is this pixel of an Oathstone texture its amber, not its stone?</summary>
    static bool IsAmber(Color c) => c.R > 80 && c.R > c.B * 2;

    /// <summary>Stands in for a texture that isn't there: plain dark stone, flecked, with a few amber cracks.</summary>
    static Color[,] PlainOathstone(int finish)
    {
        var t = new Color[48, 48];
        for (int y = 0; y < 48; y++)
            for (int x = 0; x < 48; x++)
            {
                bool joint = finish switch { 1 => y % 6 == 0 || (x + y / 6 % 2 * 6) % 12 == 0, 2 => y % 8 == 0 || (x + y / 8 % 2 * 6) % 12 == 0, 3 => Hash.Unit(71, x / 3, y / 3, 5) < 0.3f, _ => false };
                bool crack = (x * 2 + y + (int)(Hash.Unit(73, (x + y) / 5, finish, 7) * 3f)) % 37 == 0 && Hash.Unit(79, x / 8, y / 8, finish) < 0.4f;
                t[x, y] = crack ? OathAmber : Shade(OathDark, joint ? 0.7f : 1f + 0.3f * Hash.Unit(83, x / 2, y / 2, finish));
            }
        return t;
    }

    /// <summary>Each finish's texture, loaded once (or its stand-in): the pieces and the ground are both drawn from it.</summary>
    readonly Color[][,] _oathTex = new Color[4][,];

    /// <summary>One pixel of Oathstone ground of a kind: the texture there, its stone lit by <paramref name="light"/>, its amber as it is.</summary>
    Color OathGround(TileKind kind, int x, int y, float light)
    {
        var c = Tiled(_oathTex[kind.Oath() - 1], x, y);
        return IsAmber(c) ? c : Shade(c, light);
    }

    static Color Tiled(Color[,] t, int x, int y)
    {
        int w = t.GetLength(0), h = t.GetLength(1);
        var c = t[((x % w) + w) % w, ((y % h) + h) % h];
        return new Color(c.R, c.G, c.B);
    }

    /// <summary>
    /// A stone picture in Oathstone: its shape and its light, the colour from the texture. A top seen from above is
    /// squashed to half its depth on screen (<paramref name="flat"/>), so the texture is read two rows at a time there.
    /// </summary>
    Texture2D Reoath(GraphicsDevice gd, Texture2D stone, Color[,] tex, bool flat, int ox = 0, int oy = 0, float lift = 1.25f)
    {
        var data = new Color[stone.Width * stone.Height];
        stone.GetData(data);
        float most = 1f;
        foreach (var c in data) if (c.A > 0) most = MathF.Max(most, (c.R + c.G + c.B) / 3f);
        var glow = new Color[data.Length];
        bool any = false;
        for (int i = 0; i < data.Length; i++)
        {
            var c = data[i];
            if (c.A == 0) continue;
            float lum = (c.R + c.G + c.B) / 3f;
            if (lum < 40f) continue;   // ink
            int x = i % stone.Width, y = i / stone.Width;
            var a = Tiled(tex, x + ox, (flat ? y * 2 : y) + oy);
            if (IsAmber(a)) { data[i] = new Color(a.R, a.G, a.B, c.A); glow[i] = Color.White; any = true; continue; }
            // The stone's own joints and grain go; how each face catches the light stays. Lifted a little: the texture is near black.
            var lit = Shade(a, lift * (1f - (1f - lum / most) * 0.75f));
            data[i] = new Color(lit.R, lit.G, lit.B, c.A);
        }
        var t = Own(new Texture2D(gd, stone.Width, stone.Height));
        t.SetData(data);
        if (any) { var m = Own(new Texture2D(gd, stone.Width, stone.Height)); m.SetData(glow); _glowMasks[t] = m; }
        return t;
    }

    /// <summary>One pixel of an Oathstone wall's face, laid out as <see cref="StoneWallPixel"/>: a lit top edge over the texture.</summary>
    static Color OathWallPixel(Color[,] tex, int u, int v, float light)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        var c = Tiled(tex, u, v + 5);
        if (IsAmber(c)) return v < WallCap ? Shade(Tiled(tex, u + 7, v + 20) is var s && !IsAmber(s) ? s : OathDark, 1.9f) : c;
        return Shade(c, v == 0 ? 2.1f : v < WallCap ? 1.8f : light * 1.25f);
    }

    /// <summary>A picture made pixel by pixel from an Oathstone texture, its amber marked to glow.</summary>
    Texture2D MakeOath(GraphicsDevice gd, int w, int h, Func<int, int, Color> pixel)
    {
        var t = Make(gd, w, h, pixel);
        var data = new Color[w * h];
        t.GetData(data);
        bool any = false;
        for (int i = 0; i < data.Length; i++) { bool amber = data[i].A > 0 && IsAmber(data[i]); any |= amber; data[i] = amber ? Color.White : Color.Transparent; }
        if (any) { var m = Own(new Texture2D(gd, w, h)); m.SetData(data); _glowMasks[t] = m; }
        return t;
    }

    void BuildOathstoneArt(GraphicsDevice gd)
    {
        const float EastLight = 0.80f;
        for (int v = 0; v < 4; v++)
        {
            var tex = _oathTex[v];
            var set = Oathstones[v] = new StoneSet();
            set.BlockTop = Reoath(gd, PillarTop, tex, flat: true);
            set.BlockWalls = Reoath(gd, PillarWalls, tex, flat: false, oy: 16);
            var (top, edge) = SplitDeck(gd, StonePlatform);
            set.PlatformTop = Reoath(gd, top, tex, flat: true);
            set.PlatformEdge = Reoath(gd, edge, tex, flat: false, oy: 16);
            set.Platform = Reoath(gd, StonePlatform, tex, flat: true);
            for (int k = 0; k < 8; k++) set.Stairs[k] = Reoath(gd, StoneStairs[k], tex, flat: false);
            for (int k = 0; k < 12; k++) set.FloorPieces[k] = Reoath(gd, StoneFloorPieces[k], tex, flat: true);
            set.WallSouthEast = MakeOath(gd, WallRun, WallRise + WallTexH, (x, y) => OathWallPixel(tex, x * 32 / WallRun, y - (int)MathF.Round(WallRise * ((x + 0.5f) / WallRun) - 0.5f), 0.92f));
            set.WallNorthEast = MakeOath(gd, WallRun, WallRise + WallTexH, (x, y) => OathWallPixel(tex, x * 32 / WallRun, y - (int)MathF.Round(WallRise * (1f - (x + 0.5f) / WallRun) - 0.5f), 0.68f));
            set.WallNorth = MakeOath(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
            {
                bool side = x == 0 || x == WallNorthW - 1;
                if (y < WallNorthStep) return Shade(OathDark, side ? 1.3f : y == WallNorthStep - 1 ? 1.8f : 2.1f);
                var c = OathWallPixel(tex, 13 + x, y - WallNorthStep, 0.78f);
                return IsAmber(c) ? c : Shade(c, side ? 0.8f : 1f);
            });
            set.WallEast = MakeOath(gd, EastRun, WallTexH, (x, y) => OathWallPixel(tex, x * 32 / WallRun, y, EastLight));

            ItemId Id(int piece) => (ItemId)((int)ItemId.OathPolishedBlock + v * 6 + piece);
            string name = System.IO.Path.GetFileNameWithoutExtension(OathFiles[v]);
            var stoneIcons = new[] { ItemId.StonePillar, ItemId.StoneWall, ItemId.StonePlatform, ItemId.StoneFloor, ItemId.StoneFloorA, ItemId.StoneStairs };
            var pieces = new[] { "block", "wall", "platform", "floor", "floor_a", "stairs" };
            for (int p = 0; p < 6; p++)
                Icons[Id(p)] = TryLoad($"icon_{name}_{pieces[p]}.png") ?? Reoath(gd, Icons[stoneIcons[p]], tex, flat: false, ox: 3, oy: 2, lift: 1.9f);   // brighter than the piece: an icon sits on a dark panel
        }
    }
}
