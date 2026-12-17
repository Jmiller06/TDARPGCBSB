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
    /// <summary>The player's own state, for the Character panel. Set by the game.</summary>
    public Func<PlayerState?>? Me;
    /// <summary>The player's display name. Set by the game.</summary>
    public Func<string>? MyName;
    /// <summary>Called to put on an item: in this slot, or with none wherever it goes (0.3.3).</summary>
    public Action<ItemId, EquipSlot?>? EquipRequested;
    /// <summary>Called to take off what is in a slot (0.3.3).</summary>
    public Action<EquipSlot>? UnequipRequested;
    public Point Mouse;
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
    public static string ClassName(MaterialClass c) => c switch { MaterialClass.LowQualityLeather => "Low Quality Leather", _ => c.ToString() };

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

    protected static string Wrap(string text, int width)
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

    /// <summary>A recipe on one line: what goes in, an arrow, what comes out. Parts you are short of are faded and red.</summary>
    protected void DrawRecipeLine(SpriteBatch sb, Inventory inv, Recipe recipe, int x, int y)
    {
        foreach (var input in recipe.Inputs)
        {
            bool enough = Crafting.Have(inv, recipe, input) >= input.Count;   // any of its class, where the recipe takes a class (0.3.3)
            sb.Draw(Art.Icons[input.Id], new Vector2(x, y), Color.White * (enough ? 1f : 0.45f));
            string n = $"x{input.Count}";
            Font.Draw(sb, n, new Vector2(x + 18, y + 5), enough ? Color.White : new Color(255, 130, 130));
            x += 20 + Font.Measure(n) + 4;
        }
        Font.Draw(sb, ">", new Vector2(x, y + 5), Color.White * 0.6f);
        x += 10;
        sb.Draw(Art.Icons[recipe.Output.Id], new Vector2(x, y), Color.White);
        Font.Draw(sb, $"x{recipe.Output.Count}", new Vector2(x + 18, y + 5), Color.White);
    }
}
