using System;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>What an eye underground can see of the ground round it, face by face (0.4).</summary>
public class SightMapTests
{
    const int F = -6;

    /// <summary>A room three hexes across and two high round the spawn tile, deep in the ground, and a closed pocket beside it.</summary>
    static (IslandWorld World, int Q, int R) Room()
    {
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        void Dig(int q, int r, int level) => world.Edits.Apply(new EditOp(EditKind.DigGround, q, r, Level: level));
        for (int q = sq - 3; q <= sq + 3; q++)
            for (int r = sr - 3; r <= sr + 3; r++)
                if (Hex.Distance(q, r, sq, sr) <= 2) { Dig(q, r, F); Dig(q, r, F + 1); }
        Dig(sq + 5, sr, F); Dig(sq + 5, sr, F + 1);   // walled off from the room
        return (world, sq, sr);
    }

    static SightMap From(IslandWorld world, int q, int r, float feet)
    {
        var (x, y) = Hex.Center(q, r);
        var sight = new SightMap();
        sight.Build(world, x, y, feet + 1.5f, 26, 12);
        return sight;
    }

    [Fact]
    public void TheFloorAndTheWallsBehindYouAreSeenAndTheSidesFacingTheCameraOfTheWallsInFrontAreNot()
    {
        var (world, q, r) = Room();
        var sight = From(world, q, r, F);
        // The floor, under your feet and across the room.
        Assert.True(sight.Sees(q, r, F - 1, SightMap.Top));
        Assert.True(sight.Sees(q + 2, r - 1, F - 1, SightMap.Top));
        Assert.True(sight.Sees(q, r + 2, F - 1, SightMap.Top));
        // The wall to the north shows you its south side, both levels of it.
        Assert.True(sight.Sees(q, r - 3, F, Hex.South));
        Assert.True(sight.Sees(q, r - 3, F + 1, Hex.South));
        // The wall to the south is in sight (its north side is), but no side of it that the camera could draw.
        Assert.True(sight.Cells.Contains((q, r + 3, F)));
        Assert.True(sight.Sees(q, r + 3, F, 2));
        Assert.False(sight.Sees(q, r + 3, F, Hex.South));
        Assert.False(sight.Sees(q, r + 3, F, Hex.SouthWest));
        Assert.False(sight.Sees(q, r + 3, F, Hex.SouthEast));
        Assert.False(sight.Sees(q, r + 3, F + 1, SightMap.Top));
        // The roof is seen from below only.
        Assert.True(sight.Sees(q, r, F + 2, SightMap.Bottom));
        Assert.False(sight.Sees(q, r, F + 2, SightMap.Top));
    }

    [Fact]
    public void NothingBehindSolidRockIsSeen()
    {
        var (world, q, r) = Room();
        var sight = From(world, q, r, F);
        Assert.DoesNotContain((q + 5, r, F), sight.Open);
        Assert.False(sight.Sees(q + 5, r, F - 1, SightMap.Top));
        Assert.DoesNotContain((q + 6, r, F), sight.Cells);
    }

    [Fact]
    public void AStepInFrontShowsItsTopAndATallBlockInFrontShowsNothingTheCameraCouldDraw()
    {
        var (world, q, r) = Room();
        void Fill(int fq, int fr, int level) => world.Edits.Apply(new EditOp(EditKind.FillGround, fq, fr, Data: (byte)TileKind.Stone, Level: level));
        Fill(q, r + 1, F);                          // a step, one level up, right in front
        Fill(q - 1, r + 2, F); Fill(q - 1, r + 2, F + 1);   // two levels: taller than the eye
        var sight = From(world, q, r, F);
        Assert.True(sight.Sees(q, r + 1, F, SightMap.Top));
        Assert.False(sight.Sees(q, r + 1, F, Hex.South));
        Assert.Contains((q - 1, r + 2, F + 1), sight.Cells);
        Assert.False(sight.Sees(q - 1, r + 2, F + 1, SightMap.Top));
        Assert.False(sight.Sees(q - 1, r + 2, F + 1, Hex.South));
    }

    [Fact]
    public void APillarHidesWhatIsBehindIt()
    {
        var (world, q, r) = Room();
        void Fill(int fq, int fr, int level) => world.Edits.Apply(new EditOp(EditKind.FillGround, fq, fr, Data: (byte)TileKind.Stone, Level: level));
        Fill(q, r - 1, F); Fill(q, r - 1, F + 1);
        var sight = From(world, q, r, F);
        Assert.True(sight.Sees(q, r - 1, F, Hex.South));          // the pillar itself
        Assert.False(sight.Sees(q, r - 2, F - 1, SightMap.Top));  // the floor straight behind it
        Assert.False(sight.Sees(q, r - 3, F, Hex.South));         // and the wall behind that
        Assert.True(sight.Sees(q + 2, r - 2, F - 1, SightMap.Top));   // but not what is off to the side
    }

    [Fact]
    public void WorkingItOutIsQuick()
    {
        var (world, q, r) = Room();
        From(world, q, r, F);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) From(world, q, r, F);
        Console.WriteLine($"room: {clock.ElapsedMilliseconds / 20.0} ms");
        Assert.True(clock.ElapsedMilliseconds / 20.0 < 20, $"{clock.ElapsedMilliseconds / 20.0} ms a time");
        // Out in the open, where the whole surface is in sight: capped, and still quick enough.
        var (x, y) = Hex.Center(q, r);
        var open = new SightMap();
        open.Build(world, x, y, world.NaturalHeight(q, r) + 1.5f, 26, 12, (cq, cr, level) => level <= world.NaturalHeight(cq, cr) + 1);
        clock.Restart();
        open.Build(world, x, y, world.NaturalHeight(q, r) + 1.5f, 26, 12, (cq, cr, level) => level <= world.NaturalHeight(cq, cr) + 1);
        Console.WriteLine($"open: {clock.ElapsedMilliseconds} ms, {open.Open.Count} cells, {open.FaceCount} faces");
        Assert.True(clock.ElapsedMilliseconds < 400);
    }
}
