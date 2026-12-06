using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Drift.Iso;

/// <summary>
/// The 10 quick slots, keys 1 to 9 then 0. Slots point at a kind of item, not
/// a stack: the count shown is how many of it the inventory holds, so a slot
/// keeps its item when you run out and fills again when you get more. Purely
/// local; the host only checks that you really have what you use.
/// </summary>
public sealed class Toolbar
{
    public const int Slots = 10;
    readonly ItemId[] _slots = new ItemId[Slots];

    public int Selected { get; set; }
    public ItemId this[int i] => _slots[i];
    public ItemId SelectedItem => _slots[Selected];

    /// <summary>Puts an item in a slot. An item lives in one slot at a time, so it moves if it was elsewhere.</summary>
    public void Assign(int slot, ItemId item)
    {
        for (int i = 0; i < Slots; i++) if (_slots[i] == item) _slots[i] = ItemId.None;
        _slots[slot] = item;
    }

    public void Clear(int slot) => _slots[slot] = ItemId.None;

    public void Swap(int a, int b) => (_slots[a], _slots[b]) = (_slots[b], _slots[a]);

    public int SlotOf(ItemId item) => Array.IndexOf(_slots, item);

    /// <summary>Slot number as printed: 1..9, then 0.</summary>
    public static string Label(int slot) => slot == 9 ? "0" : (slot + 1).ToString();

    /// <summary>Slot for a number key, or -1.</summary>
    public static int SlotForKey(Keys k) => k switch
    {
        >= Keys.D1 and <= Keys.D9 => k - Keys.D1,
        Keys.D0 => 9,
        >= Keys.NumPad1 and <= Keys.NumPad9 => k - Keys.NumPad1,
        Keys.NumPad0 => 9,
        _ => -1,
    };
}

/// <summary>
/// Draws the toolbar and the inventory list, and handles their mouse and
/// keyboard input. Everything is in 640x360 view pixels.
/// </summary>
public sealed class InventoryUi
{
    const int SlotSize = 22, SlotGap = 2;
    const int PanelX = 410, PanelY = 18, PanelW = 222, PanelH = 300;
    const int RowH = 18, ListTop = PanelY + 34, ListRows = 11;

    static readonly (string Label, ItemCategory? Category)[] Filters =
    {
        ("All", null), ("Tools", ItemCategory.Tool), ("Materials", ItemCategory.Material), ("Seeds", ItemCategory.Seed),
    };

    readonly Art _art;
    readonly PixelFont _font;
    public readonly Toolbar Toolbar = new();
    public bool Open;
    int _filter;
    int _scroll;
    readonly List<ItemStack> _visible = new();
    readonly List<(string Text, double Until)> _toasts = new();
    readonly Dictionary<ItemId, int> _lastCounts = new();
    int _lastVersion = -1;
    double _now;
    double _selectedShownUntil;

    // Dragging: an item from the list, or a toolbar slot.
    ItemId _dragItem;
    int _dragFromSlot = -1;
    Point _dragStart;
    bool _dragging;
    Point _mouse;
    int _hoverRow = -1;

    public InventoryUi(Art art, PixelFont font)
    {
        _art = art;
        _font = font;
    }

    public static Rectangle SlotRect(int i)
    {
        int total = Toolbar.Slots * SlotSize + (Toolbar.Slots - 1) * SlotGap;
        int x0 = (WorldRenderer.ViewW - total) / 2;
        return new Rectangle(x0 + i * (SlotSize + SlotGap), WorldRenderer.ViewH - SlotSize - 4, SlotSize, SlotSize);
    }

    static Rectangle PanelRect => new(PanelX, PanelY, PanelW, PanelH);

    /// <summary>True when the mouse is over UI, so a click shouldn't swing the axe.</summary>
    public bool MouseOverUi(Point m)
    {
        if (Open && PanelRect.Contains(m)) return true;
        for (int i = 0; i < Toolbar.Slots; i++) if (SlotRect(i).Contains(m)) return true;
        return _dragging;
    }

    /// <summary>Watches the inventory for new items: toasts, and quick slots for new usable items.</summary>
    public void Sync(Inventory inv, double now)
    {
        _now = now;
        if (inv.Version == _lastVersion) return;
        bool first = _lastVersion == -1;
        _lastVersion = inv.Version;
        foreach (var row in inv.Rows)
        {
            int before = _lastCounts.GetValueOrDefault(row.Id);
            if (row.Count > before && !first)
                _toasts.Add(($"+{row.Count - before} {ItemCatalog.Get(row.Id).Name}", now + 2.5));
            if (before == 0 && Toolbar.SlotOf(row.Id) < 0 && ItemCatalog.Get(row.Id).Category != ItemCategory.Material)
            {
                for (int i = 0; i < Toolbar.Slots; i++)
                    if (Toolbar[i] == ItemId.None) { Toolbar.Assign(i, row.Id); break; }
            }
        }
        _lastCounts.Clear();
        foreach (var row in inv.Rows) _lastCounts[row.Id] = row.Count;
        if (_toasts.Count > 5) _toasts.RemoveRange(0, _toasts.Count - 5);
    }

