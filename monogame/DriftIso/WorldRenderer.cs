using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.Sim;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>One player as the renderer needs to see them this frame.</summary>
public readonly record struct PlayerVisual(Vector2 WorldPos, PlayerState State, Color Tint, string Name, float Swing = -1f, ItemId SwingItem = ItemId.None, ItemId Held = ItemId.None);

/// <summary>
/// Draws the Drift in a 3/4 hex view: a sky gradient, a cloud sea far below,
/// the islands as flat-top hex blocks showing their three front sides
/// (south-west, south, south-east), and the players and trees, all in
/// back-to-front order.
///
/// Ordering: hexes are drawn one half row at a time (Iso.HalfRowOf), back to front.
/// Each player is slotted in just after the half row of the hex they stand in,
/// so nearer cliff faces and tiles correctly hide players behind or below
/// them, including someone falling off the far side of an island.
/// </summary>
public sealed class WorldRenderer
{
    public const int ViewW = 640, ViewH = 360;
    const int FaceMargin = 8;      // extra half rows above the view, for cliff faces hanging into it
    const int TallMargin = 12;     // extra half rows below the view, for trees reaching up into it

    readonly IslandWorld _world;
    readonly TerrainCache _tiles;
    readonly Art _art;
    readonly PixelFont _font;
    // Things that stand up off the ground (players, trees), sorted into the tile order.
    readonly List<Actor> _actors = new();
    readonly List<(Vector2 Screen, float Depth, float Z, int Slot)> _playerScreens = new();

    readonly record struct Actor(int Slot, float Depth, PlayerVisual? Player, Tree? Tree, (int X, int Y)? Sapling = null, Drop? Drop = null, WallPiece? Wall = null);

    /// <summary>A quarter of a wall section (0 is nearest its home hex), cut up so players sort in front of or behind each part.</summary>
    readonly record struct WallPiece(Vector2 Foot, int Dir, int Quarter, Color Color, float ClipTop = float.MinValue, bool Covered = false);

    /// <summary>A wall that would be built: from a cell, toward a neighbour direction (0 to 5), so many steps. Drawn see-through.</summary>
    public (int Q, int R, int Level, int Dir, int Length, Color Color)? GhostWall;
    /// <summary>A cell to mark (where a wall starts, or would): outlined in this colour.</summary>
    public (int Q, int R, int Level, Color Color)? Marker;
    /// <summary>Should PickFace offer wall sections? Only while holding something that acts on them.</summary>
    public bool PickWalls;

    /// <summary>Trees that were just hit, and until when they shake (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int), double>? ShakeUntil;
    public double Now;
    /// <summary>The tile the local player is aiming at, outlined in this colour.</summary>
    /// <summary>The selected face, outlined; with Ghost, a see-through log shows where a block would go.</summary>
    public (Pick Pick, Color Color, bool Ghost)? Target;
    /// <summary>With Target: also outline the whole block it belongs to (in yellow), as for a face under the mouse.</summary>
    public bool TargetBlock;
    /// <summary>
    /// Is the local player underground this frame (under a roof, or with ground between them
    /// and the camera)? Then the lens is on, and only what they can see should be selectable.
    /// </summary>
    public bool Underground { get; private set; }
    /// <summary>A tree to outline (the one an axe would chop), by its hex, and in what colour.</summary>
    public (int Q, int R, Color Color)? TreeTarget;
    static readonly Color BlockYellow = new(255, 226, 60);
    /// <summary>How strongly the black rim around each level patch of ground is drawn.</summary>
    const float RimAlpha = 0.8f;
    /// <summary>How much shows of a see-through cell while it is the one selected.</summary>
    const float HotAlpha = 0.5f;
    /// <summary>Which block the ghost preview shows.</summary>
    public BlockKind GhostKind = BlockKind.OakLog;
    readonly List<Vector2> _lights = new();
    readonly List<Vector2> _glows = new();
    /// <summary>Cells of ground just hit with a tool, and until when they jolt (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int, int), double>? GroundHitUntil;

    /// <summary>
    /// The local player (world position and height). Ground between them and
    /// the camera is drawn see-through, so they can be seen underground and
    /// behind cliffs.
    /// </summary>
    public (float X, float Y, float Z)? Viewer;
    /// <summary>Ground cells drawn see-through this frame, and the columns that have any.</summary>
    readonly HashSet<(int, int, int)> _ghost = new();
    readonly HashSet<(int, int)> _ghostCols = new();
    /// <summary>
    /// How much shows of a see-through cell: the ones right against the space
    /// you're in (its near wall and roof) enough to tell what they are, the
    /// rest of what's in the way only faintly.
    /// </summary>
    const float ShellAlpha = 0.28f, GhostAlpha = 0.10f;
    /// <summary>See-through cells that touch the open space around the player.</summary>
    readonly HashSet<(int, int, int)> _shell = new();
    readonly HashSet<(int, int, int)> _caveShell = new();
    /// <summary>Shell cells that are only roof (over the space, not beside it): just their tops are drawn, so they don't veil the far wall.</summary>
    readonly HashSet<(int, int, int)> _roofOnly = new();
    /// <summary>What shows where a ghosted cell is cut away from solid ground behind or under it.</summary>
    static readonly Color CutColor = new(9, 9, 13);

    /// <summary>
    /// The level that is drawn at full brightness; each level below it is 10%
    /// darker. It follows the local player down, so the ground around them
    /// keeps the same clear steps of shade however deep they are.
    /// </summary>
    public float ShadeRef = 2f;

    /// <summary>Is this cell of ground drawn see-through this frame?</summary>
    public bool IsGhost(int q, int r, int level) => _ghost.Contains((q, r, level));

    void BuildGhosts(IReadOnlyList<PlayerVisual> players)
    {
        _ghost.Clear();
        _ghostCols.Clear();
        _shell.Clear();
        Underground = false;
        _solidBefore = int.MinValue;
        // Everyone else: just enough to see them where they stand.
        foreach (var other in players)
            if (other.State.Mode == PlayerMode.Walking) Uncover(other.WorldPos.X, other.WorldPos.Y, other.State.Z);
        if (Viewer is not { } v) return;
        var (pq, pr) = Hex.FromPixel(v.X, v.Y);
        int floor = _world.FloorBelowAtPixel(v.X, v.Y, v.Z + 0.01f);
        int zi = floor == IslandWorld.NoGround ? (int)MathF.Floor(v.Z) : floor;

        // On the surface nothing more is cut than what covers a body, however close a hill in front is.
        // Underground means under a roof, or down a pit: walled in two levels high on at least five sides.
        int walls = 0;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (_world.GroundAt(pq + dq, pr + dr, zi) && _world.GroundAt(pq + dq, pr + dr, zi + 1)) walls++;
        Underground = Roofed(pq, pr, zi) || walls >= 5;
        Uncover(v.X, v.Y, v.Z);
        if (Underground)
        {

            // The space they're in, worked out again only when they change cell or the world changes.
            var key = (pq, pr, zi, _world.Edits.Version);
            if (key != _caveKey)
            {
                _caveKey = key;
                FindCave(pq, pr, zi);
            }
            // Nothing to the north of them (further from the camera) is ever cut: what's in the way of
            // digging on that way has to be plain to see. Only what's level with them or nearer goes.
            _keepBefore = _solidBefore = Iso.HalfRowOf(pq, pr);
            foreach (var (q, r, level) in _cave) Add(q, r, level);
            foreach (var cell in _caveShell) _shell.Add(cell);
            // And a lens around them as well.
            Lens(v.X, v.Y, _keepBefore, zi);
            _keepBefore = int.MinValue;
        }
        // Out of any cave (a pit, behind a cliff): what's see-through right beside or over them counts too.
        for (int i = -1; i < 6; i++)
            for (int level = zi; level <= zi + 2; level++)
            {
                var cell = (pq + (i < 0 ? 0 : Hex.Neighbors[i].Dq), pr + (i < 0 ? 0 : Hex.Neighbors[i].Dr), level);
                if (_ghost.Contains(cell)) _shell.Add(cell);
            }
    }

    (int, int, int, int) _caveKey = (int.MinValue, 0, 0, 0);
    /// <summary>The ground that hides the roofed space the local player is in (see FindCave).</summary>
    readonly HashSet<(int, int, int)> _cave = new();
    readonly HashSet<(int, int, int)> _caveSeen = new();
    readonly Queue<(int, int, int)> _caveQueue = new();

