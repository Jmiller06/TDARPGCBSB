using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The Character panel (Miller, 0.3.3): C opens it on the left of the screen, on its own or beside the inventory.
/// It shows the player drawn three times its size with what they wear, their level, health and armour, and twelve equipment slots:
/// Head, Neck, Body, Back and Hands down the left; Belt, Legs, Feet and both Rings down the right; Main and Off Hand under the doll. Drag a wearable
/// from the inventory or the bar onto its slot to put it on; click a filled slot to take it off.
/// </summary>
public sealed class CharacterPanel : UiPanel
{
    const int X = 6, Y = PanelY, W = 156, H = 284, Slot = 20, RowStep = 31, SlotTop = Y + 48;

    // Miller (0.4.1): Back between Body and Hands, both rings and the Belt (over Legs) on the right, and Main and
    // Off Hand side by side under the doll.
    static readonly EquipSlot[] Left = { EquipSlot.Head, EquipSlot.Neck, EquipSlot.Body, EquipSlot.Back, EquipSlot.Hands };
    static readonly EquipSlot[] Right = { EquipSlot.Belt, EquipSlot.Legs, EquipSlot.Feet, EquipSlot.Ring1, EquipSlot.Ring2 };

    readonly Painter _paint = new();
    /// <summary>Which way the doll in the panel faces; a click on it turns it.</summary>
    DollFacing _facing = DollFacing.South;

    public CharacterPanel(UiState ui) : base(ui) { }

    public override Rectangle Rect => new(X, Y, W, H);
    public override bool Shown => Ui.CharacterOpen;

    public static Rectangle SlotRect(EquipSlot slot)
    {
        int i = Array.IndexOf(Left, slot);
        if (i >= 0) return new Rectangle(X + 8, SlotTop + i * RowStep, Slot, Slot);
        i = Array.IndexOf(Right, slot);
        if (i >= 0) return new Rectangle(X + W - 8 - Slot, SlotTop + i * RowStep, Slot, Slot);
        int bottom = SlotTop + 5 * RowStep;   // the hands, under the doll in the middle
        return new Rectangle(slot == EquipSlot.MainHand ? X + W / 2 - Slot - 6 : X + W / 2 + 6, bottom, Slot, Slot);
    }

    /// <summary>The slot under a point while the panel is open, or null.</summary>
    public EquipSlot? SlotAt(Point m)
    {
        if (!Shown) return null;
        for (var s = EquipSlot.Head; (int)s < Equipment.Slots; s++)
            if (SlotRect(s).Contains(m)) return s;
        return null;
    }

    Rectangle DollRect => new(X + 36, SlotTop - 4, W - 72, 4 * RowStep + Slot + 8);

    /// <summary>A click (press and release) on the panel: a filled slot takes that thing off; the doll turns round.</summary>
    public void Click(Inventory inv, Point m)
    {
        if (SlotAt(m) is { } slot)
        {
            if (inv.Worn[slot] != ItemId.None) { Ui.UnequipRequested?.Invoke(slot); Sfx.Play("inventory_open", 0.35f, 0.1f); }
        }
        else if (DollRect.Contains(m)) _facing = (DollFacing)(((int)_facing + 1) % 4);
    }

