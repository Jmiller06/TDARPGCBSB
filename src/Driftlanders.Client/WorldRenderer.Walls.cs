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
    void AddWall(int q, int r, int dir, int level, Color color, float bias, WallKind? kind = null, bool real = false)
    {
        var tag = real ? new SeenTag(Seen.Wall, q, r, level, dir) : default;
        var made = kind ?? _world.Edits.WallKindAt(q, r, dir, level);
        bool isFence = made.IsFence(), isWindow = made == WallKind.WoodWindowFrame, isStone = made == WallKind.StoneWall, isMarble = made == WallKind.MarbleWall;
        var (dq, dr) = Hex.Lines[dir];
        // An east or west half (0.3.1) ends between two hexes, in the middle of the edge they share: no block stands at that end.
        bool half = dir >= Hex.East;
        if (!_under.Shows((q, r, level)) && !_under.Shows((q + dq, r + dr, level))) return;   // underground, walls up on the surface are not drawn
        bool faint = _under.TouchedWall(q, r, dir, level);   // hidden, but you are pushed up against it: it shows faintly
        if (_under.LensHidesWall(q, r, dir, level) && !faint) return;   // indoors: in the lens in front of you, or joined to a wall or beam that is
        bool blockA = _world.Edits.BlockAt(q, r, level).IsSolid(), blockB = !half && _world.Edits.BlockAt(q + dq, r + dr, level).IsSolid();
        bool postA = IsPost(_world.Edits.BlockAt(q, r, level)), postB = !half && IsPost(_world.Edits.BlockAt(q + dq, r + dr, level));
        // A fence's end stick is left off where the fence runs on to an Wooden Post, and where another fence
        // section met there draws the stick they share (Miller, 0.2.3): the first of them, counting round the hex.
        bool FenceBefore(int hq, int hr, int upTo)
        {
            for (int d = 0; d < upTo; d++)
                if (_world.Edits.HasWall(hq, hr, d, level) && _world.Edits.WallKindAt(hq, hr, d, level).IsFence()) return true;
            return false;
        }
        // Where two fence halves meet between hexes, the east one draws the stick they share.
        bool bareA = isFence && (postA || FenceBefore(q, r, dir)),
            bareB = isFence && (half ? dir == Hex.West && _world.Edits.HasWall(q + dq, r + dr, Hex.East, level) && _world.Edits.WallKindAt(q + dq, r + dr, Hex.East, level).IsFence()
                : postB || FenceBefore(q + dq, r + dr, Hex.OppositeLine(dir)));
        bool Bare(int i) => (i == 0 && bareA) || (i == 3 && bareB);
        var foot = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
        // A wall coming up from the south stands in front of the block it meets; nothing is cut.
        const float clip = float.MinValue;
        // With a wall standing on it, an end-on wall's top strip doesn't show.
        bool covered = _world.Edits.HasWall(q, r, dir, level + 1);
        if (faint) color *= TouchAlpha;
        else if (!isFence && WallHides(foot, dir, level)) color *= SeeThrough;
        // Half rows: the first two quarters stand in this hex, the other two in the neighbour.
        int h = Iso.HalfRowOf(q, r), dh = Iso.HalfRowOf(dq, dr);
        for (int i = 0; i < 4; i++)
        {
            // The quarter that would sit inside a log or beam is left out, so the wall meets the block's face.
            const int trim = 0;
            if ((i == 0 && blockA && !postA) || (i == 3 && blockB && !postB)) continue;
            // Each quarter stands where it stands: at its middle, north to south. That alone puts it behind a block it
            // leaves northward and in front of one it comes up to from the south, and under any floor laid over it.
            float depth = h + dh * (i + 0.5f) / 4f + bias;
            // An Wooden Post is thinner than a quarter: the end quarter runs on to it (Miller, 0.2.3), and counts as just behind
            // the post whichever way it leaves, so the post stands in front of the wall's end and the wall reads as joined to it.
            if (i == 0 && postA) depth = h - 0.01f + bias;
            if (i == 3 && postB) depth = h + dh - 0.01f + bias;
            _actors.Add(new Actor(depth, null, null, Wall: new WallPiece(foot, dir, i, color, clip, covered, Fence: isFence, Bare: Bare(i), Window: isWindow, Tag: tag, Stone: isStone, Level: level, Depth: depth, Trim: trim, Marble: isMarble, Wood: made.Wood(), Oath: made.Oath(), Basalt: made == WallKind.BasaltWall)));
        }
    }

    /// <summary>
    /// Oak Wall Stairs on a wall section: four steps, each sorted on its own like the wall's quarters. On the side
    /// of the wall that faces the camera they go just after the wall behind them; on the far side, before it.
    /// </summary>
    void AddWallStairs(WallStair st, Color color, float bias, bool overlay = false, bool real = false)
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
            float depth = h + dh * t + bias;
            if (st.Dir == 2) depth = h + dh * (k + 1) / 4f - 0.05f + bias;        // beside an end-on wall: from this step's far end
            else if (out_ > 0) depth += 0.05f;                                     // in front of the wall
            else depth += out_ - 0.2f;                                             // behind it
            _actors.Add(new Actor(depth, null, null, Sprite: (overlay ? _art.ShapeOf(_art.WallStairSteps[st.Dir, st.Flags, k]) : _art.Of(st.Wood).WallStairSteps[st.Dir, st.Flags, k], at, color), Tag: tag, Level: st.Level));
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
        if (dir == Hex.West) { foot.X -= Art.EastRun; dir = Hex.East; }   // a west half is an east one seen from its other end
        int run = dir == Hex.East ? Art.EastRun : Art.WallRun;
        float slope = dir == Hex.East ? 0f : (dir == 0 ? 1f : -1f) * Art.WallRise / Art.WallRun;
        foreach (var (ps, _, pz) in _playerScreens)
        {
            if (pz >= level + 1 - 0.01f) continue;                        // on top of it or higher
            if (ps.X + 5 < foot.X || ps.X - 5 > foot.X + run) continue;
            // The wall's foot line under the player, and where their feet are on that same level.
            float lineY = foot.Y + Math.Clamp(ps.X - foot.X, 0, run) * slope;
            float feetY = ps.Y + (pz - level) * Art.LevelPx;
            if (feetY >= lineY) continue;                                 // in front of it
            if (ps.Y - 22 < lineY + 1 && ps.Y > lineY - Art.WallTexH - Art.WallRise) return true;
        }
        return false;
    }

    /// <summary>One quarter of a wall section; with <paramref name="shape"/>, only its shape in its colour (for the light map).</summary>
    void DrawWallPiece(Painter sb, WallPiece w, bool shape = false, Vector4? blend = null)
    {
        // For the light map, a quarter lit as part of its wall's plane: how lit it is at its bottom left, bottom right,
        // top left and top right, blended between them in thin strips of its shape.
        void Blended(Texture2D tex, Vector2 at, Rectangle src, Vector4 lit)
        {
            const int Bands = 3;
            for (int x = 0; x < src.Width; x++)
            {
                float u = (x + 0.5f) / src.Width, low = MathHelper.Lerp(lit.X, lit.Y, u), high = MathHelper.Lerp(lit.Z, lit.W, u);
                for (int band = 0; band < Bands; band++)
                {
                    int y0 = src.Height * band / Bands, y1 = src.Height * (band + 1) / Bands;
                    sb.Draw(tex, new Vector2(at.X + x, at.Y + y0), new Rectangle(src.X + x, src.Y + y0, 1, y1 - y0), Grey(MathHelper.Lerp(high, low, (band + 0.5f) / Bands)));
                }
            }
        }
        if (w.Door is { } leaf) { DrawDoorPiece(sb, leaf, w.Quarter, w.Color, shape, w.Tag, w.Depth); return; }
        if (sb.Recording) sb.Cell(w.Level, w.Depth);
        if (w.Sprite is { } sprite) { sb.Draw(shape ? _art.ShapeOf(sprite.Tex) : sprite.Tex, sprite.At, w.Color); if (!shape) Note(sprite.Tex, sprite.At, null, w.Color, w.Tag); return; }   // a step of wall stairs under a floor
        Texture2D Look(Texture2D t) => shape ? _art.ShapeOf(t) : t;
        // A fence is drawn from its own pictures, laid out the same as a wall's.
        var wood = _art.Of(w.Wood);   // oak, maple or pine (0.4.4)
        Texture2D se = w.Fence ? (w.Bare ? wood.FenceSouthEastBare : wood.FenceSouthEast) : wood.WallSouthEast, ne = w.Fence ? (w.Bare ? wood.FenceNorthEastBare : wood.FenceNorthEast) : wood.WallNorthEast, north = w.Fence ? wood.FenceNorth : wood.WallNorth;
        if (w.Window) { se = _art.WindowSouthEast; ne = _art.WindowNorthEast; north = _art.WindowNorth; }
        if (w.Stone) { se = _art.StoneWallSouthEast; ne = _art.StoneWallNorthEast; north = _art.StoneWallNorth; }
        if (w.Marble) { se = _art.MarbleWallSouthEast; ne = _art.MarbleWallNorthEast; north = _art.MarbleWallNorth; }
        var east = w.Marble ? _art.MarbleWallEast : w.Stone ? _art.StoneWallEast : w.Window ? _art.WindowEast : w.Fence ? (w.Bare ? wood.FenceEastBare : wood.FenceEast) : wood.WallEast;
        if (w.Basalt) { se = _art.Basalt.WallSouthEast; ne = _art.Basalt.WallNorthEast; north = _art.Basalt.WallNorth; east = _art.Basalt.WallEast; }
        if (w.Oath > 0)
        {
            // Each takes its part of the texture from where its picture's left edge is, and from its level (0.5.1).
            se = _art.OathWall(w.Oath, 0, w.Foot.X, w.Level); ne = _art.OathWall(w.Oath, 1, w.Foot.X, w.Level);
            north = _art.OathWall(w.Oath, 2, w.Foot.X - Art.WallNorthW / 2, w.Level);
            east = _art.OathWall(w.Oath, 3, w.Dir == Hex.West ? w.Foot.X - Art.EastRun : w.Foot.X, w.Level);
        }
        // The face's bottom row sits a pixel below the line between the two centres.
        float top = w.Foot.Y + 1 - Art.WallTexH;
        const int Q = Art.WallRun / 4;
        switch (w.Dir)
        {
            case 0:   // down to the south-east
                if (shape && blend is { } b0) { Blended(Look(se), new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), b0); break; }
                sb.Draw(Look(se), new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                if (!shape) Note(se, new Vector2(w.Foot.X + w.Quarter * Q, top), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color, w.Tag);
                break;
            case 1:   // up to the north-east
                if (shape && blend is { } b1) { Blended(Look(ne), new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), b1); break; }
                sb.Draw(Look(ne), new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color);
                if (!shape) Note(ne, new Vector2(w.Foot.X + w.Quarter * Q, top - (Art.WallRise - 1)), new Rectangle(w.Quarter * Q, 0, Q, Art.WallRise + Art.WallTexH), w.Color, w.Tag);
                break;
            case Hex.East:   // due east, square on to the camera (0.3): four quarters of one column since 0.3.1
            case Hex.West:   // due west (0.3.1): the same, out to the left of its hex's centre
            {
                const int EQ = Art.EastRun / 4;
                // Trim: pixels cut off the start (positive) or the end (negative) where the section meets a block's face.
                int from = Math.Max(w.Trim, 0), width = EQ - Math.Abs(w.Trim);
                int slot = w.Dir == Hex.West ? -(w.Quarter + 1) : w.Quarter;
                var at = new Vector2(w.Foot.X + slot * EQ + from, top);
                var src = new Rectangle((w.Dir == Hex.West ? 3 - w.Quarter : w.Quarter) * EQ + from, 0, width, Art.WallTexH);
                if (shape && blend is { } be) { Blended(Look(east), at, src, be); break; }
                sb.Draw(Look(east), at, src, w.Color);
                if (!shape) Note(east, at, src, w.Color, w.Tag);
                break;
            }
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
