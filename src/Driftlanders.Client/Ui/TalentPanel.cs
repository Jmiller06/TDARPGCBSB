using System;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The Talent panel (Miller, 0.4.1): T opens it, to the right of the Character panel when that is open, else on the
/// left. Three headers: Drifter (everyone's tree), Class (opens at level 10) and Specialization (level 20). The
/// Drifter tree is a carved stone tablet of a blank Drifter holding a hatchet and a torch, with a button for each
/// talent over its part of the figure. A click puts a point in it.
/// </summary>
public sealed class TalentPanel : UiPanel
{
    const int W = 200, H = 300, Btn = 18, GlyphSize = 176;
    const int TabY = 30, TabH = 20, GlyphTop = TabY + TabH + 4;

    TalentTreeKind _tab = TalentTreeKind.Drifter;
    /// <summary>How much the talent buttons show (Miller, 0.4.1): they fade out while the mouse is off the panel, leaving the tablet.</summary>
    float _shown = 1f;
    double _lastDraw;
    /// <summary>Seconds a full fade takes.</summary>
    const float FadeTime = 0.3f;

    public TalentPanel(UiState ui) : base(ui) { }

    int X => Ui.CharacterOpen ? 6 + 156 + 2 : 6;
    int Y => PanelY;
    public override Rectangle Rect => new(X, Y, W, H);
    public override bool Shown => Ui.TalentsOpen;

    Rectangle GlyphRect => new(X + (W - GlyphSize) / 2, Y + GlyphTop, GlyphSize, GlyphSize);

    /// <summary>Miller's sketch (447 x 489) onto the tablet: the same mapping as tools/make_talent_glyph.py.</summary>
    static Vector2 G(float x, float y) => new((x - 223) * 0.40f + 88, (y - 25) * 0.40f + 10);

    /// <summary>Where each talent's button sits on the figure, in sketch pixels: the fallback for the drawn placeholder.</summary>
    static Vector2 SketchSpot(Talent t) => t switch
    {
        Talent.Acclimation => G(229, 75),         // head
        Talent.MightOfArms => G(140, 188),        // the arm holding the hatchet
        Talent.Conditioning => G(231, 165),       // upper torso
        Talent.Handiness => G(311, 183),          // the arm holding the torch
        Talent.HatchetSpecialist => G(58, 133),   // the hatchet's blade
        Talent.Fortitude => G(231, 238),          // lower torso
        Talent.Craftiness => G(359, 207),         // the torch
        _ => G(232, 338),                         // legs: Fleet of Foot
    };

    static System.Collections.Generic.Dictionary<Talent, Vector2>? _spots;