    /// <summary>Something dropped on the panel: on a slot it fits, it is put on there. False if it went nowhere.</summary>
    public bool Drop(Inventory inv, Point m, ItemId item)
    {
        if (inv.Worn.SlotFor(item) == null || !inv.Has(item)) return false;
        var at = SlotAt(m);
        if (at is { } slot && !Equipment.Fits(item, slot)) return false;
        if (at == null && !Rect.Contains(m)) return false;
        Ui.EquipRequested?.Invoke(item, at);   // dropped on the panel but not a slot: wherever it goes
        Sfx.Play("inventory_open", 0.5f, 0.1f);
        return true;
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        if (!Shown) return;
        var r = Rect;
        Box(sb, r, Bg, Line);
        Font.Draw(sb, "Character", new Vector2(r.X + 6, r.Y + 5), Color.White);
        Font.Draw(sb, "C", new Vector2(r.Right - 12, r.Y + 5), Color.White * 0.4f);

        var me = Ui.Me?.Invoke();
        string name = Ui.MyName?.Invoke() ?? "";
        if (name.Length > 0) Font.Draw(sb, name, new Vector2(r.X + 6, r.Y + 17), new Color(255, 230, 150));
        if (me is { } s)
        {
            string stats = $"LV {s.Level}   {PlayerClasses.Name(s.Class)}   HP {Math.Max(0, s.Health)}/{s.MaxHealth}";
            Font.Draw(sb, stats, new Vector2(r.X + 6, r.Y + 28), Color.White * 0.85f);
        }

        // The doll, three times its size, wearing what is worn, standing on a little shadow.
        var dr = DollRect;
        sb.Draw(Art.Pixel, dr, new Color(40, 52, 78) * 0.5f);
        var feet = new Vector2(dr.Center.X, dr.Bottom - 24);
        sb.Draw(Art.Shadow, feet, null, Color.White * 0.8f, 0, new Vector2(7, 3), 3f, SpriteEffects.None, 0);
        if (Art.Doll.Ready)
            Art.Doll.Draw(_paint.Direct(sb), feet, _facing, Outfits.Pieces(inv.Worn), Color.White, size: 3f);
        else
            sb.Draw(Art.Player, feet, null, Color.White, 0, new Vector2(8, 23), 3f, SpriteEffects.None, 0);
        if (dr.Contains(Ui.Mouse) && SlotAt(Ui.Mouse) == null)
            Font.Draw(sb, "Click to turn", new Vector2(dr.Center.X - Font.Measure("Click to turn") / 2, dr.Bottom - 12), Color.White * 0.45f);

        // The slots: an icon where something is worn, the slot's name under each. Dragging something that fits lights its slot.
        var dragged = Ui.Dragging ? Ui.DragItem : ItemId.None;
        for (var slot = EquipSlot.Head; (int)slot < Equipment.Slots; slot++)
        {
            var box = SlotRect(slot);
            var worn = inv.Worn[slot];
            bool fits = dragged != ItemId.None && Equipment.Fits(dragged, slot);
            bool hot = box.Contains(Ui.Mouse);
            sb.Draw(Art.Pixel, box, fits ? new Color(62, 110, 66) * 0.9f : new Color(30, 38, 58) * 0.95f);
            Outline(sb, box, fits ? new Color(160, 230, 150) : hot ? new Color(220, 230, 255) : Line);
            if (worn != ItemId.None && Art.Icons.TryGetValue(worn, out var icon)) sb.Draw(icon, new Vector2(box.X + 2, box.Y + 2), Color.White);
            string label = Equipment.NameOf(slot);
            Font.Draw(sb, label, new Vector2(box.Center.X - Font.Measure(label) / 2, box.Bottom + 2), Color.White * (worn != ItemId.None ? 0.75f : 0.45f));
        }

        // Bottom: armour, and what the mouse is on.
        int armor = inv.Worn.Armor;
        var line = r.Bottom - 34;
        sb.Draw(Art.Pixel, new Rectangle(r.X + 4, line - 4, r.Width - 8, 1), Line);
        int speed = (int)System.MathF.Round((inv.Worn.SpeedFactor - 1f) * 100f);
        string gearLine = speed != 0 ? $"Armor {armor}, speed +{speed}%" : armor > 0 ? $"Armor {armor}: hits on you -{armor}" : "Armor 0";
        Font.Draw(sb, gearLine, new Vector2(r.X + 6, line), armor > 0 || speed != 0 ? new Color(170, 230, 160) : Color.White * 0.6f);
        string hint = "Drag gear onto a slot";
        if (SlotAt(Ui.Mouse) is { } over)
            hint = inv.Worn[over] is var w && w != ItemId.None ? $"{ItemCatalog.Get(w).Name}. Click to take off" : $"{Equipment.NameOf(over)}: empty";
        Font.Draw(sb, Wrap(hint, r.Width - 12), new Vector2(r.X + 6, line + 11), Color.White * 0.55f);
    }
}