    void SelectSlot(int i)
    {
        Toolbar.Selected = i;
        _selectedShownUntil = _now + 1.5;
    }

    /// <summary>Handles UI input. <paramref name="pressed"/> says if a key went down this frame.</summary>
    public void Update(Inventory inv, Func<Keys, bool> pressed, MouseState mouse, MouseState prevMouse, Point m)
    {
        _mouse = m;
        if (pressed(Keys.I)) Open = !Open;
        if (Open && pressed(Keys.Tab)) { _filter = (_filter + 1) % Filters.Length; _scroll = 0; }

        RefreshVisible(inv);
        _hoverRow = -1;
        if (Open)
        {
            int row = (m.Y - ListTop) / RowH;
            if (m.X >= PanelX + 4 && m.X < PanelX + PanelW - 4 && m.Y >= ListTop && row >= 0 && row < ListRows && row + _scroll < _visible.Count)
                _hoverRow = row + _scroll;
        }

        // Number keys: assign the hovered row to that slot, or pick that slot.
        foreach (var key in new[] { Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0,
                                    Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8, Keys.NumPad9, Keys.NumPad0 })
        {
            if (!pressed(key)) continue;
            int slot = Toolbar.SlotForKey(key);
            if (_hoverRow >= 0) Toolbar.Assign(slot, _visible[_hoverRow].Id);
            else SelectSlot(slot);
        }

        int wheel = mouse.ScrollWheelValue - prevMouse.ScrollWheelValue;
        if (wheel != 0)
        {
            int dir = wheel > 0 ? -1 : 1;
            if (Open && PanelRect.Contains(m)) _scroll = Math.Clamp(_scroll + dir, 0, Math.Max(0, _visible.Count - ListRows));
            else SelectSlot((Toolbar.Selected + dir + Toolbar.Slots) % Toolbar.Slots);
        }

        bool down = mouse.LeftButton == ButtonState.Pressed, wasDown = prevMouse.LeftButton == ButtonState.Pressed;
        bool rightClick = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;

        if (down && !wasDown)
        {
            if (Open)
            {
                for (int i = 0; i < Filters.Length; i++)
                    if (FilterRect(i).Contains(m)) { _filter = i; _scroll = 0; }
                if (_hoverRow >= 0) { _dragItem = _visible[_hoverRow].Id; _dragFromSlot = -1; _dragStart = m; }
            }
            for (int i = 0; i < Toolbar.Slots; i++)
            {
                if (!SlotRect(i).Contains(m)) continue;
                SelectSlot(i);
                if (Toolbar[i] != ItemId.None) { _dragItem = Toolbar[i]; _dragFromSlot = i; _dragStart = m; }
            }
        }
        if (down && _dragItem != ItemId.None && !_dragging)
        {
            int dx = m.X - _dragStart.X, dy = m.Y - _dragStart.Y;
            if (dx * dx + dy * dy > 9) _dragging = true;
        }
        if (!down && wasDown && _dragItem != ItemId.None)
        {
            if (_dragging)
            {
                int target = -1;
                for (int i = 0; i < Toolbar.Slots; i++) if (SlotRect(i).Contains(m)) target = i;
                if (target >= 0 && _dragFromSlot >= 0) Toolbar.Swap(_dragFromSlot, target);
                else if (target >= 0) Toolbar.Assign(target, _dragItem);
                else if (_dragFromSlot >= 0) Toolbar.Clear(_dragFromSlot);  // dragged off the bar
            }
            _dragItem = ItemId.None;
            _dragFromSlot = -1;
            _dragging = false;
        }
        if (rightClick)
            for (int i = 0; i < Toolbar.Slots; i++)
                if (SlotRect(i).Contains(m)) Toolbar.Clear(i);
    }

