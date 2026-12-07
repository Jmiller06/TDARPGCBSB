using Drift.Core.Sim;
using Drift.Core.World;
using Xunit;

namespace Drift.Core.Tests;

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
        var (dx, dy) = ClearDirection(world, s);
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

    /// <summary>A compass direction from the spawn point to open sky with no trunk in the way.</summary>
    static (float, float) ClearDirection(IslandWorld world, PlayerState s)
    {
        foreach (var (dx, dy) in new[] { (1f, 0f), (-1f, 0f), (0f, 1f), (0f, -1f) })
        {
            float x = s.X, y = s.Y;
            bool blocked = false;
            while (world.IsGroundAtPixel(x, y))
            {
                if (!PlayerSim.CanEnter(world, x, y, 0)) { blocked = true; break; }
                x += dx; y += dy;
            }
            if (!blocked) return (dx, dy);
        }
        throw new System.InvalidOperationException("Every direction from spawn is blocked by trees.");
    }

    [Fact]
    public void TreesBlockWalkingButYouSlideAlongThem()
    {
        var world = new IslandWorld(11);
        var tree = FindTree(world);
        // Stand just west of the trunk, slightly north of centre, and walk east into it.
        var s = PlayerState.SpawnAt(tree.X - 12f, tree.Y - 2f);
        for (int i = 0; i < 20; i++)
            PlayerSim.Step(ref s, new InputFrame(i + 1, 1, 0), world);
        Assert.False(world.HitsTree(s.X, s.Y, SimConfig.BodyRadius));
        Assert.True(s.X < tree.X - Tree.TrunkRadius, "should not pass through the trunk");

        // Walking diagonally into it slides around the side instead of stopping.
        s = PlayerState.SpawnAt(tree.X - 12f, tree.Y - 2f);
        float y0 = s.Y;
        for (int i = 0; i < 20; i++)
            PlayerSim.Step(ref s, new InputFrame(i + 1, 1, -1), world);
        Assert.True(s.Y < y0 - 10f);
    }

    static Tree FindTree(IslandWorld world)
    {
        // A tree with open, level ground all round it, so the test starts on solid land.
        for (int y = -200; y < 200; y++)
            for (int x = -200; x < 200; x++)
            {
                if (world.TreeAt(x, y) is not { } t) continue;
                bool open = true;
                foreach (var (dq, dr) in Hex.Neighbors)
                    open &= world.TreeAt(x + dq, y + dr) == null && world.NaturalHeight(x + dq, y + dr) == world.NaturalHeight(x, y);
                if (open) return t;
            }
        throw new System.InvalidOperationException("No tree found");
    }

    [Fact]
    public void RunningOutOfHealthSendsYouHome()
    {
        var (world, s) = Spawn();
        var home = s;
        s.Health = 1;
        s.Mode = PlayerMode.Falling;
        s.X += 50;
        for (int i = 0; i < SimConfig.TicksPerSecond * 2; i++)
            PlayerSim.Step(ref s, new InputFrame(i, 0, 0), world);
        Assert.Equal(SimConfig.MaxHealth, s.Health);
        Assert.Equal(home.X, s.X);
        Assert.Equal(home.Y, s.Y);
    }
}
