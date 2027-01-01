using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Quests;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>What the quest panels share: each category's colour, and a tick drawn from pixels (the font has none).</summary>
static class QuestLook
{
    public static Color ColorOf(QuestCategory c) => c switch
    {
        QuestCategory.Tutorial => new Color(150, 240, 110), QuestCategory.MainStory => new Color(250, 214, 84), _ => new Color(216, 224, 234),
    };

    /// <summary>The three lists in the order Miller named them: Tutorial, Main Story, Side Quests.</summary>
    public static readonly QuestCategory[] Order = { QuestCategory.Tutorial, QuestCategory.MainStory, QuestCategory.Side };

    public static void Tick(SpriteBatch sb, Texture2D pixel, int x, int y, Color c)
    {
        sb.Draw(pixel, new Rectangle(x, y + 3, 1, 2), c);
        sb.Draw(pixel, new Rectangle(x + 1, y + 4, 1, 2), c);
        sb.Draw(pixel, new Rectangle(x + 2, y + 3, 1, 2), c);
        sb.Draw(pixel, new Rectangle(x + 3, y + 2, 1, 2), c);
        sb.Draw(pixel, new Rectangle(x + 4, y + 1, 1, 2), c);
        sb.Draw(pixel, new Rectangle(x + 5, y, 1, 2), c);
    }

    /// <summary>An objective as the tracker and the quest screen word it: its label, and how far along when it counts something.</summary>
    public static string Line(Inventory inv, ObjectiveDef step, in QuestProgress p) =>
        step.Kind != ObjectiveKind.Talk && step.Count > 1 ? $"{step.Label}  {QuestRules.CountOf(inv, step, p)}/{step.Count}" : step.Label;
}

/// <summary>
/// The objective tracker (Miller, 0.5.2): down the right side of the screen, each tracked quest with its star, its
/// name and the objective it is on. It also says, across the top of the screen for a few seconds, when a quest is
/// new, an objective is done or a quest is complete. It is hidden while the inventory or the quest screen is open.
/// </summary>
public sealed class QuestTrackerPanel : UiPanel
{
    public const int W = 156, Top = 40, TextChars = (W - 22) / PixelFont.Advance;
    const double BannerSeconds = 3.5;

    readonly QuestLog _seen = new();
    bool _seenAny;
    readonly Queue<(string Head, string Name, QuestCategory Category)> _banners = new();
    double _bannerSince = -1;

    public QuestTrackerPanel(UiState ui) : base(ui) { }

    public override Rectangle Rect => new(WorldRenderer.ViewW - W - 4, Top, W, 200);
    public override bool Shown => !Ui.Open && !Ui.QuestsOpen;
    public override bool Contains(Point m) => false;   // nothing on it to click: the world under it still is

    /// <summary>What changed in the log since it was last looked at becomes a banner each (not the first look: that is a save coming back).</summary>
    void Watch(Inventory inv)
    {
        if (_seen.SameAs(inv.Quests)) return;
        bool fresh = !_seenAny && inv.Quests.Entries.Count > 1;
        if (!fresh)
            foreach (var now in inv.Quests.Entries)
            {
                if (QuestCatalog.Find(now.Quest) is not { } q) continue;
                var was = _seen.Find(now.Quest);
                if (was == null) { _banners.Enqueue(("NEW QUEST", q.Name, q.Category)); if (_banners.Count == 1) Sfx.Play("pickup", 0.5f, 0.02f); }
                else if (now.Complete && !was.Value.Complete) { _banners.Enqueue(("QUEST COMPLETE", q.Name, q.Category)); Sfx.Play("level_up", 0.4f, 0.02f); }
                else if (now.Step > was.Value.Step && was.Value.Step < q.Steps.Count) { _banners.Enqueue(("OBJECTIVE COMPLETE", q.Steps[was.Value.Step].Label, q.Category)); Sfx.Play("craft", 0.4f, 0.02f); }
            }
        _seen.CopyFrom(inv.Quests);
        _seenAny = true;
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        Watch(inv);
        DrawBanner(sb);
        if (!Shown) return;
        int x = Rect.X, y = Top;
        foreach (var p in inv.Quests.Active)
        {
            if (!p.Tracked || QuestCatalog.Find(p.Quest) is not { } q || p.Step >= q.Steps.Count) continue;
            var name = ChatBox.Wrap(q.Name, TextChars).ToList();
            // (A quest of one objective named for it, as "Speak with the Herald of Serenity" is, says it once.)
            string doing = QuestLook.Line(inv, q.Steps[p.Step], p);
            var goal = string.Equals(doing, q.Name, StringComparison.OrdinalIgnoreCase) ? new List<string>() : ChatBox.Wrap(doing, TextChars - 2).ToList();
            int h = 4 + (name.Count + goal.Count) * PixelFont.LineHeight + 3;
            if (y + h > 300) break;
            sb.Draw(Art.Pixel, new Rectangle(x, y, W, h), new Color(8, 10, 20) * 0.55f);
            sb.Draw(Art.Pixel, new Rectangle(x, y, 1, h), QuestLook.ColorOf(q.Category) * 0.8f);
            var (star, src) = Art.QuestStar(q.Category, Ui.Now);
            sb.Draw(star, new Vector2(x + 2, y + 1), src, Color.White);
            int ty = y + 4;
            foreach (var line in name) { Font.Draw(sb, line, new Vector2(x + 22, ty), QuestLook.ColorOf(q.Category)); ty += PixelFont.LineHeight; }
            for (int i = 0; i < goal.Count; i++)
            {
                Font.Draw(sb, (i == 0 ? "- " : "  ") + goal[i], new Vector2(x + 22, ty), Color.White * 0.9f);
                ty += PixelFont.LineHeight;
            }
            y += h + 3;
        }
    }

