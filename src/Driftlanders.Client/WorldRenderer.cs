using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;

/// <summary>One player as the renderer needs to see them this frame.</summary>
public readonly record struct PlayerVisual(Vector2 WorldPos, PlayerState State, Color Tint, string Name, float Swing = -1f, ItemId SwingItem = ItemId.None, ItemId Held = ItemId.None, float Walk = -1f, float Slash = -1f, float SlashAngle = 0f, float Hurt = -1f, IReadOnlyDictionary<DollLayer, string>? Worn = null, HandsShown Hands = default);

/// <summary>What a player has in their main and off hand (0.4.1), and whether the off hand's item is out (left Alt).</summary>
public readonly record struct HandsShown(ItemId Main, ItemId Off, bool OffOut);

/// <summary>A creature as drawn this frame: eased position, and how far it has walked since it last stood still (for its legs).</summary>
public readonly record struct MobVisual(Vector2 WorldPos, float Z, Mob Mob, float Walked, float Air = 0f);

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
public sealed partial class WorldRenderer
{
    public const int ViewW = 640, ViewH = 360;
    const int FaceMargin = 8;      // extra half rows above the view, for cliff faces hanging into it
    const int LightMargin = 4;     // extra columns to each side at night, for torches whose light reaches into the view
    const int TallMargin = 12;     // extra half rows below the view, for trees reaching up into it
    const int DeepMargin = 18;     // the same above the view underground, for the floors of deep caves (0.4.4)
    const int HighMargin = (IslandWorld.MaxLevel * Art.LevelPx + Iso.HalfRow - 1) / Iso.HalfRow;   // and below it, for the hills of Rocky islands and towers (0.4.4)

    readonly IslandWorld _world;
    readonly TerrainCache _tiles;
    readonly UndergroundView _under;
    readonly FacePicker _picker;
    readonly Art _art;
    readonly PixelFont _font;
    // Things that stand up off the ground (players, trees), sorted into the tile order.
    readonly List<Actor> _actors = new();
    readonly List<(Vector2 Screen, float Depth, float Z)> _playerScreens = new();

    /// <summary>How strongly a player shows through what stands in front of them.</summary>
    public const float BodyGhostAlpha = 0.4f;
    RenderTarget2D? _ghostPic;   // the ghost pass's players, drawn whole before being laid over see-through

    readonly record struct Actor(float Depth, PlayerVisual? Player, Tree? Tree, (int Q, int R)? Sapling = null, Drop? Drop = null, WallPiece? Wall = null, MobVisual? Mob = null, (Texture2D Tex, Vector2 At, Color Color)? Sprite = null, SeenTag Tag = default, int Level = 0);

    /// <summary>Puts the world's pictures in order: see <see cref="DrawOrder"/>.</summary>
    readonly Painter _paint = new();

    /// <summary>The creatures to draw, set before <see cref="DrawWorld"/>.</summary>
    public IReadOnlyList<MobVisual> Mobs = Array.Empty<MobVisual>();

    /// <summary>A quarter of a wall section (0 is nearest its home hex), cut up so players sort in front of or behind each part.</summary>
    readonly record struct WallPiece(Vector2 Foot, int Dir, int Quarter, Color Color, float ClipTop = float.MinValue, bool Covered = false, DoorLeaf? Door = null, bool Fence = false, bool Bare = false, bool Window = false, (Texture2D Tex, Vector2 At)? Sprite = null, SeenTag Tag = default, bool Stone = false, int Level = 0, float Depth = 0f, int Trim = 0, bool Marble = false, Wood Wood = Wood.Oak, int Oath = 0, bool Basalt = false);

    /// <summary>A wall that would be built: from a cell, toward a neighbour direction (0 to 5), so many steps. Drawn see-through.</summary>
    public (int Q, int R, int Level, int Dir, int Length, Color Color)? GhostWall;
    /// <summary>A second run shown with it: an east-west row being swapped that starts and ends between hexes (0.3.1).</summary>
    public (int Q, int R, int Level, int Dir, int Length, Color Color)? GhostWall2;

    /// <summary>Oak Wall Stairs that would be built, drawn see-through.</summary>
    public (WallStair Stair, Color Color)? GhostWallStairs;
    /// <summary>Oak Wall Stairs picked out (the hatchet is on them): drawn over with this tint.</summary>
    public (WallStair Stair, Color Color)? StairsTarget;

    /// <summary>What the wall being placed is made of.</summary>
    public WallKind GhostWallKind;
    /// <summary>A cell to mark (where a wall starts, or would): outlined in this colour.</summary>
    public (int Q, int R, int Level, Color Color)? Marker;
    bool MarkerOnWallTop => Marker is { } m && !_world.Edits.BlockAt(m.Q, m.R, m.Level).IsSolid() && !_world.IsSolid(m.Q, m.R, m.Level - 1) && IsWallTop(m.Q, m.R, m.Level - 1);
    /// <summary>Should PickFace offer wall sections? Only while holding something that acts on them.</summary>
    public bool PickWalls;
    /// <summary>Holding a platform: point at the ground round a block, not the block's side (see FacePicker).</summary>
    public bool GroundRoundBlocks { get => _picker.GroundRoundBlocks; set => _picker.GroundRoundBlocks = value; }

    /// <summary>Trees that were just hit, and until when they shake (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int), double>? ShakeUntil;
    public double Now;
    /// <summary>The tile the local player is aiming at, outlined in this colour.</summary>
    /// <summary>The selected face, outlined.</summary>
    public (Pick Pick, Color Color)? Target;

