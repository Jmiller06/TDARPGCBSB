using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// The toolbar and the inventory screen. Since 0.3 it is made of panels (<see cref="UiPanel"/>): the quick slots,
/// the item list, the description and crafting panel, and the kiln's fuel panel. This class owns them, hands the
/// mouse and keys to each in turn, and looks after what goes between panels: dragging an item from the list or a
/// slot onto the bar. Everything is in 640x360 view pixels.
/// </summary>
public sealed class InventoryUi
{
    readonly UiState _ui;
    readonly ToolbarPanel _bar;
    readonly ItemListPanel _list;
    readonly ItemDetailPanel _detail;
    readonly KilnPanel _kiln;
    readonly CharacterPanel _character;
    readonly TalentPanel _talents;
    readonly QuestTrackerPanel _tracker;
    readonly QuestPanel _quests;
    /// <summary>Every panel, in the order they are drawn: later ones lie over earlier ones.</summary>
    readonly UiPanel[] _panels;

    public InventoryUi(Art art, PixelFont font)
    {
        _ui = new UiState(art, font);
        _bar = new ToolbarPanel(_ui);
        _list = new ItemListPanel(_ui);
        _detail = new ItemDetailPanel(_ui);
        _kiln = new KilnPanel(_ui);
        _character = new CharacterPanel(_ui);
        _talents = new TalentPanel(_ui);
        _tracker = new QuestTrackerPanel(_ui);
        _quests = new QuestPanel(_ui);
        _panels = new UiPanel[] { _tracker, _bar, _character, _talents, _detail, _list, _kiln, _quests };
    }

    public Toolbar Toolbar => _ui.Toolbar;
    public bool Open { get => _ui.Open; set => _ui.Open = value; }
    /// <summary>Is the Character panel open (C, 0.3.3).</summary>
    public bool CharacterOpen { get => _ui.CharacterOpen; set => _ui.CharacterOpen = value; }
    /// <summary>Does the inventory's search box have the keys (0.4.1)? Then typing goes to it and nothing else.</summary>
    public bool SearchFocused { get => _ui.SearchFocused; set => _ui.SearchFocused = value; }
    public void TypeSearch(char c) => _list.TypeSearch(c);
    public void SetSearch(string text) => _list.SetSearch(text);
    public bool TalentsOpen { get => _ui.TalentsOpen; set => _ui.TalentsOpen = value; }
    /// <summary>Is the quest screen open (L, 0.5.2). It has the middle of the screen to itself: opening it shuts the other panels, and opening one of them shuts it.</summary>
    public bool QuestsOpen { get => _ui.QuestsOpen; set => _ui.QuestsOpen = value; }
    public Action<string, bool>? TrackRequested { get => _ui.TrackRequested; set => _ui.TrackRequested = value; }
    public Action<Talent>? TalentRequested { get => _ui.TalentRequested; set => _ui.TalentRequested = value; }
    /// <summary>The player's own state, for the Character panel. Set by the game.</summary>
    public Func<PlayerState?>? Me { get => _ui.Me; set => _ui.Me = value; }
    /// <summary>The player's display name, for the Character panel. Set by the game.</summary>
    public Func<string>? MyName { get => _ui.MyName; set => _ui.MyName = value; }
    /// <summary>Called to put on an item, in a slot or wherever it goes.</summary>
    public Action<ItemId, EquipSlot?>? EquipRequested { get => _ui.EquipRequested; set => _ui.EquipRequested = value; }
    /// <summary>Called to take off what is in a slot.</summary>
    public Action<EquipSlot>? UnequipRequested { get => _ui.UnequipRequested; set => _ui.UnequipRequested = value; }
    /// <summary>The favorites (0.5.2), and what is called when one is added or taken off.</summary>
    public System.Collections.Generic.HashSet<ItemId> Favorites { get => _ui.Favorites; set => _ui.Favorites = value; }
    public Action? FavoritesChanged { get => _ui.FavoritesChanged; set => _ui.FavoritesChanged = value; }
    /// <summary>The item whose description and recipes are shown, or None.</summary>
    public ItemId Inspected => _ui.Inspected;
    /// <summary>Called when the player presses CRAFT on a recipe.</summary>
    public Action<Recipe, int>? CraftRequested { get => _ui.CraftRequested; set => _ui.CraftRequested = value; }
    /// <summary>Is a crafting station of this kind near the player now? Set by the game (0.2.4). Unset: none is.</summary>
    public Func<CraftStation, bool>? StationNear { get => _ui.StationNear; set => _ui.StationNear = value; }
    /// <summary>What the kiln in reach holds, or null with none near. Set by the game.</summary>
    public Func<KilnFuel?>? KilnNear { get => _ui.KilnNear; set => _ui.KilnNear = value; }
    /// <summary>How many crafts the fuel in reach allows. Set by the game.</summary>
    public Func<int>? KilnCrafts { get => _ui.KilnCrafts; set => _ui.KilnCrafts = value; }
    /// <summary>Called when the player presses one of the fuel panel's buttons.</summary>
    public Action<KilnAction>? KilnUse { get => _ui.KilnUse; set => _ui.KilnUse = value; }
    /// <summary>Test aid: 1 acts as if Shift were held, 2 as if Ctrl+Shift were.</summary>
    public int ForceCraftMode;
    /// <summary>How many recipes are scrolled off the top of the description panel. Settable as a test aid.</summary>
    public int RecipeScroll { get => _detail.RecipeScroll; set => _detail.RecipeScroll = value; }

