using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>What an NPC says when you talk to them: their name, their portrait (a file in art/portraits/) and their lines in order.</summary>
public sealed record Dialogue(string Name, string Portrait, IReadOnlyList<string> Lines)
{
    /// <summary>The Herald of Serenity, first spoken to on the altar (Miller, 0.4.3).</summary>
    public static readonly Dialogue Herald = new("Herald of Serenity", "herald", new[]
    {
        "BE NOT AFRAID.",
        "WELCOME, DRIFTER. I AM THE HERALD OF SERENITY, AND YOU ARE SAFE ON MY ALTAR.",
    });
}

/// <summary>
/// The box an NPC speaks in (Miller, 0.4.3): across the bottom of the screen, the portrait on the left, the name at the
/// top beside it, the line under the name. Each line writes itself out; E or a click shows the rest of it at once,
/// then goes on to the next line, and after the last closes the box. Escape closes it at any time.
/// </summary>
public sealed class DialogueBox
{
    public const int W = 440, H = 76, Pad = 6, PortraitSize = 64;
    /// <summary>How fast a line writes itself out, in letters a second.</summary>
    public const float LettersPerSecond = 45f;

    public Dialogue? Showing { get; private set; }
    public int Line { get; private set; }
    float _shown;

    public bool Open => Showing != null;

    public void Start(Dialogue d) { Showing = d; Line = 0; _shown = 0f; }
    public void Close() => Showing = null;

    public string CurrentLine => Showing is { } d ? d.Lines[Line] : "";
    bool Done => _shown >= CurrentLine.Length;

    public void Update(float dt) { if (Showing != null) _shown = MathF.Min(_shown + dt * LettersPerSecond, CurrentLine.Length); }

    /// <summary>E or a click: the rest of the line, or the next line, or the end.</summary>
    public void Advance()
    {
        if (Showing is not { } d) return;
        if (!Done) { _shown = CurrentLine.Length; return; }
        if (Line + 1 < d.Lines.Count) { Line++; _shown = 0f; }
        else Close();
    }

    public static Rectangle Area => new((WorldRenderer.ViewW - W) / 2, 252, W, H);

    public void Draw(SpriteBatch sb, Texture2D pixel, PixelFont font, Func<string, Texture2D?> portrait, double now)
    {
        if (Showing is not { } d) return;
        var box = Area;
        // A dark panel with a thin gold rule round it.
        sb.Draw(pixel, box, new Color(12, 14, 30, 225));
        var gold = new Color(214, 178, 92);
        sb.Draw(pixel, new Rectangle(box.X, box.Y, box.Width, 1), gold);
        sb.Draw(pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), gold);
        sb.Draw(pixel, new Rectangle(box.X, box.Y, 1, box.Height), gold);
        sb.Draw(pixel, new Rectangle(box.Right - 1, box.Y, 1, box.Height), gold);

        var face = new Rectangle(box.X + Pad, box.Y + Pad, PortraitSize, PortraitSize);
        sb.Draw(pixel, face, new Color(40, 46, 86));
        if (portrait(d.Portrait) is { } pic) sb.Draw(pic, face, Color.White);
        sb.Draw(pixel, new Rectangle(face.X - 1, face.Y - 1, face.Width + 2, 1), gold * 0.7f);
        sb.Draw(pixel, new Rectangle(face.X - 1, face.Bottom, face.Width + 2, 1), gold * 0.7f);
        sb.Draw(pixel, new Rectangle(face.X - 1, face.Y, 1, face.Height), gold * 0.7f);
        sb.Draw(pixel, new Rectangle(face.Right, face.Y, 1, face.Height), gold * 0.7f);

        int tx = face.Right + 8, ty = box.Y + Pad + 1;
        font.Draw(sb, d.Name, new Vector2(tx, ty), gold);
        int perLine = (box.Right - Pad - tx) / PixelFont.Advance;
        // Wrapped as the whole line will be, so words don't jump from row to row as it writes itself out.
        int shown = (int)_shown, pos = 0, row = 0;
        foreach (var part in ChatBox.Wrap(CurrentLine, perLine))
        {
            int n = Math.Clamp(shown - pos, 0, part.Length);
            if (n > 0) font.Draw(sb, part[..n], new Vector2(tx, ty + 14 + row * (PixelFont.LineHeight + 2)), Color.White);
            pos += part.Length;
            if (pos < CurrentLine.Length && CurrentLine[pos] == ' ') pos++;   // the space the wrap dropped between rows
            row++;
        }
        if (Done)
        {
            string hint = Line + 1 < d.Lines.Count ? "E: NEXT   ESC: CLOSE" : "E: CLOSE";
            float blink = 0.55f + 0.45f * MathF.Sin((float)now * 4f);
            font.Draw(sb, hint, new Vector2(box.Right - Pad - font.Measure(hint), box.Bottom - Pad - PixelFont.GlyphH), new Color(170, 176, 210) * blink);
        }
    }
}
