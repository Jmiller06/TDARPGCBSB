using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The description and crafting panel, which slides out to the left of the inventory: what an item is, and the
/// recipes it is made by or goes into, each with its CRAFT button.
/// </summary>
public sealed class ItemDetailPanel : UiPanel
{
    const int DetailW = 204, RecipeTop = PanelY + 122, RecipeRowH = 32;
    /// <summary>Width of the description's text, and where it starts: a line lower under a line of stats.</summary>
    public const int TextW = DetailW - 16;
    const int TextY = 52, StatsH = PixelFont.LineHeight + 2;
    /// <summary>Lines of description that fit above the recipes.</summary>
    public static int TextLines(bool stats) => (RecipeTop - PanelY - 18 - TextY - (stats ? StatsH : 0)) / PixelFont.LineHeight;
    static readonly Color StatName = new(170, 190, 225), StatBonus = new(150, 230, 140);
    const double SlideSeconds = 0.15;
    static readonly RasterizerState Clip = new() { ScissorTestEnable = true, CullMode = CullMode.None };

    ItemId _detailShown;          // what the panel draws: stays set while it slides shut
    float _slide;                 // 0 tucked behind the inventory, 1 fully out
    double _lastDraw;
    double _nextCraftRepeat;

    public ItemDetailPanel(UiState ui) : base(ui) { }

    /// <summary>Opens the panel for an item (None closes it).</summary>
    public void Inspect(ItemId item)
    {
        Ui.Inspected = item;
        if (item != ItemId.None && item != _detailShown) _recipeScroll = 0;
        if (item != ItemId.None) _detailShown = item;
    }

    /// <summary>The wheel turned with the mouse over the open panel: scrolls its recipes. False if the mouse is not on it.</summary>
    public bool Wheel(Point m, int dir)
    {
        if (!(Ui.Open && _slide > 0f && Ui.Inspected != ItemId.None && DetailRect.Contains(m) && m.X < PanelX)) return false;
        RecipeScroll += dir;
        return true;
    }

    /// <summary>The mouse on the panel: dragging the recipe scrollbar, and CRAFT, once per click, then (with no modifier) repeating while the button is held.</summary>
    public void Update(Inventory inv, bool down, bool wasDown, Point m)
    {
        bool open = Ui.Open && Ui.Inspected != ItemId.None;
        if (!down || !open) _recipeDrag = false;
        if (open && down && !wasDown && m.X < PanelX && StarRect.Contains(m))
        {
            if (!Ui.Favorites.Remove(Ui.Inspected)) Ui.Favorites.Add(Ui.Inspected);
            Ui.FavoritesChanged?.Invoke();
        }
        if (open && down && !wasDown && RecipeMaxScroll > 0 && m.X < PanelX
            && new Rectangle(RecipeTrack.X - 2, RecipeTop, BarW + 4, RecipeBarH).Contains(m))
        {
            var thumb = RecipeThumb;
            _recipeDrag = true;
            _recipeGrab = thumb.Contains(new Point(thumb.X, m.Y)) ? m.Y - thumb.Y : thumb.Height / 2;
        }
        if (_recipeDrag && RecipeMaxScroll > 0)
        {
            int room = RecipeBarH - RecipeThumb.Height;
            RecipeScroll = room <= 0 ? 0 : (int)MathF.Round((m.Y - _recipeGrab - RecipeTop) / (float)room * RecipeMaxScroll);
        }
        if (open && down && m.X < PanelX && !_recipeDrag)
        {
            foreach (var (recipe, _, button) in RecipeRows())
            {
                if (!button.Contains(m) || !Ui.CanMake(inv, recipe)) continue;
                if (!wasDown) { Ui.CraftRequested?.Invoke(recipe, Ui.CraftBatch(inv, recipe)); _nextCraftRepeat = Ui.Now + 0.4; }
                else if (Ui.CraftMode == 0 && Ui.Now >= _nextCraftRepeat) { Ui.CraftRequested?.Invoke(recipe, 1); _nextCraftRepeat = Ui.Now + 0.1; }
            }
        }
    }

