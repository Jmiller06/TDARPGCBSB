using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The inventory itself: the tabs, the list of what you hold (then what you could have), its scrollbar and the
/// footer with the description of the row under the mouse.
/// </summary>
public sealed class ItemListPanel : UiPanel
{
    const int RowH = 18, ListTop = PanelY + 34, ListRows = 11;

    int _filter;
    int _scroll;
    readonly List<ItemStack> _visible = new();
    int _hoverRow = -1;

    public ItemListPanel(UiState ui) : base(ui) { }

    public override Rectangle Rect => PanelRect;
    public override bool Shown => Ui.Open;
    static Rectangle PanelRect => new(PanelX, PanelY, PanelW, PanelH);

    /// <summary>The item of the row under the mouse, or None.</summary>
    public ItemId Hovered => _hoverRow >= 0 ? _visible[_hoverRow].Id : ItemId.None;

    /// <summary>Tab: the next tab; Shift+Tab, the one before. The header arrows do the same (0.3.3).</summary>
    public void NextFilter(int step = 1) { _filter = (_filter + step + Filters.Length) % Filters.Length; _scroll = 0; KeepTabInView(); }

    /// <summary>Test aid: the tab to open on, by label, in place of the usual one.</summary>
    public string? StartFilter { get; set; }

    /// <summary>The inventory just opened: Craftable when a crafting station is near, otherwise All (Miller, 0.3.1).</summary>
    public void OpenOn(bool atStation)
    {
        _filter = Array.FindIndex(Filters, f => f.Craftable == atStation && f.Match == null);
        if (StartFilter != null && Array.FindIndex(Filters, f => f.Label.Equals(StartFilter, StringComparison.OrdinalIgnoreCase)) is var at and >= 0) _filter = at;
        else if (Ui.Search.Length > 0) ToAll();   // a search left in the box looks through everything
        StartFilter = null;
        _scroll = 0;
        _tabFirst = 0;
        KeepTabInView();
    }

    /// <summary>Finds the row under the mouse.</summary>
    public void Hover(Point m)
    {
        _hoverRow = -1;
        if (!Ui.Open) return;
        int row = (m.Y - ListTop) / RowH;
        if (!_barDrag && m.X >= PanelX + 4 && m.X < BarX - 1 && m.Y >= ListTop && row >= 0 && row < ListRows && row + _scroll < _visible.Count)
            _hoverRow = row + _scroll;
    }

    /// <summary>The wheel turned with the mouse over the list. False if the mouse is not on it.</summary>
    public bool Wheel(Point m, int dir)
    {
        if (!Contains(m)) return false;
        _scroll = Math.Clamp(_scroll + dir, 0, Math.Max(0, _visible.Count - ListRows));
        return true;
    }

    /// <summary>The scrollbar: drag the thumb, or click the track to bring it there.</summary>
    public void UpdateScrollbar(bool down, bool wasDown, Point m)
    {
        if (!down || !Ui.Open) _barDrag = false;
        if (Ui.Open && down && !wasDown && MaxScroll > 0 && new Rectangle(BarX - 2, ListTop, BarW + 4, BarH).Contains(m))
        {
            var thumb = BarThumb;
            _barDrag = true;
            _barGrab = thumb.Contains(new Point(thumb.X, m.Y)) ? m.Y - thumb.Y : thumb.Height / 2;
        }
        if (_barDrag && MaxScroll > 0)
        {
            int room = BarH - BarThumb.Height;
            _scroll = room <= 0 ? 0 : Math.Clamp((int)MathF.Round((m.Y - _barGrab - ListTop) / (float)room * MaxScroll), 0, MaxScroll);
        }
    }

    /// <summary>A press of the mouse: picks the tab under it, or steps along the tabs on an arrow (0.3.3).</summary>
    public void ClickTabs(Point m)
    {
        if (LeftArrow.Contains(m)) { NextFilter(-1); return; }
        if (RightArrow.Contains(m)) { NextFilter(1); return; }
        for (int i = _tabFirst; i < Filters.Length; i++)
            if (TabShown(i) && FilterRect(i).Contains(m)) { _filter = i; _scroll = 0; KeepTabInView(); }
    }

