using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Grass spreads onto bare dirt beside it, a chance a minute for each grass top next to it (Miller, 0.3.1).</summary>
public class GrassSpreadTests
{
    static (IslandWorld World, PlayerState S, int Q, int R, int Top) Start()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        int top = world.NaturalHeight(q, r) - 1;
        return (world, PlayerState.SpawnAt(cx, cy), q, r, top);
    }

    [Fact]
    public void DirtBesideGrassTurnsGreenOverTheMinutes()
    {
        var (world, s, q, r, top) = Start();
        Assert.True(world.CellKind(q, r, top).IsGrass());
        // A dirt patch where the spawn tile was: its neighbours are grass.
        world.Edits.Apply(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: top));
        int grassNear = Hex.Neighbors.Count(n => world.GetTile(q + n.Dq, r + n.Dr).IsGrass());
        Assert.True(grassNear > 0);
        int minutes = 0;
        var edits = new List<EditOp>();
        while (world.CellKind(q, r, top) == TileKind.Dirt && minutes < 200)
            GrassSpread.Minute(world, new[] { s }, ++minutes, edits);
        Assert.Equal(TileKind.Grass, world.CellKind(q, r, top));
        Assert.Contains(edits, e => e.Kind == EditKind.FillGround && e.Q == q && e.R == r && e.Level == top && e.Data == (byte)TileKind.Grass);
    }

    [Fact]
    public void TheChanceIsSixteenPercentForEachGrassNeighbour()
    {
        var (world, s, q, r, top) = Start();
        // Over many minutes, dirt with grass on all sides turns about 1 - 0.84^n of the time each minute.
        int turned = 0, tries = 0;
        for (int minute = 1; minute <= 400; minute++)
        {
            world.Edits.Apply(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: top));
            int n = Hex.Neighbors.Count(nb => world.GetTile(q + nb.Dq, r + nb.Dr).IsGrass());
            if (n != 6) return;   // the spawn area is meadow; if not, nothing to measure here
            GrassSpread.Minute(world, new[] { s }, minute, new List<EditOp>());
            tries++;
            if (world.CellKind(q, r, top) != TileKind.Dirt) turned++;
        }
        double expected = 1 - System.Math.Pow(0.84, 6);
        Assert.InRange(turned / (double)tries, expected - 0.08, expected + 0.08);
    }

    [Fact]
    public void DirtWithNoGrassBesideItOrUnderABlockStaysDirt()
    {
        var (world, s, q, r, top) = Start();
        foreach (var (dq, dr) in Hex.Neighbors.Append((0, 0)))
            world.Edits.Apply(new EditOp(EditKind.FillGround, q + dq, r + dr, Data: (byte)TileKind.Dirt, Level: world.NaturalHeight(q + dq, r + dr) - 1));
        // Covered by a log: no grass under it, even with grass beside.
        world.Edits.Apply(new EditOp(EditKind.FillGround, q + 3, r, Data: (byte)TileKind.Dirt, Level: world.NaturalHeight(q + 3, r) - 1));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q + 3, r, Data: (byte)BlockKind.OakLog, Level: world.NaturalHeight(q + 3, r)));
        // The middle of a dirt patch waits for the grass to reach it: in one minute it can't turn.
        for (int minute = 1; minute <= 30; minute++)
        {
            var before = Hex.Neighbors.Count(nb => world.GetTile(q + nb.Dq, r + nb.Dr).IsGrass());
            bool wasDirt = world.CellKind(q, r, top) == TileKind.Dirt;
            GrassSpread.Minute(world, new[] { s }, minute, new List<EditOp>());
            if (wasDirt && before == 0) Assert.Equal(TileKind.Dirt, world.CellKind(q, r, top));
        }
        Assert.Equal(TileKind.Dirt, world.CellKind(q + 3, r, world.NaturalHeight(q + 3, r) - 1));
    }
}
