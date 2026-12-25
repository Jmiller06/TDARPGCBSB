using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;
/// <summary>Ground columns, placed blocks, torches, shadows and the selection outline.</summary>
public sealed partial class WorldRenderer
{
    /// <summary>
    /// One hex column, cell by cell from the bottom up. A cell of ground shows
    /// each of its three front sides (south-west, south, south-east) where nothing
    /// stands in front of it there, and its top where nothing lies on it; each is shaded by its
    /// height. Cells between the player and the camera are drawn see-through,
    /// and where that cuts into solid ground the cut shows black. Placed logs
    /// are half-width hex blocks at their own levels; one that hides a player
    /// turns see-through too. Returns whether anything was there.
    /// </summary>
    bool DrawTile(Painter sb, int q, int r)
    {
        var col = _tiles.Span(q, r);
        var blocks = _world.Edits.BlocksIn(q, r);
        if (!col.Any && blocks.Count == 0) return DrawLooseBoards(sb, q, r, int.MinValue, int.MaxValue);
        var c = Iso.HexCenter(q, r);
        int row = Iso.HalfRowOf(q, r);
        int bi = 0;

        // Oak Floor boards lie on the floor of their cell: over the ground top or block under it, under whatever stands in it.
        // (On a platform in the same cell they go on with the platform: see Block.)
        // (Asked of this column alone: asked of the whole world, one floor anywhere had every level of every column looked up, 0.5.)
        bool boards = _world.Edits.BoardLevels(q, r).Count > 0 || GhostFloor is { } anyGhost && anyGhost.Tiles.ContainsKey((q, r));
        int nextBoards = int.MinValue;
        void BoardsIn(int level, bool onDeck = false)
        {
            if (!onDeck && _world.Edits.FloorAt(q, r, level)) return;
            if (!onDeck && !ItemUse.FloorHeld(_world, q, r, level)) { DrawLooseBoards(sb, q, r, level, level); return; }   // out over nothing
            if (!_under.Shows((q, r, level))) return;
            if (!onDeck && _under.DeckHidden((q, r, level))) return;   // boards on a beam at the edge of the roof you stand under
            DrawBoards(sb, c, level, _world.Edits.BoardsAt(q, r, level), Tint(level), (q, r));
            if (GhostFloor is { } gf && gf.Level == level && gf.Tiles.TryGetValue((q, r), out var gm)) DrawBoards(sb, c, level, gm, gf.Color * 0.6f);
        }
        void BoardsUpTo(int level)
        {
            if (!boards) return;
            if (nextBoards == int.MinValue)
            {
                nextBoards = Math.Min(level, col.Any ? col.Lo : level);
                DrawLooseBoards(sb, q, r, int.MinValue, nextBoards - 1);   // any hanging lower than everything here
            }
            for (; nextBoards <= level; nextBoards++) BoardsIn(nextBoards);
        }

        void Block(int i)
        {
            int level = blocks[i].Key;
            // Underground, what is up on the surface is not drawn. Torches down in the ground are, wherever they stand: they mark the way (Miller, 2026-12-10).
            if (!_under.Shows((q, r, level)) && !(blocks[i].Value.IsTorch() && _under.ShowsTorch(q, r, level))) return;
            // Nor are rocks and nodes lying on a floor you can't see from here: they would float in the dark (0.4.4).
            if (_under.IsUnderground && blocks[i].Value.LiesLoose() && _tiles.GroundAt(col, q, r, level - 1) && !_under.SeesFace(q, r, level - 1, SightMap.Top)) return;
            // A log hanging over the ground shades it, straight down.
            if (i == 0 && col.Any && level > col.Hi && blocks[i].Value.IsSolid()) DrawDropShadow(sb, c, col.Hi, level);
            if (blocks[i].Value.IsPlatform())
            {
                // A floor across the bottom of its cell: drawn at the height of what it lies on.
                // One up in the air shades whatever is under it, straight down, a whole hex of it.
                if (!_world.IsSolid(q, r, level - 1) && !_under.DeckHidden((q, r, level)))
                    for (int under = level - 2; under >= level - 8; under--)
                    {
                        if (!_world.IsSolid(q, r, under)) continue;
                        float strength = Math.Clamp(0.36f - 0.04f * (level - under - 1), 0.14f, 0.36f);
                        sb.Cell(under, row);   // it lies on that ground's top
                        sb.Draw(_art.LogShadow, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (under + 1) * Art.LevelPx), null, Color.White * strength, 0f, Vector2.Zero, 2f, SpriteEffects.None, 0f);
                        break;
                    }
                if (_under.DeckHidden((q, r, level))) return;   // you are under this deck: it is left out
                DrawLog(sb, c, level, Tint(level), blocks[i].Value);
                if (boards) BoardsIn(level, onDeck: true);
                sb.Floor(level, row);
                DrawWallFootShade(sb, q, r, level, new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2));
                return;
            }
            // Indoors, beams and logs in front of you inside the lens are left out.
            bool faint = false;
            // (0.4: anything that stands in a cell, furniture and torches too, goes with its storey or its building.)
            if (_under.LensHidesBlock(q, r, level) && _under.Touched((q, r, level))) faint = true;   // pushed up against it, or the foot of a building you are behind: it shows faintly
            else if (_under.LensHidesBlock(q, r, level)) return;
            var tint = Tint(level + 1);
            if (faint) tint *= TouchAlpha;
            // On a low platform (0.4.1) what stands in the cell stands a quarter up (a Core Block still fills the cell).
            var bc = !blocks[i].Value.IsSolid() && _world.Edits.RiseAt(q, r, level) > 0 ? c - new Vector2(0, Art.PlatformThick) : c;
            var area = new Rectangle((int)bc.X - Art.LogW / 2, (int)(bc.Y - (level + 1) * Art.LevelPx - Art.LogH / 2), Art.LogW, Art.LevelPx + Art.LogH);
            bool faded = Hides(area, level + 1, Iso.HalfRowOf(q, r));
            if (faded) tint *= SeeThrough;
            DrawLog(sb, bc, level, tint, blocks[i].Value);
            // ...and a log hanging over another log shades that one's top.
            if (i + 1 < blocks.Count && blocks[i + 1].Key > level + 1)
                DrawDropShadow(sb, bc, level + 1, blocks[i + 1].Key, faded ? SeeThrough : 1f);
        }

        if (col.Any)
        {
            // The hexes in front: south-west, south and south-east.
            int lq = q - 1, lr = r + 1, mq = q, mr = r + 1, rq = q + 1, rr = r;
            var left = _tiles.Span(lq, lr);
            var mid = _tiles.Span(mq, mr);
            var right = _tiles.Span(rq, rr);
            bool ghosts = _under.GhostCols.Count > 0 && (_under.GhostCols.Contains((q, r)) || _under.GhostCols.Contains((lq, lr)) || _under.GhostCols.Contains((mq, mr)) || _under.GhostCols.Contains((rq, rr)));
            int variant = (int)(Hash.Mix(_world.Seed, q, r, 5) % Art.TileVariants);
            int genBottom = _world.Gen(q, r) is { Ground: true } g ? g.Bottom : int.MinValue;
            const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
            bool north = Iso.HalfRowOf(q, r) < _under.SolidBefore;
            // The cell the selection is on: if it's see-through, it shows more solidly while selected.
            int hotLevel = Target is { Pick: { IsWall: false } hp } && hp.Q == q && hp.R == r ? hp.Level : int.MinValue;

            for (int level = col.Lo; level < col.Hi; level++)
            {
                while (bi < blocks.Count && blocks[bi].Key < level) { BoardsUpTo(blocks[bi].Key); Block(bi++); }
                BoardsUpTo(level);
                if (!_tiles.GroundAt(col, q, r, level)) continue;
                // Underground (0.4) only the faces you can see from where you stand are drawn. A block you are pressed up
                // against, or one out of sight that Shift has the mouse on, shows whole at half strength.
                bool sight = _under.IsUnderground;
                bool pressed = false;
                if (sight)
                {
                    bool mine = _under.Touched((q, r, level));
                    bool any = _under.SeesFace(q, r, level, SightMap.Top) || _under.SeesFace(q, r, level, Hex.SouthWest) || _under.SeesFace(q, r, level, Hex.South) || _under.SeesFace(q, r, level, Hex.SouthEast);
                    pressed = mine || level == hotLevel && !any;
                    if (!any && !pressed) continue;
                }
                sb.Cell(level, row);
                bool ghost = ghosts && _under.Ghost.Contains((q, r, level));
                bool blocker = _under.Blocker((q, r, level));   // in the way of a step you could take: shown, faintly if it stands in front of you
                bool raised = blocker;
                bool shell = ghost && _under.Shell.Contains((q, r, level));
                bool touched = ghost && _under.Touched((q, r, level));   // pushed up against it: it shows faintly
                bool hot = ghost && (level == hotLevel || touched || blocker);
                // What shows of each face: 0 nothing, 1 the face itself, 2 a black cut where a see-through cell was against it.
                // A cell against the player's space shows its faces even where fainter see-through cells are in front of it.
                int Face(TerrainCache.ColInfo n, int nq, int nr, int nl, int side)
                {
                    if (sight) return _under.SeesFace(q, r, level, side) ? 1 : pressed ? 3 : 0;
                    if (!_tiles.GroundAt(n, nq, nr, nl)) return _under.InSpace((nq, nr, nl)) ? 1 : 0;   // underground a face shows only into that space
                    // The back wall carried on up above the cave: its front shows where the rock before it is not drawn. It gets no top.
                    if (raised && nl == level && !_under.Shows((nq, nr, nl))) return 1;
                    if (!ghosts || !_under.Ghost.Contains((nq, nr, nl))) return 0;
                    return !ghost ? 2 : hot || shell && !_under.Shell.Contains((nq, nr, nl)) ? 1 : 0;
                }
                int fl = Face(left, lq, lr, level, Hex.SouthWest), fm = Face(mid, mq, mr, level, Hex.South), fr = Face(right, rq, rr, level, Hex.SouthEast), ft = Face(col, q, r, level + 1, SightMap.Top);
                if (north)
                {
                    // North of the player: the sides facing them show for what they are.
                    if (fl == 2) fl = 1;
                    if (fm == 2) fm = 1;
                    if (fr == 2) fr = 1;
                    if (ft == 2) ft = 1;
                }
                if (shell && !hot && _under.RoofOnly.Contains((q, r, level))) fl = fm = fr = 0;
                if ((fl | fm | fr | ft) == 0) continue;

                var kind = _world.CellKind(q, r, level);
                var tint = Tint(level + 1);
                // Deep ground lies in shadow (Miller, 0.4.4): the less open sky over a face, the darker.
                bool pits = !sight && !_under.InHole;
                var topTint = pits && ft == 1 ? Shaded(tint, PitShade(q, r, level + 1)) : tint;
                float fade = !ghost ? 1f : level == hotLevel ? HotAlpha : blocker ? BlockerAlpha : touched ? TouchAlpha : 0f;   // what is left out is left out clean, underground and round an open hole alike (Miller, 2026-12-10)
                tint *= fade;
                // Where ground left out stood against this cell. Round an open hole it is the cell's own stuff in deep shade,
                // so it reads as solid ground cut through and not as a black pit or a lit step.
                var half = tint * PressedAlpha;
                var cut = _under.InHole ? new Color((byte)(tint.R * HoleCutShade), (byte)(tint.G * HoleCutShade), (byte)(tint.B * HoleCutShade), tint.A) : CutColor;
                // A tool just hit it: it jolts down a pixel.
                float jolt = GroundHitUntil != null && GroundHitUntil.TryGetValue((q, r, level), out var until) && Now < until ? 1f : 0f;
                var wallAt = new Vector2(c.X - W / 2, c.Y - (level + 1) * Art.LevelPx + jolt);
                var walls = _art.CellWalls[(int)kind];
                for (int f = 0; f < 3; f++)
                {
                    int show = f == 0 ? fl : f == 1 ? fm : fr;
                    if (show == 0) continue;
                    var part = Art.FaceRect(f, W, WallH);
                    // (A side is as shaded as the foot of the open space it stands against.)
                    var sideTint = pits && show == 1 ? Shaded(tint, f == 0 ? PitShade(lq, lr, level) : f == 1 ? PitShade(mq, mr, level) : PitShade(rq, rr, level)) : tint;
                    sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, show == 2 ? cut : show == 3 ? half : sideTint);
                    Note(walls, wallAt + new Vector2(part.X, 0), part, tint, new SeenTag(Seen.GroundSide, q, r, level, f == 0 ? Hex.SouthWest : f == 1 ? Hex.South : Hex.SouthEast));
                }
                // Root tips hang under the island's lowest cell where it faces open sky.
                if (level == genBottom)
                {
                    var dim = new Color((byte)(tint.R * 0.7f), (byte)(tint.G * 0.7f), (byte)(tint.B * 0.7f), tint.A);
                    var fringe = _art.Fringes[(int)(Hash.Mix(_world.Seed, q, r, 6) % Art.FringeVariants)];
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
                    sb.Draw(_art.Tops[(int)kind, variant], topAt, ft == 2 ? cut : ft == 3 ? half : topTint);
                    Note(_art.Tops[(int)kind, variant], topAt, null, tint, new SeenTag(Seen.GroundTop, q, r, level));
                    // A thin black rim wherever the surface stops: next door there's no ground at this
                    // level, or more ground on top of it. A level patch of hexes ends up with one outline.
                    // A block shown at half strength gets its whole top edged, so it reads as a block and not as a haze.
                    if (ft == 3)
                        for (int side = 0; side < 6; side++) sb.Draw(_art.TopEdges[side], topAt, Color.Black * PressedAlpha);
                    if (ft == 1 && !ghost)   // not on see-through blocks: their rims only add clutter
                        for (int side = 0; side < 6; side++)
                        {
                            int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                            var n = side == Hex.SouthWest ? left : side == Hex.South ? mid : side == Hex.SouthEast ? right : _tiles.Span(nq, nr);
                            if (_tiles.GroundAt(n, nq, nr, level) && !_tiles.GroundAt(n, nq, nr, level + 1)) continue;
                            // A big drop past this edge, near you, is rimmed in amber or red (Miller, 0.4.4): a ravine you could walk into.
                            float near = EdgeSense && Viewer is { } me && Hex.FromPixel(me.X, me.Y) is var (vq, vr) ? Math.Clamp((DangerFar - Hex.Distance(q, r, vq, vr)) / (float)(DangerFar - DangerNear), 0f, 1f) : 0f;
                            int drop = near > 0f && pits ? DropPast(n, nq, nr, level) : 0;
                            if (drop < DangerDrop) { sb.Draw(_art.TopEdges[side], topAt, Color.Black * (RimAlpha * fade)); continue; }
                            var warn = Color.Lerp(Color.Black * RimAlpha, drop >= DeadlyDrop ? DangerRed : DangerAmber, near) * fade;
                            sb.Draw(_art.TopEdges[side], topAt, warn);
                            sb.Draw(_art.TopEdges[side], topAt + new Vector2(0, side is 1 or 2 or 3 ? 1 : -1), warn * 0.6f);   // a second line inside it, so it reads at a glance
                        }
                    if (ft == 1 && !ghost) DrawWallFootShade(sb, q, r, level + 1, topAt, fade);
                }
                if (kind == TileKind.IncendiumOre && !ghost && (fl == 1 || fm == 1 || fr == 1 || ft == 1))
                    _glows.Add(WorldToView(new Vector2(c.X, c.Y - (level + 0.5f) * Art.LevelPx)));
            }
        }
        while (bi < blocks.Count) { BoardsUpTo(blocks[bi].Key); Block(bi++); }
        BoardsUpTo(Math.Max(col.Any ? col.Hi : int.MinValue, blocks.Count > 0 ? blocks[^1].Key + 1 : int.MinValue));
        // Boards hanging in the air higher than anything else in this hex.
        if (boards && nextBoards != int.MinValue) DrawLooseBoards(sb, q, r, nextBoards, int.MaxValue);
        return true;
    }

    /// <summary>A drop of this many levels past an edge is rimmed as a danger, and of this many as a bad one (my numbers).</summary>
    const int DangerDrop = 3, DeadlyDrop = 6;
    /// <summary>Danger rims show at full strength this many hexes from you, and not at all from this many.</summary>
    const int DangerNear = 5, DangerFar = 9;
    static readonly Color DangerAmber = new(255, 176, 32), DangerRed = new(240, 56, 40);

    /// <summary>
    /// How far down the ground is in the column next door, from the top of a cell at <paramref name="level"/> here, in
    /// levels: 0 if there is ground at that level (no drop), or none at all under it (open sky, which you can see for yourself).
    /// </summary>
    int DropPast(TerrainCache.ColInfo n, int nq, int nr, int level)
    {
        if (_tiles.GroundAt(n, nq, nr, level)) return 0;
        for (int under = level - 1; under >= n.Lo; under--)
            if (_tiles.GroundAt(n, nq, nr, under)) return level - under;
        return 0;
    }

    readonly Dictionary<(int, int, int), float> _pitShade = new();
    int _pitVersion = -1;

    /// <summary>How much of the light is lost at the bottom of a pit with walls all round it (my number).</summary>
    const float PitDark = 0.62f;

    /// <summary>
    /// Brightness (1 to 1 - PitDark) of something lying at <paramref name="height"/> levels in a hex, by how much open sky
    /// is over it (Miller, 0.4.4: shadow, so a ravine reads as a pit). The light is straight overhead and soft. Each of the six ways
    /// out is shut off by the highest ground within three hexes, measured in levels of rise per hex: under one and a half
    /// costs nothing (steps and low banks cast no shade), four or more shuts that way off.
    /// </summary>
    float PitShade(int q, int r, int height)
    {
        if (_pitVersion != _world.Edits.TerrainVersion || _pitShade.Count > 200_000) { _pitShade.Clear(); _pitVersion = _world.Edits.TerrainVersion; }
        if (_pitShade.TryGetValue((q, r, height), out float known)) return known;
        float shut = 0f;
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            float rise = 0f;
            for (int d = 1; d <= 3; d++)
                if (_tiles.Span(q + dq * d, r + dr * d) is { Any: true } n) rise = MathF.Max(rise, (n.Hi - height) / (float)d);
            shut += Math.Clamp((rise - 1.5f) / 2.5f, 0f, 1f);
        }
        return _pitShade[(q, r, height)] = 1f - PitDark * shut / 6f;
    }

    /// <summary>A tint darkened to <paramref name="k"/> of itself, a touch cooler as it goes.</summary>
    static Color Shaded(Color c, float k) => k >= 0.999f ? c : new Color((byte)(c.R * k * (0.9f + 0.1f * k)), (byte)(c.G * k * (0.95f + 0.05f * k)), (byte)(c.B * k), c.A);

    /// <summary>
    /// Contact shade where walls stand on this hex top (at <paramref name="surface"/>), so a wall
    /// reads as standing on the ground and not floating over it. Drawn with the top, so everything
    /// standing on or in front of it goes over it. Walls not drawn (up on the surface while you are
    /// underground) leave none, and neither do walls the indoor lens leaves out.
    /// </summary>
    void DrawWallFootShade(Painter sb, int q, int r, int surface, Vector2 topAt, float alpha = 1f)
    {
        if (_world.Edits.WallCount == 0) return;
        int mask = 0;
        for (int k = 0; k < 6; k++)
        {
            if (!_world.Edits.HasWall(q, r, k, surface)) continue;
            var (dq, dr) = Hex.Neighbors[k];
            if (!_under.Shows((q, r, surface)) && !_under.Shows((q + dq, r + dr, surface))) continue;
            // Indoors, a wall the lens leaves out leaves no shade either (unless you are pushed up against it).
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, k);
            if (_under.LensHidesWall(hq, hr, hd, surface) && !_under.TouchedWall(hq, hr, hd, surface)) continue;
            mask |= 1 << k;
        }
        if (mask != 0) sb.Draw(_art.WallFootShade[mask], topAt, Color.White * alpha);
    }

    /// <summary>
    /// The shadow of a log at <paramref name="casterLevel"/> on the surface at
    /// <paramref name="surface"/> below it: light is straight overhead, so it's
    /// the log's own hex, fainter the bigger the drop.
    /// </summary>
    void DrawDropShadow(Painter sb, Vector2 c, int surface, int casterLevel, float alpha = 1f)
    {
        float strength = Math.Clamp(0.42f - 0.04f * (casterLevel - surface), 0.18f, 0.42f) * alpha;
        sb.Cell(surface - 1, c.Y / Iso.HalfRow);   // it lies on the top of what is under it
        sb.Draw(_art.LogShadow, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2 - surface * Art.LevelPx), Color.White * strength);
    }

    /// <summary>Underground, how solid a block out of sight is drawn when you are pressed up against it or have Shift and the mouse on it (Miller, 0.4: half).</summary>
    const float PressedAlpha = 0.5f;

    /// <summary>How see-through ground and logs get when they hide a player.</summary>
    const float SeeThrough = 0.4f;

    /// <summary>
    /// Brightness by a surface's height against <see cref="ShadeRef"/> (the height of your feet),
    /// down to a floor that still shows what things are made of.
    /// </summary>
    public Color Tint(int surface)
    {
        // Measured from your feet (Miller, 2026-12-10, to tell heights apart): ground level with them is a
        // little under full brightness, what stands higher is lighter, what lies lower is darker and bluer.
        float d = surface - ShadeRef;
        // Softened in 0.2.2 (Miller: "feels like the world is going dark when I climb up"): was -0.11 a level
        // down to 0.3 with up to 20% blue; now -0.05 a level down to 0.6, with up to 10% blue.
        float k = d >= 0 ? MathF.Min(1f, FootShade + 0.04f * d) : MathF.Max(0.6f, FootShade + 0.05f * d);
        float cool = Math.Clamp(-d * 0.025f, 0f, 0.1f);
        return new Color(k * (1f - cool), k * (1f - cool * 0.5f), k);
    }

    static readonly Vector2 TorchOrigin = new(3.5f, 15f);

    /// <summary>
    /// A rock or ore node lying in the cell at <paramref name="level"/> of the hex
    /// centred at c: its picture, that picture's shape, and where its top left
    /// goes. Rocks lie a little off centre, each hex its own way.
    /// </summary>
    (Texture2D Sprite, Texture2D Mask, Vector2 At) LoosePose(Vector2 c, int level, BlockKind kind) => ((LooseBlockView)ViewOf(kind)).Pose(c, level, kind);


    static Vector2 TorchTip(float lean) => TorchLayout.Tip(lean);

    (Vector2 Foot, float Lean) TorchPose(Vector2 c, int level, BlockKind kind, (int Q, int R)? cell = null) => TorchLayout.Pose(_world, c, level, kind, cell);

    /// <summary>Oak Floor being laid: the pieces of each tile it would cover at a level, shown see-through in this colour.</summary>
    public (int Level, Dictionary<(int Q, int R), byte> Tiles, Color Color)? GhostFloor;
    /// <summary>The floor being previewed is Stone Floor.</summary>
    public bool GhostFloorStone;
    /// <summary>The wood of the floor being laid, when it is wood (0.4.4).</summary>
    public Wood GhostFloorWood;
    /// <summary>The floor being previewed is Marble Floor (0.3.3).</summary>
    public bool GhostFloorMarble;
    /// <summary>The preview is of Cosmium Floor (0.4.2).</summary>
    public bool GhostFloorCosmium;
    /// <summary>How the floor in hand cuts a tile, for its preview (0.4.2).</summary>
    public FloorShape GhostFloorShape;

    /// <summary>Cosmium's twinkling stars (0.4.2) over a piece drawn at <paramref name="at"/>: a bright pixel, a little cross at its peak.</summary>
    internal void DrawTwinkles(Painter sb, Vector2 at, Point[] spots, int count, int seed, Color tint)
    {
        float a = tint.A / 255f;
        if (a < 0.05f) return;
        foreach (var (spot, bright) in _art.CosmiumStars(spots, count, seed, Now))
        {
            var star = new Color(236, 228, 255) * (bright * a);
            int x = (int)at.X + spot.X, y = (int)at.Y + spot.Y;
            sb.Draw(_art.Pixel, new Rectangle(x, y, 1, 1), star);
            if (bright > 0.7f)
            {
                var arm = new Color(170, 200, 255) * ((bright - 0.7f) * 2.5f * a);
                sb.Draw(_art.Pixel, new Rectangle(x - 1, y, 1, 1), arm); sb.Draw(_art.Pixel, new Rectangle(x + 1, y, 1, 1), arm);
                sb.Draw(_art.Pixel, new Rectangle(x, y - 1, 1, 1), arm); sb.Draw(_art.Pixel, new Rectangle(x, y + 1, 1, 1), arm);
            }
        }
    }

    void DrawTwinkles(Painter sb, Vector2 at, Point[] spots, int count, in BlockSpot s, Color tint) =>
        DrawTwinkles(sb, at, spots, count, (int)(s.C.X * 7 + s.C.Y * 13) + s.Level * 101, tint);

    /// <summary>
    /// Boards (and the preview of ones being laid) with nothing under them, in the levels from lo to hi of a hex:
    /// floors may run out over a void from something solid (Miller, 0.2.3). Returns whether any were drawn.
    /// </summary>
    bool DrawLooseBoards(Painter sb, int q, int r, int lo, int hi)
    {
        var levels = _world.Edits.BoardLevels(q, r);
        byte ghost = 0;
        int ghostLevel = int.MinValue;
        if (GhostFloor is { } gf && gf.Level >= lo && gf.Level <= hi && gf.Tiles.TryGetValue((q, r), out ghost)) ghostLevel = gf.Level;
        if (levels.Count == 0 && ghost == 0) return false;
        var c = Iso.HexCenter(q, r);
        bool any = false;
        void One(int level)
        {
            if (level < lo || level > hi || ItemUse.FloorHeld(_world, q, r, level)) return;
            if (_under.DeckHidden((q, r, level))) return;   // you are under these boards: they are left out, like a deck
            if (!_under.Shows((q, r, level))) return;
            DrawBoards(sb, c, level, _world.Edits.BoardsAt(q, r, level), Tint(level), (q, r));
            if (level == ghostLevel) DrawBoards(sb, c, level, ghost, GhostFloor!.Value.Color * 0.6f);
            any = true;
        }
        if (levels.Count <= 1)
        {
            if (levels.Count == 1) One(levels[0]);
            if (ghostLevel != int.MinValue && (levels.Count == 0 || levels[0] != ghostLevel)) One(ghostLevel);
            return any;
        }
        var sorted = new List<int>(levels);
        if (ghostLevel != int.MinValue && !sorted.Contains(ghostLevel)) sorted.Add(ghostLevel);
        sorted.Sort();
        foreach (int level in sorted) One(level);
        return any;
    }

    /// <summary>One piece of a tile's Oak Floor picked out: outlined and washed in this colour.</summary>
    public (int Q, int R, int Level, int Piece, Color Color)? FloorPieceTarget;

    /// <summary>The boards on the floor of cell <paramref name="level"/> of the hex centred at c: the pieces in <paramref name="mask"/>.</summary>
    void DrawBoards(Painter sb, Vector2 c, int level, byte mask, Color color, (int Q, int R)? cell = null)
    {
        if (mask == 0) return;
        if (sb.Recording) sb.Floor(level, c.Y / Iso.HalfRow);
        // Which of the pieces are stone (0.2.4): the world's own for a real floor, all of them for a preview of Stone Floor.
        byte stone = cell is { } sc ? _world.Edits.StoneBoardsAt(sc.Q, sc.R, level) : GhostFloorStone ? mask : (byte)0;
        byte marble = cell is { } mc ? _world.Edits.MarbleBoardsAt(mc.Q, mc.R, level) : GhostFloorMarble ? mask : (byte)0;
        byte cosmium = cell is { } cc ? _world.Edits.CosmiumBoardsAt(cc.Q, cc.R, level) : GhostFloorCosmium ? mask : (byte)0;
        byte maple = cell is { } wc ? _world.Edits.MapleBoardsAt(wc.Q, wc.R, level) : GhostFloorWood == Wood.Maple ? mask : (byte)0;
        byte pine = cell is { } pc ? _world.Edits.PineBoardsAt(pc.Q, pc.R, level) : GhostFloorWood == Wood.Pine ? mask : (byte)0;
        int at6 = Art.FloorPieceBase(cell is { } shc ? _world.Edits.ShapeAt(shc.Q, shc.R, level) : GhostFloorShape);   // kites or triangles (0.4.2)
        Texture2D Piece(int k) => (cosmium & 1 << k) != 0 ? _art.CosmiumFloorPieces[k + at6] : (marble & 1 << k) != 0 ? _art.MarbleFloorPieces[k + at6] : (stone & 1 << k) != 0 ? _art.StoneFloorPieces[k + at6] : (maple & 1 << k) != 0 ? _art.Woods[1].FloorPieces[k + at6] : (pine & 1 << k) != 0 ? _art.Woods[2].FloorPieces[k + at6] : _art.FloorPieces[k + at6];
        var at = new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - level * Art.LevelPx);
        for (int k = 0; k < 6; k++)
            if ((mask & 1 << k) != 0)
            {
                sb.Draw(Piece(k), at, color);
                if ((cosmium & 1 << k) != 0) DrawTwinkles(sb, at, _art.CosmiumPieceSpots[k + at6], Art.CosmiumPieceStars, (int)(c.X * 7 + c.Y * 13) + level * 101 + k * 17, color);                if (cell is { } bc) Note(Piece(k), at, null, color, new SeenTag(Seen.Boards, bc.Q, bc.R, level, k));
            }
        // The slice a hatchet is on (Miller, 0.2.3): a bright line round it and a wash over it.
        if (cell is { } fc && FloorPieceTarget is { } ft && ft.Q == fc.Q && ft.R == fc.R && ft.Level == level && (mask & 1 << ft.Piece) != 0)
        {
            var shape = _art.ShapeOf(Piece(ft.Piece));
            foreach (var step in OutlineSteps) sb.Draw(shape, at + step, ft.Color);
            sb.Draw(Piece(ft.Piece), at, color);
            sb.Draw(shape, at, ft.Color * 0.4f);
        }
    }

    /// <summary>What ground block is in hand, for its ghost (Sky for none).</summary>
    public TileKind GhostFill;

    /// <summary>A see-through cell of ground filling <paramref name="level"/> to level + 1 in the hex centred at c: its three front sides and its top.</summary>
    void DrawGhostCell(Painter sb, Vector2 c, int level, TileKind kind, Color color)
    {
        const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
        var wallAt = new Vector2(c.X - W / 2, c.Y - (level + 1) * Art.LevelPx);
        var walls = _art.CellWalls[(int)kind];
        sb.Cell(level, c.Y / Iso.HalfRow + 0.002f);
        for (int f = 0; f < 3; f++)
        {
            var part = Art.FaceRect(f, W, WallH);
            sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, color);
        }
        sb.Draw(_art.Tops[(int)kind, 0], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx), color);
    }

    /// <summary>One log block filling <paramref name="level"/> to level + 1 in the hex centred at c.</summary>
    void DrawLog(Painter sb, Vector2 c, int level, Color color, BlockKind kind = BlockKind.OakLog, float nudge = 0f)
    {
        // Where it is, for the draw order: in the middle of its hex unless said otherwise below.
        float row = c.Y / Iso.HalfRow + nudge;
        if (sb.Recording) sb.Cell(level, row);
        var seen = _noteCell is { } nc ? new SeenTag(Seen.Block, nc.Q, nc.R, level) : default;
        ViewOf(kind).Draw(sb, new BlockSpot(c, level, kind, color, row, seen));
    }

    /// <summary>
    /// Does something drawn in <paramref name="row"/> over <paramref name="area"/>,
    /// with its top at <paramref name="surface"/>, cover a walking player who is
    /// further back (drawn before this row) and lower than that top?
    /// </summary>
    bool Hides(Rectangle area, int surface, int row)
    {
        return false;   // nothing fades any more, above ground or below: the player shows through as a ghost
    }

    /// <summary>Outline on the selected face: the top or a front wall of a cell of ground or of a log.</summary>
    void DrawOutline(Painter sb, Pick p, Color color)
    {
        var c = Iso.HexCenter(p.Q, p.R) - new Vector2(0, (p.Level + 1) * Art.LevelPx);
        var kind = ItemUse.Picked(_world, p);
        if (p.IsTop && !p.IsFloor && kind == BlockKind.None && IsWallTop(p.Q, p.R, p.Level)) { DrawWallTopBorder(sb, p.Q, p.R, p.Level, color); return; }
        if (BlockCatalog.Find(kind) is { } type && _blockViews.Of(type).Outline(sb, p, c, color)) return;
        bool block = kind != BlockKind.None;
        if (TargetBlock)
        {
            // The whole block in yellow, under the face's own border.
            if (block) sb.Draw(_art.LogBlockOutline, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2), BlockYellow);
            else
            {
                // Only round the faces that show: not the sides sunk in the ground next door, nor a covered top.
                bool Open(int q, int r, int level) => !_world.GroundAt(q, r, level) || _under.Ghost.Contains((q, r, level));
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

    /// <summary>A whole hex-wide block's outline in yellow with the face <paramref name="side"/> on it in <paramref name="color"/>; <paramref name="c"/> is its top's centre.</summary>
    void DrawSpaceOutline(Painter sb, Vector2 c, int side, Color color)
    {
        sb.Draw(_art.BlockOutlines[15], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), BlockYellow);
        int face = side == Hex.SouthWest ? 0 : side == Hex.South ? 1 : side == Hex.SouthEast ? 2 : -1;
        if (face >= 0) sb.Draw(_art.FaceOutlines[face], new Vector2(c.X - Iso.HexW / 2, c.Y), color);
        else sb.Draw(_art.TileOutline, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), color);
    }

    /// <summary>The space a platform lies in, its top centred at <paramref name="c"/>, and the plank along one side of the platform, whose top is centred at <paramref name="deck"/>.</summary>
    void DrawPlankOutline(Painter sb, Vector2 c, Vector2 deck, int side, Color color)
    {
        sb.Draw(_art.BlockOutlines[15], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2), BlockYellow);
        sb.Draw(_art.PlankOutlines[side], new Vector2(deck.X - Iso.HexW / 2, deck.Y - Iso.HexH / 2), color);
    }

    /// <summary>Is the top of cell (q, r, level) the top of a wall that ends in that tile, with no block or ground there?</summary>
    bool IsWallTop(int q, int r, int level) => !_world.IsSolid(q, r, level) && _world.Edits.WallTouches(q, r, level);

    /// <summary>
    /// The top of a wall: a border along the top edge of each section that ends in this tile, out to its
    /// middle, and not the whole tile (Miller, 0.2.3).
    /// </summary>
    void DrawWallTopBorder(Painter sb, int q, int r, int level, Color color)
    {
        var c = Iso.HexCenter(q, r) - new Vector2(0, (level + 1) * Art.LevelPx);
        for (int d = 0; d < 8; d++)
        {
            if (!_world.Edits.HasWall(q, r, d, level)) continue;
            // An east or west section's top runs a third of the way to the far end within this tile: out to the tile's corner.
            var v = Iso.HexCenter(Hex.Lines[d].Dq, Hex.Lines[d].Dr) / (d >= Hex.East ? 3f : 2f);
            bool endOn = MathF.Abs(v.X) < 0.5f;
            Vector2 a = c + (endOn ? new Vector2(-Art.WallNorthW / 2f - 0.5f, 0) : new Vector2(0, -1.5f));
            Vector2 w = endOn ? new Vector2(Art.WallNorthW + 1, 0) : new Vector2(0, Art.WallCap + 2);
            Line(sb, a, a + v, color); Line(sb, a + w, a + w + v, color);
            Line(sb, a + v, a + v + w, color); Line(sb, a, a + w, color);
        }
    }

    /// <summary>A one pixel line between two points in world-screen space.</summary>
    void Line(Painter sb, Vector2 a, Vector2 b, Color color)
    {
        var d = b - a;
        sb.Draw(_art.Pixel, a, null, color, MathF.Atan2(d.Y, d.X), new Vector2(0, 0.5f), new Vector2(d.Length(), 1f), SpriteEffects.None, 0);
    }

    static Color DepthColor(int levels) => levels > 0 ? new Color(255, 214, 120) : new Color(130, 200, 255);

    /// <summary>
    /// Where the selected tile is against the local player: the middle of the surface pointed at,
    /// the same spot brought to the height of their feet, and how many levels lie between.
    /// </summary>
    (Vector2 At, Vector2 Level, int Levels)? DepthOf(Pick p)
    {
        if (Viewer is not { } v) return null;
        int feet = (int)MathF.Round(v.Z);
        int h = p.IsFloor ? p.Level : p.Level + 1;
        var c = Iso.HexCenter(p.Q, p.R);
        return (c - new Vector2(0, h * Art.LevelPx), c - new Vector2(0, feet * Art.LevelPx), h - feet);
    }

    /// <summary>
    /// Ties the selection to the player so its place in depth can be read (Miller, 2026-12-10):
    /// a dotted line along the ground from their feet to the selected hex at the height of their
    /// feet, that hex's outline there, and a plumb line from it up or down to the real tile.
    /// </summary>
    void DrawDepthMarker(Painter sb, Pick p)
    {
        if (Viewer is not { } v || DepthOf(p) is not { } d) return;
        var color = d.Levels == 0 ? Color.White : DepthColor(d.Levels);
        var feet = Iso.ToScreen(v.X, v.Y) - new Vector2(0, v.Z * Art.LevelPx);
        var along = d.Level - feet;
        float len = along.Length();
        if (len > Iso.HexH)
        {
            along /= len;
            for (float t = 8f; t < len - 6f; t += 4f)
                sb.Draw(_art.Pixel, feet + along * t - new Vector2(0.5f), color * 0.55f);
        }
        if (d.Levels == 0) return;
        sb.Draw(_art.TileOutline, d.Level - new Vector2(Iso.HexW / 2, Iso.HexH / 2), color * 0.45f);
        float top = MathF.Min(d.At.Y, d.Level.Y), bottom = MathF.Max(d.At.Y, d.Level.Y);
        sb.Draw(_art.Pixel, new Rectangle((int)MathF.Round(d.At.X), (int)top, 1, (int)(bottom - top)), color * 0.8f);
        // A tick at each level along it, so the height can be counted.
        for (int i = 1; i < Math.Abs(d.Levels); i++)
            sb.Draw(_art.Pixel, new Rectangle((int)MathF.Round(d.At.X) - 1, (int)(top + i * Art.LevelPx), 3, 1), color * 0.8f);
    }
}
