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
    public bool Shows((int Q, int R, int Level) cell) => !IsUnderground || _shown.Contains(cell);

    /// <summary>
    /// Underground, a torch is drawn even outside the space the player is in, as long as it is itself
    /// down in the ground (below where the seed put the surface, or with ground over it): torches mark
    /// the way back. Torches up on the surface stay left out with the rest of the surface.
    /// </summary>
    public bool ShowsTorch(int q, int r, int level) => !IsUnderground || _shown.Contains((q, r, level))
        || _world.Gen(q, r) is { Ground: true } gen && level < gen.Height || Roofed(q, r, level);

    readonly SightMap _sight = new();
    (int, int, int, int) _sightKey = (int.MinValue, 0, 0, 0);
    /// <summary>The eye is this many levels above the feet: a player is just under two blocks tall (Miller, 0.4).</summary>
    public const float EyeHeight = 1.5f;
    /// <summary>How far sight is followed underground, in hexes and in levels up and down.</summary>
    public const int SightRadius = 26, SightLevels = 12;

    /// <summary>Underground: can the local player see this face of this cell of ground (a side as Hex.Neighbors, or SightMap.Top)?</summary>
    public bool SeesFace(int q, int r, int level, int side) => _sight.Sees(q, r, level, side);

    /// <summary>
    /// Underground: is any face of this cell of ground in the local player's sight, the faces turned away
    /// from the camera too? Such a cell may be drawn or cut away; either way it is one they know is there.
    /// </summary>
    public bool SeenCell((int Q, int R, int Level) cell) => _sight.Cells.Contains(cell);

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
        if (viewer is not { } v) { _deck.Clear(); _lensBlocks.Clear(); _lensWalls.Clear(); _faintBlocks.Clear(); _faintWalls.Clear(); Inside = null; _lensKey = (int.MinValue, 0, 0, 0); return; }
        var (pq, pr) = Hex.FromPixel(v.X, v.Y);
        int floor = _world.FloorBelowAtPixel(v.X, v.Y, v.Z + 0.01f);
        int zi = floor == IslandWorld.NoGround ? (int)MathF.Floor(v.Z) : floor;
        FindInterior(v.X, v.Y, v.Z, pq, pr, zi);

        // Underground means under a roof, or down a pit: walled in two levels high on at least five sides.
        int walls = 0;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (_world.GroundAt(pq + dq, pr + dr, zi) && _world.GroundAt(pq + dq, pr + dr, zi + 1)) walls++;
        bool really = Roofed(pq, pr, zi) || walls >= 5;
        IsUnderground = Force == Forced.Underground || Force != Forced.Surface && really;
        if (Force == Forced.Surface) { FindTouched(v.X, v.Y, v.Z); return; }   // the plain surface, nothing left out
        if (IsUnderground)
        {
            // What they can see from where their eyes are (0.4), worked out again when they move or the world changes.
            // Only that is drawn. Nothing else is cut or faded: the near walls and the roof have no side that both
            // they and the camera can see, so they are simply not there.
            // (While the view fades to or from the surface they may be standing out in the open, with the whole island in
            // sight: then only a little of it is worked out, as it is fading anyway.)
            var at = ((int)MathF.Round(v.X / 3f), (int)MathF.Round(v.Y / 3f), (int)MathF.Round(v.Z * 5f), _world.Edits.Version + (really ? 0 : 1 << 30));
            if (at != _sightKey)
            {
                _sightKey = at;
                long was = _sight.Sum;
                _sight.Build(_world, v.X, v.Y, v.Z + EyeHeight, really ? SightRadius : 8, SightLevels, HasGroundUnder);
                if (_sight.Sum != was)
                {
                    Stamp++;
                    _caveSeen.Clear(); _shown.Clear();
                    foreach (var (q, r, level) in _sight.Open)
                    {
                        _caveSeen.Add((q, r, level));
                        _shown.Add((q, r, level));
                        _shown.Add((q, r, level - 1));
                        _shown.Add((q, r, level + 1));
                        foreach (var (dq, dr) in Hex.Neighbors) _shown.Add((q + dq, r + dr, level));
                    }
                }
            }
            if (_cover.Count > 0) { _cover.Clear(); _coverKey = (int.MinValue, 0, 0, 0); }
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
        if (InHole) FindBlockers(pq, pr, zi);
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
                if (_world.GroundAt(q, r, level) && _ghost.Contains((q, r, level)))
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
    public bool Touched((int Q, int R, int Level) cell) => _touched.Contains(cell) || _faintBlocks.Contains(cell);

    /// <summary>Likewise for a hidden wall section (from (q, r) toward neighbour dir, at this level).</summary>
    public bool TouchedWall(int q, int r, int dir, int level)
    {
        if (_touchedWalls.Count + _faintWalls.Count == 0) return false;
        var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
        return _touchedWalls.Contains((hq, hr, hd, level)) || _faintWalls.Contains((hq, hr, hd, level));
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
        // Underground (0.4): the ground they are pressed up against on any side, and what their head is against.
        if (IsUnderground)
        {
            var (pq, pr) = Hex.FromPixel(x, y);
            int feet = (int)MathF.Floor(z + 0.01f);
            foreach (var (dq, dr) in Hex.Neighbors)
                for (int level = feet; level <= feet + 1; level++)
                    if (AtBody(level) && _world.GroundAt(pq + dq, pr + dr, level) && IslandWorld.DistToCenter(x, y, pq + dq, pr + dr) < 10f + SimConfig.BodyRadius + TouchSlack)
                        _touched.Add((pq + dq, pr + dr, level));
            int head = (int)MathF.Floor(z + SimConfig.BodyHeight + 0.2f);
            if (head > feet && _world.GroundAt(pq, pr, head)) _touched.Add((pq, pr, head));
        }
        // Ground left out in front of them down an open hole: a hex is about 10 pixels from its middle to a side.
        if (InHole)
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

    /// <summary>The cover circle underground is centred this far above the player's feet, on their middle.</summary>
    const float LensLift = 12f;

    readonly Structures _structures = new();
    int _structuresVersion = -1;
    /// <summary>The buildings of the world as they stand now: see <see cref="Structures"/>.</summary>
    public Structures Buildings
    {
        get
        {
            if (_structuresVersion != _world.Edits.Version) { _structures.Build(_world); _structuresVersion = _world.Edits.Version; }
            return _structures;
        }
    }

    /// <summary>The structure the local player is inside, and which of its storeys they are on.</summary>
    public Structures.Structure? Inside { get; private set; }
    public int InsideStorey { get; private set; }

    /// <summary>Is the local player inside a building?</summary>
    public bool Indoors => Inside != null;

    /// <summary>
    /// Is a torch in this cell left out with the building it is part of? Either its own cell is (a storey over
    /// your head, a building you are behind), or it hangs on a block that is.
    /// </summary>
    public bool LensHidesTorch(int q, int r, int level, BlockKind kind)
    {
        if (_lensBlocks.Count == 0) return false;
        if (_lensBlocks.Contains((q, r, level))) return true;
        int mount = kind.TorchMount();
        return mount >= 0 && _lensBlocks.Contains((q + Hex.Neighbors[mount].Dq, r + Hex.Neighbors[mount].Dr, level));
    }

    /// <summary>Is what stands in this cell (a beam, a post, stairs, furniture, a torch) left out of the picture?</summary>
    public bool LensHidesBlock(int q, int r, int level) => _lensBlocks.Contains((q, r, level));

    /// <summary>Is the wall section, or the door, from (q, r) toward neighbour dir at this level left out of the picture?</summary>
    public bool LensHidesWall(int q, int r, int dir, int level)
    {
        if (_lensWalls.Count == 0) return false;
        var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
        return _lensWalls.Contains((hq, hr, hd, level));
    }

    readonly HashSet<(int, int, int)> _lensBlocks = new();
    readonly HashSet<(int, int, int, int)> _lensWalls = new();
    /// <summary>Of what is left out, the foot of a building you are behind: shown faintly, so you can see where it stands.</summary>
    readonly HashSet<(int, int, int)> _faintBlocks = new();
    readonly HashSet<(int, int, int, int)> _faintWalls = new();
    /// <summary>The buildings left out down to their foundations last time: one stays so until you are a little clear of it.</summary>
    readonly HashSet<int> _behind = new();
    readonly HashSet<int> _behindWas = new();
    (int, int, int, int) _lensKey = (int.MinValue, 0, 0, 0);

    /// <summary>
    /// What is left out of the buildings round the local player, by rule (Miller, 0.4):
    ///
    /// 1. Inside a building (under one of its floors, standing on one, or in a tile its walls end in), on one
    ///    of its storeys: every storey over that one is left out whole, floor, walls, furniture and all. The
    ///    storeys under it are drawn as they are. Of their own storey the front is left out: each wall and door
    ///    whose far side from the camera they stand on, and each post, beam and pillar nearer the camera than
    ///    they are. What is behind or beside them stays, and so does the furniture round them.
    /// 2. Any other building that stands between them and the camera, covering them on screen, is left out
    ///    whole but for its foundation: its ground floor, and its lowest course of walls, doors and blocks
    ///    drawn faintly.
    ///
    /// Furniture, crafting stations and torches are part of the building and storey they are in, and go with it.
    /// </summary>
    void FindInterior(float x, float y, float z, int pq, int pr, int zi)
    {
        var all = Buildings.All;
        var key = ((int)MathF.Round(x / 2f), (int)MathF.Round(y / 2f), (int)MathF.Round(z * 5f), _world.Edits.Version);
        if (key == _lensKey) return;
        _lensKey = key;
        _deckWas.Clear(); _deckWas.UnionWith(_deck);
        _deck.Clear(); _lensBlocks.Clear(); _lensWalls.Clear(); _faintBlocks.Clear(); _faintWalls.Clear();
        _behindWas.Clear(); _behindWas.UnionWith(_behind); _behind.Clear();
        Inside = null;
        // The level their feet are at, not the floor far under them: on stairs up a wall they are where they stand.
        zi = Math.Max(zi, (int)MathF.Floor(z + 0.01f));
        if (all.Count > 0)
        {
            var edits = _world.Edits;
            // Which building they are in: the one whose floor is nearest over their head, or else the one whose
            // floor they stand on, or else the one with a wall, door or block in their own tile.
            int over = int.MaxValue;
            foreach (var b in edits.BlocksIn(pq, pr))
                if (b.Key > zi && b.Key < over && b.Value.IsPlatform()) over = b.Key;
            foreach (int lv in edits.BoardLevels(pq, pr))
                if (lv > zi && lv < over) over = lv;
            Inside = over != int.MaxValue ? _structures.At(pq, pr, over) : null;
            Inside ??= edits.FloorAt(pq, pr, zi) || edits.BoardsAt(pq, pr, zi) != 0 ? _structures.At(pq, pr, zi) : null;
            Inside ??= _structures.At(pq, pr, zi) ?? _structures.At(pq, pr, zi + 1);
            // Half way up the last level of a climb they are in the storey they are coming up into.
            InsideStorey = Inside?.StoreyOf(Math.Max(zi, (int)MathF.Floor(z + 0.5f))) ?? 0;

            float mine = Iso.Depth(x, y);
            var me = Iso.ToScreen(x, y);
            var feet = me - new Vector2(0, z * Art.LevelPx);
            bool Above(int level) => level + 1 > z + 0.01f;   // nothing at or under the feet is ever in the way
            // "In front" for a wall that runs across the screen: the player stands on the far side of its line from
            // the camera, anywhere along it. For a wall seen end on, and for a block: a clear row nearer the camera.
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
            void HideWall(int q, int r, int dir, int level, bool faint = false)
            {
                var home = WorldEdits.WallHome(q, r, dir);
                _lensWalls.Add((home.X, home.Y, home.Dir, level));
                if (faint) _faintWalls.Add((home.X, home.Y, home.Dir, level));
            }

            if (Inside is { } inside)
            {
                int hi = inside.Span(InsideStorey).Hi;
                foreach (var (q, r, dir, level) in inside.Walls)
                    if (level >= hi || Above(level) && WallInFront(q, r, dir)) HideWall(q, r, dir, level);
                foreach (var d in inside.Doors)
                    if (d.Level >= hi || d.Level + d.Tall > z + 0.01f && WallInFront(d.Q, d.R, d.Dir)) HideWall(d.Q, d.R, d.Dir, d.Level);
                foreach (var (q, r, level, kind) in inside.Blocks)
                    if (level >= hi || Above(level) && kind.IsSolid() && BlockInFront(q, r)) _lensBlocks.Add((q, r, level));
                foreach (var (q, r, level) in inside.Floors)
                    if (level >= hi) _deck.Add((q, r, level));
                // Fences and gates in it go like its walls (0.4.1).
                foreach (var (q, r, dir, level) in inside.Fences)
                    if (level >= hi || Above(level) && WallInFront(q, r, dir)) HideWall(q, r, dir, level);
                foreach (var d in inside.Gates)
                    if (d.Level >= hi || d.Level + d.Tall > z + 0.01f && WallInFront(d.Q, d.R, d.Dir)) HideWall(d.Q, d.R, d.Dir, d.Level);
            }

            // The rest: is any of it over the player on screen, from in front of them?
            foreach (var t in all)
            {
                if (t == Inside) continue;
                float pad = _behindWas.Contains(t.Id) ? 6f : 0f;
                float left = feet.X - 6 - pad, right = feet.X + 6 + pad, top = feet.Y - 22 - pad, bottom = feet.Y + pad;
                bool Over(float x0, float x1, float y0, float y1) => x0 < right && x1 > left && y0 < bottom && y1 > top;
                bool WallOver(int q, int r, int dir, int level, int tall)
                {
                    if (level + tall <= z + 0.01f || !WallInFront(q, r, dir)) return false;
                    var (ax, ay) = Hex.Center(q, r);
                    var (bx, by) = Hex.LineEnd(q, r, dir);
                    var a = Iso.ToScreen(ax, ay);
                    var b = Iso.ToScreen(bx, by);
                    return Over(MathF.Min(a.X, b.X) - 2, MathF.Max(a.X, b.X) + 2, MathF.Min(a.Y, b.Y) - (level + tall) * Art.LevelPx, MathF.Max(a.Y, b.Y) - level * Art.LevelPx);
                }
                bool covers = false;
                foreach (var (q, r, dir, level) in t.Walls)
                    if (WallOver(q, r, dir, level, 1)) { covers = true; break; }
                if (!covers)
                    foreach (var d in t.Doors)
                        if (WallOver(d.Q, d.R, d.Dir, d.Level, d.Tall)) { covers = true; break; }
                if (!covers)
                    foreach (var (q, r, level, kind) in t.Blocks)
                    {
                        if (!Above(level) || !kind.IsSolid() || !BlockInFront(q, r)) continue;
                        var c = Iso.HexCenter(q, r);
                        if (Over(c.X - Art.LogW / 2f, c.X + Art.LogW / 2f, c.Y - (level + 1) * Art.LevelPx - Art.LogH / 2f, c.Y - level * Art.LevelPx + Art.LogH / 2f)) { covers = true; break; }
                    }
                if (!covers)
                    foreach (var (q, r, level) in t.Floors)
                    {
                        if (level < z + 1f || Iso.HalfRowOf(q, r) < mine) continue;   // a floor higher than their waist, not behind them
                        var c = Iso.HexCenter(q, r);
                        if (Over(c.X - Iso.HexW / 2f, c.X + Iso.HexW / 2f, c.Y - level * Art.LevelPx - Iso.HexH / 2f, c.Y - level * Art.LevelPx + Iso.HexH / 2f)) { covers = true; break; }
                    }
                if (!covers) continue;
                _behind.Add(t.Id);
                // Its foundation: what stands on its ground floor or lower, and what stands on the ground itself.
                bool Foot(int q, int r, int level) => level <= t.GroundFloor || _world.GroundAt(q, r, level - 1);
                foreach (var (q, r, dir, level) in t.Walls)
                {
                    bool foot = false;
                    foreach (var (eq, er) in Structures.WallEnds(q, r, dir)) foot |= Foot(eq, er, level);
                    HideWall(q, r, dir, level, foot);
                }
                foreach (var d in t.Doors) HideWall(d.Q, d.R, d.Dir, d.Level, Foot(d.Q, d.R, d.Level));
                foreach (var (q, r, level, kind) in t.Blocks)
                {
                    _lensBlocks.Add((q, r, level));
                    if ((kind.IsSolid() || kind.IsStairs()) && Foot(q, r, level)) _faintBlocks.Add((q, r, level));
                }
                foreach (var (q, r, level) in t.Floors)
                    if (level > t.GroundFloor) _deck.Add((q, r, level));
                // Fences and gates in it are no foundation: they go whole, like its furniture (Miller, 0.4.1).
                foreach (var (q, r, dir, level) in t.Fences) HideWall(q, r, dir, level);
                foreach (var d in t.Gates) HideWall(d.Q, d.R, d.Dir, d.Level);
            }
        }
        // Has what is left out really changed? Lights are repainted on it.
        long sum = _lensBlocks.Count * 31L + _lensWalls.Count + _faintBlocks.Count * 7L;
        foreach (var b in _lensBlocks) sum += b.GetHashCode();
        foreach (var w in _lensWalls) sum += w.GetHashCode() * 3L;
        if (sum != _lensSum) { _lensSum = sum; LensStamp++; }
        if (!_deck.SetEquals(_deckWas)) DeckStamp++;
    }

    /// <summary>
    /// A number for what is left out of the picture within <paramref name="reach"/> hexes of a hex: it changes only
    /// when something near there is hidden or shown again. A light's picture is kept by it, so walking about indoors
    /// repaints only the lights by what changed, not every light in the base (0.2.4: frame rate at night).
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
    /// <summary>Goes up whenever the set of blocks and walls left out changes.</summary>
    public int LensStamp { get; private set; }

    readonly HashSet<(int, int, int)> _deck = new();
    readonly HashSet<(int, int, int)> _deckWas = new();
    readonly HashSet<(int, int, int)> _was = new();

    /// <summary>Is this platform, or are these floor boards, left out this frame: part of a storey over your head, or of a building you are behind?</summary>
    public bool DeckHidden((int Q, int R, int Level) cell) => _deck.Contains(cell);

    /// <summary>Goes up whenever the set of hidden floors changes.</summary>
    public int DeckStamp { get; private set; }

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

    /// <summary>Sight is not followed out into the open sky under the island or far up over it: only into cells with ground somewhere under them, up to two levels over the top of it.</summary>
    bool HasGroundUnder(int q, int r, int level)
    {
        var col = _tiles.Span(q, r);
        return col.Any && level > col.Lo && level <= col.Hi + 1;   // nor up into the sky over it: the surface seen from a cave mouth, and the air just over it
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
