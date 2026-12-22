using System;
using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// Finds what the mouse points at: which face of which cell of ground, block
/// or wall. It works from the world and the layout numbers alone (no
/// textures), so it can be tested without a window.
/// </summary>
public sealed class FacePicker
{
    readonly IslandWorld _world;
    readonly TerrainCache _tiles;
    readonly UndergroundView _under;
    readonly Func<Vector2, int, BlockKind, Rectangle> _looseBox;

    /// <param name="looseBox">The picture of a rock or ore node lying at a level of the hex centred at a point: its box on screen.</param>
    public FacePicker(IslandWorld world, TerrainCache tiles, UndergroundView under, Func<Vector2, int, BlockKind, Rectangle> looseBox)
    {
        _looseBox = looseBox;
        _world = world;
        _tiles = tiles;
        _under = under;
    }

    /// <summary>
    /// The face under a point of the drawn world (screen pixels before the camera moves and zooms them), among the columns given:
    /// the top or a front wall of any cell of ground or of a log, or, just
    /// around a log's top, the side of it in that direction (so you can build
    /// out to any side). Whatever is drawn last (nearest the viewer) wins.
    /// Ground drawn faintly is skipped, so you point at what's behind it, unless
    /// <paramref name="pickGhosts"/> asks for it; the translucent cells right
    /// against the player's space can be pointed at like any other. Faces for which
    /// <paramref name="accept"/> says no are skipped.
    /// </summary>
    /// <summary>No longer used: the ground showing round a log or beam is always picked as that ground now.</summary>
    public bool GroundRoundBlocks;

