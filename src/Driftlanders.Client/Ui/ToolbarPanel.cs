using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The quick slots along the bottom of the screen, always shown: the slots and their counts, the name of the item
/// just picked, the pickup notes over the bar, and the recipe card under a Shift-held mouse.
/// </summary>
public sealed class ToolbarPanel : UiPanel
{
    const int SlotSize = 22, SlotGap = 2;

    readonly List<(string Text, double Until)> _toasts = new();
    readonly Dictionary<ItemId, int> _lastCounts = new();
    int _lastVersion = -1;
    double _selectedShownUntil;
    /// <summary>The bar came from a save: what is in the pack on arrival is not new, so nothing is put on the bar for it.</summary>
    public bool Restored;

    public ToolbarPanel(UiState ui) : base(ui) { }

    public override Rectangle Rect => Rectangle.Union(SlotRect(0), SlotRect(Toolbar.Slots - 1));
    public override bool Shown => true;
    /// <summary>On a slot (the gaps between slots are not the bar).</summary>
    public override bool Contains(Point m) => SlotAt(m) >= 0 || OnCopySlot(m);

    /// <summary>The copy slot, a little apart to the left of slot 1. It shows once something has been copied.</summary>
    public static Rectangle CopyRect { get { var first = SlotRect(0); return new Rectangle(first.X - SlotSize - 8, first.Y, SlotSize, SlotSize); } }
    public bool OnCopySlot(Point m) => Toolbar.Copied != ItemId.None && CopyRect.Contains(m);

    /// <summary>The slot under a point, or -1.</summary>
    public static int SlotAt(Point m)
    {
        for (int i = 0; i < Toolbar.Slots; i++) if (SlotRect(i).Contains(m)) return i;
        return -1;
    }

    public static Rectangle SlotRect(int i)
    {
        int total = Toolbar.Slots * SlotSize + (Toolbar.Slots - 1) * SlotGap;
        int x0 = (WorldRenderer.ViewW - total) / 2;
        return new Rectangle(x0 + i * (SlotSize + SlotGap), WorldRenderer.ViewH - SlotSize - 4, SlotSize, SlotSize);
    }

