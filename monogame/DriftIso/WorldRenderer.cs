using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.Sim;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>One player as the renderer needs to see them this frame.</summary>
public readonly record struct PlayerVisual(Vector2 WorldPos, PlayerState State, Color Tint, string Name, float Swing = -1f, ItemId SwingItem = ItemId.None);

/// <summary>
/// Draws the Drift in a 3/4 hex view: a sky gradient, a cloud sea far below,
/// the islands as hex tiles with cliff faces hanging under their two lower
/// edges, and the players and trees, all in back-to-front order.
///
/// Ordering: hexes are drawn one row at a time, back to front.
/// Each player is slotted in just after the last row that starts above their feet,
/// so nearer cliff faces and tiles correctly hide players behind or below
/// them, including someone falling off the far side of an island.
/// </summary>
public sealed class WorldRenderer
{
    public const int ViewW = 640, ViewH = 360;
    const int FaceMargin = 4;      // extra rows above the view, for cliff faces hanging into it
    const int TallMargin = 6;      // extra rows below the view, for trees reaching up into it

    readonly IslandWorld _world;
    readonly TerrainCache _tiles;
    readonly Art _art;
    readonly PixelFont _font;
    // Things that stand up off the ground (players, trees), sorted into the tile order.
    readonly List<Actor> _actors = new();
    readonly List<(Vector2 Screen, float Depth, float Z)> _playerScreens = new();

    readonly record struct Actor(int Slot, float Depth, PlayerVisual? Player, Tree? Tree, (int X, int Y)? Sapling = null, Drop? Drop = null, WallPiece? Wall = null);

    /// <summary>A quarter of a wall section (0 is nearest its home hex), cut up so players sort in front of or behind each part.</summary>
    readonly record struct WallPiece(Vector2 Foot, int Dir, int Quarter, Color Color);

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
    /// <summary>Which block the ghost preview shows.</summary>
    public BlockKind GhostKind = BlockKind.OakLog;
    readonly List<Vector2> _lights = new();
    readonly List<Vector2> _glows = new();
    /// <summary>Hexes of ground just hit with a tool, and until when they jolt (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int), double>? GroundHitUntil;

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
        if (Zoom == 1f) cam = new Vector2(MathF.Round(cam.X), MathF.Round(cam.Y)); // keep pixels crisp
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

        // Visible hex rows, and for each row the q range whose centres fall in view.
        int dMin = (int)MathF.Floor(top / Iso.RowH) - 1 - FaceMargin;
        int dMax = (int)MathF.Ceiling(bottom / Iso.RowH) + 1 + TallMargin;
        (int, int) Columns(int r) => ((int)MathF.Floor((left - Iso.HexW) / Iso.HexW - r / 2f), (int)MathF.Ceiling((right + Iso.HexW) / Iso.HexW - r / 2f));

