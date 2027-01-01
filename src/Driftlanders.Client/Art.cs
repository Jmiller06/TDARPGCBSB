using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Placeholder art, drawn in code at startup so the project needs no content
/// pipeline. To use real art later (PixelLab or an asset pack), load PNGs
/// with Texture2D.FromFile in the constructor instead and keep the sizes:
/// tile tops are 32x16 flat-top hexes, a level of side faces 32 x 20, the player 16x24.
/// </summary>
public sealed partial class Art : IDisposable
{
    public const int TileVariants = 3;

    public readonly Texture2D Pixel;
    /// <summary>The Talent panel's carved stone tablet (0.4.1, tools/make_talent_glyph.py); null without the file.</summary>
    public readonly Texture2D? TalentGlyph;
    /// <summary>[kind, variant] hex tops, 32x16 (flat top and bottom, corners left and right).</summary>
    public readonly Texture2D[,] Tops;
    public readonly Texture2D Player;
    /// <summary>The player as a layered doll, when art/player/ has a body; otherwise <see cref="Player"/> is drawn.</summary>
    public readonly PlayerDoll Doll;
    public readonly Texture2D Shadow;
    public readonly Texture2D Light;
    public readonly Texture2D Cloud;
    public readonly Texture2D Lantern;
    /// <summary>Trees by kind and TreeSize (see <see cref="TreeIndex"/>): oaks small, medium and tall, then maples, then pines (0.4.4). Trunk base at the bottom centre.</summary>
    public readonly Texture2D[] Oaks;
    /// <summary>Where a tree's picture, mask and shape are in <see cref="Oaks"/>, OakMasks and OakSolid.</summary>
    public static int TreeIndex(Driftlanders.Core.World.Tree t) => (int)t.Kind * 3 + (int)t.Size;
    /// <summary>Maple wood (Miller, 0.4.4): a log's end and bark, and a beam's, richer and darker than oak.</summary>
    public Texture2D MapleLogTop = null!, MapleLogWalls = null!, MapleBeamTop = null!, MapleBeamWalls = null!;
    /// <summary>A maple sapling.</summary>
    public Texture2D MapleSapling = null!;
    /// <summary>Pine wood (Miller, 0.4.4): paler and less saturated than oak. And a pine sapling.</summary>
    public Texture2D PineLogTop = null!, PineLogWalls = null!, PineBeamTop = null!, PineBeamWalls = null!, PineSapling = null!;
    /// <summary>A sapling of a kind of tree.</summary>
    public Texture2D SaplingOf(Driftlanders.Core.World.TreeKind kind) => kind switch { Driftlanders.Core.World.TreeKind.Maple => MapleSapling, Driftlanders.Core.World.TreeKind.Pine => PineSapling, _ => Sapling };
    public readonly Texture2D TreeShadow;
    /// <summary>16x16 item icons.</summary>
    public readonly System.Collections.Generic.Dictionary<ItemId, Texture2D> Icons = new();

    readonly System.Collections.Generic.Dictionary<ItemId, (Vector2 Grip, float Top)> _grips = new();

    /// <summary>
    /// Where a hand holds an item's icon (0.4.1): the middle of its lowest row of pixels, the end of a handle,
    /// in the icon's own pixels (unflipped); and the icon's top row (a torch's flame).
    /// </summary>
    public (Vector2 Grip, float Top) GripOf(ItemId item)
    {
        if (_grips.TryGetValue(item, out var g)) return g;
        g = (new Vector2(8, 16), 0);
        if (Icons.TryGetValue(item, out var tex))
        {
            var px = new Color[tex.Width * tex.Height];
            tex.GetData(px);
            int top = -1, bottom = -1;
            for (int y = 0; y < tex.Height; y++)
                for (int x = 0; x < tex.Width; x++)
                    if (px[y * tex.Width + x].A > 40) { if (top < 0) top = y; bottom = y; }
            if (bottom >= 0)
            {
                float sum = 0; int n = 0;
                for (int x = 0; x < tex.Width; x++) if (px[bottom * tex.Width + x].A > 40) { sum += x; n++; }
                g = (new Vector2(sum / n + 0.5f, bottom + 0.5f), top);
            }
            else g = (new Vector2(tex.Width / 2f, tex.Height), 0);
        }
        _grips[item] = g;
        return g;
    }
    /// <summary>Screen pixels per level (one block of height).</summary>
    public const int LevelPx = 12;
    /// <summary>
    /// Placed oak log blocks are half a tile wide (about a trunk's girth) and one level tall:
    /// a 16x8 hex of end grain on top, and bark on the three sides that face the camera.
    /// </summary>
    public const int LogW = 16, LogH = 8;
    public readonly Texture2D LogTop;
    /// <summary>
    /// One level of a log's three front sides (south-west, south, south-east) in one texture,
    /// LogW x (LogW / 4 + LevelPx). Its top-left goes at the left end of the top's centre line.
    /// </summary>
    public readonly Texture2D LogWalls;
    /// <summary>A placed oak beam: the same hex block as a log, of planed wood.</summary>
    public readonly Texture2D BeamTop, BeamWalls;
    /// <summary>An Oak Platform seen from above: a hex of planks, with its front edge under it. 32 x (16 + PlatformThick).</summary>
    public readonly Texture2D Platform;
    /// <summary>How thick a platform's front edge is drawn, in pixels.</summary>
    public const int PlatformThick = 3;   // a quarter of a level (Miller, 0.4.1)

    readonly System.Collections.Generic.Dictionary<Texture2D, Texture2D> _shapes = new();

    /// <summary>The shape of a picture, all white: for the light map, where only what is lit matters.</summary>
    public Texture2D ShapeOf(Texture2D picture)
    {
        if (_shapes.TryGetValue(picture, out var shape)) return shape;
        var data = new Color[picture.Width * picture.Height];
        picture.GetData(data);
        for (int i = 0; i < data.Length; i++) data[i] = new Color(data[i].A, data[i].A, data[i].A, data[i].A);
        shape = Own(new Texture2D(picture.GraphicsDevice, picture.Width, picture.Height));
        shape.SetData(data);
        return _shapes[picture] = shape;
    }

