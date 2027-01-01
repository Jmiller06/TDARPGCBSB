using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Placeholder art for the layered ground (walls by kind of cell, the ragged
/// tips under the Aetherroot), the tools, the dug blocks, ore and torches.
/// All generated in code; a PNG of the same name in art/ replaces an icon.
/// </summary>
public sealed partial class Art
{
    /// <summary>
    /// One level of a cell's three front sides (south-west 8 px, south 16, south-east 8) in one
    /// texture, by the TileKind of the cell. 32 x (8 + LevelPx); see WallTop for placement.
    /// </summary>
    public Texture2D[] CellWalls = null!;
    /// <summary>Ragged tips hanging under the lowest cell of a column, where it faces open sky. A few variants, laid out like CellWalls.</summary>
    public Texture2D[] Fringes = null!;
    public const int FringeLen = 10;
    /// <summary>The part of a wall texture w wide that holds one front side (0 south-west, 1 south, 2 south-east).</summary>
    public static Rectangle FaceRect(int face, int w, int h) => face == 0 ? new Rectangle(0, 0, w / 4, h) : face == 1 ? new Rectangle(w / 4, 0, w / 2, h) : new Rectangle(w - w / 4, 0, w / 4, h);
    public const int FringeVariants = 4;
    /// <summary>A placed torch, 7x15, base at bottom centre.</summary>
    public Texture2D TorchSprite = null!;
    /// <summary>The torch's shape in white, for drawing its outline.</summary>
    public Texture2D TorchMask = null!;
    /// <summary>A loose rock (two shapes) and a surface lump of stone with Incendium in it, each with its shape in white for outlines.</summary>
    public Texture2D[] RockSprites = null!, RockMasks = null!;
    public Texture2D NodeSprite = null!, NodeMask = null!;
    /// <summary>The same with Fero in it (0.4.4).</summary>
    public Texture2D FeroNodeSprite = null!, FeroNodeMask = null!;

    /// <summary>A plain Stone Node (0.4.4), then the same a twentieth smaller and a twentieth bigger: a Stone Hermit sitting still. Art: stone_node.png.</summary>
    public Texture2D[] StoneNodeSprites = null!, StoneNodeMasks = null!;
    /// <summary>A Rope Ladder (0.4.4) hanging against each side, 0 to 5: laid out by LadderLayout.</summary>
    public Texture2D[] Ladders = null!;
    /// <summary>The rope ends of a ladder's top, lying on the top of what it hangs from, by the side of that hex they come up over: the size of a hex top.</summary>
    public Texture2D[] LadderEnds = null!;
    /// <summary>The Stone Hermit up on its legs, in the size of a plain Stone Node. Art: art/mobs/stone_hermit_*.png.</summary>
    public MobSprites StoneHermit = null!;

    static readonly Color IncendiumHot = new(255, 150, 40), IncendiumCore = new(255, 226, 120);
    static readonly Color FeroRust = new(170, 92, 54), FeroDark = new(112, 66, 48);
    static readonly Color AetherDark = new(52, 48, 78), AetherVein = new(120, 214, 208);

    void BuildTerrainArt(GraphicsDevice gd)
    {
        int kinds = Enum.GetValues<TileKind>().Length;
        CellWalls = new Texture2D[kinds];
        for (int k = 1; k < kinds; k++) CellWalls[k] = MakeCellWall(gd, (TileKind)k);
        Fringes = new Texture2D[FringeVariants];
        for (int v = 0; v < FringeVariants; v++) Fringes[v] = MakeFringe(gd, v);

        var steel = new Dictionary<char, Color> { ['o'] = Ink, ['S'] = new Color(170, 176, 186), ['W'] = new Color(230, 236, 240), ['H'] = new Color(150, 104, 62) };
        // Sky Ferium tools (0.5.1): stone tools edged with meteoric iron. The stand-ins are stone grey with a dark blue-grey head.
        var fero = new Dictionary<char, Color> { ['o'] = Ink, ['S'] = SkyFeroMid, ['W'] = SkyFeroGlint, ['H'] = new Color(150, 104, 62) };
        Icons[ItemId.SimpleAxe] = TryLoad("icon_simple_axe.png") ?? FromRows(gd, AxeRows, steel);
        Icons[ItemId.FeroAxe] = TryLoad("icon_sky_ferium_axe.png") ?? FromRows(gd, AxeRows, fero);
        Icons[ItemId.SimpleShovel] = TryLoad("icon_simple_shovel.png") ?? FromRows(gd, ShovelRows, steel);
        Icons[ItemId.FeroShovel] = TryLoad("icon_sky_ferium_shovel.png") ?? FromRows(gd, ShovelRows, fero);
        Icons[ItemId.SimplePickaxe] = TryLoad("icon_simple_pickaxe.png") ?? FromRows(gd, PickaxeRows, steel);
        Icons[ItemId.FeroPickaxe] = TryLoad("icon_sky_ferium_pickaxe.png") ?? FromRows(gd, PickaxeRows, fero);
        // Hoes (0.3.1): a blade lashed with fiber to the top of the handle, hanging down to the right.
        var fiber = new Color(206, 188, 124);
        Icons[ItemId.StoneHoe] = TryLoad("icon_stone_hoe.png") ?? FromRows(gd, HoeRows,
            new() { ['o'] = Ink, ['S'] = new Color(132, 134, 142), ['W'] = new Color(184, 186, 194), ['D'] = new Color(98, 100, 110), ['H'] = new Color(150, 104, 62), ['F'] = fiber });
        Icons[ItemId.FeroHoe] = TryLoad("icon_sky_ferium_hoe.png") ?? FromRows(gd, HoeRows,
            new() { ['o'] = Ink, ['S'] = SkyFeroMid, ['W'] = SkyFeroGlint, ['D'] = SkyFeroDark, ['H'] = new Color(150, 104, 62), ['F'] = fiber });

        Icons[ItemId.GrassBlock] = TryLoad("icon_grass_block.png") ?? MakeBlockIcon(gd, TileKind.Grass);
        Icons[ItemId.LushGrassBlock] = TryLoad("icon_lush_grass_block.png") ?? MakeBlockIcon(gd, TileKind.GrassDark);
        Icons[ItemId.DirtBlock] = TryLoad("icon_dirt_block.png") ?? MakeBlockIcon(gd, TileKind.Dirt);
        Icons[ItemId.Gravel] = TryLoad("icon_gravel.png") ?? MakeBlockIcon(gd, TileKind.Gravel);
        Icons[ItemId.StoneBlock] = TryLoad("icon_stone_block.png") ?? MakeBlockIcon(gd, TileKind.Stone);
        Icons[ItemId.MarbleBlock] = TryLoad("icon_marble_block.png") ?? MakeBlockIcon(gd, TileKind.Marble);
        Icons[ItemId.Aetherite] = TryLoad("icon_aetherite.png") ?? MakeBlockIcon(gd, TileKind.Aetherite);
        Icons[ItemId.BasaltBlock] = TryLoad("icon_basalt_block.png") ?? MakeBlockIcon(gd, TileKind.Basalt);
        for (int v = 0; v < 4; v++)
            Icons[(ItemId)((int)ItemId.OathPolishedGround + v)] = TryLoad($"icon_{System.IO.Path.GetFileNameWithoutExtension(OathFiles[v])}_ground.png") ?? MakeBlockIcon(gd, (TileKind)((int)TileKind.OathPolished + v));

        Icons[ItemId.Incendium] = TryLoad("icon_incendium.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = IncendiumHot, ['B'] = new Color(214, 84, 30), ['W'] = IncendiumCore });
        // Sky Fero (0.5.1) is meteoric iron, dark and glinting; Fero from under the ground keeps the rusty chunk.
        Icons[ItemId.Fero] = TryLoad("icon_sky_fero.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = SkyFeroMid, ['B'] = SkyFeroDark, ['W'] = SkyFeroGlint });
        Icons[ItemId.DeepFero] = TryLoad("icon_fero.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = FeroRust, ['B'] = FeroDark, ['W'] = new Color(214, 140, 92) });
        Icons[ItemId.RawSpam] = TryLoad("icon_raw_spam.png") ?? FromRows(gd, SpamRows,
            new() { ['o'] = Ink, ['P'] = new Color(238, 150, 150), ['p'] = new Color(208, 112, 118), ['W'] = new Color(252, 214, 208), ['f'] = new Color(250, 236, 220) });
        Spork = new MobSprites(gd, "spork", TryLoad, FromRows(gd, SporkRows,
            new() { ['o'] = Ink, ['B'] = new Color(122, 86, 62), ['b'] = new Color(92, 62, 46), ['L'] = new Color(168, 128, 96), ['S'] = new Color(214, 150, 140), ['e'] = Ink, ['t'] = new Color(240, 232, 214) }));
        SporkMale = new MobSprites(gd, "spork_male", TryLoad, FromRows(gd, SporkRows,
            new() { ['o'] = Ink, ['B'] = new Color(122, 86, 62), ['b'] = new Color(92, 62, 46), ['L'] = new Color(168, 128, 96), ['S'] = new Color(214, 150, 140), ['e'] = Ink, ['t'] = new Color(240, 232, 214) }));
        // PixelLab art in art/mobs/doom_dropper_*.png (the _walk_ strips are its hop); without the files, a grey lump and the Incendium chunk in green.
        DoomDropper = new MobSprites(gd, "doom_dropper", TryLoad, FromRows(gd, RockRowsA,
            new() { ['o'] = Ink, ['S'] = new Color(138, 140, 150), ['W'] = new Color(182, 186, 196), ['D'] = new Color(98, 100, 112) }));
        // Night Grablin (0.3.2): PixelLab art in art/mobs/grablin_*.png; without it, a hunched little green raccoon.
        Grablin = new MobSprites(gd, "grablin", TryLoad, FromRows(gd, GrablinRows,
            new() { ['o'] = Ink, ['G'] = new Color(92, 128, 64), ['g'] = new Color(62, 92, 46), ['L'] = new Color(150, 176, 120), ['M'] = new Color(34, 52, 30), ['e'] = new Color(250, 226, 90) }));
        // Herald of Serenity (0.4.3): PixelLab art in art/mobs/herald_*.png (herald_idle_* its float); without it, a pale figure with a halo.
        Herald = new MobSprites(gd, "herald", TryLoad, FromRows(gd, HeraldRows,
            new() { ['o'] = new Color(70, 64, 104), ['W'] = new Color(244, 242, 250), ['w'] = new Color(204, 204, 226), ['Y'] = new Color(244, 206, 104), ['e'] = new Color(96, 110, 230), ['C'] = new Color(196, 200, 250) }));
        Icons[ItemId.GrablinFur] = TryLoad("icon_grablin_fur.png") ?? FromRows(gd, FurRows,
            new() { ['o'] = Ink, ['G'] = new Color(92, 128, 64), ['g'] = new Color(62, 92, 46), ['L'] = new Color(150, 176, 120) });
        Icons[ItemId.GrablinFurCloak] = TryLoad("icon_grablin_fur_cloak.png") ?? Icons[ItemId.GrablinFur];   // 0.3.3
        Icons[ItemId.SporkLeather] = TryLoad("icon_spork_leather.png") ?? Icons[ItemId.RawSpam];   // 0.3.3
        Icons[ItemId.GrablinFurHat] = TryLoad("icon_grablin_fur_hat.png") ?? Icons[ItemId.GrablinFur];
        Icons[ItemId.LeatherTrousers] = TryLoad("icon_leather_trousers.png") ?? Icons[ItemId.SporkLeather];
        Icons[ItemId.SurvivorBoots] = TryLoad("icon_survivor_boots.png") ?? Icons[ItemId.SporkLeather];
        Icons[ItemId.LeatherTunic] = TryLoad("icon_leather_tunic.png") ?? Icons[ItemId.GrablinFurCloak];
        Icons[ItemId.DoomCore] = TryLoad("icon_doom_core.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = new Color(70, 220, 110), ['B'] = new Color(28, 140, 72), ['W'] = new Color(190, 255, 200) });
        Icons[ItemId.OakPlanks] = TryLoad("icon_oak_planks.png") ?? FromRows(gd, PlankRows,
            new() { ['o'] = Ink, ['P'] = new Color(226, 188, 128), ['p'] = new Color(196, 154, 98), ['d'] = new Color(150, 112, 70) });
        Icons[ItemId.Stick] = TryLoad("icon_stick.png") ?? FromRows(gd, StickRows,
            new() { ['o'] = Ink, ['H'] = new Color(150, 104, 62), ['h'] = new Color(112, 78, 46) });
        var torch = new Dictionary<char, Color> { ['o'] = Ink, ['H'] = new Color(150, 104, 62), ['A'] = IncendiumHot, ['W'] = IncendiumCore, ['B'] = new Color(214, 84, 30) };
        Icons[ItemId.Torch] = TryLoad("icon_torch.png") ?? FromRows(gd, TorchIconRows, torch);
        TorchSprite = TryLoad("torch.png") ?? FromRows(gd, TorchRows, torch);
        var torchPixels = new Color[TorchSprite.Width * TorchSprite.Height];
        TorchSprite.GetData(torchPixels);
        TorchMask = Make(gd, TorchSprite.Width, TorchSprite.Height, (x, y) => torchPixels[y * TorchSprite.Width + x].A > 0 ? Color.White : Color.Transparent);
        var stone = new Dictionary<char, Color> { ['o'] = Ink, ['S'] = new Color(138, 140, 150), ['W'] = new Color(182, 186, 196), ['D'] = new Color(98, 100, 112),
            ['A'] = IncendiumHot, ['C'] = IncendiumCore, ['B'] = new Color(214, 84, 30) };
        Icons[ItemId.Rock] = TryLoad("icon_rock.png") ?? FromRows(gd, RockIconRows, stone);
        RockSprites = new[] { TryLoad("rock.png") ?? FromRows(gd, RockRowsA, stone), TryLoad("rock_2.png") ?? FromRows(gd, RockRowsB, stone) };
        NodeSprite = TryLoad("incendium_node.png") ?? FromRows(gd, NodeRows, stone);
        RockMasks = new[] { MaskOf(gd, RockSprites[0]), MaskOf(gd, RockSprites[1]) };
        NodeMask = MaskOf(gd, NodeSprite);
        // Sky Fero Node (Miller, 0.5.1: "more like meteorites that fell from the sky than natural upheavals, so give them a little crater"): a pitted dark lump in a scorched dish with a thrown-up rim.
        FeroNodeSprite = TryLoad("sky_fero_node.png") ?? FromRows(gd, SkyFeroNodeRows, new()
        {
            ['o'] = Ink, ['M'] = SkyFeroMid, ['m'] = SkyFeroDark, ['H'] = new Color(128, 136, 154), ['G'] = SkyFeroGlint, ['p'] = new Color(24, 25, 32),
            ['r'] = new Color(118, 104, 92), ['R'] = new Color(84, 72, 64), ['e'] = new Color(48, 42, 40), ['E'] = new Color(34, 30, 30), ['a'] = new Color(224, 120, 50),
        });
        FeroNodeMask = MaskOf(gd, FeroNodeSprite);
        var lump = TryLoad("stone_node.png") ?? FromRows(gd, StoneNodeRows, stone);
        StoneNodeSprites = new[] { lump, Resized(gd, lump, 1f - Core.Sim.StoneHermit.SizeOff), Resized(gd, lump, 1f + Core.Sim.StoneHermit.SizeOff) };
        StoneNodeMasks = Array.ConvertAll(StoneNodeSprites, t => MaskOf(gd, t));
        StoneHermit = new MobSprites(gd, "stone_hermit", TryLoad, FromRows(gd, StoneHermitRows, new(stone) { ['A'] = new Color(240, 132, 40), ['B'] = new Color(190, 84, 24) }));
        Icons[ItemId.RawHermitMeat] = TryLoad("icon_raw_hermit_meat.png") ?? FromRows(gd, SpamRows,
            new() { ['o'] = Ink, ['P'] = new Color(248, 238, 230), ['p'] = new Color(226, 84, 58), ['W'] = new Color(255, 252, 248), ['f'] = new Color(232, 214, 206) });
        Icons[ItemId.CookedHermitMeat] = TryLoad("icon_cooked_hermit_meat.png") ?? FromRows(gd, SpamRows,
            new() { ['o'] = Ink, ['P'] = new Color(238, 198, 132), ['p'] = new Color(190, 62, 36), ['W'] = new Color(252, 226, 170), ['f'] = new Color(150, 94, 48) });
        // Rope Ladder (0.4.4): fiber ropes and stick rungs; the ones on the sides away from the light a shade darker.
        Color rope = new(212, 190, 138), rung = new(150, 106, 62);
        Ladders = new Texture2D[6];
        for (int side = 0; side < 6; side++)
        {
            int its = side;
            float shade = side is 1 or 0 ? 0.86f : 1f;
            Ladders[side] = TryLoad($"rope_ladder_{side}.png") ?? Make(gd, LadderLayout.W, LadderLayout.H, (x, y) =>
                LadderLayout.At(its, x + 0.5f - LadderLayout.Anchor.X, y + 0.5f - LadderLayout.Anchor.Y) switch { 3 => Shade(rope, shade), 2 => Shade(rung, shade), _ => Color.Transparent });
        }
        LadderEnds = new Texture2D[6];
        for (int side = 0; side < 6; side++)
        {
            int its = side;
            LadderEnds[side] = Make(gd, Iso.HexW, Iso.HexH, (x, y) => LadderLayout.OnRopeEnd(its, x + 0.5f - Iso.HexW / 2f, y + 0.5f - Iso.HexH / 2f) ? rope : Color.Transparent);
        }
        Icons[ItemId.RopeLadder] = TryLoad("icon_rope_ladder.png") ?? Make(gd, 16, 16, (x, y) =>
            x is 4 or 11 ? (y % 4 == 3 ? Shade(rope, 0.85f) : rope) : x > 4 && x < 11 && y % 4 == 1 ? (x is 5 or 10 ? Shade(rung, 0.8f) : rung) : Color.Transparent);
        Icons[ItemId.BloodQuartz] = TryLoad("icon_blood_quartz.png") ?? FromRows(gd, BloodQuartzRows,
            new() { ['o'] = Ink, ['R'] = new Color(176, 30, 48), ['r'] = new Color(118, 16, 38), ['L'] = new Color(222, 84, 92), ['W'] = new Color(250, 190, 188), ['A'] = FeroRust, ['B'] = FeroDark, ['C'] = new Color(214, 140, 92) });
    }

    /// <summary>
    /// The same picture that much smaller or bigger, to whole pixels and by at least one each way, so its pixels stay the size
    /// of everyone else's. (Columns and rows are left out or doubled in the middle, where it doesn't show.)
    /// </summary>
    static Texture2D Resized(GraphicsDevice gd, Texture2D from, float scale)
    {
        var src = new Color[from.Width * from.Height];
        from.GetData(src);
        static int To(int n, float by) => n + Math.Sign(by - 1f) * Math.Max(1, (int)MathF.Round(n * MathF.Abs(by - 1f)));
        int w = To(from.Width, scale), h = To(from.Height, scale);
        static int At(int i, int now, int was) => i < Math.Min(now, was) / 2 ? i : Math.Max(Math.Min(now, was) / 2 - 1, i + was - now);
        return Make(gd, w, h, (x, y) => src[At(y, h, from.Height) * from.Width + At(x, w, from.Width)]);
    }

    static Texture2D MaskOf(GraphicsDevice gd, Texture2D sprite)
    {
        var pixels = new Color[sprite.Width * sprite.Height];
        sprite.GetData(pixels);
        return Make(gd, sprite.Width, sprite.Height, (x, y) => pixels[y * sprite.Width + x].A > 0 ? Color.White : Color.Transparent);
    }


    /// <summary>Colours of a kind of cell seen from the side.</summary>
    static Color WallColor(TileKind kind) => kind switch
    {
        TileKind.Dirt or TileKind.TilledSoil => new Color(118, 86, 58),
        TileKind.FertileTilledSoil => new Color(78, 54, 36),
        TileKind.Gravel => new Color(128, 122, 114),
        TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre => new Color(112, 112, 122),
        TileKind.Aetherroot => AetherDark,
        TileKind.Marble => new Color(214, 212, 206),
        TileKind.Aetherite => new Color(208, 214, 222),
        TileKind.Basalt => BasaltMid,
        _ => new Color(126, 92, 62),   // earth under grass
    };

    /// <summary>
    /// One level of the three front sides of a kind of cell, each lit by the way it faces.
    /// </summary>
    Texture2D MakeCellWall(GraphicsDevice gd, TileKind kind)
    {
        if (kind == TileKind.Basalt) return MakeBasaltSides(gd, 0, 0, 0);
        if (kind.Oath() > 0)
            return MakeOath(gd, Iso.HexW, Iso.HexW / 4 + LevelPx, (x, y) =>
            {
                int row = y - WallTop(x, Iso.HexW);
                return row < 0 || row >= LevelPx ? Color.Transparent : OathGround(kind, x + 19, row + 27, (FaceLight[WallFace(x, Iso.HexW)] + 0.3f) * (row == LevelPx - 1 ? 0.86f : 1f));
            });
        int salt = (int)kind * 2;
        var veins = kind == TileKind.Aetherite ? AetheriteVeins(Iso.HexW, LevelPx, 500) : null;
        var stone = kind == TileKind.Aetherite ? _aetheriteStone : null;
        return Make(gd, Iso.HexW, Iso.HexW / 4 + LevelPx, (x, y) =>
        {
            int ry = y - WallTop(x, Iso.HexW), face = WallFace(x, Iso.HexW);
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            float light = FaceLight[face];
            var c = WallColor(kind);
            float n = Hash.Unit(salt, x, y, 31);
            float blob = Hash.Unit(salt, x / 2, ry / 2, 41);   // 2x2 lumps: pebbles, ore, veins
            switch (kind)
            {
                case TileKind.Grass or TileKind.GrassDark or TileKind.Flowers:
                    if (ry < 2) c = kind == TileKind.GrassDark ? new Color(54, 110, 54) : new Color(70, 130, 60);
                    break;
                case TileKind.Gravel:
                    if (blob < 0.3f) c = new Color(156, 150, 140);
                    else if (blob > 0.8f) c = new Color(98, 94, 90);
                    break;
                case TileKind.Stone:
                    if (ry == LevelPx - 1 || (x + ry / 6 * 5) % 9 == 0 && ry % 6 != 0) c = Shade(c, 0.82f);   // cracks between blocks
                    break;
                case TileKind.Marble:
                    if (ry == LevelPx - 1) c = Shade(c, 0.86f);
                    else if (MarbleVein(x, ry + x / 3)) c = MarbleVeinColor;
                    break;
                case TileKind.Aetherite:
                    if (ry == LevelPx - 1) c = Shade(c, 0.86f);
                    // Slanting veins, closer set than on top so a one-level side shows a few: blue one way, gold the other.
                    else c = stone != null ? AetheriteStone(x + 19, ry + 27) : AetheriteAt(veins!, x, ry, c);
                    break;
                case TileKind.IncendiumOre:
                    if (blob < 0.24f) c = n < 0.4f ? IncendiumCore : IncendiumHot;
                    break;
                case TileKind.FeroOre:
                    if (blob < 0.26f) c = n < 0.5f ? FeroRust : FeroDark;
                    break;
                case TileKind.Aetherroot:
                    // Pale root-like veins wandering down through dark rock.
                    int wander = (int)(Hash.Unit(salt, 0, ry / 3, 51) * 3f);
                    if ((x + wander) % 6 == 2) c = ry % 5 == 4 ? AetherDark : AetherVein;
                    else if (n < 0.2f) c = Shade(c, 0.8f);
                    break;
            }
            // Ore and veins keep their own brightness: they're what you're looking for.
            bool bright = c == IncendiumHot || c == IncendiumCore || c == AetherVein;
            if (!bright)
            {
                // The PixelLab Aetherite is polished: no grain.
                if (stone == null && n < 0.15f) c = Shade(c, 0.88f);
                else if (stone == null && n > 0.9f) c = Shade(c, 1.08f);
                c = Shade(c, light);
            }
            else if (c == AetherVein) c = Shade(c, light);
            return c;
        });
    }

    /// <summary>Root tips hanging under the island's lowest rock: uneven teeth of Aetherroot.</summary>
    static Texture2D MakeFringe(GraphicsDevice gd, int variant) => Make(gd, Iso.HexW, Iso.HexW / 4 + FringeLen, (x, y) =>
    {
        int ry = y - WallTop(x, Iso.HexW);
        float light = FaceLight[WallFace(x, Iso.HexW)];
        float len = 2f + Hash.Unit(variant * 2, x / 2, 0, 61) * 7f;
        if (ry < 0 || ry >= len) return Color.Transparent;
        return (x / 2) % 3 == 1 && ry > 1 ? Shade(AetherVein, light * 0.85f) : Shade(AetherDark, light * (1f - ry * 0.03f));
    });

    /// <summary>A little hex block of ground for the inventory: its top over its side.</summary>
    Texture2D MakeBlockIcon(GraphicsDevice gd, TileKind kind)
    {
        var veins = kind == TileKind.Aetherite ? AetheriteVeins(16, 16, 700) : null;
        bool stone = kind == TileKind.Aetherite && _aetheriteStone != null;
        return Make(gd, 16, 16, (x, y) =>
    {
        int part = IconBlockPart(x, y, out _);
        if (part == 0) return Color.Transparent;
        if (part == 5) return Ink;
        if (kind == TileKind.Basalt) return part == 1 ? Shade(Tiled(_basaltTex, x + 6, y * 2 + 4), 1.5f) : Shade(Tiled(_basaltTex, x + 6, 30), (FaceLight[part - 2] + 0.14f) * 1.5f);
        if (kind.Oath() > 0) return part == 1 ? OathGround(kind, x + 20, y * 2 + 14, 1.9f) : OathGround(kind, x + 20, y + 30, (FaceLight[part - 2] + 0.14f) * 1.9f);
        float n = Hash.Unit((int)kind, x, y, 88);
        if (part == 1)
        {
            var t = TileColor(kind);
            if (n < 0.2f) t = Shade(t, 0.86f); else if (n > 0.88f) t = Shade(t, 1.1f);
            if (stone) t = AetheriteStone(x + 20, y * 2 + 14);
            else if (veins != null) t = AetheriteAt(veins, x, y, t);
            return t;
        }
        var c = WallColor(kind);
        float lower = 5.5f + MathF.Min(3.5f, 7f - MathF.Abs(x + 0.5f - 8f));
        if (kind == TileKind.Grass && y + 0.5f < lower + 1.5f) c = new Color(70, 130, 60);
        if (n < 0.2f) c = Shade(c, 0.86f);
        if (stone) c = AetheriteStone(x + 20, y + 30);
        else if (veins != null) c = AetheriteAt(veins, x, y, c);
        return Shade(c, FaceLight[part - 2] + 0.14f);
    });
    }

    static readonly string[] AxeRows =
    {
        "................", "..........oooo..", ".........oSSSSo.", "........oSWSSSSo", "........oSSSSSSo", ".......oHoSSSSo.",
        "......oHHooooo..", ".....oHHo.......", "....oHHo........", "...oHHo.........", "..oHHo..........", ".oHHo...........",
        "oHHo............", "oHo.............", ".o..............", "................",
    };

    static readonly string[] HoeRows =
    {
        "................",
        "................",
        "........oooo....",
        ".......oHHFFo...",
        "......oHHoFFSoo.",
        ".....oHHo.oSWSSo",
        "....oHHo..oSWSDo",
        "...oHHo...oSSSDo",
        "..oHHo.....oSSDo",
        ".oHHo......oSSo.",
        "oHHo........oo..",
        "oHo.............",
        ".o..............",
        "................",
        "................",
        "................",
    };

    static readonly string[] ShovelRows =
    {
        "................",
        "..........ooo...",
        ".........oSSSo..",
        "........oSWSSSo.",
        "........oSSSSSo.",
        "........oSSSSo..",
        ".......oHoSSo...",
        "......oHHooo....",
        ".....oHHo.......",
        "....oHHo........",
        "...oHHo.........",
        "..oHHo..........",
        ".oHHHo..........",
        "oHoHo...........",
        ".oHo............",
        "..o.............",
    };

    static readonly string[] PickaxeRows =
    {
        "................",
        "....ooooooo.....",
        "...oSSWSSSSoo...",
        "..oSoooooSSSSo..",
        "..oo....oHSSSSo.",
        ".......oHHooSSo.",
        "......oHHo.oSSo.",
        ".....oHHo...oSo.",
        "....oHHo....oSo.",
        "...oHHo......o..",
        "..oHHo..........",
        ".oHHo...........",
        "oHHo............",
        "oHo.............",
        ".o..............",
        "................",
    };

    /// <summary>The Spork, a six-legged wild pig. Replacement art: art/mobs/spork_*.png (see art/README.md).</summary>
    public MobSprites Spork = null!;
    /// <summary>The Spork boar (0.3.3): thicker, darker fur on its back and long tusks. Art: art/mobs/spork_male_*.png (tools/make_male_spork_art.py).</summary>
    public MobSprites SporkMale = null!;
    /// <summary>The Doom Dropper, a stone skull (its arms taken off in 0.3.3, tools/remove_doom_arms.py). Replacement art: art/mobs/doom_dropper_*.png.</summary>
    public MobSprites DoomDropper = null!;
    /// <summary>The Night Grablin, a hunched green raccoon. Replacement art: art/mobs/grablin_*.png.</summary>
    public MobSprites Grablin = null!;
    public MobSprites Herald = null!;

    readonly Dictionary<string, Texture2D?> _portraits = new();

    /// <summary>A speech-box portrait from art/portraits/NAME.png (0.4.3), loaded the first time it is asked for; null if missing.</summary>
    public Texture2D? Portrait(string name)
    {
        if (!_portraits.TryGetValue(name, out var tex)) _portraits[name] = tex = TryLoad(System.IO.Path.Combine("portraits", name + ".png"));
        return tex;
    }

    static readonly string[] HeraldRows =
    {
        ".....YYYY.....",
        "....Y....Y....",
        "....YooooY....",
        "....oWWWWo....",
        "....oeWWeo....",
        ".....oWWo.....",
        "CC..oWWWWo..CC",
        ".CCoWWwwWWoCC.",
        "..CoWwWWwWoC..",
        "...oWWWWWWo...",
        "....oWWWWo....",
        "....oWWWWo....",
        "....oWwwWo....",
        ".....oWWo.....",
        ".....oWWo.....",
        ".....oWwo.....",
        "......oo......",
    };

    // Placeholder Night Grablin, side on, facing right: back arched up high, head low, ringed tail, yellow eye.
    static readonly string[] GrablinRows =
    {
        "....oooo......",
        "..ooGGGGoo....",
        ".oMoGGGGGGo...",
        "oGgoGGGGGGGo..",
        "oMgoGGGGGGGGo.",
        ".ogGGGGGGGGLMo",
        "..ooGGGgGGLeMo",
        "...ogo.ogoLLLo",
        "...ogo..ogooo.",
        "...oo....oo...",
    };

    static readonly string[] FurRows =
    {
        "................",
        "................",
        "......o..o......",
        "....o.oGoGo.o...",
        "...oGoGGGGGoGo..",
        "..oGGGGgGGGGGo..",
        "..oGgGGGGGgGGGo.",
        ".oGGGGLGGGGGgGo.",
        ".oGgGGGGGgGGGGo.",
        "..oGGGgGGGGLGo..",
        "..oGGGGGGgGGGo..",
        "...ooGGGGGGoo...",
        ".....oooooo.....",
        "................",
        "................",
        "................",
    };

    // Placeholder Spork, side on, facing right: bristly back, snout, three pairs of legs.
    static readonly string[] SporkRows =
    {
        "....................",
        "...bobobobo.........",
        "..obBBBBBBBboo.oo...",
        ".oBBBBBBBBBBBBoBBo..",
        "oBBBBBBBBBBBBBBBeBo.",
        "oBBBBBBBBBBBBBBBBSSo",
        "oBLLBBBBBBBBBBBBtSSo",
        ".oLLLLLLLLLLLLBBooo.",
        "..oboooboooboooo....",
        "..obo.obo..obo......",
        "..obo.obo..obo......",
        "..oo..oo...oo.......",
    };

    static readonly string[] SpamRows =
    {
        "................",
        "................",
        "................",
        "....oooooooo....",
        "...oWWWWWWWWo...",
        "..oWPPPPPPPPPo..",
        "..oPPfPPPPPPPo..",
        "..oPPPPPPfPPPo..",
        "..oPPPPPPPPPPo..",
        "..oPfPPPPPPPpo..",
        "..oPPPPPPPpppo..",
        "..opppppppppo...",
        "...ooooooooo....",
        "................",
        "................",
        "................",
    };

    static readonly string[] ChunkRows =
    {
        "................",
        "................",
        "......oooo......",
        ".....oAAWAo.....",
        "....oAWWAABoo...",
        "...oAAWAABBAAo..",
        "..oAAAAABBAWAAo.",
        "..oBAAABBAAWWAo.",
        ".oBBAABBAAAAWAo.",
        ".oBBBBBAAAAAABo.",
        ".oABBBAAWAAABBo.",
        "..oAABAAAAABBo..",
        "...ooAAABBBoo...",
        ".....ooooooo....",
        "................",
        "................",
    };

    static readonly string[] PlankRows =
    {
        "................",
        "................",
        ".oooooooooooooo.",
        ".oPPPPPPPpPPPPo.",
        ".oPPpPPPPPPPPPo.",
        ".oddddddddddddo.",
        ".oPPPPPpPPPPPPo.",
        ".oPpPPPPPPPpPPo.",
        ".oddddddddddddo.",
        ".oPPPPPPPPpPPPo.",
        ".oPPPpPPPPPPPPo.",
        ".oddddddddddddo.",
        ".oooooooooooooo.",
        "................",
        "................",
        "................",
    };

    static readonly string[] StickRows =
    {
        "................",
        "............oo..",
        "...........oHHo.",
        "..........oHho..",
        ".........oHho...",
        "........oHho....",
        ".......oHho.....",
        "......oHhoo.....",
        ".....oHhoHo.....",
        "....oHho.o......",
        "...oHho.........",
        "..oHho..........",
        ".oHho...........",
        ".oho............",
        "..o.............",
        "................",
    };

    static readonly string[] TorchIconRows =
    {
        "................",
        "...........o....",
        "..........oAo...",
        ".........oAWAo..",
        ".........oAWWAo.",
        "........oBAWAo..",
        "........oBBAo...",
        ".......oHooo....",
        "......oHHo......",
        ".....oHHo.......",
        "....oHHo........",
        "...oHHo.........",
        "..oHHo..........",
        ".oHHo...........",
        ".oHo............",
        "..o.............",
    };

    static readonly string[] RockRowsA =
    {
        "..ooo...",
        ".oWWSo..",
        "oWSSSSo.",
        "oSSSDDo.",
        ".oDDDo..",
        "..ooo...",
    };

    static readonly string[] RockRowsB =
    {
        "...oo....",
        "..oWSoo..",
        ".oWSSSDo.",
        ".oSSDDDo.",
        "..ooooo..",
    };

    /// <summary>A surface lump of stone with Fero in it (0.4.4): blockier than the Incendium one, with rusty bands.</summary>
    static readonly string[] FeroNodeRows =
    {
        "....oooooo.....",
        "...oWWWSSSoo...",
        "..oWWSAACSSSo..",
        ".oWSSABBACSSDo.",
        ".oSSSSBBASSSDDo",
        "oWSACSSSSSDDDDo",
        "oSABBACSSSACDDo",
        "oSSBBASSDABBADo",
        ".oDDDDDDDDBBDo.",
        "..ooooooooooo..",
    };

    /// <summary>A Sky Fero Node (0.5.1): a meteorite, pitted and glinting, sat in the crater it made. The dish is 25 wide; its middle row is the hex's.</summary>
    static readonly string[] SkyFeroNodeRows =
    {
        ".........ooooooo.........",
        ".......ooMHHHMMMoo.......",
        "......oMHGHMMpMMmmo......",
        ".....oMHHMpMMMGMmmmo.....",
        "..rrroMHMMMMpMMMmpmmorrr.",
        ".rrRRoMMpMMGMMMmmmmmoRRrr",
        "rrReeEommMMMMpmmmpmoEeeRr",
        "rRReeeEoommmmmmmmooEeeeRr",
        ".rRReeeEEoooooooEEeaeeRr.",
        "..rrRReeeeEEEEEeeeeRRrr..",
        "....rrrRRRRRRRRRRRrrr....",
    };

    public static readonly Color SkyFeroMid = new(78, 84, 100), SkyFeroDark = new(46, 49, 62), SkyFeroGlint = new(206, 218, 236);

    /// <summary>A plain surface lump of stone (0.4.4).</summary>
    static readonly string[] StoneNodeRows =
    {
        "....oooooo.....",
        "...oWWWSSSoo...",
        "..oWWSSSSSSSo..",
        ".oWSSSSSSDSSDo.",
        ".oSSSDSSSSSDDDo",
        "oWSSDSSSSSDDDDo",
        "oSSSSSSDSSSDDDo",
        "oSSDSSSSDDSDDDo",
        ".oDDDDDDDDDDDo.",
        "..ooooooooooo..",
    };

    /// <summary>A stand-in for the Stone Hermit's art: the lump up on orange legs, claws in front.</summary>
    static readonly string[] StoneHermitRows =
    {
        "....oooooo...o.o....",
        "...oWWWSSSoo.A.A....",
        "..oWWSSSSSSSoA.A....",
        ".oWSSSSSSDSSDAAAoAA.",
        ".oSSSDSSSSSDDDoAA.A.",
        "oWSSDSSSSSDDDDoAAA..",
        "oSSSSSSDSSSDDDoAA.A.",
        "oSSDSSSSDDSDDDoAAA..",
        ".oDDDDDDDDDDDo......",
        "..ooooooooooo.......",
        ".A..A....A..A.......",
        "A...B....B...A......",
    };

    /// <summary>Blood Quartz (0.4.4): a cluster of cloudy red points on a crust of Fero.</summary>
    static readonly string[] BloodQuartzRows =
    {
        "................",
        ".......oo.......",
        "......oWLo......",
        "......oLRo.oo...",
        "..oo.oWLRroLRo..",
        ".oWLooLLRroLRo..",
        ".oLRRoLRRroRro..",
        "..oLRoLLRroRro..",
        "..oLRrLRRrRRro..",
        "...oRRLRWrRro...",
        "..oAoRRRRrroAo..",
        "..oACARRrrACBo..",
        ".oBAAACABAABBBo.",
        ".oBBABBAABBABBo.",
        "..ooBBBoBBBooo..",
        "....ooo.ooo.....",
    };

    static readonly string[] NodeRows =
    {
        ".....oooo......",
        "...ooWWSSoo....",
        "..oWWSSACSSo...",
        ".oWSSSSBASSSoo.",
        ".oSSACSSSSDDDSo",
        "oWSSBASSSACDDDo",
        "oSSSSSSDSBADDDo",
        "oSSDDSSDDDDDDDo",
        ".oDDDDDDDDDDDo.",
        "..ooooooooooo..",
    };

    static readonly string[] RockIconRows =
    {
        "................",
        "................",
        "................",
        "......oooo......",
        "....ooWWWSoo....",
        "...oWWWSSSSSo...",
        "..oWWSSSSSSSDo..",
        "..oWSSSSSSSDDo..",
        ".oWSSSSSSSDDDDo.",
        ".oSSSSSSDDDDDDo.",
        ".oSSSDDDDDDDDDo.",
        "..oDDDDDDDDDDo..",
        "...oooooooooo...",
        "................",
        "................",
        "................",
    };

    static readonly string[] TorchRows =
    {
        "...o...",
        "..oAo..",
        "..oWAo.",
        ".oAWAo.",
        ".oAWWo.",
        ".oBAAo.",
        "..oBo..",
        "..oHo..",
        "..oHo..",
        "..oHo..",
        "..oHo..",
        "..oHo..",
        "..oHo..",
        "..oHo..",
        "...o...",
    };
}
