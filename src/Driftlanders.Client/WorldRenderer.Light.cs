using System;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>
/// A lantern or torch: where it is in the view (pixels), a number of its own that paces its
/// shimmer and stays the same wherever the camera is, and where it is in the world (pixels,
/// and its height in levels).
/// </summary>
public readonly record struct LightSource(Vector2 View, float Seed, float X, float Y, float Z, bool Carried = false);

/// <summary>What a light reaches: ground and solid blocks stand in its way.</summary>
public sealed partial class WorldRenderer
{
    /// <summary>How far above the feet of its carrier, or the floor of its cell, a light sits, in levels: enough to shine onto a step one level up.</summary>
    public const float LightHeight = 1.8f;
    /// <summary>How many hexes out from a light its reach is worked out. Its pool ends inside that.</summary>
    const int LightReach = 6;

    /// <summary>
    /// Is there a clear line from the light to a point (world pixels, height in levels)? Ground,
    /// solid blocks and Oak Walls stand in the way. The cell given as <paramref name="skip"/> does
    /// not: the block standing on a patch of ground must not count as shading that ground from itself.
    /// </summary>
    bool Reaches(LightSource l, float x, float y, float h, (int Q, int R, int Level) skip)
    {
        float dx = x - l.X, dy = y - l.Y, dh = h - l.Z;
        float dist = MathF.Sqrt(dx * dx + dy * dy);
        int steps = Math.Max(1, (int)MathF.Ceiling(dist / 4f));
        // With floors about, steps short enough that a line cannot hop a whole level between two of them.
        if (_anyDeck) steps = Math.Max(steps, (int)MathF.Ceiling(MathF.Abs(dh) * 2f) + 1);
        int was = (int)MathF.Floor(l.Z);
        for (int i = 1; i < steps; i++)
        {
            float t = i / (float)steps;
            var (q, r) = Hex.FromPixel(l.X + dx * t, l.Y + dy * t);
            int level = (int)MathF.Floor(l.Z + dh * t);
            if ((q, r, level) != skip && SolidNear(q, r, level)) return false;
            // A platform is a floor: the line is stopped where it passes through one, from above or below.
            if (_anyDeck)
            {
                if (level != was && DeckNear(q, r, Math.Max(level, was))) return false;
                was = level;
            }
        }
        if (_anyDeck)
        {
            // ...and the last stretch, up to the point itself.
            var (q, r) = Hex.FromPixel(x, y);
            int level = (int)MathF.Floor(h);
            if (level != was && DeckNear(q, r, Math.Max(level, was))) return false;
        }
        // Walls are thin: one in the line's way counts, but not right at the light (held against
        // one) nor right at the point lit (a wall runs through its hex).
        foreach (var (ax, ay, bx, by, level) in _nearWalls)
        {
            float ex = bx - ax, ey = by - ay, den = dx * ey - dy * ex;
            if (MathF.Abs(den) < 0.0001f) continue;
            float t = ((ax - l.X) * ey - (ay - l.Y) * ex) / den, u = ((ax - l.X) * dy - (ay - l.Y) * dx) / den;
            if (t <= 0f || t >= 1f || u < 0f || u > 1f || dist * t <= 4f || dist * (1f - t) <= 4.5f) continue;
            float sh = l.Z + dh * t;
            if (sh >= level && sh <= level + 1) return false;
        }
        return true;
    }

    // What is solid round the light being worked out, looked up once: lines of sight are tested against this many thousands of times.
    const int NearSpan = 2 * LightReach + 3, NearLevels = 24;
    readonly bool[] _near = new bool[NearSpan * NearSpan * NearLevels];
    int _nearQ, _nearR, _nearLevel;
    readonly System.Collections.Generic.List<(float Ax, float Ay, float Bx, float By, int Level)> _nearWalls = new();

    readonly bool[] _nearDeck = new bool[NearSpan * NearSpan * NearLevels];
    bool _anyDeck;