    /// <summary>Is this cell open with ground somewhere over it? That's what counts as underground.</summary>
    bool Roofed(int q, int r, int level)
    {
        if (_world.IsSolid(q, r, level)) return false;
        var col = _tiles.Span(q, r);
        for (int above = Math.Max(level + 1, col.Lo); above < col.Hi; above++)
            if (_tiles.GroundAt(col, q, r, above)) return true;
        return false;
    }

    /// <summary>
    /// Finds the roofed open space connected to the player (their own cell and
    /// the ones around it, then on through tunnels and rooms out to the view
    /// radius), and collects every cell of ground that hides any of it from the
    /// camera: its roof, and whatever stands across the line of sight in the
    /// rows in front. Out in the open nothing is roofed, so nothing is collected.
    /// </summary>
    void FindCave(int pq, int pr, int zi)
    {
        _cave.Clear();
        _caveShell.Clear();
        _caveSeen.Clear();
        _caveQueue.Clear();
        void Visit(int q, int r, int level)
        {
            if (Hex.Distance(q, r, pq, pr) > SimConfig.ViewRadius || level < zi - 6 || level > zi + 8) return;
            if (_caveSeen.Count >= 1500 || !Roofed(q, r, level) || !_caveSeen.Add((q, r, level))) return;
            _caveQueue.Enqueue((q, r, level));
        }
        for (int i = -1; i < 6; i++)
            for (int up = 0; up <= 1; up++)
                Visit(pq + (i < 0 ? 0 : Hex.Neighbors[i].Dq), pr + (i < 0 ? 0 : Hex.Neighbors[i].Dr), zi + up);

        while (_caveQueue.Count > 0)
        {
            var (q, r, level) = _caveQueue.Dequeue();
            foreach (var (dq, dr) in Hex.Neighbors) Visit(q + dq, r + dr, level);
            Visit(q, r, level + 1);
            Visit(q, r, level - 1);

            // What covers this cell on screen: in its own column the cells over it and, further
            // toward the camera, those a bit over a level higher per hex; and the same in the
            // columns either side, whose hexes overlap this one's corners.
            for (int dc = -1; dc <= 1; dc++)
            {
                int cq = q + dc, first = r + (dc < 0 ? 1 : 0);
                float reach = dc == 0 ? 26f : 20f;
                for (int k = 0; k < 40; k++)
                {
                    int cr = first + k;
                    float dy = Iso.HexH * (cr - r) + Iso.HalfRow * dc;   // how far down the screen its centre is
                    int from = dy == 0 ? 1 : (int)MathF.Floor((dy - reach) / Art.LevelPx) + 1;
                    int to = (int)MathF.Floor((dy + reach) / Art.LevelPx);
                    if (level + from >= IslandWorld.MaxLevel) break;
                    var col = _tiles.Span(cq, cr);
                    for (int l = Math.Max(col.Lo, level + from); l < col.Hi && l <= level + to; l++)
                        if (_tiles.GroundAt(col, cq, cr, l)) _cave.Add((cq, cr, l));
                }
            }
        }

        // The hiding cells that touch the space itself: its near walls and its roof.
        foreach (var (q, r, level) in _caveSeen)
        {
            foreach (var (dq, dr) in Hex.Neighbors)
                if (_cave.Contains((q + dq, r + dr, level))) _caveShell.Add((q + dq, r + dr, level));
            if (_cave.Contains((q, r, level + 1))) _caveShell.Add((q, r, level + 1));
        }
        _roofOnly.Clear();
        foreach (var (q, r, level) in _caveShell)
        {
            bool beside = false;
            foreach (var (dq, dr) in Hex.Neighbors)
                if (_caveSeen.Contains((q + dq, r + dr, level))) { beside = true; break; }
            if (!beside) _roofOnly.Add((q, r, level));
        }
    }

    /// <summary>Radius of the underground lens, in screen pixels before zoom: about two hexes.</summary>
    public const float LensRadius = 64f;

    /// <summary>
    /// A circle on screen around the player in which the ground is cut down to
    /// a floor plan of their level: in front of them everything at or above
    /// their feet goes, and beside and behind them everything from two levels
    /// up (the roof), so the walls of the space they're in stay standing.
    /// </summary>
    void Lens(float x, float y, int ph, int zi)
    {
        var c = Iso.ToScreen(x, y) - new Vector2(0, zi * Art.LevelPx + 8);
        const float R = LensRadius;
        int qFrom = (int)MathF.Ceiling((c.X - R) / Iso.ColW), qTo = (int)MathF.Floor((c.X + R) / Iso.ColW);
        for (int q = qFrom; q <= qTo; q++)
        {
            float dx = q * Iso.ColW - c.X;
            // Hexes of this column whose cells could reach the circle, whatever their level.
            int rFrom = (int)MathF.Floor((c.Y - R + (zi - 8) * Art.LevelPx - Iso.HalfRow * q) / Iso.HexH);
            int rTo = (int)MathF.Ceiling((c.Y + R + (IslandWorld.MaxLevel + 1) * Art.LevelPx - Iso.HalfRow * q) / Iso.HexH);
            for (int r = rFrom; r <= rTo; r++)
            {
                var col = _tiles.Span(q, r);
                if (!col.Any) continue;
                float cy = Iso.HexH * r + Iso.HalfRow * q;
                int lo = Iso.HalfRowOf(q, r) > ph ? zi : zi + 2;
                for (int level = Math.Max(col.Lo, lo); level < col.Hi; level++)
                {
                    float dy = cy - (level + 0.5f) * Art.LevelPx - c.Y;
                    if (dx * dx + dy * dy <= R * R && _tiles.GroundAt(col, q, r, level)) Add(q, r, level);
                }
            }
        }
    }

    /// <summary>
    /// Underground: the local player's half row. Ground north of it is drawn whole, its sides
    /// shown as they are even where a see-through cell stands against them (no black cut).
    /// </summary>
    int _solidBefore = int.MinValue;

    /// <summary>While set, cells in half rows before this one (north of the local player) are not made see-through.</summary>
    int _keepBefore = int.MinValue;

    void Add(int q, int r, int level)
    {
        if (Iso.HalfRowOf(q, r) < _keepBefore) return;
        if (_ghost.Add((q, r, level))) _ghostCols.Add((q, r));
    }

    /// <summary>Marks see-through whatever ground, in any hex in front, actually covers a player's body.</summary>
    bool Uncover(float x, float y, float z)
    {
        bool any = false;
        var (pq, pr) = Hex.FromPixel(x, y);
        int ph = Iso.HalfRowOf(pq, pr);
        var feet = Iso.ToScreen(x, y) - new Vector2(0, z * Art.LevelPx);
        int qMid = (int)MathF.Round(feet.X / Iso.ColW);
        for (int q = qMid - 1; q <= qMid + 1; q++)
        {
            if (MathF.Abs(q * Iso.ColW - feet.X) >= Iso.HexW / 2 + 2) continue;
            int first = (int)MathF.Floor((ph - q) / 2f) + 1;   // the first hex of this column in a later half row
            for (int k = 0; k < 30; k++)
            {
                int r = first + k;
                float cy = Iso.HexH * r + Iso.HalfRow * q;
                int from = (int)MathF.Floor((cy - feet.Y - 4) / Art.LevelPx), to = (int)MathF.Ceiling((cy - feet.Y + 44) / Art.LevelPx) - 1;
                if (from >= IslandWorld.MaxLevel) break;
                var col = _tiles.Span(q, r);
                for (int level = Math.Max(col.Lo, from); level < col.Hi && level <= to; level++)
                    if (level + 1 > z + 0.01f && _tiles.GroundAt(col, q, r, level)) { Add(q, r, level); any = true; }
            }
        }
        return any;
    }

    public Vector2 Camera;   // iso screen position at the centre of the view
    public float Zoom = 1f;
    public int TilesDrawn { get; private set; }

    public WorldRenderer(IslandWorld world, Art art, PixelFont font)
    {
        _world = world;
        _tiles = new TerrainCache(world);
        _art = art;
        _font = font;
    }

    public TerrainCache Tiles => _tiles;
    /// <summary>Lantern positions from the last Draw, in view pixels.</summary>
    public IReadOnlyList<Vector2> Lights => _lights;
    /// <summary>Small glows from the last Draw (Incendium showing in the rock), in view pixels.</summary>
    public IReadOnlyList<Vector2> Glows => _glows;

