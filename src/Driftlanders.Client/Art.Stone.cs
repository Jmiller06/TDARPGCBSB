using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// 0.2.4 stonework art: Stone Pillar, Platform, Floor, Stair Block and Wall, the Masonry Slab and the Stone Kiln, and
/// the icons of what the kiln makes. The pieces shaped like an oak one are that picture turned to stone; the wall has
/// its own brick pattern; the two stations are little models like the other furniture. All placeholders drawn in code.
/// </summary>
public sealed partial class Art
{
    public Texture2D PillarTop = null!, PillarWalls = null!, StonePlatform = null!;
    /// <summary>A platform's picture in two: the hex that lies on the floor, and the edge that hangs under it (for the draw order).</summary>
    public Texture2D PlatformTop = null!, PlatformEdge = null!, StonePlatformTop = null!, StonePlatformEdge = null!;

    Texture2D[] SplitDeckParts(GraphicsDevice gd, Texture2D deck)
    {
        var px = new Color[deck.Width * deck.Height];
        deck.GetData(px);
        var hex = new Color[Iso.HexW * Iso.HexH];
        Texture2D? tile = null;
        foreach (var t in Tops) if (t != null) { tile = t; break; }
        tile!.GetData(hex);
        var top = new Color[px.Length];
        var edge = new Color[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            int x = i % deck.Width, y = i / deck.Width;
            bool inHex = x < Iso.HexW && y < Iso.HexH && hex[y * Iso.HexW + x].A > 0;
            (inHex ? top : edge)[i] = px[i];
        }
        var a = new Texture2D(gd, deck.Width, deck.Height); a.SetData(top);
        var b = new Texture2D(gd, deck.Width, deck.Height); b.SetData(edge);
        return new[] { a, b };
    }

    (Texture2D Top, Texture2D Edge) SplitDeck(GraphicsDevice gd, Texture2D deck) { var p = SplitDeckParts(gd, deck); return (p[0], p[1]); }
    public Texture2D[] StoneStairs = new Texture2D[8], StoneFloorPieces = new Texture2D[12];
    /// <summary>A Stone Wall, laid out like an Oak Wall's three pictures.</summary>
    public Texture2D StoneWallSouthEast = null!, StoneWallNorthEast = null!, StoneWallNorth = null!;
    /// <summary>A Masonry Slab for each axis, laid out like the cots.</summary>
    public readonly Texture2D[] MasonrySlabs = new Texture2D[4];
    /// <summary>The Stone Kiln cold and burning: the same from every side.</summary>
    public Texture2D Kiln = null!, KilnLit = null!;
    /// <summary>A soft round puff of smoke, white: tint it.</summary>
    public Texture2D Smoke = null!;

    // ---- Marble (Miller, 0.3.3): the stone pieces again, white with grey veins.
    public Texture2D MarblePillarTop = null!, MarblePillarWalls = null!, MarblePlatform = null!, MarblePlatformTop = null!, MarblePlatformEdge = null!;
    public Texture2D[] MarbleStairs = new Texture2D[8], MarbleFloorPieces = new Texture2D[12];
    public Texture2D MarbleWallSouthEast = null!, MarbleWallNorthEast = null!, MarbleWallNorth = null!, MarbleWallEast = null!;

    static readonly Color MarbleWhite = new(232, 230, 224), MarbleVeinColor = new(168, 170, 182);

    /// <summary>Aetherite (0.4.2): marble a shade cooler, with pale blue veins and finer gold ones.</summary>
    static readonly Color AetheriteWhite = new(228, 232, 236), AetheriteBlue = new(150, 196, 236), AetheriteGold = new(222, 182, 72);