    bool DeckNear(int q, int r, int level)
    {
        int a = q - _nearQ, b = r - _nearR, c = level - _nearLevel;
        return (uint)a < NearSpan && (uint)b < NearSpan && (uint)c < NearLevels && _nearDeck[(a * NearSpan + b) * NearLevels + c];
    }

    bool SolidNear(int q, int r, int level)
    {
        int a = q - _nearQ, b = r - _nearR, c = level - _nearLevel;
        return (uint)a < NearSpan && (uint)b < NearSpan && (uint)c < NearLevels && _near[(a * NearSpan + b) * NearLevels + c];
    }

    void LookNear(int lq, int lr, int lz)
    {
        _nearQ = lq - LightReach - 1; _nearR = lr - LightReach - 1; _nearLevel = lz - NearLevels / 2;
        Array.Clear(_near);
        Array.Clear(_nearDeck);
        _anyDeck = false;
        _nearWalls.Clear();
        // Doors keep light from crossing them like walls do, shut or open (where the leaf stands now).
        foreach (var door in _world.Edits.Doors)
        {
            if (door.IsGate) continue;   // light passes a gate's rails, as a fence's
            foreach (var (hx, hy, fx, fy) in door.LeavesNow)
                for (int lv = door.Level; lv < door.Level + door.Tall; lv++) _nearWalls.Add((hx, hy, fx, fy, lv));
        }
        for (int a = 0; a < NearSpan; a++)
            for (int b = 0; b < NearSpan; b++)
            {
                int q = _nearQ + a, r = _nearR + b, at = (a * NearSpan + b) * NearLevels;
                var col = _tiles.Span(q, r);
                if (col.Any)
                    for (int level = Math.Max(col.Lo, _nearLevel); level < col.Hi && level < _nearLevel + NearLevels; level++)
                        if (_tiles.GroundAt(col, q, r, level)) _near[at + level - _nearLevel] = true;
                foreach (var block in _world.Edits.BlocksIn(q, r))
                {
                    if ((uint)(block.Key - _nearLevel) >= NearLevels) continue;
                    if (block.Value.IsSolid()) _near[at + block.Key - _nearLevel] = true;
                    else if (block.Value.IsPlatform()) _anyDeck = _nearDeck[at + block.Key - _nearLevel] = true;
                }
                // A whole tile of Oak Floor with nothing under it stops light like a platform does (Miller, 0.2.3).
                foreach (int lv in _world.Edits.BoardLevels(q, r))
                    if ((uint)(lv - _nearLevel) < NearLevels && _world.Edits.BoardsAt(q, r, lv) == WorldEdits.WholeFloor && !ItemUse.FloorHeld(_world, q, r, lv))
                        _anyDeck = _nearDeck[at + lv - _nearLevel] = true;
                if (_world.Edits.WallCount == 0) continue;
                foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
                {
                    if (_world.Edits.WallKindAt(q, r, dir, level).LetsLightThrough()) continue;   // light passes between a fence's rails and through a window frame
                    var (ax, ay) = Hex.Center(q, r);
                    var (bx, by) = Hex.Center(q + Hex.Neighbors[dir].Dq, r + Hex.Neighbors[dir].Dr);
                    _nearWalls.Add((ax, ay, bx, by, level));
                }
            }
    }

    /// <summary>One thing drawn into a light's reach picture: a shape in a grey, or a wall quarter.</summary>
    readonly record struct ReachDraw(Texture2D? Shape, Vector2 At, Rectangle? Part, Color Shade, WallPiece? Wall);

    /// <summary>
    /// A light's reach as last worked out, kept while nothing changes: the light itself (to a pixel
    /// or so), the world and what of it is shown. Working one out costs thousands of lines of
    /// sight; a base full of torches would otherwise cost that for every torch, every frame.
    /// </summary>
    sealed class ReachCache
    {
        public int Edits, Shown, Used;
        public (int, int, int) At;
        /// <summary>The light's pool with its shadows already in it, half size, the light itself at LightSpot.</summary>
        public RenderTarget2D? Baked;
    }
    readonly System.Collections.Generic.Dictionary<(int, int, int), ReachCache> _reach = new();
    int _reachFrame;
    System.Collections.Generic.List<ReachDraw> _rec = null!;