    /// <summary>The block (or ground, or seed) in hand, shown see-through where the mouse points: in its own colours if it can go there, else red (0.5.2).</summary>
    public (Pick Pick, bool Can)? GhostAt;

    /// <summary>The cells a drag of platforms, ground or blocks would fill, shown see-through in this colour (0.5.2).</summary>
    public (List<(int Q, int R, int Level)> Cells, BlockKind Kind, Color Color)? GhostCells;

    /// <summary>With a seed in hand: its picture, shown lying at the spot. Null for anything that is a block.</summary>
    public Texture2D? GhostSeed;
    /// <summary>With Target: also outline the whole block it belongs to (in yellow), as for a face under the mouse.</summary>
    public bool TargetBlock;
    /// <summary>Is the local player underground this frame? (See UndergroundView.)</summary>
    public bool Underground => _under.IsUnderground;
    /// <summary>Draw as if above ground, or as if underground, whatever is the case (for the fade between the two).</summary>
    public UndergroundView.Forced ForceView { get => _under.Force; set => _under.Force = value; }
    /// <summary>Will the local player (Viewer) count as underground when the world is next drawn?</summary>
    public bool WillBeUnderground() => Viewer is { } v && _under.Check(v);
    /// <summary>A tree to outline (the one an axe would chop), by its hex, and in what colour.</summary>
    public (int Q, int R, Color Color)? TreeTarget;
    static readonly Color BlockYellow = new(255, 226, 60);
    /// <summary>How strongly the black rim around each level patch of ground is drawn.</summary>
    const float RimAlpha = 0.8f;
    /// <summary>How much shows of a see-through cell while it is the one selected.</summary>
    const float HotAlpha = 0.5f;
    /// <summary>How solid a hidden wall, post or block of ground is drawn while the local player is pushed up against it.</summary>
    const float TouchAlpha = 0.3f;
    /// <summary>Which block the ghost preview shows.</summary>
    public BlockKind GhostKind = BlockKind.OakLog;
    readonly List<LightSource> _lights = new();
    readonly List<Vector2> _glows = new();
    /// <summary>Cells of ground just hit with a tool, and until when they jolt (in <see cref="Now"/> seconds).</summary>
    public IReadOnlyDictionary<(int, int, int), double>? GroundHitUntil;
    /// <summary>Puffs of smoke from kilns (0.2.4): the kiln's cell and when it puffed.</summary>
    public IReadOnlyList<(int Q, int R, int Level, double At)>? Puffs;
    public const double PuffSeconds = 2.2;

    /// <summary>Things nothing breaks that a tool just struck (0.4.2): the cell and when.</summary>
    public IReadOnlyList<(int Q, int R, int Level, double At)>? Shimmers;
    public const double ShimmerSeconds = 0.55;
    static readonly Color ShimmerBlue = new(90, 175, 255), ShimmerSpark = new(225, 245, 255);

