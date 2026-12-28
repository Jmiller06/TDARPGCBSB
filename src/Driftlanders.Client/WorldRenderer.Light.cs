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
/// <param name="Tint">What colour the light is: a fire's warm one, or (0.4.2) the Aetherium Brazier's purple or the Aether Crystal's soft blue.</param>
public readonly record struct LightSource(Vector2 View, float Seed, float X, float Y, float Z, bool Carried = false, LightTint Tint = LightTint.Fire);

/// <summary>The colour of a light (0.4.2).</summary>
public enum LightTint : byte { Fire, Arcane, Aether }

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
                    var (bx, by) = Hex.LineEnd(q, r, dir);
                    _nearWalls.Add((ax, ay, bx, by, level));
                }
            }
    }

    /// <summary>One thing drawn into a light's reach picture: a shape in a grey, or a wall quarter.</summary>
    readonly record struct ReachDraw(Texture2D? Shape, Vector2 At, Rectangle? Part, Color Shade, WallPiece? Wall, long Key = 0, byte Hide = 0, int HQ = 0, int HR = 0, int HL = 0, int HDir = 0, int Fan = -1, Vector4? Blend = null);

    /// <summary>
    /// Is this piece of a reach picture left out of the view just now (1 a wall section and 2 a block, by the indoor
    /// lens; 3 a platform or boards, as the deck over your head)? Left-out things stay in the worked-out list and are
    /// only skipped when the picture is painted: so hiding and showing them costs a repaint, not the lines of sight again.
    /// </summary>
    bool HiddenNow(in ReachDraw d) => d.Hide switch
    {
        1 => _under.LensHidesWall(d.HQ, d.HR, d.HDir, d.HL),
        2 => _under.LensHidesBlock(d.HQ, d.HR, d.HL),
        3 => _under.DeckHidden((d.HQ, d.HR, d.HL)),
        _ => false,
    };

    /// <summary>
    /// A light's reach as last worked out, kept while nothing changes: the light itself (to a pixel
    /// or so), the world and what of it is shown. Working one out costs thousands of lines of
    /// sight; a base full of torches would otherwise cost that for every torch, every frame.
    /// </summary>
    sealed class ReachCache
    {
        public int Edits, Used, Space, Hidden, WorkedAt;
        /// <summary>What goes into the picture, in draw order, as last worked out (while the world and the light stay as they were).</summary>
        public readonly System.Collections.Generic.List<ReachDraw> List = new();
        public bool Listed;
        public readonly System.Collections.Generic.List<Fan> Fans = new();
        public (int, int, int) At;
        /// <summary>The light's pool with its shadows already in it, half size, the light itself at LightSpot.</summary>
        public RenderTarget2D? Baked;
        /// <summary>The colour it was baked in (purple for an Aetherium Brazier).</summary>
        public LightTint Tint;
    }
    readonly System.Collections.Generic.Dictionary<(int, int, int), ReachCache> _reach = new();
    int _reachFrame, _drawFrame;
    System.Collections.Generic.List<ReachDraw> _rec = null!;

    /// <summary>Where what is put next stands in the one draw order (<see cref="DrawOrder"/>): the reach picture is drawn in the world's own order.</summary>
    int _recLevel, _recPhase;
    float _recY;
    /// <summary>
    /// A top lit as part of one surface (Miller, 0.2.4: contiguous floors, platforms and flat ground lit as a single
    /// surface): how lit it is at its middle and at each of its six corners. A corner is worked out once for the
    /// plane and shared by the tiles that meet there, so they agree along their edges and light fades evenly across
    /// them. Pieces: which sixths of the tile are there (all, but for part-laid boards).
    /// </summary>
    struct Fan
    {
        public Vector2 Mid;
        public float Lit, C0, C1, C2, C3, C4, C5;
        public byte Pieces;
        public readonly float Corner(int k) => k switch { 0 => C0, 1 => C1, 2 => C2, 3 => C3, 4 => C4, _ => C5 };
    }
    System.Collections.Generic.List<Fan> _recFans = null!;
    readonly System.Collections.Generic.Dictionary<(int, int, int), float> _cornerLit = new();
    static readonly Vector2[] CornerAt = MakeCorners(), EdgeAt = MakeEdges();
    static Vector2[] MakeCorners()
    {
        var c = new Vector2[6];
        for (int k = 0; k < 6; k++) c[k] = (Iso.HexCenter(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr) + Iso.HexCenter(Hex.Neighbors[(k + 1) % 6].Dq, Hex.Neighbors[(k + 1) % 6].Dr)) / 3f;
        return c;
    }
    static Vector2[] MakeEdges()
    {
        var e = new Vector2[6];
        for (int k = 0; k < 6; k++) e[k] = Iso.HexCenter(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr) / 2f;
        return e;
    }

    /// <summary>Is there a top to stand on across the bottom of this cell: ground under it, a platform, or floor boards?</summary>
    bool TopIn(int q, int r, int plane) =>
        (_tiles.GroundAt(_tiles.Span(q, r), q, r, plane - 1) && !_tiles.GroundAt(_tiles.Span(q, r), q, r, plane))
        || _world.Edits.FloorAt(q, r, plane) || _world.Edits.BoardsAt(q, r, plane) != 0;

    /// <summary>
    /// How much of the light reaches corner k of a tile's top in a plane, 0 to 1: tested a little way in from the
    /// corner toward each tile of the plane that meets there, and shared by them all.
    /// </summary>
    float CornerLit(LightSource l, int q, int r, int k, int plane)
    {
        var (aq, ar) = (q + Hex.Neighbors[k].Dq, r + Hex.Neighbors[k].Dr);
        var (bq, br) = (q + Hex.Neighbors[(k + 1) % 6].Dq, r + Hex.Neighbors[(k + 1) % 6].Dr);
        var key = (q + aq + bq, r + ar + br, plane);   // the three tiles round a corner name it
        if (_cornerLit.TryGetValue(key, out float known)) return known;
        var (x0, y0) = Hex.Center(q, r);
        var (x1, y1) = Hex.Center(aq, ar);
        var (x2, y2) = Hex.Center(bq, br);
        float cx = (x0 + x1 + x2) / 3f, cy = (y0 + y1 + y2) / 3f;
        int tiles = 0, lit = 0;
        void Try(int tq, int tr, float tx, float ty)
        {
            if (!TopIn(tq, tr, plane)) return;
            tiles++;
            if (Reaches(l, cx + (tx - cx) * 0.25f, cy + (ty - cy) * 0.25f, plane + 0.1f, (tq, tr, plane))) lit++;
        }
        Try(q, r, x0, y0); Try(aq, ar, x1, y1); Try(bq, br, x2, y2);
        return _cornerLit[key] = tiles == 0 ? 0f : lit / (float)tiles;
    }

    /// <summary>Puts a tile's top into the reach picture as part of its plane's one surface.</summary>
    void PutTop(LightSource l, Vector2 mid, int q, int r, int plane, float y, byte pieces = 63)
    {
        var fan = new Fan { Mid = mid, Pieces = pieces };
        float sum = 0;
        for (int k = 0; k < 6; k++)
        {
            float v = CornerLit(l, q, r, k, plane);
            sum += v;
            switch (k) { case 0: fan.C0 = v; break; case 1: fan.C1 = v; break; case 2: fan.C2 = v; break; case 3: fan.C3 = v; break; case 4: fan.C4 = v; break; default: fan.C5 = v; break; }
        }
        // The middle: as its corners where a block or a wall stands on it (the middle is under that), else tested itself as well.
        var (wx, wy) = Hex.Center(q, r);
        bool stoodOn = _world.Edits.BlockAt(q, r, plane).IsSolid() || WallOn(q, r, plane);
        fan.Lit = stoodOn ? sum / 6f : 0.5f * sum / 6f + (Reaches(l, wx, wy, plane + 0.1f, (q, r, plane)) ? 0.5f : 0f);
        _recFans.Add(fan);
        _rec.Add(new ReachDraw(null, default, null, default, null, DrawOrder.Key(plane, DrawOrder.OnFloor, y, _rec.Count), _hide, _hq, _hr, _hl, _hdir, _recFans.Count - 1));
    }

    static Color Grey(float lit) { float k = ShadeFloor + (1f - ShadeFloor) * lit; return new Color(k, k, k, 1f); }

    VertexPositionColor[] _fanVerts = new VertexPositionColor[1024];
    int _fanCount;
    BasicEffect? _fanEffect;

    void AddFan(in Fan f)
    {
        if (_fanCount + 36 > _fanVerts.Length) Array.Resize(ref _fanVerts, _fanVerts.Length * 2);
        var mid = new Vector3(f.Mid, 0);
        var midC = Grey(f.Lit);
        for (int k = 0; k < 6; k++)
        {
            if ((f.Pieces & 1 << k) == 0) continue;
            // Piece k: the kite from the middle out to corner k, between the middles of the edges either side of it.
            // (Drawn a touch large, so no line of the cleared picture shows between tiles.)
            float ck = f.Corner(k), cPrev = f.Corner((k + 5) % 6), cNext = f.Corner((k + 1) % 6);
            var corner = new VertexPositionColor(new Vector3(f.Mid + CornerAt[k] * 1.04f, 0), Grey(ck));
            var e0 = new VertexPositionColor(new Vector3(f.Mid + EdgeAt[k] * 1.04f, 0), Grey((ck + cPrev) / 2f));
            var e1 = new VertexPositionColor(new Vector3(f.Mid + EdgeAt[(k + 1) % 6] * 1.04f, 0), Grey((ck + cNext) / 2f));
            var m = new VertexPositionColor(mid, midC);
            _fanVerts[_fanCount++] = m; _fanVerts[_fanCount++] = e0; _fanVerts[_fanCount++] = corner;
            _fanVerts[_fanCount++] = m; _fanVerts[_fanCount++] = corner; _fanVerts[_fanCount++] = e1;
        }
    }

    void DrawFans(GraphicsDevice gd, Matrix transform)
    {
        if (_fanCount == 0) return;
        _fanEffect ??= new BasicEffect(gd) { VertexColorEnabled = true, TextureEnabled = false, LightingEnabled = false };
        var vp = gd.Viewport;
        _fanEffect.World = transform;
        _fanEffect.View = Matrix.Identity;
        _fanEffect.Projection = Matrix.CreateOrthographicOffCenter(0, vp.Width, vp.Height, 0, 0, -1);
        gd.BlendState = BlendState.Opaque;
        gd.DepthStencilState = DepthStencilState.None;
        gd.RasterizerState = RasterizerState.CullNone;
        foreach (var pass in _fanEffect.CurrentTechnique.Passes)
        {
            pass.Apply();
            gd.DrawUserPrimitives(PrimitiveType.TriangleList, _fanVerts, 0, _fanCount / 3);
        }
        _fanCount = 0;
    }

    /// <summary>
    /// Walls in one plane and Core Blocks (logs, beams, pillars, posts) in one stack are lit as one surface too
    /// (Miller, 0.2.4): the light is tested where their pieces meet, once, and blended across each piece between.
    /// </summary>
    readonly System.Collections.Generic.Dictionary<(int, int, int, int), float> _edgeLit = new();

    /// <summary>How lit a wall's south face is at a point along its foot (world px), at the line between two storeys (level) or its top or bottom edge.</summary>
    float WallLit(LightSource l, float x, float y, float ux, float uy, int dir, int level, bool wallUnder, bool wallOver)
    {
        // Between two storeys the line itself; at the bottom of the lowest and the top of the highest, a quarter of a level in.
        float h = wallUnder && wallOver ? level + 0.05f : wallOver ? level + 0.25f : level - 0.25f;
        var key = ((int)MathF.Round(x * 4f), (int)MathF.Round(y * 4f) * 4 + dir, level, wallUnder && wallOver ? 0 : wallOver ? 1 : 2);
        if (_edgeLit.TryGetValue(key, out float known)) return known;
        // The side that shows is the south one.
        int lit = 0;
        for (int k = -1; k <= 1; k++)
            if (Reaches(l, x + ux * 3f * k, y + 6f + uy * 3f * k, h, (int.MinValue, 0, 0))) lit++;
        return _edgeLit[key] = lit / 3f;
    }

    /// <summary>How lit the sides of a Core Block stack are at the line between two of its blocks (level), or its foot or top: as its best lit side there.</summary>
    float StackLit(LightSource l, int q, int r, int level)
    {
        var key = (q, r, level, 3);
        if (_edgeLit.TryGetValue(key, out float known)) return known;
        bool under = _world.Edits.BlockAt(q, r, level - 1).IsSolid(), over = _world.Edits.BlockAt(q, r, level).IsSolid();
        float h = under && over ? level + 0.05f : over ? level + 0.3f : level - 0.3f;
        int cell = (int)MathF.Floor(h);
        var (wx, wy) = Hex.Center(q, r);
        float best = 0f;
        for (int side = 0; side < 6; side++)
        {
            int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
            if (_world.IsSolid(nq, nr, cell)) continue;
            var (nx, ny) = Hex.Center(nq, nr);
            best = MathF.Max(best, Share(l, (nx + wx) / 2, (ny + wy) / 2, h, (q, r, cell)).R / 255f);
        }
        return _edgeLit[key] = best;
    }

    byte _hide; int _hq, _hr, _hl, _hdir;
    void Hides(byte kind, int q = 0, int r = 0, int level = 0, int dir = 0) { _hide = kind; _hq = q; _hr = r; _hl = level; _hdir = dir; }
    void PutAt(int level, float y, int phase = DrawOrder.Standing) { _recLevel = level; _recY = y; _recPhase = phase; }
    void Put(Texture2D shape, Vector2 at, Rectangle? part, Color shade) => _rec.Add(new ReachDraw(shape, at, part, shade, null, DrawOrder.Key(_recLevel, _recPhase, _recY, _rec.Count), _hide, _hq, _hr, _hl, _hdir));
    void Put(WallPiece piece, int level, float y, Vector4? blend = null) => _rec.Add(new ReachDraw(null, default, null, default, piece, DrawOrder.Key(level, DrawOrder.Standing, y, _rec.Count), _hide, _hq, _hr, _hl, _hdir, -1, blend));

    /// <summary>A baked light picture is this many world (screen-space) pixels each way from the light, at half size.</summary>
    const int BakeLeft = 96, BakeUp = 52, BakeW = 192, BakeH = 112;
    /// <summary>Where the light itself is in its baked picture, in that picture's pixels.</summary>
    public static readonly Vector2 LightSpot = new(BakeLeft / 2f, BakeUp / 2f);
    /// <summary>A light's pool reaches this far, in world (screen-space) pixels.</summary>
    public const float LightRadius = 78f;
    RenderTarget2D? _bakeMask;

    /// <summary>
    /// A light's whole contribution as one small picture: its warm pool, already cut by what the
    /// light cannot reach (ground, blocks, walls and floors stand in its way; white where it
    /// reaches, dark where it does not). Painted once and kept until the light moves or the world
    /// round it changes, so a lit base costs one picture per torch per frame and no more.
    /// Draw it with its <see cref="LightSpot"/> on the light, at twice the zoom. Changes the render target.
    /// </summary>
    /// <summary>How many out-of-date light pictures may still be repainted this frame.</summary>
    int _bakesLeft;
    public int Bakes, Worked;
    const int BakesPerFrame = 2;

    public Texture2D? LightTexture(SpriteBatch sb, LightSource l, int carried, BlendState multiply)
    {
        // The light to the nearest two pixels and fifth of a level: a carried one is worked out afresh only as it moves.
        var at = ((int)MathF.Round(l.X / 2f), (int)MathF.Round(l.Y / 2f), (int)MathF.Round(l.Z * 5f));
        // A carried light keeps one picture of its own, repainted as it goes; a fixed one is known by where it is.
        var key = l.Carried ? (int.MinValue, carried, 0) : at;
        var view = l.View;
        l = l with { X = at.Item1 * 2f, Y = at.Item2 * 2f, Z = at.Item3 / 5f };
        // What is shown round this light: the underground view as a whole (it decides what is in the picture at all),
        // and whatever the indoor lens or a deck overhead leaves out near it (that only decides what is skipped when painting).
        var (nearQ, nearR) = Hex.FromPixel(l.X, l.Y);
        int space = _under.IsUnderground ? _under.Stamp : _under.Ghost.Count > 0 ? -2 - _under.Stamp : -1;
        int hidden = _under.HiddenNear(nearQ, nearR, LightReach + 2);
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
        bool listGood = kept.Listed && kept.Edits == _world.Edits.Version && kept.Space == space && kept.At == at && kept.Tint == l.Tint;
        bool have = kept.Baked != null;
        if (have && listGood && kept.Hidden == hidden) return kept.Baked!;
        // When the world changes (a block placed, a roof hidden or shown as you step in or out) every
        // light's picture is out of date at once. Repainting them all on one frame is a hitch, so only
        // a few are done each frame; the rest show their old picture for the few frames until their turn.
        // One with no picture yet waits its turn too, unlit (null): or dusk falling on a base full of
        // torches painted every one of them in the same frame (Miller, 0.2.4: frame drops going into night).
        if (!l.Carried && _bakesLeft <= 0 && (!have || kept.At == at)) return have ? kept.Baked : null;
        // A carried lantern's shadows are worked out afresh as it moves, but not on two frames running: the
        // picture glides with the light meanwhile, and the lines of sight cost half as much while you walk.
        if (l.Carried && have && kept.Listed && kept.Edits == _world.Edits.Version && kept.Space == space && kept.Hidden == hidden && _drawFrame - kept.WorkedAt < 2) return kept.Baked!;
        _bakesLeft--;
        Bakes++;
        if (!listGood)
        {
            kept.Edits = _world.Edits.Version; kept.Space = space; kept.At = at;
            kept.List.Clear();
            kept.Fans.Clear();
            _rec = kept.List;
            _recFans = kept.Fans;
            _cornerLit.Clear();
            _edgeLit.Clear();
            Hides(0);
            WorkOutReach(l);
            kept.List.Sort(static (a, b) => a.Key.CompareTo(b.Key));
            kept.Listed = true;
            kept.WorkedAt = _drawFrame;
            Worked++;
        }
        kept.Hidden = hidden;
        var _recList = kept.List;
        var gd = sb.GraphicsDevice;
        _bakeMask ??= new RenderTarget2D(gd, BakeW / 2, BakeH / 2);
        kept.Baked ??= new RenderTarget2D(gd, BakeW / 2, BakeH / 2);
        kept.Tint = l.Tint;
        // Where the light is in the world's own screen space, whatever the camera is doing.
        var spot = Vector2.Transform(view, Matrix.Invert(CameraMatrix()));
        var mid = new Vector2(_art.Light.Width / 2f, _art.Light.Height / 2f);

        gd.SetRenderTarget(_bakeMask);
        gd.Clear(Color.White);
        var toMask = Matrix.CreateTranslation(BakeLeft - spot.X, BakeUp - spot.Y, 0) * Matrix.CreateScale(0.5f, 0.5f, 1);
        // In the world's own order. The tops of a level come together in it (they lie on the floor): those are drawn
        // as blended triangles in one go, between two runs of ordinary pictures.
        bool batching = false;
        _fanCount = 0;
        foreach (var d in _recList)
        {
            if (d.Hide != 0 && HiddenNow(d)) continue;
            if (d.Fan >= 0)
            {
                if (batching) { sb.End(); batching = false; }
                AddFan(kept.Fans[d.Fan]);
                continue;
            }
            if (!batching) { DrawFans(gd, toMask); sb.Begin(samplerState: SamplerState.LinearClamp, transformMatrix: toMask); batching = true; }
            if (d.Wall is { } wall) DrawWallPiece(_paint.Direct(sb), wall, shape: true, blend: d.Blend);
            else sb.Draw(d.Shape, d.At, d.Part, d.Shade);
        }
        if (batching) sb.End(); else DrawFans(gd, toMask);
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
        var (pool, heart) = l.Tint switch
        {
            LightTint.Arcane => (new Color(150, 60, 255), new Color(205, 140, 255)),
            LightTint.Aether => (new Color(60, 130, 255) * 0.8f, new Color(150, 205, 255) * 0.8f),   // gentle: a little dimmer
            _ => (new Color(255, 196, 120), new Color(255, 230, 180)),
        };
        sb.Draw(_art.Light, LightSpot + new Vector2(0, r * 0.1f), null, pool * 0.95f, 0f, mid, new Vector2(r * 2.4f / _art.Light.Width, r * 1.2f / _art.Light.Height), SpriteEffects.None, 0f);
        sb.Draw(_art.Light, LightSpot, null, heart * 0.5f, 0f, mid, r * 0.4f * 2f / _art.Light.Width, SpriteEffects.None, 0f);
        sb.End();
        sb.Begin(blendState: multiply, samplerState: SamplerState.PointClamp);
        sb.Draw(_bakeMask, Vector2.Zero, Color.White);
        sb.End();
        return kept.Baked;
    }


    /// <summary>What an unlit face still gets of a light: a little, so shade reads as shade and not as a hole.</summary>
    const float ShadeFloor = 0.1f;
    static readonly (float X, float Y)[] Spread = { (0, 0), (6, 0), (-6, 0), (3, 5.2f), (-3, 5.2f), (3, -5.2f), (-3, -5.2f) };

    /// <summary>How much of a patch round a point the light reaches, as a grey: tested at seven spots, so shade comes on by degrees.</summary>
    Color Share(LightSource l, float x, float y, float h, (int Q, int R, int Level) skip)
    {
        // Outside the picture kept for this light (and a hex over), nothing of it shows: no lines of sight are spent on it.
        var off = Iso.ToScreen(x - l.X, y - l.Y);
        float up = (h - l.Z) * Art.LevelPx;
        if (MathF.Abs(off.X) > BakeLeft + Iso.HexW || off.Y - up < -BakeUp - Iso.HexH - Art.LevelPx || off.Y - up > BakeH - BakeUp + Iso.HexH + Art.LevelPx)
            return new Color(ShadeFloor, ShadeFloor, ShadeFloor, 1f);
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
        for (int dir = 0; dir < 8; dir++)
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
        if (_world.Edits.WallCount > 0)
            for (int q = lq - LightReach; q <= lq + LightReach; q++)
                for (int r = lr - LightReach; r <= lr + LightReach; r++)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
                    {
                        var (dq, dr) = Hex.Lines[dir];
                        if (!_under.Shows((q, r, level)) && !_under.Shows((q + dq, r + dr, level))) continue;
                        Hides(1, q, r, level, dir);   // left out indoors, it is skipped when the picture is painted
                        var (ax, ay) = Hex.Center(q, r);
                        var (bx, by) = Hex.LineEnd(q, r, dir);
                        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
                        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
                        int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
                        for (int i = 0; i < 4; i++)
                        {
                            int trim = 0;
                            // An east or west half (0.3.1) ends between hexes, where no block can stand.
                            if ((i == 0 && _world.Edits.BlockAt(q, r, level).IsSolid()) || (i == 3 && dir < Hex.East && _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid()))
                                continue;
                            float t = (i + 0.5f) / 4f, mx = ax + (bx - ax) * t, my = ay + (by - ay) * t;
                            // The side that shows is the south one; a wall seen end on shows whichever side the light is on.
                            float ox = dir == 2 ? (l.X < mx ? -6f : 6f) : 0f, oy = dir == 2 ? 0f : 6f;
                            var kindHere = _world.Edits.WallKindAt(q, r, dir, level);
                            // A solid wall seen from the side is part of its plane: lit at the four corners of this quarter and blended between.
                            Vector4? blend = null;
                            if (dir != 2 && (kindHere.IsPlankWall() || kindHere.IsStone()))
                            {
                                float len = MathF.Sqrt((bx - ax) * (bx - ax) + (by - ay) * (by - ay)), ux = (bx - ax) / len, uy = (by - ay) / len;
                                bool under = _world.Edits.HasWall(q, r, dir, level - 1);
                                float t0 = i / 4f, t1 = (i + 1) / 4f;
                                float x0 = ax + (bx - ax) * t0, y0 = ay + (by - ay) * t0, x1 = ax + (bx - ax) * t1, y1 = ay + (by - ay) * t1;
                                blend = new Vector4(WallLit(l, x0, y0, ux, uy, dir, level, under, true), WallLit(l, x1, y1, ux, uy, dir, level, under, true),
                                    WallLit(l, x0, y0, ux, uy, dir, level + 1, true, covered), WallLit(l, x1, y1, ux, uy, dir, level + 1, true, covered));
                            }
                            var piece = new WallPiece(foot, dir, i, blend != null ? Color.White : Share(l, mx + ox, my + oy, level + 0.5f, none), float.MinValue, covered, Fence: kindHere.IsFence(), Wood: kindHere.Wood(), Window: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.WoodWindowFrame, Stone: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.StoneWall, Trim: trim, Marble: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.MarbleWall, Oath: _world.Edits.WallKindAt(q, r, dir, level).Oath(), Basalt: _world.Edits.WallKindAt(q, r, dir, level) == WallKind.BasaltWall);
                            Put(piece, level, h + dh * (i + 0.5f) / 4f, blend);
                        }
                    }
        Hides(0);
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
                Put(piece, door.Level, Iso.Depth(mx, my));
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
                        // A platform: lit across its top, by whatever reaches it from above. (Skipped in painting while it is the deck hidden over your head.)
                        {
                            Hides(3, q, r, level);
                            // Its top is part of the surface of its plane; its edge, hanging under it, takes the top's light.
                            PutTop(l, new Vector2(c.X, c.Y - level * Art.LevelPx), q, r, level, d);
                            var deckFan = _recFans[^1];
                            PutAt(level - 1, d + 0.99f);
                            Put(_art.ShapeOf(_art.PlatformEdge), new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2), null, Grey((deckFan.C3 + deckFan.C4 + deckFan.C5) / 3f));
                            Hides(0);
                        }
                        return;
                    }
                    if (!blocks[i].Value.IsSolid()) return;
                    Hides(2, q, r, level);   // one left out indoors is skipped when the picture is painted
                    // Part of its stack: its sides are lit at its foot and its top edge (shared with the blocks under and over it)
                    // and blended between; its top is as lit as its top edge, or as the light falling on it from above.
                    float low = StackLit(l, q, r, level), high = StackLit(l, q, r, level + 1);
                    float onTop = _world.IsSolid(q, r, level + 1) ? high : MathF.Max(high, Share(l, wx, wy, level + 1.1f, none).R / 255f);
                    var (walls, top) = _art.SolidBlockLook(blocks[i].Value);
                    float topY = c.Y - (level + 1) * Art.LevelPx;
                    PutAt(level, d);
                    var side = _art.ShapeOf(walls);
                    const int Bands = 4;
                    for (int band = 0; band < Bands; band++)
                    {
                        int y0 = side.Height * band / Bands, y1 = side.Height * (band + 1) / Bands;
                        Put(side, new Vector2(c.X - Art.LogW / 2, topY + y0), new Rectangle(0, y0, side.Width, y1 - y0), Grey(MathHelper.Lerp(high, low, (band + 0.5f) / Bands)));
                    }
                    Put(_art.ShapeOf(top), new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), null, Grey(onTop));
                    Hides(0);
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
                        PutAt(level, d);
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
                        PutTop(l, new Vector2(c.X, c.Y - (level + 1) * Art.LevelPx), q, r, level + 1, d);
                    }
                }
                while (bi < blocks.Count) Block(bi++);
                // Oak Floor with nothing under it: its boards are lit by what reaches them from above, and they cover the
                // walls that stand under them (or those would show through the floor as shapes of light and dark).
                for (int n = 0; n < looseBoards.Count; n++)
                {
                    int lv = looseBoards[n];
                    if (ItemUse.FloorHeld(_world, q, r, lv)) continue;
                    if (!_under.Shows((q, r, lv))) continue;
                    Hides(3, q, r, lv);
                    PutTop(l, new Vector2(c.X, c.Y - lv * Art.LevelPx), q, r, lv, d, _world.Edits.BoardsAt(q, r, lv));
                    Hides(0);
                }
            }
        }
    }
}
