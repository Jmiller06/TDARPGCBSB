using System;
using System.Collections.Generic;
using Drift.Core.Items;
using Drift.Core.Sim;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Drift.Iso;

/// <summary>One player as the renderer needs to see them this frame.</summary>
public readonly record struct PlayerVisual(Vector2 WorldPos, PlayerState State, Color Tint, string Name, float Swing = -1f);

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
    readonly List<(Vector2 Screen, float Depth)> _playerScreens = new();

    readonly record struct Actor(int Slot, float Depth, PlayerVisual? Player, Tree? Tree, (int X, int Y)? Sapling = null);

    /// <summary>Trees that were just hit, and until when they shake (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int), double>? ShakeUntil;
    public double Now;
    /// <summary>The tile the local player is aiming at, outlined in this colour.</summary>
    public (int X, int Y, Color Color)? Target;
    readonly List<Vector2> _lights = new();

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
        _playerScreens.Clear();
        foreach (var p in players)
        {
            float depth = Iso.Depth(p.WorldPos.X, p.WorldPos.Y);
            _actors.Add(new Actor(SlotFor(depth, dMin, dMax), depth, p, null));
            if (p.State.Mode == PlayerMode.Walking)
                _playerScreens.Add((Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx), depth));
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
            }
        }
        _actors.Sort((a, b) => a.Slot != b.Slot ? a.Slot.CompareTo(b.Slot) : a.Depth.CompareTo(b.Depth));
        _lights.Clear();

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
                if (kind == TileKind.Sky) continue;
                DrawTile(sb, tx, ty, kind);
                if (Target is { } tg && tg.X == tx && tg.Y == ty)
                {
                    var tt = Iso.HexCenter(tx, ty) - new Vector2(0, _tiles.ColumnTop(tx, ty) * Art.LevelPx);
                    sb.Draw(_art.TileOutline, new Vector2(tt.X - Iso.HexW / 2, tt.Y - Iso.HexH / 2), tg.Color * 0.8f);
                }
                drawn++;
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
    /// The hex column under a point on screen (view pixels), among the given
    /// candidates. A column counts as hit on its top or its walls; the one
    /// nearest the viewer wins.
    /// </summary>
    public (int Q, int R)? PickColumn(Vector2 viewPoint, IEnumerable<(int Q, int R)> candidates)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        (int, int)? best = null;
        int bestRow = int.MinValue, bestTop = int.MinValue;
        foreach (var (q, r) in candidates)
        {
            int top = _tiles.ColumnTop(q, r);
            if (top == IslandWorld.NoGround) continue;
            var c = Iso.HexCenter(q, r);
            float dx = MathF.Abs(p.X - c.X);
            if (dx > Iso.HexW / 2f) continue;
            float topY = c.Y - top * Art.LevelPx;
            float slope = dx * 5f / 16f;
            bool onTop = MathF.Abs(p.Y - topY) <= Iso.HexH / 2f - slope;
            float baseY = c.Y;  // walls reach down to level 0
            bool onWall = p.Y > topY && p.Y <= baseY + Iso.HexH / 2f - slope;
            if (!onTop && !onWall) continue;
            if (r > bestRow || (r == bestRow && top > bestTop)) { best = (q, r); bestRow = r; bestTop = top; }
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
    /// neighbour is open sky, then its top. Placed logs stand on that top as a
    /// half-width hex pillar, about as thick as a tree trunk.
    /// </summary>
    void DrawTile(SpriteBatch sb, int tx, int ty, TileKind kind)
    {
        var c = Iso.HexCenter(tx, ty);
        int nat = _tiles.NaturalHeight(tx, ty);

        DrawWalls(sb, c, tx - 1, ty + 1, left: true, nat, tx, ty);   // south-west edge
        DrawWalls(sb, c, tx, ty + 1, left: false, nat, tx, ty);      // south-east edge

        int variant = (int)(Hash.Mix(_world.Seed, tx, ty, 5) % Art.TileVariants);
        sb.Draw(_art.Tops[(int)kind, variant], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - nat * Art.LevelPx), Color.White);

        int logs = _world.Edits.BlockCount(tx, ty);
        if (logs == 0) return;
        const float edge = Art.LogH / 4f;   // side corners sit a quarter of the height below the centre
        for (int level = nat; level < nat + logs; level++)
        {
            float y = c.Y + edge - (level + 1) * Art.LevelPx;
            sb.Draw(_art.LogWallLeft, new Vector2(c.X - Art.LogW / 2, MathF.Round(y)), Color.White);
            sb.Draw(_art.LogWallRight, new Vector2(c.X, MathF.Round(y)), Color.White);
        }
        int top = nat + logs;
        sb.Draw(_art.LogTop, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2 - top * Art.LevelPx), Color.White);
    }

    void DrawWalls(SpriteBatch sb, Vector2 c, int nq, int nr, bool left, int nat, int tx, int ty)
    {
        bool sky = _tiles.ColumnTop(nq, nr) == IslandWorld.NoGround;
        int from = sky ? 0 : Math.Max(_tiles.NaturalHeight(nq, nr), 0);   // logs don't fill a hex, so they hide no wall
        float x = left ? c.X - Iso.HexW / 2 : c.X;
        var tex = left ? _art.WallLeft : _art.WallRight;
        for (int level = from; level < nat; level++)
        {
            var kind = level == nat - 1 ? WallKind.GrassTop : WallKind.Dirt;
            sb.Draw(tex[(int)kind], new Vector2(x, c.Y + 5 - (level + 1) * Art.LevelPx), Color.White);
        }
        if (sky)
        {
            int v = FaceVariant(tx, ty);
            // At level 0 the grass lip is part of the cliff face itself.
            sb.Draw(left ? _art.LeftFaces[v] : _art.RightFaces[v], new Vector2(x, c.Y + 5), Color.White);
        }
    }

    /// <summary>Bigger islands get deeper cliffs, with some tile-to-tile variety.</summary>
    int FaceVariant(int tx, int ty)
    {
        float radius = _world.IslandAtTile(tx, ty)?.Radius ?? 4f;
        int v = (int)(radius / 6f) + (Hash.Unit(_world.Seed, tx, ty, 6) > 0.6f ? 1 : 0);
        return Math.Clamp(v, 0, Art.FaceVariants - 1);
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
        else if (a.Sapling is { } sp)
        {
            var b = Iso.HexCenter(sp.X, sp.Y) - new Vector2(0, _tiles.ColumnTop(sp.X, sp.Y) * Art.LevelPx);
            sb.Draw(_art.Sapling, new Vector2(MathF.Round(b.X) - _art.Sapling.Width / 2, MathF.Round(b.Y) - _art.Sapling.Height + 1), Color.White);
        }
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
        foreach (var (ps, pd) in _playerScreens)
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
            int floor = _world.ColumnTopAtPixel(p.WorldPos.X, p.WorldPos.Y);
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
            var icon = _art.Icons[ItemId.SimpleAxe];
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