    /// <summary>
    /// Aetherite's veins (Miller, 0.4.2: "less straight and more veiny") for a picture <paramref name="w"/> by
    /// <paramref name="h"/>: 0 none, 1 blue, 2 gold at each pixel. Each vein is walked across the picture a column at a
    /// time, drifting up or down as smooth noise pushes it, so it wanders and kinks like a crack in marble, never a
    /// straight rule; now and then a short branch splits off it. The blue veins are the main ones, the gold fewer and shorter.
    /// </summary>
    static byte[,] AetheriteVeins(int w, int h, int seed)
    {
        var mask = new byte[w, h];
        void Walk(int x0, int len, float y, float slope, byte color, int salt, bool branches)
        {
            int prev = (int)MathF.Round(y);
            for (int x = x0; x < Math.Min(w, x0 + len); x++)
            {
                float push = (Driftlanders.Core.World.ValueNoise.Fbm(seed * 31 + salt, x / 5f, salt * 0.37f, 2) - 0.5f) * 2.2f;
                y += slope + push;
                int row = (int)MathF.Round(y);
                // Join a jump of more than a pixel with a short run down the column, so the line never breaks.
                for (int r = Math.Min(prev, row); r <= Math.Max(prev, row); r++)
                    if (r >= 0 && r < h && (r == row || r != prev)) mask[x, r] = color;
                prev = row;
                if (branches && Hash.Unit(seed, x, salt, 71) < 0.07f)
                    Walk(x + 1, 4 + (int)(Hash.Unit(seed, x, salt, 72) * 6f), y, -slope * 0.8f + (Hash.Unit(seed, x, salt, 73) - 0.5f), color, salt + 50 + x, false);
            }
        }
        int blues = 2, golds = 1 + (int)(Hash.Unit(seed, 0, 0, 74) * 2f);
        for (int i = 0; i < blues; i++)
            Walk(0, w, Hash.Unit(seed, i, 1, 75) * h * 1.2f - h * 0.1f, (Hash.Unit(seed, i, 2, 76) - 0.5f) * 0.9f, 1, i * 7 + 1, true);
        for (int i = 0; i < golds; i++)
        {
            int start = (int)(Hash.Unit(seed, i, 3, 77) * w * 0.5f);
            Walk(start, w / 3 + (int)(Hash.Unit(seed, i, 4, 78) * w * 0.6f), Hash.Unit(seed, i, 5, 79) * h, (Hash.Unit(seed, i, 6, 80) - 0.5f) * 1.1f, 2, i * 7 + 100, false);
        }
        return mask;
    }

    /// <summary>The Aetherite texture (art/terrain/aetherite.png, PixelLab, 0.4.2), tiled; drawn tiles sample it.</summary>
    Color[,]? _aetheriteStone;

    Color AetheriteStone(int x, int y)
    {
        var t = _aetheriteStone!;
        int w = t.GetLength(0), h = t.GetLength(1);
        var c = t[((x % w) + w) % w, ((y % h) + h) % h];
        return new Color(c.R, c.G, c.B);
    }

    static Color AetheriteAt(byte[,] veins, int x, int y, Color plain) =>
        x < 0 || y < 0 || x >= veins.GetLength(0) || y >= veins.GetLength(1) ? plain : veins[x, y] switch { 1 => AetheriteBlue, 2 => AetheriteGold, _ => plain };

    /// <summary>A thin grey vein wandering across the marble at a slant.</summary>
    static bool MarbleVein(int x, int y)
    {
        int wobble = (int)(Hash.Unit(91, (x + y) / 5, 0, 7) * 3f);
        return (x * 2 + y + wobble) % 19 == 0;
    }

    /// <summary>A stone colour as white marble of about the same brightness, with veins (pixel position for the veins).</summary>
    static Color MarbleOf(Color c, int x, int y)
    {
        if (c.A == 0) return Color.Transparent;
        if (c == Ink) return c;
        float a = c.A / 255f;
        float l = (0.30f * c.R + 0.59f * c.G + 0.11f * c.B) / 255f / a;   // stone runs about 0.15 to 0.85
        float g = Math.Clamp(150f + l * 110f, 120f, 250f);
        var m = new Color((byte)g, (byte)(g - 2), (byte)(g - 7));
        if (l > 0.35f && MarbleVein(x, y)) m = Shade(MarbleVeinColor, 0.6f + l * 0.5f);
        return m * a;
    }

