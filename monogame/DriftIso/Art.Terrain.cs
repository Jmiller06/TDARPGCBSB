using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>
/// Placeholder art for the layered ground (walls by kind of cell, the ragged
/// tips under the Aetherroot), the tools, the dug blocks, ore and torches.
/// All generated in code; a PNG of the same name in art/ replaces an icon.
/// </summary>
public sealed partial class Art
{
    /// <summary>One level of wall under a hex's lower-left / lower-right edge, by the TileKind of the cell. 16 x (5 + LevelPx).</summary>
    public Texture2D[] CellWallLeft = null!, CellWallRight = null!;
    /// <summary>Ragged tips hanging under the lowest cell of a column, where it faces open sky. A few variants, 16 x 14.</summary>
    public Texture2D[] FringeLeft = null!, FringeRight = null!;
    public const int FringeVariants = 4;
    /// <summary>A placed torch, 7x15, base at bottom centre.</summary>
    public Texture2D TorchSprite = null!;

    static readonly Color IncendiumHot = new(255, 150, 40), IncendiumCore = new(255, 226, 120);
    static readonly Color FeroRust = new(170, 92, 54), FeroDark = new(112, 66, 48);
    static readonly Color AetherDark = new(52, 48, 78), AetherVein = new(120, 214, 208);

    void BuildTerrainArt(GraphicsDevice gd)
    {
        int kinds = Enum.GetValues<TileKind>().Length;
        CellWallLeft = new Texture2D[kinds];
        CellWallRight = new Texture2D[kinds];
        for (int k = 1; k < kinds; k++)
        {
            CellWallLeft[k] = MakeCellWall(gd, true, (TileKind)k);
            CellWallRight[k] = MakeCellWall(gd, false, (TileKind)k);
        }
        FringeLeft = new Texture2D[FringeVariants];
        FringeRight = new Texture2D[FringeVariants];
        for (int v = 0; v < FringeVariants; v++)
        {
            FringeLeft[v] = MakeFringe(gd, true, v);
            FringeRight[v] = MakeFringe(gd, false, v);
        }

        var steel = new Dictionary<char, Color> { ['o'] = Ink, ['S'] = new Color(170, 176, 186), ['W'] = new Color(230, 236, 240), ['H'] = new Color(150, 104, 62) };
        var fero = new Dictionary<char, Color> { ['o'] = Ink, ['S'] = FeroRust, ['W'] = new Color(226, 150, 96), ['H'] = new Color(150, 104, 62) };
        Icons[ItemId.FeroAxe] = TryLoad("icon_fero_axe.png") ?? FromRows(gd, AxeRows, fero);
        Icons[ItemId.SimpleShovel] = TryLoad("icon_simple_shovel.png") ?? FromRows(gd, ShovelRows, steel);
        Icons[ItemId.FeroShovel] = TryLoad("icon_fero_shovel.png") ?? FromRows(gd, ShovelRows, fero);
        Icons[ItemId.SimplePickaxe] = TryLoad("icon_simple_pickaxe.png") ?? FromRows(gd, PickaxeRows, steel);
        Icons[ItemId.FeroPickaxe] = TryLoad("icon_fero_pickaxe.png") ?? FromRows(gd, PickaxeRows, fero);

        Icons[ItemId.GrassBlock] = TryLoad("icon_grass_block.png") ?? MakeBlockIcon(gd, TileKind.Grass);
        Icons[ItemId.DirtBlock] = TryLoad("icon_dirt_block.png") ?? MakeBlockIcon(gd, TileKind.Dirt);
        Icons[ItemId.Gravel] = TryLoad("icon_gravel.png") ?? MakeBlockIcon(gd, TileKind.Gravel);
        Icons[ItemId.StoneBlock] = TryLoad("icon_stone_block.png") ?? MakeBlockIcon(gd, TileKind.Stone);

        Icons[ItemId.Incendium] = TryLoad("icon_incendium.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = IncendiumHot, ['B'] = new Color(214, 84, 30), ['W'] = IncendiumCore });
        Icons[ItemId.Fero] = TryLoad("icon_fero.png") ?? FromRows(gd, ChunkRows,
            new() { ['o'] = Ink, ['A'] = FeroRust, ['B'] = FeroDark, ['W'] = new Color(214, 140, 92) });
        Icons[ItemId.OakPlanks] = TryLoad("icon_oak_planks.png") ?? FromRows(gd, PlankRows,
            new() { ['o'] = Ink, ['P'] = new Color(226, 188, 128), ['p'] = new Color(196, 154, 98), ['d'] = new Color(150, 112, 70) });
        Icons[ItemId.Stick] = TryLoad("icon_stick.png") ?? FromRows(gd, StickRows,
            new() { ['o'] = Ink, ['H'] = new Color(150, 104, 62), ['h'] = new Color(112, 78, 46) });
        var torch = new Dictionary<char, Color> { ['o'] = Ink, ['H'] = new Color(150, 104, 62), ['A'] = IncendiumHot, ['W'] = IncendiumCore, ['B'] = new Color(214, 84, 30) };
        Icons[ItemId.Torch] = TryLoad("icon_torch.png") ?? FromRows(gd, TorchIconRows, torch);
        TorchSprite = TryLoad("torch.png") ?? FromRows(gd, TorchRows, torch);
    }

    void DisposeTerrainArt()
    {
        foreach (var t in CellWallLeft) t?.Dispose();
        foreach (var t in CellWallRight) t?.Dispose();
        foreach (var t in FringeLeft) t.Dispose();
        foreach (var t in FringeRight) t.Dispose();
        TorchSprite.Dispose();
    }

    /// <summary>Colours of a kind of cell seen from the side.</summary>
    static Color WallColor(TileKind kind) => kind switch
    {
        TileKind.Dirt => new Color(118, 86, 58),
        TileKind.Gravel => new Color(128, 122, 114),
        TileKind.Stone or TileKind.IncendiumOre or TileKind.FeroOre => new Color(112, 112, 122),
        TileKind.Aetherroot => AetherDark,
        _ => new Color(126, 92, 62),   // earth under grass
    };

    /// <summary>
    /// One level of wall of a kind of cell. Same placement as the old walls:
    /// top-left at the hex's lower-left corner (left) or bottom point (right).
    /// </summary>
    static Texture2D MakeCellWall(GraphicsDevice gd, bool left, TileKind kind)
    {
        float light = left ? 0.80f : 0.62f;
        int salt = (int)kind * 2 + (left ? 0 : 1);
        return Make(gd, 16, 5 + LevelPx, (x, y) =>
        {
            float top = left ? x * 5f / 16f : 5f - (x + 1) * 5f / 16f;
            float ry = y - top;
            if (ry < 0 || ry >= LevelPx) return Color.Transparent;
            var c = WallColor(kind);
            float n = Hash.Unit(salt, x, y, 31);
            float blob = Hash.Unit(salt, x / 2, (int)ry / 2, 41);   // 2x2 lumps: pebbles, ore, veins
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
                    if ((int)ry == LevelPx - 1 || (x + (int)ry / 6 * 5) % 9 == 0 && (int)ry % 6 != 0) c = Shade(c, 0.82f);   // cracks between blocks
                    break;
                case TileKind.IncendiumOre:
                    if (blob < 0.24f) c = n < 0.4f ? IncendiumCore : IncendiumHot;
                    break;
                case TileKind.FeroOre:
                    if (blob < 0.26f) c = n < 0.5f ? FeroRust : FeroDark;
                    break;
                case TileKind.Aetherroot:
                    // Pale root-like veins wandering down through dark rock.
                    int wander = (int)(Hash.Unit(salt, 0, (int)ry / 3, 51) * 3f);
                    if ((x + wander) % 6 == 2) c = (int)ry % 5 == 4 ? AetherDark : AetherVein;
                    else if (n < 0.2f) c = Shade(c, 0.8f);
                    break;
            }
            // Ore and veins keep their own brightness: they're what you're looking for.
            bool bright = c == IncendiumHot || c == IncendiumCore || c == AetherVein;
            if (!bright)
            {
                if (n < 0.15f) c = Shade(c, 0.88f);
                else if (n > 0.9f) c = Shade(c, 1.08f);
                c = Shade(c, light);
            }
            else if (c == AetherVein) c = Shade(c, left ? 0.8f : 0.6f);
            return c;
        });
    }

