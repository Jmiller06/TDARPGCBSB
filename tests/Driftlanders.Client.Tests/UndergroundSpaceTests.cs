using System;
using Driftlanders.Client;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Which open cells count as the underground space you are in (0.2.4).</summary>
public class UndergroundSpaceTests
{
    [Fact]
    public void TheSkyUnderTheIslandIsNotPartOfACaveThatBreaksThroughItsBottom()
    {
        var world = new IslandWorld(42);
        var tiles = new TerrainCache(world);   // made first, as in the game, and kept up by the edits
        var (sq, sr) = world.SpawnTile;
        for (int q = sq - 12; q <= sq + 12; q++) for (int r = sr - 12; r <= sr + 12; r++) tiles.Span(q, r);
        void Dig(int q, int r, int level) => world.Edits.Apply(new EditOp(EditKind.DigGround, q, r, Level: level));
        // As --demo-cave=bottom: a shaft to the Aetherroot, a tunnel along it, and a hole through its floor.
        int top = world.NaturalHeight(sq, sr), lo = int.MinValue;
        for (int i = 0; i <= 3; i++) lo = Math.Max(lo, world.GroundSpan(sq + i, sr).Lo);
        for (int level = top - 1; level > lo; level--) Dig(sq, sr, level);
        for (int i = 1; i <= 3; i++) { Dig(sq + i, sr, lo + 1); Dig(sq + i, sr, lo + 2); }
        int holeBottom = world.GroundSpan(sq + 3, sr).Lo;
        for (int level = lo + 1; level >= holeBottom; level--) Dig(sq + 3, sr, level);

        var view = new UndergroundView(world, tiles);
        var (x, y) = Hex.Center(sq + 1, sr);
        var s = PlayerState.SpawnAt(x, y);
        s.Z = lo + 1;
        view.Build(new[] { new PlayerVisual(new Vector2(x, y), s, Color.White, "") }, (x, y, s.Z));

        Assert.True(view.IsUnderground);
        Assert.True(view.InSpace((sq + 2, sr, lo + 1)));          // the tunnel
        Assert.True(view.Shows((sq + 2, sr, lo)));                 // and its floor
        Assert.False(view.InSpace((sq + 3, sr, holeBottom - 1)));  // the sky below the hole
        // Nothing far off under the island is part of it.
        int under = 0;
        for (int q = sq - 10; q <= sq + 10; q++)
            for (int r = sr - 10; r <= sr + 10; r++)
                for (int level = lo - 12; level < world.GroundSpan(q, r).Lo; level++)
                    if (view.InSpace((q, r, level))) under++;
        Assert.Equal(0, under);
    }
}