    /// <summary>
    /// With a platform in hand (Miller, 0.4.1): the space each platform lies in, picked as if it were a whole block a hex
    /// wide. This is for the empty part of that space, where no planks are drawn: the planks themselves are picked by
    /// PickFace, each outer one as its own side (Miller, 0.4.4). Its front sides are sides; the top of the space over a low
    /// platform is that platform (Pick.Floor). A high one fills the top of its space, so that is planks. The picks name the
    /// platform's own cell. Front-most first; null if the mouse is on none.
    /// </summary>
    public Pick? PlatformSpacePick(Vector2 p, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept)
    {
        Pick? best = null;
        (int, int) bestKey = (int.MinValue, int.MinValue);
        const float L = Art.LevelPx;
        foreach (var (q, r) in columns)
        {
            var c = Iso.HexCenter(q, r);
            float dx = p.X - c.X;
            if (MathF.Abs(dx) > Iso.HexW / 2f) continue;
            int h = Iso.HalfRowOf(q, r);
            foreach (var (level, kind) in _world.Edits.BlocksIn(q, r))
            {
                if (!kind.IsPlatform() || _under.DeckHidden((q, r, level))) continue;
                int space = kind.IsLowPlatform() ? level : level - 1;
                float topY = c.Y - (space + 1) * L;
                float edge = MathF.Max(0f, MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx)));
                Pick? pick = null;
                if (MathF.Abs(p.Y - topY) <= edge) { if (kind.IsLowPlatform()) pick = new Pick(q, r, level, Pick.Floor); }
                else if (p.Y >= topY + edge && p.Y < topY + edge + L)
                    pick = new Pick(q, r, level, (sbyte)(dx < -Iso.HexW / 4f ? Hex.SouthWest : dx > Iso.HexW / 4f ? Hex.SouthEast : Hex.South));
                if (pick is not { } pk || (h, space).CompareTo(bestKey) <= 0 || !accept(pk)) continue;
                best = pk; bestKey = (h, space);
            }
        }
        return best;
    }

    /// <summary>
    /// Is the point on the top half of the side that the pick names, or above it (Miller, 0.4.1: where a platform goes)?
    /// The side of ground is a hex wide; of a log, beam or pillar as wide as that block; of a platform, the whole space it lies in.
    /// </summary>
    public bool OnTopHalf(Vector2 p, Pick pick)
    {
        const float L = Art.LevelPx;
        var c = Iso.HexCenter(pick.Q, pick.R);
        int space = pick.Level;
        float hw = Iso.HexW / 2f, hh = Iso.HexH / 2f;
        if (ItemUse.PicksFloor(_world, pick)) { if (!_world.Edits.PlatformAt(pick.Q, pick.R, pick.Level).IsLowPlatform()) space--; }
        else if (!_world.GroundAt(pick.Q, pick.R, pick.Level)) { hw = Art.LogW / 2f; hh = Art.LogH / 2f; }
        float dx = MathF.Abs(p.X - c.X);
        float edge = MathF.Max(0f, MathF.Min(hh, hw - dx));
        return p.Y < c.Y - (space + 1) * L + edge + L / 2f;
    }

    public Pick? PickFace(Vector2 p, IEnumerable<(int Q, int R)> columns, Func<Pick, bool> accept, bool pickGhosts = false, bool pickWalls = false)
    {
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
            _tiles.GroundAt(col, q, r, level) && (_under.IsUnderground
                // Underground (0.4): the cells some face of which you can see, and the ones you are pressed up against.
                ? _under.SeenCell((q, r, level)) || _under.Touched((q, r, level))
                : _under.Shows((q, r, level)) && (pickGhosts || _under.Blocker((q, r, level)) || !_under.Ghost.Contains((q, r, level))));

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
                        // Ground showing around a log, beam or post that stands on it is picked as that ground (Miller, 0.2.3).
                        // (The block's sides are still pointed at by its front faces and the ring round its top, up behind it.)
                        Consider(new Pick(q, r, level), (h, q, level, 1));
                    }
                }
            }
            // Oak Floor boards laid out over nothing: each boarded piece is picked as the top of the empty cell under it.
            foreach (int level in _world.Edits.BoardLevels(q, r))
            {
                if (ItemUse.FloorHeld(_world, q, r, level) || !_under.Shows((q, r, level)) || _under.DeckHidden((q, r, level))) continue;
                float by = p.Y - (c.Y - level * L);
                if (MathF.Abs(dx) > Iso.HexW / 2f || MathF.Abs(by) > MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx))) continue;
                int piece = ItemUse.FloorPiece(dx, by, k => { var n = Iso.HexCenter(Hex.Neighbors[k].Dq, Hex.Neighbors[k].Dr); return (n.X, n.Y); }, _world.Edits.ShapeAt(q, r, level));
                if ((_world.Edits.BoardsAt(q, r, level) & 1 << piece) != 0) Consider(new Pick(q, r, level - 1), (h + 1, 100000 + q, level - 1, 4));   // over a wall that stands under them: the boards are drawn on top
            }
            foreach (var (level, blockKind) in _world.Edits.BlocksIn(q, r))
            {
                if (blockKind.LiesLoose())
                {
                    // Picked by its own small shape, with a pixel or two of slack.
                    var box = _looseBox(c, level, blockKind);
                    if (p.X >= box.X - 2 && p.X <= box.X + box.Width + 2 && p.Y >= box.Y - 2 && p.Y <= box.Y + box.Height + 1)
                        Consider(new Pick(q, r, level), (h, q, level, 5));
                    continue;
                }
                if (blockKind.IsTorch())
                {
                    if (_under.LensHidesTorch(q, r, level, blockKind)) continue;   // left out by the indoor lens
                    // A torch is picked by its own small shape, foot to flame.
                    var (foot, lean) = TorchLayout.Pose(_world, c, level, blockKind, (q, r));
                    var tip = foot + TorchLayout.Tip(lean);
                    if (p.X >= MathF.Min(foot.X, tip.X) - 4 && p.X <= MathF.Max(foot.X, tip.X) + 4 && p.Y >= tip.Y - 2 && p.Y <= foot.Y + 1)
                        Consider(blockKind.TorchFace() is >= 0 and var face ? new Pick(q, r, level, (sbyte)(Pick.HungTorch + face)) : new Pick(q, r, level), (h, q, level, 5));
                    continue;
                }
                if (blockKind.IsLadder())
                {
                    // A ladder is picked by its own strip, ropes, rungs and the gaps between them.
                    for (int slack = -1; slack <= 1; slack++)
                        if (LadderLayout.At(blockKind.LadderSide(), dx + slack, p.Y - (c.Y - level * L)) != 0) { Consider(new Pick(q, r, level), (h, q, level, 5)); break; }
                    continue;
                }
                if (blockKind.IsPlatform())
                {
                    if (_under.DeckHidden((q, r, level))) continue;   // a deck left out over your head: point at what is under it
                    // A platform: the whole hex, where its planks are drawn. Its middle plank is its top; the
                    // six round the middle are its sides, for carrying on in that direction.
                    float py = p.Y - (c.Y - level * L - (blockKind.IsLowPlatform() ? Art.PlatformThick : 0));
                    float rim = MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx));
                    if (rim < 0 || py < -rim || py > rim + Art.PlatformThick) continue;
                    // (Under the front rim is the thickness of the boards: the front sides.)
                    sbyte plank = PlankAt(dx, MathF.Min(py, rim));
                    Consider(new Pick(q, r, level, plank), (h, q, level, plank == Pick.Floor ? 4 : 3));
                    continue;
                }
                if (_under.LensHidesBlock(q, r, level)) continue;   // left out by the indoor lens: point at what is behind it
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
                {
                    // ...but not where that ring lies over the ground the block stands on: there the ground itself is picked.
                    bool onGround = Has(col, q, r, level - 1) && MathF.Abs(dy - L) <= MathF.Min(Iso.HexH / 2f, Iso.HexW / 2f - MathF.Abs(dx));
                    if (!onGround) Consider(new Pick(q, r, level, SideToward(dx, dy)), (h, q, level, 3));
                }
            }
            foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
            {
                if (_under.LensHidesWall(q, r, dir, level)) continue;   // left out indoors
                if (!pickWalls)
                {
                    // Without an axe a wall's top edge is picked, as the top of the tile at the nearer end of
                    // the section: something to build on (Miller, 0.2.3). Not where another section stands on it.
                    if (_world.Edits.HasWall(q, r, dir, level + 1)) continue;
                    float topY = c.Y - (level + 1) * L;
                    var (eq, er) = (q + Hex.Lines[dir].Dq, r + Hex.Lines[dir].Dr);
                    bool far;
                    if (dir == 2)
                    {
                        if (MathF.Abs(dx) > Art.WallNorthW / 2f + 1 || p.Y > topY + 1 || p.Y < topY - Iso.HexH - 1) continue;
                        far = p.Y < topY - Iso.HexH / 2f;
                    }
                    else
                    {
                        // A west half runs left from the centre (0.3.1).
                        float ux = dir == Hex.West ? -dx : dx;
                        int run = dir >= Hex.East ? Art.EastRun : Art.WallRun;
                        if (ux < 0 || ux >= run) continue;
                        float edgeY = topY + (dir >= Hex.East ? 0f : (dir == 0 ? 1f : -1f) * dx * Art.WallRise / Art.WallRun);
                        if (MathF.Abs(p.Y - edgeY) > Art.WallCap + 1) continue;
                        // An east or west half ends between two hexes, not in one: its whole top is this tile's.
                        far = dir < Hex.East && ux >= run / 2f;
                    }
                    var (tq, tr) = far ? (eq, er) : (q, r);
                    if (_world.IsSolid(tq, tr, level) || _world.IsSolid(tq, tr, level + 1)) continue;   // a block stands at that end: its own top and sides are picked
                    Consider(new Pick(tq, tr, level), (Iso.HalfRowOf(tq, tr) + 1, 100000 + tq, level, 4));
                    continue;
                }
                // A wall's face: one level tall over the line from this hex's centre to the neighbour's.
                float footY = c.Y - level * L;
                if (dir == 2)
                {
                    // Running north it's seen end on: a thin strip up the screen.
                    if (MathF.Abs(dx) > Art.WallNorthW / 2f + 1 || p.Y > footY + 1 || p.Y < footY - Iso.HexH - Art.WallTexH) continue;
                }
                else
                {
                    float ux = dir == Hex.West ? -dx : dx;
                    int run = dir >= Hex.East ? Art.EastRun : Art.WallRun;
                    if (ux < 0 || ux >= run) continue;
                    if (dir < Hex.East) footY += (dir == 0 ? 1f : -1f) * dx * Art.WallRise / Art.WallRun;
                    if (p.Y > footY + 1 || p.Y < footY + 1 - Art.WallTexH) continue;
                }
                Consider(Pick.Wall(q, r, level, dir), (h + 1, 100000 + q, level, 3));
            }
        }
        return best;
    }

    /// <summary>
    /// Which plank of a platform lies at a screen offset from the middle of its top (Miller, 0.4.4: the planks show which side
    /// is selected): Pick.Floor for the middle one, else the side (0 to 5) the outer one lies along. The seams are those of Art.MakePlatform.
    /// </summary>
    public static sbyte PlankAt(float dx, float dy)
    {
        if (MathF.Abs(dy) <= MathF.Min(Iso.HexH / 4f, Iso.HexW / 4f - MathF.Abs(dx))) return Pick.Floor;
        float a = MathF.Atan2(dy * 2f, dx);   // clockwise on screen from due east; the seams are every 60 degrees
        if (a < 0) a += MathF.Tau;
        int piece = Math.Min(5, (int)(a / (MathF.Tau / 6f)));   // 0 is the south-east plank, then round by south
        return (sbyte)((6 - piece) % 6);
    }

    /// <summary>Which of the six hex sides a screen offset from a hex's centre points at.</summary>
    public static sbyte SideToward(float dx, float dy)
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
}
