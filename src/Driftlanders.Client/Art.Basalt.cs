using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Basalt (Miller, 0.5.1): "Natural version should resemble the basalt columns at the giants causeway... hexagons of
/// various sizes as long as everything lines up smoothly." The ground is one tiling texture of column tops seen from
/// above (art/terrain/basalt.png, PixelLab), laid over the world as Oathstone's is, so the columns run on from tile to
/// tile. A cell's sides are those same columns seen from in front: each pixel along the top's front edge is drawn
/// straight down, so every column and every joint on a side stands under its own top, down a cliff of any height, with
/// a break across a column here and there. The dressed pieces (pillar, wall, platform, floors, stairs) are the stone
/// ones in basalt's dark grey.
/// </summary>
public sealed partial class Art
{
    Color[,] _basaltTex = null!, _basaltFlat = null!;   // the tops with their depth, and as they came (a cell's sides are drawn from these)
    /// <summary>The dressed basalt pieces.</summary>
    public readonly StoneSet Basalt = new();

    static readonly Color BasaltMid = new(72, 74, 82), BasaltJoint = new(23, 24, 28);

    /// <summary>Stands in for the texture when it isn't there: many-sided column tops of mixed sizes, each its own shade, with dark joints.</summary>
    static Color[,] PlainBasalt()
    {
        const int N = 64, Cells = 6;
        var t = new Color[N, N];
        // A point in each square of a grid, pushed about; a pixel belongs to the nearest, and is a joint where two are about as near.
        (float X, float Y) Point(int i, int j)
        {
            int wi = ((i % Cells) + Cells) % Cells, wj = ((j % Cells) + Cells) % Cells;
            float step = N / (float)Cells;
            return ((i + 0.15f + 0.7f * Hash.Unit(301, wi, wj, 1)) * step, (j + 0.15f + 0.7f * Hash.Unit(301, wi, wj, 2)) * step);
        }
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float best = float.MaxValue, next = float.MaxValue; int bi = 0, bj = 0;
                int ci = (int)(x / (N / (float)Cells)), cj = (int)(y / (N / (float)Cells));
                for (int j = cj - 2; j <= cj + 2; j++)
                    for (int i = ci - 2; i <= ci + 2; i++)
                    {
                        var (px, py) = Point(i, j);
                        float d = MathF.Sqrt((px - x) * (px - x) + (py - y) * (py - y));
                        if (d < best) { next = best; best = d; bi = ((i % Cells) + Cells) % Cells; bj = ((j % Cells) + Cells) % Cells; }
                        else if (d < next) next = d;
                    }
                t[x, y] = next - best < 1.1f ? BasaltJoint : Shade(BasaltMid, 0.7f + 0.6f * Hash.Unit(303, bi, bj, 3));
            }
        return t;
    }

    /// <summary>The place among the world-laid textures of basalt's small hex tiles.</summary>
    public const int BasaltTiles = 5, BasaltFloorTiles = 6;

    /// <summary>
    /// Basalt walls and floors (Miller, 0.5.1: "I want both the walls and floors for basalt to be grids of small hex
    /// tiles"): a tiling grid of flat-topped hexagons a third of a ground tile across, each a shade of its own, with dark
    /// joints. Laid over the world as Oathstone's textures are, so the grid runs on from piece to piece.
    /// </summary>
    static Color[,] BasaltHexTiles(bool floor)
    {
        // Columns 8 apart, each second one half a tile down. Up a wall a tile is 8 tall. On the ground it is a third of a
        // ground tile each way (three rows to the 32 texture rows a ground tile is deep), so the grid sits square on the hex grid.
        const int Step = 8;
        int w = floor ? 48 : 64, h = floor ? 32 : 64, rows = floor ? 3 : 8;
        float rowH = h / (float)rows, squash = 9.2376f / rowH, joint = floor ? 1.9f : 1.5f;
        var t = new Color[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                float best = float.MaxValue, next = float.MaxValue; int bi = 0, bj = 0;
                int j0 = (int)(y / rowH);
                for (int i = x / Step - 1; i <= x / Step + 2; i++)
                    for (int j = j0 - 2; j <= j0 + 2; j++)
                    {
                        float cx = i * Step, cy = (j + ((i & 1) != 0 ? 0.5f : 0f)) * rowH;
                        float dx = x + 0.5f - cx, dy = (y + 0.5f - cy) * squash;
                        float d = MathF.Sqrt(dx * dx + dy * dy);
                        if (d < best) { next = best; best = d; bi = ((i % (w / Step)) + w / Step) % (w / Step); bj = ((j % rows) + rows) % rows; }
                        else if (d < next) next = d;
                    }
                t[x, y] = next - best < joint ? new Color(30, 31, 36) : Shade(new Color(70, 72, 80), 0.82f + 0.36f * Hash.Unit(331, bi, bj, floor ? 6 : 4));
            }
        return t;
    }

    /// <summary>
    /// The column tops at slightly different heights (Miller, 0.5.1: "a sense of depth, like the tops of the columns are
    /// at slightly different heights, so some kind of bevel or shadowing effect around the edges of the internal
    /// columns"). Each column between joints is given one of four heights. Where a taller one stands behind a lower one
    /// its front shows as a dark lip in the joint and it throws a shadow on the lower; a column's edge is lit where the
    /// one beyond it to the north or west is lower, and taller columns are a little lighter all over.
    /// </summary>
    static Color[,] WithDepth(Color[,] flat)
    {
        int w = flat.GetLength(0), h = flat.GetLength(1);
        // Which column each pixel is in: fill out from each unvisited pixel of stone, round the texture's edges too.
        var col = new int[w, h];
        var height = new List<int> { 0 };
        var todo = new Stack<(int, int)>();
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                if (col[x, y] != 0 || IsJoint(flat[x, y])) continue;
                int id = height.Count;
                height.Add((int)(Hash.Unit(337, x, y, 8) * 4f));
                col[x, y] = id; todo.Push((x, y));
                while (todo.Count > 0)
                {
                    var (px, py) = todo.Pop();
                    foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                    {
                        int nx = (px + dx + w) % w, ny = (py + dy + h) % h;
                        if (col[nx, ny] == 0 && !IsJoint(flat[nx, ny])) { col[nx, ny] = id; todo.Push((nx, ny)); }
                    }
                }
            }
        // The first other column met within a few pixels one way, or 0.
        int Beyond(int x, int y, int dx, int dy, int reach)
        {
            int me = col[x, y];
            for (int k = 1; k <= reach; k++)
            {
                int c = col[((x + dx * k) % w + w) % w, ((y + dy * k) % h + h) % h];
                if (c != 0 && c != me) return c;
                if (c == me && k > 1) return 0;
            }
            return 0;
        }
        var t = new Color[w, h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int me = col[x, y];
                if (me == 0)
                {
                    // A joint: the front of the column behind it, where that one stands above the one in front.
                    int back = 0, front = 0;
                    for (int k = 1; k <= 4 && back == 0; k++) back = col[x, ((y - k) % h + h) % h];
                    for (int k = 1; k <= 4 && front == 0; k++) front = col[x, (y + k) % h];
                    t[x, y] = back != 0 && front != 0 && height[back] > height[front] ? Shade(flat[x, y], 0.55f) : flat[x, y];
                    continue;
                }
                float light = 0.88f + 0.08f * height[me];
                // Two texture rows are one row on screen, so north and south reach twice as far as west and east.
                int north = Beyond(x, y, 0, -1, 6), west = Beyond(x, y, -1, 0, 3), south = Beyond(x, y, 0, 1, 4), east = Beyond(x, y, 1, 0, 2);
                if (north != 0 && height[north] > height[me]) light *= 0.66f;        // in the taller one's shadow
                else if (west != 0 && height[west] > height[me]) light *= 0.76f;
                else if (north != 0 && height[north] < height[me]) light *= 1.22f;   // its own lit edge
                else if (west != 0 && height[west] < height[me]) light *= 1.14f;
                else if (south != 0 && height[south] < height[me] || east != 0 && height[east] < height[me]) light *= 0.92f;   // rounding off toward the drop
                t[x, y] = Shade(flat[x, y], light);
            }
        return t;
    }

    /// <summary>
    /// The column tops, made to sit on the hex grid (Miller, 0.5.1: "rework the basalt texture to include a couple of
    /// full tile hex columns... a fully tesselating texture"). The texture repeats every six tiles across and three
    /// down, and is laid so a tile's hexagon always falls on the same part of it. Three of those eighteen tiles are one
    /// column each, exactly the tile's hexagon; the rest of the ground is smaller columns of mixed sizes, in the greys
    /// of the PixelLab texture this took the place of.
    /// </summary>
    static Color[,] GridBasalt()
    {
        const int W = Iso.ColW * 6, H = Iso.HexH * 2 * 3;   // 144 x 96: two texture rows to a screen row
        // The tiles that are one column: centres as (q, r) in the repeat, none beside another.
        var whole = new[] { (0, 0), (2, 1), (4, 2) };
        static float Away(float d, int size) { d = ((d % size) + size) % size; return d > size / 2f ? d - size : d; }
        // Which whole tile a point is in (or -1), and how far inside its edge.
        int Whole(float x, float y, out float inside)
        {
            for (int k = 0; k < whole.Length; k++)
            {
                var (q, r) = whole[k];
                float dx = MathF.Abs(Away(x - Iso.ColW * q, W)), dy = MathF.Abs(Away(y - (Iso.HexH * 2 * r + Iso.HexH * q), H));
                inside = MathF.Min(Iso.HexH - dy, (Iso.HexW / 2f - dy / 2f - dx) * 0.894f);
                if (inside > 0f) return k;
            }
            inside = 0f;
            return -1;
        }
        // The smaller columns: a point in each square of a loose grid, pushed about, some left out so their neighbours grow.
        const int Gx = 12, Gy = 8;
        var points = new List<(float X, float Y, int Id)>();
        for (int j = 0; j < Gy; j++)
            for (int i = 0; i < Gx; i++)
            {
                if (Hash.Unit(341, i, j, 1) < 0.22f) continue;
                float x = (i + 0.1f + 0.8f * Hash.Unit(341, i, j, 2)) * W / Gx, y = (j + 0.1f + 0.8f * Hash.Unit(341, i, j, 3)) * H / Gy;
                if (Whole(x, y, out float deep) >= 0 && deep > 2f) continue;
                points.Add((x, y, i + j * Gx));
            }
        // Twice, each point moves to the middle of the ground nearest it: the columns come out many-sided and blunt,
        // not splinters, and those beside a whole tile draw back from its edge.
        for (int pass = 0; pass < 2; pass++)
        {
            var sum = new (float X, float Y, int N)[points.Count];
            for (int y = 0; y < H; y += 2)
                for (int x = 0; x < W; x += 2)
                {
                    if (Whole(x + 0.5f, y + 0.5f, out _) >= 0) continue;
                    int near = 0; float best = float.MaxValue;
                    for (int n = 0; n < points.Count; n++)
                    {
                        float dx = Away(x + 0.5f - points[n].X, W), dy = Away(y + 0.5f - points[n].Y, H), d = dx * dx + dy * dy;
                        if (d < best) { best = d; near = n; }
                    }
                    sum[near] = (sum[near].X + Away(x + 0.5f - points[near].X, W), sum[near].Y + Away(y + 0.5f - points[near].Y, H), sum[near].N + 1);
                }
            for (int n = points.Count - 1; n >= 0; n--)
                if (sum[n].N < 6) points.RemoveAt(n);
                else points[n] = (points[n].X + sum[n].X / sum[n].N, points[n].Y + sum[n].Y / sum[n].N, points[n].Id);
        }
        var shades = new[] { new Color(42, 43, 50), new Color(52, 54, 62), new Color(62, 64, 72), new Color(74, 76, 85), new Color(86, 88, 97) };
        var t = new Color[W, H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float px = x + 0.5f, py = y + 0.5f;
                int k = Whole(px, py, out float inside);
                if (k >= 0) { t[x, y] = inside < 1.3f ? BasaltJoint : shades[2 + k % 3]; continue; }
                float best = float.MaxValue, next = float.MaxValue; int id = 0;
                foreach (var (sx, sy, sid) in points)
                {
                    float dx = Away(px - sx, W), dy = Away(py - sy, H), d = MathF.Sqrt(dx * dx + dy * dy);
                    if (d < best) { next = best; best = d; id = sid; }
                    else if (d < next) next = d;
                }
                t[x, y] = next - best < 1.4f ? BasaltJoint : shades[(int)(Hash.Unit(343, id, 0, 5) * shades.Length)];
            }
        return t;
    }

    // ---- Ore in marble and basalt (Miller, 0.5.1: "variants for the ores... to make them blend in better with the
    // other stone types"). Only the ore itself, to lay over the top and sides of the rock it lies in: the same lumps, in
    // the same places, as ore in plain stone shows.

    readonly Dictionary<(TileKind, int), Texture2D> _oreOver = new();

    public Texture2D OreTop(TileKind ore, int variant) => _oreOver.TryGetValue((ore, variant), out var t) ? t : _oreOver[(ore, variant)] =
        Make(_gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y)) return Color.Transparent;
            float r = Hash.Unit(variant * 31 + (int)ore, x, y, 77), blob = Hash.Unit(variant * 31 + (int)ore, x / 2, y / 2, 78);
            return ore == TileKind.IncendiumOre ? blob < 0.2f ? (r < 0.5f ? IncendiumCore : IncendiumHot) : Color.Transparent
                : blob < 0.22f ? (r < 0.5f ? FeroRust : FeroDark) : Color.Transparent;
        });

    public Texture2D OreSides(TileKind ore) => _oreOver.TryGetValue((ore, -1), out var t) ? t : _oreOver[(ore, -1)] =
        Make(_gd, Iso.HexW, Iso.HexW / 4 + LevelPx, (x, y) =>
        {
            int ry = y - WallTop(x, Iso.HexW), salt = (int)ore * 2;
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            float n = Hash.Unit(salt, x, y, 31), blob = Hash.Unit(salt, x / 2, ry / 2, 41);
            if (ore == TileKind.IncendiumOre) return blob < 0.24f ? (n < 0.4f ? IncendiumCore : IncendiumHot) : Color.Transparent;
            return blob < 0.26f ? Shade(n < 0.5f ? FeroRust : FeroDark, FaceLight[WallFace(x, Iso.HexW)]) : Color.Transparent;
        });

    static bool IsJoint(Color c) => c.R + c.G + c.B < 120;

    /// <summary>The bottom row of the hex in column x of a tile's top: where its front edge is.</summary>
    static int FrontEdge(int x)
    {
        int y = Iso.HexH - 1;
        while (y > 0 && !InHex(x, y)) y--;
        return y;
    }

    Color BasaltTopPixel(int x, int y, int ox, int oy) => Tiled(_basaltTex, x + ox, y * 2 + oy);

    /// <summary>
    /// One level of the three front sides of a cell of basalt whose top takes the texture from (ox, oy): the columns of
    /// its front edge, drawn straight down. <paramref name="height"/> is how far down the world the picture's first row
    /// is, so a break across a column falls at the same height whichever cell draws it.
    /// </summary>
    Texture2D MakeBasaltSides(GraphicsDevice gd, int ox, int oy, int height)
    {
        const int W = Iso.HexW, Every = 48;
        var edge = new Color[W];
        var run = new int[W];
        for (int x = 0; x < W; x++) edge[x] = Tiled(_basaltFlat, x + ox, FrontEdge(x) * 2 + oy);
        // Each column between two joints breaks across at heights of its own.
        for (int x = 0, start = 0; x < W; x++)
        {
            if (IsJoint(edge[x])) { start = x + 1; run[x] = -1; continue; }
            run[x] = (int)(Hash.Mix(311, start + ox, oy, 5) & 0xFFFF);
        }
        return Make(gd, W, W / 4 + LevelPx, (x, y) =>
        {
            int row = y - WallTop(x, W);
            if (row < 0 || row >= LevelPx) return Color.Transparent;
            float light = FaceLight[WallFace(x, W)] + 0.1f;
            var c = edge[x];
            if (run[x] < 0) return Shade(c, light);
            int h = ((row + height) % Every + Every) % Every, at = run[x] % Every, second = (run[x] / Every) % Every;
            if (h == at || (run[x] & 1) == 0 && h == second) return Shade(BasaltJoint, 1.2f * light);   // a break across the column
            if (h == (at + 1) % Every) return Shade(c, light * 1.12f);                                   // and the lit lip under it
            return Shade(c, light * 0.92f);
        });
    }

    readonly Dictionary<(int Ox, int Oy, int H), Texture2D> _basaltAt = new();

    /// <summary>The top of a tile of basalt in the hex centred at <paramref name="c"/> on screen, and one level of its sides.</summary>
    public Texture2D BasaltTop(Vector2 c)
    {
        int ox = Wrap(c.X - Iso.HexW / 2, _basaltTex.GetLength(0)), oy = Wrap((c.Y - Iso.HexH / 2) * 2, _basaltTex.GetLength(1));
        return _basaltAt.TryGetValue((ox, oy, -1), out var t) ? t
            : _basaltAt[(ox, oy, -1)] = Make(_gd, Iso.HexW, Iso.HexH, (x, y) => InHex(x, y) ? BasaltTopPixel(x, y, ox, oy) : Color.Transparent);
    }

    public Texture2D BasaltSides(Vector2 c, int level)
    {
        int ox = Wrap(c.X - Iso.HexW / 2, _basaltTex.GetLength(0)), oy = Wrap((c.Y - Iso.HexH / 2) * 2, _basaltTex.GetLength(1));
        int h = Wrap(-(level + 1) * LevelPx, 48);
        return _basaltAt.TryGetValue((ox, oy, h), out var t) ? t : _basaltAt[(ox, oy, h)] = MakeBasaltSides(_gd, ox, oy, h);
    }

    /// <summary>A stone colour as dark basalt of about the same light and shade.</summary>
    static Color BasaltOf(Color c)
    {
        if (c.A == 0) return Color.Transparent;
        if (c == Ink) return c;
        float a = c.A / 255f;
        float l = (0.30f * c.R + 0.59f * c.G + 0.11f * c.B) / 255f / a;   // stone runs about 0.15 to 0.85
        float g = Math.Clamp(34f + l * 78f, 30f, 110f);
        return new Color((byte)(g - 2), (byte)g, (byte)(g + 8)) * a;
    }

    Texture2D Rebasalt(GraphicsDevice gd, Texture2D stone, float lift = 1f)
    {
        var data = new Color[stone.Width * stone.Height];
        stone.GetData(data);
        for (int i = 0; i < data.Length; i++) { var b = BasaltOf(data[i]); data[i] = lift == 1f || b.A == 0 || data[i] == Ink ? b : Shade(b, lift); }
        var t = Own(new Texture2D(gd, stone.Width, stone.Height));
        t.SetData(data);
        return t;
    }

    void BuildBasaltArt(GraphicsDevice gd)
    {
        var b = Basalt;
        b.BlockTop = TryLoad("block_basalt_pillar_top.png") ?? Rebasalt(gd, PillarTop);
        b.BlockWalls = TryLoad("block_basalt_pillar.png") ?? Rebasalt(gd, PillarWalls);
        b.Platform = TryLoad("block_basalt_platform.png") ?? Rebasalt(gd, StonePlatform);
        (b.PlatformTop, b.PlatformEdge) = SplitDeck(gd, b.Platform);
        for (int k = 0; k < 8; k++) b.Stairs[k] = Rebasalt(gd, StoneStairs[k]);
        var tiles = _oathTex[BasaltTiles - 1];
        for (int k = 0; k < 12; k++) b.FloorPieces[k] = Reoath(gd, StoneFloorPieces[k], _oathTex[BasaltFloorTiles - 1], flat: true, lift: 1.1f);
        b.WallSouthEast = Rebasalt(gd, StoneWallSouthEast);
        b.WallNorthEast = Rebasalt(gd, StoneWallNorthEast);
        b.WallNorth = Rebasalt(gd, StoneWallNorth);
        b.WallEast = Rebasalt(gd, StoneWallEast);
        foreach (var (stone, basalt, file) in new[]
        {
            (ItemId.StonePillar, ItemId.BasaltPillar, "icon_basalt_pillar.png"), (ItemId.StoneBrick, ItemId.BasaltBrick, "icon_basalt_brick.png"),
            (ItemId.StonePlatform, ItemId.BasaltPlatform, "icon_basalt_platform.png"), (ItemId.StoneFloor, ItemId.BasaltFloor, "icon_basalt_floor.png"), (ItemId.StoneFloorA, ItemId.BasaltFloorA, "icon_basalt_floor_a.png"),
            (ItemId.StoneWall, ItemId.BasaltWall, "icon_basalt_wall.png"), (ItemId.StoneStairs, ItemId.BasaltStairs, "icon_basalt_stairs.png"),
        })
            Icons[basalt] = TryLoad(file) ?? Rebasalt(gd, Icons[stone], 1.35f);   // lifted: an icon sits on a dark panel
        // The wall and the floors show their hex tiles on their icons too.
        foreach (var (stone, basalt, file) in new[] { (ItemId.StoneWall, ItemId.BasaltWall, "icon_basalt_wall.png"), (ItemId.StoneFloor, ItemId.BasaltFloor, "icon_basalt_floor.png"), (ItemId.StoneFloorA, ItemId.BasaltFloorA, "icon_basalt_floor_a.png") })
            Icons[basalt] = TryLoad(file) ?? Reoath(gd, Icons[stone], tiles, flat: false, lift: 1.5f);
        if (TryLoad("icon_basalt_rail_stairs.png") is { } railIcon) Icons[ItemId.BasaltRailStairs] = railIcon;
        else
        {
            var steps = new Color[16 * 16];
            Icons[ItemId.BasaltStairs].GetData(steps);
            Icons[ItemId.BasaltRailStairs] = Make(gd, 16, 16, (x, y) => RailIconPixel(x, y) ?? steps[y * 16 + x]);   // basalt steps, oak rails
        }
    }
}