    /// <summary>The search box, beside the INVENTORY header (Miller, 0.4.1).</summary>
    public Rectangle SearchRect
    {
        get
        {
            int x = PanelX + 6 + Font.Measure("Inventory") + 8;
            return new Rectangle(x, PanelY + 3, PanelX + PanelW - Font.Measure("I close") - 12 - x, 11);
        }
    }

    /// <summary>The x at the right end of the search box, there while something is in it (Miller, 0.5.2).</summary>
    Rectangle ClearRect => new(SearchRect.Right - 11, SearchRect.Y, 11, SearchRect.Height);

    /// <summary>A press on the x empties the search. The box keeps the keys, ready for the next one.</summary>
    public void ClickClear(Point m) { if (Ui.Search.Length > 0 && ClearRect.Contains(m)) SetSearch(""); }

    public const int SearchMax = 24;

    /// <summary>A key typed into the search box: a character, or '\b' to rub one out. Searching goes to the All tab (Miller).</summary>
    public void TypeSearch(char c)
    {
        if (c == '\b') { if (Ui.Search.Length > 0) Ui.Search = Ui.Search[..^1]; }
        else if (Ui.Search.Length < SearchMax && !char.IsControl(c)) Ui.Search += c;
        if (Ui.Search.Length > 0) ToAll();
        _scroll = 0;
    }

    /// <summary>Test aid and paste: the whole search at once.</summary>
    public void SetSearch(string text)
    {
        Ui.Search = new string(text.Where(ch => !char.IsControl(ch)).Take(SearchMax).ToArray());
        if (Ui.Search.Length > 0) ToAll();
        _scroll = 0;
    }

    void ToAll()
    {
        int all = Array.FindIndex(Filters, f => f.Match == null && !f.Craftable);
        if (all >= 0 && _filter != all) { _filter = all; KeepTabInView(); }
    }

    /// <summary>Does an item's name hold the search, anywhere in it and in any case ("hatch" finds both hatchets).</summary>
    static bool Found(Item def, string search) => search.Length == 0 || def.Name.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The tabs over the list. Craftable (Miller, 0.2.4): everything you hold the materials to make, those you
    /// already have first, each part by name. It is the tab you open on beside a station; All is, elsewhere (0.3.1).
    /// Equipment, Consumables and Materials (Miller, 0.3.3): what you wear, what you eat, and what you craft with
    /// (not the things you place, which have a Building tab of their own). More than fit across, so the header
    /// scrolls with arrows at either end.
    /// </summary>
    static readonly (string Label, Func<Item, bool>? Match, bool Craftable)[] Filters =
    {
        ("Craftable", null, true),
        ("All", null, false),
        ("Equipment", i => i is WearableItem || i.HandEquipment, false),   // the Torch is equipment too (0.4.1)
        ("Tools", i => i.Category == ItemCategory.Tool && i is not WearableItem, false),
        ("Materials", i => i.Category == ItemCategory.Material && !i.IsConsumable && !i.IsPlaceable && !i.HandEquipment, false),
        ("Consumables", i => i.IsConsumable, false),
        ("Building", i => i.Category == ItemCategory.Material && !i.IsConsumable && i.IsPlaceable && !i.HandEquipment, false),
        ("Seeds", i => i.Category == ItemCategory.Seed, false),
        ("Furniture", i => i.Category == ItemCategory.Furniture, false),
    };

    /// <summary>Every tab, by label, for tests.</summary>
    public static IEnumerable<string> FilterLabels => Filters.Select(f => f.Label);

    /// <summary>Does this tab list the item? (Craftable also wants the materials, which this doesn't check.)</summary>
    public static bool FilterLists(string label, ItemId item) =>
        Array.Find(Filters, f => f.Label == label) is var f && f.Label != null && (f.Match == null || f.Match(ItemCatalog.Get(item)));

