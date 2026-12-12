using System;
using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// The door's leaf on screen: its foot line from the hinge to the free edge (screen pixels, at
/// its foot level), and how much light its face catches. A wall piece that carries one draws a
/// quarter of this leaf in place of a wall quarter.
/// </summary>
public readonly record struct DoorLeaf(Vector2 Hinge, Vector2 Free, bool Glow = false, bool Gate = false, int Parts = 4);

/// <summary>Oak Doors (0.2.3): drawn a quarter at a time, like walls, so players sort in front of or behind each part.</summary>
public sealed partial class WorldRenderer
{
    /// <summary>The door to show as selected (E or a click works it), and in what colour.</summary>
    public (Door Door, Color Color)? DoorTarget;

    /// <summary>A door being placed: the section from (q, r) toward dir (0 to 5) at level, in this colour.</summary>
    public (int Q, int R, int Level, int Dir, Color Color)? GhostDoor;
    public DoorKind GhostDoorKind;

    /// <summary>How far each door has swung, as drawn: it eases toward where it really is.</summary>
    readonly Dictionary<(int, int, int, int), float> _doorSwing = new();
    long _doorClock = Environment.TickCount64;

    /// <summary>How far a door looks to have swung this frame (-1 to 1).</summary>
    float ShownSwing(Door d)
    {
        var key = (d.Q, d.R, d.Dir, d.Level);
        if (!_doorSwing.TryGetValue(key, out float shown)) shown = d.Swing;
        _doorSwing[key] = shown;
        return shown;
    }

    /// <summary>Moves every door's drawn swing on toward its real one; about a sixth of a second for a quarter turn.</summary>
    void StepDoors()
    {
        long now = Environment.TickCount64;
        float step = Math.Clamp((now - _doorClock) / 1000f, 0f, 0.1f) * 6f;
        _doorClock = now;
        if (_doorSwing.Count > 0 && _doorSwing.Count > _world.Edits.Doors.Count * 2 + 16) _doorSwing.Clear();
        foreach (var d in _world.Edits.Doors)
        {
            var key = (d.Q, d.R, d.Dir, d.Level);
            if (!_doorSwing.TryGetValue(key, out float shown)) { _doorSwing[key] = d.Swing; continue; }
            float target = d.Swing;
            // Swinging through to the other side goes by way of shut.
            if (MathF.Sign(shown) != 0 && MathF.Sign(target) != 0 && MathF.Sign(shown) != MathF.Sign(target)) target = 0;
            _doorSwing[key] = shown < target ? MathF.Min(target, shown + step) : MathF.Max(target, shown - step);
        }
    }

    /// <summary>The door's leaves on screen (one, or a gate's two halves), at its foot, swung as given.</summary>
    static IEnumerable<DoorLeaf> LeavesOnScreen(Door d, float swing)
    {
        var lift = new Vector2(0, d.Level * Art.LevelPx);
        foreach (var (hx, hy, fx, fy) in d.Leaves(swing))
            yield return new DoorLeaf(Iso.ToScreen(hx, hy) - lift, Iso.ToScreen(fx, fy) - lift, Gate: d.IsGate, Parts: d.IsGate ? 2 : 4);
    }

    /// <summary>A block wide enough to take up a leaf's end piece: any solid one but the thin Oak Post, which the leaf runs right up to.</summary>
    static bool Thick(BlockKind b) => b.IsSolid() && b != BlockKind.OakPost;

