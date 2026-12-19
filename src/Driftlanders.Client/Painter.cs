using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The one rule for what is drawn over what (Miller, 0.2.4: one depth rule for everything, in place of the special
/// cases that had grown up round walls, decks, doors and torches).
///
/// The camera looks at the world from the south and from above. So of two things that overlap on screen, the one in
/// front is the one that is higher, or at the same height further south. Everything drawn is therefore given a place
/// by three numbers, and drawn in that order:
///
///   1. its level: all of level 0 everywhere, then all of level 1, and so on up;
///   2. within a level, what lies on the floor of that level (platforms, floor boards) before what stands in it;
///   3. within that, north to south, by where it stands on the ground (in half rows, <see cref="Iso.Depth"/>).
///
/// A cell of ground, a block or a wall section is one level tall and has one place. Anything taller (a player, a
/// tree, a door, a torch's flame) is cut into bands, one for each level it stands through, and each band takes its
/// own place: so a cliff behind you never covers your head, and a ledge in front of you covers your legs and not
/// your shoulders. Nothing is placed by what kind of thing it is.
/// </summary>
public static class DrawOrder
{
    public const int OnFloor = 0, Standing = 1;

    /// <summary>The place of a picture: by level, then floor before standing, then north to south, then the order it was asked for.</summary>
    public static long Key(int level, int phase, float y, int seq)
    {
        long yq = Math.Clamp((long)((y + 60000.0) * 1024.0), 0, (1L << 27) - 1);
        return ((long)Math.Clamp(level + 1024, 0, 2047) << 52) | ((long)phase << 51) | (yq << 24) | (uint)(seq & 0xFFFFFF);
    }
}

/// <summary>
/// Takes the world's pictures in any order and puts them on screen in <see cref="DrawOrder"/>. Before drawing a
/// thing, say where it is (<see cref="Cell"/>, <see cref="Floor"/> or <see cref="Stand"/>); then draw it as with a
/// SpriteBatch. With <see cref="Direct"/> it passes everything straight through instead (overlays, the light pass).
/// </summary>
public sealed class Painter
{
    public struct Item
    {
        public long Key;
        public Texture2D? Tex;
        public Vector2 Pos, Origin, Scale;
        public Rectangle Src, Dest;
        public Color Color;
        public float Rot;
        public SpriteEffects Fx;
        /// <summary>0 a picture, 1 a filled box (Dest), 2 a note of a picture for the picker, 3 a note of a box.</summary>
        public byte Kind;
        public bool Flip;
        public SeenTag Tag;
    }

    readonly List<Item> _items = new();
    long[] _keys = new long[1024];
    int[] _order = new int[1024];
    SpriteBatch? _sb;
    int _level, _phase, _minLevel, _maxLevel;
    float _y, _baseY;
    bool _banded;

    /// <summary>Collecting pictures to sort, not drawing them yet.</summary>
    public bool Recording => _sb == null;
    public int Count => _items.Count;

    public void Begin() { _items.Clear(); _sb = null; _banded = false; _level = 0; _phase = DrawOrder.Standing; _y = 0; }

    /// <summary>From here on, pictures go straight to this batch in the order they come.</summary>
    public Painter Direct(SpriteBatch sb) { _sb = sb; return this; }

    /// <summary>What follows is in the cell at this level, at this place north to south (half rows).</summary>
    public void Cell(int level, float y) { _banded = false; _level = level; _phase = DrawOrder.Standing; _y = y; }

    /// <summary>What follows lies on the floor of the cells at this level.</summary>
    public void Floor(int level, float y) { _banded = false; _level = level; _phase = DrawOrder.OnFloor; _y = y; }

    /// <summary>
    /// What follows stands upright at this place north to south, with its feet at <paramref name="feetZ"/> levels:
    /// it is cut into a band for each level it passes through. <paramref name="groundY"/> is the screen y of the
    /// ground plane (height 0) where it stands. <paramref name="levels"/> is how many levels tall it is, when its
    /// picture reaches a little over that (a door's top edge).
    /// </summary>
    public void Stand(float y, float groundY, float feetZ, int levels = 4096)
    {
        _banded = true; _phase = DrawOrder.Standing; _y = y; _baseY = groundY;
        _minLevel = (int)MathF.Floor(feetZ + 0.001f);
        _level = _minLevel; _maxLevel = _minLevel + levels - 1;
    }

    int LevelAt(float screenY) => Math.Clamp((int)MathF.Floor((_baseY - screenY) / Art.LevelPx), _minLevel, _maxLevel);

    /// <summary>Nothing above this level is drawn or noted for the picker (the Creator Canvas's layer selector, 0.4.2).</summary>
    public int MaxLevel = int.MaxValue;

    void Push(in Item item, int level)
    {
        if (level > MaxLevel) return;
        var it = item;
        it.Key = DrawOrder.Key(level, _phase, _y, _items.Count);
        _items.Add(it);
    }

    /// <summary>Cuts rows 0..height of a picture whose row i is at screen y0 + (i + 0.5) * step into runs of one level each.</summary>
    void Bands(int height, float y0, float step, Action<int, int, int> run)
    {
        if (!_banded || step <= 0.01f) { run(0, height, _banded ? LevelAt(y0) : _level); return; }
        int a = 0, la = LevelAt(y0 + 0.5f * step);
        for (int i = 1; i < height; i++)
        {
            int l = LevelAt(y0 + (i + 0.5f) * step);
            if (l == la) continue;
            run(a, i, la);
            a = i; la = l;
        }
        run(a, height, la);
    }

    public void Draw(Texture2D tex, Vector2 pos, Color color) => Draw(tex, pos, null, color, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, 0f);
    public void Draw(Texture2D tex, Vector2 pos, Rectangle? src, Color color) => Draw(tex, pos, src, color, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, 0f);
    public void Draw(Texture2D tex, Vector2 pos, Rectangle? src, Color color, float rot, Vector2 origin, float scale, SpriteEffects fx, float layer) =>
        Draw(tex, pos, src, color, rot, origin, new Vector2(scale), fx, layer);

    public void Draw(Texture2D tex, Vector2 pos, Rectangle? src, Color color, float rot, Vector2 origin, Vector2 scale, SpriteEffects fx, float layer)
    {
        if (_sb != null) { _sb.Draw(tex, pos, src, color, rot, origin, scale, fx, 0f); return; }
        if (color.A == 0 && color.R == 0 && color.G == 0 && color.B == 0) return;
        var s = src ?? new Rectangle(0, 0, tex.Width, tex.Height);
        var item = new Item { Tex = tex, Pos = pos, Origin = origin, Scale = scale, Src = s, Color = color, Rot = rot, Fx = fx };
        // Turned far over (a swung tool, a body going down), a picture is not cut: it takes the level its grip or feet are at.
        if (!_banded || MathF.Abs(rot) > 0.6f) { Push(item, _banded ? LevelAt(pos.Y - 0.5f) : _level); return; }
        float step = scale.Y * MathF.Cos(rot);
        Bands(s.Height, pos.Y - origin.Y * step, step, (a, b, level) =>
        {
            var part = item;
            part.Src = new Rectangle(s.X, s.Y + a, s.Width, b - a);
            part.Origin = new Vector2(origin.X, origin.Y - a);
            Push(part, level);
        });
    }

    /// <summary>A filled box.</summary>
    public void Draw(Texture2D pixel, Rectangle dest, Color color)
    {
        if (_sb != null) { _sb.Draw(pixel, dest, color); return; }
        var item = new Item { Tex = pixel, Color = color, Kind = 1 };
        if (!_banded) { item.Dest = dest; Push(item, _level); return; }
        Bands(dest.Height, dest.Y, 1f, (a, b, level) =>
        {
            var part = item;
            part.Dest = new Rectangle(dest.X, dest.Y + a, dest.Width, b - a);
            Push(part, level);
        });
    }

    /// <summary>Notes a picture for the picker, at the place in the order it has on screen. (Only while recording.)</summary>
    public void Note(Texture2D tex, Vector2 at, Rectangle src, bool flip, SeenTag tag, Color color)
    {
        var item = new Item { Tex = tex, Color = color, Kind = 2, Flip = flip, Tag = tag };
        if (!_banded) { item.Pos = at; item.Src = src; Push(item, _level); return; }
        Bands(src.Height, at.Y, 1f, (a, b, level) =>
        {
            var part = item;
            part.Pos = new Vector2(at.X, at.Y + a);
            part.Src = new Rectangle(src.X, src.Y + a, src.Width, b - a);
            Push(part, level);
        });
    }

    public void NoteBox(Rectangle box, SeenTag tag, Color color)
    {
        var item = new Item { Color = color, Kind = 3, Tag = tag };
        if (!_banded) { item.Dest = box; Push(item, _level); return; }
        Bands(box.Height, box.Y, 1f, (a, b, level) =>
        {
            var part = item;
            part.Dest = new Rectangle(box.X, box.Y + a, box.Width, b - a);
            Push(part, level);
        });
    }

    /// <summary>Draws everything collected, in order, into the batch; notes go to <paramref name="note"/> as they are reached.</summary>
    public void Flush(SpriteBatch sb, Action<Item> note)
    {
        int n = _items.Count;
        if (_keys.Length < n) { _keys = new long[n * 2]; _order = new int[n * 2]; }
        for (int i = 0; i < n; i++) { _keys[i] = _items[i].Key; _order[i] = i; }
        Array.Sort(_keys, _order, 0, n);
        for (int k = 0; k < n; k++)
        {
            var it = _items[_order[k]];
            if (it.Kind == 0) sb.Draw(it.Tex!, it.Pos, it.Src, it.Color, it.Rot, it.Origin, it.Scale, it.Fx, 0f);
            else if (it.Kind == 1) sb.Draw(it.Tex!, it.Dest, it.Color);
            else note(it);
        }
        _sorted = n;
        if (!KeepForMask) _items.Clear();
    }

    /// <summary>Flush leaves what it drew for <see cref="FlushMask"/> to go over again (0.4.3).</summary>
    public bool KeepForMask;
    int _sorted;

    /// <summary>Does anything last flushed have a glow mask?</summary>
    public bool AnyGlow(Func<Texture2D, Texture2D?> glow)
    {
        for (int k = 0; k < _sorted && k < _items.Count; k++)
            if (_items[_order[k]] is { Kind: 0, Tex: { } t } && glow(t) != null) return true;
        return false;
    }

    /// <summary>
    /// What was last flushed, again in the same order, as a mask (0.4.3, for Cosmium looking fully lit): a picture with a
    /// glow mask is drawn as that mask in white, anything else in black, so what stands in front of a glowing thing hides it.
    /// Then the list is cleared.
    /// </summary>
    public void FlushMask(SpriteBatch sb, Func<Texture2D, Texture2D?> glow)
    {
        for (int k = 0; k < _sorted && k < _items.Count; k++)
        {
            var it = _items[_order[k]];
            if (it.Kind != 0 || it.Tex == null) continue;
            float a = it.Color.A / 255f;
            if (glow(it.Tex) is { } mask) sb.Draw(mask, it.Pos, it.Src, Color.White * a, it.Rot, it.Origin, it.Scale, it.Fx, 0f);
            else sb.Draw(it.Tex, it.Pos, it.Src, Color.Black * a, it.Rot, it.Origin, it.Scale, it.Fx, 0f);
        }
        _items.Clear();
        _sorted = 0;
    }
}