    /// <summary>Puts back the quick slots a world was saved with.</summary>
    public void RestoreToolbar(byte[] data) => _bar.Restored = Toolbar.Restore(data) || _bar.Restored;

    /// <summary>Opens the description panel for an item (None closes it).</summary>
    public void Inspect(ItemId item) => _detail.Inspect(item);

    /// <summary>Test aid: the tab the inventory opens on, by label.</summary>
    public string? StartFilter { set => _list.StartFilter = value; }

    public static Rectangle SlotRect(int i) => ToolbarPanel.SlotRect(i);

    /// <summary>True when the mouse is over UI, so a click shouldn't swing the axe.</summary>
    public bool MouseOverUi(Point m)
    {
        foreach (var panel in _panels)
            if (panel.Contains(m)) return true;
        return _ui.Dragging;
    }

    /// <summary>Watches the inventory for new items: toasts, and the first free quick slot for each new kind of item.</summary>
    public void Sync(Inventory inv, double now) => _bar.Sync(inv, now);

    /// <summary>Puts an item in the copy slot to the left of the bar and selects it (a middle click in the builders; 0.5.1).</summary>
    public void CopyToBar(ItemId item) { Toolbar.Copied = item; _bar.Select(Toolbar.CopySlot); }

    static readonly Keys[] NumberKeys =
    {
        Keys.D1, Keys.D2, Keys.D3, Keys.D4, Keys.D5, Keys.D6, Keys.D7, Keys.D8, Keys.D9, Keys.D0,
        Keys.NumPad1, Keys.NumPad2, Keys.NumPad3, Keys.NumPad4, Keys.NumPad5, Keys.NumPad6, Keys.NumPad7, Keys.NumPad8, Keys.NumPad9, Keys.NumPad0,
    };

    bool _wasOpen;
    Point? _characterPress;

    bool NearAnyStation() =>
        _ui.StationNear is { } near && (near(CraftStation.Workbench) || near(CraftStation.MasonrySlab) || near(CraftStation.Kiln));

