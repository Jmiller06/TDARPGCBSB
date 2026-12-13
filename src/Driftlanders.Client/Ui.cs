using System.Linq;
using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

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

    /// <summary>The slots and which is selected, packed for the world save: one byte per slot, then the selected slot.</summary>
    public byte[] Encode()
    {
        var data = new byte[Slots + 1];
        for (int i = 0; i < Slots; i++) data[i] = (byte)_slots[i];
        data[Slots] = (byte)Selected;
        return data;
    }

    /// <summary>Sets the slots from <see cref="Encode"/>'s bytes. Anything it cannot make sense of leaves that slot empty; false if the bytes are not a toolbar at all.</summary>
    public bool Restore(byte[] data)
    {
        if (data.Length != Slots + 1) return false;
        for (int i = 0; i < Slots; i++)
        {
            var item = (ItemId)data[i];
            _slots[i] = Enum.IsDefined(item) && Array.IndexOf(_slots, item, 0, i) < 0 ? item : ItemId.None;
        }
        Selected = Math.Clamp((int)data[Slots], 0, Slots - 1);
        return true;
    }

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
    const int PanelX = 366, PanelY = 18, PanelW = 266, PanelH = 300;   // 44 wider for the Craftable tab (0.2.4)
    const int RowH = 18, ListTop = PanelY + 34, ListRows = 11;

    /// <summary>
    /// The tabs over the list. Craftable (Miller, 0.2.4) is first and the default: everything you hold the
    /// materials to make, those you already have first, each part by name.
    /// </summary>
    static readonly (string Label, ItemCategory? Category, bool Craftable)[] Filters =
    {
        ("Craftable", null, true), ("All", null, false), ("Tools", ItemCategory.Tool, false), ("Materials", ItemCategory.Material, false),
        ("Seeds", ItemCategory.Seed, false), ("Furniture", ItemCategory.Furniture, false),
    };

    /// <summary>Do you hold everything one of the item's recipes takes? (A station you are away from doesn't count against it.)</summary>
    static bool Craftable(Inventory inv, ItemId item)
    {
        foreach (var recipe in RecipeCatalog.Making(item))
            if (Crafting.CanCraft(inv, recipe)) return true;
        return false;
    }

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
    /// <summary>The bar came from a save: what is in the pack on arrival is not new, so nothing is put on the bar for it.</summary>
    bool _barRestored;

    /// <summary>Puts back the quick slots a world was saved with.</summary>
    public void RestoreToolbar(byte[] data) => _barRestored = Toolbar.Restore(data) || _barRestored;

    // The list's scrollbar, down its right side.
    const int BarW = 5, BarX = PanelX + PanelW - 4 - BarW, BarH = ListRows * RowH - 1;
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
    double _now;
    double _selectedShownUntil;

    // Dragging: an item from the list, or a toolbar slot.
    ItemId _dragItem;
    int _dragFromSlot = -1;
    Point _dragStart;
    bool _dragging;
    Point _mouse;
    int _hoverRow = -1;

    // The description and crafting panel, which slides out to the left of the inventory.
    const int DetailW = 190, RecipeTop = PanelY + 122, RecipeRowH = 32;
    const double SlideSeconds = 0.15;
    static readonly RasterizerState Clip = new() { ScissorTestEnable = true, CullMode = CullMode.None };
    /// <summary>The item whose description and recipes are shown, or None.</summary>
    public ItemId Inspected { get; private set; }
    /// <summary>Called when the player presses CRAFT on a recipe.</summary>
    public Action<Recipe, int>? CraftRequested;

    /// <summary>Is a crafting station of this kind near the player now? Set by the game (0.2.4). Unset: none is.</summary>
    public Func<CraftStation, bool>? StationNear;

    bool AtStation(CraftStation station) => station == CraftStation.None || StationNear?.Invoke(station) == true;

    /// <summary>Can this recipe be made now: everything it takes in hand, and its station (if any) near.</summary>
    bool CanMake(Inventory inv, Recipe recipe) => Crafting.CanCraft(inv, recipe) && AtStation(recipe.Station) && !Cold(recipe);

    /// <summary>A kiln recipe with a kiln near, but no fuel in it (0.2.4).</summary>
    bool Cold(Recipe recipe) => recipe.Station == CraftStation.Kiln && AtStation(recipe.Station) && (KilnCrafts?.Invoke() ?? 0) <= 0;

    static string NeedsText(Recipe recipe) => StationItem(recipe.Station) is var st && st != ItemId.None ? $"Needs a {ItemCatalog.Get(st).Name}" : "";

    static ItemId StationItem(CraftStation station) => station switch
    {
        CraftStation.Workbench => ItemId.Workbench,
        CraftStation.MasonrySlab => ItemId.MasonrySlab,
        CraftStation.Kiln => ItemId.StoneKiln,
        _ => ItemId.None,
    };

    // The Stone Kiln's fuel panel (Miller, 0.2.4), at the left of the screen while the inventory is open by a kiln.
    /// <summary>What the kiln in reach holds, or null with none near. Set by the game.</summary>
    public Func<KilnFuel?>? KilnNear;
    /// <summary>How many crafts the fuel in reach allows. Set by the game.</summary>
    public Func<int>? KilnCrafts;
    /// <summary>Called when the player presses one of the fuel panel's buttons.</summary>
    public Action<KilnAction>? KilnUse;
    static Rectangle KilnRect => new(8, PanelY, 160, 106);
    static Rectangle KilnMinus(int row) => new(KilnRect.Right - 42, KilnRect.Y + 20 + row * 22, 16, 16);
    static Rectangle KilnPlus(int row) => new(KilnRect.Right - 22, KilnRect.Y + 20 + row * 22, 16, 16);
    static Rectangle KilnToggle => new(KilnRect.X + 6, KilnRect.Y + 66, KilnRect.Width - 12, 14);
    bool KilnShown => Open && KilnNear?.Invoke() != null;

    void ClickKiln(Point m)
    {
        // Shift moves five pieces at a time.
        int n = _craftMode != 0 ? 5 : 1;
        KilnAction? action = KilnMinus(0).Contains(m) ? KilnAction.TakeCharcoal : KilnPlus(0).Contains(m) ? KilnAction.AddCharcoal
            : KilnMinus(1).Contains(m) ? KilnAction.TakeIncendium : KilnPlus(1).Contains(m) ? KilnAction.AddIncendium : null;
        if (KilnToggle.Contains(m)) { action = KilnAction.ToggleFuel; n = 1; }
        if (action is not { } act) return;
        for (int i = 0; i < n; i++) KilnUse?.Invoke(act);
        Sfx.Play("ui_click", 0.4f, 0.05f);
    }

    void DrawKiln(SpriteBatch sb, Inventory inv, KilnFuel fuel, Color bg, Color line)
    {
        var k = KilnRect;
        sb.Draw(_art.Pixel, k, bg);
        Outline(sb, k, line);
        sb.Draw(_art.Icons[ItemId.StoneKiln], new Vector2(k.X + 4, k.Y + 2), Color.White);
        _font.Draw(sb, "Stone Kiln", new Vector2(k.X + 24, k.Y + 6), Color.White);
        void Row(int row, ItemId item, int inKiln, bool chosen)
        {
            int y = k.Y + 20 + row * 22;
            if (chosen) sb.Draw(_art.Pixel, new Rectangle(k.X + 3, y - 2, k.Width - 6, 20), new Color(120, 60, 30) * 0.45f);
            sb.Draw(_art.Icons[item], new Vector2(k.X + 6, y), Color.White);
            _font.Draw(sb, $"{ItemCatalog.Get(item).Name} x{inKiln}", new Vector2(k.X + 26, y), Color.White);
            _font.Draw(sb, $"You have {inv.Count(item)}", new Vector2(k.X + 26, y + 9), Color.White * 0.5f);
            Button(KilnMinus(row), "-", inKiln > 0);
            Button(KilnPlus(row), "+", inv.Has(item) && inKiln < KilnFuel.MaxPieces);
        }
        void Button(Rectangle r, string label, bool live)
        {
            bool hot = live && r.Contains(_mouse);
            sb.Draw(_art.Pixel, r, !live ? new Color(40, 44, 56) : hot ? new Color(96, 150, 90) : new Color(62, 110, 66));
            Outline(sb, r, !live ? new Color(70, 76, 92) : hot ? new Color(220, 255, 200) : new Color(140, 200, 130));
            _font.Draw(sb, label, new Vector2(r.X + (r.Width - _font.Measure(label)) / 2 + 1, r.Y + 5), live ? Color.White : Color.White * 0.35f);
        }
        Row(0, ItemId.Charcoal, fuel.Charcoal, !fuel.UseIncendium);
        Row(1, ItemId.Incendium, fuel.Incendium, fuel.UseIncendium);
        // Which fuel it lights next.
        var t = KilnToggle;
        bool over = t.Contains(_mouse);
        sb.Draw(_art.Pixel, t, over ? new Color(150, 84, 40) : new Color(110, 60, 32));
        Outline(sb, t, over ? new Color(255, 220, 160) : new Color(220, 150, 90));
        string burn = $"Fuel in use: {(fuel.UseIncendium ? "Incendium" : "Charcoal")}";
        _font.Draw(sb, burn, new Vector2(t.X + (t.Width - _font.Measure(burn)) / 2, t.Y + 4), Color.White);
        // The meter: a pip a craft. Bright for the piece burning now, dimmer for the fuel waiting.
        int left = fuel.CraftsLeft;
        const int Pips = 20;
        for (int i = 0; i < Pips; i++)
        {
            var pip = new Rectangle(k.X + 7 + i * 7, k.Y + 84, 6, 7);
            sb.Draw(_art.Pixel, pip, i < fuel.Left ? new Color(255, 150, 40) : i < left ? new Color(170, 70, 34) : new Color(34, 38, 50));
        }
        _font.Draw(sb, $"Crafts left: {left}", new Vector2(k.X + 7, k.Y + 94), left > 0 ? new Color(255, 214, 150) : new Color(255, 130, 130));
    }
    /// <summary>Test aid: 1 acts as if Shift were held, 2 as if Ctrl+Shift were.</summary>
    public int ForceCraftMode;
    /// <summary>0: one at a time. 1 (Shift): up to five. 2 (Ctrl+Shift): as many as the materials make.</summary>
    int _craftMode;

    /// <summary>How many a press of CRAFT makes right now.</summary>
    int CraftBatch(Inventory inv, Recipe recipe)
    {
        int most = Crafting.MaxCrafts(inv, recipe);
        if (recipe.Station == CraftStation.Kiln) most = Math.Min(most, KilnCrafts?.Invoke() ?? 0);   // a craft burns a craft's worth of fuel
        return _craftMode == 2 ? most : _craftMode == 1 ? Math.Min(5, most) : Math.Min(1, most);
    }
    ItemId _detailShown;          // what the panel draws: stays set while it slides shut
    float _slide;                 // 0 tucked behind the inventory, 1 fully out
    double _lastDraw;
    double _nextCraftRepeat;

    /// <summary>Opens the description panel for an item (None closes it).</summary>
    public void Inspect(ItemId item)
    {
        Inspected = item;
        if (item != ItemId.None && item != _detailShown) _recipeScroll = 0;
        if (item != ItemId.None) _detailShown = item;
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

    Rectangle DetailRect
    {
        get
        {
            float t = 1f - (1f - _slide) * (1f - _slide);   // ease out
            return new Rectangle(PanelX - (int)MathF.Round((DetailW - 1) * t), PanelY, DetailW, PanelH);
        }
    }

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

    /// <summary>The recipe a Shift click on a toolbar item uses: the first that makes it which you can craft now, else the first that makes it.</summary>
    Recipe? ToolbarRecipe(Inventory inv, ItemId item)
    {
        Recipe? first = null;
        foreach (var r in RecipeCatalog.Making(item))
        {
            if (CanMake(inv, r)) return r;
            first ??= r;
        }
        return first;
    }

    /// <summary>Holding Shift over a toolbar item: a small card over the slot with the recipe a click would craft.</summary>
    void DrawToolbarRecipe(SpriteBatch sb, Inventory inv, Color bg, Color line)
    {
        if (_craftMode == 0 || _dragging) return;
        for (int i = 0; i < Toolbar.Slots; i++)
        {
            var slot = SlotRect(i);
            if (!slot.Contains(_mouse) || Toolbar[i] == ItemId.None) continue;
            string name = ItemCatalog.Get(Toolbar[i]).Name;
            if (ToolbarRecipe(inv, Toolbar[i]) is not { } recipe)
            {
                string none = name + ": no recipe";
                var nb = new Rectangle(Math.Clamp(slot.Center.X - (_font.Measure(none) + 8) / 2, 2, WorldRenderer.ViewW - _font.Measure(none) - 10), slot.Y - 16, _font.Measure(none) + 8, 12);
                sb.Draw(_art.Pixel, nb, bg); Outline(sb, nb, line);
                _font.Draw(sb, none, new Vector2(nb.X + 4, nb.Y + 3), Color.White * 0.7f);
                return;
            }
            bool can = CanMake(inv, recipe);
            int times = !can ? 0 : _craftMode == 2 ? Crafting.MaxCrafts(inv, recipe) : 1;
            string hint = can ? $"Click: make {times * recipe.Output.Count}" : Crafting.CanCraft(inv, recipe) ? NeedsText(recipe) : "Missing materials";
            int w = 8;
            foreach (var input in recipe.Inputs) w += 20 + _font.Measure($"x{input.Count}") + 4;
            w += 10 + 20 + _font.Measure($"x{recipe.Output.Count}") + 4;
            w = Math.Max(w, Math.Max(_font.Measure(name), _font.Measure(hint)) + 8);
            var box = new Rectangle(Math.Clamp(slot.Center.X - w / 2, 2, WorldRenderer.ViewW - w - 2), slot.Y - 46, w, 42);
            sb.Draw(_art.Pixel, box, bg);
            Outline(sb, box, can ? new Color(140, 200, 130) : line);
            _font.Draw(sb, name, new Vector2(box.X + 4, box.Y + 3), Color.White);
            int x = box.X + 4, y = box.Y + 12;
            foreach (var input in recipe.Inputs)
            {
                bool enough = inv.Count(input.Id) >= input.Count;
                sb.Draw(_art.Icons[input.Id], new Vector2(x, y), Color.White * (enough ? 1f : 0.45f));
                string n = $"x{input.Count}";
                _font.Draw(sb, n, new Vector2(x + 18, y + 5), enough ? Color.White : new Color(255, 130, 130));
                x += 20 + _font.Measure(n) + 4;
            }
            _font.Draw(sb, ">", new Vector2(x, y + 5), Color.White * 0.6f);
            x += 10;
            sb.Draw(_art.Icons[recipe.Output.Id], new Vector2(x, y), Color.White);
            _font.Draw(sb, $"x{recipe.Output.Count}", new Vector2(x + 18, y + 5), Color.White);
            _font.Draw(sb, hint, new Vector2(box.X + 4, box.Y + 32), can ? new Color(190, 240, 180) : new Color(255, 150, 150));
            return;
        }
    }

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
        if (KilnShown && KilnRect.Contains(m)) return true;
        if (Open && _slide > 0f && DetailRect.Contains(m)) return true;
        for (int i = 0; i < Toolbar.Slots; i++) if (SlotRect(i).Contains(m)) return true;
        return _dragging;
    }

    /// <summary>Watches the inventory for new items: toasts, and the first free quick slot for each new kind of item.</summary>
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
            // A tool upgraded by a recipe takes over the slot of the tool it was made from.
            if (first && _barRestored) continue;
            if (before == 0 && Toolbar.SlotOf(row.Id) < 0 && ItemCatalog.ToolOf(row.Id) != ToolKind.None)
                foreach (var recipe in RecipeCatalog.All)
                {
                    if (recipe.Output.Id != row.Id) continue;
                    foreach (var input in recipe.Inputs)
                    {
                        int slot = Toolbar.SlotOf(input.Id);
                        if (slot >= 0 && !inv.Has(input.Id) && ItemCatalog.ToolOf(input.Id) != ToolKind.None) Toolbar.Assign(slot, row.Id);
                    }
                }
            if (before == 0 && Toolbar.SlotOf(row.Id) < 0)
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
        if (pressed(Keys.I)) { Open = !Open; Sfx.Play("inventory_open", Open ? 0.5f : 0.35f, 0.05f); }
        if (!Open) Inspected = ItemId.None;
        if (Open && pressed(Keys.Tab)) { _filter = (_filter + 1) % Filters.Length; _scroll = 0; }

        RefreshVisible(inv);
        _hoverRow = -1;
        if (Open)
        {
            int row = (m.Y - ListTop) / RowH;
            if (!_barDrag && m.X >= PanelX + 4 && m.X < BarX - 1 && m.Y >= ListTop && row >= 0 && row < ListRows && row + _scroll < _visible.Count)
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
            if (Open && _slide > 0f && Inspected != ItemId.None && DetailRect.Contains(m) && m.X < PanelX) RecipeScroll += dir;
            else if (Open && PanelRect.Contains(m)) _scroll = Math.Clamp(_scroll + dir, 0, Math.Max(0, _visible.Count - ListRows));
            else SelectSlot((Toolbar.Selected + dir + Toolbar.Slots) % Toolbar.Slots);
        }

        bool down = mouse.LeftButton == ButtonState.Pressed, wasDown = prevMouse.LeftButton == ButtonState.Pressed;
        bool rightClick = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;

        // Shift on CRAFT makes up to five at once, Ctrl+Shift as many as you have the materials for.
        var keys = Keyboard.GetState();
        bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        _craftMode = ForceCraftMode != 0 ? ForceCraftMode : shift && ctrl ? 2 : shift ? 1 : 0;
        if (down && !wasDown && KilnShown && KilnRect.Contains(m)) ClickKiln(m);

        // CRAFT: once per click, then (with no modifier) repeating while the button is held.
        if (!down || !Open || Inspected == ItemId.None) _recipeDrag = false;
        if (Open && Inspected != ItemId.None && down && !wasDown && RecipeMaxScroll > 0 && m.X < PanelX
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
        if (Open && Inspected != ItemId.None && down && m.X < PanelX && !_recipeDrag)
        {
            foreach (var (recipe, _, button) in RecipeRows())
            {
                if (!button.Contains(m) || !CanMake(inv, recipe)) continue;
                if (!wasDown) { CraftRequested?.Invoke(recipe, CraftBatch(inv, recipe)); _nextCraftRepeat = _now + 0.4; }
                else if (_craftMode == 0 && _now >= _nextCraftRepeat) { CraftRequested?.Invoke(recipe, 1); _nextCraftRepeat = _now + 0.1; }
            }
        }

        // The scrollbar: drag the thumb, or click the track to bring it there.
        if (!down || !Open) _barDrag = false;
        if (Open && down && !wasDown && MaxScroll > 0 && new Rectangle(BarX - 2, ListTop, BarW + 4, BarH).Contains(m))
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
                // Shift click makes one of what the slot holds, Ctrl+Shift click as many as the materials allow (Miller, 0.2.3):
                // a quick refill for a block that has run out. It doesn't select the slot or start a drag.
                if (_craftMode != 0 && Toolbar[i] != ItemId.None)
                {
                    if (ToolbarRecipe(inv, Toolbar[i]) is { } quick && CanMake(inv, quick))
                        CraftRequested?.Invoke(quick, _craftMode == 2 ? Crafting.MaxCrafts(inv, quick) : 1);
                    continue;
                }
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
            // A plain click on a list row opens that item's description; clicking it again closes it.
            else if (Open && _dragFromSlot < 0 && _hoverRow >= 0 && _visible[_hoverRow].Id == _dragItem)
                Inspect(Inspected == _dragItem ? ItemId.None : _dragItem);
            // A click on a toolbar slot while the inventory is open shows that item there too: its row is
            // brought into view and its description and recipes slide out (Miller, 0.2.3).
            else if (Open && _dragFromSlot >= 0 && SlotRect(_dragFromSlot).Contains(m))
            {
                Inspect(_dragItem);
                Reveal(inv, _dragItem);
            }
            _dragItem = ItemId.None;
            _dragFromSlot = -1;
            _dragging = false;
        }
        if (rightClick)
            for (int i = 0; i < Toolbar.Slots; i++)
                if (SlotRect(i).Contains(m)) Toolbar.Clear(i);
    }

    /// <summary>Brings an item's row into view in the list, dropping the filter if it hides the item.</summary>
    void Reveal(Inventory inv, ItemId item)
    {
        RefreshVisible(inv);
        int at = _visible.FindIndex(x => x.Id == item);
        if (at < 0 && (Filters[_filter].Category != null || Filters[_filter].Craftable))
        {
            int all = Array.FindIndex(Filters, f => f.Category == null && !f.Craftable);
            if (all < 0) return;
            int was = _filter;
            _filter = all;
            RefreshVisible(inv);
            at = _visible.FindIndex(x => x.Id == item);
            if (at < 0) { _filter = was; RefreshVisible(inv); return; }
        }
        if (at < 0) return;
        if (at < _scroll) _scroll = at;
        else if (at >= _scroll + ListRows) _scroll = at - ListRows + 1;
    }

    void RefreshVisible(Inventory inv)
    {
        _visible.Clear();
        var cat = Filters[_filter].Category;
        if (Filters[_filter].Craftable)
        {
            var byName = Comparer<ItemStack>.Create((x, y) => string.CompareOrdinal(ItemCatalog.Get(x.Id).Name, ItemCatalog.Get(y.Id).Name));
            foreach (var row in inv.Rows)
                if (Craftable(inv, row.Id)) _visible.Add(row);
            _visible.Sort(byName);
            int had = _visible.Count;
            foreach (var def in ItemCatalog.All)
                if (!inv.Has(def.Id) && Craftable(inv, def.Id)) _visible.Add(new ItemStack(def.Id, 0));
            _visible.Sort(had, _visible.Count - had, byName);
            _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _visible.Count - ListRows));
            return;
        }
        foreach (var row in inv.Rows)
            if (cat == null || ItemCatalog.Get(row.Id).Category == cat) _visible.Add(row);
        // Then everything you have none of, faded and by name, so its recipes are a click away (Miller, 0.2.3).
        int own = _visible.Count;
        foreach (var def in ItemCatalog.All)
            if (!inv.Has(def.Id) && (cat == null || def.Category == cat)) _visible.Add(new ItemStack(def.Id, 0));
        _visible.Sort(own, _visible.Count - own, Comparer<ItemStack>.Create((x, y) => string.CompareOrdinal(ItemCatalog.Get(x.Id).Name, ItemCatalog.Get(y.Id).Name)));
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _visible.Count - ListRows));
    }

    Rectangle FilterRect(int i)
    {
        // Packed tight since Furniture and Craftable joined them (0.2.4), so all six fit across the panel.
        int x = PanelX + 4;
        for (int j = 0; j < i; j++) x += _font.Measure(Filters[j].Label) + 4;
        return new Rectangle(x, PanelY + 18, _font.Measure(Filters[i].Label) + 5, 11);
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

        DrawToolbarRecipe(sb, inv, panelBg, line);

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

        // The description panel eases out from behind the inventory, and back.
        float step = (float)(Math.Clamp(_now - _lastDraw, 0, 0.1) / SlideSeconds);
        _lastDraw = _now;
        _slide = Math.Clamp(_slide + (Open && Inspected != ItemId.None ? step : -step), 0f, 1f);
        if (!Open) _slide = 0f;
        if (_slide <= 0f) _detailShown = Inspected;
        if (Open && _slide > 0f && _detailShown != ItemId.None)
        {
            // Clipped at the inventory's edge, so it never shows through that panel.
            sb.End();
            sb.GraphicsDevice.ScissorRectangle = new Rectangle(0, 0, PanelX, WorldRenderer.ViewH);
            sb.Begin(samplerState: SamplerState.PointClamp, rasterizerState: Clip);
            DrawDetail(sb, inv, panelBg, line);
            sb.End();
            sb.Begin(samplerState: SamplerState.PointClamp);
        }

        if (Open) DrawPanel(sb, inv, panelBg, line);
        if (Open && KilnNear?.Invoke() is { } kilnFuel) DrawKiln(sb, inv, kilnFuel, panelBg, line);

        if (_dragging && _dragItem != ItemId.None)
            sb.Draw(_art.Icons[_dragItem], new Vector2(_mouse.X - 8, _mouse.Y - 8), Color.White * 0.9f);
    }

    void DrawDetail(SpriteBatch sb, Inventory inv, Color bg, Color line)
    {
        var d = DetailRect;
        var def = ItemCatalog.Get(_detailShown);
        sb.Draw(_art.Pixel, d, bg);
        Outline(sb, d, line);

        // Top: what the item is.
        var iconBox = new Rectangle(d.X + 8, d.Y + 8, 36, 36);
        sb.Draw(_art.Pixel, iconBox, new Color(40, 52, 78) * 0.9f);
        Outline(sb, iconBox, line);
        sb.Draw(_art.Icons[_detailShown], new Vector2(iconBox.X + 2, iconBox.Y + 2), null, Color.White, 0, Vector2.Zero, 2f, SpriteEffects.None, 0);
        _font.Draw(sb, def.Name, new Vector2(d.X + 52, d.Y + 10), Color.White);
        _font.Draw(sb, (def.IsPlaceable ? "Placeable " : "") + def.Category, new Vector2(d.X + 52, d.Y + 21), new Color(255, 230, 150) * 0.8f);
        _font.Draw(sb, $"You have {inv.Count(_detailShown)}", new Vector2(d.X + 52, d.Y + 32), Color.White * 0.55f);
        _font.Draw(sb, Wrap(def.Description, d.Width - 16), new Vector2(d.X + 8, d.Y + 52), Color.White * 0.85f);

        // Bottom: recipes it goes into.
        sb.Draw(_art.Pixel, new Rectangle(d.X + 4, RecipeTop - 18, d.Width - 8, 1), line);
        _font.Draw(sb, "Recipes", new Vector2(d.X + 8, RecipeTop - 12), Color.White * 0.6f);
        bool any = false;
        foreach (var (recipe, row, button) in RecipeRows())
        {
            any = true;
            // The recipe that makes this item comes first, marked in a warmer colour.
            bool makes = recipe.Output.Id == _detailShown;
            sb.Draw(_art.Pixel, row, makes ? new Color(78, 64, 40) * 0.75f : new Color(40, 52, 78) * 0.6f);
            int x = row.X + 4;
            foreach (var input in recipe.Inputs)
            {
                bool enough = inv.Count(input.Id) >= input.Count;
                sb.Draw(_art.Icons[input.Id], new Vector2(x, row.Y + 2), Color.White * (enough ? 1f : 0.45f));
                string n = $"x{input.Count}";
                _font.Draw(sb, n, new Vector2(x + 18, row.Y + 7), enough ? Color.White : new Color(255, 130, 130));
                x += 20 + _font.Measure(n) + 4;
            }
            _font.Draw(sb, ">", new Vector2(x, row.Y + 7), Color.White * 0.6f);
            x += 10;
            sb.Draw(_art.Icons[recipe.Output.Id], new Vector2(x, row.Y + 2), Color.White);
            _font.Draw(sb, $"x{recipe.Output.Count}", new Vector2(x + 18, row.Y + 7), Color.White);
            // A recipe made at a station says so while you are away from one (0.2.4): the station's picture where CRAFT
            // would be, and with the mouse on the row, what it means in place of the name.
            bool away = recipe.Station != CraftStation.None && !AtStation(recipe.Station);
            bool cold = Cold(recipe);
            if (away && row.Contains(_mouse)) _font.Draw(sb, NeedsText(recipe) + " nearby", new Vector2(row.X + 4, row.Y + 20), new Color(255, 200, 120));
            else if (cold && row.Contains(_mouse)) _font.Draw(sb, "The kiln needs fuel", new Vector2(row.X + 4, row.Y + 20), new Color(255, 200, 120));
            else _font.Draw(sb, ItemCatalog.Get(recipe.Output.Id).Name, new Vector2(row.X + 4, row.Y + 20), Color.White * 0.7f);
            if (away)
            {
                var mark = new Rectangle(button.Right - 20, button.Y - 3, 20, 18);
                sb.Draw(_art.Pixel, mark, new Color(70, 50, 30));
                Outline(sb, mark, new Color(255, 200, 120));
                if (_art.Icons.TryGetValue(StationItem(recipe.Station), out var station)) sb.Draw(station, new Vector2(mark.X + 2, mark.Y + 1), Color.White);
            }
            else if (cold)
            {
                // At a kiln with nothing to burn: the fuel's picture where CRAFT would be.
                var mark = new Rectangle(button.Right - 20, button.Y - 3, 20, 18);
                sb.Draw(_art.Pixel, mark, new Color(70, 50, 30));
                Outline(sb, mark, new Color(255, 200, 120));
                sb.Draw(_art.Icons[ItemId.Charcoal], new Vector2(mark.X + 2, mark.Y + 1), Color.White * 0.8f);
            }
            // CRAFT only shows when you hold everything the recipe needs, where it can be made.
            else if (Crafting.CanCraft(inv, recipe))
            {
                bool hot = button.Contains(_mouse);
                sb.Draw(_art.Pixel, button, hot ? new Color(96, 150, 90) : new Color(62, 110, 66));
                Outline(sb, button, hot ? new Color(220, 255, 200) : new Color(140, 200, 130));
                _font.Draw(sb, "CRAFT", new Vector2(button.X + 4, button.Y + 3), Color.White);
                if (_craftMode != 0)
                {
                    // How many this press makes, on a small tag over the button's corner.
                    string count = $"x{CraftBatch(inv, recipe)}";
                    int cw = _font.Measure(count);
                    var tag = new Rectangle(button.Right - cw - 3, button.Y - 7, cw + 4, 10);
                    sb.Draw(_art.Pixel, tag, new Color(30, 36, 50));
                    Outline(sb, tag, new Color(255, 225, 120));
                    _font.Draw(sb, count, new Vector2(tag.X + 2, tag.Y + 2), new Color(255, 225, 120));
                }
            }
        }
        if (RecipeMaxScroll > 0)
        {
            sb.Draw(_art.Pixel, RecipeTrack, new Color(20, 26, 40) * 0.8f);
            sb.Draw(_art.Pixel, RecipeThumb, _recipeDrag || RecipeThumb.Contains(_mouse) ? new Color(150, 175, 225) : new Color(104, 126, 176));
            string count = $"{RecipeCount} recipes";
            _font.Draw(sb, count, new Vector2(d.Right - _font.Measure(count) - 8, RecipeTop - 12), Color.White * 0.45f);
        }
        if (!any)
            _font.Draw(sb, "Nothing yet.", new Vector2(d.X + 8, RecipeTop + 4), Color.White * 0.45f);
        _font.Draw(sb, "Click the item again to close", new Vector2(d.X + 8, d.Bottom - 12), Color.White * 0.4f);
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
            _font.Draw(sb, Filters[_filter].Craftable ? "Nothing you can craft yet." : "Nothing here yet.", new Vector2(p.X + 8, ListTop + 6), Color.White * 0.5f);

        for (int row = 0; row < ListRows && row + _scroll < _visible.Count; row++)
        {
            var stack = _visible[row + _scroll];
            var def = ItemCatalog.Get(stack.Id);
            var r = new Rectangle(p.X + 4, ListTop + row * RowH, p.Width - 8 - BarW - 2, RowH - 1);
            if (stack.Id == Inspected) sb.Draw(_art.Pixel, r, new Color(84, 104, 150) * 0.9f);
            else if (row + _scroll == _hoverRow) sb.Draw(_art.Pixel, r, new Color(60, 80, 120) * 0.9f);
            float have = stack.Count > 0 ? 1f : 0.4f;   // none of it: faded
            sb.Draw(_art.Icons[stack.Id], new Vector2(r.X + 2, r.Y + 1), Color.White * have);
            _font.Draw(sb, def.Name, new Vector2(r.X + 22, r.Y + 5), Color.White * have);
            string count = stack.Count > 0 ? $"x{stack.Count}" : "";
            _font.Draw(sb, count, new Vector2(r.Right - _font.Measure(count) - 4, r.Y + 5), Color.White * 0.8f);
            int slot = Toolbar.SlotOf(stack.Id);
            if (slot >= 0)
                _font.Draw(sb, $"[{Toolbar.Label(slot)}]", new Vector2(r.Right - _font.Measure(count) - 30, r.Y + 5), new Color(255, 230, 150) * 0.8f);
        }

        // The scrollbar: a track the height of the list, and a thumb as tall as the share of the list that shows.
        sb.Draw(_art.Pixel, BarTrack, new Color(20, 26, 40) * 0.9f);
        if (_visible.Count > 0)
            sb.Draw(_art.Pixel, BarThumb, MaxScroll == 0 ? line * 0.5f : _barDrag || BarThumb.Contains(_mouse) ? new Color(150, 175, 225) : new Color(104, 126, 176));

        // Footer: description of the hovered item, then a hint.
        int fy = p.Bottom - 40;
        sb.Draw(_art.Pixel, new Rectangle(p.X + 4, fy - 4, p.Width - 8, 1), line);
        if (_hoverRow >= 0)
            _font.Draw(sb, Wrap(ItemCatalog.Get(_visible[_hoverRow].Id).Description, p.Width - 16), new Vector2(p.X + 8, fy), Color.White * 0.85f);
        _font.Draw(sb, "Click: details and recipes\nDrag to the bar. Tab: filter", new Vector2(p.X + 8, p.Bottom - 20), Color.White * 0.45f);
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