    void Put(Texture2D shape, Vector2 at, Rectangle? part, Color shade) => _rec.Add(new ReachDraw(shape, at, part, shade, null));

    /// <summary>A baked light picture is this many world (screen-space) pixels each way from the light, at half size.</summary>
    const int BakeLeft = 96, BakeUp = 52, BakeW = 192, BakeH = 112;
    /// <summary>Where the light itself is in its baked picture, in that picture's pixels.</summary>
    public static readonly Vector2 LightSpot = new(BakeLeft / 2f, BakeUp / 2f);
    /// <summary>A light's pool reaches this far, in world (screen-space) pixels.</summary>
    public const float LightRadius = 78f;
    RenderTarget2D? _bakeMask;
    readonly System.Collections.Generic.List<ReachDraw> _recList = new();

    /// <summary>
    /// A light's whole contribution as one small picture: its warm pool, already cut by what the
    /// light cannot reach (ground, blocks, walls and floors stand in its way; white where it
    /// reaches, dark where it does not). Painted once and kept until the light moves or the world
    /// round it changes, so a lit base costs one picture per torch per frame and no more.
    /// Draw it with its <see cref="LightSpot"/> on the light, at twice the zoom. Changes the render target.
    /// </summary>
    /// <summary>How many out-of-date light pictures may still be repainted this frame.</summary>
    int _bakesLeft;
    const int BakesPerFrame = 2;

    public Texture2D LightTexture(SpriteBatch sb, LightSource l, int carried, BlendState multiply)
    {
        // The light to the nearest two pixels and fifth of a level: a carried one is worked out afresh only as it moves.
        var at = ((int)MathF.Round(l.X / 2f), (int)MathF.Round(l.Y / 2f), (int)MathF.Round(l.Z * 5f));
        // A carried light keeps one picture of its own, repainted as it goes; a fixed one is known by where it is.
        var key = l.Carried ? (int.MinValue, carried, 0) : at;
        var view = l.View;
        l = l with { X = at.Item1 * 2f, Y = at.Item2 * 2f, Z = at.Item3 / 5f };
        int shown = ((_under.IsUnderground ? _under.Stamp : _under.Ghost.Count > 0 ? -2 - _under.Stamp : -1) * 100003 + _under.DeckStamp) * 1009 + _under.LensStamp;
        if (!_reach.TryGetValue(key, out var kept))
        {
            if (_reach.Count > 300)
            {
                // Torches long out of sight: forget them.
                var old = new System.Collections.Generic.List<(int, int, int)>();
                foreach (var (k, v) in _reach) if (_reachFrame - v.Used > 2000) old.Add(k);
                foreach (var k in old) { _reach[k].Baked?.Dispose(); _reach.Remove(k); }
            }
            _reach[key] = kept = new ReachCache { Edits = -1 };
        }
        kept.Used = ++_reachFrame;
        if (kept.Baked != null && !kept.Baked.IsContentLost && kept.Edits == _world.Edits.Version && kept.Shown == shown && kept.At == at) return kept.Baked;
        // When the world changes (a block placed, a roof hidden or shown as you step in or out) every
        // light's picture is out of date at once. Repainting them all on one frame is a hitch, so only
        // a few are redone each frame; the rest show their old picture for the few frames until their turn.
        if (kept.Baked != null && !kept.Baked.IsContentLost && kept.At == at && !l.Carried && _bakesLeft <= 0) return kept.Baked;
        _bakesLeft--;
        kept.Edits = _world.Edits.Version; kept.Shown = shown; kept.At = at;

        _recList.Clear();
        _rec = _recList;
        WorkOutReach(l);
        var gd = sb.GraphicsDevice;
        _bakeMask ??= new RenderTarget2D(gd, BakeW / 2, BakeH / 2);
        kept.Baked ??= new RenderTarget2D(gd, BakeW / 2, BakeH / 2);
        // Where the light is in the world's own screen space, whatever the camera is doing.
        var spot = Vector2.Transform(view, Matrix.Invert(CameraMatrix()));
        var mid = new Vector2(_art.Light.Width / 2f, _art.Light.Height / 2f);

        gd.SetRenderTarget(_bakeMask);
        gd.Clear(Color.White);
        sb.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: Matrix.CreateTranslation(BakeLeft - spot.X, BakeUp - spot.Y, 0) * Matrix.CreateScale(0.5f, 0.5f, 1));
        foreach (var d in _recList)
            if (d.Wall is { } wall) DrawWallPiece(sb, wall, shape: true);
            else sb.Draw(d.Shape, d.At, d.Part, d.Shade);
        sb.End();
        // Whoever carries a lantern is always lit by it. (Not so a torch: that glow showed
        // straight through a floor laid over the torch, as a bright patch on a dark roof.)
        if (l.Carried)
        {
            sb.Begin(blendState: BlendState.Additive);
            sb.Draw(_art.Light, LightSpot, null, Color.White, 0f, mid, 14f / _art.Light.Width, SpriteEffects.None, 0f);
            sb.End();
        }

