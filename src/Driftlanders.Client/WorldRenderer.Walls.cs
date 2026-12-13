using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Driftlanders.Client;
/// <summary>Oak walls: cut into quarters so players sort in front of or behind each part.</summary>
public sealed partial class WorldRenderer
{
    /// <summary>
    /// Queues one wall section (from hex (q, r) toward neighbour dir 0 to 2, at
    /// level) for drawing, as four quarters. A quarter that would sit inside a
    /// log or beam standing in an end tile is left out, so the wall meets the
    /// block's face; at an empty end it runs to the tile's centre.
    /// </summary>
    void AddWall(int q, int r, int dir, int level, Color color, float bias, int dMin, int dMax, WallKind? kind = null, bool real = false)
    {
        var tag = real ? new SeenTag(Seen.Wall, q, r, level, dir) : default;
        var made = kind ?? _world.Edits.WallKindAt(q, r, dir, level);
        bool isFence = made == WallKind.OakFence, isWindow = made == WallKind.WoodWindowFrame, isStone = made == WallKind.StoneWall;
        var (dq, dr) = Hex.Neighbors[dir];
        if (!_under.Shows((q, r, level)) && !_under.Shows((q + dq, r + dr, level))) return;   // underground, walls up on the surface are not drawn
        bool faint = _under.TouchedWall(q, r, dir, level);   // hidden, but you are pushed up against it: it shows faintly
        if (_under.LensHidesWall(q, r, dir, level) && !faint) return;   // indoors: in the lens in front of you, or joined to a wall or beam that is
        bool blockA = _world.Edits.BlockAt(q, r, level).IsSolid(), blockB = _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid();
        bool postA = _world.Edits.BlockAt(q, r, level) == BlockKind.OakPost, postB = _world.Edits.BlockAt(q + dq, r + dr, level) == BlockKind.OakPost;
        // A fence's end stick is left off where the fence runs on to an Oak Post, and where another fence
        // section met there draws the stick they share (Miller, 0.2.3): the first of them, counting round the hex.
        bool FenceBefore(int hq, int hr, int upTo)
        {
            for (int d = 0; d < upTo; d++)
                if (_world.Edits.HasWall(hq, hr, d, level) && _world.Edits.WallKindAt(hq, hr, d, level) == WallKind.OakFence) return true;
            return false;
        }
        bool bareA = isFence && (postA || FenceBefore(q, r, dir)), bareB = isFence && (postB || FenceBefore(q + dq, r + dr, dir + 3));
        bool Bare(int i) => (i == 0 && bareA) || (i == 3 && bareB);
        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
        // A wall coming up from the south stands in front of the block it meets; nothing is cut.
        const float clip = float.MinValue;
        // Stacked walls: the higher one is drawn over the lower one, whose top edge it stands on.
        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
        bias += level * 0.0005f;
        if (faint) color *= TouchAlpha;
        else if (!isFence && WallHides(foot, dir, level)) color *= SeeThrough;
        for (int i = 0; i < 4; i++)
        {
            // An Oak Post is thinner than a quarter: the end quarter runs on to it (Miller, 0.2.3), and is drawn just before the
            // post whichever way it leaves, so the post stands in front of the wall's end and the wall reads as joined to it.
            if ((i == 0 && blockA && !postA) || (i == 3 && blockB && !postB)) continue;
            if (i == 0 && postA) { _rearWalls.Add((q, r, level, new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone))); continue; }
            if (i == 3 && postB) { _rearWalls.Add((q + dq, r + dr, level, new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone))); continue; }
            // A wall leaving a block by one of its rear sides (north-east or north) is behind that block:
            // its nearest quarter is drawn with the tile, just before the block itself.
            if (i == 1 && blockA && dir != 0) { _rearWalls.Add((q, r, level, new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone))); continue; }
            // Likewise at the far end: a wall reaching a block from its north-west is behind it.
            if (i == 2 && blockB && dir == 0) { _rearWalls.Add((q + dq, r + dr, level, new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone))); continue; }
            // Under a platform (any height over it, in the hex this quarter stands in): drawn with that
            // tile, just before the platform, which then lies over it.
            {
                int hq = i < 2 ? q : q + dq, hr = i < 2 ? r : r + dr, over = int.MaxValue;
                foreach (var b in _world.Edits.BlocksIn(hq, hr))
                    if (b.Key > level && b.Key < over && b.Value.IsPlatform()) over = b.Key;
                // Oak Floor laid over the wall goes the same way: the boards lie over the wall (Miller, 0.2.3). That includes boards
                // resting on a post or beam in this hex, beside the wall's end.
                foreach (int lv in _world.Edits.BoardLevels(hq, hr))
                    if (lv > level && lv < over) over = lv;
                // (Not when that platform is left out because you stand under it: then walls sort as they always do.)
                if (over != int.MaxValue && !_under.DeckHidden((hq, hr, over)))
                {
                    int rh = Iso.HalfRowOf(q, r), rdh = Iso.HalfRowOf(dq, dr);
                    _underDeck.Add((hq, hr, over, rh + rdh * (i + 0.5f) / 4f + bias, new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone)));
                    continue;
                }
            }
            // Half rows: the first two quarters stand in this hex, the other two in the neighbour.
            int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
            float depth = h + dh * (i + 0.5f) / 4f + bias;
            _actors.Add(new Actor(Math.Clamp(i < 2 ? h : h + dh, dMin - 1, dMax + 1), depth, null, null, Wall: new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone)));
        }
    }

    /// <summary>
    /// Oak Wall Stairs on a wall section: four steps, each sorted on its own like the wall's quarters. On the side
    /// of the wall that faces the camera they go just after the wall behind them; on the far side, before it.
    /// </summary>
    void AddWallStairs(WallStair st, Color color, float bias, int dMin, int dMax, bool overlay = false, bool real = false)
    {
        var tag = real ? new SeenTag(Seen.Stairs, st.Q, st.R, st.Level, st.Dir) : default;
        var (dq, dr) = Hex.Neighbors[st.Dir];
        if (!_under.Shows((st.Q, st.R, st.Level)) && !_under.Shows((st.Q + dq, st.R + dr, st.Level))) return;
        if (_under.LensHidesWall(st.Q, st.R, st.Dir, st.Level)) return;
        var (ax, ay) = Hex.Center(st.Q, st.R);
        var (bx, by) = Hex.Center(st.Q + dq, st.R + dr);
        float ux = (bx - ax) / Hex.Width, uy = (by - ay) / Hex.Width;
        float nx = st.Left ? uy : -uy, ny = st.Left ? -ux : ux;
        var at = Iso.HexCenter(st.Q, st.R) - new Vector2(Art.WallStairOrigin.X, Art.WallStairOrigin.Y + st.Level * Art.LevelPx);
        int h = Iso.HalfRowOf(st.Q, st.R), dh = Iso.HalfRowOf(dq, dr);
        float out_ = Iso.Depth(0, ny * WallStair.Width);   // how much nearer the camera the steps' outer edge is than the wall
        for (int k = 0; k < 4; k++)
        {
            float t = (k + 0.5f) / 4f;
            int wallSlot = k < 2 ? h : h + dh;
            int slot = wallSlot;
            float depth = h + dh * t + bias + st.Level * 0.0005f;
            if (st.Dir == 2) depth = h + dh * (k + 1) / 4f - 0.05f + bias;        // beside an end-on wall: from this step's far end
            else if (out_ > 0) depth += 0.05f;                                     // in front of the wall
            else depth += out_ - 0.2f;                                             // behind it
            if (st.Dir == 2 || out_ > 0)
                slot = Math.Max(wallSlot, SlotAt(ax + (bx - ax) * t + nx * WallStair.Width / 2, ay + (by - ay) * t + ny * WallStair.Width / 2, st.Level));
            // Under a platform or a floor laid over them, the steps are drawn with that tile, before it, like the wall they are
            // built into (Miller, 0.2.3). They reach sideways out of the wall's hex: the hex drawn first of the two decides.
            {
                var (wq, wr) = k < 2 ? (st.Q, st.R) : (st.Q + dq, st.R + dr);
                var (oq, or) = Hex.FromPixel(ax + (bx - ax) * t + nx * WallStair.Width * 0.75f, ay + (by - ay) * t + ny * WallStair.Width * 0.75f);
                int wOver = RoofOver(wq, wr, st.Level), oOver = RoofOver(oq, or, st.Level);
                if (oOver != int.MaxValue && (wOver == int.MaxValue || Iso.HalfRowOf(oq, or) < Iso.HalfRowOf(wq, wr))) { (wq, wr) = (oq, or); wOver = oOver; }
                if (wOver != int.MaxValue)
                {
                    _underDeck.Add((wq, wr, wOver, depth, new WallPiece(default, st.Dir, k, color, Sprite: (_art.WallStairSteps[st.Dir, st.Flags, k], at), Tag: tag)));
                    continue;
                }
            }
            _actors.Add(new Actor(Math.Clamp(slot, dMin - 1, dMax + 1), depth, null, null, Sprite: (overlay ? _art.ShapeOf(_art.WallStairSteps[st.Dir, st.Flags, k]) : _art.WallStairSteps[st.Dir, st.Flags, k], at, color), Tag: tag));
        }
    }

    readonly Dictionary<Texture2D, bool[]> _solidPixels = new();

    /// <summary>Is this pixel of a picture drawn (not see-through)? For picking a thing by its own shape.</summary>
    bool SolidAt(Texture2D tex, int x, int y)
    {
        if (x < 0 || y < 0 || x >= tex.Width || y >= tex.Height) return false;
        if (!_solidPixels.TryGetValue(tex, out var solid))
        {
            var data = new Color[tex.Width * tex.Height];
            tex.GetData(data);
            solid = new bool[data.Length];
            for (int i = 0; i < data.Length; i++) solid[i] = data[i].A > 40;
            _solidPixels[tex] = solid;
        }
        return solid[y * tex.Width + x];
    }

    /// <summary>
    /// The Oak Wall Stairs under a point of the view, by the steps' own drawn shape (Miller, 0.2.3: select what the
    /// mouse is over, not the wall behind it). Steps lying under a floor or platform that is drawn over them, and
    /// ones the indoor view leaves out, are not there to point at. The flight drawn last wins.
    /// </summary>
    public WallStair? PickWallStairs(Vector2 viewPoint, Func<WallStair, bool> accept)
    {
        var p = Vector2.Transform(viewPoint, Matrix.Invert(CameraMatrix()));
        WallStair? best = null;
        float bestDepth = float.MinValue;
        foreach (var st in _world.Edits.WallStairs)
        {
            var (dq, dr) = Hex.Neighbors[st.Dir];
            var c = Iso.HexCenter(st.Q, st.R);
            if (MathF.Abs(p.X - c.X) > 80 || MathF.Abs(p.Y - (c.Y - st.Level * Art.LevelPx)) > 80) continue;
            if (!_under.Shows((st.Q, st.R, st.Level)) && !_under.Shows((st.Q + dq, st.R + dr, st.Level))) continue;
            if (_under.LensHidesWall(st.Q, st.R, st.Dir, st.Level)) continue;
            var at = c - new Vector2(Art.WallStairOrigin.X, Art.WallStairOrigin.Y + st.Level * Art.LevelPx);
            int px = (int)MathF.Floor(p.X - at.X), py = (int)MathF.Floor(p.Y - at.Y);
            for (int k = 0; k < 4; k++)
            {
                if (!SolidAt(_art.WallStairSteps[st.Dir, st.Flags, k], px, py)) continue;
                var (wq, wr) = k < 2 ? (st.Q, st.R) : (st.Q + dq, st.R + dr);
                if (RoofOver(wq, wr, st.Level) != int.MaxValue) continue;   // covered
                float depth = Iso.HalfRowOf(st.Q, st.R) + Iso.HalfRowOf(dq, dr) * (k + 0.5f) / 4f + st.Level * 0.0005f;
                if (depth > bestDepth && accept(st)) { bestDepth = depth; best = st; }
            }
        }
        return best;
    }

    /// <summary>
    /// The level of the nearest platform or Oak Floor over cell (q, r, level) that is being drawn
    /// (not left out because you stand under it), or int.MaxValue for none.
    /// </summary>
    int RoofOver(int q, int r, int level)
    {
        int over = int.MaxValue;
        foreach (var b in _world.Edits.BlocksIn(q, r))
            if (b.Key > level && b.Key < over && b.Value.IsPlatform()) over = b.Key;
        foreach (int lv in _world.Edits.BoardLevels(q, r))
            if (lv > level && lv < over) over = lv;
        return over != int.MaxValue && _under.DeckHidden((q, r, over)) ? int.MaxValue : over;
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

    /// <summary>One quarter of a wall section; with <paramref name="shape"/>, only its shape in its colour (for the light map).</summary>
    /// <summary>
    /// Wall quarters standing under the platform at (q, r, level), drawn just before it so it lies over
    /// them. Kept in the order walls are always drawn in (see SortUnderDeck): further back first, and a
    /// wall over the one it stands on.
    /// </summary>
    readonly List<(int Q, int R, int Level, float Depth, WallPiece Piece)> _underDeck = new();

    void SortUnderDeck() => _underDeck.Sort((a, b) => a.Depth.CompareTo(b.Depth));

    void DrawWallPiece(SpriteBatch sb, WallPiece w, bool shape = false)
    {
        if (w.Door is { } leaf) { DrawDoorPiece(sb, leaf, w.Quarter, w.Color, shape, w.Tag); return; }
        if (w.Sprite is { } sprite) { sb.Draw(shape ? _art.ShapeOf(sprite.Tex) : sprite.Tex, sprite.At, w.Color); if (!shape) Note(sprite.Tex, sprite.At, null, w.Color, w.Tag); return; }   // a step of wall stairs under a floor
        Texture2D Look(Texture2D t) => shape ? _art.ShapeOf(t) : t;
        // A fence is drawn from its own pictures, laid out the same as a wall's.
        Texture2D se = w.Fence ? (w.Bare ? _art.FenceSouthEastBare : _art.FenceSouthEast) : _art.WallSouthEast, ne = w.Fence ? (w.Bare ? _art.FenceNorthEastBare : _art.FenceNorthEast) : _art.WallNorthEast, north = w.Fence ? _art.FenceNorth : _art.WallNorth;
        if (w.Window) { se = _art.WindowSouthEast; ne = _art.WindowNorthEast; north = _art.WindowNorth; }
        if (w.Stone) { se = _art.StoneWallSouthEast; ne = _art.StoneWallNorthEast; north = _art.StoneWallNorth; }
        // The face's bottom row sits a pixel below the line between the two centres.
        float top = w.Foot.Y + 1 - Art.WallTexH;
        const int Q = Art.WallRun / 4;
        switch (w.Dir)
        {
            case 0:   // down to the south-east
                sb.Draw(Look(se), new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                if (!shape) Note(se, new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color, w.Tag);
                break;
            case 1:   // up to the north-east
                sb.Draw(Look(ne), new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                if (!shape) Note(ne, new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color, w.Tag);
                break;
            default:  // north: end on, each quarter a step further up the screen
                float y = top - Art.WallNorthStep - w.Quarter * Art.WallNorthStep;
                int skip = Math.Clamp((int)MathF.Ceiling(w.ClipTop - y), 0, north.Height);
                // With a wall standing on it, its top doesn't show: only the end, below the cap.
                if (w.Covered) skip = Math.Max(skip, Art.WallNorthStep + Art.WallCap);
                sb.Draw(Look(north), new Vector2(w.Foot.X - Art.WallNorthW / 2, y + skip), new Rectangle(0, skip, Art.WallNorthW, north.Height - skip), w.Color);
                if (!shape) Note(north, new Vector2(w.Foot.X - Art.WallNorthW / 2, y + skip), new Rectangle(0, skip, Art.WallNorthW, north.Height - skip), w.Color, w.Tag);
                break;
        }
    }
}