    void RefreshVisible(Inventory inv)
    {
        _visible.Clear();
        var cat = Filters[_filter].Category;
        foreach (var row in inv.Rows)
            if (cat == null || ItemCatalog.Get(row.Id).Category == cat) _visible.Add(row);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _visible.Count - ListRows));
    }

    Rectangle FilterRect(int i)
    {
        int x = PanelX + 6;
        for (int j = 0; j < i; j++) x += _font.Measure(Filters[j].Label) + 10;
        return new Rectangle(x, PanelY + 18, _font.Measure(Filters[i].Label) + 6, 11);
    }

    public void Draw(SpriteBatch sb, Inventory inv)
    {
        var panelBg = new Color(16, 20, 32) * 0.86f;
        var line = new Color(90, 110, 150);

        // Toolbar.
        for (int i = 0; i < Toolbar.Slots; i++)
        {
            var r = SlotRect(i);
            bool sel = i == Toolbar.Selected;
            sb.Draw(_art.Pixel, r, sel ? new Color(70, 90, 130) * 0.92f : panelBg);
            Outline(sb, r, sel ? new Color(255, 230, 150) : line);
            var item = Toolbar[i];
            if (item != ItemId.None && !(_dragging && _dragFromSlot == i))
            {
                int count = inv.Count(item);
                sb.Draw(_art.Icons[item], new Vector2(r.X + 3, r.Y + 3), Color.White * (count > 0 ? 1f : 0.35f));
                if (count > 1)
                {
                    string c = count.ToString();
                    _font.Draw(sb, c, new Vector2(r.Right - _font.Measure(c) - 1, r.Bottom - 8), Color.White);
                }
            }
            _font.Draw(sb, Toolbar.Label(i), new Vector2(r.X + 2, r.Y + 1), Color.White * 0.55f);
        }
        if (_now < _selectedShownUntil && Toolbar.SelectedItem != ItemId.None)
        {
            string name = ItemCatalog.Get(Toolbar.SelectedItem).Name;
            _font.Draw(sb, name, new Vector2((WorldRenderer.ViewW - _font.Measure(name)) / 2, SlotRect(0).Y - 12), Color.White);
        }

        // Pickup toasts, newest at the bottom.
        int ty = SlotRect(0).Y - 26;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            var (text, until) = _toasts[i];
            if (_now > until) { _toasts.RemoveAt(i); continue; }
            float a = (float)Math.Clamp((until - _now) / 0.6, 0, 1);
            _font.Draw(sb, text, new Vector2(SlotRect(0).X, ty), new Color(200, 255, 190) * a);
            ty -= 10;
        }

        if (Open) DrawPanel(sb, inv, panelBg, line);

        if (_dragging && _dragItem != ItemId.None)
            sb.Draw(_art.Icons[_dragItem], new Vector2(_mouse.X - 8, _mouse.Y - 8), Color.White * 0.9f);
    }

    void DrawPanel(SpriteBatch sb, Inventory inv, Color bg, Color line)
    {
        var p = PanelRect;
        sb.Draw(_art.Pixel, p, bg);
        Outline(sb, p, line);
        _font.Draw(sb, "Inventory", new Vector2(p.X + 6, p.Y + 5), Color.White);
        _font.Draw(sb, "I close", new Vector2(p.Right - _font.Measure("I close") - 6, p.Y + 5), Color.White * 0.45f);

        for (int i = 0; i < Filters.Length; i++)
        {
            var r = FilterRect(i);
            if (i == _filter) sb.Draw(_art.Pixel, r, new Color(70, 90, 130));
            _font.Draw(sb, Filters[i].Label, new Vector2(r.X + 3, r.Y + 2), i == _filter ? Color.White : Color.White * 0.6f);
        }

        if (_visible.Count == 0)
            _font.Draw(sb, "Nothing here yet.", new Vector2(p.X + 8, ListTop + 6), Color.White * 0.5f);

        for (int row = 0; row < ListRows && row + _scroll < _visible.Count; row++)
        {
            var stack = _visible[row + _scroll];
            var def = ItemCatalog.Get(stack.Id);
            var r = new Rectangle(p.X + 4, ListTop + row * RowH, p.Width - 8, RowH - 1);
            if (row + _scroll == _hoverRow) sb.Draw(_art.Pixel, r, new Color(60, 80, 120) * 0.9f);
            sb.Draw(_art.Icons[stack.Id], new Vector2(r.X + 2, r.Y + 1), Color.White);
            _font.Draw(sb, def.Name, new Vector2(r.X + 22, r.Y + 5), Color.White);
            string count = $"x{stack.Count}";
            _font.Draw(sb, count, new Vector2(r.Right - _font.Measure(count) - 4, r.Y + 5), Color.White * 0.8f);
            int slot = Toolbar.SlotOf(stack.Id);
            if (slot >= 0)
                _font.Draw(sb, $"[{Toolbar.Label(slot)}]", new Vector2(r.Right - _font.Measure(count) - 30, r.Y + 5), new Color(255, 230, 150) * 0.8f);
        }

        // Footer: description of the hovered item, then a hint.
        int fy = p.Bottom - 40;
        sb.Draw(_art.Pixel, new Rectangle(p.X + 4, fy - 4, p.Width - 8, 1), line);
        if (_hoverRow >= 0)
            _font.Draw(sb, Wrap(ItemCatalog.Get(_visible[_hoverRow].Id).Description, p.Width - 16), new Vector2(p.X + 8, fy), Color.White * 0.85f);
        _font.Draw(sb, "Drag to the bar, or hover\nand press 1-0. Tab: filter", new Vector2(p.X + 8, p.Bottom - 20), Color.White * 0.45f);
    }

    string Wrap(string text, int width)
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

    void Outline(SpriteBatch sb, Rectangle r, Color c)
    {
        sb.Draw(_art.Pixel, new Rectangle(r.X, r.Y, r.Width, 1), c);
        sb.Draw(_art.Pixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), c);
        sb.Draw(_art.Pixel, new Rectangle(r.X, r.Y, 1, r.Height), c);
        sb.Draw(_art.Pixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), c);
    }
}