    /// <summary>Queues a door for drawing a piece at a time along each leaf, hinge first: a door in four, each half of a gate in two.</summary>
    void AddDoor(Door d, Color color, float bias, int dMin, int dMax, float? swing = null, bool glow = false, bool real = false)
    {
        var (dq, dr) = Hex.Neighbors[d.Dir];
        bool shows = false;
        for (int lv = d.Level; lv < d.Level + d.Tall; lv++)
            shows |= _under.Shows((d.Q, d.R, lv)) || _under.Shows((d.Q + dq, d.R + dr, lv));
        if (!shows) return;
        float sw = swing ?? ShownSwing(d);
        if (!d.IsOpen && swing == null && !d.IsGate)
        {
            var foot = Iso.HexCenter(d.Q, d.R) - new Vector2(0, d.Level * Art.LevelPx);
            if (WallHides(foot, d.Dir, d.Level) || WallHides(foot - new Vector2(0, Art.LevelPx), d.Dir, d.Level + 1)) color *= SeeThrough;
        }
        bias += d.Level * 0.0005f;
        using var screen = LeavesOnScreen(d, sw).GetEnumerator();
        foreach (var (hx, hy, fx, fy) in d.Leaves(sw))
        {
            screen.MoveNext();
            var leaf = screen.Current with { Glow = glow };
            // A piece inside a log or beam at the hinge (or, shut, at the free edge) is left out, so it meets the block's face.
            var (hq, hr) = Hex.FromPixel(hx, hy);
            var (fq, fr) = Hex.FromPixel(fx, fy);
            bool postAtHinge = Thick(_world.Edits.BlockAt(hq, hr, d.Level));
            bool postAtFree = !d.IsGate && MathF.Abs(sw) < 0.01f && Thick(_world.Edits.BlockAt(fq, fr, d.Level));
            int n = leaf.Parts;
            for (int i = 0; i < n; i++)
            {
                if ((i == 0 && postAtHinge) || (i == n - 1 && postAtFree)) continue;
                float t = (i + 0.5f) / n, mx = hx + (fx - hx) * t, my = hy + (fy - hy) * t;
                var (mq, mr) = Hex.FromPixel(mx, my);
                int slot = Math.Clamp(Iso.HalfRowOf(mq, mr), dMin - 1, dMax + 1);
                var piece = new WallPiece(leaf.Hinge, 0, i, color, Door: leaf, Tag: real ? new SeenTag(Seen.Door, d.Q, d.R, d.Level, d.Dir) : default);
                // Under a platform, walls are drawn with that tile, before the platform. A leaf there goes the same way,
                // in depth order with them, or an open door would be drawn over the walls and windows it swung behind (Miller, 0.2.3).
                int over = int.MaxValue;
                foreach (var b in _world.Edits.BlocksIn(mq, mr))
                    if (b.Key > d.Level && b.Key < over && b.Value.IsPlatform()) over = b.Key;
                foreach (int lv in _world.Edits.BoardLevels(mq, mr))
                    if (lv > d.Level && lv < over && !ItemUse.FloorHeld(_world, mq, mr, lv)) over = lv;
                if (over != int.MaxValue && !_under.DeckHidden((mq, mr, over))) { _underDeck.Add((mq, mr, over, Iso.Depth(mx, my) + bias, piece)); continue; }
                _actors.Add(new Actor(slot, Iso.Depth(mx, my) + bias, null, null, Wall: piece));
            }
        }
    }

    /// <summary>Queues every door, the selected one again over itself, and a door being placed.</summary>
    void AddDoors(int dMin, int dMax)
    {
        StepDoors();
        foreach (var d in _world.Edits.Doors)
        {
            var c = Iso.HexCenter(d.Q, d.R);
            float h = c.Y / Iso.HalfRow;
            if (h < dMin - 4 || h > dMax + 4) continue;
            AddDoor(d, Tint(d.Level + 2), 0f, dMin, dMax, real: true);
            if (DoorTarget is { } dt && dt.Door.Q == d.Q && dt.Door.R == d.R && dt.Door.Dir == d.Dir && dt.Door.Level == d.Level)
                AddDoor(d, dt.Color * 0.4f, 0.01f, dMin, dMax, glow: true);
        }
        if (GhostDoor is { } g)
        {
            var (hx, hy, hd) = WorldEdits.WallHome(g.Q, g.R, g.Dir);
            AddDoor(new Door(hx, hy, (byte)hd, g.Level, g.Dir >= 3, 0, GhostDoorKind), g.Color * 0.55f, 0.01f, dMin, dMax, 0f);
        }
    }