    /// <summary>Root tips hanging under the island's lowest rock: uneven teeth of Aetherroot.</summary>
    static Texture2D MakeFringe(GraphicsDevice gd, bool left, int variant)
    {
        float light = left ? 0.80f : 0.62f;
        return Make(gd, 16, 5 + 10, (x, y) =>
        {
            float top = left ? x * 5f / 16f : 5f - (x + 1) * 5f / 16f;
            float ry = y - top;
            float len = 2f + Hash.Unit(variant * 2 + (left ? 0 : 1), x / 2, 0, 61) * 7f;
            if (ry < 0 || ry >= len) return Color.Transparent;
            var c = (x / 2) % 3 == 1 && ry > 1 ? Shade(AetherVein, left ? 0.7f : 0.55f) : Shade(AetherDark, light * (1f - ry * 0.03f));
            return c;
        });
    }

    /// <summary>A little hex block of ground for the inventory: its top over its side.</summary>
    Texture2D MakeBlockIcon(GraphicsDevice gd, TileKind kind) => Make(gd, 16, 16, (x, y) =>
    {
        float px = x + 0.5f - 8f, py = y + 0.5f;
        float tdy = MathF.Abs(py - 5f), adx = MathF.Abs(px);
        bool inTop = adx <= 7f && tdy <= 4f - adx * 2f / 7f;
        float lower = 5f + 4f - adx * 2f / 7f;
        bool inSide = adx <= 7f && py > lower - 0.5f && py <= lower + 6f;
        float n = Hash.Unit((int)kind, x, y, 88);
        if (inTop)
        {
            var c = TileColor(kind);
            if (n < 0.2f) c = Shade(c, 0.86f); else if (n > 0.88f) c = Shade(c, 1.1f);
            return c;
        }
        if (inSide)
        {
            if (adx > 6.4f || py > lower + 5.2f) return Ink;
            var c = WallColor(kind);
            if (kind == TileKind.Grass && py < lower + 1.5f) c = new Color(70, 130, 60);
            if (n < 0.2f) c = Shade(c, 0.86f);
            return px < 0 ? c : Shade(c, 0.8f);
        }
        return Color.Transparent;
    });

    static readonly string[] AxeRows =
    {
        "................", "..........oooo..", ".........oSSSSo.", "........oSWSSSSo", "........oSSSSSSo", ".......oHoSSSSo.",
        "......oHHooooo..", ".....oHHo.......", "....oHHo........", "...oHHo.........", "..oHHo..........", ".oHHo...........",
        "oHHo............", "oHo.............", ".o..............", "................",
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
