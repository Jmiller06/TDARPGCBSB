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
    public static void Step(ref PlayerState s, InputFrame input, IslandWorld world, float dt = SimConfig.TickSeconds, float speedFactor = 1f)
    {
        if (s.Mode == PlayerMode.Falling)
        {
            s.FallTime += dt;
            if (s.FallTime >= SimConfig.FallDuration)
                FinishFall(ref s, world);
            return;
        }

        // Dead (0.2.4): you lie where you fell (dropping to the floor if you died in the air) until you respawn.
        if (s.Mode == PlayerMode.Dead)
        {
            s.FallTime += dt;
            float under = Footing(world, s.X, s.Y, s.Z, SimConfig.StepUp);
            if (under == IslandWorld.NoGround || s.Z <= under + 0.001f) { s.VZ = 0; s.OnGround = under != IslandWorld.NoGround; if (s.OnGround) s.Z = under; return; }
            s.OnGround = false;
            s.VZ -= SimConfig.Gravity * dt;
            s.Z = MathF.Max(under, s.Z + s.VZ * dt);
            if (s.Z <= under) { s.VZ = 0; s.OnGround = true; }
            return;
        }

        // Asleep on a cot (0.2.4): you lie still until you move or jump, or the cot goes, and then you are up, standing on it.
        if (s.Mode == PlayerMode.Sleeping)
        {
            s.VZ = 0;
            s.OnGround = true;
            bool stir = input.Jump || MathF.Abs(input.MoveX) > 0.1f || MathF.Abs(input.MoveY) > 0.1f;
            if (stir || !OnCot(world, s)) s.Mode = PlayerMode.Walking;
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

        // Crouch while Ctrl is held, and stay down after letting go until there's room to stand.
        s.Crouched = input.Crouch || world.BodyBlockedAtPixel(s.X, s.Y, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f)
            && !world.BodyBlockedAtPixel(s.X, s.Y, s.Z, SimConfig.BodyRadius, SimConfig.CrouchHeight, 0f);
        // Sprint is decided on your feet and carried through a jump, so a running jump goes further.
        if (s.OnGround) s.Sprinting = input.Sprint && !s.Crouched && len > 0.01f;
        else if (s.Crouched) s.Sprinting = false;
        float speed = SimConfig.WalkSpeed * (s.Sprinting ? SimConfig.SprintFactor : s.Crouched ? SimConfig.CrouchFactor : 1f) * speedFactor * s.Talents.SpeedFactor;
        float height = s.Height;

        if (len > 0.01f)
        {
            float inv = 1f / MathF.Max(len, 1f);
            s.FaceX = mx * inv;
            s.FaceY = my * inv;
        }

        // A trunk in the way turns you round it (0.3.3).
        if (len > 0.01f) world.SteerAroundTrees(s.X, s.Y, SimConfig.BodyRadius, s.Z, MathF.Min(len, 1f) * speed * dt + 0.5f, ref mx, ref my);

        // Move one axis at a time so walking into a trunk or a wall slides
        // along it instead of stopping dead.
        // On your feet you step up onto anything up to a block higher; in the air only a small lip.
        // On a ladder (Miller, 0.4.4): pushing toward what it hangs on climbs it, and near its top you step off onto the ledge.
        int ladder = world.LadderAtPixel(s.X, s.Y, s.Z);
        bool climbing = false;
        if (ladder >= 0 && len > 0.01f)
        {
            var (lx, ly) = Hex.Center(Hex.Neighbors[ladder].Dq, Hex.Neighbors[ladder].Dr);
            climbing = (mx * lx + my * ly) / (MathF.Sqrt(lx * lx + ly * ly) * MathF.Max(len, 0.01f)) > 0.35f;
        }
        float step = s.OnGround ? SimConfig.WalkStepUp : ladder >= 0 ? SimConfig.LadderStepUp : SimConfig.StepUp;
        float fromX = s.X, fromY = s.Y;
        bool wallStopped = false;
        // Crouched on your feet you keep to the level you are on: no stepping up or down, and no
        // walking off an edge (Miller, 0.2.2). Your feet stop where the floor under them would change.
        bool keepLevel = s.Crouched && s.OnGround;
        float level = s.Z;
        // (On stairs the floor changes a little with every step: crouched you may go along them, not off their side.)
        bool Ok(float x, float y) => CanEnter(world, x, y, level, step, height)
            && (!keepLevel || Footing(world, x, y, level, step) is var f && f != IslandWorld.NoGround
                && MathF.Abs(f - level) < (f == MathF.Floor(f) && level == MathF.Floor(level) ? 0.01f : 0.25f));
        float nx = s.X + mx * speed * dt;
        if (Ok(nx, s.Y))
        {
            if (!world.WallBlocksMove(s.X, s.Y, nx, s.Y, s.Z, SimConfig.BodyRadius, height)) s.X = nx;
            else wallStopped = true;
        }
        float ny = s.Y + my * speed * dt;
        if (Ok(s.X, ny))
        {
            if (!world.WallBlocksMove(s.X, s.Y, s.X, ny, s.Z, SimConfig.BodyRadius, height)) s.Y = ny;
            else wallStopped = true;
        }
        // Walls are a little slippery. They run at a slant, so one axis at a time doesn't slide
        // along them: pushed into one at an angle, you move along it by the part of your push
        // that points that way.
        if (wallStopped)
        {
            world.WallDistance(fromX, fromY, s.Z, height, out float ax, out float ay);
            float along = (mx * ax + my * ay) * speed * dt;
            float tx = fromX + ax * along, ty = fromY + ay * along;
            if (MathF.Abs(along) > 0.0001f && Ok(tx, ty)
                && !world.WallBlocksMove(fromX, fromY, tx, ty, s.Z, SimConfig.BodyRadius, height))
            { s.X = tx; s.Y = ty; }
        }

        // Height: jump, fall, land, bump your head.
        float floor = Footing(world, s.X, s.Y, s.Z, step);
        // Walked onto something higher (at most a block): you're standing on it.
        if ((s.OnGround || ladder >= 0) && floor != IslandWorld.NoGround && floor > s.Z) { s.Z = floor; s.VZ = 0; s.OnGround = true; climbing = false; }
        // Going down stairs your feet follow them: no little fall at every step (Miller, 0.2.3).
        else if (s.OnGround && floor != IslandWorld.NoGround && s.Z > floor && s.Z - floor <= 0.3f
            && (floor != MathF.Floor(floor) || s.Z != MathF.Floor(s.Z))) s.Z = floor;
        // You can jump from a crouch (Miller, 0.2.4), if there is room over your head to go up.
        if (s.OnGround && input.Jump && !(s.Crouched && world.BodyBlockedAtPixel(s.X, s.Y, s.Z, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f)))
        {
            s.VZ = SimConfig.JumpVelocity;
            s.OnGround = false;
        }
        if (climbing && world.LadderAtPixel(s.X, s.Y, s.Z) >= 0)
        {
            // Up the rungs, as long as there is room over your head.
            float up = s.Z + SimConfig.ClimbSpeed * dt;
            if (!world.BodyBlockedAtPixel(s.X, s.Y, up, SimConfig.BodyRadius, height, 0f)) s.Z = up;
            s.VZ = 0;
            s.OnGround = false;
        }
        else if (!s.OnGround || s.Z > floor + 0.001f)
        {
            s.OnGround = false;
            s.VZ -= SimConfig.Gravity * dt;
            // Holding on to a ladder you slide down it and no faster; crouching, you stay where you are.
            if (ladder >= 0 && world.LadderAtPixel(s.X, s.Y, s.Z) >= 0 && s.VZ < 0) s.VZ = input.Crouch ? 0f : MathF.Max(s.VZ, -SimConfig.LadderSlide);
            s.Z += s.VZ * dt;
            if (s.VZ > 0)
            {
                int head = (int)MathF.Floor(s.Z + height);
                if (world.SolidOverAtPixel(s.X, s.Y, head, SimConfig.BodyRadius) && head >= floor)
                {
                    s.Z = head - height;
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
    /// What is underfoot at a point for someone at height z: the floor (ground, block top or platform) or the
    /// tread of a flight of stairs there, whichever is higher, no more than <paramref name="stepUp"/> above z.
    /// IslandWorld.NoGround over open sky.
    /// </summary>
    public static float Footing(IslandWorld world, float x, float y, float z, float stepUp)
    {
        float floor = world.FloorBelowAtPixel(x, y, z, stepUp);
        if (world.StairsBelowAtPixel(x, y, z, stepUp) is { } tread && tread > floor) floor = tread;
        if (world.WallStairsBelowAtPixel(x, y, z, stepUp) is { } step && step > floor) floor = step;
        if (world.FurnitureBelowAtPixel(x, y, z, stepUp) is { } top && top > floor) floor = top;
        if (world.PlatformTopBelowAtPixel(x, y, z, stepUp) is { } deck && deck > floor) floor = deck;   // a low platform (0.4.1)
        // The top of a wall or fence holds you too, but it is too thin to walk up onto: only the small lip you clear in the air.
        int wallTop = world.WallTopBelowAtPixel(x, y, z, MathF.Min(stepUp, SimConfig.StepUp));
        if (wallTop != IslandWorld.NoGround && wallTop > floor) floor = wallTop;
        // So does the rail of railed stairs (0.3).
        if (world.RailTopBelowAtPixel(x, y, z, MathF.Min(stepUp, SimConfig.StepUp)) is { } rail && rail > floor) floor = rail;
        return floor;
    }

    /// <summary>
    /// Can a player at height z move to (x, y)? Open sky is always enterable
    /// (you'll fall). Otherwise not if anything solid there is more than a small
    /// step above your feet and below the top of your head (a wall: jump onto
    /// it, or a ceiling), or a tree trunk is in the way.
    /// </summary>
    public static bool CanEnter(IslandWorld world, float x, float y, float z, float stepUp = SimConfig.StepUp, float height = SimConfig.BodyHeight)
    {
        if (world.BodyBlockedAtPixel(x, y, z, SimConfig.BodyRadius, height, stepUp)) return false;
        // Stepping up needs headroom above the new footing.
        if (stepUp > SimConfig.StepUp)
        {
            int floor = world.FloorBelowAtPixel(x, y, z, stepUp);
            if (floor != IslandWorld.NoGround && floor > z + SimConfig.StepUp
                && world.BodyBlockedAtPixel(x, y, floor, SimConfig.BodyRadius, height, 0f)) return false;
        }
        return !world.HitsTree(x, y, SimConfig.BodyRadius, z);
    }

    /// <summary>The cot a sleeper lies on: in their hex, its top at their feet. Null if it is gone.</summary>
    public static (int Q, int R, int Level, int Axis)? CotUnder(IslandWorld world, in PlayerState s)
    {
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        int level = (int)MathF.Round(s.Z - IslandWorld.CotTop);
        var kind = world.Edits.BlockAt(q, r, level);
        return kind.IsCot() ? (q, r, level, kind.CotAxis()) : null;
    }

    static bool OnCot(IslandWorld world, in PlayerState s) => CotUnder(world, s) != null;

    static void FinishFall(ref PlayerState s, IslandWorld world)
    {
        s.Mode = PlayerMode.Walking;
        s.FallTime = 0f;
        s.Health -= SimConfig.FallDamage;

        s.X = s.SafeX;
        s.Y = s.SafeY;
        int top = world.ColumnTopAtPixel(s.X, s.Y);
        s.Z = top == IslandWorld.NoGround ? 0 : top;
        s.VZ = 0;
        s.OnGround = true;
        // A fall that takes the last of your health: you wake at your last safe spot only to keel over there.
        if (s.Health <= 0) Die(ref s);
    }

    /// <summary>
    /// Out of health (0.2.4): the player swoons and falls face down where they are, and stays so until they pick
    /// where to respawn (<see cref="Respawn"/>, <see cref="RespawnAtCot"/>).
    /// </summary>
    public static void Die(ref PlayerState s)
    {
        s.Health = 0;
        s.Mode = PlayerMode.Dead;
        s.FallTime = 0f;
        s.VZ = MathF.Min(s.VZ, 0f);
        s.Crouched = false;
        s.Sprinting = false;
    }

    /// <summary>Is the cot this player sleeps by still there?</summary>
    public static bool SpawnCotStands(IslandWorld world, in PlayerState s) =>
        s.HasSpawn && world.Edits.BlockAt(s.SpawnQ, s.SpawnR, s.SpawnLevel).IsCot();

    /// <summary>
    /// Back on your feet at the cot you last slept on, fully healed, standing on it. False (nothing changes)
    /// if you have none or it is gone.
    /// </summary>
    public static bool RespawnAtCot(ref PlayerState s, IslandWorld world)
    {
        if (!SpawnCotStands(world, s)) return false;
        var (cx, cy) = Hex.Center(s.SpawnQ, s.SpawnR);
        var keep = s;
        s = PlayerState.SpawnAt(cx, cy);
        s.Z = keep.SpawnLevel + world.Edits.RiseAt(keep.SpawnQ, keep.SpawnR, keep.SpawnLevel) + IslandWorld.CotTop;
        s.OnGround = true;
        s.HasSpawn = true; s.SpawnQ = keep.SpawnQ; s.SpawnR = keep.SpawnR; s.SpawnLevel = keep.SpawnLevel;
        s.Xp = keep.Xp; s.Talents = keep.Talents; s.Health = s.MaxHealth;
        return true;
    }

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
            if (!CanEnter(world, nx, ny, s.Z, SimConfig.StepUp, s.Height) || world.WallBlocksMove(s.X, s.Y, nx, ny, s.Z, SimConfig.BodyRadius, s.Height)) return;
            s.X = nx; s.Y = ny;
        }
    }

    /// <summary>Back to the start island (the origin), fully healed, on top of whatever is there now.</summary>
    public static void Respawn(ref PlayerState s, IslandWorld world)
    {
        var (tx, ty) = world.ArrivalTile;
        var (cx, cy) = Hex.Center(tx, ty);
        var keep = s;
        s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(tx, ty);
        if (top != IslandWorld.NoGround) s.Z = top;
        s.HasSpawn = keep.HasSpawn; s.SpawnQ = keep.SpawnQ; s.SpawnR = keep.SpawnR; s.SpawnLevel = keep.SpawnLevel;   // your cot is still yours
        s.Xp = keep.Xp; s.Talents = keep.Talents; s.Health = s.MaxHealth;   // and your experience
    }

    public static bool IsSafeSpot(IslandWorld world, float x, float y)
    {
        const float m = SimConfig.SafeGroundMargin;
        return world.IsGroundAtPixel(x, y)
            && world.IsGroundAtPixel(x + m, y) && world.IsGroundAtPixel(x - m, y)
            && world.IsGroundAtPixel(x, y + m) && world.IsGroundAtPixel(x, y - m);
    }
}
