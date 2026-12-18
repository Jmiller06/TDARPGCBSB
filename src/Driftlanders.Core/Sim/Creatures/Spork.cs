using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// A Spork: a six-legged wild pig. They turn up in clumps of one to three during the day, amble about, root in
/// the ground, and run for a few seconds when hit. One that is hit while it faces its attacker gores them
/// first. They root up Grub Roots, follow anyone holding one, and fed one, they mate (0.2.4). Sporks are saved
/// with the world.
/// </summary>
public sealed class Spork : Mob
{
    public const int MaxHealth = 50;
    public const float WanderSpeed = 20f, FleeSpeed = 72f;
    public const float FleeSeconds = 3f;
    /// <summary>Health a Spork takes off someone who hits it while it is facing them.</summary>
    public const int CounterDamage = 10;
    /// <summary>How far, in world pixels, that blow shoves them back.</summary>
    public const float CounterKnockback = 6f;
    /// <summary>It counts as facing its attacker when they are within this angle of where it looks.</summary>
    public const float CounterHalfAngle = 60f * MathF.PI / 180f;
    /// <summary>The lunge that goes with the counterattack: how long it lasts and how fast it goes.</summary>
    public const float StrikeSeconds = 0.25f, StrikeSpeed = 36f;
    internal const float BodyRadius = 4f, BodyHeight = 0.8f;
    /// <summary>Sporks this near a player count toward their share; fewer than <see cref="NearTarget"/> and more turn up.</summary>
    public const float NearRange = 700f;
    public const int NearTarget = 5;
    /// <summary>New clumps appear at least this far off to the side, or this far up or down, so nobody sees them pop in.</summary>
    const float SpawnMinX = 340f, SpawnMinY = 400f, SpawnMax = 560f;

    // ---- Grub Roots and breeding (Miller, 0.2.4).
    /// <summary>A baby has half the health and hits back half as hard.</summary>
    public const int BabyHealth = MaxHealth / 2, BabyCounterDamage = CounterDamage / 2;
    /// <summary>Game days from birth to full grown.</summary>
    public const double BabyGrowDays = 1.0;
    /// <summary>A Spork that roots this near a Grub Root (world pixels: its own hex and the ones round it) turns it up.</summary>
    public const float UnearthRange = 26f;
    /// <summary>Seconds it stands over the root before eating it.</summary>
    public const float EatSeconds = 5f;
    /// <summary>Sporks this near someone holding a Grub Root come after them, at this speed, and stop this close.</summary>
    public const float FollowRange = 150f, FollowSpeed = 60f, FollowStop = 22f;
    /// <summary>How near a Spork has to be to be fed by hand.</summary>
    public const float FeedReach = 30f;
    /// <summary>Mating mode: how long it lasts, how far off a mate is noticed, how fast they go to each other, how close they get.</summary>
    public const float LoveSeconds = 30f, CourtRange = 220f, CourtSpeed = 40f, CourtTouch = 10f;
    /// <summary>Sporks keep this far apart, centre to centre (a baby takes up less room), and ease apart this fast when they are closer.</summary>
    public const float Gap = 9f, BabyGapScale = 0.6f, PartSpeed = 30f;
    /// <summary>Wild Sporks turn up at least this many hexes from any wall or fence.</summary>
    public const int BuiltClear = 6;
    /// <summary>Game days after a litter before either parent will take a Grub Root again (Miller, 0.3.3: half a day).</summary>
    public const double BreedCooldownDays = 0.5;

    // ---- Males (Miller, 0.3.3). The Spork as it was is the female.
    /// <summary>A boar has half again the health and hits twice as hard.</summary>
    public const int MaleHealth = MaxHealth * 3 / 2, MaleCounterDamage = CounterDamage * 2;
    /// <summary>Hit, a boar runs half as long, then turns, squeals and charges back at whoever hit it for as long again.</summary>
    public const float MaleFleeSeconds = FleeSeconds / 2f, ChargeSeconds = MaleFleeSeconds, ChargeSpeed = 84f;
    /// <summary>How near the charge has to come to someone to hit them.</summary>
    public const float ChargeReach = 9f;

    public override MobKind Kind => MobKind.Spork;
    public override int FullHealth => Male ? MaleHealth : MaxHealth;
    public override int Experience => Male ? 2 : 1;