    Matrix CameraMatrix(float parallax = 1f)
    {
        var cam = Camera * parallax;
        if (Zoom >= 1f) cam = new Vector2(MathF.Round(cam.X * Zoom) / Zoom, MathF.Round(cam.Y * Zoom) / Zoom); // keep pixels crisp
        return Matrix.CreateTranslation(-cam.X, -cam.Y, 0) * Matrix.CreateScale(Zoom, Zoom, 1) * Matrix.CreateTranslation(ViewW / 2f, ViewH / 2f, 0);
    }

    public Vector2 WorldToView(Vector2 screen) => Vector2.Transform(screen, CameraMatrix());

    public void DrawSky(SpriteBatch sb, float brightness, double time)
    {
        var dayTop = new Color(84, 140, 210); var dayBottom = new Color(196, 220, 240);
        var nightTop = new Color(4, 5, 12); var nightBottom = new Color(16, 20, 36);
        var top = Color.Lerp(nightTop, dayTop, brightness);
        var bottom = Color.Lerp(nightBottom, dayBottom, brightness);

        sb.Begin(samplerState: SamplerState.PointClamp);
        for (int y = 0; y < ViewH; y += 4)
            sb.Draw(_art.Pixel, new Rectangle(0, y, ViewW, 4), Color.Lerp(top, bottom, y / (float)ViewH));
        sb.End();

        // The cloud sea, far below the islands: two layers that move slower
        // than the camera, which sells the height.
        DrawCloudLayer(sb, parallax: 0.35f, cell: new Vector2(150, 70), drift: 4f, time, Color.Lerp(new Color(30, 34, 52), new Color(170, 190, 215), brightness) * 0.9f, salt: 1, scale: 1.4f);
        DrawCloudLayer(sb, parallax: 0.6f, cell: new Vector2(190, 90), drift: 9f, time, Color.Lerp(new Color(40, 44, 64), new Color(230, 238, 248), brightness), salt: 2, scale: 1.8f);
    }

    void DrawCloudLayer(SpriteBatch sb, float parallax, Vector2 cell, float drift, double time, Color color, int salt, float scale)
    {
        var m = CameraMatrix(parallax);
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
        float shift = (float)(time * drift % 100000);
        float halfW = ViewW / 2f / Zoom + 200, halfH = ViewH / 2f / Zoom + 100;
        var c = Camera * parallax;
        int x0 = (int)MathF.Floor((c.X - halfW - shift) / cell.X), x1 = (int)MathF.Ceiling((c.X + halfW - shift) / cell.X);
        int y0 = (int)MathF.Floor((c.Y - halfH) / cell.Y), y1 = (int)MathF.Ceiling((c.Y + halfH) / cell.Y);
        for (int cy = y0; cy <= y1; cy++)
            for (int cx = x0; cx <= x1; cx++)
            {
                if (Hash.Unit(salt, cx, cy, 40) < 0.25f) continue;
                float ox = Hash.Unit(salt, cx, cy, 41) * cell.X, oy = Hash.Unit(salt, cx, cy, 42) * cell.Y;
                float s = scale * (0.7f + Hash.Unit(salt, cx, cy, 43) * 0.8f);
                var pos = new Vector2(cx * cell.X + ox + shift, cy * cell.Y + oy);
                pos = new Vector2(MathF.Round(pos.X), MathF.Round(pos.Y));
                sb.Draw(_art.Cloud, pos, null, color, 0, new Vector2(48, 22), s, SpriteEffects.None, 0);
            }
        sb.End();
    }