    /// <summary>Handles UI input. <paramref name="pressed"/> says if a key went down this frame.</summary>
    public void Update(Inventory inv, Func<Keys, bool> pressed, MouseState mouse, MouseState prevMouse, Point m)
    {
        _ui.Mouse = m;
        if (pressed(Keys.I)) { Open = !Open; Sfx.Play("inventory_open", Open ? 0.5f : 0.35f, 0.05f); }
        if (pressed(Keys.C)) { CharacterOpen = !CharacterOpen; Sfx.Play("inventory_open", CharacterOpen ? 0.5f : 0.35f, 0.1f); }
        if (pressed(Keys.T)) { _ui.TalentsOpen = !_ui.TalentsOpen; Sfx.Play("inventory_open", _ui.TalentsOpen ? 0.5f : 0.35f, 0.15f); }
        if (pressed(Keys.I) || pressed(Keys.C) || pressed(Keys.T)) _ui.QuestsOpen = false;
        if (pressed(Keys.L))
        {
            _ui.QuestsOpen = !_ui.QuestsOpen;
            if (_ui.QuestsOpen) { Open = false; CharacterOpen = false; _ui.TalentsOpen = false; }
            Sfx.Play("inventory_open", _ui.QuestsOpen ? 0.5f : 0.35f, 0.2f);
        }
        if (!Open) { _ui.Inspected = ItemId.None; _ui.SearchFocused = false; }   // (the search stays until it is deleted: Miller, 0.5.2)
        // Each time it opens (I, or E on a station): the Craftable tab beside a crafting station, All elsewhere (Miller, 0.3.1).
        if (Open && !_wasOpen) _list.OpenOn(NearAnyStation());
        _wasOpen = Open;
        if (Open && pressed(Keys.Tab))
        {
            var held = Keyboard.GetState();
            _list.NextFilter(held.IsKeyDown(Keys.LeftShift) || held.IsKeyDown(Keys.RightShift) ? -1 : 1);
        }

        _list.Refresh(inv);
        _list.Hover(m);

        // Number keys: assign the hovered row to that slot, or pick that slot.
        foreach (var key in NumberKeys)
        {
            if (!pressed(key)) continue;
            int slot = Toolbar.SlotForKey(key);
            if (_list.Hovered != ItemId.None) Toolbar.Assign(slot, _list.Hovered);
            else _bar.Select(slot);
        }

        // The wheel scrolls the panel under the mouse, or else steps along the quick slots.
        int wheel = mouse.ScrollWheelValue - prevMouse.ScrollWheelValue;
        if (wheel != 0)
        {
            int dir = wheel > 0 ? -1 : 1;
            if (!_quests.Wheel(inv, m, dir) && !_detail.Wheel(m, dir) && !_list.Wheel(m, dir))
                _bar.Select((Toolbar.Selected + dir + Toolbar.Slots) % Toolbar.Slots);
        }

        bool down = mouse.LeftButton == ButtonState.Pressed, wasDown = prevMouse.LeftButton == ButtonState.Pressed;
        bool rightClick = mouse.RightButton == ButtonState.Pressed && prevMouse.RightButton == ButtonState.Released;

        // Shift on CRAFT makes up to five at once, Ctrl+Shift as many as you have the materials for.
        var keys = Keyboard.GetState();
        bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        _ui.CraftMode = ForceCraftMode != 0 ? ForceCraftMode : shift && ctrl ? 2 : shift ? 1 : 0;

        if (down && !wasDown && _kiln.Contains(m)) _kiln.Click(m);
        if (down && !wasDown && _talents.Contains(m)) _talents.Click(m);
        if (down && !wasDown && _quests.Contains(m)) _quests.Click(inv, m);
        _detail.Update(inv, down, wasDown, m);
        _list.UpdateScrollbar(down, wasDown, m);

        if (down && !wasDown)
        {
            if (_character.Contains(m)) _characterPress = m;
            _ui.SearchFocused = Open && _list.SearchRect.Contains(m);   // a click in the search box gives it the keys; anywhere else takes them away
            if (Open)
            {
                _list.ClickClear(m);
                _list.ClickTabs(m);
                if (_list.Hovered != ItemId.None) { _ui.DragItem = _list.Hovered; _ui.DragFromSlot = -1; _ui.DragStart = m; }
            }
            if (_bar.OnCopySlot(m)) _bar.Select(Toolbar.CopySlot);
            for (int i = 0; i < Toolbar.Slots; i++)
            {
                if (!SlotRect(i).Contains(m)) continue;
                // Shift click makes one of what the slot holds, Ctrl+Shift click as many as the materials allow (Miller, 0.2.3):
                // a quick refill for a block that has run out. It doesn't select the slot or start a drag.
                if (_ui.CraftMode != 0 && Toolbar[i] != ItemId.None)
                {
                    if (_bar.QuickRecipe(inv, Toolbar[i]) is { } quick && _ui.CanMake(inv, quick))
                        CraftRequested?.Invoke(quick, _ui.CraftMode == 2 ? Crafting.MaxCrafts(inv, quick) : 1);
                    continue;
                }
                _bar.Select(i);
                if (Toolbar[i] != ItemId.None) { _ui.DragItem = Toolbar[i]; _ui.DragFromSlot = i; _ui.DragStart = m; }
            }
        }
        if (down && _ui.DragItem != ItemId.None && !_ui.Dragging)
        {
            int dx = m.X - _ui.DragStart.X, dy = m.Y - _ui.DragStart.Y;
            if (dx * dx + dy * dy > 9) _ui.Dragging = true;
        }
        if (!down && wasDown && _ui.DragItem != ItemId.None)
        {
            if (_ui.Dragging)
            {
                int target = ToolbarPanel.SlotAt(m);
                // Dropped on the Character panel (0.3.3): put on, if it is something to wear. The bar keeps its slot.
                if (target < 0 && _character.Contains(m)) _character.Drop(inv, m, _ui.DragItem);
                else if (target >= 0 && _ui.DragFromSlot >= 0) Toolbar.Swap(_ui.DragFromSlot, target);
                else if (target >= 0) Toolbar.Assign(target, _ui.DragItem);
                else if (_ui.DragFromSlot >= 0) Toolbar.Clear(_ui.DragFromSlot);  // dragged off the bar
            }
            // A plain click on a list row opens that item's description; clicking it again closes it.
            else if (Open && _ui.DragFromSlot < 0 && _list.Hovered != ItemId.None && _list.Hovered == _ui.DragItem)
                Inspect(Inspected == _ui.DragItem ? ItemId.None : _ui.DragItem);
            // A click on a toolbar slot while the inventory is open shows that item there too: its row is
            // brought into view and its description and recipes slide out (Miller, 0.2.3).
            else if (Open && _ui.DragFromSlot >= 0 && SlotRect(_ui.DragFromSlot).Contains(m))
            {
                Inspect(_ui.DragItem);
                _list.Reveal(inv, _ui.DragItem);
            }
            _ui.DragItem = ItemId.None;
            _ui.DragFromSlot = -1;
            _ui.Dragging = false;
        }
        // A click on the Character panel that is not the end of a drag: take off, or turn the doll.
        if (!down && wasDown && _characterPress is { } press)
        {
            if (!_ui.Dragging && _character.Contains(m) && (press - m).ToVector2().LengthSquared() <= 9) _character.Click(inv, m);
            _characterPress = null;
        }
        if (rightClick && ToolbarPanel.SlotAt(m) is >= 0 and var cleared) Toolbar.Clear(cleared);
        // Right click on something to wear in the list puts it on; on a worn slot, takes it off (0.3.3).
        if (rightClick && Open && _list.Hovered is var hovered && (ItemCatalog.Find(hovered) is WearableItem or { IsHandEquipment: true }) && inv.Has(hovered))
            EquipRequested?.Invoke(hovered, null);
        if (rightClick && _character.SlotAt(m) is { } off && inv.Worn[off] != ItemId.None) UnequipRequested?.Invoke(off);
    }

    public void Draw(SpriteBatch sb, Inventory inv)
    {
        foreach (var panel in _panels) panel.Draw(sb, inv);
        if (_ui.Dragging && _ui.DragItem != ItemId.None)
            sb.Draw(_ui.Art.Icons[_ui.DragItem], new Vector2(_ui.Mouse.X - 8, _ui.Mouse.Y - 8), Color.White * 0.9f);
    }
}
