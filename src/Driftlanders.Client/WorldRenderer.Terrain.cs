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
    bool DrawTile(SpriteBatch sb, int q, int r)
    {
        var col = _tiles.Span(q, r);
        var blocks = _world.Edits.BlocksIn(q, r);
        if (!col.Any && blocks.Count == 0) return DrawLooseBoards(sb, q, r, int.MinValue, int.MaxValue);
        var c = Iso.HexCenter(q, r);
        int bi = 0;

        // Oak Floor boards lie on the floor of their cell: over the ground top or block under it, under whatever stands in it.
        // (On a platform in the same cell they go on with the platform: see Block.)
        bool boards = _world.Edits.Boards.Count > 0 || GhostFloor != null;
        int nextBoards = int.MinValue;
        void BoardsIn(int level, bool onDeck = false)
        {
            if (!onDeck && _world.Edits.FloorAt(q, r, level)) return;
            if (!onDeck && !ItemUse.FloorHeld(_world, q, r, level)) { DrawLooseBoards(sb, q, r, level, level); return; }   // out over nothing
            // Wall ends and door leaves that stand under these boards (beside the post or beam that holds them) are drawn first.
            if (!onDeck && _world.Edits.BoardsAt(q, r, level) != 0 && !_world.Edits.BlockAt(q, r, level).IsPlatform())
                foreach (var rw in _underDeck)
                    if (rw.Q == q && rw.R == r && rw.Level == level) DrawWallPiece(sb, rw.Piece);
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
                        sb.Draw(_art.LogShadow, new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (under + 1) * Art.LevelPx), null, Color.White * strength, 0f, Vector2.Zero, 2f, SpriteEffects.None, 0f);
                        break;
                    }
                foreach (var rw in _underDeck)
                    if (rw.Q == q && rw.R == r && rw.Level == level) DrawWallPiece(sb, rw.Piece);
                if (_under.DeckHidden((q, r, level))) return;   // you are under this deck: it is left out
                DrawLog(sb, c, level, Tint(level), blocks[i].Value);
                if (boards) BoardsIn(level, onDeck: true);
                DrawWallFootShade(sb, q, r, level, new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2));
                return;
            }
            // A torch hung on one of the rear sides of the block in this cell was drawn before that block, behind it.
            if (RearTorch(blocks[i].Value) && _world.Edits.BlockAt(q, r, level).IsSolid()) return;
            // One hung on a front side, with another block stacked on this one: its flame reaches up over
            // that block's foot, so it is drawn after that block (below), not now.
            if (blocks[i].Value.TorchFace() >= 0 && _world.Edits.BlockAt(q, r, level + 1).IsSolid() && !_under.LensHidesBlock(q, r, level + 1) && _under.Shows((q, r, level + 1))) return;
            // Indoors, beams and logs in front of you inside the lens are left out.
            bool faint = false;
            if (blocks[i].Value.IsSolid() && _under.LensHidesBlock(q, r, level) && _under.Touched((q, r, level))) faint = true;   // pushed up against it: it shows faintly
            else if (blocks[i].Value.IsSolid() && _under.LensHidesBlock(q, r, level))
            {
                // ...but not the end of a wall that reaches it from behind and is still standing.
                foreach (var rw in _rearWalls)
                    if (rw.Q == q && rw.R == r && rw.Level == level) DrawWallPiece(sb, rw.Piece);
                return;
            }
            var tint = Tint(level + 1);
            if (faint) tint *= TouchAlpha;
            var area = new Rectangle((int)c.X - Art.LogW / 2, (int)(c.Y - (level + 1) * Art.LevelPx - Art.LogH / 2), Art.LogW, Art.LevelPx + Art.LogH);
            bool faded = Hides(area, level + 1, Iso.HalfRowOf(q, r));
            if (faded) tint *= SeeThrough;
            if (blocks[i].Value.IsSolid())
            {
                foreach (var rw in _rearWalls)
                    if (rw.Q == q && rw.R == r && rw.Level == level) DrawWallPiece(sb, rw.Piece);
                for (int j = i + 1; j < blocks.Count && blocks[j].Key == level; j++)
                    if (RearTorch(blocks[j].Value)) DrawLog(sb, c, level, tint, blocks[j].Value);
            }
            DrawLog(sb, c, level, tint, blocks[i].Value);
            // Torches on the front sides of the block under this one, held back until now.
            if (blocks[i].Value.IsSolid())
                for (int j = i - 1; j >= 0 && blocks[j].Key >= level - 1; j--)
                    if (blocks[j].Key == level - 1 && blocks[j].Value.TorchFace() >= 0 && !RearTorch(blocks[j].Value) && _world.Edits.BlockAt(q, r, level - 1).IsSolid())
                        DrawLog(sb, c, level - 1, Tint(level), blocks[j].Value);
            // ...and a log hanging over another log shades that one's top.
            if (i + 1 < blocks.Count && blocks[i + 1].Key > level + 1)
                DrawDropShadow(sb, c, level + 1, blocks[i + 1].Key, faded ? SeeThrough : 1f);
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
                if (!_under.Shows((q, r, level))) continue;   // underground, only the space you are in and what bounds it
                if (_under.Ceiling((q, r, level)) && level != hotLevel) continue;   // ...and of that, not the ceiling
                bool ghost = ghosts && _under.Ghost.Contains((q, r, level));
                bool blocker = _under.Blocker((q, r, level));   // in the way of a step you could take: shown, faintly if it stands in front of you
                bool raised = blocker || _under.RaisedWall((q, r, level));
                bool shell = ghost && _under.Shell.Contains((q, r, level));
                bool touched = ghost && _under.Touched((q, r, level));   // pushed up against it: it shows faintly
                bool hot = ghost && (level == hotLevel || touched || blocker);
                // What shows of each face: 0 nothing, 1 the face itself, 2 a black cut where a see-through cell was against it.
                // A cell against the player's space shows its faces even where fainter see-through cells are in front of it.
                int Face(TerrainCache.ColInfo n, int nq, int nr, int nl)
                {
                    if (!_tiles.GroundAt(n, nq, nr, nl)) return _under.InSpace((nq, nr, nl)) ? 1 : 0;   // underground a face shows only into that space
                    // The back wall carried on up above the cave: its front shows where the rock before it is not drawn. It gets no top.
                    if (raised && nl == level && (!_under.Shows((nq, nr, nl)) || _under.Ceiling((nq, nr, nl)))) return 1;
                    if (!ghosts || !_under.Ghost.Contains((nq, nr, nl))) return 0;
                    return !ghost ? 2 : hot || shell && !_under.Shell.Contains((nq, nr, nl)) ? 1 : 0;
                }
                int fl = Face(left, lq, lr, level), fm = Face(mid, mq, mr, level), fr = Face(right, rq, rr, level), ft = Face(col, q, r, level + 1);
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
                float fade = !ghost ? 1f : level == hotLevel ? HotAlpha : blocker ? BlockerAlpha : touched ? TouchAlpha : 0f;   // what is left out is left out clean, underground and round an open hole alike (Miller, 2026-12-10)
                tint *= fade;
                // Where ground left out stood against this cell. Round an open hole it is the cell's own stuff in deep shade,
                // so it reads as solid ground cut through and not as a black pit or a lit step.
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
                    sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, show == 2 ? cut : tint);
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
                    sb.Draw(_art.Tops[(int)kind, variant], topAt, ft == 2 ? cut : tint);
                    Note(_art.Tops[(int)kind, variant], topAt, null, tint, new SeenTag(Seen.GroundTop, q, r, level));
                    // A thin black rim wherever the surface stops: next door there's no ground at this
                    // level, or more ground on top of it. A level patch of hexes ends up with one outline.
                    if (ft == 1 && !ghost)   // not on see-through blocks: their rims only add clutter
                        for (int side = 0; side < 6; side++)
                        {
                            int nq = q + Hex.Neighbors[side].Dq, nr = r + Hex.Neighbors[side].Dr;
                            var n = side == Hex.SouthWest ? left : side == Hex.South ? mid : side == Hex.SouthEast ? right : _tiles.Span(nq, nr);
                            if (_tiles.GroundAt(n, nq, nr, level) && !_tiles.GroundAt(n, nq, nr, level + 1)) continue;
                            sb.Draw(_art.TopEdges[side], topAt, Color.Black * (RimAlpha * fade));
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

    /// <summary>
    /// Contact shade where walls stand on this hex top (at <paramref name="surface"/>), so a wall
    /// reads as standing on the ground and not floating over it. Drawn with the top, so everything
    /// standing on or in front of it goes over it. Walls not drawn (up on the surface while you are
    /// underground) leave none, and neither do walls the indoor lens leaves out.
    /// </summary>
    void DrawWallFootShade(SpriteBatch sb, int q, int r, int surface, Vector2 topAt, float alpha = 1f)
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
    void DrawDropShadow(SpriteBatch sb, Vector2 c, int surface, int casterLevel, float alpha = 1f)
    {
        float strength = Math.Clamp(0.42f - 0.04f * (casterLevel - surface), 0.18f, 0.42f) * alpha;
        sb.Draw(_art.LogShadow, new Vector2(c.X - Art.LogW / 2, c.Y - Art.LogH / 2 - surface * Art.LevelPx), Color.White * strength);
    }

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
    (Texture2D Sprite, Texture2D Mask, Vector2 At) LoosePose(Vector2 c, int level, BlockKind kind)
    {
        int q = (int)MathF.Round(c.X / Iso.ColW), r = (int)MathF.Round((c.Y - Iso.HalfRow * q) / Iso.HexH);
        uint roll = Hash.Mix(_world.Seed, q, r, 62);
        var foot = new Vector2(MathF.Round(c.X), MathF.Round(c.Y - level * Art.LevelPx));
        if (kind == BlockKind.IncendiumNode)
            return (_art.NodeSprite, _art.NodeMask, foot - new Vector2(_art.NodeSprite.Width / 2, _art.NodeSprite.Height - 3));
        int v = (int)(roll & 1);
        foot += new Vector2((int)((roll >> 4) % 9) - 4, (int)((roll >> 8) % 5) - 2);
        if (kind == BlockKind.TallGrass)
            return (_art.GrassSprites[v], _art.GrassMasks[v], foot - new Vector2(_art.GrassSprites[v].Width / 2, _art.GrassSprites[v].Height - 1));
        return (_art.RockSprites[v], _art.RockMasks[v], foot - new Vector2(_art.RockSprites[v].Width / 2, _art.RockSprites[v].Height - 2));
    }

    /// <summary>A torch hung on one of the three sides of its block that face away from the camera.</summary>
    static bool RearTorch(BlockKind kind) => kind.TorchFace() is 1 or 2 or 3;

    static Vector2 TorchTip(float lean) => TorchLayout.Tip(lean);

    (Vector2 Foot, float Lean) TorchPose(Vector2 c, int level, BlockKind kind, (int Q, int R)? cell = null) => TorchLayout.Pose(_world, c, level, kind, cell);

    /// <summary>Oak Floor being laid: the pieces of each tile it would cover at a level, shown see-through in this colour.</summary>
    public (int Level, Dictionary<(int Q, int R), byte> Tiles, Color Color)? GhostFloor;
    /// <summary>The floor being previewed is Stone Floor.</summary>
    public bool GhostFloorStone;

    /// <summary>
    /// Boards (and the preview of ones being laid) with nothing under them, in the levels from lo to hi of a hex:
    /// floors may run out over a void from something solid (Miller, 0.2.3). Returns whether any were drawn.
    /// </summary>
    bool DrawLooseBoards(SpriteBatch sb, int q, int r, int lo, int hi)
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
            // Walls and door leaves under these boards are drawn first, so the floor lies over them.
            if (_world.Edits.BoardsAt(q, r, level) != 0)
                foreach (var rw in _underDeck)
                    if (rw.Q == q && rw.R == r && rw.Level == level) DrawWallPiece(sb, rw.Piece);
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
    void DrawBoards(SpriteBatch sb, Vector2 c, int level, byte mask, Color color, (int Q, int R)? cell = null)
    {
        if (mask == 0) return;
        // Which of the pieces are stone (0.2.4): the world's own for a real floor, all of them for a preview of Stone Floor.
        byte stone = cell is { } sc ? _world.Edits.StoneBoardsAt(sc.Q, sc.R, level) : GhostFloorStone ? mask : (byte)0;
        Texture2D Piece(int k) => (stone & 1 << k) != 0 ? _art.StoneFloorPieces[k] : _art.FloorPieces[k];
        var at = new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - level * Art.LevelPx);
        for (int k = 0; k < 6; k++)
            if ((mask & 1 << k) != 0)
            {
                sb.Draw(Piece(k), at, color);
                if (cell is { } bc) Note(Piece(k), at, null, color, new SeenTag(Seen.Boards, bc.Q, bc.R, level, k));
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
    void DrawGhostCell(SpriteBatch sb, Vector2 c, int level, TileKind kind, Color color)
    {
        const int W = Iso.HexW, WallH = Iso.HexW / 4 + Art.LevelPx;
        var wallAt = new Vector2(c.X - W / 2, c.Y - (level + 1) * Art.LevelPx);
        var walls = _art.CellWalls[(int)kind];
        for (int f = 0; f < 3; f++)
        {
            var part = Art.FaceRect(f, W, WallH);
            sb.Draw(walls, wallAt + new Vector2(part.X, 0), part, color);
        }
        sb.Draw(_art.Tops[(int)kind, 0], new Vector2(c.X - Iso.HexW / 2, c.Y - Iso.HexH / 2 - (level + 1) * Art.LevelPx), color);
    }

    /// <summary>One log block filling <paramref name="level"/> to level + 1 in the hex centred at c.</summary>
    void DrawLog(SpriteBatch sb, Vector2 c, int level, Color color, BlockKind kind = BlockKind.OakLog)
    {
        var def = BlockCatalog.Find(kind);
        var seen = _noteCell is { } nc ? new SeenTag(Seen.Block, nc.Q, nc.R, level) : default;
        if (kind.LiesLoose())
        {
            var (sprite, _, at) = LoosePose(c, level, kind);
            sb.Draw(sprite, at, color);
            Note(sprite, at, null, color, seen);
            if (def!.Light == BlockLight.Glow && color.A > 200) _glows.Add(WorldToView(at + new Vector2(sprite.Width / 2f, sprite.Height / 2f)));
            return;
        }
        if (kind.IsTorch())
        {
            var (foot, lean) = TorchPose(c, level, kind);
            // Under a floor one level up, its tip would stick out over the floor tile behind: cut it off at the floor's far edge.
            int tq = (int)MathF.Round(c.X / Iso.ColW), tr = (int)MathF.Round((c.Y - Iso.HalfRow * tq) / Iso.HexH);
            int cut = 0;
            if (_world.Edits.FloorAt(tq, tr, level + 1) && !_under.DeckHidden((tq, tr, level + 1)))
                cut = Math.Clamp((int)MathF.Ceiling(c.Y - (level + 1) * Art.LevelPx - Iso.HexH / 2 - (foot.Y + TorchTip(lean).Y)) + 2, 0, _art.TorchSprite.Height - 1);
            // Left out by the indoor lens: not drawn, but it still gives its light.
            if (color.A <= 200 || !_under.LensHidesTorch(tq, tr, level, kind))   // a see-through preview of one being placed still shows
            {
                var tipAt = foot + TorchTip(lean);
                NoteBox(new Rectangle((int)MathF.Min(foot.X, tipAt.X) - 3, (int)tipAt.Y - 2, (int)MathF.Abs(foot.X - tipAt.X) + 6, (int)(foot.Y - tipAt.Y) + 3), color, seen);
            }
            if (color.A <= 200 || !_under.LensHidesTorch(tq, tr, level, kind))
            sb.Draw(_art.TorchSprite, foot, new Rectangle(0, cut, _art.TorchSprite.Width, _art.TorchSprite.Height - cut), color, lean, TorchOrigin - new Vector2(0, cut), 1f, SpriteEffects.None, 0);
            if (def!.Light == BlockLight.Lamp && color.A > 200) 
            {
                var w = Iso.ToWorld(c.X, c.Y);
                // One hung on a block shines from just outside that block, not from inside it.
                if (kind.TorchFace() is >= 0 and var face) { var (ox, oy) = Hex.Center(Hex.Neighbors[face].Dq, Hex.Neighbors[face].Dr); w += new Vector2(ox, oy) * 0.56f; }
                _lights.Add(new LightSource(WorldToView(foot + TorchTip(lean) * 0.8f), foot.X * 0.37f + foot.Y * 0.11f, w.X, w.Y, level + LightHeight));
            }
            return;
        }
        if (kind.IsFurniture())
        {
            // Furniture (0.2.4) standing on the floor of its cell: a Simple Cot or a Workbench.
            var at = new Vector2(c.X, c.Y - level * Art.LevelPx) - Art.FurnitureAnchor;
            bool burning = kind == BlockKind.StoneKiln && _noteCell is { } kc && _world.Edits.KilnAt(kc.Q, kc.R, level).Fueled;
            var pic = kind == BlockKind.StoneKiln ? (burning ? _art.KilnLit : _art.Kiln) : kind.IsMasonrySlab() ? _art.MasonrySlabs[kind.FurnitureAxis()]
                : kind.IsWorkbench() ? _art.Workbenches[kind.FurnitureAxis()] : _art.Cots[kind.FurnitureAxis()];
            sb.Draw(pic, at, color);
            Note(pic, at, null, color, seen);
            // A fueled kiln glows red (Miller, 0.2.4).
            if (burning && color.A > 200) _glows.Add(WorldToView(new Vector2(c.X, c.Y - (level + IslandWorld.KilnTop) * Art.LevelPx)));
            return;
        }
        if (kind.IsStairs())
        {
            var flight = (kind.IsStoneStairs() ? _art.StoneStairs : _art.Stairs)[kind.StairDir()];
            sb.Draw(flight, new Vector2(c.X - Iso.HexW / 2, c.Y - (level + 1) * Art.LevelPx - Iso.HexH / 2), color);
            Note(flight, new Vector2(c.X - Iso.HexW / 2, c.Y - (level + 1) * Art.LevelPx - Iso.HexH / 2), null, color, seen);
            return;
        }
        if (kind.IsPlatform())
        {
            var deck = kind == BlockKind.StonePlatform ? _art.StonePlatform : _art.Platform;
            sb.Draw(deck, new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2), color);
            Note(deck, new Vector2(c.X - Iso.HexW / 2, c.Y - level * Art.LevelPx - Iso.HexH / 2), null, color, seen);
            return;
        }
        // Solid blocks are all the same half-width hex block with their own sides and top.
        var (walls, top) = _art.SolidBlockLook(kind);
        float topY = c.Y - (level + 1) * Art.LevelPx;
        sb.Draw(walls, new Vector2(c.X - Art.LogW / 2, topY), color);
        sb.Draw(top, new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), color);
        Note(walls, new Vector2(c.X - Art.LogW / 2, topY), null, color, seen);
        Note(top, new Vector2(c.X - Art.LogW / 2, topY - Art.LogH / 2), null, color, seen);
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
    void DrawOutline(SpriteBatch sb, Pick p, Color color)
    {
        var c = Iso.HexCenter(p.Q, p.R) - new Vector2(0, (p.Level + 1) * Art.LevelPx);
        var kind = ItemUse.Picked(_world, p);
        if (p.IsTop && !p.IsFloor && kind == BlockKind.None && IsWallTop(p.Q, p.R, p.Level)) { DrawWallTopBorder(sb, p.Q, p.R, p.Level, color); return; }
        if (kind.LiesLoose())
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
        if (kind.IsPlatform())
        {
            // A platform: the whole tile ringed, at the height it lies at.
            sb.Draw(_art.TileOutline, new Vector2(c.X - Iso.HexW / 2, c.Y + Art.LevelPx - Iso.HexH / 2), color);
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

    /// <summary>Is the top of cell (q, r, level) the top of a wall that ends in that tile, with no block or ground there?</summary>
    bool IsWallTop(int q, int r, int level) => !_world.IsSolid(q, r, level) && _world.Edits.WallTouches(q, r, level);

    /// <summary>
    /// The top of a wall: a border along the top edge of each section that ends in this tile, out to its
    /// middle, and not the whole tile (Miller, 0.2.3).
    /// </summary>
    void DrawWallTopBorder(SpriteBatch sb, int q, int r, int level, Color color)
    {
        var c = Iso.HexCenter(q, r) - new Vector2(0, (level + 1) * Art.LevelPx);
        for (int d = 0; d < 6; d++)
        {
            if (!_world.Edits.HasWall(q, r, d, level)) continue;
            var v = Iso.HexCenter(Hex.Neighbors[d].Dq, Hex.Neighbors[d].Dr) / 2f;
            bool endOn = MathF.Abs(v.X) < 0.5f;
            Vector2 a = c + (endOn ? new Vector2(-Art.WallNorthW / 2f - 0.5f, 0) : new Vector2(0, -1.5f));
            Vector2 w = endOn ? new Vector2(Art.WallNorthW + 1, 0) : new Vector2(0, Art.WallCap + 2);
            Line(sb, a, a + v, color); Line(sb, a + w, a + w + v, color);
            Line(sb, a + v, a + v + w, color); Line(sb, a, a + w, color);
        }
    }

    /// <summary>A one pixel line between two points in world-screen space.</summary>
    void Line(SpriteBatch sb, Vector2 a, Vector2 b, Color color)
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
    void DrawDepthMarker(SpriteBatch sb, Pick p)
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
