using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>The Stone Kiln's fuel panel (Miller, 0.2.4), at the left of the screen while the inventory is open by a kiln.</summary>
public sealed class KilnPanel : UiPanel
{
    public KilnPanel(UiState ui) : base(ui) { }

    static Rectangle KilnRect => new(8, PanelY, 160, 106);
    public override Rectangle Rect => KilnRect;
    public override bool Shown => Ui.Open && Ui.KilnNear?.Invoke() != null;
    static Rectangle KilnMinus(int row) => new(KilnRect.Right - 42, KilnRect.Y + 20 + row * 22, 16, 16);
    static Rectangle KilnPlus(int row) => new(KilnRect.Right - 22, KilnRect.Y + 20 + row * 22, 16, 16);
    static Rectangle KilnToggle => new(KilnRect.X + 6, KilnRect.Y + 66, KilnRect.Width - 12, 14);

    /// <summary>A press of the mouse on the panel: its plus, minus and fuel buttons.</summary>
    public void Click(Point m)
    {
        // Shift moves five pieces at a time.
        int n = Ui.CraftMode != 0 ? 5 : 1;
        KilnAction? action = KilnMinus(0).Contains(m) ? KilnAction.TakeCharcoal : KilnPlus(0).Contains(m) ? KilnAction.AddCharcoal
            : KilnMinus(1).Contains(m) ? KilnAction.TakeIncendium : KilnPlus(1).Contains(m) ? KilnAction.AddIncendium : null;
        if (KilnToggle.Contains(m)) { action = KilnAction.ToggleFuel; n = 1; }
        if (action is not { } act) return;
        for (int i = 0; i < n; i++) Ui.KilnUse?.Invoke(act);
        Sfx.Play("ui_click", 0.4f, 0.05f);
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        if (!Ui.Open || Ui.KilnNear?.Invoke() is not { } fuel) return;
        Color bg = Bg, line = Line;
        var k = KilnRect;
        sb.Draw(Art.Pixel, k, bg);
        Outline(sb, k, line);
        sb.Draw(Art.Icons[ItemId.StoneKiln], new Vector2(k.X + 4, k.Y + 2), Color.White);
        Font.Draw(sb, "Stone Kiln", new Vector2(k.X + 24, k.Y + 6), Color.White);
        void Row(int row, ItemId item, int inKiln, bool chosen)
        {
            int y = k.Y + 20 + row * 22;
            if (chosen) sb.Draw(Art.Pixel, new Rectangle(k.X + 3, y - 2, k.Width - 6, 20), new Color(120, 60, 30) * 0.45f);
            sb.Draw(Art.Icons[item], new Vector2(k.X + 6, y), Color.White);
            Font.Draw(sb, $"{ItemCatalog.Get(item).Name} x{inKiln}", new Vector2(k.X + 26, y), Color.White);
            Font.Draw(sb, $"You have {inv.Count(item)}", new Vector2(k.X + 26, y + 9), Color.White * 0.5f);
            Button(KilnMinus(row), "-", inKiln > 0);
            Button(KilnPlus(row), "+", inv.Has(item) && inKiln < KilnFuel.MaxPieces);
        }
        void Button(Rectangle r, string label, bool live)
        {
            bool hot = live && r.Contains(Ui.Mouse);
            sb.Draw(Art.Pixel, r, !live ? new Color(40, 44, 56) : hot ? new Color(96, 150, 90) : new Color(62, 110, 66));
            Outline(sb, r, !live ? new Color(70, 76, 92) : hot ? new Color(220, 255, 200) : new Color(140, 200, 130));
            Font.Draw(sb, label, new Vector2(r.X + (r.Width - Font.Measure(label)) / 2 + 1, r.Y + 5), live ? Color.White : Color.White * 0.35f);
        }
        Row(0, ItemId.Charcoal, fuel.Charcoal, !fuel.UseIncendium);
        Row(1, ItemId.Incendium, fuel.Incendium, fuel.UseIncendium);
        // Which fuel it lights next.
        var t = KilnToggle;
        bool over = t.Contains(Ui.Mouse);
        sb.Draw(Art.Pixel, t, over ? new Color(150, 84, 40) : new Color(110, 60, 32));
        Outline(sb, t, over ? new Color(255, 220, 160) : new Color(220, 150, 90));
        string burn = $"Fuel in use: {(fuel.UseIncendium ? "Incendium" : "Charcoal")}";
        Font.Draw(sb, burn, new Vector2(t.X + (t.Width - Font.Measure(burn)) / 2, t.Y + 4), Color.White);
        // The meter: a pip a craft. Bright for the piece burning now, dimmer for the fuel waiting.
        int left = fuel.CraftsLeft;
        const int Pips = 20;
        for (int i = 0; i < Pips; i++)
        {
            var pip = new Rectangle(k.X + 7 + i * 7, k.Y + 84, 6, 7);
            sb.Draw(Art.Pixel, pip, i < fuel.Left ? new Color(255, 150, 40) : i < left ? new Color(170, 70, 34) : new Color(34, 38, 50));
        }
        Font.Draw(sb, $"Crafts left: {left}", new Vector2(k.X + 7, k.Y + 94), left > 0 ? new Color(255, 214, 150) : new Color(255, 130, 130));
    }
}
