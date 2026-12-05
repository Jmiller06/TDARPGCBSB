using System;
using Drift.Core.World;

namespace Drift.Core.Sim;

/// <summary>
/// Moves one player forward by one fixed tick. The host runs this to decide
/// what really happens; clients run the same code to predict their own
/// movement so it feels instant, then accept the host's correction.
/// </summary>
public static class PlayerSim
{
    public static void Step(ref PlayerState s, InputFrame input, IslandWorld world, float dt = SimConfig.TickSeconds)
    {
        if (s.Mode == PlayerMode.Falling)
        {
            s.FallTime += dt;
            if (s.FallTime >= SimConfig.FallDuration)
                FinishFall(ref s, world);
            return;
        }

        float mx = input.MoveX, my = input.MoveY;
        if (float.IsNaN(mx) || float.IsNaN(my)) { mx = 0; my = 0; }  // never trust the wire
        float len = MathF.Sqrt(mx * mx + my * my);
        if (len > 1f) { mx /= len; my /= len; }

        if (len > 0.01f)
        {
            float inv = 1f / MathF.Max(len, 1f);
            s.FaceX = mx * inv;
            s.FaceY = my * inv;
        }

        // Move one axis at a time so walking into a trunk slides along it
        // instead of stopping dead.
        float nx = s.X + mx * SimConfig.WalkSpeed * dt;
        if (!world.HitsTree(nx, s.Y, SimConfig.BodyRadius)) s.X = nx;
        float ny = s.Y + my * SimConfig.WalkSpeed * dt;
        if (!world.HitsTree(s.X, ny, SimConfig.BodyRadius)) s.Y = ny;

        if (!world.IsGroundAtPixel(s.X, s.Y))
        {
            s.Mode = PlayerMode.Falling;
            s.FallTime = 0f;
            return;
        }

        if (IsSafeSpot(world, s.X, s.Y))
        {
            s.SafeX = s.X;
            s.SafeY = s.Y;
        }
    }

    static void FinishFall(ref PlayerState s, IslandWorld world)
    {
        s.Mode = PlayerMode.Walking;
        s.FallTime = 0f;
        s.Health -= SimConfig.FallDamage;

        if (s.Health <= 0)
        {
            // Out of health: back to the start island, fully healed.
            var (tx, ty) = world.SpawnTile;
            s = PlayerState.SpawnAt((tx + 0.5f) * IslandWorld.TileSize, (ty + 0.5f) * IslandWorld.TileSize);
            return;
        }

        s.X = s.SafeX;
        s.Y = s.SafeY;
    }

    public static bool IsSafeSpot(IslandWorld world, float x, float y)
    {
        const float m = SimConfig.SafeGroundMargin;
        return world.IsGroundAtPixel(x, y)
            && world.IsGroundAtPixel(x + m, y) && world.IsGroundAtPixel(x - m, y)
            && world.IsGroundAtPixel(x, y + m) && world.IsGroundAtPixel(x, y - m);
    }
}
