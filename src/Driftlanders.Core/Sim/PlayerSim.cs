using System;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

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

        // Buried in fallen gravel: you can't move until you dig your feet out.
        if (GravelFall.BuriedCell(world, s) != null)
        {
            s.VZ = 0;
            s.OnGround = true;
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

        // Move one axis at a time so walking into a trunk or a wall slides
        // along it instead of stopping dead.
        // On your feet you step up onto anything up to a block higher; in the air only a small lip.
        float step = s.OnGround ? SimConfig.WalkStepUp : SimConfig.StepUp;
        float fromX = s.X, fromY = s.Y;
        bool wallStopped = false;
        float nx = s.X + mx * SimConfig.WalkSpeed * dt;
        if (CanEnter(world, nx, s.Y, s.Z, step))
        {
            if (!world.WallBlocksMove(s.X, s.Y, nx, s.Y, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight)) s.X = nx;
            else wallStopped = true;
        }
        float ny = s.Y + my * SimConfig.WalkSpeed * dt;
        if (CanEnter(world, s.X, ny, s.Z, step))
        {
            if (!world.WallBlocksMove(s.X, s.Y, s.X, ny, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight)) s.Y = ny;
            else wallStopped = true;
        }
        // Walls are a little slippery. They run at a slant, so one axis at a time doesn't slide
        // along them: pushed into one at an angle, you move along it by the part of your push
        // that points that way.
        if (wallStopped)
        {
            world.WallDistance(fromX, fromY, s.Z, SimConfig.BodyHeight, out float ax, out float ay);
            float along = (mx * ax + my * ay) * SimConfig.WalkSpeed * dt;
            float tx = fromX + ax * along, ty = fromY + ay * along;
            if (MathF.Abs(along) > 0.0001f && CanEnter(world, tx, ty, s.Z, step)
                && !world.WallBlocksMove(fromX, fromY, tx, ty, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight))
            { s.X = tx; s.Y = ty; }
        }

        // Height: jump, fall, land, bump your head.
        int floor = world.FloorBelowAtPixel(s.X, s.Y, s.Z, step);
        // Walked onto something higher (at most a block): you're standing on it.
        if (s.OnGround && floor != IslandWorld.NoGround && floor > s.Z) s.Z = floor;
        if (s.OnGround && input.Jump)
        {
            s.VZ = SimConfig.JumpVelocity;
            s.OnGround = false;
        }
        if (!s.OnGround || s.Z > floor + 0.001f)
        {
            s.OnGround = false;
            s.VZ -= SimConfig.Gravity * dt;
            s.Z += s.VZ * dt;
            if (s.VZ > 0)
            {
                int head = (int)MathF.Floor(s.Z + SimConfig.BodyHeight);
                if (world.SolidOverAtPixel(s.X, s.Y, head, SimConfig.BodyRadius) && head >= floor)
                {
                    s.Z = head - SimConfig.BodyHeight;
                    s.VZ = 0;
                }
            }
            if (floor != IslandWorld.NoGround && s.Z <= floor)
            {
                s.Z = floor;
                s.VZ = 0;
                s.OnGround = true;
            }
        }

        if (floor == IslandWorld.NoGround && s.Z < -SimConfig.SkyDropLevels)
        {
            s.Mode = PlayerMode.Falling;
            s.FallTime = 0f;
            return;
        }

        if (s.OnGround && IsSafeSpot(world, s.X, s.Y))
        {
            s.SafeX = s.X;
            s.SafeY = s.Y;
        }
    }

    /// <summary>
    /// Can a player at height z move to (x, y)? Open sky is always enterable
    /// (you'll fall). Otherwise not if anything solid there is more than a small
    /// step above your feet and below the top of your head (a wall: jump onto
    /// it, or a ceiling), or a tree trunk is in the way.
    /// </summary>
    public static bool CanEnter(IslandWorld world, float x, float y, float z, float stepUp = SimConfig.StepUp)
    {
        if (world.BodyBlockedAtPixel(x, y, z, SimConfig.BodyRadius, SimConfig.BodyHeight, stepUp)) return false;
        // Stepping up needs headroom above the new footing.
        if (stepUp > SimConfig.StepUp)
        {
            int floor = world.FloorBelowAtPixel(x, y, z, stepUp);
            if (floor != IslandWorld.NoGround && floor > z + SimConfig.StepUp
                && world.BodyBlockedAtPixel(x, y, floor, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f)) return false;
        }
        return !world.HitsTree(x, y, SimConfig.BodyRadius, z);
    }

    static void FinishFall(ref PlayerState s, IslandWorld world)
    {
        s.Mode = PlayerMode.Walking;
        s.FallTime = 0f;
        s.Health -= SimConfig.FallDamage;

        if (s.Health <= 0) { Respawn(ref s, world); return; }

        s.X = s.SafeX;
        s.Y = s.SafeY;
        int top = world.ColumnTopAtPixel(s.X, s.Y);
        s.Z = top == IslandWorld.NoGround ? 0 : top;
        s.VZ = 0;
        s.OnGround = true;
    }

    /// <summary>Out of health: back to the start island, fully healed, on top of whatever is there now.</summary>
    /// <summary>
    /// Shoves a walking player up to <paramref name="distance"/> world pixels along a direction. They
    /// stop short of anything in the way, and of any edge or drop: a shove never throws you off.
    /// </summary>
    public static void Knockback(ref PlayerState s, IslandWorld world, float dirX, float dirY, float distance)
    {
        float len = MathF.Sqrt(dirX * dirX + dirY * dirY);
        if (s.Mode != PlayerMode.Walking || !(len > 0.001f) || !(distance > 0f)) return;
        dirX /= len; dirY /= len;
        for (float done = 0f; done < distance; done += 1f)
        {
            float step = MathF.Min(1f, distance - done);
            float nx = s.X + dirX * step, ny = s.Y + dirY * step;
            int floor = world.FloorBelowAtPixel(nx, ny, s.Z, SimConfig.StepUp);
            if (floor == IslandWorld.NoGround || floor < s.Z - 0.5f) return;
            if (!CanEnter(world, nx, ny, s.Z) || world.WallBlocksMove(s.X, s.Y, nx, ny, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight)) return;
            s.X = nx; s.Y = ny;
        }
    }

    public static void Respawn(ref PlayerState s, IslandWorld world)
    {
        var (tx, ty) = world.SpawnTile;
        var (cx, cy) = Hex.Center(tx, ty);
        s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(tx, ty);
        if (top != IslandWorld.NoGround) s.Z = top;
    }

    public static bool IsSafeSpot(IslandWorld world, float x, float y)
    {
        const float m = SimConfig.SafeGroundMargin;
        return world.IsGroundAtPixel(x, y)
            && world.IsGroundAtPixel(x + m, y) && world.IsGroundAtPixel(x - m, y)
            && world.IsGroundAtPixel(x, y + m) && world.IsGroundAtPixel(x, y - m);
    }
}