    /// <summary>A boar (0.3.3): bigger, tusked, tougher; it charges back when hit. Only a boar and a sow make a litter.</summary>
    public bool Male;
    /// <summary>The game day it may breed again (0.3.3), and (kept up each tick, and sent to everyone) the days still to wait.</summary>
    public double BreedAt;
    public float RestDays;
    /// <summary>The player a charging boar is after.</summary>
    public int Foe;

    /// <summary>Health when grown.</summary>
    int AdultHealth => Male ? MaleHealth : MaxHealth;

    /// <summary>A Spork's sex from its id: half and half, the same on every machine, and with no draw on the herd's dice (so spawning goes as it did).</summary>
    public static bool MaleById(int id) => (((uint)id * 2654435761u) >> 16 & 1) == 1;

    /// <summary>Walks still to take before it settles down to root.</summary>
    public int WandersLeft;
    /// <summary>What it is busy with: the Grub Root it stands over (a drop's id), or the Spork it is courting.</summary>
    public int Target;
    /// <summary>A baby (0.2.4): half the health, half the counterattack, drops nothing; grown on day <see cref="GrowAt"/>.</summary>
    public bool Baby;
    public double GrowAt;
    /// <summary>Seconds of mating mode left (fed a Grub Root).</summary>
    public float Love;
    /// <summary>Fed, bred or born of the players' doing: it is kept however far everyone goes.</summary>
    public bool Tame;

    public override bool Kept => Tame;

    // ---------------------------------------------------------------- tick