    // The header strip: an arrow at each end, the tabs that fit between, starting from _tabFirst.
    const int ArrowW = 9, TabY = PanelY + 18, TabH = 11;
    static Rectangle LeftArrow => new(PanelX + 4, TabY, ArrowW, TabH);
    static Rectangle RightArrow => new(PanelX + PanelW - 4 - ArrowW, TabY, ArrowW, TabH);
    const int StripLeft = PanelX + 4 + ArrowW + 3, StripRight = PanelX + PanelW - 4 - ArrowW - 3;
    int _tabFirst;

    bool TabShown(int i) => i >= _tabFirst && FilterRect(i).Right <= StripRight;

    /// <summary>Slides the header so the chosen tab is in it.</summary>
    void KeepTabInView()
    {
        if (_filter < _tabFirst) _tabFirst = _filter;
        while (_tabFirst < _filter && FilterRect(_filter).Right > StripRight) _tabFirst++;
    }

    /// <summary>Do you hold everything one of the item's recipes takes? (A station you are away from doesn't count against it.)</summary>
    static bool Craftable(Inventory inv, ItemId item)
    {
        foreach (var recipe in RecipeCatalog.Making(item))
            if (Crafting.CanCraft(inv, recipe)) return true;
        return false;
    }

    // The list's scrollbar, down its right side.
    const int BarX = PanelX + PanelW - 4 - BarW, BarH = ListRows * RowH - 1;
    static Rectangle BarTrack => new(BarX, ListTop, BarW, BarH);
    int MaxScroll => Math.Max(0, _visible.Count - ListRows);
    Rectangle BarThumb
    {
        get
        {
            int h = Math.Max(12, BarH * ListRows / Math.Max(ListRows, _visible.Count));
            int y = MaxScroll == 0 ? 0 : (int)MathF.Round((BarH - h) * (_scroll / (float)MaxScroll));
            return new Rectangle(BarX, ListTop + y, BarW, h);
        }
    }
    bool _barDrag;
    int _barGrab;   // where on the thumb it was taken hold of
    /// <summary>Brings an item's row into view in the list, dropping the filter if it hides the item.</summary>
    public void Reveal(Inventory inv, ItemId item)
    {
        Refresh(inv);
        int at = _visible.FindIndex(x => x.Id == item);
        if (at < 0 && (Filters[_filter].Match != null || Filters[_filter].Craftable))
        {
            int all = Array.FindIndex(Filters, f => f.Match == null && !f.Craftable);
            if (all < 0) return;
            int was = _filter;
            _filter = all;
            Refresh(inv);
            at = _visible.FindIndex(x => x.Id == item);
            if (at < 0) { _filter = was; Refresh(inv); return; }
        }
        if (at < 0) return;
        if (at < _scroll) _scroll = at;
        else if (at >= _scroll + ListRows) _scroll = at - ListRows + 1;
    }

    /// <summary>What can't be come by in play is listed only while you hold it (Miller, 0.5.2), as a builder on a canvas always does.</summary>
    public static bool Shows(Inventory inv, ItemId item) => inv.Has(item) || Obtainable.Has(item);