    /// <summary>The sides and the top of a solid block. A new solid block gets its line here.</summary>
    public (Texture2D Walls, Texture2D Top) SolidBlockLook(Driftlanders.Core.World.BlockKind kind) => kind switch
    {
        Driftlanders.Core.World.BlockKind.OakBeam => (BeamWalls, BeamTop),
        Driftlanders.Core.World.BlockKind.MapleLog => (MapleLogWalls, MapleLogTop),
        Driftlanders.Core.World.BlockKind.MapleBeam => (MapleBeamWalls, MapleBeamTop),
        Driftlanders.Core.World.BlockKind.PineLog => (PineLogWalls, PineLogTop),
        Driftlanders.Core.World.BlockKind.PineBeam => (PineBeamWalls, PineBeamTop),
        Driftlanders.Core.World.BlockKind.OakPost => (PostWalls, PostTop),
        Driftlanders.Core.World.BlockKind.StonePillar => (PillarWalls, PillarTop),
        Driftlanders.Core.World.BlockKind.MarblePillar => (MarblePillarWalls, MarblePillarTop),
        Driftlanders.Core.World.BlockKind.AetheritePillar => (AetheritePillarWalls, AetheritePillarTop),
        Driftlanders.Core.World.BlockKind.BasaltPillar => (Basalt.BlockWalls, Basalt.BlockTop),
        _ when Driftlanders.Core.World.BlockCatalog.Find(kind)?.Material is { Oath: > 0 } oath => (Oathstones[oath.Oath - 1].BlockWalls, Oathstones[oath.Oath - 1].BlockTop),
        _ => (LogWalls, LogTop),
    };
    /// <summary>
    /// Oak wall sections, one level tall, running from a hex's centre to a neighbour's: down
    /// to the south-east and up to the north-east (24 wide, 8 px of fall or rise), and north,
    /// which is seen end on (5 wide: a strip of its top over its end).
    /// Each has a 2 px lit top edge over a plank face.
    /// </summary>
    public const int WallCap = 2, WallTexH = WallCap + LevelPx, WallRise = 8, WallRun = 24, WallNorthStep = 4, WallNorthW = 5;
    public readonly Texture2D WallSouthEast, WallNorthEast, WallNorth;
    /// <summary>An Oak Door's face, hinge edge at the left: DoorTexW along the leaf, two levels tall plus its top edge.</summary>
    public const int DoorTexW = 24, DoorTexH = WallCap + 2 * LevelPx;
    public readonly Texture2D DoorFace;
    /// <summary>A planted acorn, 12x14, base at bottom centre.</summary>
    public readonly Texture2D Sapling;
    /// <summary>32x16 hex outline for the tile you're aiming at.</summary>
    public readonly Texture2D TileOutline;
    /// <summary>16x8 outline for the top of a log block you're aiming at.</summary>
    public readonly Texture2D LogOutline;
    /// <summary>Outlines for one front side (0 south-west, 1 south, 2 south-east) of a cell of ground and of a log; placed like the wall textures.</summary>
    public readonly Texture2D[] FaceOutlines, LogFaceOutlines;
    /// <summary>The outline of each outer plank of a platform, by the side it lies along (0 to 5): the size of a platform's top (0.4.4).</summary>
    public readonly Texture2D[] PlankOutlines;
    /// <summary>
    /// The rim of a 32x16 hex top, one texture per side (indexed like Hex.Neighbors): drawn
    /// in black where the surface stops, so each level patch of ground gets one outline.
    /// </summary>
    public readonly Texture2D[] TopEdges;
    /// <summary>
    /// Outline of a block's silhouette for a cell of ground, by which of its faces show: bit 0 the
    /// top, bits 1 to 3 the south-west, south and south-east sides. Index 15 is the whole block.
    /// </summary>
    public readonly Texture2D[] BlockOutlines;
    /// <summary>Outline of a whole log or beam block.</summary>
    public readonly Texture2D LogBlockOutline;
    /// <summary>The oaks as plain white shapes, for drawing an outline round a selected tree, and which of their pixels are solid.</summary>
    public readonly Texture2D[] OakMasks;
    public readonly bool[][] OakSolid;
    /// <summary>16x8 shadow a floating log casts straight down (black; tint for strength).</summary>
    public readonly Texture2D LogShadow;
    /// <summary>
    /// Contact shade on a hex top where walls stand on it, one picture per set of directions
    /// (bit k: a wall runs from the centre toward neighbour k). Black, strength in the alpha.
    /// </summary>
    public readonly Texture2D[] WallFootShade = new Texture2D[64];

    /// <summary>Sizes of the built-in oaks. Replacement PNGs can be any size; the base is assumed bottom centre.</summary>
    public static readonly (int W, int H)[] OakSizes = { (32, 40), (42, 52), (52, 66) };

    /// <summary>The shared sheet the world's pictures are drawn from (0.5).</summary>
    public readonly Atlas Atlas;

