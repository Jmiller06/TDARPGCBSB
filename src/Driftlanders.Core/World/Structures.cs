using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// The buildings of a world, worked out from what has been built (Miller, 0.4: "some form of structure
/// detection", and "storey/floor detection, where we can break a structure into separate storeys").
///
/// A structure is every built piece that joins up: walls, doors, logs, beams, posts and pillars, platforms,
/// floor boards, stairs, furniture and crafting stations, torches. Two pieces join when they are in the same
/// tile at the same level, in neighbouring tiles at the same level, or one right over the other. Fences and
/// gates are not building: a pen is not a house. Nor is the ground, or anything that grows or lies loose on it.
///
/// A structure's storeys are cut by its floors (platforms and floor boards): a new storey starts at each level
/// that has floor in it and is at least two levels over the start of the storey below, so there is room to stand
/// under it. A floor is the bottom of its own storey, and so the roof of the one under it. A small floor (a landing
/// on the stairs) starts no storey. Wall stairs are no floor: they go with the wall they are on.
/// </summary>
public sealed class Structures
{
    public sealed class Structure
    {
        public int Id;
        /// <summary>Its lowest level.</summary>
        public int Base = int.MaxValue;
        /// <summary>The level its ground floor stands at: its lowest floor if that is at its base or one over it (laid on a footing), or else its base.</summary>
        public int GroundFloor;
        /// <summary>Where each storey starts, lowest first.</summary>
        public int[] Storeys = Array.Empty<int>();
        /// <summary>Wall sections, named from their home end.</summary>
        public readonly List<(int Q, int R, int Dir, int Level)> Walls = new();
        public readonly List<Door> Doors = new();
        /// <summary>
        /// Fence sections and gates with an end in one of its cells (Miller, 0.4.1): they don't join buildings
        /// up or make one, but a fence inside a building is hidden with it.
        /// </summary>
        public readonly List<(int Q, int R, int Dir, int Level)> Fences = new();
        public readonly List<Door> Gates = new();
        /// <summary>Everything that stands in a cell: core blocks, stairs, furniture, torches.</summary>
        public readonly List<(int Q, int R, int Level, BlockKind Kind)> Blocks = new();
        /// <summary>Platforms and floor boards, by the cell whose bottom they lie across.</summary>
        public readonly List<(int Q, int R, int Level)> Floors = new();

        /// <summary>Which storey a level is in.</summary>
        public int StoreyOf(int level)
        {
            int s = 0;
            while (s + 1 < Storeys.Length && Storeys[s + 1] <= level) s++;
            return s;
        }

        /// <summary>The levels of a storey: from Lo up to, not including, Hi.</summary>
        public (int Lo, int Hi) Span(int storey) =>
            (storey <= 0 ? int.MinValue : Storeys[storey], storey + 1 < Storeys.Length ? Storeys[storey + 1] : int.MaxValue);
    }

    readonly Dictionary<(int, int, int), int> _cells = new();
    readonly List<Structure> _all = new();
    readonly Queue<(int, int, int)> _queue = new();

    public IReadOnlyList<Structure> All => _all;

    /// <summary>The structure that has a piece in this cell, if any.</summary>
    public Structure? At(int q, int r, int level) => _cells.TryGetValue((q, r, level), out int id) ? _all[id] : null;

    /// <summary>Is this block part of a building, or something that grows or lies about?</summary>
    public static bool Builds(BlockKind kind) =>
        kind.IsSolid() || kind.IsPlatform() || kind.IsStairs() || kind.IsFurniture() || kind.IsTorch();

    /// <summary>Is this wall part of a building? Fences are not.</summary>
    public static bool Builds(WallKind kind) => kind != WallKind.OakFence;

    /// <summary>The cells a wall section (named from its home end) has an end in. An east or west half ends on the edge between two hexes: both.</summary>
    public static IEnumerable<(int Q, int R)> WallEnds(int q, int r, int dir)
    {
        yield return (q, r);
        if (dir >= Hex.East)
        {
            var (north, south) = Hex.Between(q, r, dir);
            yield return north;
            yield return south;
        }
        else yield return (q + Hex.Lines[dir].Dq, r + Hex.Lines[dir].Dr);
    }

