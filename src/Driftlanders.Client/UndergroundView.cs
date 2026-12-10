using System;
using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// Works out, each frame, which cells of ground are drawn see-through so
/// players can be seen: whatever covers a body, and, for the local player
/// underground (under a roof, or down a pit), the ground hiding the space
/// they are in plus a lens around them. Nothing north of them is ever cut.
/// Underground only the underground is drawn at all: that space with its
/// floor, walls and what is in it. The surface, the sky and everything up
/// there are left out.
/// The renderer draws by these sets and the mouse picks by them.
/// </summary>
public sealed class UndergroundView
{
    readonly IslandWorld _world;
    readonly TerrainCache _tiles;

    public UndergroundView(IslandWorld world, TerrainCache tiles)
    {
        _world = world;
        _tiles = tiles;
    }

    /// <summary>Ground cells drawn see-through this frame, and the columns that have any.</summary>
    readonly HashSet<(int, int, int)> _ghost = new();
    readonly HashSet<(int, int)> _ghostCols = new();
    /// <summary>See-through cells that touch the open space around the player.</summary>
    readonly HashSet<(int, int, int)> _shell = new();
    readonly HashSet<(int, int, int)> _caveShell = new();
    /// <summary>Shell cells that are only roof (over the space, not beside it): just their tops are drawn, so they don't veil the far wall.</summary>
    readonly HashSet<(int, int, int)> _roofOnly = new();

    public IReadOnlySet<(int, int, int)> Ghost => _ghost;
    public IReadOnlySet<(int, int)> GhostCols => _ghostCols;
    public IReadOnlySet<(int, int, int)> Shell => _shell;
    public IReadOnlySet<(int, int, int)> RoofOnly => _roofOnly;

    /// <summary>
    /// How far, in hexes, the space the local player is in is followed underground. Past it
    /// there is only darkness.
    /// </summary>
    public const int CaveRadius = 10;

    /// <summary>The open cells of the space the local player is in underground, and those cells plus every cell touching one.</summary>
    readonly HashSet<(int, int, int)> _shown = new();

    /// <summary>
    /// Underground only the underground is drawn: is this open cell part of the space the local
    /// player is in? Above ground everything is.
    /// </summary>
    public bool InSpace((int Q, int R, int Level) cell) => !IsUnderground || _caveSeen.Contains(cell);

    /// <summary>
    /// Underground only the underground is drawn: does this cell belong to it, as part of the
    /// space the local player is in or as its floor, a wall or its roof? Above ground everything does.
    /// </summary>
    public bool Shows((int Q, int R, int Level) cell) => !IsUnderground || _shown.Contains(cell);

    /// <summary>Is something at this spot (feet in world pixels, height in levels) inside that space?</summary>
    public bool InSpaceAt(float x, float y, float z)
    {
        if (!IsUnderground) return true;
        var (q, r) = Hex.FromPixel(x, y);
        int level = (int)MathF.Floor(z + 0.01f);
        return _caveSeen.Contains((q, r, level)) || _caveSeen.Contains((q, r, level + 1));
    }

    /// <summary>
    /// Is the local player underground this frame (under a roof, or with ground between them
    /// and the camera)? Then the lens is on, and only what they can see should be selectable.
    /// </summary>
    public bool IsUnderground { get; private set; }

    /// <summary>Works out this frame's see-through cells: for every player, and more for the local one (viewer) underground.</summary>
    public void Build(IReadOnlyList<PlayerVisual> players, (float X, float Y, float Z)? viewer)
    {
        _ghost.Clear();
        _ghostCols.Clear();
        _shell.Clear();
        IsUnderground = false;
        SolidBefore = int.MinValue;
        // Above ground nothing is ever cut or faded, whatever stands in front of anyone: a player
        // behind something shows through it as a ghost instead (WorldRenderer.BodyGhostAlpha).
        if (viewer is not { } v) return;
        var (pq, pr) = Hex.FromPixel(v.X, v.Y);
        int floor = _world.FloorBelowAtPixel(v.X, v.Y, v.Z + 0.01f);
        int zi = floor == IslandWorld.NoGround ? (int)MathF.Floor(v.Z) : floor;

        // Underground means under a roof, or down a pit: walled in two levels high on at least five sides.
        int walls = 0;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (_world.GroundAt(pq + dq, pr + dr, zi) && _world.GroundAt(pq + dq, pr + dr, zi + 1)) walls++;
        IsUnderground = Roofed(pq, pr, zi) || walls >= 5;
        if (IsUnderground)
        {
            // Everyone else: just enough to see them where they stand.
            foreach (var other in players)
                if (other.State.Mode == PlayerMode.Walking) Uncover(other.WorldPos.X, other.WorldPos.Y, other.State.Z, StepKept);
            Uncover(v.X, v.Y, v.Z, 0f);

            // The space they're in, worked out again only when they change cell or the world changes.
            var key = (pq, pr, zi, _world.Edits.Version);
            if (key != _caveKey)
            {
                _caveKey = key;
                FindCave(pq, pr, zi);
            }
            // Nothing to the north of them (further from the camera) is ever cut: what's in the way of
            // digging on that way has to be plain to see. Only what's level with them or nearer goes.
            _keepBefore = SolidBefore = Iso.HalfRowOf(pq, pr);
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
        _shown.Clear();
        void Visit(int q, int r, int level)
        {
            if (Hex.Distance(q, r, pq, pr) > CaveRadius || level < zi - 6 || level > zi + 8) return;
            if (_caveSeen.Count >= 3000 || !Roofed(q, r, level) || !_caveSeen.Add((q, r, level))) return;
            _caveQueue.Enqueue((q, r, level));
        }
        // Where they stand always counts, roofed or not (down a pit the sky is overhead).
        for (int up = 0; up <= 1; up++)
            if (!_world.IsSolid(pq, pr, zi + up) && _caveSeen.Add((pq, pr, zi + up))) _caveQueue.Enqueue((pq, pr, zi + up));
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
        // All that is drawn underground: the space, and whatever touches it.
        foreach (var (q, r, level) in _caveSeen)
        {
            _shown.Add((q, r, level));
            _shown.Add((q, r, level - 1));
            _shown.Add((q, r, level + 1));
            foreach (var (dq, dr) in Hex.Neighbors) _shown.Add((q + dq, r + dr, level));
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
    public int SolidBefore { get; private set; } = int.MinValue;

    /// <summary>While set, cells in half rows before this one (north of the local player) are not made see-through.</summary>
    int _keepBefore = int.MinValue;

    void Add(int q, int r, int level)
    {
        if (Iso.HalfRowOf(q, r) < _keepBefore) return;
        if (_ghost.Add((q, r, level))) _ghostCols.Add((q, r));
    }

    /// <summary>
    /// On the surface, ground that stands just one level above a player's feet is left alone even
    /// where it covers them: the renderer shows the hidden part of them through it instead.
    /// </summary>
    public const float StepKept = 1f;

    /// <summary>
    /// Marks see-through whatever ground, in any hex in front, actually covers a player's body
    /// and rises more than <paramref name="keep"/> levels above their feet.
    /// </summary>
    bool Uncover(float x, float y, float z, float keep)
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
                    if (level + 1 > MathF.Floor(z + 0.01f) + keep + 0.01f && _tiles.GroundAt(col, q, r, level)) { Add(q, r, level); any = true; }
            }
        }
        return any;
    }
}
