using System.Collections.Generic;
using Driftlanders.Client;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Dragging along an east-west row of half sections (0.3.1): every half between the ends, as runs out from hex centres.</summary>
public class HalfRunTests
{
    static HashSet<(int, int, int)> Halves((int Q, int R, int Level, int Dir, int Length)? a, (int Q, int R, int Level, int Dir, int Length)? b)
    {
        var set = new HashSet<(int, int, int)>();
        foreach (var run in new[] { a, b })
            if (run is { } x)
                for (int i = 0; i < x.Length; i++) Assert.True(set.Add(Hex.RunSection(x.Q, x.R, x.Dir, i)));
        return set;
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(0, 3)] [InlineData(-1, 2)] [InlineData(-3, -1)] [InlineData(1, 4)] [InlineData(-2, 0)] [InlineData(-1, -1)]
    public void EveryHalfBetweenTheEndsAndNoOther(int lo, int hi)
    {
        var (a, b) = DriftGame.HalfRuns(10, 3, 0, lo, hi);
        var want = new HashSet<(int, int, int)>();
        for (int k = lo; k <= hi; k++)
        {
            int hop = (int)System.Math.Floor((k + 1) / 2.0);
            want.Add((10 + 2 * hop, 3 - hop, k % 2 == 0 ? Hex.East : Hex.West));
        }
        Assert.Equal(want, Halves(a, b));
    }
}