    /// <summary>One quarter of a door's leaf: a column of the door picture for each pixel across it.</summary>
    void DrawDoorPiece(SpriteBatch sb, DoorLeaf leaf, int quarter, Color color, bool shape, SeenTag tag = default)
    {
        bool noting = !shape && !leaf.Glow;
        // Selected: a flat glow over its shape, so it shows on wood.
        if (leaf.Glow) shape = true;
        var face = leaf.Gate ? _art.GateFace : _art.DoorFace;
        var tex = shape ? _art.ShapeOf(face) : face;
        float t0 = quarter / (float)leaf.Parts, t1 = (quarter + 1) / (float)leaf.Parts;
        Vector2 h = leaf.Hinge, f = leaf.Free;
        float dx = f.X - h.X, dy = f.Y - h.Y;
        // The face that shows is the one toward the camera; light comes from the south-west.
        float len = MathF.Sqrt(dx * dx / (1.386f * 1.386f) + dy * dy / 0.64f);
        float wx = dx / 1.386f / MathF.Max(len, 0.001f), wy = dy / 0.8f / MathF.Max(len, 0.001f);
        float nx = -wy, ny = wx;
        if (ny < 0) { nx = -nx; ny = -ny; }
        float light = shape ? 1f : 0.58f + 0.34f * MathF.Max(0f, (-nx + ny) * 0.7071f);
        var c = shape ? color : new Color(color.ToVector4() * new Vector4(light, light, light, 1f));
        int texH = tex.Height, texW = tex.Width;
        if (MathF.Abs(dx) < 3f)
        {
            // Seen end on: a narrow strip, each quarter a step further up the screen.
            float ya = h.Y + dy * t0, yb = h.Y + dy * t1;
            float bottom = MathF.Max(ya, yb), top = MathF.Min(ya, yb) + 1 - texH;
            var edge = shape ? _art.Pixel : _art.Pixel;
            var wood = shape ? color : new Color(new Color(196, 154, 98).ToVector4() * color.ToVector4());
            var cap = shape ? color : new Color(new Color(240, 208, 152).ToVector4() * color.ToVector4());
            int x0 = (int)MathF.Round(h.X) - 2;
            sb.Draw(edge, new Rectangle(x0, (int)MathF.Round(top), 4, (int)MathF.Round(bottom - top) + 1), wood);
            if (noting) NoteBox(new Rectangle(x0 - 1, (int)MathF.Round(top), 6, (int)MathF.Round(bottom - top) + 1), color, tag);
            sb.Draw(edge, new Rectangle(x0, (int)MathF.Round(top), 4, 2), cap);
            return;
        }
        float xa = h.X + dx * t0, xb = h.X + dx * t1;
        int from = (int)MathF.Floor(MathF.Min(xa, xb)), to = (int)MathF.Ceiling(MathF.Max(xa, xb));
        for (int x = from; x < to; x++)
        {
            float t = (x + 0.5f - h.X) / dx;
            if (t < t0 || t >= t1) continue;
            int u = Math.Clamp((int)(t * texW), 0, texW - 1);
            float y = MathF.Round(h.Y + dy * t);
            sb.Draw(tex, new Vector2(x, y + 1 - texH), new Rectangle(u, 0, 1, texH), c);
            if (noting) Note(face, new Vector2(x, y + 1 - texH), new Rectangle(u, 0, 1, texH), color, tag);
        }
    }

    /// <summary>The door under a point in the view, among those <paramref name="accept"/> takes; the nearest to the camera wins.</summary>
    public Door? PickDoor(Vector2 viewPoint, Func<Door, bool> accept)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        Door? best = null;
        float bestDepth = float.MinValue;
        foreach (var d in _world.Edits.Doors)
            foreach (var leaf in LeavesOnScreen(d, ShownSwing(d)))
            {
                float x0 = MathF.Min(leaf.Hinge.X, leaf.Free.X), x1 = MathF.Max(leaf.Hinge.X, leaf.Free.X);
                if (x1 - x0 < 6) { float mid = (x0 + x1) / 2; x0 = mid - 3; x1 = mid + 3; }
                if (p.X < x0 || p.X > x1) continue;
                float dx = leaf.Free.X - leaf.Hinge.X;
                float t = MathF.Abs(dx) < 0.5f ? 0.5f : Math.Clamp((p.X - leaf.Hinge.X) / dx, 0f, 1f);
                float footY = leaf.Hinge.Y + (leaf.Free.Y - leaf.Hinge.Y) * t;
                float lowY = MathF.Abs(dx) < 3f ? MathF.Max(leaf.Hinge.Y, leaf.Free.Y) : footY;
                int h = leaf.Gate ? Art.WallTexH : Art.DoorTexH;
                float highY = (MathF.Abs(dx) < 3f ? MathF.Min(leaf.Hinge.Y, leaf.Free.Y) : footY) - h;
                if (p.Y > lowY + 1 || p.Y < highY) continue;
                if (!accept(d)) continue;
                if (lowY > bestDepth) { bestDepth = lowY; best = d; }
            }
        return best;
    }
}
