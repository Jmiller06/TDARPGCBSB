using System.Collections.Generic;
using Driftlanders.Core.Items;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// Grub Roots (Miller, 0.2.4): "a small white tuber with a leafy green top sticking out of the ground"; the item "looks
/// like a curled larva with the green leafy end instead of a head", and there is a grilled one. PNGs of the same names
/// in art/ take the place of these.
/// </summary>
public sealed partial class Art
{
    /// <summary>The plant in the ground, its sprout, and their shapes for the selection outline.</summary>
    public Texture2D GrubPlant = null!, GrubPlantMask = null!, GrubSprout = null!, GrubSproutMask = null!;
    /// <summary>A little heart over a Spork in mating mode, and its outline over one you could feed.</summary>
    public Texture2D Heart = null!, HeartOutline = null!;

    static readonly string[] GrubPlantRows =
    {
        "....G.g....",
        ".G..Gg..g..",
        "..GgGGgGg..",
        "...GgGgG...",
        "....gGg....",
        "...oWWWo...",
        "..oWWsWWo..",
        "..dDdddDd..",
    };

    static readonly string[] GrubSproutRows =
    {
        "...G...",
        ".g.G.G.",
        "..gGg..",
        "...g...",
        ".dDdDd.",
    };

    static readonly string[] GrubIconRows =
    {
        "................",
        "..G..g..........",
        "...Gg.G.........",
        "..gGGGg.ooo.....",
        "...gGGooWWWoo...",
        "....ooWWWsWWWo..",
        "...oWWWsoooWWWo.",
        "...oWWoo...oWsWo",
        "....oo.....oWWWo",
        "...........oWsWo",
        "....oo....oWWWo.",
        "...oWWoo.ooWsWo.",
        "...oWsWWoWWWWo..",
        "....oWWWsWWoo...",
        ".....ooooooo....",
        "................",
    };

    static readonly string[] GrubSeedRows =
    {
        "................",
        "................",
        "................",
        "......oo........",
        ".....oGWo.......",
        ".....oWso.......",
        "......oo...oo...",
        "..........oGWo..",
        "...oo.....oWso..",
        "..oGWo.....oo...",
        "..oWso..........",
        "...oo...........",
        "................",
        "................",
        "................",
        "................",
    };

    static readonly string[] HeartRows =
    {
        ".rr.rr.",
        "rRRrRWr",
        "rRRRRRr",
        ".rRRRr.",
        "..rRr..",
        "...r...",
    };

    void BuildGrubArt(GraphicsDevice gd)
    {
        Color leaf = new(104, 196, 88), leafDark = new(58, 142, 64), white = new(246, 242, 228), crease = new(208, 198, 172);
        var raw = new Dictionary<char, Color> { ['o'] = Ink, ['G'] = leaf, ['g'] = leafDark, ['W'] = white, ['s'] = crease, ['d'] = new Color(98, 70, 48), ['D'] = new Color(132, 96, 64) };
        // Grilled: browned all over, the creases charred into grill lines, the leaves wilted.
        var grilled = new Dictionary<char, Color> { ['o'] = Ink, ['G'] = new Color(112, 124, 58), ['g'] = new Color(76, 86, 44), ['W'] = new Color(204, 142, 74), ['s'] = new Color(92, 54, 30) };
        GrubPlant = TryLoad("grub_root.png") ?? FromRows(gd, GrubPlantRows, raw);
        GrubSprout = TryLoad("grub_sprout.png") ?? FromRows(gd, GrubSproutRows, raw);
        GrubPlantMask = MaskOf(gd, GrubPlant);
        GrubSproutMask = MaskOf(gd, GrubSprout);
        Icons[ItemId.GrubRoot] = TryLoad("icon_grub_root.png") ?? FromRows(gd, GrubIconRows, raw);
        Icons[ItemId.GrilledGrubRoot] = TryLoad("icon_grilled_grub_root.png") ?? FromRows(gd, GrubIconRows, grilled);
        Icons[ItemId.GrubRootSeeds] = TryLoad("icon_grub_root_seeds.png") ?? FromRows(gd, GrubSeedRows, raw);
        Heart = FromRows(gd, HeartRows, new() { ['r'] = new Color(150, 30, 60), ['R'] = new Color(240, 80, 110), ['W'] = new Color(255, 200, 210) });
        HeartOutline = FromRows(gd, HeartRows, new() { ['r'] = Color.White });
    }

    void DisposeGrubArt()
    {
        GrubPlant.Dispose(); GrubPlantMask.Dispose(); GrubSprout.Dispose(); GrubSproutMask.Dispose(); Heart.Dispose(); HeartOutline.Dispose();
    }
}