    public void Build(IslandWorld world)
    {
        _cells.Clear();
        _all.Clear();
        var edits = world.Edits;
        const int None = -1;
        void Mark(int q, int r, int level) => _cells[(q, r, level)] = None;

        foreach (var (q, r) in edits.BlockColumns)
            foreach (var (level, kind) in edits.BlocksIn(q, r))
                if (Builds(kind)) Mark(q, r, level);
        foreach (var (q, r, level) in edits.Boards.Keys) Mark(q, r, level);
        foreach (var (q, r) in edits.WallHexes)
            foreach (var (dir, level) in edits.WallsFrom(q, r))
                if (Builds(edits.WallKindAt(q, r, dir, level)))
                    foreach (var (eq, er) in WallEnds(q, r, dir)) Mark(eq, er, level);
        foreach (var d in edits.Doors)
            if (!d.IsGate)
                for (int level = d.Level; level < d.Level + d.Tall; level++)
                    foreach (var (eq, er) in WallEnds(d.Q, d.R, d.Dir)) Mark(eq, er, level);

        // Joined cells get one number.
        var keys = new List<(int, int, int)>(_cells.Keys);
        foreach (var start in keys)
        {
            if (_cells[start] != None) continue;
            var s = new Structure { Id = _all.Count };
            _all.Add(s);
            _cells[start] = s.Id;
            _queue.Enqueue(start);
            while (_queue.Count > 0)
            {
                var (q, r, level) = _queue.Dequeue();
                s.Base = Math.Min(s.Base, level);
                void Visit(int nq, int nr, int nl)
                {
                    if (_cells.TryGetValue((nq, nr, nl), out int id) && id == None) { _cells[(nq, nr, nl)] = s.Id; _queue.Enqueue((nq, nr, nl)); }
                }
                foreach (var (dq, dr) in Hex.Neighbors) Visit(q + dq, r + dr, level);
                Visit(q, r, level + 1);
                Visit(q, r, level - 1);
            }
        }

        // Each piece goes to its structure.
        foreach (var (q, r) in edits.BlockColumns)
            foreach (var (level, kind) in edits.BlocksIn(q, r))
            {
                if (!Builds(kind)) continue;
                var s = _all[_cells[(q, r, level)]];
                if (kind.IsPlatform()) s.Floors.Add((q, r, level));
                else s.Blocks.Add((q, r, level, kind));
            }
        foreach (var (q, r, level) in edits.Boards.Keys)
        {
            var s = _all[_cells[(q, r, level)]];
            if (!edits.FloorAt(q, r, level)) s.Floors.Add((q, r, level));   // (a platform there is listed already)
        }
        foreach (var (q, r) in edits.WallHexes)
            foreach (var (dir, level) in edits.WallsFrom(q, r))
                if (Builds(edits.WallKindAt(q, r, dir, level))) _all[_cells[(q, r, level)]].Walls.Add((q, r, dir, level));
        foreach (var d in edits.Doors)
            if (!d.IsGate) _all[_cells[(d.Q, d.R, d.Level)]].Doors.Add(d);

        // Fences and gates go with a building they have an end in (0.4.1), so they are hidden with it.
        Structure? Touched(int q, int r, int dir, int level)
        {
            foreach (var (eq, er) in WallEnds(q, r, dir))
                if (At(eq, er, level) is { } s) return s;
            return null;
        }
        foreach (var (q, r) in edits.WallHexes)
            foreach (var (dir, level) in edits.WallsFrom(q, r))
                if (!Builds(edits.WallKindAt(q, r, dir, level)) && Touched(q, r, dir, level) is { } s) s.Fences.Add((q, r, dir, level));
        foreach (var d in edits.Doors)
            if (d.IsGate && Touched(d.Q, d.R, d.Dir, d.Level) is { } s) s.Gates.Add(d);

        // Storeys, cut by the floors.
        // A floor much smaller than the building's biggest (under a quarter of its tiles) is a landing or a shelf,
        // not a storey of its own: it belongs to the storey it is in.
        var levels = new SortedDictionary<int, int>();
        var starts = new List<int>();
        foreach (var s in _all)
        {
            levels.Clear();
            int most = 0;
            foreach (var f in s.Floors) { levels[f.Level] = levels.GetValueOrDefault(f.Level) + 1; most = Math.Max(most, levels[f.Level]); }
            starts.Clear();
            starts.Add(s.Base);
            int lowest = int.MaxValue;
            foreach (var (level, count) in levels)
            {
                lowest = Math.Min(lowest, level);
                if (level >= starts[^1] + 2 && count * 4 >= most) starts.Add(level);
            }
            s.Storeys = starts.ToArray();
            s.GroundFloor = lowest <= s.Base + 1 ? lowest : s.Base;
        }
    }
}