    public Art(GraphicsDevice gd)
    {
        _gd = gd;
        Atlas = new Atlas(gd);
        Pixel = Make(gd, 1, 1, (_, _) => Color.White);
        TalentGlyph = TryLoad(System.IO.Path.Combine("ui", "talent_glyph.png"));
        _aetheriteStone = LoadPixels(System.IO.Path.Combine("terrain", "aetherite.png"));
        _oathTex[BasaltTiles - 1] = BasaltHexTiles(floor: false);
        _oathTex[BasaltFloorTiles - 1] = BasaltHexTiles(floor: true);
        _basaltFlat = LoadPixels(System.IO.Path.Combine("terrain", "basalt_grid.png")) ?? GridBasalt();   // 144 x 96, on the hex grid
        _basaltTex = WithDepth(_basaltFlat);
        for (int v = 0; v < 4; v++) _oathTex[v] = LoadPixels(System.IO.Path.Combine("terrain", OathFiles[v])) ?? PlainOathstone(v);

        int kinds = Enum.GetValues<TileKind>().Length;
        Tops = new Texture2D[kinds, TileVariants];
        for (int k = 1; k < kinds; k++)
            for (int v = 0; v < TileVariants; v++)
                Tops[k, v] = MakeTop(gd, (TileKind)k, v);

        Player = MakePlayer(gd);
        Doll = new PlayerDoll(gd, ArtFolder, TryLoad);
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
        Oaks = new Texture2D[9];
        string[] oakFiles = { "oak_small.png", "oak_medium.png", "oak_tall.png", "maple_small.png", "maple_medium.png", "maple_tall.png", "pine_small.png", "pine_medium.png", "pine_tall.png" };
        for (int i = 0; i < 9; i++)
            Oaks[i] = TryLoad(oakFiles[i]) ?? (i >= 6 ? MakePine(gd, OakSizes[i % 3].W, OakSizes[i % 3].H, i % 3) : MakeOak(gd, OakSizes[i % 3].W, OakSizes[i % 3].H, i % 3, maple: i >= 3));
        TreeShadow = Make(gd, 28, 12, (x, y) =>
        {
            float dx = (x + 0.5f - 14f) / 14f, dy = (y + 0.5f - 6f) / 6f;
            return dx * dx + dy * dy <= 1f ? new Color(0, 0, 0, 70) : Color.Transparent;
        });
        LogTop = TryLoad("block_oak_log_top.png") ?? MakeLogTop(gd);
        LogWalls = MakeLogWall(gd);
        MakeStars(gd);
        Icons[ItemId.DriftersHatchet] = TryLoad("icon_drifters_hatchet.png") ?? MakeAxeIcon(gd);
        BuildTerrainArt(gd);
        BuildFenceArt(gd);
        LoadFurniture(gd);
        Icons[ItemId.OakLog] = TryLoad("icon_oak_log.png") ?? MakeLogIcon(gd);
        BeamTop = TryLoad("block_oak_beam_top.png") ?? MakeBeamTop(gd);
        BeamWalls = MakeLogWall(gd, planed: true);
        Icons[ItemId.OakBeam] = TryLoad("icon_oak_beam.png") ?? MakeLogIcon(gd, planed: true);
        // Maple wood (Miller, 0.4.4): oak's shapes in a richer, darker red-brown.
        MapleLogTop = TryLoad("block_maple_log_top.png") ?? Recolor(gd, LogTop, MapleOf);
        MapleLogWalls = Recolor(gd, LogWalls, MapleOf);
        MapleBeamTop = TryLoad("block_maple_beam_top.png") ?? Recolor(gd, BeamTop, MapleOf);
        MapleBeamWalls = Recolor(gd, BeamWalls, MapleOf);
        Icons[ItemId.MapleLog] = TryLoad("icon_maple_log.png") ?? Recolor(gd, Icons[ItemId.OakLog], MapleOf);
        Icons[ItemId.MapleBeam] = TryLoad("icon_maple_beam.png") ?? Recolor(gd, Icons[ItemId.OakBeam], MapleOf);
        // Pine wood (Miller, 0.4.4): paler and less saturated.
        PineLogTop = TryLoad("block_pine_log_top.png") ?? Recolor(gd, LogTop, PineOf);
        PineLogWalls = Recolor(gd, LogWalls, PineOf);
        PineBeamTop = TryLoad("block_pine_beam_top.png") ?? Recolor(gd, BeamTop, PineOf);
        PineBeamWalls = Recolor(gd, BeamWalls, PineOf);
        Icons[ItemId.PineLog] = TryLoad("icon_pine_log.png") ?? Recolor(gd, Icons[ItemId.OakLog], PineOf);
        Icons[ItemId.PineBeam] = TryLoad("icon_pine_beam.png") ?? Recolor(gd, Icons[ItemId.OakBeam], PineOf);
        Platform = TryLoad("block_oak_platform.png") ?? MakePlatform(gd, Iso.HexW, PlatformThick, 0);
        Icons[ItemId.OakPlatform] = TryLoad("icon_oak_platform.png") ?? MakePlatform(gd, 16, 1, 4);
        WallSouthEast = MakeSlopedWall(gd, rising: false);
        WallNorthEast = MakeSlopedWall(gd, rising: true);
        WallNorth = Make(gd, WallNorthW, WallNorthStep + WallTexH, (x, y) =>
        {
            bool side = x == 0 || x == WallNorthW - 1;
            if (y < WallNorthStep) return side ? new Color(196, 158, 104) : y == WallNorthStep - 1 ? new Color(226, 190, 132) : new Color(244, 214, 160);   // its top, running away
            return Shade(WallPixel(12 + x, y - WallNorthStep, 0.74f), side ? 0.8f : 1f);                  // its end
        });
        Icons[ItemId.OakWall] = TryLoad("icon_oak_wall.png") ?? MakeWallIcon(gd);
        BuildStoneArt(gd);
        BuildMarbleArt(gd);
        BuildAetheriteArt(gd);
        BuildCosmiumArt(gd);
        BuildOathstoneArt(gd);
        BuildBasaltArt(gd);
        BuildGrubArt(gd);
        DoorFace = TryLoad("door_oak.png") ?? Make(gd, DoorTexW, DoorTexH, DoorPixel);
        Icons[ItemId.OakDoor] = TryLoad("icon_oak_door.png") ?? MakeDoorIcon(gd);
        BuildWoodArt(gd);
        Icons[ItemId.OakAcorn] = TryLoad("icon_oak_acorn.png") ?? MakeAcornIcon(gd);
        Sapling = TryLoad("oak_sapling.png") ?? MakeSapling(gd);
        MapleSapling = TryLoad("maple_sapling.png") ?? Recolor(gd, Sapling, c => c.G > c.R && c.G > 100 ? new Color((byte)Math.Min(255, c.G + 40), (byte)(c.R * 0.6f), (byte)(c.B * 0.45f), c.A) : c);
        Icons[ItemId.MapleSeed] = TryLoad("icon_maple_seed.png") ?? MakeMapleSeedIcon(gd);
        PineSapling = TryLoad("pine_sapling.png") ?? MakePineSapling(gd);
        Icons[ItemId.Pinecone] = TryLoad("icon_pinecone.png") ?? MakePineconeIcon(gd);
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
        FaceOutlines = new[] { MakeFaceOutline(gd, Iso.HexW, 0), MakeFaceOutline(gd, Iso.HexW, 1), MakeFaceOutline(gd, Iso.HexW, 2) };
        PlankOutlines = Enumerable.Range(0, 6).Select(side => MakePlankOutline(gd, side)).ToArray();
        LogFaceOutlines = new[] { MakeFaceOutline(gd, LogW, 0), MakeFaceOutline(gd, LogW, 1), MakeFaceOutline(gd, LogW, 2) };
        TopEdges = new Texture2D[6];
        for (int side = 0; side < 6; side++)
        {
            int want = side;
            TopEdges[side] = Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
            {
                if (!InHex(x, y) || (InHex(x - 1, y) && InHex(x + 1, y) && InHex(x, y - 1) && InHex(x, y + 1))) return Color.Transparent;
                // Which side this rim pixel belongs to: the flat top and bottom rows, else one of the four slants.
                int its = y == 0 ? 2 : y == Iso.HexH - 1 ? 5 : y < Iso.HexH / 2 ? (x < Iso.HexW / 2 ? 3 : 1) : (x < Iso.HexW / 2 ? 4 : 0);
                return its == want ? Color.White : Color.Transparent;
            });
        }
        BlockOutlines = new Texture2D[16];
        for (int mask = 1; mask < 16; mask++) BlockOutlines[mask] = MakeBlockOutline(gd, Iso.HexW, mask);
        LogBlockOutline = MakeBlockOutline(gd, LogW, 15);
        OakMasks = new Texture2D[Oaks.Length];
        OakSolid = new bool[Oaks.Length][];
        for (int i = 0; i < Oaks.Length; i++)
        {
            var px = new Color[Oaks[i].Width * Oaks[i].Height];
            Oaks[i].GetData(px);
            OakSolid[i] = Array.ConvertAll(px, c => c.A > 40);
            var solid = OakSolid[i];
            int w = Oaks[i].Width;
            OakMasks[i] = Make(gd, w, Oaks[i].Height, (x, y) => solid[y * w + x] ? Color.White : Color.Transparent);
        }
        LogShadow = Make(gd, LogW, LogH, (x, y) => InLogHex(x, y) ? Color.Black : Color.Transparent);
        for (int mask = 1; mask < 64; mask++) WallFootShade[mask] = MakeWallFootShade(gd, mask);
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