    /// <summary>
    /// The blue shimmer on something nothing can break when a tool strikes it (Miller, 0.4.2): the block washes pale
    /// blue and fades, while a bright band sweeps up across it and a few sparks wink.
    /// </summary>
    void DrawShimmers(Painter sb)
    {
        if (Shimmers == null || _world == null) return;
        foreach (var (q, r, level, at) in Shimmers)
        {
            float t = (float)((Now - at) / ShimmerSeconds);
            if (t < 0 || t >= 1 || !_under.Shows((q, r, level))) continue;
            float glow = (1f - t) * (1f - t);
            var c = Iso.HexCenter(q, r);
            var kind = _world.Edits.BlockAt(q, r, level);
            // A white-blue flash on the blow, settling to pale blue as it fades.
            var wash = Color.Lerp(ShimmerSpark, ShimmerBlue, MathF.Min(1f, t * 4f)) * (0.8f * glow);
            bool block = kind != BlockKind.None && (kind.IsSolid() || kind.IsFurniture());
            float across = block ? BlockCatalog.Get(kind).Radius * 2f : Iso.HexW - 6;
            if (block) { DrawLog(sb, c, level, wash, kind); DrawLog(sb, c, level, wash * 0.6f, kind); }   // twice: a white pillar takes a lot of blue
            else if (!_world.GroundAt(q, r, level))
            {
                // A platform or floor slices (Cosmium): a wash over a hex lying on the floor of the cell (a low platform a quarter up).
                float lift = kind.IsLowPlatform() ? Art.PlatformThick : 0;
                var flat = new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - level * Art.LevelPx - lift);
                var hex = _art.ShapeOf(_art.Tops[(int)TileKind.Grass, 0]);
                sb.Draw(hex, flat, wash * 0.7f);
            }
            else
            {
                const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
                var tk = _world.CellKind(q, r, level);
                var walls = _art.CellWalls[(int)tk];
                var wallAt = new Vector2(c.X - W / 2, c.Y - (level + 1) * Art.LevelPx);
                for (int f = 0; f < 3; f++)
                {
                    var part = Art.FaceRect(f, W, WallH);
                    sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, wash);
                }
                sb.Draw(_art.Tops[(int)tk, 0], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx), wash);
            }
            // A band of light climbing from the foot of the cell over its top, and sparks along it.
            float band = (block ? c.Y + 2 : c.Y + Iso.HexH / 2) - level * Art.LevelPx - t * (Art.LevelPx + (block ? 6 : Iso.HexH));
            int sparks = block ? 4 : 7;
            for (int i = 0; i < sparks; i++)
            {
                float u = (i + 0.5f) / sparks - 0.5f;
                float sx = c.X + u * across;
                float sy = band - u * (block ? 2f : 6f) + (Hash.Unit(q * 7 + i, r, level, 91) - 0.5f) * 3f;
                float wink = MathF.Max(0f, MathF.Sin((t * 3f + i * 0.37f) * MathF.PI));
                if (wink <= 0.05f) continue;
                var spark = ShimmerSpark * MathF.Min(1f, wink * glow * 1.4f + 0.25f * (1f - t));
                int px = (int)MathF.Round(sx), py = (int)MathF.Round(sy);
                sb.Draw(_art.Pixel, new Rectangle(px, py, 1, 1), spark);
                if (wink > 0.6f)
                {
                    // At its brightest a spark is a little four-point star.
                    sb.Draw(_art.Pixel, new Rectangle(px - 1, py, 3, 1), spark * 0.6f);
                    sb.Draw(_art.Pixel, new Rectangle(px, py - 1, 1, 3), spark * 0.6f);
                }
            }
        }
    }

    /// <summary>Black smoke drifting up out of a kiln's open top, spreading and thinning as it goes.</summary>
    void DrawSmoke(Painter sb)
    {
        if (Puffs == null) return;
        foreach (var (q, r, level, at) in Puffs)
        {
            float t = (float)((Now - at) / PuffSeconds);
            if (t < 0 || t >= 1 || !_under.Shows((q, r, level))) continue;
            var c = Iso.HexCenter(q, r) - new Vector2(0, (level + IslandWorld.KilnTop) * Art.LevelPx);
            for (int i = 0; i < 4; i++)
            {
                float ti = t * 1.25f - i * 0.08f;
                if (ti <= 0 || ti >= 1) continue;
                float sway = MathF.Sin(ti * 5f + i * 1.7f + q) * (2f + ti * 3f) + (i - 1.5f) * 1.5f * ti;
                float size = 0.55f + ti * 0.9f + (i & 1) * 0.15f;
                var p = new Vector2(MathF.Round(c.X + sway), MathF.Round(c.Y - 1 - ti * 26f));
                sb.Draw(_art.Smoke, p, null, new Color(26, 24, 30) * (0.85f * (1f - ti) * MathF.Min(1f, ti * 8f)), 0f, new Vector2(4.5f, 4.5f), size, SpriteEffects.None, 0);
            }
        }
    }

    /// <summary>
    /// The local player (world position and height). Ground between them and
    /// the camera is drawn see-through, so they can be seen underground and
    /// behind cliffs.
    /// </summary>
    public (float X, float Y, float Z)? Viewer;
    /// <summary>Edge sense (Miller, 0.4.4): big drops near you are rimmed in amber and red. Off by default; on while you crouch.</summary>
    public bool EdgeSense;
    /// <summary>
    /// How much shows of a see-through cell: the ones right against the space
    /// you're in (its near wall and roof) enough to tell what they are, the
    /// rest of what's in the way only faintly.
    /// </summary>
    const float ShellAlpha = 0.28f, GhostAlpha = 0.10f;
    /// <summary>What shows where a ghosted cell is cut away from solid ground behind or under it.</summary>
    static readonly Color CutColor = new(9, 9, 13);
    /// <summary>Round an open hole, how bright the cut through solid ground is drawn, against the ground's own colour.</summary>
    const float HoleCutShade = 0.3f;

    /// <summary>
    /// The level that is drawn at full brightness; each level below it is 10%
    /// darker. It follows the local player down, so the ground around them
    /// keeps the same clear steps of shade however deep they are.
    /// </summary>
    public float ShadeRef = 0f;
    /// <summary>How bright ground level with your feet is drawn.</summary>
    const float FootShade = 0.92f;

    /// <summary>Is this cell of ground drawn see-through this frame?</summary>
    public bool IsRaisedWall(int q, int r, int level) => _under.Blocker((q, r, level));

    /// <summary>Underground: is this cell of ground one the local player can see some face of, or is pressed up against?</summary>
    public bool InSight(int q, int r, int level) => _under.SeenCell((q, r, level)) || _under.Touched((q, r, level));
    /// <summary>How solid a hidden block is drawn when it is in the way of a step the player could take.</summary>
    const float BlockerAlpha = 0.45f;
    public bool IsGhost(int q, int r, int level) => _under.Ghost.Contains((q, r, level));

    public Vector2 Camera;   // iso screen position at the centre of the view

    /// <summary>The highest level drawn (Creator Canvas layer selector, 0.4.2); everything above is left out, and can't be picked.</summary>
    /// <summary>Set by the game when night darkness will be laid over the world: then the glow mask is drawn (0.4.3).</summary>
    public bool WantGlow;
    /// <summary>
    /// Where something that always looks fully lit (Cosmium, 0.4.3) shows in the last world drawn, in white, the size of
    /// the picture the world went to; only good while <see cref="GlowReady"/>.
    /// </summary>
    public RenderTarget2D? GlowMask { get; private set; }
    public bool GlowReady { get; private set; }

    void DrawGlowMask(SpriteBatch sb, Matrix m)
    {
        GlowReady = false;
        if (!WantGlow || !_paint.AnyGlow(_art.GlowMaskOf)) { _paint.KeepForMask = false; _paint.Begin(); return; }
        var gd = sb.GraphicsDevice;
        var back = gd.GetRenderTargets();
        var to = back.Length > 0 ? back[0].RenderTarget as RenderTarget2D : null;
        int w = to?.Width ?? gd.PresentationParameters.BackBufferWidth, h = to?.Height ?? gd.PresentationParameters.BackBufferHeight;
        if (GlowMask == null || GlowMask.Width != w || GlowMask.Height != h) { GlowMask?.Dispose(); GlowMask = new RenderTarget2D(gd, w, h); }
        gd.SetRenderTarget(GlowMask);
        gd.Clear(Color.Transparent);
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
        _paint.FlushMask(sb, _art.GlowMaskOf);
        sb.End();
        gd.SetRenderTarget(to);
        _paint.KeepForMask = false;
        GlowReady = true;
    }

    public int MaxShownLevel { get => _paint.MaxLevel; set => _paint.MaxLevel = value; }
    public float Zoom = 1f;
    public int TilesDrawn { get; private set; }
    /// <summary>How many pictures the last frame's world was made of.</summary>
    public int PicturesDrawn { get; private set; }

    /// <summary>--no-atlas (0.5): every picture is drawn from its own texture, as before 0.5 (to rule the shared sheet out when something looks wrong).</summary>
    public static bool NoAtlas;

    public WorldRenderer(IslandWorld world, Art art, PixelFont font)
    {
        _world = world;
        _paint.Atlas = NoAtlas ? null : art.Atlas;
        _tiles = new TerrainCache(world);
        _under = new UndergroundView(world, _tiles);
        _picker = new FacePicker(world, _tiles, _under, (c, level, kind) =>
        {
            var (sprite, _, at) = LoosePose(c, level, kind);
            return new Rectangle((int)at.X, (int)at.Y, sprite.Width, sprite.Height);
        });
        _art = art;
        _font = font;
    }

    public TerrainCache Tiles => _tiles;
    /// <summary>Lantern and torch positions from the last Draw, in view pixels. Z is a number of the light's own that stays the same wherever the camera is (it sets the pace of its shimmer).</summary>
    public IReadOnlyList<LightSource> Lights => _lights;
    /// <summary>Small glows from the last Draw (Incendium showing in the rock), in view pixels.</summary>
    public IReadOnlyList<Vector2> Glows => _glows;

    /// <summary>
    /// How many pixels of the picture being drawn into there are per view pixel. Zoomed out, the
    /// world is drawn into a bigger picture (2 at half zoom) so that every pixel of the art still
    /// gets a pixel of its own: squeezed straight into the 640x360 view, one-pixel outlines fell
    /// between its pixels and flickered in and out as the camera moved.
    /// </summary>
    public int RenderScale = 1;

    /// <summary>The scale to draw the world's own picture at for a zoom level.</summary>
    public static int RenderScaleFor(float zoom) => zoom >= 1f ? 1 : Math.Clamp((int)MathF.Ceiling(1f / zoom - 0.001f), 1, 4);

    Matrix CameraMatrix(float parallax = 1f)
    {
        var cam = Camera * parallax;
        // Keep pixels crisp: the camera sits on a whole pixel of what is being drawn into.
        float step = Zoom * RenderScale;
        if (step >= 1f) cam = new Vector2(MathF.Round(cam.X * step) / step, MathF.Round(cam.Y * step) / step);
        return Matrix.CreateTranslation(-cam.X, -cam.Y, 0) * Matrix.CreateScale(Zoom, Zoom, 1) * Matrix.CreateTranslation(ViewW / 2f, ViewH / 2f, 0);
    }

    /// <summary>View pixels to pixels of the picture being drawn into.</summary>
    Matrix ToTarget => Matrix.CreateScale(RenderScale, RenderScale, 1);
    /// <summary>World (screen-space) coordinates to pixels of the picture being drawn into.</summary>
    Matrix DrawMatrix(float parallax = 1f) => CameraMatrix(parallax) * ToTarget;

    public Vector2 WorldToView(Vector2 screen) => Vector2.Transform(screen, CameraMatrix());
    public (int Q, int R) CameraTile
    {
        get
        {
            var w = Iso.ToWorld(Camera.X, Camera.Y);
            return Hex.FromPixel(w.X, w.Y);
        }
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
    /// <summary>The hex under a point of the view, taken at the height of the bottom of cells at this level.</summary>
    /// <summary>The world point under a point of the view at the bottom of cells at this level.</summary>
    public (float X, float Y) WorldAtLevel(Vector2 viewPoint, int level)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())) + new Vector2(0, level * Art.LevelPx);
        var w = Iso.ToWorld(p.X, p.Y);
        return (w.X, w.Y);
    }

    public (int Q, int R) HexAtLevel(Vector2 viewPoint, int level)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())) + new Vector2(0, level * Art.LevelPx);
        var w = Iso.ToWorld(p.X, p.Y);
        return Hex.FromPixel(w.X, w.Y);
    }

    /// <summary>The hex under a point of the view at the bottom of cells at this level, and which of its six floor pieces the point is in.</summary>
    /// <remarks>Pieces are cut as <paramref name="shape"/> says, or with none given as the floor there is (0.4.2: kites or triangles).</remarks>
    public (int Q, int R, int Piece) FloorPieceAtLevel(Vector2 viewPoint, int level, FloorShape? shape = null)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())) + new Vector2(0, level * Art.LevelPx);
        var w = Iso.ToWorld(p.X, p.Y);
        var (q, r) = Hex.FromPixel(w.X, w.Y);
        var c = Iso.HexCenter(q, r);
        int piece = ItemUse.FloorPiece(p.X - c.X, p.Y - c.Y, k => { var n = Iso.HexCenter(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr); return (n.X, n.Y); },
            shape ?? _world.Edits.ShapeAt(q, r, level));
        return (q, r, piece);
    }

    /// <summary>With a platform in hand: the space a platform lies in under the mouse, as a whole block (0.4.1). See FacePicker.</summary>
    public Pick? PickPlatformSpace(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept) =>
        _picker.PlatformSpacePick(Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())), columns, accept);

    /// <summary>Is the mouse on the top half of the side the pick names (0.4.1)? See FacePicker.OnTopHalf.</summary>
    public bool OnTopHalf(Vector2 viewPoint, Pick pick) => _picker.OnTopHalf(Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())), pick);

    /// <summary>Which edge of the top the pick names the mouse is nearest: the side (0 to 5) a ladder hangs down from there (0.4.4).</summary>
    public sbyte EdgeOfTop(Vector2 viewPoint, Pick top)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        var c = Iso.HexCenter(top.Q, top.R);
        return FacePicker.SideToward(p.X - c.X, p.Y - (c.Y - (top.Level + 1) * Art.LevelPx));
    }

    /// <summary>A platform in hand: a platform under the mouse is outlined as the whole space it lies in (0.4.1).</summary>
    public bool PlatformAsBlock;

    /// <summary>...and the mouse is on its planks: the plank of the side pointed at is outlined, not the face of the space (0.4.4).</summary>
    public bool OnPlanks;

    public Pick? PickFace(Vector2 viewPoint, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept, bool pickGhosts = false) =>
        _picker.PickFace(Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix())), columns, accept, pickGhosts, PickWalls);

    /// <summary>Draws islands and players. <paramref name="darkness"/> 0..1 decides whether lanterns show.</summary>
    public void DrawWorld(SpriteBatch sb, IReadOnlyList<PlayerVisual> players, float darkness)
    {
        var m = DrawMatrix();
        long perf = Perf.Begin();
        _drawn.Clear();
        float halfW = ViewW / 2f / Zoom, halfH = ViewH / 2f / Zoom;
        float left = Camera.X - halfW, right = Camera.X + halfW, top = Camera.Y - halfH, bottom = Camera.Y + halfH;

        // Visible half rows, and the columns whose hexes can show in view.
        int dMin = (int)MathF.Floor(top / Iso.HalfRow) - 2 - (Viewer is { Z: < -1f } ? DeepMargin : FaceMargin);
        int dMax = (int)MathF.Ceiling(bottom / Iso.HalfRow) + 2 + TallMargin;
        int dHigh = Math.Max(dMax, (int)MathF.Ceiling(bottom / Iso.HalfRow) + 2 + HighMargin);
        int qMin = (int)MathF.Floor((left - Iso.HexW) / Iso.ColW), qMax = (int)MathF.Ceiling((right + Iso.HexW) / Iso.ColW);
        // In the dark a torch just off the side of the view still lights ground inside it, so the
        // columns out to a light's reach are drawn too: otherwise its pool would pop out at the edge.
        if (darkness > 0.05f) { qMin -= LightMargin; qMax += LightMargin; }

        ListActors(players, dMin, dMax, dHigh, qMin, qMax, bottom);

        // Everything is handed to the painter in whatever order it comes; the painter puts it in the one
        // order that decides what covers what (see DrawOrder), and only then is anything drawn.
        Perf.End("world: walls, doors, trees listed", perf); perf = Perf.Begin();
        int drawn = RecordTiles(dMin, dMax, dHigh, qMin, qMax, bottom);
        Perf.End("world: tiles worked out", perf); perf = Perf.Begin();
        foreach (var actor in _actors) DrawActor(_paint, actor, darkness);
        PicturesDrawn = _paint.Count;
        Perf.End("world: actors worked out", perf); perf = Perf.Begin();

        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
        _paint.KeepForMask = WantGlow;
        _paint.Flush(sb, it =>
        {
            if (it.Kind == 2) _drawn.Add(new Drawn(it.Tex, it.Pos.X, it.Pos.Y, it.Src, it.Flip, it.Tag, it.Color.A < 200));
            else _drawn.Add(new Drawn(null, it.Dest.X, it.Dest.Y, new Rectangle(0, 0, it.Dest.Width, it.Dest.Height), false, it.Tag, it.Color.A < 200));
        });
        _paint.Direct(sb);
        DrawSmoke(_paint);
        DrawShimmers(_paint);
        DrawPreviewOver(_paint, darkness);
        // The selection goes over everything, so it's never lost behind what stands in front.
        if (Target is { Pick.IsWall: false } sel) { DrawDepthMarker(_paint, sel.Pick); DrawOutline(_paint, sel.Pick, sel.Color); }
        // A wall or door being started on top of a wall: that wall's top edge is marked, like any other selection of it.
        if (Marker is { } onWallTop && MarkerOnWallTop) DrawWallTopBorder(_paint, onWallTop.Q, onWallTop.R, onWallTop.Level - 1, onWallTop.Color);
        sb.End();
        Perf.End("world: sorted and sent to the card", perf); perf = Perf.Begin();
        DrawGlowMask(sb, m);
        RedrawPlayersOverSelection(sb, m, darkness);
        DrawPlayerGhosts(sb, m, darkness);
        DrawNames(sb);

        Perf.End("world: glow mask, ghosts, names", perf);
        TilesDrawn = drawn;
        var (ctx, cty) = CameraTile;
        _tiles.Trim(ctx, cty, Zoom < 1f ? 4 : 3);
    }

    /// <summary>
    /// Works out the underground view, then lists what stands in the rows in view and is drawn among the tiles in depth
    /// order: players, creatures, drops, trees, saplings, walls, wall stairs, doors and the previews of walls being placed.
    /// </summary>
    void ListActors(IReadOnlyList<PlayerVisual> players, int dMin, int dMax, int dHigh, int qMin, int qMax, float bottom)
    {
        _under.Build(players, Viewer);
        _actors.Clear();
        _playerScreens.Clear();
        foreach (var p in players)
        {
            // Underground, only those in the same space show (the local player always does).
            bool me = Viewer is { } vw && MathF.Abs(vw.X - p.State.X) < 0.5f && MathF.Abs(vw.Y - p.State.Y) < 0.5f;
            if (!me && p.State.Mode is PlayerMode.Walking or PlayerMode.Dead && !_under.InSpaceAt(p.WorldPos.X, p.WorldPos.Y, p.State.Z)) continue;
            if (!me && p.State.Mode is not (PlayerMode.Walking or PlayerMode.Dead) && _under.IsUnderground) continue;
            float depth = Iso.Depth(p.WorldPos.X, p.WorldPos.Y);
            _actors.Add(new Actor(depth, p, null));
            if (p.State.Mode == PlayerMode.Walking)
                _playerScreens.Add((Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx), depth, p.State.Z));
        }
        foreach (var mob in Mobs)
        {
            float depth = Iso.Depth(mob.WorldPos.X, mob.WorldPos.Y);
            if (depth < dMin - 1 || depth > dMax + 1 || !_under.InSpaceAt(mob.WorldPos.X, mob.WorldPos.Y, mob.Z)) continue;
            _actors.Add(new Actor(depth, null, null, Mob: mob));
        }
        foreach (var drop in _world.Drops.All)
        {
            float depth = Iso.Depth(drop.X, drop.Y);
            if (depth < dMin - 1 || depth > dMax + 1 || !_under.InSpaceAt(drop.X, drop.Y, drop.Z)) continue;
            _actors.Add(new Actor(depth, null, null, null, drop));
        }
        for (int d = dMin; d <= dMax; d++)
        {
            for (int tx = qMin; tx <= qMax; tx++)
            {
                if (((d - tx) & 1) != 0) continue;
                int ty = (d - tx) >> 1;
                if (_under.IsUnderground) { }   // no trees or saplings down there
                else if (_tiles.TreeAt(tx, ty) is { } tree)
                    _actors.Add(new Actor(Iso.Depth(tree.X, tree.Y), null, tree));
                else if (_world.Edits.HasSapling(tx, ty))
                    _actors.Add(new Actor(d, null, null, (tx, ty)));
                if (_world.Edits.WallCount > 0)
                    foreach (var (dir, level) in _world.Edits.WallsFrom(tx, ty))
                    {
                        AddWall(tx, ty, dir, level, Tint(level + 1), 0f, real: true);
                        if (Target is { Pick: { IsWall: true } wp, Color: var wc } && wp.Q == tx && wp.R == ty && wp.WallDir == dir && wp.Level == level)
                            AddWall(tx, ty, dir, level, wc * 0.45f, 0.01f);
                    }
                foreach (var flight in _world.Edits.WallStairsFrom(tx, ty)) AddWallStairs(flight, Tint(flight.Level + 1), 0f, real: true);
            }
        }
        // Further down than that only what is tall reaches into view: the walls and wall stairs of a tower, with the
        // tiles under them (0.5: they were left out there, so a tower near the bottom of the view lost its walls).
        if (_world.Edits.WallCount > 0)
            for (int d = dMax + 1; d <= dHigh; d++)
                for (int tx = qMin; tx <= qMax; tx++)
                {
                    if (((d - tx) & 1) != 0) continue;
                    int ty = (d - tx) >> 1;
                    foreach (var (dir, level) in _world.Edits.WallsFrom(tx, ty))
                        if (d * Iso.HalfRow - (level + 1) * Art.LevelPx <= bottom + 2 * Iso.HexH) AddWall(tx, ty, dir, level, Tint(level + 1), 0f, real: true);
                    foreach (var flight in _world.Edits.WallStairsFrom(tx, ty))
                        if (d * Iso.HalfRow - (flight.Level + 1) * Art.LevelPx <= bottom + 2 * Iso.HexH) AddWallStairs(flight, Tint(flight.Level + 1), 0f, real: true);
                }
        AddDoors(dMin, dMax, dHigh, bottom);
        if (StairsTarget is { } aimed) AddWallStairs(aimed.Stair, aimed.Color * 0.55f, 0.02f, overlay: true);
        int previews = _actors.Count;
        if (GhostWallStairs is { } gs) AddWallStairs(gs.Stair, gs.Color * 0.6f, 0.02f);
        AddGhostDoor();
        foreach (var ghost in new[] { GhostWall, GhostWall2 })
        if (ghost is { } gw)
        {
            for (int i = 0; i < gw.Length; i++)
            {
                var (sq, sr, sd) = Hex.RunSection(gw.Q, gw.R, gw.Dir, i);
                var (hx, hy, hd) = WorldEdits.WallHome(sq, sr, sd);
                AddWall(hx, hy, hd, gw.Level, gw.Color * 0.6f, 0.01f, GhostWallKind);
            }
        }
        _ghostActors.Clear();
        for (int i = previews; i < _actors.Count; i++) _ghostActors.Add(_actors[i]);
        _lights.Clear();
        _bakesLeft = BakesPerFrame;
        _drawFrame++;
        _glows.Clear();
    }

    /// <summary>Hands every tile in view to the painter, with the marker and the preview of the block in hand. Returns how many tiles had something to draw.</summary>
    int RecordTiles(int dMin, int dMax, int dHigh, int qMin, int qMax, float bottom)
    {
        var ghostHex = GhostSpot() is { } spot ? (spot.Q, spot.R) : ((int, int)?)null;
        var dragged = GhostCells is { } gc ? System.Linq.Enumerable.ToLookup(gc.Cells, c => (c.Q, c.R)) : null;
        _paint.Begin();
        int drawn = 0;
        for (int d = dMin; d <= dHigh; d++)
        {
            for (int tx = qMin; tx <= qMax; tx++)
            {
                if (((d - tx) & 1) != 0) continue;
                int ty = (d - tx) >> 1;
                if (d > dMax && d * Iso.HalfRow - _tiles.BuiltTop(tx, ty) * Art.LevelPx > bottom + 2 * Iso.HexH) continue;   // so far down, only what is tall reaches into view
                _noteCell = (tx, ty);
                if (DrawTile(_paint, tx, ty)) drawn++;
                _noteCell = null;
                if (Marker is { } mk && mk.Q == tx && mk.R == ty && !MarkerOnWallTop)
                {
                    // A marker lies on the top of what is under its cell: it takes that thing's place, just after it.
                    bool onBlock = _world.Edits.BlockAt(mk.Q, mk.R, mk.Level).IsSolid();
                    var mc = Iso.HexCenter(tx, ty) - new Vector2(0, (mk.Level + (onBlock ? 1 : 0)) * Art.LevelPx);
                    _paint.Cell(onBlock ? mk.Level : mk.Level - 1, d + 0.001f);
                    if (onBlock) _paint.Draw(_art.LogOutline, new Vector2(mc.X - Art.LogW / 2, mc.Y - Art.LogH / 2), mk.Color * 0.9f);
                    else _paint.Draw(_art.TileOutline, new Vector2(mc.X - Iso.HexW / 2, mc.Y - Iso.HexH / 2), mk.Color * 0.8f);
                }
                if (ghostHex == (tx, ty)) DrawGhostPiece(_paint);
                if (dragged != null) foreach (var at in dragged[(tx, ty)]) DrawGhostCellAt(_paint, at);
            }
        }
        return drawn;
    }

    /// <summary>Where the block, ground or seed in hand shows, and as which kind of block (a platform high or low, a ladder on its side).</summary>
    (int Q, int R, int Level, BlockKind Kind)? GhostSpot()
    {
        if (GhostAt is not { Pick: { IsWall: false } pick }) return null;
        if (GhostSeed == null && GhostFill != TileKind.Sky) { var (fq, fr, fl) = pick.PlaceCell; return (fq, fr, fl, BlockKind.None); }
        if (GhostSeed == null)
        {
            if (GhostKind.IsPlatform() && ItemUse.PlatformCell(_world, pick) is { } deck) return (deck.Q, deck.R, deck.Level, GhostKind.AsPlatform(deck.High));   // high or low (0.4.1)
            if (GhostKind.IsLadder() && ItemUse.LadderSpot(_world, pick) is { } rungs) return (rungs.Q, rungs.R, rungs.Level, rungs.Kind);   // against that side, or under the chain (0.4.4)
            if (GhostKind.TorchFace() >= 0) return (pick.Q, pick.R, pick.Level, GhostKind);
        }
        var (q, r, level) = ItemUse.BlockCell(_world, pick);
        return (q, r, level, GhostKind);
    }

    /// <summary>The see-through preview of the block, ground or seed in hand. Red where it can't go.</summary>
    void DrawGhostPiece(Painter sb, float strength = 1f)
    {
        if (GhostSpot() is not { } at || GhostAt is not { } g) return;
        var own = (g.Can ? Color.White : new Color(255, 110, 110)) * strength;   // in its own colours, so you see which it is, also on grass
        var c = Iso.HexCenter(at.Q, at.R);
        if (GhostSeed is { } seed)
        {
            sb.Cell(at.Level, c.Y / Iso.HalfRow + 0.002f);
            sb.Draw(seed, c - new Vector2(seed.Width / 2, at.Level * Art.LevelPx + seed.Height - 4), own * 0.75f);
        }
        else if (GhostFill != TileKind.Sky) DrawGhostCell(sb, c, at.Level, GhostFill, own * 0.6f);
        else DrawLog(sb, c, at.Level, own * 0.6f, at.Kind, 0.002f);
    }

    /// <summary>One cell of a drag's preview (see <see cref="GhostCells"/>).</summary>
    void DrawGhostCellAt(Painter sb, (int Q, int R, int Level) at, float strength = 1f)
    {
        if (GhostCells is not { } g) return;
        var c = Iso.HexCenter(at.Q, at.R);
        if (g.Kind == BlockKind.None) DrawGhostCell(sb, c, at.Level, GhostFill, g.Color * (0.6f * strength));
        else DrawLog(sb, c, at.Level, g.Color * (0.6f * strength), g.Kind, 0.002f);
    }

    /// <summary>
    /// The preview once more over everything, fainter: behind a tree or a wall you still see what you are about to
    /// put down and where (Miller, 0.5.2).
    /// </summary>
    void DrawPreviewOver(Painter sb, float darkness)
    {
        const float Over = 0.5f;
        DrawGhostPiece(sb, Over);
        if (GhostCells is { Cells.Count: < 500 } gc) foreach (var at in gc.Cells) DrawGhostCellAt(sb, at, Over);   // (more than that only a builder drags, with nothing in the way)
        if (GhostFloor is { } gf)
            foreach (var ((q, r), mask) in gf.Tiles) DrawBoards(sb, Iso.HexCenter(q, r), gf.Level, mask, gf.Color * (0.6f * Over));
        foreach (var a in _ghostActors)
            DrawActor(sb, a with
            {
                Wall = a.Wall is { } w ? w with { Color = w.Color * Over } : null,
                Sprite = a.Sprite is { } s ? (s.Tex, s.At, s.Color * Over) : null,
            }, darkness);
    }

    /// <summary>The parts of the wall, door or wall stairs being previewed, among <see cref="_actors"/>.</summary>
    readonly List<Actor> _ghostActors = new();

    /// <summary>The selection's outline goes over everything, except a player standing on or in front of the selected cell: they are drawn again over it.</summary>
    void RedrawPlayersOverSelection(SpriteBatch sb, Matrix m, float darkness)
    {
        if (Target is { Pick: { IsWall: false } cut })
        {
            var cc = Iso.HexCenter(cut.Q, cut.R) - new Vector2(0, (cut.Level + 1) * Art.LevelPx);
            Vector2 a = WorldToView(cc - new Vector2(Iso.HexW / 2 + 2, Iso.HexH / 2 + 18)), b = WorldToView(cc + new Vector2(Iso.HexW / 2 + 2, Iso.HexH / 2 + Art.LevelPx + 2));
            a *= RenderScale; b *= RenderScale;
            var clip = Rectangle.Intersect(new Rectangle((int)a.X, (int)a.Y, (int)MathF.Ceiling(b.X - a.X), (int)MathF.Ceiling(b.Y - a.Y)), sb.GraphicsDevice.Viewport.Bounds);
            int row = Iso.HalfRowOf(cut.Q, cut.R);
            bool any = false;
            foreach (var actor in _actors)
            {
                if (actor.Player is not { State.Mode: PlayerMode.Walking } pl || actor.Depth < row - 1 || clip.Width <= 0 || clip.Height <= 0) continue;
                if (!any)
                {
                    any = true;
                    sb.GraphicsDevice.ScissorRectangle = clip;
                    sb.Begin(samplerState: SamplerState.PointClamp, rasterizerState: ClipState, transformMatrix: m);
                }
                DrawPlayer(_paint.Direct(sb), pl, darkness, again: true);
            }
            if (any) sb.End();
        }
    }

    void DrawPlayerGhosts(SpriteBatch sb, Matrix m, float darkness)
    {
        // Whoever is partly hidden behind something shows through it as a faint ghost: everyone is drawn
        // once more, see-through, over the finished world. Where a player was in plain view this lands on
        // their own pixels and changes nothing; only the covered part of them appears.
        // The doll is several layers (a cloak behind the body, a hat over the head), so each is drawn whole first
        // into a picture of its own and only that is laid over see-through: drawn straight at 40% the hidden layers
        // showed through the ones over them (Miller, 0.3.3: the cloak tinted the body green).
        bool anyGhost = false;
        var gd = sb.GraphicsDevice;
        var back = gd.GetRenderTargets();
        var to = back.Length > 0 ? back[0].RenderTarget as RenderTarget2D : null;
        foreach (var actor in _actors)
        {
            if (actor.Player is not { State.Mode: PlayerMode.Walking } pl) continue;
            if (!anyGhost)
            {
                anyGhost = true;
                int w = to?.Width ?? gd.PresentationParameters.BackBufferWidth, h = to?.Height ?? gd.PresentationParameters.BackBufferHeight;
                if (_ghostPic == null || _ghostPic.Width != w || _ghostPic.Height != h) { _ghostPic?.Dispose(); _ghostPic = new RenderTarget2D(gd, w, h); }
                gd.SetRenderTarget(_ghostPic);
                gd.Clear(Color.Transparent);
                sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: m);
            }
            DrawPlayer(_paint.Direct(sb), pl, darkness, again: true);
        }
        if (anyGhost)
        {
            sb.End();
            gd.SetRenderTarget(to);
            sb.Begin(samplerState: SamplerState.PointClamp);
            sb.Draw(_ghostPic!, Vector2.Zero, Color.White * BodyGhostAlpha);
            sb.End();
        }
    }

    void DrawNames(SpriteBatch sb)
    {
        // Names on top of everything, so they're readable behind cliffs and trees.
        sb.Begin(samplerState: SamplerState.PointClamp, transformMatrix: ToTarget);
        foreach (var a in _actors)
        {
            if (a.Player is not { } p || p.State.Mode == PlayerMode.Falling || p.Name.Length == 0) continue;
            var v = WorldToView(Iso.ToScreen(p.WorldPos.X, p.WorldPos.Y) - new Vector2(0, p.State.Z * Art.LevelPx));
            int w = _font.Measure(p.Name);
            _font.Draw(sb, p.Name, new Vector2(MathF.Round(v.X - w / 2f), MathF.Round(v.Y - 34 * Zoom - 8)), Color.White * 0.9f);
        }
        DrawBreedWait(sb);
        sb.End();
    }
}