    /// <summary>A stone picture turned to marble.</summary>
    Texture2D Remarble(GraphicsDevice gd, Texture2D stone)
    {
        var data = new Color[stone.Width * stone.Height];
        stone.GetData(data);
        for (int i = 0; i < data.Length; i++) data[i] = MarbleOf(data[i], i % stone.Width, i / stone.Width);
        var t = new Texture2D(gd, stone.Width, stone.Height);
        t.SetData(data);
        return t;
    }

    public Texture2D AetheritePillarTop = null!, AetheritePillarWalls = null!;

    /// <summary>
    /// The Aetherite Pillar (Miller, 0.4.2): the stone pillar's shape and light, in the Aetherite stone, its sides cut
    /// with Grecian flutes: a shadowed groove every few pixels with a lit edge beside it.
    /// </summary>
    void BuildAetheriteArt(GraphicsDevice gd)
    {
        AetheritePillarTop = TryLoad("block_aetherite_pillar_top.png") ?? Reaetherite(gd, PillarTop, fluted: false);
        AetheritePillarWalls = TryLoad("block_aetherite_pillar.png") ?? Reaetherite(gd, PillarWalls, fluted: true);
        Icons[ItemId.AetheritePillar] = TryLoad("icon_aetherite_pillar.png") ?? Reaetherite(gd, Icons[ItemId.StonePillar], fluted: true, icon: true);
    }

    /// <summary>Flutes run every <see cref="FluteStep"/> pixels: one in shadow, the next catching the light.</summary>
    const int FluteStep = 3;

    Texture2D Reaetherite(GraphicsDevice gd, Texture2D stone, bool fluted, bool icon = false)
    {
        var data = new Color[stone.Width * stone.Height];
        stone.GetData(data);
        // How lit each pixel is: its brightness against the brightest of the picture (outlines stay as they are).
        float most = 1f;
        foreach (var c in data) if (c.A > 0) most = MathF.Max(most, (c.R + c.G + c.B) / 3f);
        for (int i = 0; i < data.Length; i++)
        {
            var c = data[i];
            if (c.A == 0) continue;
            float lum = (c.R + c.G + c.B) / 3f;
            if (lum < 48f) continue;   // ink
            int x = i % stone.Width, y = i / stone.Width;
            var a = _aetheriteStone != null ? AetheriteStone(x + 19, y + 27) : AetheriteWhite;
            bool vein = a.R < 215 || a.B < 215;
            // The stone pillar is lit softly; Aetherite is polished, so its round is drawn with more contrast.
            float light = MathF.Min(1.06f, 1f - (1f - lum / most) * 1.6f);
            if (vein) light = MathF.Max(light, 0.85f);   // the blue and gold keep their colour into the shade
            if (fluted && !(icon && y < 5))
            {
                int f = (x + 1) % FluteStep;
                if (f == 0) light *= 0.7f;
                else if (f == 1) light *= 1.06f;
            }
            var lit = Shade(a, light);
            data[i] = new Color(lit.R, lit.G, lit.B, c.A);
        }
        var t = new Texture2D(gd, stone.Width, stone.Height);
        t.SetData(data);
        return t;
    }

