using System;
using System.IO;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>While playing: running out walls and doors between two tiles, laying floors, and swapping standing wall sections.</summary>
public sealed partial class DriftGame
{
    /// <summary>Walls take two picks: the tile one starts in, then a tile in line with it, both with a right click. Left click calls it off.</summary>
    void UpdateWallPlacing(GameSession session, bool walling, PlayInput input, Point mouseView, bool door = false)
    {
        _wallRun = null;
        if (!walling || session.World == null || session.MyState is not { Mode: PlayerMode.Walking }) { _wallStart = null; _swapStart = null; _swap = null; _swap2 = null; return; }
        bool press = input.ClickPressed;
        if (input.RightHeld) _wallStart = null;
        if (!door && UpdateWallSwap(session, input, mouseView)) return;
        (int Q, int R, int Level)? hover = _placeTarget is { } hp ? ItemUse.WallCell(session.World, hp) : null;
        if (_wallStart is not { } ws) { if (press && hover != null) _wallStart = hover; return; }
        // With the mouse over open air there is no face to point at: the tile under it at the wall's own height will do,
        // so a wall can be run out past the edge of what holds it up.
        if (hover == null && _renderer != null && !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null))
        {
            var (aq, ar) = _renderer.HexAtLevel(mouseView.ToVector2(), ws.Level);
            hover = (aq, ar, ws.Level);
        }
        if (hover is not { } h) return;
        _wallRun = SnapLine(ws.Q, ws.R, h.Q, h.R, lines: 8);   // doors hang due east or west too since 0.3.1 (Miller)
        // Due east or west a section is half the way to the next hex in line (Miller, 0.3.1): the mouse itself says how many halves.
        // The tile under the mouse near the middle of an edge is one of the pair beside it, so the point itself is looked at too.
        if (_renderer != null && (_options.Bot == null && IsActive || _options.FakeMouse != null))
        {
            var (mx, my) = _renderer.WorldAtLevel(mouseView.ToVector2(), ws.Level);
            if (SnapLineTo(ws.Q, ws.R, mx, my) is { Dir: >= Hex.East } ew) _wallRun = ew;
            else if (_wallRun is { Dir: >= Hex.East } hexEw && SnapLineTo(ws.Q, ws.R, mx, my, only: hexEw.Dir) is { } along) _wallRun = along;
        }
        if (door && _wallRun is { } one) _wallRun = (one.Dir, 1);   // a door is one section long
        if (_wallRun is { } way) _wallDir = way.Dir;
        if (press && _wallRun is not { } run) _wallStart = null;   // the same tile again: never mind
        else if (door)
        {
            if (press && ItemUse.DoorProblem(session.World, session.MyState.Value, session.MyInventory, ws.Q, ws.R, ws.Level, _wallRun!.Value.Dir, HeldDoorKind) == null)
            {
                session.PlaceDoor(ws.Q, ws.R, ws.Level, _wallRun.Value.Dir, HeldDoorKind);
                _wallStart = null;
                _wallRun = null;
            }
        }
        else if (press && ItemUse.WallProblem(session.World, session.MyState.Value, session.MyInventory, ws.Q, ws.R, ws.Level, _wallRun!.Value.Dir, _wallRun.Value.Length, HeldWallKind) == null)
        {
            session.PlaceWall(ws.Q, ws.R, ws.Level, _wallRun.Value.Dir, _wallRun.Value.Length, HeldWallKind);
            _wallStart = null;
            _wallRun = null;
        }
    }

    /// <summary>
    /// Oak Floor (Miller, 0.2.3): a click boards the one piece of a tile under the mouse; press, hold and drag
    /// to another tile and the whole area between the two goes down on release. The right button lays, a left click calls a drag off.
    /// </summary>
    void UpdateFloorPlacing(GameSession session, bool flooring, PlayInput input, Point mouseView)
    {
        _floorEnd = null;
        _floorHover = null;
        if (!flooring || session.World == null || _renderer == null || session.MyState is not { Mode: PlayerMode.Walking }) { _floorStart = null; return; }
        bool mouseOn = !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null);
        if (input.RightHeld) _floorStart = null;
        if (_floorStart is not { } fs)
        {
            // The piece under the mouse, on the surface it points at.
            if (!mouseOn) return;
            if (_placeTarget is { } hp)
            {
                int level = ItemUse.BlockCell(session.World, hp).Level;
                _floorHover = (_renderer.FloorPieceAtLevel(mouseView.ToVector2(), level, ItemUse.ShapeOf(_floorItem)) is var at ? (at.Q, at.R, level, at.Piece) : default);
            }
            // Out over a void (Miller, 0.2.3): where the mouse points at no surface a floor could lie on, it is the piece
            // at the height of your feet, if that is next to something a floor can start from.
            // The same goes for a surface two or more levels down from your feet: that is a drop to bridge, not a floor to board.
            int feet = (int)MathF.Round(session.MyState.Value.Z);
            if (_floorHover is not { } on || on.Level <= feet - 2 || !ItemUse.FloorStart(session.World, on.Q, on.R, on.Level))
            {
                var air = _renderer.FloorPieceAtLevel(mouseView.ToVector2(), feet, ItemUse.ShapeOf(_floorItem));
                if (!ItemUse.FloorHeld(session.World, air.Q, air.R, feet) && ItemUse.FloorReach(session.World, air.Q, air.R, feet))
                    _floorHover = (air.Q, air.R, feet, air.Piece);
            }
            if (_floorHover is not { } hov) return;
            // Shift: the whole tile, every piece of it still bare, at one floor a piece (Miller, 0.4.1).
            var held = Keyboard.GetState();
            if (held.IsKeyDown(Keys.LeftShift) || held.IsKeyDown(Keys.RightShift) || _options.Sprint) _floorHover = hov with { Piece = ItemUse.WholeTile };
            if (input.ClickPressed) _floorStart = _floorHover;
            return;
        }
        // Held: the far corner is the tile under the mouse at the first one's height.
        var end = mouseOn ? _renderer.HexAtLevel(mouseView.ToVector2(), fs.Level) : (fs.Q, fs.R);
        bool dragged = end.Q != fs.Q || end.R != fs.R;
        if (input.ClickHeld) { if (dragged) _floorEnd = end; else _floorHover = fs; return; }
        // Let go: the area if it was dragged out to another tile, else the one piece that was clicked.
        _floorStart = null;
        var me = session.MyState.Value;
        if (!dragged)
        {
            if (ItemUse.FloorPieceProblem(session.World, me, session.MyInventory, fs.Q, fs.R, fs.Level, fs.Piece, _floorItem) == null)
                session.PlaceFloor(fs.Q, fs.R, fs.Level, fs.Q, fs.R, fs.Piece, _floorItem);
        }
        else if (ItemUse.FloorProblem(session.World, me, session.MyInventory, fs.Q, fs.R, fs.Level, end.Q, end.R, _floorItem) == null)
            session.PlaceFloor(fs.Q, fs.R, fs.Level, end.Q, end.R, item: _floorItem);
    }

    /// <summary>Laying a floor: the piece the button went down on (while it is held), the tile dragged out to, and the piece under the mouse.</summary>
    (int Q, int R, int Level, int Piece)? _floorStart;
    (int Q, int R)? _floorEnd;
    (int Q, int R, int Level, int Piece)? _floorHover;

    /// <summary>
    /// Swapping walls for another kind (Miller, 0.2.3: walls for windows and back): with a wall item in hand, a click
    /// on the face of a standing section of another kind replaces it; press, drag along the row and let go to replace
    /// every such section between. The top edge of a wall still starts a new wall up there. Returns whether the
    /// mouse is busy with a swap, so the ordinary two-pick placing leaves it alone.
    /// </summary>
    bool UpdateWallSwap(GameSession session, PlayInput input, Point mouseView)
    {
        _swap = null;
        _swap2 = null;
        if (_renderer == null || session.World is not { } world || session.MyState is not { Mode: PlayerMode.Walking } st || _wallStart != null) { _swapStart = null; return false; }
        bool mouseOn = !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null);
        var kind = HeldWallKind;
        Pick? Section(Func<Pick, bool> ok)
        {
            if (!mouseOn) return null;
            // The wall has to be the front-most thing under the mouse, like any selection.
            if (FrontPick(world, st, mouseView, ok, true, false, false) is { } front) return front.Pick is { IsWall: true } ? front.Pick : null;
            bool was = _renderer.PickWalls;
            _renderer.PickWalls = true;
            var found = _renderer.PickFace(mouseView.ToVector2(), Nearby(st), ok);
            _renderer.PickWalls = was;
            return found;
        }
        if (_swapStart is { } ss)
        {
            if (input.RightHeld) { _swapStart = null; return true; }
            // The far end: a section of the same row under the mouse. Off the row, the last one pointed at stays.
            if (ss.Dir >= Hex.East)
            {
                // Due east-west (0.3.1) a row is east and west halves by turns: count halves from the start's centre, eastward.
                int Hop(Pick p) => (p.Q - ss.Q) / 2;
                int Index(int dir, int hop) => dir == Hex.East ? 2 * hop : 2 * hop - 1;
                bool InHalfRow(Pick p) => p.IsWall && p.WallDir >= Hex.East && p.Level == ss.Level && (p.Q - ss.Q) % 2 == 0 && p.R - ss.R == -Hop(p)
                    && Math.Abs(Index(p.WallDir, Hop(p)) - Index(ss.Dir, 0)) < ItemUse.MaxWallLength;
                int start = Index(ss.Dir, 0);
                if (Section(InHalfRow) is { } end) _swapReach = Index(end.WallDir, Hop(end)) - start;
                (_swap, _swap2) = HalfRuns(ss.Q, ss.R, ss.Level, Math.Min(start, start + _swapReach), Math.Max(start, start + _swapReach));
            }
            else
            {
                var (dq, dr) = Hex.Lines[ss.Dir];
                int Along(Pick p) => dq != 0 ? (p.Q - ss.Q) / dq : (p.R - ss.R) / dr;
                bool InRow(Pick p) => p.IsWall && p.WallDir == ss.Dir && p.Level == ss.Level && p.Q - ss.Q == Along(p) * dq && p.R - ss.R == Along(p) * dr
                    && Math.Abs(Along(p)) < ItemUse.MaxWallLength;
                if (Section(InRow) is { } end) _swapReach = Along(end);
                int lo = Math.Min(0, _swapReach), hi = Math.Max(0, _swapReach);
                _swap = (ss.Q + dq * lo, ss.R + dr * lo, ss.Level, ss.Dir, hi - lo + 1);
                _swap2 = null;
            }
            if (input.ClickHeld) return true;
            foreach (var part in new[] { _swap, _swap2 })
                if (part is { } run && ItemUse.WallSwapProblem(world, st, session.MyInventory, run.Q, run.R, run.Level, run.Dir, run.Length, kind) == null)
                    session.SwapWalls(run.Q, run.R, run.Level, run.Dir, run.Length, kind);
            _swapStart = null;
            _swap = null;
            _swap2 = null;
            return true;
        }
        // Pointing at a wall's top edge is for building on top of it, not for swapping it.
        if (_placeTarget is { IsTop: true, IsWall: false } t && !world.IsSolid(t.Q, t.R, t.Level) && world.Edits.BlockAt(t.Q, t.R, t.Level) == BlockKind.None
            && world.Edits.WallTouches(t.Q, t.R, t.Level)) return false;
        if (Section(p => p.IsWall && ItemUse.InReach(world, st, p) && ItemUse.WallSwappable(world, p.Q, p.R, p.Level, p.WallDir, kind)) is not { } sec) return false;
        _swap = (sec.Q, sec.R, sec.Level, sec.WallDir, 1);
        _swap2 = null;
        if (input.ClickPressed) { _swapStart = (sec.Q, sec.R, sec.WallDir, sec.Level); _swapReach = 0; }
        return true;
    }

    /// <summary>What the hatchet was aimed at when the button went down, and whether this press has done its one thing.</summary>
    Pick? _axeAim;
    bool _axeSpent;

    /// <summary>The Oak Wall Stairs a hatchet is pointing at.</summary>
    WallStair? _stairsTarget;

    /// <summary>The floor piece a hatchet would take up.</summary>
    (int Q, int R, int Level, int Piece)? _floorTake;

    /// <summary>Swapping walls: the section the button went down on, how many sections along the row the mouse has gone, and the run it would swap.</summary>
    (int Q, int R, int Dir, int Level)? _swapStart;
    int _swapReach;
    (int Q, int R, int Level, int Dir, int Length)? _swap;
    /// <summary>Due east-west a dragged row can start and end between hexes: then it takes a second run (0.3.1).</summary>
    (int Q, int R, int Level, int Dir, int Length)? _swap2;

    /// <summary>
    /// The halves lo to hi of an east-west row, counted eastward from the centre of (q, r) (half 2k runs east from the centre
    /// k hops east, half 2k - 1 west from it), as runs out from a hex's centre: one, or two when the row starts and ends between hexes.
    /// </summary>
    public static ((int Q, int R, int Level, int Dir, int Length)? A, (int Q, int R, int Level, int Dir, int Length)? B) HalfRuns(int q, int r, int level, int lo, int hi)
    {
        int n = hi - lo + 1;
        (int, int, int, int, int) At(int hop, int dir, int length) => (q + 2 * hop, r - hop, level, dir, length);
        int Floor2(int x) => (int)Math.Floor(x / 2.0);
        if (lo % 2 == 0) return (At(Floor2(lo), Hex.East, n), null);
        if (hi % 2 != 0) return (At(Floor2(hi + 1), Hex.West, n), null);
        return (At(Floor2(hi), Hex.West, n - 1), At(Floor2(hi), Hex.East, 1));
    }
    /// <summary>Building a wall: the cell picked first, and where the mouse would run it to.</summary>
    (int Q, int R, int Level)? _wallStart;
    (int Dir, int Length)? _wallRun;
    /// <summary>The way the last wall or door was run: a new one is previewed that way before its first tile is picked.</summary>
    int _wallDir;
    string _wallNote = "";

    /// <summary>
    /// The straight run from hex a that best matches pointing at hex b: the nearest in angle of the wall lines
    /// (the six hex directions, and due east and west, 0.3), and how many steps along it. Null for the same hex.
    /// </summary>
    internal static (int Dir, int Length)? SnapLine(int aq, int ar, int bq, int br, int lines = 8)
    {
        if (aq == bq && ar == br) return null;
        var (bx, by) = Hex.Center(bq, br);
        return SnapLineTo(aq, ar, bx, by, lines);
    }

    /// <summary>The same, toward a world point; with <paramref name="only"/>, along that line whatever the angle.</summary>
    internal static (int Dir, int Length)? SnapLineTo(int aq, int ar, float bx, float by, int lines = 8, int only = -1)
    {
        var (ax, ay) = Hex.Center(aq, ar);
        float vx = bx - ax, vy = by - ay, vlen = MathF.Sqrt(vx * vx + vy * vy);
        if (vlen < 0.5f) return null;
        int best = 0;
        float bestCos = float.MinValue, steps = 0;
        for (int i = 0; i < lines; i++)
        {
            if (only >= 0 && i != only) continue;
            var (nx, ny) = Hex.Center(Hex.Lines[i].Dq, Hex.Lines[i].Dr);
            float dot = vx * nx + vy * ny, nn = nx * nx + ny * ny;
            float cos = dot / (vlen * MathF.Sqrt(nn));
            if (cos > bestCos + 0.0001f) { bestCos = cos; best = i; steps = dot / nn; }
        }
        // Due east or west a section is a half step (0.3.1): two to the hex two columns over.
        if (best >= Hex.East) steps *= 2;
        return (best, Math.Clamp((int)MathF.Round(steps), 1, s_wallCap));
    }
}