    /// <summary>The panel eases out from behind the inventory, and back; it is clipped at the inventory's edge, so it never shows through that panel.</summary>
    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        float step = (float)(Math.Clamp(Ui.Now - _lastDraw, 0, 0.1) / SlideSeconds);
        _lastDraw = Ui.Now;
        _slide = Math.Clamp(_slide + (Ui.Open && Ui.Inspected != ItemId.None ? step : -step), 0f, 1f);
        if (!Ui.Open) _slide = 0f;
        if (_slide <= 0f) _detailShown = Ui.Inspected;
        if (!(Ui.Open && _slide > 0f && _detailShown != ItemId.None)) return;
        sb.End();
        sb.GraphicsDevice.ScissorRectangle = new Rectangle(0, 0, PanelX, WorldRenderer.ViewH);
        sb.Begin(samplerState: SamplerState.PointClamp, rasterizerState: Clip);
        DrawBody(sb, inv);
        sb.End();
        sb.Begin(samplerState: SamplerState.PointClamp);
    }

    // The recipe list scrolls a row at a time when an item has more recipes than fit (Miller, 0.2.3).
    /// <summary>How many recipes are scrolled off the top. Settable as a test aid.</summary>
    public int RecipeScroll { get => _recipeScroll; set => _recipeScroll = Math.Clamp(value, 0, RecipeMaxScroll); }
    int _recipeScroll, _recipeGrab;
    bool _recipeDrag;
    const int RecipeFit = (PanelY + PanelH - 14 - RecipeTop) / RecipeRowH, RecipeBarH = RecipeFit * RecipeRowH - 2;
    int RecipeCount => _detailShown == ItemId.None ? 0 : RecipeCatalog.ForItem(_detailShown).Count();
    int RecipeMaxScroll => Math.Max(0, RecipeCount - RecipeFit);
    Rectangle RecipeTrack => new(DetailRect.Right - 4 - BarW - 1, RecipeTop, BarW, RecipeBarH);
    Rectangle RecipeThumb
    {
        get
        {
            var t = RecipeTrack;
            int h = Math.Max(12, t.Height * RecipeFit / Math.Max(RecipeFit, RecipeCount));
            int max = RecipeMaxScroll;
            return new Rectangle(t.X, t.Y + (max == 0 ? 0 : (int)MathF.Round((t.Height - h) * (Math.Min(_recipeScroll, max) / (float)max))), t.Width, h);
        }
    }

    public override Rectangle Rect => DetailRect;
    public override bool Shown => Ui.Open && _slide > 0f;

    Rectangle DetailRect
    {
        get
        {
            float t = 1f - (1f - _slide) * (1f - _slide);   // ease out
            return new Rectangle(PanelX - (int)MathF.Round((DetailW - 1) * t), PanelY, DetailW, PanelH);
        }
    }

    /// <summary>The star that makes the item a favorite, or stops it being one (Miller, 0.5.2): at the right, level with "You have".</summary>
    Rectangle StarRect => new(DetailRect.Right - 21, DetailRect.Y + 28, 15, 15);

    /// <summary>Where each recipe of the shown item sits, and its CRAFT button.</summary>
    IEnumerable<(Recipe Recipe, Rectangle Row, Rectangle Button)> RecipeRows()
    {
        if (_detailShown == ItemId.None) yield break;
        var d = DetailRect;
        int y = RecipeTop;
        int max = RecipeMaxScroll, bar = max > 0 ? BarW + 3 : 0;
        foreach (var recipe in RecipeCatalog.ForItem(_detailShown).Skip(Math.Min(_recipeScroll, max)))
        {
            if (y + RecipeRowH > d.Bottom - 14) yield break;
            var row = new Rectangle(d.X + 4, y, d.Width - 8 - bar, RecipeRowH - 2);
            yield return (recipe, row, new Rectangle(row.Right - 40, row.Bottom - 15, 37, 13));   // beside the name, clear of a three-part recipe
            y += RecipeRowH;
        }
    }

    void DrawBody(SpriteBatch sb, Inventory inv)
    {
        Color bg = Bg, line = Line;
        var d = DetailRect;
        var def = ItemCatalog.Get(_detailShown);
        sb.Draw(Art.Pixel, d, bg);
        Outline(sb, d, line);

        // Top: what the item is.
        var iconBox = new Rectangle(d.X + 8, d.Y + 8, 36, 36);
        sb.Draw(Art.Pixel, iconBox, new Color(40, 52, 78) * 0.9f);
        Outline(sb, iconBox, line);
        sb.Draw(Art.Icons[_detailShown], new Vector2(iconBox.X + 2, iconBox.Y + 2), null, Color.White, 0, Vector2.Zero, 2f, SpriteEffects.None, 0);
        Font.Draw(sb, def.Name, new Vector2(d.X + 52, d.Y + 10), Color.White);
        string kind = def is WearableItem wear ? $"{wear.Weight} armor, {wear.Spot}" : def.Class != MaterialClass.None ? UiState.ClassName(def.Class)
            : (def.IsPlaceable ? "Placeable " : "") + def.Category;
        Font.Draw(sb, kind, new Vector2(d.X + 52, d.Y + 21), new Color(255, 230, 150) * 0.8f);
        bool wearing = def is WearableItem && Array.IndexOf(inv.Worn.ToBytes(), (byte)_detailShown) >= 0;
        Font.Draw(sb, $"You have {inv.Count(_detailShown)}" + (wearing ? ", wearing 1" : ""), new Vector2(d.X + 52, d.Y + 32), Color.White * 0.55f);
        // The star: gold and full on a favorite, an outline on anything else.
        bool starred = Ui.Favorites.Contains(_detailShown), overStar = StarRect.Contains(Ui.Mouse);
        Box(sb, StarRect, overStar ? new Color(70, 90, 130) : new Color(40, 52, 78) * 0.9f, overStar ? new Color(200, 215, 255) : line);
        sb.Draw(starred ? Art.Star : Art.StarOutline, new Vector2(StarRect.X + 2, StarRect.Y + 2), starred ? StarGold : Color.White * (overStar ? 0.9f : 0.55f));
        // Tools and equipment: their stats on a line of their own (Miller, 0.5.2), with what your talents add in green.
        int y = d.Y + TextY, x = d.X + 8;
        var stats = ItemStats.Of(def, Ui.Me?.Invoke()?.Talents ?? default);
        foreach (var stat in stats)
        {
            void Put(string text, Color colour) { Font.Draw(sb, text, new Vector2(x, y), colour); x += text.Length * PixelFont.Advance; }
            Put(stat.Name + " ", StatName);
            Put(stat.Value, Color.White);
            if (stat.Bonus != "") Put(" " + stat.Bonus, StatBonus);
            Put(stat.Unit + "  ", Color.White);
        }
        if (stats.Count > 0) y += StatsH;
        Font.Draw(sb, Wrap(def.Description, TextW), new Vector2(d.X + 8, y), Color.White * 0.85f);

        // Bottom: recipes it goes into.
        sb.Draw(Art.Pixel, new Rectangle(d.X + 4, RecipeTop - 18, d.Width - 8, 1), line);
        Font.Draw(sb, "Recipes", new Vector2(d.X + 8, RecipeTop - 12), Color.White * 0.6f);
        bool any = false;
        foreach (var (recipe, row, button) in RecipeRows())
        {
            any = true;
            // The recipe that makes this item comes first, marked in a warmer colour.
            bool makes = recipe.Output.Id == _detailShown;
            sb.Draw(Art.Pixel, row, makes ? new Color(78, 64, 40) * 0.75f : new Color(40, 52, 78) * 0.6f);
            // Up to where the station or fuel mark sits; a recipe of many parts takes the name's line for the rest of them (0.3.3).
            bool full = DrawRecipeLine(sb, inv, recipe, row.X + 4, row.Y + 2, button.Right - 22 - row.X - 4) > 1;
            // A recipe made at a station says so while you are away from one (0.2.4): the station's picture where CRAFT
            // would be, and with the mouse on the row, what it means in place of the name.
            bool away = recipe.Station != CraftStation.None && !Ui.AtStation(recipe.Station);
            bool cold = Ui.Cold(recipe);
            if (full) { }
            else if (away && row.Contains(Ui.Mouse)) Font.Draw(sb, UiState.NeedsText(recipe) + " nearby", new Vector2(row.X + 4, row.Y + 20), new Color(255, 200, 120));
            else if (cold && row.Contains(Ui.Mouse)) Font.Draw(sb, "The kiln needs fuel", new Vector2(row.X + 4, row.Y + 20), new Color(255, 200, 120));
            else if (row.Contains(Ui.Mouse) && recipe.Inputs.Select(recipe.ClassOf).FirstOrDefault(c => c != MaterialClass.None) is var cls && cls != MaterialClass.None)
                Font.Draw(sb, $"Any {UiState.ClassName(cls)}", new Vector2(row.X + 4, row.Y + 20), new Color(255, 230, 150) * 0.85f);
            else Font.Draw(sb, ItemCatalog.Get(recipe.Output.Id).Name, new Vector2(row.X + 4, row.Y + 20), Color.White * 0.7f);
            if (away)
            {
                var mark = new Rectangle(button.Right - 20, button.Y - 3, 20, 18);
                sb.Draw(Art.Pixel, mark, new Color(70, 50, 30));
                Outline(sb, mark, new Color(255, 200, 120));
                if (Art.Icons.TryGetValue(UiState.StationItem(recipe.Station), out var station)) sb.Draw(station, new Vector2(mark.X + 2, mark.Y + 1), Color.White);
            }
            else if (cold)
            {
                // At a kiln with nothing to burn: the fuel's picture where CRAFT would be.
                var mark = new Rectangle(button.Right - 20, button.Y - 3, 20, 18);
                sb.Draw(Art.Pixel, mark, new Color(70, 50, 30));
                Outline(sb, mark, new Color(255, 200, 120));
                sb.Draw(Art.Icons[ItemId.Charcoal], new Vector2(mark.X + 2, mark.Y + 1), Color.White * 0.8f);
            }
            // CRAFT only shows when you hold everything the recipe needs, where it can be made.
            else if (Crafting.CanCraft(inv, recipe))
            {
                bool hot = button.Contains(Ui.Mouse);
                sb.Draw(Art.Pixel, button, hot ? new Color(96, 150, 90) : new Color(62, 110, 66));
                Outline(sb, button, hot ? new Color(220, 255, 200) : new Color(140, 200, 130));
                Font.Draw(sb, "CRAFT", new Vector2(button.X + 4, button.Y + 3), Color.White);
                if (Ui.CraftMode != 0)
                {
                    // How many this press makes, on a small tag over the button's corner.
                    string count = $"x{Ui.CraftBatch(inv, recipe)}";
                    int cw = Font.Measure(count);
                    var tag = new Rectangle(button.Right - cw - 3, button.Y - 7, cw + 4, 10);
                    sb.Draw(Art.Pixel, tag, new Color(30, 36, 50));
                    Outline(sb, tag, new Color(255, 225, 120));
                    Font.Draw(sb, count, new Vector2(tag.X + 2, tag.Y + 2), new Color(255, 225, 120));
                }
            }
        }
        if (RecipeMaxScroll > 0)
        {
            sb.Draw(Art.Pixel, RecipeTrack, new Color(20, 26, 40) * 0.8f);
            sb.Draw(Art.Pixel, RecipeThumb, _recipeDrag || RecipeThumb.Contains(Ui.Mouse) ? new Color(150, 175, 225) : new Color(104, 126, 176));
            string count = $"{RecipeCount} recipes";
            Font.Draw(sb, count, new Vector2(d.Right - Font.Measure(count) - 8, RecipeTop - 12), Color.White * 0.45f);
        }
        if (!any)
            Font.Draw(sb, "Nothing yet.", new Vector2(d.X + 8, RecipeTop + 4), Color.White * 0.45f);
        Font.Draw(sb, "Click the item again to close", new Vector2(d.X + 8, d.Bottom - 12), Color.White * 0.4f);
    }
}