    /// <summary>Draws islands and players. <paramref name="darkness"/> 0..1 decides whether lanterns show.</summary>
    public void DrawWorld(SpriteBatch sb, IReadOnlyList<PlayerVisual> players, float darkness)
    {
        var m = CameraMatrix();
        float halfW = ViewW / 2f / Zoom, halfH = ViewH / 2f / Zoom;
        float left = Camera.X - halfW, right = Camera.X + halfW, top = Camera.Y - halfH, bottom = Camera.Y + halfH;

        // Visible half rows, and the columns whose hexes can show in view.
        int dMin = (int)MathF.Floor(top / Iso.HalfRow) - 2 - FaceMargin;
        int dMax = (int)MathF.Ceiling(bottom / Iso.HalfRow) + 2 + TallMargin;
        int qMin = (int)MathF.Floor((left - Iso.HexW) / Iso.ColW), qMax = (int)MathF.Ceiling((right + Iso.HexW) / Iso.ColW);

        BuildGhosts(players);
        _actors.Clear();
        _rearWalls.Clear();
        _playerScreens.Clear();
        foreach (var p in players)
        {
            float depth = Iso.Depth(p.WorldPos.X, p.WorldPos.Y);
            int slot = Math.Clamp(SlotAt(p.WorldPos.X, p.WorldPos.Y, p.State.Mode == PlayerMode.Walking ? p.State.Z : null), dMin - 1, dMax + 1);
            _actors.Add(new Actor(slot, depth, p, null));
            if (p.State.Mode == PlayerMode.Walking)
                _playerScreens.Add((Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx), depth, p.State.Z, slot));
        }
        foreach (var drop in _world.Drops.All)
        {
            float depth = Iso.Depth(drop.X, drop.Y);
            if (depth < dMin - 1 || depth > dMax + 1) continue;
            _actors.Add(new Actor(Math.Clamp(SlotAt(drop.X, drop.Y, drop.Z), dMin - 1, dMax + 1), depth, null, null, null, drop));
        }
        for (int d = dMin; d <= dMax; d++)
        {
            for (int tx = qMin; tx <= qMax; tx++)
            {
                if (((d - tx) & 1) != 0) continue;
                int ty = (d - tx) >> 1;
                if (_tiles.TreeAt(tx, ty) is { } tree)
                    _actors.Add(new Actor(d, Iso.Depth(tree.X, tree.Y), null, tree));
                else if (_world.Edits.HasSapling(tx, ty))
                    _actors.Add(new Actor(d, d, null, null, (tx, ty)));
                if (_world.Edits.WallCount > 0)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(tx, ty))
                    {
                        AddWall(tx, ty, dir, level, Tint(level + 1), 0f, dMin, dMax);
                        if (Target is { Pick: { IsWall: true } wp, Color: var wc } && wp.Q == tx && wp.R == ty && wp.WallDir == dir && wp.Level == level)
                            AddWall(tx, ty, dir, level, wc * 0.45f, 0.01f, dMin, dMax);
                    }
            }
        }
        if (GhostWall is { } gw)
        {
            var (gdq, gdr) = Hex.Neighbors[gw.Dir];
            for (int i = 0; i < gw.Length; i++)
            {
                var (hx, hy, hd) = WorldEdits.WallHome(gw.Q + gdq * i, gw.R + gdr * i, gw.Dir);
                AddWall(hx, hy, hd, gw.Level, gw.Color * 0.55f, 0.01f, dMin, dMax);
            }
        }
        _actors.Sort((a, b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Depth.CompareTo(b.Depth));
        _lights.Clear();
        _glows.Clear();

        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
        int next = 0;
        while (next < _actors.Count && _actors[next].Slot < dMin) DrawActor(sb, _actors[next++], darkness);

        int drawn = 0;
        for (int d = dMin; d <= dMax; d++)
        {
            // One half row of hexes: every other column, none of which overlap.
            for (int tx = qMin; tx <= qMax; tx++)
            {
                if (((d - tx) & 1) != 0) continue;
                int ty = (d - tx) >> 1;
                if (DrawTile(sb, tx, ty)) drawn++;
                if (Marker is { } mk && mk.Q == tx && mk.R == ty)
                {
                    bool onBlock = _world.Edits.BlockAt(mk.Q, mk.R, mk.Level).IsSolid();
                    var mc = Iso.HexCenter(tx, ty) - new Vector2(0, (mk.Level + (onBlock ? 1 : 0)) * Art.LevelPx);
                    if (onBlock) sb.Draw(_art.LogOutline, new Vector2(mc.X - Art.LogW / 2, mc.Y - Art.LogH / 2), mk.Color * 0.9f);
                    else sb.Draw(_art.TileOutline, new Vector2(mc.X - Iso.HexW / 2, mc.Y - Iso.HexH / 2), mk.Color * 0.8f);
                }
                if (Target is { Pick.IsWall: false } tg)
                {
                    var (gq, gr, gl) = tg.Pick.PlaceCell;
                    if (tg.Ghost && gq == tx && gr == ty) DrawLog(sb, Iso.HexCenter(tx, ty), gl, tg.Color * 0.55f, GhostKind);
                }
            }
            while (next < _actors.Count && _actors[next].Slot <= d) DrawActor(sb, _actors[next++], darkness);
        }
        while (next < _actors.Count) DrawActor(sb, _actors[next++], darkness);
        // The selection goes over everything, so it's never lost behind what stands in front.
        if (Target is { Pick.IsWall: false } sel) DrawOutline(sb, sel.Pick, sel.Color);
        sb.End();
        // ...except a player standing on or in front of the selected cell: they go back over its outline.
        if (Target is { Pick: { IsWall: false } cut })
        {
            var cc = Iso.HexCenter(cut.Q, cut.R) - new Vector2(0, (cut.Level + 1) * Art.LevelPx);
            Vector2 a = WorldToView(cc - new Vector2(Iso.HexW / 2 + 2, Iso.HexH / 2 + 18)), b = WorldToView(cc + new Vector2(Iso.HexW / 2 + 2, Iso.HexH / 2 + Art.LevelPx + 2));
            var clip = Rectangle.Intersect(new Rectangle((int)a.X, (int)a.Y, (int)MathF.Ceiling(b.X - a.X), (int)MathF.Ceiling(b.Y - a.Y)), sb.GraphicsDevice.Viewport.Bounds);
            int row = Iso.HalfRowOf(cut.Q, cut.R);
            bool any = false;
            foreach (var actor in _actors)
            {
                if (actor.Player is not { State.Mode: PlayerMode.Walking } pl || actor.Slot < row || clip.Width <= 0 || clip.Height <= 0) continue;
                if (!any)
                {
                    any = true;
                    sb.GraphicsDevice.ScissorRectangle = clip;
                    sb.Begin(samplerState: SamplerState.PointClamp, rasterizerState: ClipState, transformMatrix: m);
                }
                DrawPlayer(sb, pl, darkness, again: true);
            }
            if (any) sb.End();
        }

        // Names on top of everything, so they're readable behind cliffs and trees.
        sb.Begin(samplerState: SamplerState.PointClamp);
        foreach (var a in _actors)
        {
            if (a.Player is not { } p || p.State.Mode == PlayerMode.Falling || p.Name.Length == 0) continue;
            var v = WorldToView(Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx));
            int w = _font.Measure(p.Name);
            _font.Draw(sb, p.Name, new Vector2(MathF.Round(v.X - w / 2f), MathF.Round(v.Y - 34 * Zoom - 8)), Color.White * 0.9f);
        }
        sb.End();

        TilesDrawn = drawn;
        var (ctx, cty) = CameraTile;
        _tiles.Trim(ctx, cty, Zoom < 1f ? 4 : 3);
    }

    /// <summary>
    /// The face under a point on screen (view pixels), among the columns given:
    /// the top or a front wall of any cell of ground or of a log, or, just
    /// around a log's top, the side of it in that direction (so you can build
    /// out to any side). Whatever is drawn last (nearest the viewer) wins.
    /// Ground drawn faintly is skipped, so you point at what's behind it, unless
    /// <paramref name="pickGhosts"/> asks for it; the translucent cells right
    /// against the player's space can be pointed at like any other. Faces for which
    /// <paramref name="accept"/> says no are skipped.
    /// </summary>
    public Pick? PickFace(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept, bool pickGhosts = false)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        Pick? best = null;
        (int, int, int, int) bestKey = (int.MinValue, 0, 0, 0);
        const float L = Art.LevelPx;

        void Consider(Pick pick, (int, int, int, int) key)
        {
            if (key.CompareTo(bestKey) <= 0 || !accept(pick)) return;
            best = pick; bestKey = key;
        }
        // Ground as the mouse sees it: see-through cells aren't there.
        bool Has(TerrainCache.ColInfo col, int q, int r, int level) =>
            _tiles.GroundAt(col, q, r, level) && (pickGhosts || !_ghost.Contains((q, r, level)) || !Underground && _shell.Contains((q, r, level)));

        foreach (var (q, r) in columns)
        {
            var c = Iso.HexCenter(q, r);
            int h = Iso.HalfRowOf(q, r);
            float dx = p.X - c.X;
            var col = _tiles.Span(q, r);
            if (col.Any && MathF.Abs(dx) <= Iso.HexW / 2f)
            {
                // Which front side is under this x, and the hex that would stand in front of it.
                int side = dx < -Iso.HexW / 4f ? Hex.SouthWest : dx > Iso.HexW / 4f ? Hex.SouthEast : Hex.South;
                int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                var front = _tiles.Span(nq, nr);
                float edge = MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx));   // from a cell's top centre down to its side's top edge
                for (int level = col.Lo; level < col.Hi; level++)
                {
                    if (!Has(col, q, r, level)) continue;
                    float topY = c.Y - (level + 1) * L;
                    // Its front side here, if nothing stands in front of it.
                    if (p.Y >= topY + edge && p.Y < topY + edge + L && !Has(front, nq, nr, level))
                        Consider(new Pick(q, r, level, (sbyte)side), (h, q, level, 0));
                    // Its top, if nothing lies on it.
                    if (MathF.Abs(p.Y - topY) <= edge && !Has(col, q, r, level + 1))
                    {
                        // Ground showing around a log that stands on it means the side of that log.
                        if (_world.Edits.BlockAt(q, r, level + 1).IsSolid())
                            Consider(new Pick(q, r, level + 1, SideToward(dx, p.Y - topY)), (h, q, level + 1, 3));
                        else
                            Consider(new Pick(q, r, level), (h, q, level, 1));
                    }
                }
            }
            foreach (var (level, blockKind) in _world.Edits.BlocksIn(q, r))
            {
                if (blockKind is BlockKind.Rock or BlockKind.IncendiumNode)
                {
                    // Picked by its own small shape, with a pixel or two of slack.
                    var (sprite, _, at) = LoosePose(c, level, blockKind);
                    if (p.X >= at.X - 2 && p.X <= at.X + sprite.Width + 2 && p.Y >= at.Y - 2 && p.Y <= at.Y + sprite.Height + 1)
                        Consider(new Pick(q, r, level), (h, q, level, 5));
                    continue;
                }
                if (blockKind.IsTorch())
                {
                    // A torch is picked by its own small shape, foot to flame.
                    var (foot, lean) = TorchPose(c, level, blockKind, (q, r));
                    var tip = foot + TorchTip(lean);
                    if (p.X >= MathF.Min(foot.X, tip.X) - 4 && p.X <= MathF.Max(foot.X, tip.X) + 4 && p.Y >= tip.Y - 2 && p.Y <= foot.Y + 1)
                        Consider(new Pick(q, r, level), (h, q, level, 5));
                    continue;
                }
                float cy = c.Y - (level + 1) * L;   // centre of the log's top
                float dy = p.Y - cy;
                float hw = Art.LogW / 2f;
                float edge = MathF.Min(Art.LogH / 2f, hw - MathF.Abs(dx));
                // Front sides.
                if (MathF.Abs(dx) <= hw && dy >= edge && dy < edge + L)
                {
                    int side = dx < -hw / 2f ? Hex.SouthWest : dx > hw / 2f ? Hex.SouthEast : Hex.South;
                    Consider(new Pick(q, r, level, (sbyte)side), (h, q, level, 2));
                }
                // Top, and the ring around it: a full hex's worth of room to point at a side.
                if (MathF.Abs(dx) <= hw && MathF.Abs(dy) <= edge)
                    Consider(new Pick(q, r, level), (h, q, level, 4));
                else if (MathF.Abs(dx) <= Iso.HexW / 2f && MathF.Abs(dy) <= MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx)))
                    Consider(new Pick(q, r, level, SideToward(dx, dy)), (h, q, level, 3));
            }
            if (!PickWalls) continue;
            foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
            {
                // A wall's face: one level tall over the line from this hex's centre to the neighbour's.
                float footY = c.Y - level * L;
                if (dir == 2)
                {
                    // Running north it's seen end on: a thin strip up the screen.
                    if (MathF.Abs(dx) > Art.WallNorthW / 2f + 1 || p.Y > footY + 1 || p.Y < footY - Iso.HexH - Art.WallTexH) continue;
                }
                else
                {
                    if (dx < 0 || dx >= Art.WallRun) continue;
                    footY += (dir == 0 ? 1f : -1f) * dx * Art.WallRise / Art.WallRun;
                    if (p.Y > footY + 1 || p.Y < footY + 1 - Art.WallTexH) continue;
                }
                Consider(new Pick(q, r, level, (sbyte)(Pick.WallSide + dir)), (h + 1, 100000 + q, level, 3));
            }
        }
        return best;
    }

    /// <summary>
    /// Queues one wall section (from hex (q, r) toward neighbour dir 0 to 2, at
    /// level) for drawing, as four quarters. A quarter that would sit inside a
    /// log or beam standing in an end tile is left out, so the wall meets the
    /// block's face; at an empty end it runs to the tile's centre.
    /// </summary>
    void AddWall(int q, int r, int dir, int level, Color color, float bias, int dMin, int dMax)
    {
        var (dq, dr) = Hex.Neighbors[dir];
        bool blockA = _world.Edits.BlockAt(q, r, level).IsSolid(), blockB = _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid();
        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
        // A wall coming up from the south stands in front of the block it meets; nothing is cut.
        const float clip = float.MinValue;
        // Stacked walls: the higher one is drawn over the lower one, whose top edge it stands on.
        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
        bias += level * 0.0005f;
        if (WallHides(foot, dir, level)) color *= SeeThrough;
        for (int i = 0; i < 4; i++)
        {
            if ((i == 0 && blockA) || (i == 3 && blockB)) continue;
            // A wall leaving a block by one of its rear sides (north-east or north) is behind that block:
            // its nearest quarter is drawn with the tile, just before the block itself.
            if (i == 1 && blockA && dir != 0) { _rearWalls.Add((q, r, level, new WallPiece(foot, dir, i, color, clip, covered))); continue; }
            // Likewise at the far end: a wall reaching a block from its north-west is behind it.
            if (i == 2 && blockB && dir == 0) { _rearWalls.Add((q + dq, r + dr, level, new WallPiece(foot, dir, i, color, clip, covered))); continue; }
            // Half rows: the first two quarters stand in this hex, the other two in the neighbour.
            int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
            float depth = h + dh * (i + 0.5f) / 4f + bias;
            _actors.Add(new Actor(Math.Clamp(i < 2 ? h : h + dh, dMin - 1, dMax + 1), depth, null, null, Wall: new WallPiece(foot, dir, i, color, clip, covered)));
        }
    }

    /// <summary>
    /// Does this wall section stand between a walking player and the camera: are they
    /// north of its line, not above it, with their body under its face on screen?
    /// Sections seen end on hide next to nothing and never count.
    /// </summary>
    bool WallHides(Vector2 foot, int dir, int level)
    {
        if (dir == 2) return false;
        float slope = (dir == 0 ? 1f : -1f) * Art.WallRise / Art.WallRun;
        foreach (var (ps, _, pz, _) in _playerScreens)
        {
            if (pz >= level + 1 - 0.01f) continue;                        // on top of it or higher
            if (ps.X + 5 < foot.X || ps.X - 5 > foot.X + Art.WallRun) continue;
            // The wall's foot line under the player, and where their feet are on that same level.
            float lineY = foot.Y + Math.Clamp(ps.X - foot.X, 0, Art.WallRun) * slope;
            float feetY = ps.Y + (pz - level) * Art.LevelPx;
            if (feetY >= lineY) continue;                                 // in front of it
            if (ps.Y - 22 < lineY + 1 && ps.Y > lineY - Art.WallTexH - Art.WallRise) return true;
        }
        return false;
    }

    /// <summary>Wall quarters to draw just before the block at (q, r, level), which stands in front of them.</summary>
    readonly List<(int Q, int R, int Level, WallPiece Piece)> _rearWalls = new();

    void DrawWallPiece(SpriteBatch sb, WallPiece w)
    {
        // The face's bottom row sits a pixel below the line between the two centres.
        float top = w.Foot.Y + 1 - Art.WallTexH;
        const int Q = Art.WallRun / 4;
        switch (w.Dir)
        {
            case 0:   // down to the south-east
                sb.Draw(_art.WallSouthEast, new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                break;
            case 1:   // up to the north-east
                sb.Draw(_art.WallNorthEast, new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                break;
            default:  // north: end on, each quarter a step further up the screen
                float y = top - Art.WallNorthStep - w.Quarter * Art.WallNorthStep;
                int skip = Math.Clamp((int)MathF.Ceiling(w.ClipTop - y), 0, _art.WallNorth.Height);
                // With a wall standing on it, its top doesn't show: only the end, below the cap.
                if (w.Covered) skip = Math.Max(skip, Art.WallNorthStep + Art.WallCap);
                sb.Draw(_art.WallNorth, new Vector2(w.Foot.X - Art.WallNorthW / 2, y + skip), new Rectangle(0, skip, Art.WallNorthW, _art.WallNorth.Height - skip), w.Color);
                break;
        }
    }

    /// <summary>Which of the six hex sides a screen offset from a hex's centre points at.</summary>
    static sbyte SideToward(float dx, float dy)
    {
        var w = Iso.ToWorld(dx, dy);
        sbyte best = 0;
        float bestDot = float.MinValue;
        for (sbyte i = 0; i < 6; i++)
        {
            var (nx, ny) = Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr);
            float dot = (w.X * nx + w.Y * ny) / MathF.Sqrt(nx * nx + ny * ny);
            if (dot > bestDot) { bestDot = dot; best = i; }
        }
        return best;
    }

    public (int X, int Y) CameraTile
    {
        get
        {
            var w = Iso.ToWorld(Camera.X, Camera.Y);
            return Hex.FromPixel(w.X, w.Y);
        }
    }

    /// <summary>
    /// One hex column, cell by cell from the bottom up. A cell of ground shows
    /// each of its three front sides (south-west, south, south-east) where nothing
    /// stands in front of it there, and its top where nothing lies on it; each is shaded by its
    /// height. Cells between the player and the camera are drawn see-through,
    /// and where that cuts into solid ground the cut shows black. Placed logs
    /// are half-width hex blocks at their own levels; one that hides a player
    /// turns see-through too. Returns whether anything was there.
    /// </summary>
    bool DrawTile(SpriteBatch sb, int tx, int ty)
    {
        var col = _tiles.Span(tx, ty);
        var blocks = _world.Edits.BlocksIn(tx, ty);
        if (!col.Any && blocks.Count == 0) return false;
        var c = Iso.HexCenter(tx, ty);
        int bi = 0;

        void Block(int i)
        {
            int level = blocks[i].Key;
            // A log hanging over the ground shades it, straight down.
            if (i == 0 && col.Any && level > col.Hi && blocks[i].Value.IsSolid()) DrawDropShadow(sb, c, col.Hi, level);
            var tint = Tint(level + 1);
            var area = new Rectangle((int)c.X - Art.LogW / 2, (int)(c.Y - (level + 1) * Art.LevelPx - Art.LogH / 2), Art.LogW, Art.LevelPx + Art.LogH);
            bool faded = Hides(area, level + 1, Iso.HalfRowOf(tx, ty));
            if (faded) tint *= SeeThrough;
            foreach (var rw in _rearWalls)
                if (rw.Q == tx && rw.R == ty && rw.Level == level) DrawWallPiece(sb, rw.Piece);
            DrawLog(sb, c, level, tint, blocks[i].Value);
            // ...and a log hanging over another log shades that one's top.
            if (i + 1 < blocks.Count && blocks[i + 1].Key > level + 1)
                DrawDropShadow(sb, c, level + 1, blocks[i + 1].Key, faded ? SeeThrough : 1f);
        }

        if (col.Any)
        {
            // The hexes in front: south-west, south and south-east.
            int lq = tx - 1, lr = ty + 1, mq = tx, mr = ty + 1, rq = tx + 1, rr = ty;
            var left = _tiles.Span(lq, lr);
            var mid = _tiles.Span(mq, mr);
            var right = _tiles.Span(rq, rr);
            bool ghosts = _ghostCols.Count > 0 && (_ghostCols.Contains((tx, ty)) || _ghostCols.Contains((lq, lr)) || _ghostCols.Contains((mq, mr)) || _ghostCols.Contains((rq, rr)));
            int variant = (int)(Hash.Mix(_world.Seed, tx, ty, 5) % Art.TileVariants);
            int genBottom = _world.Gen(tx, ty) is { Ground: true } g ? g.Bottom : int.MinValue;
            const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
            bool north = Iso.HalfRowOf(tx, ty) < _solidBefore;
            // The cell the selection is on: if it's see-through, it shows more solidly while selected.
            int hotLevel = Target is { Pick: { IsWall: false } hp } && hp.Q == tx && hp.R == ty ? hp.Level : int.MinValue;

            for (int level = col.Lo; level < col.Hi; level++)
            {
                while (bi < blocks.Count && blocks[bi].Key < level) Block(bi++);
                if (!_tiles.GroundAt(col, tx, ty, level)) continue;
                bool ghost = ghosts && _ghost.Contains((tx, ty, level));
                bool shell = ghost && _shell.Contains((tx, ty, level));
                bool hot = ghost && level == hotLevel;
                // What shows of each face: 0 nothing, 1 the face itself, 2 a black cut where a see-through cell was against it.
                // A cell against the player's space shows its faces even where fainter see-through cells are in front of it.
                int Face(TerrainCache.ColInfo n, int nq, int nr, int nl)
                {
                    if (!_tiles.GroundAt(n, nq, nr, nl)) return 1;
                    if (!ghosts || !_ghost.Contains((nq, nr, nl))) return 0;
                    return !ghost ? 2 : hot || shell && !_shell.Contains((nq, nr, nl)) ? 1 : 0;
                }
                int fl = Face(left, lq, lr, level), fm = Face(mid, mq, mr, level), fr = Face(right, rq, rr, level), ft = Face(col, tx, ty, level + 1);
                if (north)
                {
                    // North of the player: the sides facing them show for what they are.
                    if (fl == 2) fl = 1;
                    if (fm == 2) fm = 1;
                    if (fr == 2) fr = 1;
                }
                if (shell && !hot && _roofOnly.Contains((tx, ty, level))) fl = fm = fr = 0;
                if ((fl | fm | fr | ft) == 0) continue;

                var kind = _world.CellKind(tx, ty, level);
                var tint = Tint(level + 1);
                float fade = !ghost ? 1f : hot ? HotAlpha : Underground ? 0f : shell ? ShellAlpha : GhostAlpha;   // underground the cut is clean: nothing left of it
                tint *= fade;
                // A tool just hit it: it jolts down a pixel.
                float jolt = GroundHitUntil != null && GroundHitUntil.TryGetValue((tx, ty, level), out var until) && Now < until ? 1f : 0f;
                var wallAt = new Vector2(c.X - W / 2, c.Y - (level + 1) * Art.LevelPx + jolt);
                var walls = _art.CellWalls[(int)kind];
                for (int f = 0; f < 3; f++)
                {
                    int show = f == 0 ? fl : f == 1 ? fm : fr;
                    if (show == 0) continue;
                    var part = Art.FaceRect(f, W, WallH);
                    sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, show == 2 ? CutColor : tint);
                }
                // Root tips hang under the island's lowest cell where it faces open sky.
                if (level == genBottom)
                {
                    var dim = new Color((byte)(tint.R * 0.7f), (byte)(tint.G * 0.7f), (byte)(tint.B * 0.7f), tint.A);
                    var fringe = _art.Fringes[(int)(Hash.Mix(_world.Seed, tx, ty, 6) % Art.FringeVariants)];
                    for (int f = 0; f < 3; f++)
                    {
                        if ((f == 0 ? fl : f == 1 ? fm : fr) != 1) continue;
                        var part = Art.FaceRect(f, W, fringe.Height);
                        sb.Draw(fringe, new Vector2(c.X - W / 2 + part.X, c.Y - level * Art.LevelPx), part, dim);
                    }
                }
                if (ft != 0)
                {
                    var topAt = new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx + jolt);
                    sb.Draw(_art.Tops[(int)kind, variant], topAt, ft == 2 ? CutColor : tint);
                    // A thin black rim wherever the surface stops: next door there's no ground at this
                    // level, or more ground on top of it. A level patch of hexes ends up with one outline.
                    if (ft == 1 && !ghost)   // not on see-through blocks: their rims only add clutter
                        for (int side = 0; side < 6; side++)
                        {
                            int nq = tx + Hex.Neighbors[side].Dq, nr = ty + Hex.Neighbors[side].Dr;
                            var n = side == Hex.SouthWest ? left : side == Hex.South ? mid : side == Hex.SouthEast ? right : _tiles.Span(nq, nr);
                            if (_tiles.GroundAt(n, nq, nr, level) && !_tiles.GroundAt(n, nq, nr, level + 1)) continue;
                            sb.Draw(_art.TopEdges[side], topAt, Color.Black * (RimAlpha * fade));
                        }
                }
                if (kind == TileKind.IncendiumOre && !ghost && (fl == 1 || fm == 1 || fr == 1 || ft == 1))
                    _glows.Add(WorldToView(new Vector2(c.X, c.Y - (level + 0.5f) * Art.LevelPx)));
            }
        }
        while (bi < blocks.Count) Block(bi++);
        return true;
    }

    /// <summary>
    /// The shadow of a log at <paramref name="casterLevel"/> on the surface at
    /// <paramref name="surface"/> below it: light is straight overhead, so it's
    /// the log's own hex, fainter the bigger the drop.
    /// </summary>
    void DrawDropShadow(SpriteBatch sb, Vector2 c, int surface, int casterLevel, float alpha = 1f)
    {
        float strength = Math.Clamp(0.42f - 0.04f * (casterLevel - surface), 0.18f, 0.42f) * alpha;
        sb.Draw(_art.LogShadow, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2 - surface * Art.LevelPx), Color.White * strength);
    }

    /// <summary>How see-through ground and logs get when they hide a player.</summary>
    const float SeeThrough = 0.4f;

    /// <summary>
    /// Brightness by a surface's height: each level below <see cref="ShadeRef"/>
    /// is 10% darker, down to a floor that still shows what things are made of.
    /// </summary>
    public Color Tint(int surface)
    {
        float k = Math.Clamp(1f - 0.10f * (ShadeRef - surface), 0.3f, 1f);
        return new Color(k, k, k);
    }

    static readonly Vector2 TorchOrigin = new(3.5f, 15f);

    /// <summary>
    /// A rock or ore node lying in the cell at <paramref name="level"/> of the hex
    /// centred at c: its picture, that picture's shape, and where its top left
    /// goes. Rocks lie a little off centre, each hex its own way.
    /// </summary>
    (Texture2D Sprite, Texture2D Mask, Vector2 At) LoosePose(Vector2 c, int level, BlockKind kind)
    {
        int q = (int)MathF.Round(c.X / Iso.ColW), r = (int)MathF.Round((c.Y - Iso.HalfRow * q) / Iso.HexH);
        uint roll = Hash.Mix(_world.Seed, q, r, 62);
        var foot = new Vector2(MathF.Round(c.X), MathF.Round(c.Y - level * Art.LevelPx));
        if (kind == BlockKind.IncendiumNode)
            return (_art.NodeSprite, _art.NodeMask, foot - new Vector2(_art.NodeSprite.Width / 2, _art.NodeSprite.Height - 3));
        int v = (int)(roll & 1);
        foot += new Vector2((int)((roll >> 4) % 9) - 4, (int)((roll >> 8) % 5) - 2);
        return (_art.RockSprites[v], _art.RockMasks[v], foot - new Vector2(_art.RockSprites[v].Width / 2, _art.RockSprites[v].Height - 2));
    }

    /// <summary>From a torch's foot to its flame, for a torch leaning by <paramref name="lean"/> radians.</summary>
    static Vector2 TorchTip(float lean) => new(MathF.Sin(lean) * 14f, -MathF.Cos(lean) * 14f);

    /// <summary>
    /// Where a torch in the cell at <paramref name="level"/> of the hex centred at c
    /// is drawn: the screen point of its foot, and how far it leans. One standing
    /// on the floor is upright in the middle; a sconce has its foot part way up
    /// the face it hangs on and leans out from it.
    /// </summary>
    (Vector2 Foot, float Lean) TorchPose(Vector2 c, int level, BlockKind kind, (int Q, int R)? cell = null)
    {
        int mount = kind.TorchMount();
        if (mount < 0) return (new Vector2(MathF.Round(c.X) + 0.5f, MathF.Round(c.Y - level * Art.LevelPx) + 1), 0f);
        var (dq, dr) = Hex.Neighbors[mount];
        var toward = Iso.HexCenter(dq, dr);
        // A log or beam is half a hex wide, so its face is further off than a cell of ground's.
        int cq = (int)MathF.Round(c.X / Iso.ColW);
        var (q, r) = cell ?? (cq, (int)MathF.Round((c.Y - Iso.HalfRow * cq) / Iso.HexH));
        float reach = !_world.GroundAt(q + dq, r + dr, level) && _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid() ? 0.7f : 0.44f;
        var foot = c + toward * reach - new Vector2(0, level * Art.LevelPx + 4);
        float lean = toward.X > 0 ? -0.5f : toward.X < 0 ? 0.5f : 0f;
        return (new Vector2(MathF.Round(foot.X) + 0.5f, MathF.Round(foot.Y)), lean);
    }

    /// <summary>One log block filling <paramref name="level"/> to level + 1 in the hex centred at c.</summary>
    void DrawLog(SpriteBatch sb, Vector2 c, int level, Color color, BlockKind kind = BlockKind.OakLog)
    {
        if (kind is BlockKind.Rock or BlockKind.IncendiumNode)
        {
            var (sprite, _, at) = LoosePose(c, level, kind);
            sb.Draw(sprite, at, color);
            if (kind == BlockKind.IncendiumNode && color.A > 200) _glows.Add(WorldToView(at + new Vector2(sprite.Width / 2f, sprite.Height / 2f)));
            return;
        }
        if (kind.IsTorch())
        {
            var (foot, lean) = TorchPose(c, level, kind);
            sb.Draw(_art.TorchSprite, foot, null, color, lean, TorchOrigin, 1f, SpriteEffects.None, 0);
            if (color.A > 200) _lights.Add(WorldToView(foot + TorchTip(lean) * 0.8f));
            return;
        }
        // Logs and beams are the same hex block: bark and end grain, or planed wood.
        bool beam = kind == BlockKind.OakBeam;
        float topY = c.Y - (level + 1) * Art.LevelPx;
        sb.Draw(beam ? _art.BeamWalls : _art.LogWalls, new Vector2(c.X - Art.LogW / 2, topY), color);
        sb.Draw(beam ? _art.BeamTop : _art.LogTop, new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), color);
    }

    /// <summary>
    /// Does something drawn in <paramref name="row"/> over <paramref name="area"/>,
    /// with its top at <paramref name="surface"/>, cover a walking player who is
    /// further back (drawn before this row) and lower than that top?
    /// </summary>
    bool Hides(Rectangle area, int surface, int row)
    {
        foreach (var (ps, _, pz, slot) in _playerScreens)
        {
            if (slot >= row) continue;                              // drawn after this half row: in front
            if (surface <= pz + 0.01f) continue;                    // not above their feet
            if (area.Intersects(new Rectangle((int)ps.X - 5, (int)ps.Y - 22, 10, 22))) return true;
        }
        return false;
    }

    /// <summary>Outline on the selected face: the top or a front wall of a cell of ground or of a log.</summary>
    void DrawOutline(SpriteBatch sb, Pick p, Color color)
    {
        var c = Iso.HexCenter(p.Q, p.R) - new Vector2(0, (p.Level + 1) * Art.LevelPx);
        var kind = _world.Edits.BlockAt(p.Q, p.R, p.Level);
        if (kind is BlockKind.Rock or BlockKind.IncendiumNode)
        {
            var (sprite, mask, at) = LoosePose(Iso.HexCenter(p.Q, p.R), p.Level, kind);
            foreach (var step in OutlineSteps) sb.Draw(mask, at + step, color);
            sb.Draw(sprite, at, Color.White);
            return;
        }
        if (kind.IsTorch())
        {
            // A torch: its own shape, ringed.
            var (foot, lean) = TorchPose(Iso.HexCenter(p.Q, p.R), p.Level, kind, (p.Q, p.R));
            foreach (var step in OutlineSteps)
                sb.Draw(_art.TorchMask, foot + step, null, color, lean, TorchOrigin, 1f, SpriteEffects.None, 0);
            sb.Draw(_art.TorchSprite, foot, null, Color.White, lean, TorchOrigin, 1f, SpriteEffects.None, 0);
            return;
        }
        bool block = kind != BlockKind.None;
        if (TargetBlock)
        {
            // The whole block in yellow, under the face's own border.
            if (block) sb.Draw(_art.LogBlockOutline, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2), BlockYellow);
            else
            {
                // Only round the faces that show: not the sides sunk in the ground next door, nor a covered top.
                bool Open(int q, int r, int level) => !_world.GroundAt(q, r, level) || _ghost.Contains((q, r, level));
                int faces = (Open(p.Q, p.R, p.Level + 1) ? 1 : 0) | (Open(p.Q - 1, p.R + 1, p.Level) ? 2 : 0)
                          | (Open(p.Q, p.R + 1, p.Level) ? 4 : 0) | (Open(p.Q + 1, p.R, p.Level) ? 8 : 0);
                // The face being pointed at always counts.
                faces |= p.Side < 0 ? 1 : p.Side == Hex.SouthWest ? 2 : p.Side == Hex.South ? 4 : p.Side == Hex.SouthEast ? 8 : 0;
                if (faces != 0) sb.Draw(_art.BlockOutlines[faces], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), BlockYellow);
            }
        }
        // The three sides that face the camera, as the wall textures number them.
        int face = p.Side == Hex.SouthWest ? 0 : p.Side == Hex.South ? 1 : p.Side == Hex.SouthEast ? 2 : -1;
        if (block && face >= 0)
            sb.Draw(_art.LogFaceOutlines[face], new Vector2(c.X - Art.LogW / 2, c.Y), color);
        else if (block)
            sb.Draw(_art.LogOutline, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2), color);
        else if (face >= 0)
            sb.Draw(_art.FaceOutlines[face], new Vector2(c.X - Iso.HexW / 2, c.Y), color);
        else
            sb.Draw(_art.TileOutline, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), color);
    }

    static readonly Color[] Palette =
    {
        new(240, 240, 245), new(120, 180, 255), new(255, 140, 120), new(140, 230, 140),
        new(250, 210, 100), new(210, 140, 250), new(110, 225, 220), new(255, 170, 210),
    };
    public static Color PlayerColor(int index) => Palette[((index % Palette.Length) + Palette.Length) % Palette.Length];

    /// <summary>
    /// The half row after which something standing at a world position is
    /// drawn: its own hex's, so that hex's top is under it and the hexes in
    /// front cover it. Feet that reach over the hex's south-west or south-east
    /// edge would be clipped by the neighbour's top, so there it waits for that
    /// neighbour too, unless the neighbour stands higher than <paramref name="z"/>
    /// (then it really is in front).
    /// </summary>
    int SlotAt(float wx, float wy, float? z)
    {
        var (q, r) = Hex.FromPixel(wx, wy);
        int h = Iso.HalfRowOf(q, r);
        var d = Iso.ToScreen(wx, wy) - Iso.HexCenter(q, r);
        if (d.Y <= 0 || MathF.Abs(d.X) + 5 <= Iso.HexW / 2 - d.Y) return h;
        var (nq, nr) = d.X < 0 ? (q - 1, r + 1) : (q + 1, r);
        if (z is { } feet)
        {
            int top = _tiles.ColumnTop(nq, nr);
            if (top != IslandWorld.NoGround && top > feet + 0.01f) return h;
        }
        return h + 1;
    }

    void DrawActor(SpriteBatch sb, Actor a, float darkness)
    {
        if (a.Player is { } p) DrawPlayer(sb, p, darkness);
        else if (a.Tree is { } t) DrawTree(sb, t, a.Depth);
        else if (a.Drop is { } drop) DrawDrop(sb, drop);
        else if (a.Wall is { } wall) DrawWallPiece(sb, wall);
        else if (a.Sapling is { } sp)
        {
            var b = Iso.HexCenter(sp.X, sp.Y) - new Vector2(0, _tiles.NaturalHeight(sp.X, sp.Y) * Art.LevelPx);
            sb.Draw(_art.Sapling, new Vector2(MathF.Round(b.X) - _art.Sapling.Width / 2, MathF.Round(b.Y) - _art.Sapling.Height + 1), Color.White);
        }
    }

    /// <summary>An item lying in the world: its icon at half size, bobbing a little, over a small shadow.</summary>
    void DrawDrop(SpriteBatch sb, Drop d)
    {
        if (!_art.Icons.TryGetValue(d.Item, out var icon)) return;
        var ground = Iso.ToScreen(d.X, d.Y);
        int floor = _world.FloorBelowAtPixel(d.X, d.Y, d.Z + 0.01f);
        if (floor != IslandWorld.NoGround)
        {
            float shrink = Math.Clamp(0.6f - (d.Z - floor) * 0.15f, 0.3f, 0.6f);
            sb.Draw(_art.Shadow, new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - floor * Art.LevelPx)), null,
                Color.White * 0.8f, 0, new Vector2(7, 3), shrink, SpriteEffects.None, 0);
        }
        float bob = d.Resting ? MathF.Round(MathF.Sin((float)Now * 3f + d.Id * 1.7f)) : 0f;
        var pos = new Vector2(MathF.Round(ground.X), MathF.Round(ground.Y - d.Z * Art.LevelPx) - 2 + bob);
        // Just dropped: can't be picked up yet, so it blinks in.
        float alpha = d.Age < Drops.PickupDelay ? 0.75f : 1f;
        sb.Draw(icon, pos, null, Color.White * alpha, 0, new Vector2(icon.Width / 2f, icon.Height), 0.5f, SpriteEffects.None, 0);
    }

    static readonly Vector2[] OutlineSteps = { new(-1, 0), new(1, 0), new(0, -1), new(0, 1) };

    /// <summary>
    /// The tree whose picture is under a point on screen (view pixels), among the
    /// hexes given; the one nearest the camera if several overlap.
    /// </summary>
    public (int Q, int R)? PickTree(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        (int, int)? best = null;
        float bestDepth = float.MinValue;
        foreach (var (q, r) in columns)
        {
            if (_tiles.TreeAt(q, r) is not { } t) continue;
            var tex = _art.Oaks[(int)t.Size];
            var b = Iso.ToScreen(t.X, t.Y) - new Vector2(0, _tiles.NaturalHeight(q, r) * Art.LevelPx);
            int x = (int)MathF.Floor(p.X - (MathF.Round(b.X) - tex.Width / 2f)), y = (int)MathF.Floor(p.Y - (MathF.Round(b.Y) - (tex.Height - 2)));
            if (x < 0 || y < 0 || x >= tex.Width || y >= tex.Height) continue;
            if ((Hash.Mix(_world.Seed, q, r, 24) & 1) != 0) x = tex.Width - 1 - x;   // drawn mirrored
            float depth = Iso.Depth(t.X, t.Y);
            if (!_art.OakSolid[(int)t.Size][y * tex.Width + x] || depth <= bestDepth) continue;
            best = (q, r); bestDepth = depth;
        }
        return best;
    }

    void DrawTree(SpriteBatch sb, Tree t, float depth)
    {
        var tex = _art.Oaks[(int)t.Size];
        var b = Iso.ToScreen(t.X, t.Y) - new Vector2(0, _tiles.NaturalHeight(t.TileX, t.TileY) * Art.LevelPx);
        var pos = new Vector2(MathF.Round(b.X), MathF.Round(b.Y));
        sb.Draw(_art.TreeShadow, pos - new Vector2(14, 5), Color.White);
        if (ShakeUntil != null && ShakeUntil.TryGetValue((t.TileX, t.TileY), out var until) && Now < until)
            pos.X += MathF.Round(MathF.Sin((float)Now * 60f) * 1.5f);

        // See-through when the canopy hides someone standing behind it.
        var rect = new Rectangle((int)pos.X - tex.Width / 2, (int)pos.Y - tex.Height + 2, tex.Width, tex.Height - 4);
        float alpha = 1f;
        // Standing on ground that's been cut away to show what's under it: fade with it.
        int under = _tiles.NaturalHeight(t.TileX, t.TileY) - 1;
        if (_ghost.Contains((t.TileX, t.TileY, under))) alpha = Underground ? 0f : _shell.Contains((t.TileX, t.TileY, under)) ? ShellAlpha : GhostAlpha;
        else foreach (var (ps, pd, _, _) in _playerScreens)
        {
            if (pd >= depth) continue; // they're in front
            if (rect.Contains((int)ps.X, (int)ps.Y - 10)) { alpha = 0.45f; break; }
        }
        // Mirror some trees so groves don't look stamped.
        var fx = (Hash.Mix(_world.Seed, t.TileX, t.TileY, 24) & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
        var origin = new Vector2(tex.Width / 2f, tex.Height - 2);
        if (TreeTarget is { } tt && tt.Q == t.TileX && tt.R == t.TileY)
        {
            // Selected: its shape in the selection colour, a pixel out each way, shows as an outline round it.
            alpha = 1f;
            var mask = _art.OakMasks[(int)t.Size];
            foreach (var off in OutlineSteps) sb.Draw(mask, pos + off, null, tt.Color, 0, origin, 1f, fx, 0);
        }
        sb.Draw(tex, pos, null, Color.White * alpha, 0, origin, 1f, fx, 0);
    }

    static readonly RasterizerState ClipState = new() { ScissorTestEnable = true, CullMode = CullMode.None };

    /// <param name="again">Drawn a second time over the selection outline: no shadow, no light.</param>
    void DrawPlayer(SpriteBatch sb, PlayerVisual p, float darkness, bool again = false)
    {
        var ground = Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y);
        var feet = ground - new Vector2(0, p.State.Z * Art.LevelPx);
        float alpha = 1f;
        if (p.State.Mode == PlayerMode.Falling)
        {
            float t = p.State.FallTime;
            feet.Y += 300f * t * t;   // drop away into the clouds
            alpha = Math.Clamp(1f - t / SimConfig.FallDuration, 0f, 1f);
        }
        else
        {
            // Shadow on whatever is underneath, which shows how high a jump is.
            int floor = _world.FloorBelowAtPixel(p.WorldPos.X, p.WorldPos.Y, p.State.Z, SimConfig.StepUp);
            if (floor != IslandWorld.NoGround && !again)
            {
                float sy = ground.Y - floor * Art.LevelPx;
                float shrink = Math.Clamp(1f - (p.State.Z - floor) * 0.25f, 0.5f, 1f);
                sb.Draw(_art.Shadow, new Vector2(MathF.Round(ground.X), MathF.Round(sy)), null, Color.White * shrink, 0, new Vector2(7, 3), shrink, SpriteEffects.None, 0);
            }
        }

        var faceScreen = Iso.ToScreen(p.State.FaceX, p.State.FaceY);
        var fx = faceScreen.X < -0.001f ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
        var pos = new Vector2(MathF.Round(feet.X), MathF.Round(feet.Y));
        sb.Draw(_art.Player, pos, null, p.Tint * alpha, 0, new Vector2(8, 23), 1f, fx, 0);

        if (p.State.Mode == PlayerMode.Walking)
        {
            float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
            var flip = side < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None;
            var hand = pos + new Vector2(side * 4, -10);
            bool swinging = p.Swing >= 0f;
            var item = swinging && p.SwingItem != ItemId.None ? p.SwingItem : p.Held;
            if (swinging && item == ItemId.None) item = ItemId.SimpleAxe;
            if (item != ItemId.None && _art.Icons.TryGetValue(item, out var icon))
            {
                if (ItemCatalog.ToolOf(item) != ToolKind.None)
                {
                    // A tool is held by its handle, resting on the shoulder; a swing arcs it down in front.
                    float angle = side * (swinging ? MathHelper.Lerp(-1.4f, 1.1f, p.Swing) : -0.35f);
                    sb.Draw(icon, hand, null, Color.White, angle, new Vector2(side < 0 ? 14 : 2, 13), 0.8f, flip, 0);
                }
                else
                {
                    // Anything else sits in the hand in miniature; using it pushes it forward a little.
                    float reach = swinging ? MathF.Sin(p.Swing * MathF.PI) * 3f : 0f;
                    var at = pos + new Vector2(side * (6 + reach), -7);
                    sb.Draw(icon, at, null, Color.White, 0f, new Vector2(icon.Width / 2f, icon.Height), 0.4f, flip, 0);
                }
            }
        }

        if (darkness > 0.05f)
        {
            // Lantern held out to the side the player faces.
            float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
            var lantern = pos + new Vector2(side * 6 - 2, -12);
            sb.Draw(_art.Lantern, lantern, Color.White * alpha);
            if (alpha > 0.05f && !again) _lights.Add(WorldToView(lantern + new Vector2(2, 2)));
        }
    }
}
