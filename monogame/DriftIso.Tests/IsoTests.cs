using System;
using Drift.Iso;
using Microsoft.Xna.Framework;
using Xunit;

namespace Drift.Iso.Tests;

public class IsoTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(123.5f, -40f)]
    [InlineData(-900f, 2500f)]
    public void ProjectionRoundTrips(float wx, float wy)
    {
        var s = Iso.ToScreen(wx, wy);
        var back = Iso.ToWorld(s.X, s.Y);
        Assert.Equal(wx, back.X, 3);
        Assert.Equal(wy, back.Y, 3);
    }

    [Fact]
    public void TileAxesGoDownRightAndDownLeft()
    {
        Assert.Equal(new Vector2(16, 8), Iso.TileTop(1, 0));
        Assert.Equal(new Vector2(-16, 8), Iso.TileTop(0, 1));
    }

    [Theory]
    [InlineData(0f, -1f)]  // up
    [InlineData(0f, 1f)]   // down
    [InlineData(1f, 0f)]   // right
    [InlineData(-1f, 0f)]  // left
    public void StraightInputWalksStraightOnScreen(float sx, float sy)
    {
        var w = Iso.ScreenDirToWorld(new Vector2(sx, sy));
        Assert.Equal(1f, w.Length(), 3);
        var onScreen = Iso.ToScreen(w.X, w.Y);
        onScreen.Normalize();
        Assert.Equal(sx, onScreen.X, 3);
        Assert.Equal(sy, onScreen.Y, 3);
    }

    [Fact]
    public void HalfStickWalksAtHalfSpeed()
    {
        var w = Iso.ScreenDirToWorld(new Vector2(0.5f, 0));
        Assert.Equal(0.5f, w.Length(), 3);
        Assert.Equal(Vector2.Zero, Iso.ScreenDirToWorld(Vector2.Zero));
    }

    [Fact]
    public void FurtherBackDrawsFirst()
    {
        Assert.True(Iso.Depth(0, 0) < Iso.Depth(16, 0));
        Assert.True(Iso.Depth(16, 0) < Iso.Depth(16, 16));
    }
}
