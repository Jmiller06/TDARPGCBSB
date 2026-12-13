using System;
using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>One line of the chat as it is shown: who said it ("" for a note from the game), what, and when.</summary>
public readonly record struct ChatLine(string Who, string Text, double At);

/// <summary>
/// The chat box in the lower left corner (Miller, 0.2.3). Enter opens the line you type on, Enter again sends it,
/// Escape puts it away. The box fades out when nothing has happened in it for half a minute, and comes back
/// while you type, while the mouse is over it, and when a line arrives.
/// </summary>
public sealed class ChatBox
{
    public const float FadeAfter = 30f, FadeSeconds = 1f;
    const int X = 4, W = 192, Pad = 4, LineH = PixelFont.LineHeight, ShownLines = 8, InputH = 13;
    const int Bottom = WorldRenderer.ViewH - 4;
    static readonly int PerLine = (W - Pad * 2) / PixelFont.Advance;

    /// <summary>The whole box: the lines and the typing line under them.</summary>
    public static Rectangle Area => new(X, Bottom - InputH - 2 - ShownLines * LineH - Pad * 2, W, InputH + 2 + ShownLines * LineH + Pad * 2);
    static Rectangle InputRect => new(X, Bottom - InputH, W, InputH);

    public bool Open { get; private set; }
    public string Text { get; private set; } = "";
    double _active = double.NegativeInfinity;
    int _seen;

    public void Show(double now) { Open = true; _active = now; }
    public void Close() { Open = false; Text = ""; }

    /// <summary>A typed or pasted character goes on the end of the line.</summary>
    public void Type(char c, double now)
    {
        if (!Open) return;
        _active = now;
        if (c == '\b') { if (Text.Length > 0) Text = Text[..^1]; return; }
        if (c is '\n' or '\t') c = ' ';
        if (!char.IsControl(c) && Text.Length < Chat.MaxLength) Text += c;
    }

    public void Paste(string text, double now)
    {
        foreach (char c in text) if (c != '\r') Type(c, now);
    }

    /// <summary>Takes the line that was typed (cleaned up; "" when there is nothing to send) and puts the typing line away.</summary>
    public string Submit(double now)
    {
        string line = Chat.Clean(Text);
        Close();
        _active = now;
        return line;
    }

    /// <summary>How solid the box is drawn right now, 0 to 1.</summary>
    public float Alpha(double now, IReadOnlyList<ChatLine> lines, Point mouse)
    {
        if (lines.Count != _seen) { _seen = lines.Count; _active = now; }   // a line arrived
        if (Open || Area.Contains(mouse)) _active = now;
        double idle = now - _active;
        return idle <= FadeAfter ? 1f : Math.Clamp(1f - (float)(idle - FadeAfter) / FadeSeconds, 0f, 1f);
    }

    /// <summary>Breaks a line into rows that fit the box, at spaces where it can.</summary>
    public static List<string> Wrap(string text, int perLine)
    {
        var rows = new List<string>();
        while (text.Length > perLine)
        {
            int cut = text.LastIndexOf(' ', perLine);
            if (cut <= 0) cut = perLine;
            rows.Add(text[..cut]);
            text = text[cut..].TrimStart();
        }
        rows.Add(text);
        return rows;
    }

    public void Draw(SpriteBatch sb, Texture2D pixel, PixelFont font, IReadOnlyList<ChatLine> lines, double now, Point mouse)
    {
        float alpha = Alpha(now, lines, mouse);
        if (alpha <= 0f) return;
        var area = Area;
        sb.Draw(pixel, area, Color.Black * (0.45f * alpha));

        // The newest lines, from the bottom up, as many rows as fit.
        int row = ShownLines;
        for (int i = lines.Count - 1; i >= 0 && row > 0; i--)
        {
            var line = lines[i];
            string head = line.Who.Length > 0 ? line.Who + ": " : "";
            var rows = Wrap(head + line.Text, PerLine);
            for (int k = rows.Count - 1; k >= 0 && row > 0; k--)
            {
                row--;
                var at = new Vector2(area.X + Pad, area.Y + Pad + row * LineH);
                if (line.Who.Length == 0) font.Draw(sb, rows[k], at, new Color(170, 220, 170) * alpha);
                else
                {
                    font.Draw(sb, rows[k], at, Color.White * alpha);
                    if (k == 0) font.Draw(sb, line.Who + ":", at, new Color(255, 226, 140) * alpha);   // the name, over its own letters
                }
            }
        }

        // The line you type on: its end is what shows when it is longer than the box.
        var input = InputRect;
        sb.Draw(pixel, input, (Open ? new Color(20, 28, 48) : Color.Black) * ((Open ? 0.9f : 0.35f) * alpha));
        if (Open)
        {
            string caret = now % 1.0 < 0.5 ? "_" : " ";
            string shown = Text.Length > PerLine - 1 ? Text[^(PerLine - 1)..] : Text;
            font.Draw(sb, shown + caret, new Vector2(input.X + Pad, input.Y + 3), Color.White);
        }
        else font.Draw(sb, "Enter: chat", new Vector2(input.X + Pad, input.Y + 3), Color.White * (0.45f * alpha));
    }
}
