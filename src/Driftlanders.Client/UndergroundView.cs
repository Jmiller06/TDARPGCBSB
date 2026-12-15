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
    public const int CaveRadius = 30;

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
    public bool Shows((int Q, int R, int Level) cell) => !IsUnderground || _shown.Contains(cell) || _blockers.Contains(cell);

    /// <summary>
    /// Underground, a torch is drawn even outside the space the player is in, as long as it is itself
    /// down in the ground (below where the seed put the surface, or with ground over it): torches mark
    /// the way back. Torches up on the surface stay left out with the rest of the surface.
    /// </summary>
    public bool ShowsTorch(int q, int r, int level) => !IsUnderground || _shown.Contains((q, r, level))
        || _world.Gen(q, r) is { Ground: true } gen && level < gen.Height || Roofed(q, r, level);

    readonly Dictionary<(int, int), int> _spaceFloor = new();
    readonly HashSet<(int, int, int)> _wallUp = new();
    /// <summary>How many levels the wall at the back of the space is drawn on up past the space's own height.</summary>
    public const int WallRise = 3;
    /// <summary>The sides of an open cell that its back wall stands on: north-west, north, north-east.</summary>
    static readonly int[] BackSides = { 1, 2, 3 };

    /// <summary>Underground: is this cell of ground part of the back wall drawn on up above the space, with solid rock in front of it?</summary>
    public bool RaisedWall((int Q, int R, int Level) cell) => IsUnderground && _wallUp.Contains(cell);

    /// <summary>
    /// Underground, is this cell of ground part of the ceiling: hanging over open space of the
    /// cave that is level with the player's feet or higher? Ceiling is not drawn (Miller, 2026-12-10:
    /// the back wall that rises higher than him is to show, blocks in the ceiling are not). Ground
    /// that stands on solid ground all the way up from the floor is wall, and stays.
    /// </summary>
    public bool Ceiling((int Q, int R, int Level) cell) => IsUnderground && _spaceFloor.TryGetValue((cell.Q, cell.R), out int low) && cell.Level > low && !_blockers.Contains(cell);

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

    public enum Forced { None, Surface, Underground }
    /// <summary>Draw the view as if above ground, or as if underground, whatever is the case: the two are mixed while one fades into the other.</summary>
    public Forced Force;

    /// <summary>Is someone here underground: under a roof of ground, or walled in two levels high on at least five sides?</summary>
    public bool Check((float X, float Y, float Z) v)
    {
        var (pq, pr) = Hex.FromPixel(v.X, v.Y);
        int floor = _world.FloorBelowAtPixel(v.X, v.Y, v.Z + 0.01f);
        int zi = floor == IslandWorld.NoGround ? (int)MathF.Floor(v.Z) : floor;
        int walls = 0;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (_world.GroundAt(pq + dq, pr + dr, zi) && _world.GroundAt(pq + dq, pr + dr, zi + 1)) walls++;
        return Roofed(pq, pr, zi) || walls >= 5;
    }

    /// <summary>Works out this frame's see-through cells: for every player, and more for the local one (viewer) underground.</summary>
    public void Build(IReadOnlyList<PlayerVisual> players, (float X, float Y, float Z)? viewer)
    {
        _ghost.Clear();
        _ghostCols.Clear();
        _shell.Clear();
        IsUnderground = false;
        InHole = false;
        SolidBefore = int.MinValue;
        _touched.Clear();
        _blockers.Clear();
        _touchedWalls.Clear();
        // Above ground nothing is ever cut or faded, whatever stands in front of anyone: a player
        // behind something shows through it as a ghost instead (WorldRenderer.BodyGhostAlpha).
        if (viewer is not { } v) { _lens = null; _deck.Clear(); _deckKey = (int.MinValue, 0, 0, 0); return; }
        var (pq, pr) = Hex.FromPixel(v.X, v.Y);
        int floor = _world.FloorBelowAtPixel(v.X, v.Y, v.Z + 0.01f);
        int zi = floor == IslandWorld.NoGround ? (int)MathF.Floor(v.Z) : floor;
        FindDeck(pq, pr, zi);
        _lens = _deck.Count > 0 ? (Iso.ToScreen(v.X, v.Y) - new Vector2(0, v.Z * Art.LevelPx + LensLift), Iso.Depth(v.X, v.Y), v.Z) : null;
        FindLensed(v.X, v.Y, v.Z, pq, pr);

        // Underground means under a roof, or down a pit: walled in two levels high on at least five sides.
        int walls = 0;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (_world.GroundAt(pq + dq, pr + dr, zi) && _world.GroundAt(pq + dq, pr + dr, zi + 1)) walls++;
        IsUnderground = Force == Forced.Underground || Force != Forced.Surface && (Roofed(pq, pr, zi) || walls >= 5);
        if (Force == Forced.Surface) { FindTouched(v.X, v.Y, v.Z); return; }   // the plain surface, nothing left out
        if (IsUnderground)
        {
            // The space they're in, worked out again only when they change cell or the world changes.
            var key = (pq, pr, zi, _world.Edits.Version);
            if (key != _caveKey)
            {
                _caveKey = key;
                _was.Clear(); _was.UnionWith(_shown);
                FindCave(pq, pr, zi);
                if (!_shown.SetEquals(_was)) Stamp++;   // only when what is shown really changed: lights are repainted on it
            }
            // With the surface left out, only the faces that look into the space are drawn. Of those,
            // the ground standing between the player and the camera, over their body on screen, is
            // left out too (Miller, 2026-12-10): what is behind it shows as it is, with no black cuts.
            var at = ((int)MathF.Round(v.X / 2f), (int)MathF.Round(v.Y / 2f), (int)MathF.Round(v.Z * 5f), _world.Edits.Version + Stamp * 7919);
            if (at != _coverKey)
            {
                _coverKey = at;
                _was.Clear(); _was.UnionWith(_cover);
                FindCover(v.X, v.Y, v.Z, CoverRadius, onlyShown: true);
                if (!_cover.SetEquals(_was)) Stamp++;
                _coverKey = (at.Item1, at.Item2, at.Item3, _world.Edits.Version + Stamp * 7919);
            }
            foreach (var (q, r, level) in _cover) Add(q, r, level);
            if (_cover.Count > 0) SolidBefore = int.MaxValue;
        }
        else if (Sunk(pq, pr, zi, HoleDepth))
        {
            // Down a hole dug in the ground, with open sky overhead (Miller, 2026-12-11): the surface
            // stays exactly as it is except for the ground that stands over the player or the tiles
            // right round them, by the same rule as underground. Where a piece is left out, what was
            // against it is drawn as a dark cut, not as a real face: those sides and tops are solid
            // ground that was never open, and must not read as steps you could walk on.
            var at = ((int)MathF.Round(v.X / 2f), (int)MathF.Round(v.Y / 2f), (int)MathF.Round(v.Z * 5f), -1 - _world.Edits.Version);
            if (at != _coverKey)
            {
                _coverKey = at;
                _was.Clear(); _was.UnionWith(_cover);
                FindCover(v.X, v.Y, v.Z, HoleCoverRadius, onlyShown: false);
                if (!_cover.SetEquals(_was)) Stamp++;
            }
            foreach (var (q, r, level) in _cover) Add(q, r, level);
            InHole = _cover.Count > 0;
        }
        else if (_cover.Count > 0) { _cover.Clear(); _coverKey = (int.MinValue, 0, 0, 0); Stamp++; }
        if (IsUnderground || InHole) FindBlockers(pq, pr, zi);
        FindTouched(v.X, v.Y, v.Z);
    }

    readonly HashSet<(int, int, int)> _blockers = new();

    /// <summary>
    /// Is this cell of ground, otherwise left out, shown because it stops the local player moving
    /// onto the tile next to them (Miller, 2026-12-10: a block over the step he wanted to climb could
    /// be neither seen nor picked)? It is drawn half see-through where it stands in front of them, and
    /// can be picked like any block, so the way can be cleared.
    /// </summary>
    public bool Blocker((int Q, int R, int Level) cell) => _blockers.Contains(cell);

    /// <summary>
    /// The hidden ground in the headroom over each of the six tiles round the player: over a step one
    /// level up, the two levels above its top; over a tile level with their feet, the level at their head.
    /// </summary>
    void FindBlockers(int pq, int pr, int zi)
    {
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            int q = pq + dq, r = pr + dr;
            bool step = _world.GroundAt(q, r, zi);
            for (int level = zi + 1; level <= zi + (step ? 2 : 1); level++)
                if (_world.GroundAt(q, r, level) && (_ghost.Contains((q, r, level)) || IsUnderground && (!_shown.Contains((q, r, level)) || _spaceFloor.TryGetValue((q, r), out int low) && level > low)))
                    _blockers.Add((q, r, level));
        }
    }

    readonly HashSet<(int, int, int)> _touched = new();
    readonly HashSet<(int, int, int, int)> _touchedWalls = new();
    /// <summary>How close to touching, in world pixels, counts as pushing up against something.</summary>
    const float TouchSlack = 2.5f;

    /// <summary>
    /// Is this hidden cell of ground, or hidden log or beam, one the local player is pushed up
    /// against? Then it is drawn faintly, so they can see what is stopping them.
    /// </summary>
    public bool Touched((int Q, int R, int Level) cell) => _touched.Contains(cell);

    /// <summary>Likewise for a hidden wall section (from (q, r) toward neighbour dir, at this level).</summary>
    public bool TouchedWall(int q, int r, int dir, int level)
    {
        if (_touchedWalls.Count == 0) return false;
        var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
        return _touchedWalls.Contains((hq, hr, hd, level));
    }

    /// <summary>The hidden things the local player's body is up against, at the heights their body is at.</summary>
    void FindTouched(float x, float y, float z)
    {
        bool AtBody(int level) => level + 1 > z + 0.01f && level < z + SimConfig.BodyHeight;
        foreach (var (q, r, level) in _lensBlocks)
            if (AtBody(level) && IslandWorld.DistToCenter(x, y, q, r) < IslandWorld.BlockRadius + SimConfig.BodyRadius + TouchSlack) _touched.Add((q, r, level));
        foreach (var (q, r, dir, level) in _lensWalls)
        {
            if (!AtBody(level)) continue;
            var (ax, ay) = Hex.Center(q, r);
            var (bx, by) = Hex.LineEnd(q, r, dir);
            float ex = bx - ax, ey = by - ay;
            float t = Math.Clamp(((x - ax) * ex + (y - ay) * ey) / (ex * ex + ey * ey), 0f, 1f);
            float dx = x - (ax + ex * t), dy = y - (ay + ey * t);
            if (dx * dx + dy * dy < MathF.Pow(IslandWorld.WallHalfWidth + SimConfig.BodyRadius + TouchSlack, 2)) _touchedWalls.Add((q, r, dir, level));
        }
        // Ground left out in front of them underground: a hex is about 10 pixels from its middle to a side.
        if (IsUnderground || InHole)
            foreach (var (q, r, level) in _cover)
                if (AtBody(level) && IslandWorld.DistToCenter(x, y, q, r) < 10f + SimConfig.BodyRadius + TouchSlack) _touched.Add((q, r, level));
    }

    readonly HashSet<(int, int, int)> _cover = new();
    (int, int, int, int) _coverKey = (int.MinValue, 0, 0, 0);
    /// <summary>Underground, the circle of screen round the player kept clear of higher ground in front of them (pixels before zoom).</summary>
    const float CoverRadius = 60f;
    /// <summary>Ground with its top up to this many levels above the feet is never left out: it is what you walk and jump on.</summary>
    const int CoverKeeps = 1;
    /// <summary>Down an open hole the circle is tighter: the player and the tiles next to them.</summary>
    const float HoleCoverRadius = 32f;
    /// <summary>Is the local player down an open hole with ground in front of them left out this frame?</summary>
    public bool InHole { get; private set; }

    /// <summary>
    /// Underground: the cells of ground that are drawn, stand nearer the camera than the player,
    /// rise more than a step above their feet, and lie over the circle round them on screen.
    /// The floor they walk on and the one-level steps they could jump onto always stay.
    /// </summary>
    void FindCover(float x, float y, float z, float radius, bool onlyShown)
    {
        _cover.Clear();
        var mid = Iso.ToScreen(x, y) - new Vector2(0, z * Art.LevelPx + LensLift);
        float mine = Iso.Depth(x, y) + 0.01f;
        var (pq, pr) = Hex.FromPixel(x, y);
        int z0 = (int)MathF.Floor(z + 0.01f) + CoverKeeps;   // the first level whose top is more than a step up
        for (int q = pq - 4; q <= pq + 4; q++)
            for (int r = pr - 4; r <= pr + 20; r++)
            {
                int h = Iso.HalfRowOf(q, r);
                if (h <= mine) continue;
                var c = Iso.HexCenter(q, r);
                float dx = MathF.Max(0f, MathF.Abs(c.X - mid.X) - Iso.HexW / 2f);
                if (dx >= radius) continue;
                for (int level = z0; level <= z0 + 20; level++)
                {
                    // What a cell covers on screen: its top, and its front sides below that.
                    float cellTop = c.Y - (level + 1) * Art.LevelPx - Iso.HexH / 2f, cellBottom = c.Y - level * Art.LevelPx + Iso.HexH / 2f;
                    if (cellBottom <= mid.Y - radius) break;        // higher ones are higher still on screen
                    float dy = cellTop > mid.Y ? cellTop - mid.Y : cellBottom < mid.Y ? mid.Y - cellBottom : 0f;
                    if (dx * dx + dy * dy >= radius * radius) continue;
                    if ((!onlyShown || _shown.Contains((q, r, level))) && _world.GroundAt(q, r, level)) _cover.Add((q, r, level));
                }
            }
    }

    /// <summary>Radius of the indoor lens, in screen pixels before zoom: about two hexes.</summary>
    public const float LensRadius = 60f;
    /// <summary>The lens is centred this far above the player's feet, on their middle.</summary>
    const float LensLift = 12f;
    (Vector2 Centre, float Depth, float Z)? _lens;

    /// <summary>Is the local player indoors: under a platform, with the deck over them left out?</summary>
    public bool Indoors => _deck.Count > 0;

    /// <summary>
    /// Indoors, a circle round the local player is kept clear of what stands in front of them:
    /// is a beam, log or stretch of wall at this point (screen space before zoom), drawn at this
    /// depth (half rows) with its top at this height, inside it and nearer the camera than they are?
    /// </summary>
    public bool LensHides(Vector2 point, float depth, float top)
    {
        if (_lens is not { } lens) return false;
        return depth > lens.Depth + 0.01f && top > lens.Z + 0.01f && Vector2.DistanceSquared(point, lens.Centre) <= LensRadius * LensRadius;
    }

    bool LensAt(int q, int r, int level)
    {
        var c = Iso.HexCenter(q, r);
        return LensHides(new Vector2(c.X, c.Y - (level + 0.5f) * Art.LevelPx), Iso.HalfRowOf(q, r), level + 1);
    }

    /// <summary>
    /// Is a torch in this cell left out by the indoor lens? Either the torch itself is in front
    /// of the player inside the circle, or it hangs on a block that the lens has left out.
    /// </summary>
    public bool LensHidesTorch(int q, int r, int level, BlockKind kind)
    {
        if (_lens == null) return false;
        if (kind.TorchFace() >= 0) return _lensBlocks.Contains((q, r, level));   // hung on the block in its own cell: goes with it
        if (LensAt(q, r, level)) return true;
        int mount = kind.TorchMount();
        return mount >= 0 && _lensBlocks.Contains((q + Hex.Neighbors[mount].Dq, r + Hex.Neighbors[mount].Dr, level));
    }

    /// <summary>Is the beam or log in this cell left out indoors: in the lens, or joined on its level to something that is?</summary>
    public bool LensHidesBlock(int q, int r, int level) => _lensBlocks.Contains((q, r, level));

    /// <summary>Is the wall section from (q, r) toward neighbour dir at this level left out indoors, likewise?</summary>
    public bool LensHidesWall(int q, int r, int dir, int level)
    {
        var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
        return _lensWalls.Contains((hq, hr, hd, level));
    }

    readonly HashSet<(int, int, int)> _lensBlocks = new();
    readonly HashSet<(int, int, int, int)> _lensWalls = new();
    (int, int, int, int) _lensKey = (int.MinValue, 0, 0, 0);

    readonly Queue<(int Q, int R, int Dir, int Level)> _lensQueue = new();

    /// <summary>
    /// What the indoor lens leaves out: every beam, log and wall section in front of the player
    /// inside the circle, and with each of those the rest of the flat face it is part of. For a
    /// wall that is the straight run it belongs to, end to end and storey on storey, with the
    /// posts it meets; for a post, the blocks stacked with it and any straight row of blocks it
    /// stands in. Walls that turn a corner away are another face and stay.
    /// </summary>
    void FindLensed(float x, float y, float z, int pq, int pr)
    {
        if (_lens == null)
        {
            if (_lensBlocks.Count + _lensWalls.Count > 0) { LensStamp++; _lensSum = 0; }
            _lensBlocks.Clear(); _lensWalls.Clear(); _lensKey = (int.MinValue, 0, 0, 0);
            return;
        }
        var key = ((int)MathF.Round(x / 2f), (int)MathF.Round(y / 2f), (int)MathF.Round(z * 5f), _world.Edits.Version);
        if (key == _lensKey) return;
        _lensKey = key;
        _lensBlocks.Clear(); _lensWalls.Clear(); _lensQueue.Clear();
        bool Above(int level) => level + 1 > z + 0.01f;   // nothing at or under the feet is ever left out
        // Only what is in front of the player, or part of the same flat face as something that is
        // (Miller, 2026-12-10). "In front" for a wall that runs across the screen: the player stands
        // on the far side of its line from the camera, anywhere along it. For a wall seen end on, and
        // for a post: it stands a clear row nearer the camera than they do, not merely beside them.
        float mine = _lens.Value.Depth;
        var me = Iso.ToScreen(x, y);
        bool Solid(int q, int r, int level) => Above(level) && _world.Edits.BlockAt(q, r, level).IsSolid();
        bool BlockInFront(int q, int r) => Iso.HalfRowOf(q, r) > mine + 1f;
        bool WallInFront(int q, int r, int dir)
        {
            var (ax, ay) = Hex.Center(q, r);
            var (bx, by) = Hex.LineEnd(q, r, dir);
            var a = Iso.ToScreen(ax, ay);
            var b = Iso.ToScreen(bx, by);
            if (MathF.Abs(b.X - a.X) < 0.5f) return Iso.Depth((ax + bx) / 2f, (ay + by) / 2f) > mine + 1f;
            return a.Y + (me.X - a.X) * (b.Y - a.Y) / (b.X - a.X) > me.Y + 1f;
        }
        // A block and those stacked straight on and under it.
        void Post(int q, int r, int level)
        {
            // Also one that a hidden wall runs into: it goes only if it is itself in front, not when it stands behind or beside the player.
            if (!Solid(q, r, level) || !BlockInFront(q, r)) return;
            for (int l = level; Solid(q, r, l) && _lensBlocks.Add((q, r, l)); l++) { }
            for (int l = level - 1; Solid(q, r, l) && _lensBlocks.Add((q, r, l)); l--) { }
        }
        void Wall(int q, int r, int dir, int level)
        {
            if (Above(level) && _lensBlocks.Count + _lensWalls.Count < 4000 && WallInFront(q, r, dir) && _world.Edits.HasWall(q, r, dir, level) && _lensWalls.Add((q, r, dir, level)))
                _lensQueue.Enqueue((q, r, dir, level));
        }

        // Those the circle itself covers.
        const int n = 5;
        for (int r = pr - n; r <= pr + n; r++)
            for (int q = pq - n; q <= pq + n; q++)
            {
                foreach (var (level, kind) in _world.Edits.BlocksIn(q, r))
                {
                    if (!kind.IsSolid() || !BlockInFront(q, r) || !LensAt(q, r, level) || _lensBlocks.Contains((q, r, level))) continue;
                    Post(q, r, level);
                    // A straight row of blocks, side by side, is a wall too: all of it, each with its stack.
                    for (int dir = 0; dir < 6; dir++)
                    {
                        var (dq, dr) = Hex.Neighbors[dir];
                        for (int k = 1; k < 200 && Solid(q + dq * k, r + dr * k, level) && BlockInFront(q + dq * k, r + dr * k); k++) Post(q + dq * k, r + dr * k, level);
                    }
                }
                foreach (var (dir, level) in _world.Edits.WallsFrom(q, r))
                {
                    var (ax, ay) = Hex.Center(q, r);
                    var (bx, by) = Hex.LineEnd(q, r, dir);
                    for (int i = 0; i < 4; i++)
                    {
                        float t = (i + 0.5f) / 4f, mx = ax + (bx - ax) * t, my = ay + (by - ay) * t;
                        if (Vector2.DistanceSquared(Iso.ToScreen(mx, my) - new Vector2(0, (level + 0.5f) * Art.LevelPx), _lens.Value.Centre) > LensRadius * LensRadius) continue;
                        Wall(q, r, dir, level);
                        break;
                    }
                }
            }
        // The rest of each wall's run: on along its line both ways, and the storeys over and under it.
        while (_lensQueue.Count > 0)
        {
            var (q, r, dir, level) = _lensQueue.Dequeue();
            var (dq, dr) = Hex.Lines[dir];
            if (dir >= Hex.East)
            {
                // An east or west half (0.3.1) runs on into the half from the hex beyond, and the half the other way from this centre.
                Wall(q + dq, r + dr, Hex.OppositeLine(dir), level);
                Wall(q, r, Hex.OppositeLine(dir), level);
            }
            else
            {
                Wall(q + dq, r + dr, dir, level);
                Wall(q - dq, r - dr, dir, level);
            }
            Wall(q, r, dir, level + 1);
            Wall(q, r, dir, level - 1);
            Post(q, r, level);
            if (dir < Hex.East) Post(q + dq, r + dr, level);
        }
        // Has what is left out really changed? Lights are repainted on it.
        long sum = _lensBlocks.Count * 31L + _lensWalls.Count;
        foreach (var b in _lensBlocks) sum += b.GetHashCode();
        foreach (var w in _lensWalls) sum += w.GetHashCode() * 3L;
        if (sum != _lensSum) { _lensSum = sum; LensStamp++; }
    }

    /// <summary>
    /// A number for what is left out of the picture (by the indoor lens, or as a deck over your head) within
    /// <paramref name="reach"/> hexes of a hex: it changes only when something near there is hidden or shown again.
    /// A light's picture is kept by it, so walking about indoors repaints only the lights by what changed, not
    /// every light in the base (0.2.4: frame rate at night).
    /// </summary>
    public int HiddenNear(int q, int r, int reach)
    {
        if (_lensBlocks.Count + _lensWalls.Count + _deck.Count == 0) return 0;
        long sum = 0;
        foreach (var b in _lensBlocks) if (Hex.Distance(b.Item1, b.Item2, q, r) <= reach) sum += b.GetHashCode() * 31L + 1;
        foreach (var w in _lensWalls) if (Hex.Distance(w.Item1, w.Item2, q, r) <= reach) sum += w.GetHashCode() * 3L + 7;
        foreach (var d in _deck) if (Hex.Distance(d.Item1, d.Item2, q, r) <= reach) sum += d.GetHashCode() * 5L + 11;
        return (int)(sum ^ (sum >> 32));
    }

    long _lensSum;
    /// <summary>Goes up whenever the set of beams and walls the indoor lens leaves out changes.</summary>
    public int LensStamp { get; private set; }

    (int, int, int, int) _deckKey = (int.MinValue, 0, 0, 0);
    readonly HashSet<(int, int, int)> _deck = new();
    readonly HashSet<(int, int, int)> _deckWas = new();
    readonly HashSet<(int, int, int)> _was = new();

    /// <summary>
    /// Is this platform left out this frame? Standing under a platform hides it and every
    /// platform joined to it on the same level, so the room under a deck can be seen.
    /// </summary>
    public bool DeckHidden((int Q, int R, int Level) cell) => _deck.Contains(cell);

    /// <summary>Goes up whenever the set of hidden platforms changes.</summary>
    public int DeckStamp { get; private set; }

    /// <summary>The nearest platform over the local player's head, and all that join it level with it.</summary>
    void FindDeck(int pq, int pr, int zi)
    {
        var key = (pq, pr, zi, _world.Edits.Version);
        if (key == _deckKey) return;
        _deckKey = key;
        _deckWas.Clear();
        _deckWas.UnionWith(_deck);
        _deck.Clear();
        int over = int.MaxValue;
        foreach (var b in _world.Edits.BlocksIn(pq, pr))
            if (b.Key > zi && b.Key < over && b.Value.IsPlatform()) over = b.Key;
        // Oak Floor laid overhead with nothing under it is a roof as well (Miller, 0.2.3).
        foreach (int lv in _world.Edits.BoardLevels(pq, pr))
            if (lv > zi && lv < over && RoofAt(pq, pr, lv)) over = lv;
        if (over != int.MaxValue)
        {
            _caveQueue.Clear();
            _deck.Add((pq, pr, over));
            _caveQueue.Enqueue((pq, pr, over));
            while (_caveQueue.Count > 0 && _deck.Count < 4000)
            {
                var (q, r, level) = _caveQueue.Dequeue();
                foreach (var (dq, dr) in Hex.Neighbors)
                {
                    if (RoofAt(q + dq, r + dr, level) && _deck.Add((q + dq, r + dr, level))) _caveQueue.Enqueue((q + dq, r + dr, level));
                    // The roof's boards that rest on a beam, log or post at its edge go with it (Miller, 0.2.3), or a
                    // corner of floor is left hanging there. The roof is not followed on from them.
                    else if (_world.Edits.BoardsAt(q + dq, r + dr, level) != 0 && _world.Edits.BlockAt(q + dq, r + dr, level - 1).IsSolid())
                        _deck.Add((q + dq, r + dr, level));
                }
            }
        }
        // Only a real change counts: walking about under the same deck changes nothing.
        if (!_deck.SetEquals(_deckWas)) DeckStamp++;
    }

    /// <summary>Is there a roof across the bottom of this cell: a platform, or Oak Floor boards with nothing under them?</summary>
    bool RoofAt(int q, int r, int level) =>
        _world.Edits.FloorAt(q, r, level) || _world.Edits.BoardsAt(q, r, level) != 0 && !_world.IsSolid(q, r, level - 1);

    /// <summary>How far below where the ground first stood your feet must be to count as down a hole, in levels.</summary>
    public const int HoleDepth = 2;

    /// <summary>Is this open cell dug out of the ground, at least <paramref name="depth"/> levels below where the seed put the surface?</summary>
    bool Sunk(int q, int r, int level, int depth)
    {
        var gen = _world.Gen(q, r);
        return gen.Ground && level <= gen.Height - depth && !_world.IsSolid(q, r, level);
    }

    /// <summary>Goes up each time the space shown underground is worked out afresh.</summary>
    public int Stamp { get; private set; }

    (int, int, int, int) _caveKey = (int.MinValue, 0, 0, 0);
    /// <summary>The ground that hides the roofed space the local player is in (see FindCave).</summary>
    readonly HashSet<(int, int, int)> _cave = new();
    readonly HashSet<(int, int, int)> _caveSeen = new();
    readonly Queue<(int, int, int)> _caveQueue = new();

    /// <summary>
    /// Is this cell open with ground somewhere over it, and ground somewhere under it? That's what counts as
    /// underground. The open sky under an island is roofed too, but it is not underground: without ground
    /// under it the space would spread out under the island and show every face of its Aetherroot bottom
    /// (Miller, 0.2.4).
    /// </summary>
    bool Roofed(int q, int r, int level)
    {
        if (_world.IsSolid(q, r, level)) return false;
        var col = _tiles.Span(q, r);
        if (level <= col.Lo) return false;
        bool over = false, under = false;
        for (int above = Math.Max(level + 1, col.Lo); above < col.Hi && !over; above++)
            if (_tiles.GroundAt(col, q, r, above)) over = true;
        for (int below = Math.Min(level - 1, col.Hi - 1); below >= col.Lo && over && !under; below--)
            if (_tiles.GroundAt(col, q, r, below)) under = true;
        return over && under;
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
            if (Hex.Distance(q, r, pq, pr) > CaveRadius || level < zi - 12 || level > zi + 12) return;
            if (_caveSeen.Count >= 20000 || !Roofed(q, r, level) || !_caveSeen.Add((q, r, level))) return;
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
        // The lowest open cell of the space in each column, from the player's feet up: ground over it is ceiling.
        _spaceFloor.Clear();
        foreach (var (q, r, level) in _caveSeen)
            if (level >= zi && (!_spaceFloor.TryGetValue((q, r), out int low) || level < low)) _spaceFloor[(q, r)] = level;
        // The wall at the back of the space carries on up past its roof, so there is rock to see and
        // dig into on the way up (Miller, 2026-12-10). Not where that would stand over another part of
        // the space farther back, and never through ceiling.
        _wallUp.Clear();
        foreach (var (sq, sr, level) in _caveSeen)
        {
            if (level < zi) continue;
            foreach (int side in BackSides)
            {
                int q = sq + Hex.Neighbors[side].Dq, r = sr + Hex.Neighbors[side].Dr;
                if (!_world.GroundAt(q, r, level) || _spaceFloor.ContainsKey((q, r))) continue;
                for (int up = level + 1; up <= level + WallRise && _world.GroundAt(q, r, up); up++)
                {
                    if (_caveSeen.Contains((sq, sr, up))) continue;   // still beside the space: drawn anyway
                    bool covers = false;
                    for (int j = 1; j <= 5 && !covers; j++)
                        for (int l = (int)MathF.Floor(up - 1.34f * j - 2f); l <= (int)MathF.Ceiling(up - 1.34f * j + 1f); l++)
                            if (_caveSeen.Contains((q, r - j, l))) { covers = true; break; }
                    if (covers) break;
                    _wallUp.Add((q, r, up));
                }
            }
        }
        _shown.UnionWith(_wallUp);
        _roofOnly.Clear();
        foreach (var (q, r, level) in _caveShell)
        {
            bool beside = false;
            foreach (var (dq, dr) in Hex.Neighbors)
                if (_caveSeen.Contains((q + dq, r + dr, level))) { beside = true; break; }
            if (!beside) _roofOnly.Add((q, r, level));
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
}
