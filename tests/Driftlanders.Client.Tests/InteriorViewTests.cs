using System;
using System.Collections.Generic;
using Driftlanders.Client;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Buildings, their storeys, and what is left out of them by where you stand (0.4).</summary>
public class InteriorViewTests
{
    readonly IslandWorld _world = new(42);
    readonly TerrainCache _tiles;
    readonly int _q, _r, _lv;

    /// <summary>The demo house: walls four levels high round a boarded floor, a platform floor at +2 and a roof at +4, a cot downstairs, a workbench upstairs.</summary>
    public InteriorViewTests()
    {
        _tiles = new TerrainCache(_world);
        (_q, _r) = _world.SpawnTile;
        _lv = _world.NaturalHeight(_q, _r);
        void Do(EditOp op) => _world.Edits.Apply(op);
        for (int q = _q - 6; q <= _q + 6; q++)
            for (int r = _r - 6; r <= _r + 6; r++)
            {
                if (Hex.Distance(q, r, _q, _r) > 5) continue;
                int h = _world.NaturalHeight(q, r);
                for (int level = h - 1; level >= _lv; level--) Do(new EditOp(EditKind.DigGround, q, r, Level: level));
                for (int level = h; level < _lv; level++) Do(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: level));
            }
        foreach (var (q, r, dir) in Ring())
            for (int up = 0; up < 4; up++) Do(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)dir, Level: _lv + up));
        for (int q = _q - 2; q <= _q + 2; q++)
            for (int r = _r - 2; r <= _r + 2; r++)
            {
                if (Hex.Distance(q, r, _q, _r) > 2) continue;
                Do(new EditOp(EditKind.PlaceFloor, q, r, Data: WorldEdits.WholeFloor, Level: _lv));
                Do(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPlatform, Level: _lv + 2));
                Do(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPlatform, Level: _lv + 4));
            }
        Do(new EditOp(EditKind.PlaceBlock, _q - 1, _r, Data: (byte)BlockKind.SimpleCot0, Level: _lv));
        Do(new EditOp(EditKind.PlaceBlock, _q - 1, _r, Data: (byte)BlockKind.Workbench0, Level: _lv + 2));
        // A lone post well away to the east: a structure of its own.
        Do(new EditOp(EditKind.PlaceBlock, _q + 5, _r - 1, Data: (byte)BlockKind.OakLog, Level: _lv));
    }

    /// <summary>The wall sections round the house, named from their home ends.</summary>
    IEnumerable<(int Q, int R, int Dir)> Ring()
    {
        int q = _q + Hex.Neighbors[4].Dq * 2, r = _r + Hex.Neighbors[4].Dr * 2;
        for (int side = 0; side < 6; side++)
            for (int step = 0; step < 2; step++)
            {
                var home = WorldEdits.WallHome(q, r, side);
                yield return (home.X, home.Y, home.Dir);
                q += Hex.Neighbors[side].Dq; r += Hex.Neighbors[side].Dr;
            }
    }

    UndergroundView From(int dq, int dr, float up)
    {
        var view = new UndergroundView(_world, _tiles);
        var (x, y) = Hex.Center(_q + dq, _r + dr);
        var s = PlayerState.SpawnAt(x, y);
        s.Z = _lv + up;
        view.Build(new[] { new PlayerVisual(new Vector2(x, y), s, Color.White, "") }, (x, y, s.Z));
        return view;
    }

    [Fact]
    public void TheHouseIsOneStructureOfThreeStoreysAndThePostIsAnother()
    {
        var all = new UndergroundView(_world, _tiles).Buildings;
        var house = all.At(_q, _r, _lv);
        Assert.NotNull(house);
        Assert.Same(house, all.At(_q - 1, _r, _lv + 2));        // the workbench upstairs
        Assert.Same(house, all.At(_q + 2, _r, _lv + 3));        // a wall of the upper storey
        Assert.NotSame(house, all.At(_q + 5, _r - 1, _lv));
        Assert.Equal(new[] { _lv, _lv + 2, _lv + 4 }, house!.Storeys);
        Assert.Equal(_lv, house.GroundFloor);
        Assert.Equal(0, house.StoreyOf(_lv + 1));
        Assert.Equal(1, house.StoreyOf(_lv + 2));
        Assert.Equal(48, house.Walls.Count);
    }

    [Fact]
    public void ALandingStartsNoStorey()
    {
        _world.Edits.Apply(new EditOp(EditKind.PlaceBlock, _q, _r, Data: (byte)BlockKind.OakLog, Level: _lv + 5));
        _world.Edits.Apply(new EditOp(EditKind.PlaceBlock, _q, _r, Data: (byte)BlockKind.OakPlatform, Level: _lv + 6));
        var house = new UndergroundView(_world, _tiles).Buildings.At(_q, _r, _lv)!;
        Assert.Same(house, new UndergroundView(_world, _tiles).Buildings.At(_q, _r, _lv + 6) is { } top ? house.Id == top.Id ? house : top : null);
        Assert.Equal(new[] { _lv, _lv + 2, _lv + 4 }, house.Storeys);
    }

    [Fact]
    public void OnStairsTheStoreyIsWhereYouStandNotTheFloorFarBelow()
    {
        // High on a flight with the ground floor under them: still the ground storey until half a level from the next.
        var low = From(0, 0, 1.2f);
        Assert.Equal(0, low.InsideStorey);
        Assert.True(low.DeckHidden((_q, _r, _lv + 2)));
        var high = From(0, 0, 1.7f);
        Assert.Equal(1, high.InsideStorey);
        Assert.False(high.DeckHidden((_q, _r, _lv + 2)));
        Assert.False(high.LensHidesBlock(_q - 1, _r, _lv + 2));
        Assert.True(high.DeckHidden((_q, _r, _lv + 4)));
    }

    [Fact]
    public void InFrontOfTheHouseNothingIsLeftOut()
    {
        var view = From(0, 4, 0);
        Assert.False(view.Indoors);
        foreach (var (q, r, dir) in Ring()) Assert.False(view.LensHidesWall(q, r, dir, _lv));
        Assert.False(view.DeckHidden((_q, _r, _lv + 4)));
        Assert.False(view.LensHidesBlock(_q - 1, _r, _lv));
    }

    [Fact]
    public void FencesInsideAHiddenHouseGoWithItButAFenceOutInTheFieldStays()
    {
        // Miller (0.4.1): a fence inside a structure is hidden with the rest of it. Fences still join nothing up.
        _world.Edits.Apply(new EditOp(EditKind.PlaceWall, _q, _r, Data: (byte)(0 | (int)WallKind.OakFence << 2), Level: _lv));
        _world.Edits.Apply(new EditOp(EditKind.PlaceWall, _q + 6, _r + 1, Data: (byte)(1 | (int)WallKind.OakFence << 2), Level: _world.NaturalHeight(_q + 6, _r + 1)));
        var behind = From(0, -3, 0);
        Assert.True(behind.LensHidesWall(_q, _r, 0, _lv));
        Assert.False(behind.TouchedWall(_q, _r, 0, _lv));            // not drawn faintly: no foundation
        Assert.False(behind.LensHidesWall(_q + 6, _r + 1, 1, _world.NaturalHeight(_q + 6, _r + 1)));
        Assert.False(From(0, 4, 0).LensHidesWall(_q, _r, 0, _lv));   // in front of the house it is all there
    }

    [Fact]
    public void BehindTheHouseAllOfItIsLeftOut()
    {
        // Miller, 0.5: "have the whole structure vanish in this case rather than cutting away elements of it".
        var view = From(0, -3, 0);
        Assert.False(view.Indoors);
        foreach (var (q, r, dir) in Ring())
            for (int up = 0; up < 4; up++)
            {
                Assert.True(view.LensHidesWall(q, r, dir, _lv + up));
                Assert.False(view.TouchedWall(q, r, dir, _lv + up));   // no faint lowest course any more
            }
        Assert.True(view.DeckHidden((_q, _r, _lv)));            // the ground floor goes too
        Assert.True(view.DeckHidden((_q, _r, _lv + 2)));
        Assert.True(view.DeckHidden((_q, _r, _lv + 4)));
        Assert.True(view.LensHidesBlock(_q - 1, _r, _lv));      // the cot goes with its building
        Assert.False(view.Touched((_q - 1, _r, _lv)));
        Assert.False(view.LensHidesBlock(_q + 5, _r - 1, _lv)); // the post is another structure, and not in the way
    }

    /// <summary>A building right up to the height limit hangs over you on screen from a long way south: its Core Blocks go with the rest.</summary>
    [Fact]
    public void ATallBuildingInFrontGoesWholeCoreBlocksAndAll()
    {
        void Do(EditOp op) => _world.Edits.Apply(op);
        foreach (var (q, r, dir) in Ring())
            for (int level = _lv + 4; level < IslandWorld.MaxLevel; level++) Do(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)dir, Level: level));
        for (int level = _lv; level < IslandWorld.MaxLevel; level++) Do(new EditOp(EditKind.PlaceBlock, _q, _r + 2, Data: (byte)BlockKind.MapleBeam, Level: level));
        var view = From(0, -6, 0);
        for (int level = _lv; level < IslandWorld.MaxLevel; level++)
        {
            Assert.True(view.LensHidesBlock(_q, _r + 2, level));
            Assert.False(view.Touched((_q, _r + 2, level)));
        }
        Assert.True(view.DeckHidden((_q, _r, _lv)));
    }

    [Fact]
    public void DownstairsTheStoreysAboveAndTheFrontWallsAreLeftOut()
    {
        var view = From(0, 0, 0);
        Assert.True(view.Indoors);
        Assert.Equal(0, view.InsideStorey);
        Assert.True(view.DeckHidden((_q, _r, _lv + 2)));
        Assert.True(view.DeckHidden((_q + 1, _r, _lv + 4)));
        Assert.False(view.DeckHidden((_q, _r, _lv)));
        Assert.True(view.LensHidesBlock(_q - 1, _r, _lv + 2));   // the workbench upstairs
        Assert.False(view.LensHidesBlock(_q - 1, _r, _lv));      // the cot beside you
        int front = 0, back = 0;
        foreach (var (q, r, dir) in Ring())
        {
            Assert.True(view.LensHidesWall(q, r, dir, _lv + 2));   // upstairs: all of it
            Assert.True(view.LensHidesWall(q, r, dir, _lv + 3));
            Assert.Equal(view.LensHidesWall(q, r, dir, _lv), view.LensHidesWall(q, r, dir, _lv + 1));
            if (view.LensHidesWall(q, r, dir, _lv)) front++; else back++;
        }
        Assert.True(front >= 4 && back >= 4, $"{front} in front, {back} behind");
    }

    [Fact]
    public void UpstairsTheRoofGoesAndTheStoreyBelowIsDrawnWhole()
    {
        var view = From(0, 0, 2);
        Assert.True(view.Indoors);
        Assert.Equal(1, view.InsideStorey);
        Assert.True(view.DeckHidden((_q, _r, _lv + 4)));
        Assert.False(view.DeckHidden((_q, _r, _lv + 2)));
        Assert.False(view.LensHidesBlock(_q - 1, _r, _lv + 2));
        foreach (var (q, r, dir) in Ring())
        {
            Assert.False(view.LensHidesWall(q, r, dir, _lv));
            Assert.False(view.LensHidesWall(q, r, dir, _lv + 1));
        }
    }

    [Fact]
    public void OnTheRoofNothingIsLeftOut()
    {
        var view = From(0, 0, 4);
        Assert.Equal(2, view.InsideStorey);
        Assert.False(view.DeckHidden((_q, _r, _lv + 4)));
        foreach (var (q, r, dir) in Ring())
            for (int up = 0; up < 4; up++) Assert.False(view.LensHidesWall(q, r, dir, _lv + up));
    }
}
