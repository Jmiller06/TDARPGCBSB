using System;
using System.Collections.Generic;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// Grass creeping onto bare dirt (Miller, 0.3.1): once a minute, every dirt top beside a grass top may turn to grass,
/// with a 16% chance for each grass top beside it (each one rolls on its own).
/// </summary>
public static class GrassSpread
{
    /// <summary>
    /// Host, once a minute: looks at the ground near each player and turns dirt to grass. Everything is decided from
    /// the ground as it stood at the start of the minute, so grass spreads one tile a minute at most.
    /// </summary>
    public static void Minute(IslandWorld world, IEnumerable<PlayerState> players, int minute, List<EditOp> edits)
    {
        var seen = new HashSet<(int, int)>();
        var turning = new List<(int Q, int R, int Level)>();
        foreach (var p in players)
        {
            var (pq, pr) = Hex.FromPixel(p.X, p.Y);
            int n = SimConfig.GrassSpreadRadius;
            for (int dq = -n; dq <= n; dq++)
                for (int dr = Math.Max(-n, -dq - n); dr <= Math.Min(n, -dq + n); dr++)
                {
                    int q = pq + dq, r = pr + dr;
                    if (!seen.Add((q, r)) || Top(world, q, r) is not { } top || world.CellKind(q, r, top) != TileKind.Dirt) continue;
                    int grass = 0;
                    foreach (var (nq, nr) in Hex.Neighbors)
                        if (Top(world, q + nq, r + nr) is { } other && Math.Abs(other - top) <= 1 && world.CellKind(q + nq, r + nr, other).IsGrass()) grass++;
                    for (int k = 0; k < grass; k++)
                        if (Hash.Unit(world.Seed, q, r, salt: 9000 + minute * 7 + k) < SimConfig.GrassSpreadChance) { turning.Add((q, r, top)); break; }
                }
        }
        foreach (var (q, r, level) in turning)
        {
            var op = new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Grass, Level: level);
            world.Edits.Apply(op);
            edits.Add(op);
        }
    }

    /// <summary>
    /// The level of a column's top cell of ground if it lies open to the air: nothing solid placed on it.
    /// Grass grows and spreads only on tops like that.
    /// </summary>
    static int? Top(IslandWorld world, int q, int r)
    {
        int h = world.NaturalHeight(q, r);
        if (h == IslandWorld.NoGround || world.Edits.BlockAt(q, r, h).IsSolid()) return null;
        return h - 1;
    }
}