        gd.SetRenderTarget(kept.Baked);
        gd.Clear(Color.Black);
        sb.Begin(blendState: BlendState.Additive);
        const float r = LightRadius * 0.5f;
        // Squashed 2:1 so the pool of light lies flat on the ground, and a little below the flame.
        sb.Draw(_art.Light, LightSpot + new Vector2(0, r * 0.1f), null, new Color(255, 196, 120) * 0.95f, 0f, mid, new Vector2(r * 2.4f / _art.Light.Width, r * 1.2f / _art.Light.Height), SpriteEffects.None, 0f);
        sb.Draw(_art.Light, LightSpot, null, new Color(255, 230, 180) * 0.5f, 0f, mid, r * 0.4f * 2f / _art.Light.Width, SpriteEffects.None, 0f);
        sb.End();
        sb.Begin(blendState: multiply, samplerState: SamplerState.PointClamp);
        sb.Draw(_bakeMask, Vector2.Zero, Color.White);
        sb.End();
        return kept.Baked;
    }

    readonly System.Collections.Generic.List<(int Slot, WallPiece Piece)> _litWalls = new();
    readonly System.Collections.Generic.List<(int Q, int R, int Level, WallPiece Piece)> _litUnder = new();

    /// <summary>What an unlit face still gets of a light: a little, so shade reads as shade and not as a hole.</summary>
    const float ShadeFloor = 0.1f;
    static readonly (float X, float Y)[] Spread = { (0, 0), (6, 0), (-6, 0), (3, 5.2f), (-3, 5.2f), (3, -5.2f), (-3, -5.2f) };

    /// <summary>How much of a patch round a point the light reaches, as a grey: tested at seven spots, so shade comes on by degrees.</summary>
    Color Share(LightSource l, float x, float y, float h, (int Q, int R, int Level) skip)
    {
        int lit = 0;
        foreach (var (ox, oy) in Spread)
            if (Reaches(l, x + ox, y + oy, h, skip)) lit++;
        float k = ShadeFloor + (1f - ShadeFloor) * lit / Spread.Length;
        return new Color(k, k, k, 1f);
    }

    /// <summary>
    /// How lit the top of a tile is when a log or beam stands on it (in cell <paramref name="skip"/>):
    /// the block never shades the top it stands on, so the tile is as lit as the best lit part of
    /// the ring that shows round the block: by a torch on the block itself, most of all.
    /// </summary>
    Color RingShare(LightSource l, int q, int r, float h, (int Q, int R, int Level) skip)
    {
        var (wx, wy) = Hex.Center(q, r);
        float best = Share(l, wx, wy, h, skip).R;
        for (int side = 0; side < 6; side++)
        {
            var (nx, ny) = Hex.Center(q + Hex.Neighbors[side].Dq, r + Hex.Neighbors[side].Dr);
            best = MathF.Max(best, Share(l, wx + (nx - wx) * 0.45f, wy + (ny - wy) * 0.45f, h, skip).R);
        }
        return new Color((int)best, (int)best, (int)best, 255);
    }

    /// <summary>
    /// Does an Oak Wall stand on this tile (in the cell at <paramref name="level"/>)? Walls run through
    /// the middle of a tile, so one divides its top in two. A wall only keeps light from crossing it
    /// (Miller, 2026-12-10): the top is then as lit as its better lit side, by RingShare, and is never
    /// judged at its middle, which lies on the wall's own line.
    /// </summary>
    bool WallOn(int q, int r, int level)
    {
        if (_world.Edits.WallCount == 0) return false;
        for (int dir = 0; dir < 6; dir++)
            if (_world.Edits.HasWall(q, r, dir, level)) return true;
        return false;
    }

    /// <summary>Works out a light's reach picture into the list being recorded.</summary>
    void WorkOutReach(LightSource l)
    {
        var (lq, lr) = Hex.FromPixel(l.X, l.Y);
        int lh = Iso.HalfRowOf(lq, lr);
        LookNear(lq, lr, (int)MathF.Floor(l.Z));
        // A light never sits above a ceiling over the cell it is in: under a floor or a block one
        // level up, it shines from just beneath that, not through it.
        for (int level = (int)MathF.Floor(l.Z - LightHeight + 0.01f) + 1; level <= (int)MathF.Floor(l.Z); level++)
            if (SolidNear(lq, lr, level) || DeckNear(lq, lr, level)) { l = l with { Z = level - 0.15f }; break; }
        const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
        var none = (int.MinValue, 0, 0);
        // Oak Walls near it, a quarter at a time as the world draws them: each as lit as the side of it that faces the camera.
        _litWalls.Clear();
        _litUnder.Clear();
        if (_world.Edits.WallCount > 0)
            for (int q = lq - LightReach; q <= lq + LightReach; q++)
                for (int r = lr - LightReach; r <= lr + LightReach; r++)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
                    {
                        var (dq, dr) = Hex.Neighbors[dir];
                        if (!_under.Shows((q, r, level)) && !_under.Shows((q + dq, r + dr, level))) continue;
                        if (_under.LensHidesWall(q, r, dir, level)) continue;   // left out indoors
                        var (ax, ay) = Hex.Center(q, r);
                        var (bx, by) = Hex.Center(q + dq, r + dr);
                        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
                        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
                        int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
                        for (int i = 0; i < 4; i++)
                        {
                            if ((i == 0 && _world.Edits.BlockAt(q, r, level).IsSolid()) || (i == 3 && _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid())) continue;
                            float t = (i + 0.5f) / 4f, mx = ax + (bx - ax) * t, my = ay + (by - ay) * t;
                            // The side that shows is the south one; a wall seen end on shows whichever side the light is on.
                            float ox = dir == 2 ? (l.X < mx ? -6f : 6f) : 0f, oy = dir == 2 ? 0f : 6f;
                            var piece = new WallPiece(foot, dir, i, Share(l, mx + ox, my + oy, level + 0.5f, none), float.MinValue, covered, Fence: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.OakFence, Window: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.WoodWindowFrame, Stone: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.StoneWall);
                            // Under a platform it goes in with that tile, before the platform, as the world draws it.
                            int hq = i < 2 ? q : q + dq, hr = i < 2 ? r : r + dr, over = int.MaxValue;
                            foreach (var b in _world.Edits.BlocksIn(hq, hr))
                                if (b.Key > level && b.Key < over && b.Value.IsPlatform()) over = b.Key;
                            // ...or under Oak Floor laid over it: the boards take the light, not the wall beneath them.
                            foreach (int lv in _world.Edits.BoardLevels(hq, hr))
                                if (lv > level && lv < over && !ItemUse.FloorHeld(_world, hq, hr, lv)) over = lv;
                            if (over != int.MaxValue) _litUnder.Add((hq, hr, over, piece));
                            else _litWalls.Add((i < 2 ? h : h + dh, piece));
                        }
                    }
        // Doors near it, a quarter at a time as the world draws them, each as lit as its south side.
        foreach (var door in _world.Edits.Doors)
        {
            var screens = LeavesOnScreen(door, ShownSwing(door)).GetEnumerator();
            foreach (var (hx, hy, fx, fy) in door.Leaves(ShownSwing(door)))
            {
            screens.MoveNext();
            var leaf = screens.Current;
            var (dq0, dr0) = Hex.FromPixel(hx, hy);
            if (Hex.Distance(dq0, dr0, lq, lr) > LightReach + 1) continue;
            for (int i = 0; i < leaf.Parts; i++)
            {
                float t = (i + 0.5f) / leaf.Parts, mx = hx + (fx - hx) * t, my = hy + (fy - hy) * t;
                bool endOn = MathF.Abs(fx - hx) < 2f;
                float ox = endOn ? (l.X < mx ? -6f : 6f) : 0f, oy = endOn ? 0f : 6f;
                var piece = new WallPiece(leaf.Hinge, 0, i, Share(l, mx + ox, my + oy, door.Level + 1f, none), Door: leaf);
                var (mq, mr) = Hex.FromPixel(mx, my);
                _litWalls.Add((Iso.HalfRowOf(mq, mr), piece));
            }
            }
        }
        for (int d = lh - 2 * LightReach - 2; d <= lh + 2 * LightReach + 2; d++)
        {
            for (int q = lq - LightReach; q <= lq + LightReach; q++)
            {
                if (((d - q) & 1) != 0) continue;
                int r = (d - q) >> 1;
                if (Hex.Distance(q, r, lq, lr) > LightReach) continue;
                var col = _tiles.Span(q, r);
                var blocks = _world.Edits.BlocksIn(q, r);
                var looseBoards = _world.Edits.BoardLevels(q, r);
                if (!col.Any && blocks.Count == 0 && looseBoards.Count == 0) continue;
                var c = Iso.HexCenter(q, r);
                var (wx, wy) = Hex.Center(q, r);
                int bi = 0;

                void Block(int i)
                {
                    int level = blocks[i].Key;
                    if (!_under.Shows((q, r, level))) return;
                    if (blocks[i].Value.IsPlatform())
                    {
                        foreach (var under in _litUnder)
                            if (under.Q == q && under.R == r && under.Level == level) _rec.Add(new ReachDraw(null, default, null, default, under.Piece));
                        // A platform: lit across its top, by whatever reaches it from above.
                        if (!_under.DeckHidden((q, r, level)))
                        {
                            // With a log or beam standing on it, what shows of the platform is the ring round that block.
                            var lit = _world.Edits.BlockAt(q, r, level).IsSolid() ? RingShare(l, q, r, level + 0.2f, (q, r, level)) : WallOn(q, r, level) ? RingShare(l, q, r, level + 0.2f, none) : Share(l, wx, wy, level + 0.2f, none);
                            Put(_art.ShapeOf(_art.Platform), new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2), null, lit);
                        }
                        return;
                    }
                    if (!blocks[i].Value.IsSolid() || _under.LensHidesBlock(q, r, level)) return;   // one left out indoors is not there to be lit
                    // As lit as its best lit side, or its top.
                    float best = _world.IsSolid(q, r, level + 1) ? 0f : Share(l, wx, wy, level + 1.1f, none).R;
                    for (int side = 0; side < 6; side++)
                    {
                        int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                        if (_world.IsSolid(nq, nr, level)) continue;
                        var (nx, ny) = Hex.Center(nq, nr);
                        best = MathF.Max(best, Share(l, (nx + wx) / 2, (ny + wy) / 2, level + 0.5f, (q, r, level)).R);
                    }
                    var (walls, top) = _art.SolidBlockLook(blocks[i].Value);
                    float topY = c.Y - (level + 1) * Art.LevelPx;
                    int grey = Math.Max((int)best, (int)(ShadeFloor * 255)); var shade = new Color(grey, grey, grey, 255);
                    Put(_art.ShapeOf(walls), new Vector2(c.X - Art.LogW / 2, topY), null, shade);
                    Put(_art.ShapeOf(top), new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), null, shade);
                }

                if (col.Any)
                {
                    int variant = (int)(Hash.Mix(_world.Seed, q, r, 5) % Art.TileVariants);
                    for (int level = col.Lo; level < col.Hi; level++)
                    {
                        while (bi < blocks.Count && blocks[bi].Key < level) Block(bi++);
                        if (!_tiles.GroundAt(col, q, r, level) || !_under.Shows((q, r, level))) continue;
                        if (_under.Ghost.Contains((q, r, level))) continue;   // see-through: what shows behind it keeps its own light
                        var kind = _world.CellKind(q, r, level);
                        // The three sides that face the camera: south-west, south, south-east.
                        for (int f = 0; f < 3; f++)
                        {
                            int nq = f == 0 ? q - 1 : f == 1 ? q : q + 1, nr = f == 2 ? r : r + 1;
                            if (_tiles.GroundAt(_tiles.Span(nq, nr), nq, nr, level) || !_under.InSpace((nq, nr, level))) continue;
                            var (nx, ny) = Hex.Center(nq, nr);
                            var part = Art.FaceRect(f, W, WallH);
                            Put(_art.ShapeOf(_art.CellWalls[(int)kind]), new Vector2(c.X - W / 2 + part.X, c.Y - (level + 1) * Art.LevelPx), part,
                                Share(l, nx, ny, level + 0.5f, none));
                        }
                        if (_tiles.GroundAt(col, q, r, level + 1) || !_under.InSpace((q, r, level + 1))) continue;
                        Put(_art.ShapeOf(_art.Tops[(int)kind, variant]), new Vector2(c.X - W / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx), null,
                            _world.Edits.BlockAt(q, r, level + 1).IsSolid() || WallOn(q, r, level + 1) ? RingShare(l, q, r, level + 1.1f, (q, r, level + 1)) : Share(l, wx, wy, level + 1.1f, (q, r, level + 1)));
                    }
                }
                while (bi < blocks.Count) Block(bi++);
                // Oak Floor with nothing under it: its boards are lit by what reaches them from above, and they cover the
                // walls that stand under them (or those would show through the floor as shapes of light and dark).
                for (int n = 0; n < looseBoards.Count; n++)
                {
                    int lv = looseBoards[n];
                    if (ItemUse.FloorHeld(_world, q, r, lv)) continue;
                    foreach (var under in _litUnder)
                        if (under.Q == q && under.R == r && under.Level == lv && !_world.Edits.FloorAt(q, r, lv)) _rec.Add(new ReachDraw(null, default, null, default, under.Piece));
                    if (_under.DeckHidden((q, r, lv)) || !_under.Shows((q, r, lv))) continue;
                    var lit = WallOn(q, r, lv) ? RingShare(l, q, r, lv + 0.2f, none) : Share(l, wx, wy, lv + 0.2f, none);
                    byte mask = _world.Edits.BoardsAt(q, r, lv);
                    for (int k = 0; k < 6; k++)
                        if ((mask & 1 << k) != 0) Put(_art.ShapeOf(_art.FloorPieces[k]), new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - lv * Art.LevelPx), null, lit);
                }
            }
            foreach (var (slot, piece) in _litWalls)
                if (slot == d) _rec.Add(new ReachDraw(null, default, null, default, piece));
        }
    }
}
