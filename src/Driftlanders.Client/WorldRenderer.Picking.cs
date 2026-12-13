using System;
using System.Collections.Generic;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>What a drawn picture belongs to, for telling what the mouse is over.</summary>
public enum Seen : byte { None, GroundTop, GroundSide, Block, Boards, Wall, Door, Stairs, Tree }

/// <summary>
/// One thing that was drawn: a ground cell's top or one of its sides (Side = the neighbour it faces), a block,
/// the Oak Floor boards of a cell (Side = the piece), a wall section, door or flight of wall stairs
/// (home hex, Side = direction), or a tree.
/// </summary>
public readonly record struct SeenTag(Seen Kind, int Q, int R, int Level, int Side = 0);

/// <summary>
/// Picking by draw order (Miller, 0.2.3: "select the visible object at the front instead of stuff behind it").
/// While the world is drawn, every picture of something that can be pointed at is noted, in the order it goes
/// on screen, with what it belongs to. The thing under the mouse is then found by walking that list from the
/// last picture drawn to the first and testing the picture's own pixels: what you see on top is what you get.
/// </summary>
public sealed partial class WorldRenderer
{
    readonly record struct Drawn(Texture2D? Tex, float X, float Y, Rectangle Src, bool Flip, SeenTag Tag, bool Faint);

    readonly List<Drawn> _drawn = new();

    /// <summary>The hex whose tile is being drawn (its blocks and boards are noted); null for previews and overlays.</summary>
    (int Q, int R)? _noteCell;

    /// <summary>Notes a picture just drawn. Ones drawn see-through count as faint; invisible ones not at all.</summary>
    void Note(Texture2D tex, Vector2 at, Rectangle? src, Color color, SeenTag tag, bool flip = false)
    {
        if (color.A < 12 || tag.Kind == Seen.None) return;
        if (_paint.Recording) { _paint.Note(tex, at, src ?? new Rectangle(0, 0, tex.Width, tex.Height), flip, tag, color); return; }   // it takes its place in the order with the picture
        _drawn.Add(new Drawn(tex, at.X, at.Y, src ?? new Rectangle(0, 0, tex.Width, tex.Height), flip, tag, color.A < 200));
    }

    /// <summary>Notes a plain filled box just drawn.</summary>
    void NoteBox(Rectangle box, Color color, SeenTag tag)
    {
        if (color.A < 12 || tag.Kind == Seen.None) return;
        if (_paint.Recording) { _paint.NoteBox(box, tag, color); return; }
        _drawn.Add(new Drawn(null, box.X, box.Y, new Rectangle(0, 0, box.Width, box.Height), false, tag, color.A < 200));
    }

    /// <summary>Has a frame been drawn to pick from yet?</summary>
    public bool HasDrawn => _drawn.Count > 0;

    /// <summary>
    /// Everything drawn under a point of the view, front-most first, each thing once. Faint means it was drawn
    /// see-through (ground cut away in front of you, a wall you stand behind).
    /// </summary>
    public List<(SeenTag Tag, bool Faint)> ThingsAt(Vector2 viewPoint)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        var found = new List<(SeenTag, bool)>();
        for (int i = _drawn.Count - 1; i >= 0; i--)
        {
            var d = _drawn[i];
            int x = (int)MathF.Floor(p.X - d.X), y = (int)MathF.Floor(p.Y - d.Y);
            if (x < 0 || y < 0 || x >= d.Src.Width || y >= d.Src.Height) continue;
            if (d.Tex != null)
            {
                if (d.Flip) x = d.Src.Width - 1 - x;
                if (!SolidAt(d.Tex, d.Src.X + x, d.Src.Y + y)) continue;
            }
            bool seen = false;
            foreach (var (tag, _) in found) if (tag == d.Tag) { seen = true; break; }
            if (!seen) found.Add((d.Tag, d.Faint));
        }
        return found;
    }

    /// <summary>
    /// Is this a standing block (log, beam, pillar, post) between the viewer and the camera: nearer the camera than
    /// they are, in a stack whose picture covers them or the tiles right round them? The mouse goes through such a
    /// block to what is behind it (Miller, 0.2.4).
    /// </summary>
    public bool StandsBeforeViewer(SeenTag tag)
    {
        if (tag.Kind != Seen.Block || Viewer is not { } v || !_world.Edits.BlockAt(tag.Q, tag.R, tag.Level).IsSolid()) return false;
        if (Iso.HalfRowOf(tag.Q, tag.R) <= Iso.Depth(v.X, v.Y)) return false;   // behind you or beside you: it covers nothing of yours
        int lo = tag.Level, hi = tag.Level;
        while (_world.Edits.BlockAt(tag.Q, tag.R, lo - 1).IsSolid()) lo--;
        while (_world.Edits.BlockAt(tag.Q, tag.R, hi + 1).IsSolid()) hi++;
        var c = Iso.HexCenter(tag.Q, tag.R);
        var me = Iso.ToScreen(v.X, v.Y) - new Vector2(0, v.Z * Art.LevelPx);
        // The stack's picture against you and the ground about you: a hex each side, from over your head to under your feet.
        float left = c.X - Art.LogW / 2f, right = c.X + Art.LogW / 2f, top = c.Y - (hi + 1) * Art.LevelPx - Art.LogH / 2f, bottom = c.Y - lo * Art.LevelPx + Art.LogH / 2f;
        return right > me.X - Iso.HexW && left < me.X + Iso.HexW && bottom > me.Y - 3 * Art.LevelPx && top < me.Y + Iso.HexH;
    }

    /// <summary>The door a tag names, if it still stands.</summary>
    public Door? DoorOf(SeenTag tag)
    {
        if (tag.Kind != Seen.Door) return null;
        foreach (var d in _world.Edits.Doors)
            if (d.Q == tag.Q && d.R == tag.R && d.Dir == tag.Side && d.Level == tag.Level) return d;
        return null;
    }

    /// <summary>The flight of Oak Wall Stairs a tag names, if it is still there.</summary>
    public WallStair? StairsOf(SeenTag tag) => tag.Kind == Seen.Stairs ? _world.Edits.WallStairAt(tag.Q, tag.R, tag.Side, tag.Level) : null;
}