    /// <summary>A PNG's pixels by (x, y), straight alpha, or null when the file isn't there.</summary>
    Color[,]? LoadPixels(string name)
    {
        var path = System.IO.Path.Combine(ArtFolder, name);
        if (!System.IO.File.Exists(path)) return null;
        using var tex = Texture2D.FromFile(_gd, path);
        var data = new Color[tex.Width * tex.Height];
        tex.GetData(data);
        var px = new Color[tex.Width, tex.Height];
        for (int i = 0; i < data.Length; i++) px[i % tex.Width, i / tex.Width] = data[i];
        Console.WriteLine($"[drift] using art/{name}");
        return px;
    }

    Texture2D? TryLoad(string name)
    {
        var path = System.IO.Path.Combine(ArtFolder, name);
        if (!System.IO.File.Exists(path)) return null;
        var tex = Own(Texture2D.FromFile(_gd, path));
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
        TileKind.TilledSoil => new Color(132, 98, 64),
        TileKind.FertileTilledSoil => new Color(84, 58, 38),
        TileKind.Marble => MarbleWhite,
        TileKind.Aetherite => AetheriteWhite,
        _ when k.Oath() > 0 => OathDark,
        TileKind.Basalt => BasaltMid,
        _ => Color.Magenta,
    };

    /// <summary>
    /// Pixel test for a flat-top hex w wide and w / 2 tall: the top and bottom
    /// rows are about half the width, the middle rows full width.
    /// </summary>
    static bool InFlatHex(int x, int y, int w)
    {
        int h = w / 2, k = w / 4;
        if (x < 0 || x >= w || y < 0 || y >= h) return false;
        int inset = y < k ? k - y : y - k;   // upper rows a pixel narrower, so neighbours meet without overlapping
        return x >= inset && x < w - inset;
    }

    static bool InHex(int x, int y) => InFlatHex(x, y, Iso.HexW);
    static bool InLogHex(int x, int y) => InFlatHex(x, y, LogW);

    /// <summary>
    /// The three sides of a hex block that face the camera, drawn in one texture w wide
    /// and w / 4 + LevelPx tall whose top-left sits at the left corner of the block's top:
    /// the row where the side under column x starts, and which side that is
    /// (0 south-west, 1 south, 2 south-east).
    /// </summary>
    static int WallTop(int x, int w) => 1 + Math.Min(Math.Min(x, w - 1 - x), w / 4 - 1);
    static int WallFace(int x, int w) => x < w / 4 ? 0 : x >= w - w / 4 ? 2 : 1;
    /// <summary>Light comes from the upper left: the south-west side is brightest, the south-east darkest.</summary>
    static readonly float[] FaceLight = { 0.86f, 0.72f, 0.56f };