    internal override bool Step(Mobs herd, in MobTick t)
    {
        var world = t.World;
        float dt = t.Dt;
        float zWas = Z;

        // The ground went from under it: it drops to what is below, or is lost to the sky.
        int floor = world.FloorBelowAtPixel(X, Y, Z, 1f);
        if (floor == IslandWorld.NoGround) return false;
        Z = floor;

        Hurt = MathF.Min(Hurt + dt, 99f);
        ActTime -= dt;
        if (Baby && t.NowDays >= GrowAt) { Baby = false; Health = Math.Min(AdultHealth, Health + AdultHealth - BabyHealth); }
        // Spork Droppings (Miller, 0.3.3): left behind when the mating mood runs out unmatched, and when the rest
        // after a litter is over. (A match sets Love to nothing straight away, so it leaves none.)
        float loveWas = Love, restWas = RestDays;
        Love = MathF.Max(0f, Love - dt);
        RestDays = (float)Math.Max(0.0, BreedAt - t.NowDays);
        if ((loveWas > 0f && Love <= 0f) || (restWas > 0f && RestDays <= 0f))
            ItemUse.LeaveDroppings(world, X, Y, Z, t.NowDays, herd.EditsOut);
        // Calm (not hit, not busy with a root): a mate comes first, then a Grub Root in someone's hand.
        if (Act is MobAct.Idle or MobAct.Wander or MobAct.Root or MobAct.Follow or MobAct.Court)
        {
            var mate = Love > 0f ? MateFor(herd, zWas) : null;
            if (mate != null)
            {
                float dx = mate.X - X, dy = mate.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                Act = MobAct.Court; ActTime = 1f; Target = mate.Id;
                if (dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                if (dist > CourtTouch) Walk(world, FaceX, FaceY, MathF.Min(CourtSpeed * dt, dist - CourtTouch * 0.8f));
                else if (herd.All.Count < Mobs.MaxMobs)
                {
                    // They meet: a baby, between the two of them. Both are done with mating for now.
                    Love = 0f; mate.Love = 0f; Tame = mate.Tame = true;
                    BreedAt = mate.BreedAt = t.NowDays + BreedCooldownDays;
                    RestDays = mate.RestDays = (float)BreedCooldownDays;
                    Act = mate.Act = MobAct.Idle; ActTime = mate.ActTime = herd.Range(1f, 2f);
                    int id = herd.Add(MobKind.Spork, (X + mate.X) / 2f, (Y + mate.Y) / 2f, Z);
                    var baby = (Spork)herd.All[^1];
                    baby.Baby = true; baby.Tame = true; baby.Health = BabyHealth; baby.GrowAt = t.NowDays + BabyGrowDays;
                    baby.Male = MaleById(id);
                    herd.Born = id;
                }
            }
            else if (Act == MobAct.Court) { Act = MobAct.Idle; ActTime = herd.Range(0.4f, 1.2f); }
            else if (RestDays <= 0f && Tempter(t.Players, t.Held) is { } p)   // resting after a litter: not tempted (Miller, 0.3.3)
            {
                float dx = p.X - X, dy = p.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                Act = MobAct.Follow; ActTime = 1f;
                if (dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                if (dist > FollowStop) Walk(world, FaceX, FaceY, MathF.Min(FollowSpeed * dt, dist - FollowStop));
            }
            else if (Act == MobAct.Follow) { Act = MobAct.Idle; ActTime = herd.Range(0.4f, 1.2f); }
        }
        switch (Act)
        {
            case MobAct.Follow:
            case MobAct.Court:
                break;
            case MobAct.Eye:
                // Watching the root it turned up. Someone takes it, and that is that; left alone, it eats it.
                if (world.Drops.Find(Target) is not { } root) { Act = MobAct.Idle; ActTime = herd.Range(0.5f, 1.5f); }
                else
                {
                    float dx = root.X - X, dy = root.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                    if (dist > 7f) Walk(world, FaceX, FaceY, MathF.Min(WanderSpeed * dt, dist - 6f));
                    if (ActTime <= 0f)
                    {
                        world.Drops.Take(Target);
                        Health = Math.Min(Baby ? BabyHealth : AdultHealth, Health + 10);
                        // A root it found itself puts it in the mood as much as one from your hand (Miller, 0.3.3).
                        if (!Baby && Love <= 0f && RestDays <= 0f) Love = LoveSeconds;
                        Act = MobAct.Idle; ActTime = herd.Range(1f, 2f);
                    }
                }
                break;
            case MobAct.Idle:
                if (ActTime <= 0f)
                {
                    if (WandersLeft > 0)
                    {
                        WandersLeft--;
                        float a = (float)(herd.Rng.NextDouble() * Math.PI * 2);
                        FaceX = MathF.Cos(a); FaceY = MathF.Sin(a);
                        Act = MobAct.Wander; ActTime = herd.Range(0.8f, 2.2f);
                    }
                    else
                    {
                        Act = MobAct.Root; ActTime = herd.Range(2.5f, 5f);
                        WandersLeft = herd.Rng.Next(1, 4);
                    }
                }
                break;
            case MobAct.Wander:
                if (!Walk(world, FaceX, FaceY, WanderSpeed * dt) || ActTime <= 0f)
                { Act = MobAct.Idle; ActTime = herd.Range(0.4f, 1.5f); }
                break;
            case MobAct.Root:
                if (ActTime <= 0f)
                {
                    Act = MobAct.Idle; ActTime = herd.Range(0.5f, 1.5f);
                    // Rooting near a Grub Root turns it up (Miller, 0.2.4): it lies there, and the Spork stands over it.
                    // Not while resting after a litter (Miller, 0.3.3): it leaves the roots in the ground.
                    if (RestDays <= 0f && GrubNear(world) is { } g && ItemUse.UnearthGrub(world, g.Q, g.R, g.Level, herd.EditsOut, one: true) is var drop && drop != 0)
                    { Act = MobAct.Eye; ActTime = EatSeconds; Target = drop; }
                }
                break;
            case MobAct.Strike:
                // A short lunge at whoever hit it, then it turns tail.
                Walk(world, FaceX, FaceY, StrikeSpeed * dt);
                if (ActTime <= 0f) { Act = MobAct.Flee; ActTime = FleeSeconds; FaceX = -FaceX; FaceY = -FaceY; Foe = 0; }
                break;
            case MobAct.Charge:
                // A boar comes back at whoever hit it (0.3.3). It hits them or runs out of time, and then it runs off for good.
                if (t.Players.TryGetValue(Foe, out var foe) && foe.Mode == PlayerMode.Walking && MathF.Abs(foe.Z - Z) <= 1.5f)
                {
                    float dx = foe.X - X, dy = foe.Y - Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                    if (dist > 0.01f) { FaceX = dx / dist; FaceY = dy / dist; }
                    if (dist <= ChargeReach)
                    {
                        herd.Hurts(new MobHit(Foe, MaleCounterDamage, FaceX, FaceY, CounterKnockback));
                        ActTime = 0f;
                    }
                    else Walk(world, FaceX, FaceY, MathF.Min(ChargeSpeed * dt, dist - ChargeReach * 0.8f));
                }
                else ActTime = 0f;
                if (ActTime <= 0f) { Act = MobAct.Flee; ActTime = FleeSeconds; FaceX = -FaceX; FaceY = -FaceY; Foe = 0; }
                break;
            case MobAct.Flee:
                if (!Walk(world, FaceX, FaceY, FleeSpeed * dt))
                {
                    // Cornered by a cliff or a tree: it veers off to one side or the other.
                    float turn = (herd.Rng.Next(2) == 0 ? 1f : -1f) * herd.Range(0.9f, 2.2f);
                    float c = MathF.Cos(turn), s = MathF.Sin(turn);
                    (FaceX, FaceY) = (FaceX * c - FaceY * s, FaceX * s + FaceY * c);
                }
                if (ActTime <= 0f)
                {
                    // A boar that was hit turns round and charges, squealing; anyone else calms down.
                    if (Foe != 0) { Act = MobAct.Charge; ActTime = ChargeSeconds; FaceX = -FaceX; FaceY = -FaceY; }
                    else { Act = MobAct.Idle; ActTime = herd.Range(0.6f, 1.6f); WandersLeft = herd.Rng.Next(1, 4); }
                }
                break;
        }
        return true;
    }

    /// <summary>
    /// No two Sporks in the same spot (Miller, 0.2.4): any two closer than their gap ease away from each other, as far
    /// as the ground, walls and fences let them. Two right on top of each other part along a line their ids pick.
    /// </summary>
    internal static void KeepApart(IReadOnlyList<Mob> all, IslandWorld world, float dt)
    {
        for (int i = 0; i < all.Count; i++)
        {
            if (all[i] is not Spork a) continue;
            for (int j = i + 1; j < all.Count; j++)
            {
                if (all[j] is not Spork b || MathF.Abs(a.Z - b.Z) > 0.9f) continue;
                float gap = Gap * ((a.Baby ? BabyGapScale : 1f) + (b.Baby ? BabyGapScale : 1f)) / 2f;
                float dx = b.X - a.X, dy = b.Y - a.Y, dist = MathF.Sqrt(dx * dx + dy * dy);
                if (dist >= gap) continue;
                if (dist < 0.05f) { float turn = (a.Id * 7 + b.Id * 13) % 16 * MathF.PI / 8f; dx = MathF.Cos(turn); dy = MathF.Sin(turn); dist = 1f; }
                float push = MathF.Min((gap - MathF.Min(dist, gap)) / 2f, PartSpeed * dt);
                float ux = dx / dist, uy = dy / dist;
                bool movedA = a.Nudge(world, -ux * push, -uy * push);
                bool movedB = b.Nudge(world, ux * push, uy * push);
                // One hemmed in (a fence at its back): the other gives all the ground.
                if (!movedA && movedB) b.Nudge(world, ux * push, uy * push);
                if (!movedB && movedA) a.Nudge(world, -ux * push, -uy * push);
            }
        }
    }

    /// <summary>Shifts it a little, if it can stand there and no wall or fence is in the way.</summary>
    bool Nudge(IslandWorld world, float dx, float dy)
    {
        float nx = X + dx, ny = Y + dy;
        if (!CanStand(world, nx, ny, Z) || world.WallBlocksMove(X, Y, nx, ny, Z, BodyRadius, BodyHeight)) return false;
        X = nx; Y = ny;
        return true;
    }

    /// <summary>The nearest full Grub Root within rooting distance, on its own level.</summary>
    (int Q, int R, int Level)? GrubNear(IslandWorld world)
    {
        var (hq, hr) = Hex.FromPixel(X, Y);
        int level = (int)MathF.Round(Z);
        (int, int, int)? best = null;
        float bestDist = UnearthRange;
        for (int i = -1; i < 6; i++)
        {
            int q = hq + (i < 0 ? 0 : Hex.Neighbors[i].Dq), r = hr + (i < 0 ? 0 : Hex.Neighbors[i].Dr);
            if (world.Edits.BlockAt(q, r, level) != BlockKind.GrubRoot) continue;
            var (cx, cy) = Hex.Center(q, r);
            float d = MathF.Sqrt((cx - X) * (cx - X) + (cy - Y) * (cy - Y));
            if (d < bestDist) { bestDist = d; best = (q, r, level); }
        }
        return best;
    }

    /// <summary>The nearest player in sight who is holding a Grub Root.</summary>
    PlayerState? Tempter(IReadOnlyDictionary<int, PlayerState> players, IReadOnlyDictionary<int, ItemId>? held)
    {
        if (held == null) return null;
        PlayerState? best = null;
        float bestDist = FollowRange;
        foreach (var (id, p) in players)
        {
            if (p.Mode != PlayerMode.Walking || held.GetValueOrDefault(id) != ItemId.GrubRoot || MathF.Abs(p.Z - Z) > 3f) continue;
            float d = MathF.Sqrt((p.X - X) * (p.X - X) + (p.Y - Y) * (p.Y - Y));
            if (d < bestDist) { bestDist = d; best = p; }
        }
        return best;
    }

    /// <summary>The nearest other Spork that is in mating mode too, or null.</summary>
    /// <param name="z">Its height as this tick began (what 0.2.4 measured from).</param>
    Spork? MateFor(Mobs herd, float z)
    {
        Spork? best = null;
        float bestDist = CourtRange;
        foreach (var other in herd.All)
        {
            if (other is not Spork o || o == this || o.Male == Male || o.Baby || o.Love <= 0f || o.Act is MobAct.Flee or MobAct.Strike or MobAct.Charge || MathF.Abs(o.Z - z) > 2f) continue;
            float d = MathF.Sqrt((o.X - X) * (o.X - X) + (o.Y - Y) * (o.Y - Y));
            if (d < bestDist) { bestDist = d; best = o; }
        }
        return best;
    }

    /// <summary>
    /// A player holds a Grub Root out to it (Miller, 0.2.4): a grown one in reach takes it and goes into mating
    /// mode. False when it is already in that mood, running, or a baby.
    /// </summary>
    internal bool Feed(in PlayerState s, double nowDays)
    {
        float dx = X - s.X, dy = Y - s.Y;
        if (Baby || Love > 0f || nowDays < BreedAt || Act is MobAct.Flee or MobAct.Strike or MobAct.Charge || dx * dx + dy * dy > FeedReach * FeedReach || MathF.Abs(Z - s.Z) > 1.5f) return false;
        Love = LoveSeconds; Tame = true;
        if (Act == MobAct.Eye) { Act = MobAct.Idle; ActTime = 0.5f; }
        return true;
    }

    /// <summary>Can it be fed a Grub Root now (as far as anyone can see from what the host sends)?</summary>
    public bool Hungry => !Baby && Love <= 0f && RestDays <= 0f && Act is not (MobAct.Flee or MobAct.Strike or MobAct.Charge);

    /// <summary>Makes it a boar or a sow, with the health that goes with it (tests and set-up).</summary>
    public void SetMale(bool male)
    {
        Male = male;
        Health = Baby ? Math.Min(Health, BabyHealth) : FullHealth;
    }

    /// <summary>Makes it a baby, due to grow up on that day (tests and set-up).</summary>
    internal void MakeBaby(double growAt)
    {
        Baby = true; Tame = true; GrowAt = growAt; Health = Math.Min(Health, BabyHealth);
    }

    /// <summary>Can a Spork stand at (x, y) coming from height z? Ground to stand on within a block up or down, and nothing in the way.</summary>
    static bool CanStand(IslandWorld world, float x, float y, float z)
    {
        int floor = world.FloorBelowAtPixel(x, y, z, 1f);
        if (floor == IslandWorld.NoGround || floor < z - 1.001f) return false;
        // Up a level of ground, yes; up onto something built (a post in a fence, a log, a platform), no (Miller, 0.2.4).
        if (floor > z + 0.01f && !GroundTop(world, x, y, floor)) return false;
        return !world.BodyBlockedAtPixel(x, y, z, BodyRadius, BodyHeight, 1f) && !world.HitsTree(x, y, BodyRadius, z);
    }

    /// <summary>Is the floor at that height under a point the ground itself, not the top of something placed?</summary>
    static bool GroundTop(IslandWorld world, float x, float y, int floor)
    {
        var (q, r) = Hex.FromPixel(x, y);
        return world.GroundAt(q, r, floor - 1) && !world.GroundAt(q, r, floor);
    }

    /// <summary>Moves it a step if the way is clear, also a little further on, so it turns before an edge instead of at it.</summary>
    bool Walk(IslandWorld world, float dx, float dy, float dist)
    {
        // A trunk ahead turns it round the side instead of stopping it (0.3.3).
        world.SteerAroundTrees(X, Y, BodyRadius, Z, dist + 7f, ref dx, ref dy);
        float nx = X + dx * dist, ny = Y + dy * dist;
        if (!CanStand(world, nx, ny, Z) || !CanStand(world, nx + dx * 7f, ny + dy * 7f, Z)) return false;
        if (world.WallBlocksMove(X, Y, nx, ny, Z, BodyRadius, BodyHeight)) return false;
        X = nx; Y = ny;
        Z = world.FloorBelowAtPixel(nx, ny, Z, 1f);
        return true;
    }

    // ---------------------------------------------------------------- spawning

    /// <summary>Open natural grass with ground all round it: no tree, nothing built or dug there.</summary>
    public static bool CanSpawnAt(IslandWorld world, int q, int r)
    {
        if (!world.IsGround(q, r) || world.GetTile(q, r) is not (TileKind.Grass or TileKind.GrassDark or TileKind.Flowers)) return false;
        if (world.ColumnTop(q, r) != world.NaturalHeight(q, r) || world.Edits.BlocksIn(q, r).Count > 0 || world.TreeAt(q, r) != null) return false;
        // Not in among what the players have built: a wild Spork does not turn up inside a pen or a house (0.2.4).
        if (world.Edits.WallCount > 0)
            for (int dq = -BuiltClear; dq <= BuiltClear; dq++)
                for (int dr = -BuiltClear; dr <= BuiltClear; dr++)
                    if (Hex.Distance(0, 0, dq, dr) <= BuiltClear && world.Edits.WallsFrom(q + dq, r + dr).Count > 0) return false;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!world.IsGround(q + dq, r + dr) || Math.Abs(world.ColumnTop(q + dq, r + dr) - world.ColumnTop(q, r)) > 1) return false;
        return true;
    }

    /// <summary>Host: a clump of one to three turns up out of a player's sight, if they have fewer than their share near them.</summary>
    internal static void TrySpawnNear(Mobs herd, IslandWorld world, in PlayerState p)
    {
        if (p.Mode != PlayerMode.Walking || herd.All.Count >= Mobs.MaxMobs) return;
        int near = 0;
        foreach (var m in herd.All)
            if (m.Kind == MobKind.Spork && (m.X - p.X) * (m.X - p.X) + (m.Y - p.Y) * (m.Y - p.Y) <= NearRange * NearRange) near++;
        if (near >= NearTarget) return;

        for (int attempt = 0; attempt < 6; attempt++)
        {
            float dx = herd.Range(-SpawnMax, SpawnMax), dy = herd.Range(-SpawnMax, SpawnMax);
            if (MathF.Abs(dx) < SpawnMinX && MathF.Abs(dy) < SpawnMinY) continue;
            var (q, r) = Hex.FromPixel(p.X + dx, p.Y + dy);
            if (!CanSpawnAt(world, q, r)) continue;
            // A clump of one to three: the first in that hex, the others in hexes beside it.
            int count = herd.Rng.Next(1, 4), start = herd.Rng.Next(6);
            Place(herd, world, q, r);
            for (int k = 0, placed = 1; k < 6 && placed < count; k++)
            {
                var (dq, dr) = Hex.Neighbors[(start + k) % 6];
                if (!CanSpawnAt(world, q + dq, r + dr)) continue;
                Place(herd, world, q + dq, r + dr);
                placed++;
            }
            return;
        }
    }

    static void Place(Mobs herd, IslandWorld world, int q, int r)
    {
        var (cx, cy) = Hex.Center(q, r);
        int id = herd.Add(MobKind.Spork, cx + herd.Range(-4f, 4f), cy + herd.Range(-3f, 3f), world.ColumnTop(q, r));
        if (herd.Find<Spork>(id) is { } spork && MaleById(id)) spork.SetMale(true);   // half are boars (0.3.3)
    }

    // ---------------------------------------------------------------- fighting

    internal override BlowResult TakeBlow(Mobs herd, ref Blow blow)
    {
        Health -= blow.Damage;
        if (Health <= 0)
        {
            if (!Baby)   // a baby leaves nothing
            {
                blow.World.Drops.Spawn(ItemId.RawSpam, 1, X, Y, Z + 0.4f, 4f);
                // and Spork Leather (Miller, 0.3.3): 0 to 2 from a sow, 1 to 3 from a boar
                int leather = Male ? herd.Rng.Next(1, 4) : herd.Rng.Next(0, 3);
                if (leather > 0) blow.World.Drops.Spawn(ItemId.SporkLeather, leather, X, Y, Z + 0.4f, 4f);
            }
            return BlowResult.Killed;
        }
        Hurt = 0f;
        var (awayX, awayY) = blow.Away;
        // Looking at the one who hit it (and not already running or mid-lunge): it gores them first.
        bool facing = Act is not (MobAct.Flee or MobAct.Strike)
            && -(FaceX * awayX + FaceY * awayY) >= MathF.Cos(CounterHalfAngle);
        bool boar = Male && !Baby;
        if (facing)
        {
            int counter = boar ? MaleCounterDamage : CounterDamage;
            blow.Counter += Baby ? counter / 2 : counter;
            blow.KnockX -= awayX; blow.KnockY -= awayY;
            Act = MobAct.Strike; ActTime = StrikeSeconds;
            FaceX = -awayX; FaceY = -awayY;
        }
        else
        {
            // A boar runs half as long, then comes back at them (0.3.3).
            Act = MobAct.Flee; ActTime = boar ? MaleFleeSeconds : FleeSeconds;
            FaceX = awayX; FaceY = awayY;
            Foe = boar ? blow.Player : 0;
        }
        return BlowResult.Hit;
    }

    // ---------------------------------------------------------------- wire and save

    const int BabyBit = 0x80, LoveBit = 0x40;
    const ushort MaleAux = 0x8000;

    /// <summary>A Spork is never up in the air: the spare 16 bits carry whether it is a boar and the game minutes until it may breed again (0.3.3).</summary>
    protected internal override ushort WireAux => (ushort)((Male ? MaleAux : 0) | (ushort)Math.Clamp((int)MathF.Ceiling(RestDays * 1440f), 0, 0x7FFF));

    protected internal override void ReadWireAux(ushort value)
    {
        Male = (value & MaleAux) != 0;
        RestDays = (value & 0x7FFF) / 1440f;
    }

    protected internal override int WireFlags => (Baby ? BabyBit : 0) | (Love > 0f ? LoveBit : 0);

    protected internal override void ReadWireFlags(int flags)
    {
        Baby = (flags & BabyBit) != 0;
        Love = (flags & LoveBit) != 0 ? 1f : 0f;
    }

    /// <summary>One Spork as a saved world keeps it: where it is, what it is doing, and whether it is a baby, in mating mode, or tame.</summary>
    internal void WriteSave(BinaryWriter w)
    {
        w.Write(X); w.Write(Y); w.Write(Z); w.Write(FaceX); w.Write(FaceY);
        w.Write((short)Health);
        // Running, lunging or standing over a root does not keep: it comes back at ease.
        w.Write((byte)(Act is MobAct.Wander or MobAct.Root ? Act : MobAct.Idle));
        w.Write(MathF.Max(ActTime, 0f)); w.Write((byte)Math.Clamp(WandersLeft, 0, 255));
        w.Write((byte)((Baby ? 1 : 0) | (Tame ? 2 : 0) | (Male ? 4 : 0)));
        w.Write(Love); w.Write(GrowAt);
        w.Write(BreedAt);   // layout 2 (0.3.3)
    }

    /// <summary>Reads what <see cref="WriteSave"/> wrote. Returns whether it makes a sound Spork.</summary>
    /// <param name="layout">1 for a world saved before boars (0.3.3): each comes back a boar or a sow at random, half and half (Miller).</param>
    internal bool ReadSave(BinaryReader r, int layout, Random rng)
    {
        X = r.ReadSingle(); Y = r.ReadSingle(); Z = r.ReadSingle(); FaceX = r.ReadSingle(); FaceY = r.ReadSingle(); Hurt = 99f;
        Health = r.ReadInt16(); Act = (MobAct)r.ReadByte(); ActTime = r.ReadSingle(); WandersLeft = r.ReadByte();
        int flags = r.ReadByte();
        Baby = (flags & 1) != 0; Tame = (flags & 2) != 0;
        Love = r.ReadSingle(); GrowAt = r.ReadDouble();
        if (layout >= 2) { Male = (flags & 4) != 0; BreedAt = r.ReadDouble(); }
        else { Male = rng.Next(2) == 0; if (Male && !Baby) Health = Health * MaleHealth / MaxHealth; }
        bool sound = !float.IsNaN(X) && !float.IsNaN(Y) && !float.IsNaN(Z) && Health > 0 && Act is MobAct.Idle or MobAct.Wander or MobAct.Root;
        if (!(MathF.Abs(FaceX) + MathF.Abs(FaceY) > 0.01f)) { FaceX = 0; FaceY = 1; }
        return sound;
    }
}