    void DrawBanner(SpriteBatch sb)
    {
        if (_banners.Count == 0) { _bannerSince = -1; return; }
        if (_bannerSince < 0) _bannerSince = Ui.Now;
        double t = Ui.Now - _bannerSince;
        if (t >= BannerSeconds) { _banners.Dequeue(); _bannerSince = -1; return; }
        var (head, name, category) = _banners.Peek();
        float a = (float)Math.Min(1.0, Math.Min(t / 0.25, (BannerSeconds - t) / 0.6));
        int w = Math.Max(Font.Measure(head) * 2, Font.Measure(name)) + 56;
        var box = new Rectangle((WorldRenderer.ViewW - w) / 2, 46, w, 34);
        var colour = QuestLook.ColorOf(category);
        sb.Draw(Art.Pixel, box, new Color(8, 10, 24) * (0.78f * a));
        sb.Draw(Art.Pixel, new Rectangle(box.X, box.Y, box.Width, 1), colour * (0.9f * a));
        sb.Draw(Art.Pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), colour * (0.9f * a));
        var (star, src) = Art.QuestStar(category, Ui.Now);
        sb.Draw(star, new Vector2(box.X + 5, box.Y + 8), src, Color.White * a);
        sb.Draw(star, new Vector2(box.Right - 5 - src.Width, box.Y + 8), src, Color.White * a);
        Font.Draw(sb, head, new Vector2((WorldRenderer.ViewW - Font.Measure(head) * 2) / 2, box.Y + 5), colour * a, 2);
        Font.Draw(sb, name, new Vector2((WorldRenderer.ViewW - Font.Measure(name)) / 2, box.Y + 23), Color.White * a);
    }
}

/// <summary>
/// The quest screen (Miller, 0.5.2), on L: every quest the player has, under Tutorial, Main Story and Side Quests, the
/// ones being done first and the complete ones after them. Click one to read it on the right: what it is about, its
/// objectives so far, its rewards, and whether it shows on the objective tracker.
/// </summary>
public sealed class QuestPanel : UiPanel
{
    public const int W = 452, H = 262, ListW = 176, RowH = 11;
    static int X => (WorldRenderer.ViewW - W) / 2;
    const int Y = 34;

    string _selected = "";
    int _scroll;

    public QuestPanel(UiState ui) : base(ui) { }

    public override Rectangle Rect => new(X, Y, W, H);
    public override bool Shown => Ui.QuestsOpen;

    /// <summary>A row of the list on the left: a category's heading, a quest, or the note that a category is empty.</summary>
    readonly record struct Row(QuestCategory Category, QuestDef? Quest, QuestProgress Progress);