    /// <summary>
    /// Where each talent's button sits on the tablet, in its 176 x 176 pixels. art/ui/talent_glyph.txt says, a line
    /// a talent ("Acclimation 90 40"), so new art can move them; a talent it leaves out goes where the sketch had it.
    /// </summary>
    static Vector2 SpotOf(Talent t)
    {
        if (_spots == null)
        {
            _spots = new();
            var path = System.IO.Path.Combine(Art.ArtFolder, "ui", "talent_glyph.txt");
            if (System.IO.File.Exists(path))
                foreach (var line in System.IO.File.ReadAllLines(path))
                {
                    var bits = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (bits.Length >= 3 && !bits[0].StartsWith('#') && Enum.TryParse<Talent>(bits[0], true, out var at)
                        && float.TryParse(bits[1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var x)
                        && float.TryParse(bits[2], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var y))
                        _spots[at] = new Vector2(x, y);
                }
        }
        return _spots.TryGetValue(t, out var v) ? v : SketchSpot(t);
    }

    Rectangle ButtonRect(Talent t)
    {
        var at = SpotOf(t);
        var g = GlyphRect;
        return new Rectangle(g.X + (int)at.X - Btn / 2, g.Y + (int)at.Y - Btn / 2, Btn, Btn);
    }

    Rectangle TabRect(int i)
    {
        int w = (W - 12) / 3;
        return new Rectangle(X + 6 + i * w, Y + TabY, w - 2, TabH);
    }

    static string TabName(TalentTreeKind k) => k switch { TalentTreeKind.Drifter => "Drifter", TalentTreeKind.Class => "Class", _ => "Spec." };

    static int TabLevel(TalentTreeKind k) => k switch { TalentTreeKind.Class => TalentTree.ClassLevel, TalentTreeKind.Specialization => TalentTree.SpecializationLevel, _ => 1 };

    Talent? TalentAt(Point m)
    {
        if (!Shown || _tab != TalentTreeKind.Drifter) return null;
        foreach (var def in TalentTree.Drifter)
            if (ButtonRect(def.Id).Contains(m)) return def.Id;
        return null;
    }

    /// <summary>A click on the panel: a header shows its tree; a talent gets a point, if the rules allow.</summary>
    public void Click(Point m)
    {
        for (int i = 0; i < 3; i++)
            if (TabRect(i).Contains(m)) { _tab = (TalentTreeKind)i; Sfx.Play("inventory_open", 0.3f, 0.1f); return; }
        if (TalentAt(m) is { } t && Ui.Me?.Invoke() is { } me)
        {
            if (TalentTree.Problem(me, t) == null) { Ui.TalentRequested?.Invoke(t); Sfx.Play("level_up", 0.35f, 0.05f); }
            else Sfx.Play("inventory_open", 0.2f, 0.3f);
        }
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        if (!Shown) return;
        var r = Rect;
        Box(sb, r, Bg, Line);
        Font.Draw(sb, "Talents", new Vector2(r.X + 6, r.Y + 5), Color.White);
        Font.Draw(sb, "T", new Vector2(r.Right - 12, r.Y + 5), Color.White * 0.4f);
        var me = Ui.Me?.Invoke() ?? default;
        int free = TalentTree.FreePoints(me);
        string pts = $"Points {free}   Spent {me.Talents.Spent}";
        Font.Draw(sb, pts, new Vector2(r.X + 6, r.Y + 17), free > 0 ? new Color(255, 220, 120) : Color.White * 0.6f);

        // The three headers; the class and specialization trees open at levels 10 and 20.
        for (int i = 0; i < 3; i++)
        {
            var kind = (TalentTreeKind)i;
            var tr = TabRect(i);
            bool open = me.Level >= TabLevel(kind), on = _tab == kind;
            sb.Draw(Art.Pixel, tr, on ? new Color(70, 84, 118) : new Color(30, 38, 58) * 0.95f);
            Outline(sb, tr, tr.Contains(Ui.Mouse) ? new Color(220, 230, 255) : Line);
            var c = open ? Color.White : Color.White * 0.45f;
            string name = TabName(kind);
            if (kind == TalentTreeKind.Drifter)
                Font.Draw(sb, name, new Vector2(tr.Center.X - Font.Measure(name) / 2, tr.Y + 6), c);
            else
            {
                Font.Draw(sb, name, new Vector2(tr.Center.X - Font.Measure(name) / 2, tr.Y + 1), c);
                string lv = $"Lv {TabLevel(kind)}";
                Font.Draw(sb, lv, new Vector2(tr.Center.X - Font.Measure(lv) / 2, tr.Y + 10), c * 0.8f);
            }
        }

        var g = GlyphRect;
        if (_tab != TalentTreeKind.Drifter)
        {
            sb.Draw(Art.Pixel, g, new Color(40, 44, 56));
            Outline(sb, g, Line);
            string what = _tab == TalentTreeKind.Class ? "Class" : "Specialization";
            string text = Wrap($"{what} talents unlock at level {TabLevel(_tab)}. They are still to come.", g.Width - 16);
            Font.Draw(sb, text, new Vector2(g.X + 8, g.Center.Y - 14), Color.White * 0.6f);
            DrawFooter(sb, r, me, null);
            return;
        }

        if (Art.TalentGlyph is { } tablet) sb.Draw(tablet, g, Color.White);
        else { sb.Draw(Art.Pixel, g, new Color(84, 88, 98)); Outline(sb, g, Line); }

        Talent? hover = TalentAt(Ui.Mouse);
        float dt = (float)Math.Clamp(Ui.Now - _lastDraw, 0, 0.1);
        _lastDraw = Ui.Now;
        bool near = r.Contains(Ui.Mouse);
        _shown = Math.Clamp(_shown + (near ? dt : -dt) / FadeTime, 0f, 1f);
        float a = _shown * _shown * (3 - 2 * _shown);   // eased
        foreach (var def in TalentTree.Drifter)
        {
            if (a <= 0.01f) break;
            var b = ButtonRect(def.Id);
            int rank = me.Talents[def.Id];
            bool can = TalentTree.Problem(me, def.Id) == null;
            bool reachable = me.Talents.Spent >= TalentTree.TierNeeds(def.Tier) && (def.Needs is not { } need || me.Talents[need] >= TalentTree.MaxRank);
            bool full = rank >= TalentTree.MaxRank;
            // A worn stone roundel: gold when full, warm when a point can go in, dark and faint while out of reach.
            var fill = full ? new Color(150, 118, 46) : rank > 0 ? new Color(84, 74, 52) : reachable ? new Color(54, 60, 74) : new Color(30, 32, 40);
            var edge = hover == def.Id ? Color.White : can ? new Color(255, 214, 110) : full ? new Color(255, 230, 150) : reachable ? new Color(150, 160, 180) : new Color(70, 74, 86);
            sb.Draw(Art.Pixel, b, fill * (0.6f * a));   // the carving shows through
            Outline(sb, b, edge * a);
            if (can && (int)(Ui.Now * 2) % 2 == 0) Outline(sb, new Rectangle(b.X - 1, b.Y - 1, b.Width + 2, b.Height + 2), new Color(255, 214, 110) * (0.5f * a));
            string n = $"{rank}/{TalentTree.MaxRank}";
            DrawSmall(sb, n, new Vector2(b.Center.X - SmallWidth(n) / 2f, b.Y + 7), (reachable || rank > 0 ? Color.White : Color.White * 0.45f) * a);
        }
        DrawFooter(sb, r, me, hover);
    }

    /// <summary>The bottom of the panel: what the talent under the mouse does and what it needs, or how points come.</summary>
    void DrawFooter(SpriteBatch sb, Rectangle r, in PlayerState me, Talent? hover)
    {
        int y = GlyphRect.Bottom + 4;
        sb.Draw(Art.Pixel, new Rectangle(r.X + 4, y, r.Width - 8, 1), Line);
        y += 4;
        if (hover is not { } t)
        {
            Font.Draw(sb, Wrap("Each level gives a point. Click a talent to learn it. Tiers open as you spend points: 5, 10, 15.", r.Width - 12), new Vector2(r.X + 6, y), Color.White * 0.55f);
            return;
        }
        var def = TalentTree.Get(t);
        int rank = me.Talents[t];
        Font.Draw(sb, def.Name, new Vector2(r.X + 6, y), new Color(255, 230, 150));
        string rk = $"{rank}/{TalentTree.MaxRank}  T{def.Tier}";
        Font.Draw(sb, rk, new Vector2(r.Right - 6 - Font.Measure(rk), y), Color.White * 0.7f);
        y += 10;
        string text = $"Per rank: {def.PerRank}." + (def.AtMax != null ? $" At 5/5: {def.AtMax}." : "");
        var wrapped = Wrap(text, r.Width - 12);
        Font.Draw(sb, wrapped, new Vector2(r.X + 6, y), Color.White * 0.85f);
        y += PixelFont.LineHeight * (wrapped.Split('\n').Length);
        string? problem = TalentTree.Problem(me, t);
        Font.Draw(sb, Wrap(problem ?? "Click to learn.", r.Width - 12), new Vector2(r.X + 6, y), problem == null ? new Color(170, 230, 160) : new Color(255, 150, 130));
    }
}
