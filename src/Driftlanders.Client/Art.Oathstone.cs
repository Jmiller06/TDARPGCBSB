using System;
using System.Collections.Generic;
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
    Texture2D Reoath(GraphicsDevice gd, Texture2D stone, Color[,] tex, bool flat, int ox = 0, int oy = 0, float lift = 1.25f, bool hexSides = false)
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
            // The three sides of a hex block (hexSides): each column's rows start where its side does, so courses follow the block's edges.
            var a = Tiled(tex, x + ox, (flat ? y * 2 : hexSides ? y - WallTop(x, stone.Width) : y) + oy);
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
    static Color OathWallPixel(Color[,] tex, int u, int v, float light, int oy = 5)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        var c = Tiled(tex, u, v + oy);
        if (IsAmber(c)) return v < WallCap ? Shade(Tiled(tex, u + 7, v + oy + 15) is var s && !IsAmber(s) ? s : OathDark, 1.9f) : c;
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

    // ---- Lined up from block to block (Miller, 0.5.1: "I'd really like the textures to line up so that the blocks all
    // tesselate well"). The texture is laid over the world, not over each piece: across the ground one texture pixel to a
    // screen pixel and two rows to a screen row, up a side one to one with height. A piece takes the part of it under
    // where it stands, so a pattern runs on unbroken from a tile to its neighbour, onto a floor or platform beside it,
    // and up a wall from one level to the next. The pictures are made as they are first asked for and kept.

    readonly Dictionary<(Texture2D? Shape, int Finish, int Mode, int Ox, int Oy), Texture2D> _oathAt = new();

    static int Wrap(float v, int size) => (((int)MathF.Floor(v) % size) + size) % size;

    Texture2D OathAt(Texture2D? shape, int finish, int mode, float x, float y, Func<int, int, Texture2D> make)
    {
        var tex = _oathTex[finish - 1];
        int ox = Wrap(x, tex.GetLength(0)), oy = Wrap(y, tex.GetLength(1));
        var key = (shape, finish, mode, ox, oy);
        return _oathAt.TryGetValue(key, out var t) ? t : _oathAt[key] = make(ox, oy);
    }

    /// <summary>A piece that lies flat (a floor slice, a platform's top, a block's top) in a finish: <paramref name="at"/> is where its picture's top-left is on the ground, on screen with no height taken off.</summary>
    public Texture2D OathFlat(Texture2D shape, int finish, Vector2 at) =>
        OathAt(shape, finish, 1, at.X, at.Y * 2, (ox, oy) => Reoath(_gd, shape, _oathTex[finish - 1], flat: true, ox, oy));

    /// <summary>A piece that stands up (a block's sides, a platform's edge, a stair block) in a finish: its picture's left edge is at screen <paramref name="x"/>, its foot at <paramref name="level"/>.</summary>
    public Texture2D OathUpright(Texture2D shape, int finish, float x, int level, bool hexSides = false) =>
        OathAt(shape, finish, hexSides ? 2 : 3, x, -(level + 1) * LevelPx, (ox, oy) => Reoath(_gd, shape, _oathTex[finish - 1], flat: false, ox, oy, hexSides: hexSides));

    /// <summary>The top of a tile of Oathstone ground in the hex centred at <paramref name="c"/> on screen.</summary>
    public Texture2D OathTop(TileKind kind, Vector2 c) =>
        OathAt(null, kind.Oath(), 4, c.X - Iso.HexW / 2, (c.Y - Iso.HexH / 2) * 2, (ox, oy) => MakeOath(_gd, Iso.HexW, Iso.HexH, (x, y) => !InHex(x, y) ? Color.Transparent
            : OathGround(kind, x + ox, y * 2 + oy, 1.5f)));   // the top catches the light: clearly brighter than any side

    /// <summary>One level of the three front sides of a cell of Oathstone ground there, laid out as <see cref="CellWalls"/>.</summary>
    public Texture2D OathSides(TileKind kind, Vector2 c, int level) =>
        OathAt(null, kind.Oath(), 5, c.X - Iso.HexW / 2, -(level + 1) * LevelPx, (ox, oy) => MakeOath(_gd, Iso.HexW, Iso.HexW / 4 + LevelPx, (x, y) =>
        {
            int row = y - WallTop(x, Iso.HexW);
            return row < 0 || row >= LevelPx ? Color.Transparent : OathGround(kind, x + ox, row + oy, FaceLight[WallFace(x, Iso.HexW)] + 0.12f);
        }));

    /// <summary>
    /// A wall section of a finish, laid out as an Oak Wall's pictures: <paramref name="dir"/> 0 down to the south-east,
    /// 1 up to the north-east, 2 north (end on), 3 due east. Its picture's left edge is at screen <paramref name="x"/>.
    /// </summary>
    public Texture2D OathWall(int finish, int dir, float x, int level)
    {
        var tex = _oathTex[finish - 1];
        // A face's first row under its cap is the top of its level, as a cell's side's first row is.
        return OathAt(null, finish, 10 + dir, x, -(level + 1) * LevelPx - WallCap, (ox, oy) => dir switch
        {
            0 => MakeOath(_gd, WallRun, WallRise + WallTexH, (px, py) => OathWallPixel(tex, px + ox, py - (int)MathF.Round(WallRise * ((px + 0.5f) / WallRun) - 0.5f), 0.92f, oy)),
            1 => MakeOath(_gd, WallRun, WallRise + WallTexH, (px, py) => OathWallPixel(tex, px + ox, py - (int)MathF.Round(WallRise * (1f - (px + 0.5f) / WallRun) - 0.5f), 0.68f, oy)),
            2 => MakeOath(_gd, WallNorthW, WallNorthStep + WallTexH, (px, py) =>
            {
                bool side = px == 0 || px == WallNorthW - 1;
                if (py < WallNorthStep) return Shade(OathDark, side ? 1.3f : py == WallNorthStep - 1 ? 1.8f : 2.1f);
                var c = OathWallPixel(tex, px + ox, py - WallNorthStep, 0.78f, oy);
                return IsAmber(c) ? c : Shade(c, side ? 0.8f : 1f);
            }),
            _ => MakeOath(_gd, EastRun, WallTexH, (px, py) => OathWallPixel(tex, px + ox, py, 0.80f, oy)),
        });
    }

    /// <summary>The sides and top of a solid block standing in the hex centred at <paramref name="c"/> on screen: an Oathstone one takes its part of the texture from there.</summary>
    public (Texture2D Walls, Texture2D Top) SolidBlockLook(BlockKind kind, Vector2 c, int level) =>
        BlockCatalog.Find(kind)?.Material is { Oath: > 0 } oath
            ? (OathUpright(PillarWalls, oath.Oath, c.X - LogW / 2, level, hexSides: true), OathFlat(PillarTop, oath.Oath, new Vector2(c.X - LogW / 2, c.Y - LogH / 2)))
            : SolidBlockLook(kind);

    /// <summary>Floor piece <paramref name="piece"/> (0 to 11) of a make, on the tile centred at <paramref name="c"/> on screen.</summary>
    public Texture2D FloorPiece(BuildMaterial made, int piece, Vector2 c) =>
        made.Oath > 0 ? OathFlat(StoneFloorPieces[piece], made.Oath, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2)) : FloorPiecesOf(made)[piece];

    /// <summary>The top of a tile of ground in the hex centred at <paramref name="c"/>, and one level of its sides.</summary>
    public Texture2D TopOf(TileKind kind, int variant, Vector2 c) => kind.Oath() > 0 ? OathTop(kind, c) : Tops[(int)kind, variant];
    public Texture2D SidesOf(TileKind kind, Vector2 c, int level) => kind.Oath() > 0 ? OathSides(kind, c, level) : CellWalls[(int)kind];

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
            set.WallSouthEast = MakeOath(gd, WallRun, WallRise + WallTexH, (x, y) => OathWallPixel(tex, x, y - (int)MathF.Round(WallRise * ((x + 0.5f) / WallRun) - 0.5f), 0.92f));
            set.WallNorthEast = MakeOath(gd, WallRun, WallRise + WallTexH, (x, y) => OathWallPixel(tex, x, y - (int)MathF.Round(WallRise * (1f - (x + 0.5f) / WallRun) - 0.5f), 0.68f));
            set.WallNorth = MakeOath(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
            {
                bool side = x == 0 || x == WallNorthW - 1;
                if (y < WallNorthStep) return Shade(OathDark, side ? 1.3f : y == WallNorthStep - 1 ? 1.8f : 2.1f);
                var c = OathWallPixel(tex, 13 + x, y - WallNorthStep, 0.78f);
                return IsAmber(c) ? c : Shade(c, side ? 0.8f : 1f);
            });
            set.WallEast = MakeOath(gd, EastRun, WallTexH, (x, y) => OathWallPixel(tex, x, y, EastLight));

            ItemId Id(int piece) => (ItemId)((int)ItemId.OathPolishedBlock + v * 6 + piece);
            string name = System.IO.Path.GetFileNameWithoutExtension(OathFiles[v]);
            var stoneIcons = new[] { ItemId.StonePillar, ItemId.StoneWall, ItemId.StonePlatform, ItemId.StoneFloor, ItemId.StoneFloorA, ItemId.StoneStairs };
            var pieces = new[] { "block", "wall", "platform", "floor", "floor_a", "stairs" };
            for (int p = 0; p < 6; p++)
                Icons[Id(p)] = TryLoad($"icon_{name}_{pieces[p]}.png") ?? Reoath(gd, Icons[stoneIcons[p]], tex, flat: false, ox: 3, oy: 2, lift: 1.9f);   // brighter than the piece: an icon sits on a dark panel
        }
    }
}