    static List<Row> Rows(Inventory inv)
    {
        var rows = new List<Row>();
        foreach (var category in QuestLook.Order)
        {
            rows.Add(new Row(category, null, default));
            var mine = inv.Quests.Entries.Select(p => (P: p, Q: QuestCatalog.Find(p.Quest))).Where(e => e.Q != null && e.Q.Category == category)
                .OrderBy(e => e.P.Complete).ThenBy(e => e.Q!.Order).ThenBy(e => e.Q!.Name, StringComparer.OrdinalIgnoreCase);
            foreach (var (p, q) in mine) rows.Add(new Row(category, q, p));
        }
        return rows;
    }

    const int ListTop = Y + 20, ListBottom = Y + H - 16;
    static int Fit => (ListBottom - ListTop) / RowH;
    Rectangle RowRect(int shown) => new(X + 5, ListTop + shown * RowH, ListW - 6, RowH);
    Rectangle TrackRect => new(X + W - 118, Y + H - 30, 110, 13);

    /// <summary>The quest read on the right: the one clicked, or failing that the first one being done.</summary>
    Row? Selected(Inventory inv, List<Row> rows)
    {
        foreach (var r in rows) if (r.Quest != null && r.Quest.Id == _selected) return r;
        var first = rows.Where(r => r.Quest != null).OrderBy(r => r.Progress.Complete).Cast<Row?>().FirstOrDefault();
        _selected = first?.Quest?.Id ?? "";
        return first;
    }

    public void Click(Inventory inv, Point m)
    {
        var rows = Rows(inv);
        for (int i = 0; i < Fit && i + _scroll < rows.Count; i++)
            if (RowRect(i).Contains(m) && rows[i + _scroll].Quest is { } q) { _selected = q.Id; Sfx.Play("ui_click", 0.4f, 0.05f); return; }
        if (TrackRect.Contains(m) && Selected(inv, rows) is { Quest: { } sel, Progress.Complete: false } row)
        {
            Ui.TrackRequested?.Invoke(sel.Id, !row.Progress.Tracked);
            Sfx.Play("ui_click", 0.4f, 0.05f);
        }
    }

    public bool Wheel(Inventory inv, Point m, int dir)
    {
        if (!Contains(m)) return false;
        _scroll = Math.Clamp(_scroll + dir, 0, Math.Max(0, Rows(inv).Count - Fit));
        return true;
    }