        _actors.Clear();
        _rearWalls.Clear();
        _playerScreens.Clear();
        foreach (var p in players)
        {
            float depth = Iso.Depth(p.WorldPos.X, p.WorldPos.Y);
            _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, p, null));
            if (p.State.Mode == PlayerMode.Walking)
                _playerScreens.Add((Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx), depth, p.State.Z));
        }
        foreach (var drop in _world.Drops.All)
        {
            float depth = Iso.Depth(drop.X, drop.Y);
            if (depth < dMin - 1 || depth > dMax + 1) continue;
            _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, null, null, null, drop));
        }
        for (int d = dMin; d <= dMax; d++)
        {
            var (txMin, txMax) = Columns(d);
            for (int tx = txMin; tx <= txMax; tx++)
            {
                if (_tiles.TreeAt(tx, d) is { } tree)
                {
                    float depth = Iso.Depth(tree.X, tree.Y);
                    _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, null, tree));
                }
                else if (_world.Edits.HasSapling(tx, d))
                {
                    float depth = d;
                    _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, null, null, (tx, d)));
                }
                if (_world.Edits.WallCount > 0)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(tx, d))
                    {
                        AddWall(tx, d, dir, level, HeightTint(level + 1), 0f, dMin, dMax);
                        if (Target is { Pick: { IsWall: true } wp, Color: var wc } && wp.Q == tx && wp.R == d && wp.WallDir == dir && wp.Level == level)
                            AddWall(tx, d, dir, level, wc * 0.45f, 0.01f, dMin, dMax);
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
            // One row of hexes, back to front.
            var (txMin, txMax) = Columns(d);
            for (int tx = txMin; tx <= txMax; tx++)
            {
                int ty = d;
                var kind = _tiles.Get(tx, ty);
                bool hasBlocks = _world.Edits.BlockCount(tx, ty) > 0;
                if (kind != TileKind.Sky || hasBlocks)
                {
                    DrawTile(sb, tx, ty, kind);
                    drawn++;
                }
                if (Marker is { } mk && mk.Q == tx && mk.R == ty)
                {
                    bool onBlock = _world.Edits.BlockAt(mk.Q, mk.R, mk.Level).IsSolid();
                    var mc = Iso.HexCenter(tx, ty) - new Vector2(0, (mk.Level + (onBlock ? 1 : 0)) * Art.LevelPx);
                    if (onBlock) sb.Draw(_art.LogOutline, new Vector2(mc.X - Art.LogW / 2, mc.Y - Art.LogH / 2), mk.Color * 0.9f);
                    else sb.Draw(_art.TileOutline, new Vector2(mc.X - Iso.HexW / 2, mc.Y - Iso.HexH / 2), mk.Color * 0.8f);
                }
                if (Target is { Pick.IsWall: false } tg)
                {
                    if (tg.Pick.Q == tx && tg.Pick.R == ty) DrawOutline(sb, tg.Pick, tg.Color);
                    var (gq, gr, gl) = tg.Pick.PlaceCell;
                    if (tg.Ghost && gq == tx && gr == ty) DrawLog(sb, Iso.HexCenter(tx, ty), gl, tg.Color * 0.55f, GhostKind);
                }
            }
            while (next < _actors.Count && _actors[next].Slot <= d) DrawActor(sb, _actors[next++], darkness);
        }
        while (next < _actors.Count) DrawActor(sb, _actors[next++], darkness);
        sb.End();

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
    /// the top or a front wall of the ground or of a log, or, just around a
    /// log's top, the side of it in that direction (so you can build out to
    /// any side). Whatever is drawn last (nearest the viewer) wins. Faces for
    /// which <paramref name="accept"/> says no are skipped.
    /// </summary>
    public Pick? PickFace(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        Pick? best = null;
        (int, int, int, int) bestKey = (int.MinValue, 0, 0, 0);
        const int SW = 4, SE = 5;   // Hex.Neighbors indexes of the two front walls
        const float L = Art.LevelPx;

        void Consider(Pick pick, (int, int, int, int) key)
        {
            if (key.CompareTo(bestKey) <= 0 || !accept(pick)) return;
            best = pick; bestKey = key;
        }

        foreach (var (q, r) in columns)
        {
            var c = Iso.HexCenter(q, r);
            int nat = _tiles.NaturalHeight(q, r);
            if (nat != IslandWorld.NoGround)
            {
                // Ground: front walls (level by level, down into the cliff where it faces sky), then the top.
                float topY = c.Y - nat * L;
                float dx = p.X - c.X;
                if (MathF.Abs(dx) <= Iso.HexW / 2f)
                {
                    bool leftWall = dx < 0;
                    float edgeY = topY + 5f + (leftWall ? (dx + 16f) : (16f - dx)) * 5f / 16f;
                    var (nq, nr) = leftWall ? (q - 1, r + 1) : (q, r + 1);
                    int nnat = _tiles.NaturalHeight(nq, nr);
                    int from = Math.Max(nnat == IslandWorld.NoGround ? IslandWorld.MinLevel : nnat, _world.GroundBottom(q, r));
                    if (p.Y >= edgeY && p.Y < edgeY + (nat - from) * L)
                    {
                        int level = nat - 1 - (int)MathF.Floor((p.Y - edgeY) / L);
                        Consider(new Pick(q, r, level, (sbyte)(leftWall ? SW : SE)), (r, q, -100, 0));
                    }
                    if (MathF.Abs(p.Y - topY) <= Iso.HexH / 2f - MathF.Abs(dx) * 5f / 16f)
                    {
                        // Grass showing around a log that stands on it means the side of that log.
                        if (_world.Edits.BlockAt(q, r, nat) != BlockKind.None)
                            Consider(new Pick(q, r, nat, SideToward(dx, p.Y - topY)), (r, q, nat, 1));
                        else
                            Consider(new Pick(q, r, nat - 1), (r, q, -100, 1));
                    }
                }
            }
            foreach (var (level, _) in _world.Edits.BlocksIn(q, r))
            {
                float cy = c.Y - (level + 1) * L;   // centre of the log's top
                float dx = p.X - c.X, dy = p.Y - cy;
                float hw = Art.LogW / 2f, slope = (Art.LogH / 4f) / hw;
                // Front walls.
                if (MathF.Abs(dx) <= hw)
                {
                    float edgeY = cy + Art.LogH / 4f + (dx < 0 ? (dx + hw) : (hw - dx)) * slope;
                    if (p.Y >= edgeY && p.Y < edgeY + L)
                        Consider(new Pick(q, r, level, (sbyte)(dx < 0 ? SW : SE)), (r, q, level, 0));
                }
                // Top, and the ring around it: a full hex's worth of room to point at a side.
                if (MathF.Abs(dx) <= hw && MathF.Abs(dy) <= Art.LogH / 2f - MathF.Abs(dx) * slope)
                    Consider(new Pick(q, r, level), (r, q, level, 2));
                else if (MathF.Abs(dx) <= Iso.HexW / 2f && MathF.Abs(dy) <= Iso.HexH / 2f - MathF.Abs(dx) * 5f / 16f)
                    Consider(new Pick(q, r, level, SideToward(dx, dy)), (r, q, level, 1));
            }
            if (!PickWalls) continue;
            foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
            {
                // A wall's face: one level tall over the line from this hex's centre to the neighbour's.
                float along = dir == 0 ? p.X - c.X : dir == 1 ? (p.X - c.X) * 2f : (c.X - p.X) * 2f;   // 0 to 32
                if (along < 0 || along >= 32) continue;
                float footY = c.Y - level * L - (dir == 0 ? 0f : along * Art.WallRise / 32f);
                if (p.Y > footY + 1 || p.Y < footY + 1 - Art.WallTexH) continue;
                Consider(new Pick(q, r, level, (sbyte)(Pick.WallSide + dir)), (r, 100000 + q, level, 3));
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
        for (int i = 0; i < 4; i++)
        {
            if ((i == 0 && blockA) || (i == 3 && blockB)) continue;
            // A wall leaving a block by one of its two rear sides is behind that block:
            // its nearest quarter is drawn with the tile, just before the block itself.
            if (i == 1 && blockA && dir != 0) { _rearWalls.Add((q, r, level, new WallPiece(foot, dir, i, color))); continue; }
            float depth = r + dr * (i + 0.5f) / 4f + bias;
            _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, null, null, Wall: new WallPiece(foot, dir, i, color)));
        }
    }

    /// <summary>Wall quarters to draw just before the block at (q, r, level), which stands in front of them.</summary>
    readonly List<(int Q, int R, int Level, WallPiece Piece)> _rearWalls = new();

    void DrawWallPiece(SpriteBatch sb, WallPiece w)
    {
        // The face's bottom row sits a pixel below the line between the two centres.
        float top = w.Foot.Y + 1 - Art.WallTexH;
        switch (w.Dir)
        {
            case 0:
                sb.Draw(_art.WallEast, new Vector2(w.Foot.X + w.Quarter * 8, top), new Rectangle(w.Quarter * 8, 0, 8, Art.WallTexH), w.Color);
                break;
            case 1:
                sb.Draw(_art.WallNorthEast, new Vector2(w.Foot.X + w.Quarter * 4, top - Art.WallRise), new Rectangle(w.Quarter * 4, 0, 4, Art.WallRise + Art.WallTexH), w.Color);
                break;
            default:
                sb.Draw(_art.WallNorthWest, new Vector2(w.Foot.X - 4 - w.Quarter * 4, top - Art.WallRise), new Rectangle(12 - w.Quarter * 4, 0, 4, Art.WallRise + Art.WallTexH), w.Color);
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
    /// One hex column: walls under its two lower edges wherever the neighbour
    /// there is lower (grass lip or dirt), the rocky island underside where the
    /// neighbour is open sky, then its top. Placed logs are half-width hex
    /// blocks, about as thick as a tree trunk, at their own levels (they can
    /// hang out over the sky). A log that hides a player turns see-through.
    /// </summary>
    void DrawTile(SpriteBatch sb, int tx, int ty, TileKind kind)
    {
        var c = Iso.HexCenter(tx, ty);
        if (kind != TileKind.Sky)
        {
            int nat = _tiles.NaturalHeight(tx, ty);
            // Higher ground is a shade brighter, so levels read apart.
            var tint = HeightTint(nat);
            var area = new Rectangle((int)c.X - Iso.HexW / 2, (int)(c.Y - nat * Art.LevelPx - Iso.HexH / 2), Iso.HexW, nat * Art.LevelPx + Iso.HexH);
            if (Hides(area, nat, ty)) tint *= SeeThrough;
            DrawWalls(sb, c, tx - 1, ty + 1, left: true, nat, tx, ty, tint);   // south-west edge
            DrawWalls(sb, c, tx, ty + 1, left: false, nat, tx, ty, tint);      // south-east edge
            int variant = (int)(Hash.Mix(_world.Seed, tx, ty, 5) % Art.TileVariants);
            // A tool just hit it: the top jolts down a pixel.
            float jolt = GroundHitUntil != null && GroundHitUntil.TryGetValue((tx, ty), out var until) && Now < until ? 1f : 0f;
            sb.Draw(_art.Tops[(int)kind, variant], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - nat * Art.LevelPx + jolt), tint);
            if (kind == TileKind.IncendiumOre) _glows.Add(WorldToView(new Vector2(c.X, c.Y - nat * Art.LevelPx)));
        }
        var blocks = _world.Edits.BlocksIn(tx, ty);
        if (blocks.Count == 0) return;
        // A log hanging over the ground shades it, straight down.
        if (kind != TileKind.Sky)
        {
            int nat = _tiles.NaturalHeight(tx, ty);
            if (blocks[0].Key > nat) DrawDropShadow(sb, c, nat, blocks[0].Key);
        }
        for (int i = 0; i < blocks.Count; i++)
        {
            int level = blocks[i].Key;
            var tint = HeightTint(level + 1);
            var area = new Rectangle((int)c.X - Art.LogW / 2, (int)(c.Y - (level + 1) * Art.LevelPx - Art.LogH / 2), Art.LogW, Art.LevelPx + Art.LogH);
            bool faded = Hides(area, level + 1, ty);
            if (faded) tint *= SeeThrough;
            foreach (var rw in _rearWalls)
                if (rw.Q == tx && rw.R == ty && rw.Level == level) DrawWallPiece(sb, rw.Piece);
            DrawLog(sb, c, level, tint, blocks[i].Value);
            // ...and a log hanging over another log shades that one's top.
            if (i + 1 < blocks.Count && blocks[i + 1].Key > level + 1)
                DrawDropShadow(sb, c, level + 1, blocks[i + 1].Key, faded ? SeeThrough : 1f);
        }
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

    /// <summary>Brightness by surface height: each level down is 10% darker; full brightness from 2 levels up.</summary>
    public static Color HeightTint(int surface)
    {
        float k = Math.Clamp(0.80f + 0.10f * surface, 0.6f, 1f);
        return new Color(k, k, k);
    }

    /// <summary>One log block filling <paramref name="level"/> to level + 1 in the hex centred at c.</summary>
    void DrawLog(SpriteBatch sb, Vector2 c, int level, Color color, BlockKind kind = BlockKind.OakLog)
    {
        if (kind == BlockKind.Torch)
        {
            var foot = new Vector2(MathF.Round(c.X), MathF.Round(c.Y - level * Art.LevelPx));
            sb.Draw(_art.TorchSprite, foot - new Vector2(3, 14), color);
            if (color.A > 200) _lights.Add(WorldToView(foot - new Vector2(0, 11)));
            return;
        }
        // Logs and beams are the same hex block: bark and end grain, or planed wood.
        bool beam = kind == BlockKind.OakBeam;
        const float edge = Art.LogH / 4f;   // side corners sit a quarter of the height below the centre
        float y = MathF.Round(c.Y + edge - (level + 1) * Art.LevelPx);
        sb.Draw(beam ? _art.BeamWallLeft : _art.LogWallLeft, new Vector2(c.X - Art.LogW / 2, y), color);
        sb.Draw(beam ? _art.BeamWallRight : _art.LogWallRight, new Vector2(c.X, y), color);
        sb.Draw(beam ? _art.BeamTop : _art.LogTop, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2 - (level + 1) * Art.LevelPx), color);
    }

    /// <summary>
    /// Does something drawn in <paramref name="row"/> over <paramref name="area"/>,
    /// with its top at <paramref name="surface"/>, cover a walking player who is
    /// further back (drawn before this row) and lower than that top?
    /// </summary>
    bool Hides(Rectangle area, int surface, int row)
    {
        foreach (var (ps, pd, pz) in _playerScreens)
        {
            if ((int)MathF.Floor(pd + 2f / 3f) >= row) continue;   // drawn after this row: in front
            if (surface <= pz + 0.01f) continue;                    // not above their feet
            if (area.Intersects(new Rectangle((int)ps.X - 5, (int)ps.Y - 22, 10, 22))) return true;
        }
        return false;
    }

    /// <summary>Outline on the selected face's cell: a log's small top or the ground's hex.</summary>
    void DrawOutline(SpriteBatch sb, Pick p, Color color)
    {
        var c = Iso.HexCenter(p.Q, p.R) - new Vector2(0, (p.Level + 1) * Art.LevelPx);
        var block = _world.Edits.BlockAt(p.Q, p.R, p.Level);
        if (block != BlockKind.None)
            sb.Draw(_art.LogOutline, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2), color * 0.9f);
        else
            sb.Draw(_art.TileOutline, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), color * 0.8f);
    }

    /// <summary>
    /// The wall under one of a column's two lower edges: every cell from its
    /// bottom to its top that the neighbour on that side doesn't cover, each
    /// drawn as what it's made of (soil, stone, ore, Aetherroot). Deeper cells
    /// are a little darker. Root tips hang under the lowest cell where there's
    /// nothing in front of it.
    /// </summary>
    void DrawWalls(SpriteBatch sb, Vector2 c, int nq, int nr, bool left, int nat, int tx, int ty, Color tint)
    {
        int bottom = _world.GroundBottom(tx, ty);
        int nTop = _tiles.NaturalHeight(nq, nr);
        bool sky = nTop == IslandWorld.NoGround;
        int nBottom = sky ? 0 : _world.GroundBottom(nq, nr);
        float x = left ? c.X - Iso.HexW / 2 : c.X;
        var tex = left ? _art.CellWallLeft : _art.CellWallRight;
        for (int level = bottom; level < nat; level++)
        {
            if (!sky && level >= nBottom && level < nTop) continue;   // the neighbour stands in front of this cell
            var kind = _world.CellKind(tx, ty, level);
            float k = Math.Clamp(1f - 0.05f * (nat - 1 - level), 0.6f, 1f);
            var pos = new Vector2(x, c.Y + 5 - (level + 1) * Art.LevelPx);
            sb.Draw(tex[(int)kind], pos, new Color((byte)(tint.R * k), (byte)(tint.G * k), (byte)(tint.B * k), tint.A));
            if (kind == TileKind.IncendiumOre) _glows.Add(WorldToView(pos + new Vector2(8, 9)));
        }
        if (sky || bottom < nBottom)
        {
            int v = (int)(Hash.Mix(_world.Seed, tx, ty, left ? 6 : 7) % Art.FringeVariants);
            sb.Draw((left ? _art.FringeLeft : _art.FringeRight)[v], new Vector2(x, c.Y + 5 - bottom * Art.LevelPx), new Color((byte)(tint.R * 0.7f), (byte)(tint.G * 0.7f), (byte)(tint.B * 0.7f), tint.A));
        }
    }

    static readonly Color[] Palette =
    {
        new(240, 240, 245), new(120, 180, 255), new(255, 140, 120), new(140, 230, 140),
        new(250, 210, 100), new(210, 140, 250), new(110, 225, 220), new(255, 170, 210),
    };
    public static Color PlayerColor(int index) => Palette[((index % Palette.Length) + Palette.Length) % Palette.Length];

    /// <summary>
    /// Anything standing on the ground is drawn just after the diagonal in
    /// front of its feet, so tiles and cliffs nearer the viewer cover it.
    /// </summary>
    /// <remarks>
    /// Depth is in rows. A row whose top points sit above your feet is drawn
    /// before you; those points are 2/3 of a row above each hex's centre.
    /// </remarks>
    static int SlotFor(float depth, int dMin, int dMax) => Math.Clamp((int)MathF.Floor(depth + 2f / 3f), dMin - 1, dMax + 1);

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
        foreach (var (ps, pd, _) in _playerScreens)
        {
            if (pd >= depth) continue; // they're in front
            if (rect.Contains((int)ps.X, (int)ps.Y - 10)) { alpha = 0.45f; break; }
        }
        // Mirror some trees so groves don't look stamped.
        var fx = (Hash.Mix(_world.Seed, t.TileX, t.TileY, 24) & 1) == 0 ? SpriteEffects.None : SpriteEffects.FlipHorizontally;
        sb.Draw(tex, pos, null, Color.White * alpha, 0, new Vector2(tex.Width / 2f, tex.Height - 2), 1f, fx, 0);
    }

    void DrawPlayer(SpriteBatch sb, PlayerVisual p, float darkness)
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
            if (floor != IslandWorld.NoGround)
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

        if (p.Swing >= 0f && p.State.Mode == PlayerMode.Walking)
        {
            // Axe swing: the head arcs from over the shoulder down in front.
            float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
            float angle = side * MathHelper.Lerp(-1.4f, 1.1f, p.Swing);
            var hand = pos + new Vector2(side * 4, -10);
            var icon = _art.Icons[p.SwingItem == ItemId.None ? ItemId.SimpleAxe : p.SwingItem];
            sb.Draw(icon, hand, null, Color.White, angle, new Vector2(side < 0 ? 14 : 2, 13), 0.8f,
                side < 0 ? SpriteEffects.FlipHorizontally : SpriteEffects.None, 0);
        }

        if (darkness > 0.05f)
        {
            // Lantern held out to the side the player faces.
            float side = fx == SpriteEffects.FlipHorizontally ? -1 : 1;
            var lantern = pos + new Vector2(side * 6 - 2, -12);
            sb.Draw(_art.Lantern, lantern, Color.White * alpha);
            if (alpha > 0.05f) _lights.Add(WorldToView(lantern + new Vector2(2, 2)));
        }
    }
}