    /// <summary>Watches the inventory for new items: toasts, and the first free quick slot for each new kind of item.</summary>
    public void Sync(Inventory inv, double now)
    {
        Ui.Now = now;
        if (inv.Version == _lastVersion) return;
        bool first = _lastVersion == -1;
        _lastVersion = inv.Version;
        foreach (var row in inv.Rows)
        {
            int before = _lastCounts.GetValueOrDefault(row.Id);
            if (row.Count > before && !first)
                _toasts.Add(($"+{row.Count - before} {ItemCatalog.Get(row.Id).Name}", now + 2.5));
            // A tool upgraded by a recipe takes over the slot of the tool it was made from.
            if (first && Restored) continue;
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

    /// <summary>Picks a quick slot, and shows its item's name over the bar for a moment.</summary>
    public void Select(int i)
    {
        Toolbar.Selected = i;
        _selectedShownUntil = Ui.Now + 1.5;
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        Color panelBg = Bg, line = Line;
        if (Toolbar.Copied != ItemId.None)
        {
            var r = CopyRect;
            bool sel = Toolbar.Selected == Toolbar.CopySlot;
            sb.Draw(Art.Pixel, r, sel ? new Color(70, 90, 130) * 0.92f : panelBg);
            Outline(sb, r, sel ? new Color(255, 230, 150) : line);
            sb.Draw(Art.Icons[Toolbar.Copied], new Vector2(r.X + 3, r.Y + 3), Color.White * (inv.Count(Toolbar.Copied) > 0 ? 1f : 0.35f));
        }
        // Toolbar.
        for (int i = 0; i < Toolbar.Slots; i++)
        {
            var r = SlotRect(i);
            bool sel = i == Toolbar.Selected;
            sb.Draw(Art.Pixel, r, sel ? new Color(70, 90, 130) * 0.92f : panelBg);
            Outline(sb, r, sel ? new Color(255, 230, 150) : line);
            var item = Toolbar[i];
            if (item != ItemId.None && !(Ui.Dragging && Ui.DragFromSlot == i))
            {
                int count = inv.Count(item);
                sb.Draw(Art.Icons[item], new Vector2(r.X + 3, r.Y + 3), Color.White * (count > 0 ? 1f : 0.35f));
                if (count > 1)
                {
                    string c = count.ToString();
                    Font.Draw(sb, c, new Vector2(r.Right - Font.Measure(c) - 1, r.Bottom - 8), Color.White);
                }
            }
            Font.Draw(sb, Toolbar.Label(i), new Vector2(r.X + 2, r.Y + 1), Color.White * 0.55f);
        }
        if (Ui.Now < _selectedShownUntil && Toolbar.SelectedItem != ItemId.None)
        {
            string name = ItemCatalog.Get(Toolbar.SelectedItem).Name;
            Font.Draw(sb, name, new Vector2((WorldRenderer.ViewW - Font.Measure(name)) / 2, SlotRect(0).Y - 12), Color.White);
        }

        DrawQuickRecipe(sb, inv);

        // Pickup toasts, newest at the bottom.
        int ty = SlotRect(0).Y - 26;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            var (text, until) = _toasts[i];
            if (Ui.Now > until) { _toasts.RemoveAt(i); continue; }
            float a = (float)Math.Clamp((until - Ui.Now) / 0.6, 0, 1);
            Font.Draw(sb, text, new Vector2(SlotRect(0).X, ty), new Color(200, 255, 190) * a);
            ty -= 10;
        }
    }

    /// <summary>The recipe a Shift click on a toolbar item uses: the first that makes it which you can craft now, else the first that makes it.</summary>
    public Recipe? QuickRecipe(Inventory inv, ItemId item)
    {
        Recipe? first = null;
        foreach (var r in RecipeCatalog.Making(item))
        {
            if (Ui.CanMake(inv, r)) return r;
            first ??= r;
        }
        return first;
    }

    /// <summary>Holding Shift over a toolbar item: a small card over the slot with the recipe a click would craft.</summary>
    void DrawQuickRecipe(SpriteBatch sb, Inventory inv)
    {
        Color bg = Bg, line = Line;
        if (Ui.CraftMode == 0 || Ui.Dragging) return;
        for (int i = 0; i < Toolbar.Slots; i++)
        {
            var slot = SlotRect(i);
            if (!slot.Contains(Ui.Mouse) || Toolbar[i] == ItemId.None) continue;
            string name = ItemCatalog.Get(Toolbar[i]).Name;
            if (QuickRecipe(inv, Toolbar[i]) is not { } recipe)
            {
                string none = name + ": no recipe";
                var nb = new Rectangle(Math.Clamp(slot.Center.X - (Font.Measure(none) + 8) / 2, 2, WorldRenderer.ViewW - Font.Measure(none) - 10), slot.Y - 16, Font.Measure(none) + 8, 12);
                sb.Draw(Art.Pixel, nb, bg); Outline(sb, nb, line);
                Font.Draw(sb, none, new Vector2(nb.X + 4, nb.Y + 3), Color.White * 0.7f);
                return;
            }
            bool can = Ui.CanMake(inv, recipe);
            int times = !can ? 0 : Ui.CraftMode == 2 ? Crafting.MaxCrafts(inv, recipe) : 1;
            string hint = can ? $"Click: make {times * recipe.Output.Count}" : Crafting.CanCraft(inv, recipe) ? UiState.NeedsText(recipe) : "Missing materials";
            int w = 8 + RecipeLineWidth(inv, recipe);
            w = Math.Max(w, Math.Max(Font.Measure(name), Font.Measure(hint)) + 8);
            var box = new Rectangle(Math.Clamp(slot.Center.X - w / 2, 2, WorldRenderer.ViewW - w - 2), slot.Y - 46, w, 42);
            sb.Draw(Art.Pixel, box, bg);
            Outline(sb, box, can ? new Color(140, 200, 130) : line);
            Font.Draw(sb, name, new Vector2(box.X + 4, box.Y + 3), Color.White);
            DrawRecipeLine(sb, inv, recipe, box.X + 4, box.Y + 12);
            Font.Draw(sb, hint, new Vector2(box.X + 4, box.Y + 32), can ? new Color(190, 240, 180) : new Color(255, 150, 150));
            return;
        }
    }
}
