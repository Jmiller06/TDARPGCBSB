using System.Collections.Generic;
using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// What the panels of the inventory screen share (0.3): the pictures and font, the quick slots, where the mouse
/// is, whether the screen is open, what is being dragged, and what the game says about crafting stations.
/// </summary>
public sealed class UiState
{
    public readonly Art Art;
    public readonly PixelFont Font;
    public readonly Toolbar Toolbar = new();
    public UiState(Art art, PixelFont font) { Art = art; Font = font; }

    /// <summary>Is the inventory screen open.</summary>
    public bool Open;
    /// <summary>Is the Character panel open (0.3.3). It opens and shuts apart from the inventory.</summary>
    public bool CharacterOpen;
    /// <summary>Is the Talent panel open (0.4.1, T). Beside the Character panel when that is open.</summary>
    public bool TalentsOpen;
    /// <summary>Is the quest screen open (0.5.2, L).</summary>
    public bool QuestsOpen;
    /// <summary>Called to show or hide a quest on the objective tracker (0.5.2).</summary>
    public Action<string, bool>? TrackRequested;
    /// <summary>What is typed in the inventory's search box (Miller, 0.4.1), and whether the box has the keys.</summary>
    public string Search = "";
    public bool SearchFocused;
    /// <summary>Called to put a point in a talent (0.4.1).</summary>
    public Action<Talent>? TalentRequested;
    /// <summary>The player's own state, for the Character panel. Set by the game.</summary>
    public Func<PlayerState?>? Me;
    /// <summary>The player's display name. Set by the game.</summary>
    public Func<string>? MyName;
    /// <summary>Called to put on an item: in this slot, or with none wherever it goes (0.3.3).</summary>
    public Action<ItemId, EquipSlot?>? EquipRequested;
    /// <summary>Called to take off what is in a slot (0.3.3).</summary>
    public Action<EquipSlot>? UnequipRequested;
    public Point Mouse;
    /// <summary>The items starred in the description panel (Miller, 0.5.2): they lead the inventory list. Kept with the game's options, so they are the same in every world.</summary>
    public HashSet<ItemId> Favorites = new();
    /// <summary>Called when a star is turned on or off, to keep the change.</summary>
    public Action? FavoritesChanged;
    public double Now;
    /// <summary>The item whose description and recipes are shown, or None.</summary>
    public ItemId Inspected;
    /// <summary>0: one at a time. 1 (Shift): up to five. 2 (Ctrl+Shift): as many as the materials make.</summary>
    public int CraftMode;

    // Dragging: an item from the list, or a toolbar slot.
    public ItemId DragItem;
    public int DragFromSlot = -1;
    public Point DragStart;
    public bool Dragging;

    /// <summary>Called when the player presses CRAFT on a recipe.</summary>
    public Action<Recipe, int>? CraftRequested;
    /// <summary>Is a crafting station of this kind near the player now? Set by the game (0.2.4). Unset: none is.</summary>
    public Func<CraftStation, bool>? StationNear;
    /// <summary>What the kiln in reach holds, or null with none near. Set by the game.</summary>
    public Func<KilnFuel?>? KilnNear;
    /// <summary>How many crafts the fuel in reach allows. Set by the game.</summary>
    public Func<int>? KilnCrafts;
    /// <summary>Called when the player presses one of the fuel panel's buttons.</summary>
    public Action<KilnAction>? KilnUse;

    public bool AtStation(CraftStation station) => station == CraftStation.None || StationNear?.Invoke(station) == true;

    /// <summary>Can this recipe be made now: everything it takes in hand, and its station (if any) near.</summary>
    public bool CanMake(Inventory inv, Recipe recipe) => Crafting.CanCraft(inv, recipe) && AtStation(recipe.Station) && !Cold(recipe);

    /// <summary>A kiln recipe with a kiln near, but no fuel in it (0.2.4).</summary>
    public bool Cold(Recipe recipe) => recipe.Station == CraftStation.Kiln && AtStation(recipe.Station) && (KilnCrafts?.Invoke() ?? 0) <= 0;