    void BuildMarbleArt(GraphicsDevice gd)
    {
        MarblePillarTop = TryLoad("block_marble_pillar_top.png") ?? Remarble(gd, PillarTop);
        MarblePillarWalls = TryLoad("block_marble_pillar.png") ?? Remarble(gd, PillarWalls);
        MarblePlatform = TryLoad("block_marble_platform.png") ?? Remarble(gd, StonePlatform);
        (MarblePlatformTop, MarblePlatformEdge) = SplitDeck(gd, MarblePlatform);
        for (int k = 0; k < 8; k++) MarbleStairs[k] = Remarble(gd, StoneStairs[k]);
        for (int k = 0; k < 12; k++) MarbleFloorPieces[k] = Remarble(gd, StoneFloorPieces[k]);
        MarbleWallSouthEast = Remarble(gd, StoneWallSouthEast);
        MarbleWallNorthEast = Remarble(gd, StoneWallNorthEast);
        MarbleWallNorth = Remarble(gd, StoneWallNorth);
        MarbleWallEast = Remarble(gd, StoneWallEast);
        foreach (var (stone, marble, file) in new[]
        {
            (ItemId.StonePillar, ItemId.MarblePillar, "icon_marble_pillar.png"), (ItemId.StoneBrick, ItemId.MarbleBrick, "icon_marble_brick.png"),
            (ItemId.StonePlatform, ItemId.MarblePlatform, "icon_marble_platform.png"), (ItemId.StoneFloor, ItemId.MarbleFloor, "icon_marble_floor.png"), (ItemId.StoneFloorA, ItemId.MarbleFloorA, "icon_marble_floor_a.png"),
            (ItemId.StoneWall, ItemId.MarbleWall, "icon_marble_wall.png"), (ItemId.StoneStairs, ItemId.MarbleStairs, "icon_marble_stairs.png"),
        })
            Icons[marble] = TryLoad(file) ?? Remarble(gd, Icons[stone]);
        if (TryLoad("icon_marble_rail_stairs.png") is { } railIcon) Icons[ItemId.MarbleRailStairs] = railIcon;
        else
        {
            var steps = new Color[16 * 16];
            Icons[ItemId.MarbleStairs].GetData(steps);
            Icons[ItemId.MarbleRailStairs] = Make(gd, 16, 16, (x, y) => RailIconPixel(x, y) ?? steps[y * 16 + x]);   // marble steps, oak rails
        }
    }

    void DisposeMarbleArt()
    {
        AetheritePillarTop.Dispose(); AetheritePillarWalls.Dispose();
        MarblePillarTop.Dispose(); MarblePillarWalls.Dispose(); MarblePlatform.Dispose(); MarblePlatformTop.Dispose(); MarblePlatformEdge.Dispose();
        MarbleWallSouthEast.Dispose(); MarbleWallNorthEast.Dispose(); MarbleWallNorth.Dispose(); MarbleWallEast.Dispose();
        foreach (var t in MarbleStairs) t.Dispose();
        foreach (var t in MarbleFloorPieces) t.Dispose();
    }

    /// <summary>A wood colour as smooth grey stone of the same brightness.</summary>
    static Color StoneOf(Color c, float contrast = 1f)
    {
        if (c.A == 0) return Color.Transparent;
        if (c == Ink) return c;
        float a = c.A / 255f;
        float l = (0.30f * c.R + 0.59f * c.G + 0.11f * c.B) / 255f / a;
        float g = Math.Clamp(150f + (l - 0.68f) * 190f * contrast, 40f, 216f);
        return new Color((byte)(g - 3), (byte)g, (byte)Math.Min(255f, g + 7)) * a;
    }

    Texture2D Restone(GraphicsDevice gd, Texture2D wood, float contrast = 1f)
    {
        var data = new Color[wood.Width * wood.Height];
        wood.GetData(data);
        for (int i = 0; i < data.Length; i++) data[i] = StoneOf(data[i], contrast);
        var t = new Texture2D(gd, wood.Width, wood.Height);
        t.SetData(data);
        return t;
    }

    static readonly Color BrickLight = new(184, 188, 198), BrickMid = new(148, 152, 164), BrickDark = new(118, 122, 134), Mortar = new(78, 80, 92);

    /// <summary>One pixel of a Stone Wall's face: a lit top edge over two courses of big bricks (Miller, 0.2.4: two layers, not three), the lower half a brick along from the upper.</summary>
    static Color StoneWallPixel(int u, int v, float light)
    {
        if (v < 0 || v >= WallTexH) return Color.Transparent;
        if (v < WallCap) return v == 0 ? new Color(214, 218, 226) : BrickLight;
        int high = (WallTexH - WallCap + 1) / 2, wide = high * 2;
        int f = v - WallCap, course = Math.Min(f / high, 1), row = f - course * high, along = u + course * high;
        Color c;
        if ((course == 0 && row == high - 1) || along % wide == 0) c = Mortar;
        else
        {
            c = Shade(BrickMid, 0.9f + 0.2f * Hash.Unit(17, along / wide, course, 41));
            if (row == 0) c = Shade(c, 1.1f);
            else if (row >= high - 2 + course) c = Shade(c, 0.92f);
        }
        return Shade(c, light);
    }