    Texture2D MakeTop(GraphicsDevice gd, TileKind kind, int variant)
    {
        if (kind == TileKind.TilledSoil) return MakeTilledTop(gd, variant);
        if (kind == TileKind.FertileTilledSoil) return MakeTilledTop(gd, variant, fertile: true);
        if (kind == TileKind.Basalt) return Make(gd, Iso.HexW, Iso.HexH, (x, y) => InHex(x, y) ? BasaltTopPixel(x, y, variant * 21, variant * 22) : Color.Transparent);
        // Oathstone ground (0.5.1): the finish's texture seen from above, twice as many rows squashed into the foreshortened top.
        if (kind.Oath() > 0)
            return MakeOath(gd, Iso.HexW, Iso.HexH, (x, y) => !InHex(x, y) ? Color.Transparent
                : OathGround(kind, x + variant * 21, y * 2 + variant * 23, !InHex(x, y + 1) || !InHex(x + 1, y) ? 1.16f : 1.25f));
        var baseC = TileColor(kind);
        var veins = kind == TileKind.Aetherite && _aetheriteStone == null ? AetheriteVeins(Iso.HexW, Iso.HexH, 300 + variant) : null;
        return Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y)) return Color.Transparent;
            // A faint darker rim on the lower edges, so the hex grid reads on plain grass.
            bool rim = !InHex(x, y + 1) || !InHex(x + 1, y);
            float r = Hash.Unit(variant * 31 + (int)kind, x, y, 77);
            var c = baseC;
            if (r < 0.12f) c = Shade(c, 0.88f);
            else if (r > 0.92f) c = Shade(c, 1.10f);
            if (kind == TileKind.Flowers && r > 0.965f)
                c = (x + y) % 2 == 0 ? new Color(240, 220, 90) : new Color(235, 120, 150);
            if (kind == TileKind.Stone && (x + y * 3 + variant) % 11 == 0) c = Shade(baseC, 0.8f);
            if (kind == TileKind.Marble && MarbleVein(x + variant * 7, y * 2)) c = MarbleVeinColor;
            if (veins != null) c = AetheriteAt(veins, x, y, c);
            // The PixelLab stone, seen from above: twice as many rows squashed into the foreshortened top.
            if (kind == TileKind.Aetherite && _aetheriteStone != null) c = AetheriteStone(x + variant * 21, y * 2 + variant * 23);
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
    /// Tilled Soil (Miller, 0.3.1): three mounded ridges of earth running from south-west to north-east. Lines along that
    /// way keep y + x / 3 the same on screen, and every step to another hex changes it by 0 or 16, so ridges 16 / 3 apart
    /// run on unbroken from tile to tile. Each ridge is lit on its north-west slope and shaded on the other.
    /// </summary>
    Texture2D MakeTilledTop(GraphicsDevice gd, int variant, bool fertile = false)
    {
        const float Period = 16f / 3f;
        Color furrow = new(84, 58, 38), shade = new(112, 80, 52), mid = new(138, 102, 66), lit = new(160, 122, 80), crest = new(178, 140, 94);
        // Fertile (Miller, 0.3.3): the same ridges in a darker, richer brown, a little redder, with flecks of muck.
        if (fertile) { furrow = new(44, 28, 20); shade = new(62, 40, 26); mid = new(80, 52, 32); lit = new(98, 66, 40); crest = new(114, 78, 48); }
        return Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!InHex(x, y)) return Color.Transparent;
            float f = y + 0.5f + (x + 0.5f) / 3f;
            float t = (f % Period + Period) % Period / Period;   // 0 at the bottom of a furrow, rising to the crest at about 0.5
            var c = t < 0.16f ? furrow : t < 0.34f ? lit : t < 0.5f ? crest : t < 0.72f ? mid : t < 0.88f ? shade : furrow;
            float r = Hash.Unit(variant * 31 + 77, x, y, 79);
            if (r < 0.1f) c = Shade(c, fertile ? 0.75f : 0.9f);
            else if (r > 0.94f) c = Shade(c, 1.08f);
            bool rim = !InHex(x, y + 1) || !InHex(x + 1, y);
            return rim ? Shade(c, 0.93f) : c;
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
    /// A pixel-art oak with a hexagonal crown: a flat-top hexagon with
    /// rounded corners and a rough, leafy edge, lit from the upper left, on a
    /// short trunk.
    /// </summary>
    static Texture2D MakeOak(GraphicsDevice gd, int w, int h, int variant, bool maple = false)
    {
        float cx = w / 2f;
        float baseY = h - 2;                        // trunk base
        float inR = w * 0.41f;                      // crown's half height (hex inradius); its corners reach the sprite's sides
        float halfH = inR;
        float canopyCY = MathF.Max(inR + 1, baseY - 6 - inR);   // crown centre: a short trunk shows under it
        float trunkTop = canopyCY + halfH * 0.6f;
        float trunkHalf = 1.5f + variant * 0.5f;
        float round = 2.5f + variant * 0.5f;

        var leafDark = new Color(34, 78, 40); var leafMid = new Color(56, 112, 52);
        var leafLight = new Color(86, 148, 64); var leafHi = new Color(126, 178, 82);
        var bark = new Color(96, 66, 44); var barkDark = new Color(66, 44, 30);
        var outline = new Color(22, 36, 24);
        if (maple)
        {
            // A maple (0.4.4), until its PixelLab picture is in: the same hex crown in deep reds and amber, on a darker trunk.
            leafDark = new Color(110, 28, 30); leafMid = new Color(164, 44, 32); leafLight = new Color(212, 84, 36); leafHi = new Color(240, 148, 58);
            bark = new Color(72, 44, 38); barkDark = new Color(48, 28, 26); outline = new Color(48, 16, 22);
        }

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
            float d = SdHexPointy(dy, dx, inR - round) - round + Rough(MathF.Atan2(dy, dx));   // swapped: flat top and bottom
            // Lighter to the upper left, darker to the lower right, like a hex prism catching light.
            light = (-dx / (inR * 1.1547f)) * 0.5f + (-dy / halfH) * 0.45f;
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

    /// <summary>End grain: light wood with hexagonal growth rings and a bark rim. 16x10.</summary>
    static Texture2D MakeLogTop(GraphicsDevice gd) => Make(gd, LogW, LogH, (x, y) =>
    {
        float dx = MathF.Abs(x + 0.5f - LogW / 2f) / (LogW / 2f), dy = MathF.Abs(y + 0.5f - LogH / 2f) / (LogH / 2f);
        float n = MathF.Max(dy, dx + dy * 0.5f);   // 0 at the centre, 1 on the hex's edge: rings are hexes
        if (!InLogHex(x, y)) return Color.Transparent;
        if (n > 0.76f) return new Color(96, 66, 42);                    // bark rim
        var wood = new Color(206, 164, 104);
        if (n > 0.38f && n < 0.56f) wood = new Color(176, 132, 80);     // one growth ring
        if (n < 0.16f) wood = new Color(160, 116, 68);                  // pith
        return Shade(wood, 1f - 0.08f * (y / (float)LogH));
    });

    /// <summary>Bark (or planed wood) for one level of a half-width log: its three front sides.</summary>
    static Texture2D MakeLogWall(GraphicsDevice gd, bool planed = false)
    {
        const int w = LogW;
        return Make(gd, w, w / 4 + LevelPx, (x, y) =>
        {
            int ry = y - WallTop(x, w), face = WallFace(x, w);
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            float light = FaceLight[face];
            if (planed)
            {
                // Smooth cut wood: long grain running up the beam, a seam where blocks stack.
                var b = (x % 4 == 2) ? new Color(196, 154, 98) : new Color(226, 188, 128);
                if (ry >= LevelPx - 1) b = new Color(150, 112, 70);
                if (ry < 1) b = new Color(244, 214, 160);
                return Shade(b, light + 0.06f);
            }
            var c = (x % 3 == 1) ? new Color(84, 58, 38) : new Color(110, 78, 50);
            if (ry >= LevelPx - 1) c = new Color(56, 38, 26);   // seam between stacked logs
            if (ry < 1) c = new Color(150, 112, 70);
            if (Hash.Unit(7, x, y, 33) < 0.15f) c = Shade(c, 0.88f);
            return Shade(c, light);
        });
    }

    /// <summary>
    /// An Oak Platform: a flat-top hex <paramref name="w"/> wide made of a middle hex half that
    /// width (a log's or beam's footprint) with six trapezoids of planks round it, each with its
    /// grain running along its outer edge, and dark seams between the seven pieces. Under the
    /// front edges a strip <paramref name="thick"/> pixels deep shows its thickness.
    /// <paramref name="pad"/> empty rows go above and below (for a square icon).
    /// </summary>
    static Texture2D MakePlatform(GraphicsDevice gd, int w, int thick, int pad)
    {
        int h = w / 2;
        // Which of the seven pieces a pixel of the top is in: 0 the middle, 1 to 6 the trapezoids, -1 outside.
        int Piece(int x, int y)
        {
            if (!InFlatHex(x, y, w)) return -1;
            if (InFlatHex(x - w / 4, y - h / 4, w / 2)) return 0;
            // Unsquashed (the hex is drawn half as tall as it is wide), the corners are every 60 degrees from due east.
            float dx = x + 0.5f - w / 2f, dy = (y + 0.5f - h / 2f) * 2f;
            float a = MathF.Atan2(dy, dx);
            if (a < 0) a += MathF.Tau;
            return 1 + Math.Min(5, (int)(a / (MathF.Tau / 6f)));
        }
        return Make(gd, w, h + thick + pad * 2, (x, py) =>
        {
            int y = py - pad;
            int piece = Piece(x, y);
            if (piece < 0)
            {
                // The front edge: under the lowest pixel of the top in this column.
                for (int up = 1; up <= thick; up++)
                    if (Piece(x, y - up) >= 0) return Shade(new Color(120, 86, 52), up == thick ? 0.8f : 1f);
                return Color.Transparent;
            }
            // Seams: where the piece changes to the right or below, and round the rim.
            int right = Piece(x + 1, y), below = Piece(x, y + 1);
            if (right >= 0 && right != piece || below >= 0 && below != piece) return new Color(132, 96, 58);
            if (right < 0 || below < 0 || Piece(x - 1, y) < 0 || Piece(x, y - 1) < 0) return new Color(176, 134, 84);
            Color wood;
            if (piece == 0) wood = y % 3 == 1 ? new Color(214, 174, 114) : new Color(236, 200, 142);   // like a beam's top: grain across
            else
            {
                // Planks lie along the trapezoid's outer edge: bands by how far out toward that edge.
                float dx = x + 0.5f - w / 2f, dy = (y + 0.5f - h / 2f) * 2f;
                float mid = (piece - 0.5f) * (MathF.Tau / 6f);
                float outward = dx * MathF.Cos(mid) + dy * MathF.Sin(mid);
                int band = (int)MathF.Floor(outward / (w / 13f));
                wood = (band & 1) == 0 ? new Color(226, 188, 128) : new Color(204, 164, 106);
                // The sides facing away from the light a touch darker, as on blocks.
                if (piece is 1 or 6) wood = Shade(wood, 0.93f);
            }
            if (Hash.Unit(9, x, y, 37) < 0.12f) wood = Shade(wood, 0.94f);
            return wood;
        });
    }

    /// <summary>Planed oak seen from above: pale wood, straight grain, a slightly darker cut edge. 16x10.</summary>
    static Texture2D MakeBeamTop(GraphicsDevice gd) => Make(gd, LogW, LogH, (x, y) =>
    {
        float dx = MathF.Abs(x + 0.5f - LogW / 2f) / (LogW / 2f), dy = MathF.Abs(y + 0.5f - LogH / 2f) / (LogH / 2f);
        float n = MathF.Max(dy, dx + dy * 0.5f);
        if (!InLogHex(x, y)) return Color.Transparent;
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

    /// <summary>
    /// A wall section seen at a slant: 24 px across, climbing 8 (toward the north-east) or
    /// falling 8 (toward the south-east) from its left end to its right.
    /// </summary>
    static Texture2D MakeSlopedWall(GraphicsDevice gd, bool rising) => Make(gd, WallRun, WallRise + WallTexH, (x, y) =>
    {
        float t = (x + 0.5f) / WallRun;
        int top = (int)MathF.Round(rising ? WallRise * (1f - t) - 0.5f : WallRise * t - 0.5f);
        // The south-east run shows its south-west side, which catches more light.
        return WallPixel(x * 32 / WallRun, y - top, rising ? 0.64f : 0.90f);
    });

    /// <summary>
    /// One pixel of an Oak Door's face: upright planks in a frame, a rail across the top, the
    /// middle and the foot, a brace running up from the hinge side, and an iron handle near the
    /// free edge. u runs from the hinge (0) to the free edge.
    /// </summary>
    static Color DoorPixel(int u, int v)
    {
        // A shade darker and redder than the walls round it, so a door reads as a door.
        if (v < WallCap) return v == 0 ? new Color(222, 176, 120) : new Color(184, 136, 86);
        int f = v - WallCap, h = 2 * LevelPx;
        if (f >= h - 1) return new Color(78, 52, 32);                                   // foot
        if (u == 0 || u == DoorTexW - 1) return new Color(104, 70, 42);                 // frame
        if (u >= DoorTexW - 5 && u <= DoorTexW - 4 && f >= 10 && f <= 13)
            return u == DoorTexW - 5 ? new Color(44, 40, 44) : new Color(120, 116, 118);   // iron handle
        if (f <= 1 || f == 11 || f == 12 || f >= h - 3)
            return f == 1 || f == 12 || f == h - 2 ? new Color(118, 80, 48) : new Color(150, 104, 62);   // rails
        // A brace from low on the hinge side up toward the free side, in each half.
        float k = f < 11 ? (10 - f) / 8f : (h - 4 - f) / (float)(h - 16);
        int bu = 1 + (int)MathF.Round(k * (DoorTexW - 4));
        if (u == bu || u == bu + 1) return u == bu ? new Color(156, 110, 66) : new Color(124, 86, 52);
        var c = new Color(176, 126, 76);
        if (u % 5 == 0) c = new Color(112, 76, 46);                                     // gaps between planks
        else if (Hash.Unit(19, u, f, 41) < 0.12f) c = new Color(162, 114, 68);
        return c;
    }

    static Texture2D MakeDoorIcon(GraphicsDevice gd) => Make(gd, 16, 16, (x, y) =>
    {
        if (x < 3 || x > 12 || y < 0 || y > 15) return Color.Transparent;
        if (x == 3 || x == 12 || y == 0 || y == 15) return Ink;
        if (x == 10 && (y == 8 || y == 9)) return new Color(44, 40, 44);
        if (y == 1 || y == 7 || y == 14) return new Color(118, 80, 48);
        if (x == 4 + (13 - y) * 7 / 5 && y > 7) return new Color(156, 110, 66);
        if ((x - 3) % 3 == 0) return new Color(112, 76, 46);
        return new Color(176, 126, 76);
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

    /// <summary>The outline of the outer plank along one side (0 to 5) of a platform, with a faint fill, laid over the platform's top (0.4.4).</summary>
    static Texture2D MakePlankOutline(GraphicsDevice gd, int side)
    {
        bool In(int x, int y) => InFlatHex(x, y, Iso.HexW) && FacePicker.PlankAt(x + 0.5f - Iso.HexW / 2f, y + 0.5f - Iso.HexH / 2f) == side;
        return Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
        {
            if (!In(x, y)) return Color.Transparent;
            bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.3f;
        });
    }

    /// <summary>
    /// The outline of one front side (0 south-west, 1 south, 2 south-east) of one level of a
    /// hex block w wide, with a faint fill. Same size and placement as the wall textures.
    /// </summary>
    static Texture2D MakeFaceOutline(GraphicsDevice gd, int w, int face)
    {
        bool In(int x, int y)
        {
            if (x < 0 || x >= w || WallFace(x, w) != face) return false;
            int ry = y - WallTop(x, w);
            return ry >= 0 && ry < LevelPx;
        }
        return Make(gd, w, w / 4 + LevelPx, (x, y) =>
        {
            if (!In(x, y)) return Color.Transparent;
            bool edge = !In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1);
            return edge ? Color.White : new Color(255, 255, 255) * 0.22f;
        });
    }

    /// <summary>
    /// The outline of a hex block w wide and one level tall: those of its top (bit 0) and three
    /// front sides (bits 1 to 3) that are asked for, as one shape. Its top-left goes at the
    /// top-left of the block's top.
    /// </summary>
    static Texture2D MakeBlockOutline(GraphicsDevice gd, int w, int faces)
    {
        int k = w / 4;
        bool In(int x, int y)
        {
            if (x < 0 || x >= w) return false;
            if (InFlatHex(x, y, w)) return (faces & 1) != 0;
            int ry = y - k - WallTop(x, w);
            return ry >= 0 && ry < LevelPx && (faces & (2 << WallFace(x, w))) != 0;
        }
        return Make(gd, w, w / 2 + LevelPx, (x, y) =>
            In(x, y) && !(In(x - 1, y) && In(x + 1, y) && In(x, y - 1) && In(x, y + 1)) ? Color.White : Color.Transparent);
    }

    /// <summary>
    /// The little hex block used for inventory icons (16x16): which part a pixel is.
    /// 0 nothing, 1 top, 2 to 4 the south-west, south and south-east sides, 5 outline.
    /// <paramref name="edge"/> is set on the top's rim.
    /// </summary>
    static int IconBlockPart(int x, int y, out bool edge)
    {
        float adx = MathF.Abs(x + 0.5f - 8f), py = y + 0.5f, tdy = MathF.Abs(py - 5.5f);
        edge = false;
        if (adx > 7f) return 0;
        if (tdy <= 3.5f && adx <= 7f - tdy * 0.999f)
        {
            edge = tdy > 2.6f || adx > 6f - tdy;
            return 1;
        }
        float lower = 5.5f + MathF.Min(3.5f, 7f - adx);
        if (py <= lower || py > lower + 6f) return 0;
        if (adx > 6f || py > lower + 5f) return 5;
        return x + 0.5f < 4.5f ? 2 : x + 0.5f > 11.5f ? 4 : 3;
    }

    static readonly Color Ink = new(28, 24, 30);

    /// <summary>
    /// The quest stars (Miller, 0.5.2), by category: green for Tutorial, gold for Main Story, silver for Side Quests.
    /// Each is a strip of square frames, a half turn of the star (art/ui/quest_star_*.png; tools/make_quest_stars.py).
    /// </summary>
    readonly Texture2D?[] _questStars = new Texture2D?[3];

    /// <summary>Seconds for the star to turn right round: slowly.</summary>
    public const double QuestStarTurn = 3.2;

    /// <summary>The star of a category as it stands at a moment of its slow turn: the strip, and the frame of it.</summary>
    public (Texture2D Strip, Rectangle Frame) QuestStar(Driftlanders.Core.Quests.QuestCategory category, double now)
    {
        int i = Math.Clamp((int)category, 0, 2);
        var tex = _questStars[i] ??= TryLoad(System.IO.Path.Combine("ui", $"quest_star_{(i == 0 ? "green" : i == 1 ? "gold" : "silver")}.png")) ?? Star;
        int size = tex.Height, frames = Math.Max(1, tex.Width / size);
        int frame = (int)(now / (QuestStarTurn / 2) * frames % frames);
        return (tex, new Rectangle(frame * size, 0, size, size));
    }

    /// <summary>The favorites star (0.5.2), full and as an outline; white, to be tinted.</summary>
    public Texture2D Star = null!, StarOutline = null!;

    void MakeStars(GraphicsDevice gd)
    {
        string[] rows =
        {
            ".....#.....",
            ".....#.....",
            "....#o#....",
            "....#o#....",
            "####ooo####",
            ".#ooooooo#.",
            "..#ooooo#..",
            "..#ooooo#..",
            ".#ooo#ooo#.",
            ".#o##.##o#.",
            ".##.....##.",
        };
        Star = FromRows(gd, rows, new() { ['#'] = Color.White, ['o'] = Color.White });
        StarOutline = FromRows(gd, rows, new() { ['#'] = Color.White });
    }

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
        int part = IconBlockPart(x, y, out bool edge);
        if (part == 0) return Color.Transparent;
        if (part == 5) return Ink;
        if (part == 1)
        {
            if (planed) return edge ? new Color(190, 148, 94) : y % 2 == 0 ? new Color(236, 200, 142) : new Color(214, 174, 114);
            if (edge) return new Color(96, 66, 42);
            float n = MathF.Max(MathF.Abs(y + 0.5f - 5.5f) / 3.5f, MathF.Abs(x + 0.5f - 8f) / 7f + MathF.Abs(y + 0.5f - 5.5f) / 7f);
            return (int)(n * 4f) % 2 == 0 ? new Color(206, 164, 104) : new Color(176, 132, 80);
        }
        float light = FaceLight[part - 2] + 0.1f;
        if (planed) return Shade((x % 4 == 1) ? new Color(196, 154, 98) : new Color(226, 188, 128), light);
        return Shade((x % 3 == 0) ? new Color(84, 58, 38) : new Color(112, 80, 52), light + 0.08f);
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

    /// <summary>A winged maple key: two seeds joined at the stalk, each with a papery wing.</summary>
    static Texture2D MakeMapleSeedIcon(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "................",
        "................",
        ".......oo.......",
        ".......oSo......",
        "......oSSo......",
        "....ooNNNNoo....",
        "...oWWNnnNWWo...",
        "..oWwWNooNWwWo..",
        ".oWwWWo..oWWwWo.",
        ".oWWwWo..oWwWWo.",
        "oWwWWo....oWWwWo",
        "oWWwo......owWWo",
        "oWwo........owWo",
        ".oo..........oo.",
        "................",
        "................",
    }, new() { ['o'] = Ink, ['S'] = new Color(96, 60, 40), ['N'] = new Color(150, 84, 48), ['n'] = new Color(112, 58, 36), ['W'] = new Color(226, 170, 96), ['w'] = new Color(190, 124, 66) });

    /// <summary>A pine, until its PixelLab picture is in: three tiers of dark needles narrowing to a point, on a short pale trunk.</summary>
    static Texture2D MakePine(GraphicsDevice gd, int w, int h, int variant)
    {
        float cx = w / 2f, baseY = h - 2, top = 1, foot = baseY - 6;
        var dark = new Color(22, 62, 52); var mid = new Color(34, 88, 66); var light = new Color(54, 116, 80); var hi = new Color(92, 150, 100);
        var bark = new Color(122, 104, 88); var barkDark = new Color(86, 72, 62); var outline = new Color(14, 32, 30);
        bool In(int x, int y)
        {
            float t = (y + 0.5f - top) / (foot - top);
            if (t < 0 || t > 1) return false;
            float tier = t * 3f - MathF.Floor(t * 3f);   // each tier flares out, then steps back in
            float half = (w * 0.47f) * (0.16f + 0.84f * t) * (0.72f + 0.28f * tier) + (Hash.Unit(variant, y, 0, 65) - 0.5f) * 1.6f;
            return MathF.Abs(x + 0.5f - cx) <= half;
        }
        return Make(gd, w, h, (x, y) =>
        {
            if (In(x, y))
            {
                if (!In(x - 1, y) || !In(x + 1, y) || !In(x, y - 1) || !In(x, y + 1)) return outline;
                float t = (y + 0.5f - top) / (foot - top), tier = t * 3f - MathF.Floor(t * 3f);
                float l = -(x + 0.5f - cx) / (w * 0.5f) * 0.6f + (0.45f - tier) * 0.8f + (Hash.Unit(variant, x, y, 63) - 0.5f) * 0.3f;
                return l > 0.45f ? hi : l > 0.1f ? light : l > -0.25f ? mid : dark;
            }
            float dx = x + 0.5f - cx, half = 1.5f + variant * 0.5f;
            if (y > foot - 1 && y <= baseY && MathF.Abs(dx) <= half + 1f)
                return MathF.Abs(dx) > half || y == (int)baseY ? outline : dx > half * 0.2f ? barkDark : bark;
            return Color.Transparent;
        });
    }

    static Texture2D MakePineSapling(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "............",
        ".....oo.....",
        "....oLlo....",
        "....oLlo....",
        "...oLLllo...",
        "...oLllDo...",
        "..oLLlllDo..",
        "...oLllDo...",
        "..oLLlllDo..",
        ".oLLllllDDo.",
        "..oooSSooo..",
        "....oSSo....",
        "...oDDDDo...",
        "..oDDDDDDo..",
    }, new() { ['o'] = new Color(14, 32, 30), ['L'] = new Color(54, 116, 80), ['l'] = new Color(34, 88, 66), ['D'] = new Color(22, 62, 52), ['S'] = new Color(122, 104, 88) });

    static Texture2D MakePineconeIcon(GraphicsDevice gd) => FromRows(gd, new[]
    {
        "................",
        ".......oo.......",
        "......oSSo......",
        ".....oWNNno.....",
        "....oWNoNNno....",
        "....oNoWNoNo....",
        "...oWNNNoNNno...",
        "...oNoWNNoNno...",
        "...oWNoNNNono...",
        "...oNNNoWNNno...",
        "....oNoNNoNo....",
        "....oWNNoNno....",
        ".....oNoNno.....",
        "......oNno......",
        ".......oo.......",
        "................",
    }, new() { ['o'] = Ink, ['S'] = new Color(96, 70, 44), ['N'] = new Color(140, 98, 62), ['n'] = new Color(104, 70, 46), ['W'] = new Color(188, 146, 98) });

    /// <summary>Oak wood's colour as pine: paler and less saturated (Miller, 0.4.4). Ink lines stay as they are.</summary>
    static Color PineOf(Color c)
    {
        if (c.R + c.G + c.B < 90) return c;
        float grey = (c.R + c.G + c.B) / 3f;
        byte Ch(float v) => (byte)Math.Clamp((grey + (v - grey) * 0.5f) * 1.06f + 26f, 0, 255);
        return new Color(Ch(c.R), Ch(c.G), Ch(c.B), c.A);
    }

    /// <summary>A picture with every colour changed by a rule.</summary>
    static Texture2D Recolor(GraphicsDevice gd, Texture2D from, Func<Color, Color> rule)
    {
        var data = new Color[from.Width * from.Height];
        from.GetData(data);
        for (int i = 0; i < data.Length; i++) if (data[i].A != 0) data[i] = rule(data[i]);
        var t = Own(new Texture2D(gd, from.Width, from.Height));
        t.SetData(data);
        return t;
    }

    /// <summary>Oak wood's colour as maple: a richer, darker red-brown (Miller, 0.4.4). Ink lines stay as they are.</summary>
    static Color MapleOf(Color c) => c.R + c.G + c.B < 90 ? c : new Color((byte)(c.R * 0.72f), (byte)(c.G * 0.5f), (byte)(c.B * 0.44f), c.A);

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

    /// <summary>How dark the ground gets right at a wall's foot, and how far out (world px from its middle line) the shade reaches.</summary>
    public const float WallFootDark = 0.42f, WallFootReach = 7.5f;
    /// <summary>
    /// The shade for walls leaving a hex's centre in the directions of <paramref name="mask"/>: darkest
    /// under the wall itself and fading out over a few pixels to either side, measured on the ground
    /// (not on screen), in a few flat steps so it stays pixel art. Where walls meet it is the darkest
    /// of them, not their sum, so corners aren't blotched.
    /// </summary>
    static Texture2D MakeWallFootShade(GraphicsDevice gd, int mask) => Make(gd, Iso.HexW, Iso.HexH, (x, y) =>
    {
        if (!InHex(x, y)) return Color.Transparent;
        const float sx = Iso.ColW / Hex.ColStep, sy = Iso.HexH / Hex.Width;   // screen px per world px
        float px = (x + 0.5f - Iso.HexW / 2f) / sx, py = (y + 0.5f - Iso.HexH / 2f) / sy;
        float best = float.MaxValue;
        for (int k = 0; k < 6; k++)
        {
            if ((mask & (1 << k)) == 0) continue;
            var (ex, ey) = Hex.Center(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr);
            ex /= 2; ey /= 2;   // to the edge, where the neighbour's own half takes over
            float t = Math.Clamp((px * ex + py * ey) / (ex * ex + ey * ey), 0f, 1f);
            float dx = px - ex * t, dy = py - ey * t;
            best = MathF.Min(best, MathF.Sqrt(dx * dx + dy * dy));
        }
        const float inner = 2f;   // about half the wall's thickness: under it, full strength
        float f = Math.Clamp(1f - (best - inner) / (WallFootReach - inner), 0f, 1f);
        f = MathF.Ceiling(f * f * 4f) / 4f;   // four flat steps
        return f <= 0 ? Color.Transparent : Color.Black * (WallFootDark * f);
    });

    static Texture2D Make(GraphicsDevice gd, int w, int h, Func<int, int, Color> pixel)
    {
        var data = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                data[y * w + x] = pixel(x, y);
        var tex = Own(new Texture2D(gd, w, h));
        tex.SetData(data);
        return tex;
    }

    /// <summary>
    /// Every picture this class has made or loaded, kept so that they are all let go in one place. (There was a line
    /// for each of them, and a new picture was easily left out.) Static because the makers are; there is one Art.
    /// </summary>
    static readonly List<Texture2D> Owned = new();

    static Texture2D Own(Texture2D tex) { Owned.Add(tex); return tex; }

    public void Dispose()
    {
        Atlas.Dispose();
        foreach (var t in Owned) t.Dispose();
        Owned.Clear();
        // What keeps pictures of its own lets go of them itself.
        Doll.Dispose();
        foreach (var mob in new[] { Spork, SporkMale, DoomDropper, Grablin, Herald, StoneHermit }) mob.Dispose();
    }
}