    /// <summary>"Low Quality Leather" for a material class (0.3.3).</summary>
    public static string ClassName(MaterialClass c) => c switch { MaterialClass.LowQualityLeather => "Low Quality Leather", MaterialClass.WoodPlanks => "Wood Planks", MaterialClass.WoodLog => "Wood Log", MaterialClass.WoodBeam => "Wood Beam", _ => c.ToString() };

    public static string NeedsText(Recipe recipe) => StationItem(recipe.Station) is var st && st != ItemId.None ? $"Needs a {ItemCatalog.Get(st).Name}" : "";

    public static ItemId StationItem(CraftStation station) => station switch
    {
        CraftStation.Workbench => ItemId.Workbench,
        CraftStation.MasonrySlab => ItemId.MasonrySlab,
        CraftStation.Kiln => ItemId.StoneKiln,
        _ => ItemId.None,
    };

    /// <summary>How many a press of CRAFT makes right now.</summary>
    public int CraftBatch(Inventory inv, Recipe recipe)
    {
        int most = Crafting.MaxCrafts(inv, recipe);
        if (recipe.Station == CraftStation.Kiln) most = Math.Min(most, KilnCrafts?.Invoke() ?? 0);   // a craft burns a craft's worth of fuel
        return CraftMode == 2 ? most : CraftMode == 1 ? Math.Min(5, most) : Math.Min(1, most);
    }
}

/// <summary>
/// One panel of the inventory screen (0.3): where it is, whether it shows, how it is drawn. Each panel keeps its own
/// state (scroll, hover, slide) and reads what is shared from <see cref="UiState"/>. <see cref="InventoryUi"/> owns
/// the panels and passes the mouse and keys to them in order. Everything is in 640x360 view pixels.
/// <para>A new panel: subclass this, add it to <see cref="InventoryUi"/>'s list, and call its input from Update.</para>
/// </summary>
public abstract class UiPanel
{
    // Where the inventory sits; the other panels are laid out against it.
    protected const int PanelX = 366, PanelY = 18, PanelW = 266, PanelH = 300;   // 44 wider for the Craftable tab (0.2.4)
    /// <summary>Width of a scrollbar.</summary>
    protected const int BarW = 5;
    protected static readonly Color StarGold = new(255, 214, 90);
    protected static readonly Color Bg = new Color(16, 20, 32) * 0.86f, Line = new(90, 110, 150);

    protected readonly UiState Ui;
    protected Art Art => Ui.Art;
    protected PixelFont Font => Ui.Font;
    protected Toolbar Toolbar => Ui.Toolbar;
    protected UiPanel(UiState ui) => Ui = ui;

    /// <summary>The part of the screen it covers when shown.</summary>
    public abstract Rectangle Rect { get; }
    /// <summary>Is it on screen now.</summary>
    public abstract bool Shown { get; }
    /// <summary>Is this point on the panel, so a click there is not a click on the world.</summary>
    public virtual bool Contains(Point m) => Shown && Rect.Contains(m);
    public abstract void Draw(SpriteBatch sb, Inventory inv);

