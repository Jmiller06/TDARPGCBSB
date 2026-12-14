using System;
using Driftlanders.Core.World;
using Driftlanders.Client;
using Microsoft.Xna.Framework;
using Xunit;

namespace Driftlanders.Client.Tests;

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

    [Theory]
    [InlineData(0, 0)]
    [InlineData(3, -2)]
    [InlineData(-5, 7)]
    public void HexCentersMatchTheCoreGrid(int q, int r)
    {
        var (wx, wy) = Hex.Center(q, r);
        var s = Iso.ToScreen(wx, wy);
        var c = Iso.HexCenter(q, r);
        Assert.Equal(c.X, s.X, 3);
        Assert.Equal(c.Y, s.Y, 3);
    }

    [Fact]
    public void NeighbourColumnsAreThreeQuartersOfAHexAcrossAndHalfAHexDown()
    {
        Assert.Equal(new Vector2(0, Iso.HexH), Iso.HexCenter(0, 1));
        Assert.Equal(new Vector2(Iso.ColW, Iso.HexH / 2), Iso.HexCenter(1, 0));
        Assert.Equal(new Vector2(-Iso.ColW, Iso.HexH / 2), Iso.HexCenter(-1, 1));
        Assert.Equal(1, Iso.HalfRowOf(1, 0));
        Assert.Equal(2, Iso.HalfRowOf(0, 1));
    }

    [Fact]
    public void InputKeepsDirectionAndLength()
    {
        Assert.Equal(new Vector2(0, -1), Iso.ScreenDirToWorld(new Vector2(0, -1)));
        Assert.Equal(0.5f, Iso.ScreenDirToWorld(new Vector2(0.5f, 0)).Length(), 3);
        Assert.Equal(1f, Iso.ScreenDirToWorld(new Vector2(3, 4)).Length(), 3);
        Assert.Equal(Vector2.Zero, Iso.ScreenDirToWorld(Vector2.Zero));
    }

    [Fact]
    public void FurtherBackDrawsFirst()
    {
        Assert.True(Iso.Depth(0, 0) < Iso.Depth(0, 10));
    }

    [Theory]
    [InlineData(1, -1, 1)]   // right + up: north-east neighbour
    [InlineData(1, 1, 0)]    // right + down: south-east
    [InlineData(-1, 1, 4)]   // left + down: south-west
    [InlineData(-1, -1, 3)]  // left + up: north-west
    public void TwoKeysWalkAlongAHexAxis(int x, int y, int side)
    {
        var d = Iso.HexDiagonal(x, y);
        var (nx, ny) = Hex.Center(Hex.Neighbors[side].Dq, Hex.Neighbors[side].Dr);
        Assert.Equal(1f, d.Length(), 4);
        Assert.Equal(0f, d.X * ny - d.Y * nx, 3);   // same line
        Assert.True(d.X * nx + d.Y * ny > 0);       // same way
        Assert.Equal(0.5f, MathF.Abs(d.Y), 4);           // 30 degrees off level, not 45
    }
}
