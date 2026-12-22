using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class PlayerSimTests
{
    static (IslandWorld world, PlayerState state) Spawn(int seed = 11)
    {
        var world = new IslandWorld(seed);
        var (tx, ty) = world.SpawnTile;
        var (cx, cy) = Hex.Center(tx, ty);
        return (world, PlayerState.SpawnAt(cx, cy));
    }

    [Fact]
    public void WalkingMovesAtWalkSpeed()
    {
        var (world, s) = Spawn();
        float x0 = s.X;
        for (int i = 0; i < SimConfig.TicksPerSecond / 2; i++)
            PlayerSim.Step(ref s, new InputFrame(i + 1, 1, 0), world);
        Assert.Equal(x0 + SimConfig.WalkSpeed * 0.5f, s.X, 2);
        Assert.Equal(PlayerMode.Walking, s.Mode);
    }

    [Fact]
    public void DiagonalIsNotFaster()
    {
        var (world, s) = Spawn();
        float x0 = s.X, y0 = s.Y;
        PlayerSim.Step(ref s, new InputFrame(1, 1, 1), world);
        float dx = s.X - x0, dy = s.Y - y0;
        Assert.Equal(SimConfig.WalkSpeed * SimConfig.TickSeconds, System.MathF.Sqrt(dx * dx + dy * dy), 3);
    }

    [Fact]
    public void GarbageInputIsIgnored()
    {
        var (world, s) = Spawn();
        float x0 = s.X;
        PlayerSim.Step(ref s, new InputFrame(1, float.NaN, 1), world);
        Assert.Equal(x0, s.X);
        PlayerSim.Step(ref s, new InputFrame(2, 1000, 0), world);
        Assert.Equal(x0 + SimConfig.WalkSpeed * SimConfig.TickSeconds, s.X, 3);
    }

    [Fact]
    public void WalkingOffTheEdgeFallsThenRespawnsAtASafeSpotWithLessHealth()
    {
        var (world, s) = Spawn();
        int seq = 0;
        // Walk in a straight line, along a path no tree blocks, until we drop off the start island.
        var (dx, dy) = ClearDirection(world, ref s);
        while (s.Mode == PlayerMode.Walking && seq < 1000)
            PlayerSim.Step(ref s, new InputFrame(++seq, dx, dy), world);

        Assert.Equal(PlayerMode.Falling, s.Mode);
        Assert.False(world.IsGroundAtPixel(s.X, s.Y));

        // Input is ignored while falling.
        float fx = s.X, fy = s.Y;
        PlayerSim.Step(ref s, new InputFrame(++seq, -dx, -dy), world);
        Assert.Equal(fx, s.X);
        Assert.Equal(fy, s.Y);

        for (int i = 0; i < SimConfig.TicksPerSecond * 2; i++)
            PlayerSim.Step(ref s, new InputFrame(++seq, 0, 0), world);

        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal(SimConfig.MaxHealth - SimConfig.FallDamage, s.Health);
        Assert.True(PlayerSim.IsSafeSpot(world, s.X, s.Y));
    }

    /// <summary>
    /// Stands the player a few steps in from the coast (the start island is too
    /// big, and too hilly, to cross in a straight line) and returns the compass
    /// direction from there to open sky with no trunk or step in the way.
    /// </summary>
    static (float, float) ClearDirection(IslandWorld world, ref PlayerState s)
    {
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            float x = s.X, y = s.Y;
            while (world.IsGroundAtPixel(x, y)) { x += dx; y += dy; }
            // Back in from the edge, on level ground all the way out.
            float bx = x - dx * 30f, by = y - dy * 30f;
            int floor = world.FloorBelowAtPixel(bx, by, 10f);
            bool blocked = floor == IslandWorld.NoGround;
            for (float t = 0; t < 30f && !blocked; t += 1f)
                if (world.IsGroundAtPixel(bx + dx * t, by + dy * t)
                    && (world.FloorBelowAtPixel(bx + dx * t, by + dy * t, 10f) != floor || !PlayerSim.CanEnter(world, bx + dx * t, by + dy * t, floor))) blocked = true;
            if (blocked) continue;
            s.X = bx; s.Y = by; s.Z = floor;
            return (dx, dy);
        }
        throw new System.InvalidOperationException("Every way off the island is blocked.");
    }

    [Fact]
    public void TreesBlockWalkingButYouSlideAlongThem()
    {
        var world = new IslandWorld(11);
        var tree = FindTree(world);
        // Stand just west of the trunk, slightly north of centre, and walk east into it.
        var s = PlayerState.SpawnAt(tree.X - 12f, tree.Y - 2f);
        // Trunks are slippery (0.3.3): walking straight at one takes you round it, never into it.
        for (int i = 0; i < 40; i++)
        {
            PlayerSim.Step(ref s, new InputFrame(i + 1, 1, 0), world);
            Assert.False(world.HitsTree(s.X, s.Y, SimConfig.BodyRadius), "should never be inside the trunk");
        }
        Assert.True(s.X > tree.X + 4f, "should have gone round the trunk and on past it");

        // Walking diagonally into it slides around the side instead of stopping.
        s = PlayerState.SpawnAt(tree.X - 12f, tree.Y - 2f);
        float y0 = s.Y;
        for (int i = 0; i < 20; i++)
            PlayerSim.Step(ref s, new InputFrame(i + 1, 1, -1), world);
        Assert.True(s.Y < y0 - 10f);
    }

    [Fact]
    public void A_trunk_dead_ahead_turns_you_aside_keeping_your_speed()
    {
        var world = new IslandWorld(11);
        var tree = FindTree(world);
        float dx = 1f, dy = 0f;
        Assert.True(world.SteerAroundTrees(tree.X - 7f, tree.Y, SimConfig.BodyRadius, float.NaN, 2f, ref dx, ref dy));
        Assert.Equal(1f, System.MathF.Sqrt(dx * dx + dy * dy), 3);
        Assert.True(System.MathF.Abs(dy) > 0.9f, "should be sent along the side of the trunk");
        float ax = 1f, ay = 0f;
        Assert.False(world.SteerAroundTrees(tree.X - 40f, tree.Y, SimConfig.BodyRadius, float.NaN, 2f, ref ax, ref ay));
        Assert.Equal((1f, 0f), (ax, ay));
    }

    static Tree FindTree(IslandWorld world)
    {
        // A tree with open, level ground all round it, so the test starts on solid land.
        for (int y = -200; y < 200; y++)
            for (int x = -200; x < 200; x++)
            {
                if (world.TreeAt(x, y) is not { } t || world.IslandAtTile(x, y) != world.StartIsland) continue;
                bool open = true;
                foreach (var (dq, dr) in Hex.Neighbors)
                    open &= world.TreeAt(x + dq, y + dr) == null && world.NaturalHeight(x + dq, y + dr) == world.NaturalHeight(x, y);
                if (open) return t;
            }
        throw new System.InvalidOperationException("No tree found");
    }

    [Fact]
    public void RunningOutOfHealthLaysYouDownUntilYouRespawnAtHome()
    {
        var (world, s) = Spawn();
        var home = s;
        s.Health = 1;
        s.Mode = PlayerMode.Falling;
        s.X += 50;
        for (int i = 0; i < SimConfig.TicksPerSecond * 2; i++)
            PlayerSim.Step(ref s, new InputFrame(i, 0, 0), world);
        // Dead at the last safe spot, and staying so whatever is pressed (0.2.4)...
        Assert.Equal(PlayerMode.Dead, s.Mode);
        Assert.Equal(0, s.Health);
        float x = s.X;
        PlayerSim.Step(ref s, new InputFrame(99, 1, 0, Jump: true), world);
        Assert.Equal(PlayerMode.Dead, s.Mode);
        Assert.Equal(x, s.X);
        // ...until they choose the origin.
        PlayerSim.Respawn(ref s, world);
        Assert.Equal(PlayerMode.Walking, s.Mode);
        Assert.Equal(SimConfig.MaxHealth, s.Health);
        Assert.Equal(home.X, s.X);
        Assert.Equal(home.Y, s.Y);
    }
}