    protected void Outline(SpriteBatch sb, Rectangle r, Color c)
    {
        sb.Draw(Art.Pixel, new Rectangle(r.X, r.Y, r.Width, 1), c);
        sb.Draw(Art.Pixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), c);
        sb.Draw(Art.Pixel, new Rectangle(r.X, r.Y, 1, r.Height), c);
        sb.Draw(Art.Pixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), c);
    }

    /// <summary>A filled box with a border: the body of a panel or card.</summary>
    protected void Box(SpriteBatch sb, Rectangle r, Color fill, Color border)
    {
        sb.Draw(Art.Pixel, r, fill);
        Outline(sb, r, border);
    }

    public static string Wrap(string text, int width)
    {
        int perLine = Math.Max(8, width / PixelFont.Advance);
        var words = text.Split(' ');
        var sb = new System.Text.StringBuilder();
        int len = 0;
        foreach (var w in words)
        {
            if (len > 0 && len + 1 + w.Length > perLine) { sb.Append('\n'); len = 0; }
            else if (len > 0) { sb.Append(' '); len++; }
            sb.Append(w);
            len += w.Length;
        }
        return sb.ToString();
    }

    /// <summary>What a recipe input's count reads: how many you have of it, over how many it takes: "5/1" (Miller, 0.3.3).</summary>
    static string HaveText(Inventory inv, Recipe recipe, ItemStack input) => $"{Crafting.Have(inv, recipe, input)}/{input.Count}";

    /// <summary>How wide a recipe line is drawn, in the ordinary font or the small one.</summary>
    protected int RecipeLineWidth(Inventory inv, Recipe recipe, bool small = false)
    {
        int w = 0;
        foreach (var input in recipe.Inputs) w += InputWidth(HaveText(inv, recipe, input), small);
        return w + 10 + 18 + Font.Measure($"x{recipe.Output.Count}");
    }

    int InputWidth(string text, bool small) => small ? 17 + SmallWidth(text) + 3 : 18 + Font.Measure(text) + 4;

    /// <summary>
    /// A recipe on one line: what goes in, each with how many you have of it over how many it takes, an arrow, what
    /// comes out. Parts you are short of are faded and red. Given <paramref name="maxWidth"/>, a line that would be
    /// wider uses small figures, and if it still does not fit, the inputs that are left go on a second line under it.
    /// Returns how many lines it took.
    /// </summary>
    protected int DrawRecipeLine(SpriteBatch sb, Inventory inv, Recipe recipe, int x, int y, int maxWidth = int.MaxValue)
    {
        bool small = RecipeLineWidth(inv, recipe) > maxWidth;
        int x0 = x, right = x0 + maxWidth, lines = 1;
        int tail = 10 + 18 + Font.Measure($"x{recipe.Output.Count}");
        for (int k = 0; k < recipe.Inputs.Length; k++)
        {
            var input = recipe.Inputs[k];
            string n = HaveText(inv, recipe, input);
            // The last input has to leave room for the arrow and what comes out; the others only for themselves.
            int need = InputWidth(n, small) + (k == recipe.Inputs.Length - 1 ? tail : 0);
            if (x + need > right && x > x0 && lines == 1) { x = x0; y += 18; lines = 2; }
            bool enough = Crafting.Have(inv, recipe, input) >= input.Count;   // any of its class, where the recipe takes a class (0.3.3)
            sb.Draw(Art.Icons[input.Id], new Vector2(x, y), Color.White * (enough ? 1f : 0.45f));
            var colour = enough ? Color.White : new Color(255, 130, 130);
            if (small) DrawSmall(sb, n, new Vector2(x + 17, y + 7), colour);
            else Font.Draw(sb, n, new Vector2(x + 18, y + 5), colour);
            x += InputWidth(n, small);
        }
        Font.Draw(sb, ">", new Vector2(x, y + 5), Color.White * 0.6f);
        x += 10;
        sb.Draw(Art.Icons[recipe.Output.Id], new Vector2(x, y), Color.White);
        Font.Draw(sb, $"x{recipe.Output.Count}", new Vector2(x + 18, y + 5), Color.White);
        return lines;
    }

    // ---- Small figures (3 by 5) for counts that would not fit in the ordinary font.
    static readonly Dictionary<char, string> SmallGlyphs = new()
    {
        ['0'] = "111101101101111", ['1'] = "010110010010111", ['2'] = "111001111100111", ['3'] = "111001111001111",
        ['4'] = "101101111001001", ['5'] = "111100111001111", ['6'] = "111100111101111", ['7'] = "111001001010010",
        ['8'] = "111101111101111", ['9'] = "111101111001111", ['/'] = "001001010100100", ['x'] = "000101010101000",
    };

    protected static int SmallWidth(string text) => text.Length * 4 - 1;

    /// <summary>Draws figures in the small font, with a drop shadow like the ordinary one.</summary>
    protected void DrawSmall(SpriteBatch sb, string text, Vector2 at, Color color)
    {
        foreach (var (shift, c) in new[] { (new Vector2(1, 1), new Color(0, 0, 0, 200)), (Vector2.Zero, color) })
        {
            float x = at.X + shift.X;
            foreach (char ch in text)
            {
                if (SmallGlyphs.TryGetValue(ch, out var g))
                    for (int k = 0; k < 15; k++)
                        if (g[k] == '1') sb.Draw(Art.Pixel, new Rectangle((int)x + k % 3, (int)(at.Y + shift.Y) + k / 3, 1, 1), c);
                x += 4;
            }
        }
    }
}