    public override void Draw(SpriteBatch sb, Inventory inv)
    {
        if (!Shown) return;
        var r = Rect;
        Box(sb, r, new Color(16, 20, 32) * 0.94f, Line);
        Font.Draw(sb, "Quests", new Vector2(r.X + 6, r.Y + 6), Color.White);
        Font.Draw(sb, "L close", new Vector2(r.Right - 6 - Font.Measure("L close"), r.Y + 6), Color.White * 0.5f);
        sb.Draw(Art.Pixel, new Rectangle(r.X + 4, r.Y + 17, r.Width - 8, 1), Line);
        sb.Draw(Art.Pixel, new Rectangle(r.X + ListW, r.Y + 17, 1, r.Height - 21), Line);

        var rows = Rows(inv);
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, rows.Count - Fit));
        var selected = Selected(inv, rows);
        for (int i = 0; i < Fit && i + _scroll < rows.Count; i++)
        {
            var row = rows[i + _scroll];
            var box = RowRect(i);
            var colour = QuestLook.ColorOf(row.Category);
            if (row.Quest == null)
            {
                // A category's heading, with its star; under it "None yet" when the player has none of it.
                var (star, src) = Art.QuestStar(row.Category, 0);
                sb.Draw(star, new Rectangle(box.X, box.Y - 1, 11, 11), src, Color.White);
                Font.Draw(sb, QuestText.CategoryName(row.Category), new Vector2(box.X + 14, box.Y + 2), colour);
                bool none = i + _scroll + 1 >= rows.Count || rows[i + _scroll + 1].Quest == null;
                if (none) Font.Draw(sb, "none yet", new Vector2(box.Right - Font.Measure("none yet") - 2, box.Y + 2), Color.White * 0.3f);
                continue;
            }
            bool on = row.Quest.Id == selected?.Quest?.Id, hot = box.Contains(Ui.Mouse);
            if (on) sb.Draw(Art.Pixel, box, new Color(60, 78, 120) * 0.9f);
            else if (hot) sb.Draw(Art.Pixel, box, new Color(40, 52, 78) * 0.8f);
            string name = row.Quest.Name;
            int room = (box.Width - 18) / PixelFont.Advance;
            if (name.Length > room) name = name[..(room - 2)] + "..";
            if (row.Progress.Complete) QuestLook.Tick(sb, Art.Pixel, box.X + 5, box.Y + 2, colour * 0.6f);
            else if (row.Progress.Tracked) sb.Draw(Art.Pixel, new Rectangle(box.X + 6, box.Y + 4, 3, 3), colour);
            Font.Draw(sb, name, new Vector2(box.X + 14, box.Y + 2), Color.White * (row.Progress.Complete ? 0.45f : 0.92f));
        }
        if (rows.Count > Fit) Font.Draw(sb, "Wheel: more", new Vector2(r.X + 6, r.Bottom - 12), Color.White * 0.4f);

        int x = r.X + ListW + 8, y = r.Y + 24, chars = (r.Right - 8 - x) / PixelFont.Advance;
        if (selected is not { Quest: { } quest } sel)
        {
            Font.Draw(sb, "No quests yet.", new Vector2(x, y), Color.White * 0.5f);
            return;
        }
        var p = sel.Progress;
        var tint = QuestLook.ColorOf(quest.Category);
        foreach (var line in ChatBox.Wrap(quest.Name, chars)) { Font.Draw(sb, line, new Vector2(x, y), tint); y += PixelFont.LineHeight; }
        Font.Draw(sb, QuestText.CategoryName(quest.Category) + (p.Complete ? ", complete" : ""), new Vector2(x, y + 1), Color.White * 0.5f);
        y += PixelFont.LineHeight + 6;
        if (quest.Summary.Length > 0)
        {
            foreach (var line in ChatBox.Wrap(quest.Summary, chars)) { Font.Draw(sb, line, new Vector2(x, y), Color.White * 0.8f); y += PixelFont.LineHeight; }
            y += 6;
        }
        Font.Draw(sb, "Objectives", new Vector2(x, y), Color.White * 0.55f);
        y += PixelFont.LineHeight + 2;
        // The ones done, and the one being done; what comes after stays unsaid until it is reached.
        for (int i = 0; i < quest.Steps.Count && i <= p.Step; i++)
        {
            bool done = p.Complete || i < p.Step;
            if (done) QuestLook.Tick(sb, Art.Pixel, x + 1, y, new Color(150, 230, 140));
            else Outline(sb, new Rectangle(x + 1, y, 6, 6), Color.White * 0.7f);
            string text = done ? quest.Steps[i].Label : QuestLook.Line(inv, quest.Steps[i], p);
            foreach (var line in ChatBox.Wrap(text, chars - 2)) { Font.Draw(sb, line, new Vector2(x + 12, y), Color.White * (done ? 0.5f : 0.95f)); y += PixelFont.LineHeight; }
            y += 2;
        }
        if (quest.RewardXp > 0 || quest.RewardItems.Count > 0)
        {
            y += 4;
            Font.Draw(sb, "Rewards", new Vector2(x, y), Color.White * 0.55f);
            y += PixelFont.LineHeight + 2;
            if (quest.RewardXp > 0) { Font.Draw(sb, $"{quest.RewardXp} experience", new Vector2(x + 2, y), new Color(170, 230, 160)); y += PixelFont.LineHeight + 2; }
            foreach (var reward in quest.RewardItems)
            {
                if (reward.ItemId is not { } item) continue;
                if (Art.Icons.TryGetValue(item, out var icon)) sb.Draw(icon, new Vector2(x, y - 4), Color.White);
                Font.Draw(sb, $"{reward.Count} {ItemCatalog.Get(item).Name}", new Vector2(x + 20, y), Color.White * 0.9f);
                y += 17;
            }
        }
        if (!p.Complete)
        {
            // Whether it shows on the objective tracker: a box to click.
            var t = TrackRect;
            bool hot = t.Contains(Ui.Mouse);
            Box(sb, t, hot ? new Color(70, 90, 130) : new Color(40, 52, 78) * 0.9f, hot ? new Color(200, 215, 255) : Line);
            Outline(sb, new Rectangle(t.X + 4, t.Y + 3, 7, 7), Color.White * 0.8f);
            if (p.Tracked) QuestLook.Tick(sb, Art.Pixel, t.X + 5, t.Y + 3, tint);
            Font.Draw(sb, "Track on screen", new Vector2(t.X + 15, t.Y + 3), Color.White * 0.9f);
        }
    }
}