    void BuildStoneArt(GraphicsDevice gd)
    {
        PillarTop = TryLoad("block_stone_pillar_top.png") ?? Restone(gd, BeamTop, 0.35f);
        PillarWalls = TryLoad("block_stone_pillar.png") ?? Restone(gd, BeamWalls, 0.45f);
        StonePlatform = TryLoad("block_stone_platform.png") ?? Restone(gd, Platform, 0.8f);
        (PlatformTop, PlatformEdge) = SplitDeck(gd, Platform);
        (StonePlatformTop, StonePlatformEdge) = SplitDeck(gd, StonePlatform);
        for (int k = 0; k < 8; k++) StoneStairs[k] = Restone(gd, Stairs[k], 0.8f);
        for (int k = 0; k < 12; k++) StoneFloorPieces[k] = Restone(gd, FloorPieces[k], 0.8f);
        StoneWallSouthEast = Make(gd, WallRun, WallRise + WallTexH, (x, y) => StoneWallPixel(x * 32 / WallRun, y - (int)MathF.Round(WallRise * ((x + 0.5f) / WallRun) - 0.5f), 0.92f));
        StoneWallNorthEast = Make(gd, WallRun, WallRise + WallTexH, (x, y) => StoneWallPixel(x * 32 / WallRun, y - (int)MathF.Round(WallRise * (1f - (x + 0.5f) / WallRun) - 0.5f), 0.68f));
        StoneWallNorth = Make(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
        {
            bool side = x == 0 || x == WallNorthW - 1;
            if (y < WallNorthStep) return side ? BrickDark : y == WallNorthStep - 1 ? BrickLight : new Color(214, 218, 226);
            return Shade(StoneWallPixel(13 + x, y - WallNorthStep, 0.78f), side ? 0.8f : 1f);
        });
        Smoke = Make(gd, 9, 9, (x, y) =>
        {
            float dx = x - 4f, dy = y - 4f, d = MathF.Sqrt(dx * dx + dy * dy);
            return d > 4.4f ? Color.Transparent : Color.White * (d < 2.6f ? 1f : 0.6f);
        });

        Icons[ItemId.StonePillar] = TryLoad("icon_stone_pillar.png") ?? Restone(gd, Icons[ItemId.OakBeam], 0.45f);
        Icons[ItemId.StonePlatform] = TryLoad("icon_stone_platform.png") ?? Restone(gd, Icons[ItemId.OakPlatform], 0.8f);
        Icons[ItemId.StoneFloor] = TryLoad("icon_stone_floor.png") ?? Restone(gd, Icons[ItemId.OakFloor], 0.8f);
        Icons[ItemId.StoneFloorA] = TryLoad("icon_stone_floor_a.png") ?? Restone(gd, Icons[ItemId.OakFloorA], 0.8f);
        Icons[ItemId.StoneStairs] = TryLoad("icon_stone_stairs.png") ?? Restone(gd, Icons[ItemId.OakStairs], 0.8f);
        if (TryLoad("icon_stone_rail_stairs.png") is { } stoneRailIcon) Icons[ItemId.StoneRailStairs] = stoneRailIcon;
        else
        {
            var steps = new Color[16 * 16];
            Icons[ItemId.StoneStairs].GetData(steps);
            Icons[ItemId.StoneRailStairs] = Make(gd, 16, 16, (x, y) => RailIconPixel(x, y) ?? steps[y * 16 + x]);   // stone steps, oak rails
        }
        Icons[ItemId.StoneWall] = TryLoad("icon_stone_wall.png") ?? Make(gd, 16, 16, (x, y) =>
        {
            if (x < 1 || x > 14 || y < 2 || y > 14) return Color.Transparent;
            if (x == 1 || x == 14 || y == 2 || y == 14) return Ink;
            int f = y - 3, course = f < 6 ? 0 : 1, row = f - course * 6, along = x + course * 5;
            if ((course == 0 && row == 5) || along % 10 == 0) return Mortar;
            return row == 0 ? BrickLight : Shade(BrickMid, 0.92f + 0.16f * Hash.Unit(17, along / 10, course, 43));
        });
        var brick = new System.Collections.Generic.Dictionary<char, Color> { ['o'] = Ink, ['L'] = BrickLight, ['M'] = BrickMid, ['D'] = BrickDark };
        Icons[ItemId.StoneBrick] = TryLoad("icon_stone_brick.png") ?? FromRows(gd, new[]
        {
            "................",
            "................",
            "................",
            "................",
            "....ooooooooooo.",
            "...oLLLLLLLLLLo.",
            "..oLLLLLLLLLLoDo",
            ".ooooooooooooDDo",
            ".oMMMMMMMMMMoDDo",
            ".oMMMMMMMMMMoDDo",
            ".oMMMMMMMMMMoDo.",
            ".oMMMMMMMMMMoo..",
            ".oooooooooooo...",
            "................",
            "................",
            "................",
        }, brick);
        Icons[ItemId.FeroIngot] = TryLoad("icon_fero_ingot.png") ?? FromRows(gd, new[]
        {
            "................",
            "................",
            "................",
            "................",
            "....ooooooooo...",
            "...oLLLLLLLLLo..",
            "..oLWWLLLLLLLDo.",
            ".oooooooooooDDo.",
            ".oMMMMMMMMMoDDo.",
            ".oMMMMMMMMMoDo..",
            ".oDMMMMMMMDoo...",
            ".ooooooooooo....",
            "................",
            "................",
            "................",
            "................",
        }, new() { ['o'] = Ink, ['L'] = new Color(226, 150, 96), ['W'] = new Color(250, 204, 160), ['M'] = FeroRust, ['D'] = FeroDark });
        Icons[ItemId.Charcoal] = TryLoad("icon_charcoal.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = new Color(58, 56, 64), ['B'] = new Color(36, 34, 40), ['W'] = new Color(104, 102, 112) });
        Icons[ItemId.CookedSpam] = TryLoad("icon_cooked_spam.png") ?? FromRows(gd, SpamRows,
            new() { ['o'] = Ink, ['P'] = new Color(186, 110, 74), ['p'] = new Color(136, 74, 50), ['W'] = new Color(224, 158, 108), ['f'] = new Color(98, 54, 38) });

        for (int axis = 0; axis < 4; axis++)   // the fourth, north to south, since 0.3
        {
            var slab = new Splat(FurnitureW, FurnitureH, FurnitureAnchor, axis);
            PaintMasonrySlab(slab);
            slab.PartLines(new Color(52, 50, 58));
            slab.Outline(new Color(52, 50, 58));
            MasonrySlabs[axis] = slab.ToTexture(gd);
        }
        Texture2D KilnPicture(bool lit, int w, int h, Vector2 anchor, float scale, Color ink)
        {
            var k = new Splat(w, h, anchor, 0, scale);
            PaintKiln(k, lit);
            k.Outline(ink);
            return k.ToTexture(gd);
        }
        Kiln = TryLoad("stone_kiln.png") ?? KilnPicture(false, FurnitureW, FurnitureH, FurnitureAnchor, 1f, new Color(52, 50, 58));
        KilnLit = TryLoad("stone_kiln_lit.png") ?? KilnPicture(true, FurnitureW, FurnitureH, FurnitureAnchor, 1f, new Color(52, 50, 58));
        Icons[ItemId.StoneKiln] = TryLoad("icon_stone_kiln.png") ?? KilnPicture(true, 16, 16, new Vector2(8, 12), 0.62f, Ink);
        if (TryLoad("icon_masonry_slab.png") is { } slabIcon) Icons[ItemId.MasonrySlab] = slabIcon;
        else
        {
            var small = new Splat(16, 16, new Vector2(8, 12), 0, 0.55f);
            PaintMasonrySlab(small);
            small.Outline(Ink);
            Icons[ItemId.MasonrySlab] = small.ToTexture(gd);
        }
        if (Environment.GetEnvironmentVariable("DRIFT_DUMP_FURNITURE") is { Length: > 0 } dump)
        {
            void Save(Texture2D t, string name) { using var f = System.IO.File.Create(System.IO.Path.Combine(dump, name)); t.SaveAsPng(f, t.Width, t.Height); }
            for (int axis = 0; axis < 4; axis++) Save(MasonrySlabs[axis], $"slab_{axis}.png");
            Save(Kiln, "kiln.png"); Save(KilnLit, "kiln_lit.png");
            Save(StoneWallSouthEast, "stone_wall_se.png"); Save(StoneWallNorthEast, "stone_wall_ne.png");
            foreach (var id in new[] { ItemId.StonePillar, ItemId.StoneBrick, ItemId.StonePlatform, ItemId.StoneFloor, ItemId.StoneWall, ItemId.StoneStairs, ItemId.MasonrySlab, ItemId.StoneKiln, ItemId.Charcoal, ItemId.FeroIngot, ItemId.CookedSpam })
                Save(Icons[id], $"icon_{id}.png");
        }
    }

    static readonly Color SlabStone = new(170, 174, 184), SlabStoneSide = new(134, 138, 150);

    /// <summary>
    /// The Masonry Slab (Miller, 0.2.4: "a stone slab with a wooden surface and some chisels and saws"): a thick block
    /// of dressed stone, a board top let into it, and on that two chisels, a saw and a brick being cut.
    /// </summary>
    static void PaintMasonrySlab(Splat s)
    {
        const float L = IslandWorld.SlabHalfLength, W = IslandWorld.SlabHalfWidth;
        float top = IslandWorld.SlabTop * LevelPx;
        // The stone: a narrower foot under a heavy slab.
        s.Box(-L + 1.5f, L - 1.5f, -W + 1.2f, W - 1.2f, 0, top - 3.6f, (n, p) => Shade(SlabStoneSide, 0.86f));
        s.Box(-L, L, -W, W, top - 3.6f, top - 1f, (n, p) =>
        {
            var c = n.Z > 0 ? SlabStone : SlabStoneSide;
            return Hash.Unit(23, (int)MathF.Floor(p.X * 1.3f + p.Z), (int)MathF.Floor(p.Y * 1.3f + p.Z * 2f), 44) < 0.14f ? Shade(c, 0.9f) : c;
        });
        // The wooden surface, boards across it.
        s.Box(-L + 0.7f, L - 0.7f, -W + 0.6f, W - 0.6f, top - 1f, top, (n, p) =>
        {
            if (n.Z <= 0) return PlankSeam;
            float along = p.X + L;
            if ((int)MathF.Floor(along / 3f) != (int)MathF.Floor((along - 0.14f) / 3f)) return PlankSeam;
            return (int)MathF.Floor(along / 3f) % 2 == 0 ? PlankLight : PlankMid;
        });
        // Two chisels: a wooden grip and an iron blade.
        s.Part = 1;
        s.Stick(new Vector3(-7.2f, -3.2f, top + 0.5f), new Vector3(-4.6f, -2.2f, top + 0.5f), 0.55f, _ => StickDark);
        s.Stick(new Vector3(-4.6f, -2.2f, top + 0.4f), new Vector3(-2.4f, -1.4f, top + 0.4f), 0.35f, _ => Blade);
        s.Stick(new Vector3(-6.8f, 0.4f, top + 0.5f), new Vector3(-4.4f, 0.2f, top + 0.5f), 0.55f, _ => StickLight);
        s.Stick(new Vector3(-4.4f, 0.2f, top + 0.4f), new Vector3(-2.4f, 0.0f, top + 0.4f), 0.35f, _ => Blade);
        // A saw: a flat grey blade with a wooden grip.
        s.Part = 2;
        s.Box(-0.5f, 5.6f, 1.6f, 3.8f, top, top + 0.35f, (n, p) => p.Y < 1.9f ? IronDark : Blade);
        s.Box(5.6f, 7.4f, 1.8f, 3.8f, top, top + 1.2f, (n, p) => n.Z > 0 ? StickLight : StickDark);
        // A brick on the board, half cut.
        s.Part = 3;
        s.Box(1.2f, 5.2f, -3.6f, -1.4f, top, top + 1.5f, (n, p) => n.Z > 0 ? BrickLight : BrickDark);
        s.Part = 0;
    }

    /// <summary>
    /// The Stone Kiln (Miller, 0.2.4): a six-sided furnace of stacked bricks, the same on every side, open at the top,
    /// with a stoke hole at the foot of each side. Burning, the holes and the inside glow red.
    /// </summary>
    static void PaintKiln(Splat s, bool lit)
    {
        const float R = 8.6f, Rin = 5.6f;
        float top = IslandWorld.KilnTop * LevelPx, pit = top - 4.5f;
        var hot = new Color(255, 168, 60); var ember = new Color(226, 70, 30); var cold = new Color(34, 32, 40); var soot = new Color(60, 58, 68);
        for (int k = 0; k < 6; k++)
        {
            float a0 = k * MathF.PI / 3f, a1 = a0 + MathF.PI / 3f, am = a0 + MathF.PI / 6f;
            var c0 = new Vector2(MathF.Cos(a0), MathF.Sin(a0)); var c1 = new Vector2(MathF.Cos(a1), MathF.Sin(a1));
            var nrm = new Vector2(MathF.Cos(am), MathF.Sin(am));
            bool front = nrm.Y > -0.01f;   // +y is south, toward the camera
            for (float t = 0; t <= 1f; t += 0.012f)
            {
                var edge = Vector2.Lerp(c0, c1, t);
                if (front)
                    for (float z = 0; z <= top; z += 0.1f)
                    {
                        int course = (int)(z / 2.7f);
                        float along = t * 2f + (course % 2) * 0.5f, inBrick = along - MathF.Floor(along);
                        Color c;
                        bool hole = MathF.Abs(t - 0.5f) < 0.17f && z > 0.6f && z < 3.6f - MathF.Abs(t - 0.5f) * 5f;
                        if (hole) { s.Point(edge.X * R, edge.Y * R, z, 0, 0, 0, lit ? (z < 2.2f ? hot : ember) : cold); continue; }
                        if (z - course * 2.7f < 0.45f || inBrick < 0.09f) c = Mortar;
                        else c = Shade(BrickMid, 0.92f + 0.18f * Hash.Unit(29, k * 7 + (int)MathF.Floor(along), course, 45));
                        s.Point(edge.X * R, edge.Y * R, z, nrm.X, nrm.Y, 0, c);
                    }
                else
                    // The far sides show their inner faces, down into the pit.
                    for (float z = pit; z <= top; z += 0.1f)
                    {
                        float deep = (top - z) / (top - pit);
                        var c = lit ? Color.Lerp(new Color(150, 62, 44), ember, deep) : Color.Lerp(soot, cold, deep);
                        s.Point(edge.X * Rin, edge.Y * Rin, z, 0, 0, 0, c);
                    }
                // The rim on top, and the bottom of the pit.
                for (float f = 0; f <= 1f; f += 0.02f)
                {
                    float rr = Rin + (R - Rin) * f;
                    bool joint = MathF.Abs(t - 0.5f) < 0.03f || t < 0.03f;
                    s.Point(edge.X * rr, edge.Y * rr, top, 0, 0, 1, joint ? BrickDark : BrickLight);
                    float pr = Rin * f;
                    s.Point(edge.X * pr, edge.Y * pr, pit, 0, 0, 0, lit ? Color.Lerp(hot, ember, f * f) : cold);
                }
            }
        }
    }

    void DisposeStoneArt()
    {
        PillarTop.Dispose(); PillarWalls.Dispose(); StonePlatform.Dispose(); StoneWallSouthEast.Dispose(); StoneWallNorthEast.Dispose(); StoneWallNorth.Dispose();
        Kiln.Dispose(); KilnLit.Dispose(); Smoke.Dispose();
        foreach (var t in StoneStairs) t.Dispose();
        foreach (var t in StoneFloorPieces) t.Dispose();
        foreach (var t in MasonrySlabs) t?.Dispose();
        DisposeMarbleArt();
    }
}