    /// <summary>Works out the rows of the list under the tab that is chosen.</summary>
    public void Refresh(Inventory inv)
    {
        _visible.Clear();
        string search = Ui.Search;
        var match = Filters[_filter].Match;
        // What you hold and everything you have none of (faded), so its recipes are a click away (Miller, 0.2.3). The
        // Craftable tab keeps what you have the materials for, the search box names with what is typed in them.
        bool Listed(Item def) => Found(def, search) && (Filters[_filter].Craftable ? Craftable(inv, def.Id) : match == null || match(def));
        foreach (var row in inv.Rows)
            if (Listed(ItemCatalog.Get(row.Id))) _visible.Add(row);
        foreach (var def in ItemCatalog.All)
            if (!inv.Has(def.Id) && Shows(inv, def.Id) && Listed(def)) _visible.Add(new ItemStack(def.Id, 0));
        _favorites = Arrange(_visible, Ui.Favorites);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _visible.Count - ListRows));
    }

    /// <summary>How many rows at the top of the list are favorites.</summary>
    int _favorites;

    /// <summary>
    /// Puts the list in order: the favorites, whether you have any or not (Miller, 0.5.2), then what you hold
    /// (0.4.1), then what you have none of, each part by name. Returns how many are favorites.
    /// </summary>
    public static int Arrange(List<ItemStack> rows, IReadOnlySet<ItemId> favorites)
    {
        int Part(ItemStack x) => favorites.Contains(x.Id) ? 0 : x.Count > 0 ? 1 : 2;
        rows.Sort((x, y) => Part(x) != Part(y) ? Part(x) - Part(y)
            : string.Compare(ItemCatalog.Get(x.Id).Name, ItemCatalog.Get(y.Id).Name, StringComparison.OrdinalIgnoreCase));
        return rows.Count(x => favorites.Contains(x.Id));
    }

    Rectangle FilterRect(int i)
    {
        // Packed tight, from the first tab shown, between the arrows (0.3.3).
        int x = StripLeft;
        for (int j = _tabFirst; j < i; j++) x += Font.Measure(Filters[j].Label) + 4;
        return new Rectangle(x, TabY, Font.Measure(Filters[i].Label) + 5, TabH);
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        if (!Ui.Open) return;
        Color bg = Bg, line = Line;
        var p = PanelRect;
        sb.Draw(Art.Pixel, p, bg);
        Outline(sb, p, line);
        Font.Draw(sb, "Inventory", new Vector2(p.X + 6, p.Y + 5), Color.White);
        // The search box: click it and type; what you type narrows the list to names with it in them.
        var sr = SearchRect;
        bool focus = Ui.SearchFocused;
        sb.Draw(Art.Pixel, sr, focus ? new Color(34, 44, 68) : new Color(24, 30, 46));
        Outline(sb, sr, focus ? new Color(200, 215, 255) : sr.Contains(Ui.Mouse) ? new Color(150, 165, 200) : line);
        string shown = Ui.Search;
        int fits = Math.Max(1, (sr.Width - 6 - ClearRect.Width) / PixelFont.Advance);
        if (shown.Length > fits - 1) shown = shown[^(fits - 1)..];
        if (shown.Length == 0 && !focus) Font.Draw(sb, "Search", new Vector2(sr.X + 3, sr.Y + 2), Color.White * 0.35f);
        else Font.Draw(sb, shown + (focus && (int)(Ui.Now * 2) % 2 == 0 ? "_" : ""), new Vector2(sr.X + 3, sr.Y + 2), Color.White);
        if (Ui.Search.Length > 0)
        {
            var x = ClearRect;
            bool hot = x.Contains(Ui.Mouse);
            var ink = hot ? new Color(255, 150, 130) : Color.White * 0.6f;
            for (int k = 0; k < 5; k++)
            {
                sb.Draw(Art.Pixel, new Rectangle(x.X + 3 + k, x.Y + 3 + k, 1, 1), ink);
                if (k != 2) sb.Draw(Art.Pixel, new Rectangle(x.X + 7 - k, x.Y + 3 + k, 1, 1), ink);
            }
        }
        Font.Draw(sb, "I close", new Vector2(p.Right - Font.Measure("I close") - 6, p.Y + 5), Color.White * 0.45f);

        DrawArrow(sb, LeftArrow, -1);
        DrawArrow(sb, RightArrow, 1);
        for (int i = _tabFirst; i < Filters.Length && TabShown(i); i++)
        {
            var r = FilterRect(i);
            if (i == _filter) sb.Draw(Art.Pixel, r, new Color(70, 90, 130));
            Font.Draw(sb, Filters[i].Label, new Vector2(r.X + 3, r.Y + 2), i == _filter ? Color.White : Color.White * 0.6f);
        }

        if (_visible.Count == 0)
            Font.Draw(sb, Ui.Search.Length > 0 ? "Nothing by that name." : Filters[_filter].Craftable ? "Nothing you can craft yet." : "Nothing here yet.", new Vector2(p.X + 8, ListTop + 6), Color.White * 0.5f);

        for (int row = 0; row < ListRows && row + _scroll < _visible.Count; row++)
        {
            var stack = _visible[row + _scroll];
            var def = ItemCatalog.Get(stack.Id);
            var r = new Rectangle(p.X + 4, ListTop + row * RowH, p.Width - 8 - BarW - 2, RowH - 1);
            if (stack.Id == Ui.Inspected) sb.Draw(Art.Pixel, r, new Color(84, 104, 150) * 0.9f);
            else if (row + _scroll == _hoverRow) sb.Draw(Art.Pixel, r, new Color(60, 80, 120) * 0.9f);
            float have = stack.Count > 0 ? 1f : 0.4f;   // none of it: faded
            sb.Draw(Art.Icons[stack.Id], new Vector2(r.X + 2, r.Y + 1), Color.White * have);
            Font.Draw(sb, def.Name, new Vector2(r.X + 22, r.Y + 5), Color.White * have);
            if (row + _scroll < _favorites) sb.Draw(Art.Star, new Vector2(r.X + 26 + Font.Measure(def.Name), r.Y + 3), StarGold * (stack.Count > 0 ? 1f : 0.6f));
            // A line under the last of the favorites, where the rest of the list begins.
            if (row + _scroll == _favorites - 1 && _favorites < _visible.Count) sb.Draw(Art.Pixel, new Rectangle(r.X, r.Bottom, r.Width, 1), StarGold * 0.5f);
            string count = stack.Count > 0 ? $"x{stack.Count}" : "";
            Font.Draw(sb, count, new Vector2(r.Right - Font.Measure(count) - 4, r.Y + 5), Color.White * 0.8f);
            int slot = Toolbar.SlotOf(stack.Id);
            if (slot >= 0)
                Font.Draw(sb, $"[{Toolbar.Label(slot)}]", new Vector2(r.Right - Font.Measure(count) - 30, r.Y + 5), new Color(255, 230, 150) * 0.8f);
        }

        // The scrollbar: a track the height of the list, and a thumb as tall as the share of the list that shows.
        sb.Draw(Art.Pixel, BarTrack, new Color(20, 26, 40) * 0.9f);
        if (_visible.Count > 0)
            sb.Draw(Art.Pixel, BarThumb, MaxScroll == 0 ? line * 0.5f : _barDrag || BarThumb.Contains(Ui.Mouse) ? new Color(150, 175, 225) : new Color(104, 126, 176));

        // Footer: description of the hovered item, then a hint.
        int fy = p.Bottom - 40;
        sb.Draw(Art.Pixel, new Rectangle(p.X + 4, fy - 4, p.Width - 8, 1), line);
        if (_hoverRow >= 0)
            Font.Draw(sb, Wrap(ItemCatalog.Get(_visible[_hoverRow].Id).Description, p.Width - 16), new Vector2(p.X + 8, fy), Color.White * 0.85f);
        Font.Draw(sb, "Click: details and recipes\nDrag to the bar. Tab or arrows: tabs", new Vector2(p.X + 8, p.Bottom - 20), Color.White * 0.45f);
    }

    /// <summary>A header arrow: a little triangle pointing the way it steps, lit under the mouse.</summary>
    void DrawArrow(SpriteBatch sb, Rectangle r, int dir)
    {
        bool hot = r.Contains(Ui.Mouse);
        if (hot) sb.Draw(Art.Pixel, r, new Color(70, 90, 130));
        var c = hot ? Color.White : Color.White * 0.7f;
        int cy = r.Y + r.Height / 2;
        for (int k = 0; k < 4; k++)
        {
            int x = dir < 0 ? r.X + 2 + k : r.Right - 3 - k;
            sb.Draw(Art.Pixel, new Rectangle(x, cy - k, 1, 2 * k + 1), c);
        }
    }
}
