using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Client;

/// <summary>
/// Test aids: ready-made scenes set up around the spawn point when the game
/// is started with --demo-walls, --demo-torches, --demo-cave, --demo-coast
/// or --drops. They exist so a screenshot or a scripted run can show one
/// feature without playing up to it. None of this runs in a normal game.
/// </summary>
public sealed class DemoScenes
{
    readonly HostSim _host;
    (int Q, int R, int Level)? _plug;

    DemoScenes(HostSim host) => _host = host;

    /// <summary>Sets up whatever scenes the options ask for. Call once, right after the host's own player is added.</summary>
    public static DemoScenes Start(HostSim host, LaunchOptions options)
    {
        var demo = new DemoScenes(host);
        if (options.DemoCoast > 0) demo.Coast(options.DemoCoast);
        if (options.DemoIsland != null) demo.ToIsland(options.DemoIsland);
        if (options.DemoCave != null) demo.Cave(options.DemoCave, options.DemoGravel);
        if (options.DemoTorches) demo.Torches();
        if (options.DemoWoods) demo.Woods();
        if (options.DemoWalls && options.DemoWallsEast) demo.EastWalls();
        else if (options.DemoWalls) demo.Walls(options.DemoWallsOn);
        if (options.DemoFences) demo.Fences();
        if (options.DemoFloor) demo.Floor(options.DemoFloorMode == "void", options.DemoFloorMode is "roof" or "under", options.DemoFloorMode == "under", options.DemoFloorMode is "corner" or "parapet", options.DemoFloorMode == "parapet");
        if (options.DemoStairs && options.DemoStairsMode is { } wm && wm.StartsWith("wall")) demo.WallStairs(wm == "wall-on", wm == "wall-roof", wm == "wall-kinds");
        else if (options.DemoStairs) demo.Stairs(options.DemoStairsMode is "on" or "railed-on", options.DemoStairsMode?.StartsWith("railed") == true);
        if (options.DemoDoors != null) { demo.FarHinges = options.DemoDoors.Contains("-far"); demo.DoorsRoofed = options.DemoDoors.Contains("-roof"); demo.EastDoors = options.DemoDoors.Contains("east"); string dm = options.DemoDoors.Replace("-far", "").Replace("-roof", "").Replace("east-", "").Replace("east", ""); demo.Doors(dm is "open" or "back", dm == "back"); }
        if (options.DemoHouse != null) demo.House(options.DemoHouse);
        if (options.DemoPlatforms && options.DemoRoom) demo.Room();
        else if (options.DemoPlatforms) demo.Platforms(options.DemoUnderDeck, options.DemoRoof);
        if (options.DemoCot != null) demo.Cots(options.DemoCot == "asleep");
        if (options.DemoStone == "pillar") demo.PillarInFront();
        else if (options.DemoStone == "oath") demo.Oathstone();
        else if (options.DemoStone == "basalt") demo.Basalt();
        else if (options.DemoStone != null) demo.Stone(options.DemoStone != "cold", options.DemoStone == "marble");
        if (options.DemoGrub != null) demo.Grub(options.DemoGrub);
        if (options.StartDrops > 0) demo.Drops(options.StartDrops);
        return demo;
    }

    /// <summary>Call before each host tick: three seconds in, the stone holding the demo gravel up is taken away.</summary>
    public void Tick(double now)
    {
        if (_plug is not { } plug || now <= 3) return;
        _plug = null;
        _host.ApplyEdit(new EditOp(EditKind.DigGround, plug.Q, plug.R, Level: plug.Level));
    }

    IslandWorld World => _host.World;

    /// <summary>Stand on the starting island's coast facing its Nth neighbour island.</summary>
    void Coast(int neighbour)
    {
        if (World.StartNeighbours.Count == 0) return;
        var spawn = _host.States[HostSim.HostId];
        // Walk from the middle toward that neighbour and stop two hexes short of the sky.
        var to = World.StartNeighbours[Math.Min(neighbour, World.StartNeighbours.Count) - 1];
        var from = World.StartIsland;
        float dx = to.CenterX - from.CenterX, dy = to.CenterY - from.CenterY, len = MathF.Sqrt(dx * dx + dy * dy);
        float last = 0;
        for (float t = 0; t < len; t += 0.25f)
        {
            var (hq, hr) = Hex.FromPixel((from.CenterX + dx / len * t) * IslandWorld.UnitSize, (from.CenterY + dy / len * t) * IslandWorld.UnitSize);
            if (World.IslandAtTile(hq, hr) == from) last = t;
        }
        last -= 2.5f;
        spawn.X = (from.CenterX + dx / len * last) * IslandWorld.UnitSize;
        spawn.Y = (from.CenterY + dy / len * last) * IslandWorld.UnitSize;
        int ground = World.FloorBelowAtPixel(spawn.X, spawn.Y, 10f);
        if (ground != IslandWorld.NoGround) spawn.Z = ground;
        _host.SetState(HostSim.HostId, spawn);
    }

    /// <summary>
    /// Start in the middle of the nearest island of a biome ("rocky", "meadows") or size ("small" to "huge"), or both
    /// ("rocky-large"), standing on its ground (0.3.3).
    /// </summary>
    void ToIsland(string what)
    {
        var parts = new System.Collections.Generic.List<string>(what.ToLowerInvariant().Split((char)45));
        Biome? biome = parts.Contains("rocky") ? Biome.Rocky : parts.Contains("woodlands") ? Biome.Woodlands : parts.Contains("meadows") ? Biome.SkyMeadows : null;
        IslandSize? size = null;
        foreach (var s in Enum.GetValues<IslandSize>()) if (parts.Contains(s.ToString().ToLowerInvariant())) size = s;
        Island? best = null;
        float bestD = float.MaxValue;
        const int far = 14;   // cells of sky each way
        for (int cy = -far; cy <= far; cy++)
            for (int cx = -far; cx <= far; cx++)
            foreach (var i in World.IslandsAround(cx, cy))
            {
                if (i == World.StartIsland) continue;
                if (biome != null && i.Biome != biome || size != null && i.Size != size) continue;
                float d = MathF.Abs(i.CenterX) + MathF.Abs(i.CenterY);
                if (d < bestD) { bestD = d; best = i; }
            }
        if (best is not { } island) { Console.WriteLine($"demo-island: no {what} island near"); return; }
        var spawn = _host.States[HostSim.HostId];
        spawn.X = island.CenterX * IslandWorld.UnitSize;
        spawn.Y = island.CenterY * IslandWorld.UnitSize;
        int ground = World.FloorBelowAtPixel(spawn.X, spawn.Y, 20f);
        if (ground != IslandWorld.NoGround) spawn.Z = ground;
        _host.SetState(HostSim.HostId, spawn);
        Console.WriteLine($"demo-island: {island.Size} {island.Biome} r={island.Radius:0}");
    }

    /// <summary>Start at the bottom of a dug shaft: "tunnel" has one leading east, "shaft" is closed in; "trench" and "pit" are open to the sky. Gravel can hang overhead.</summary>
    void Cave(string kind, int gravel)
    {
        var (sq, sr) = World.SpawnTile;
        var spawn = _host.States[HostSim.HostId];
        void Cell(int q, int r, int level, TileKind fill = TileKind.Sky) => _host.ApplyEdit(fill == TileKind.Sky
            ? new EditOp(EditKind.DigGround, q, r, Level: level)
            : new EditOp(EditKind.FillGround, q, r, Data: (byte)fill, Level: level));
        if (kind == "trench")
        {
            // An open trench two deep with a side branch, sky overhead: a hole, but not underground.
            int top = World.NaturalHeight(sq, sr);
            for (int i = -3; i <= 3; i++)
                for (int down = 1; down <= 2; down++) Cell(sq + i, sr, top - down);
            for (int i = 1; i <= 2; i++)
                for (int down = 1; down <= 2; down++) Cell(sq + 1, sr - i, top - down);
            spawn.Z = top - 2;
            _host.SetState(HostSim.HostId, spawn);
            return;
        }
        if (kind == "pit")
        {
            // A wide open pit, deeper toward the middle, with the player by its camera-side wall.
            int top = World.NaturalHeight(sq, sr);
            for (int q = sq - 4; q <= sq + 4; q++)
                for (int r = sr - 4; r <= sr + 4; r++)
                {
                    int d = Hex.Distance(q, r, sq, sr);
                    if (d > 3) continue;
                    int h = World.NaturalHeight(q, r);   // read before digging: it follows the digging
                    for (int down = 1; down <= (d <= 1 ? 4 : 3); down++) Cell(q, r, h - down);
                }
            (spawn.X, spawn.Y) = Hex.Center(sq, sr + 3);
            spawn.Z = top - 3;
            _host.SetState(HostSim.HostId, spawn);
            return;
        }
        if (kind == "bottom")
        {
            // Down to the island's Aetherroot bottom, a short tunnel there, and a hole through its floor into the
            // sky beneath: the space under the island must not count as underground (0.2.4).
            int top = World.NaturalHeight(sq, sr);
            int lo = int.MinValue;   // the tunnel runs one over the highest bottom of its columns, so it has a floor
            for (int i = 0; i <= 3; i++) lo = Math.Max(lo, World.GroundSpan(sq + i, sr).Lo);
            for (int level = top - 1; level > lo; level--) Cell(sq, sr, level);
            for (int i = 1; i <= 3; i++) { Cell(sq + i, sr, lo + 1); Cell(sq + i, sr, lo + 2); }
            for (int level = lo + 1; level >= World.GroundSpan(sq + 3, sr).Lo; level--) Cell(sq + 3, sr, level);
            spawn.Z = lo + 1;
            (spawn.X, spawn.Y) = Hex.Center(sq + 1, sr);
            _host.SetState(HostSim.HostId, spawn);
            return;
        }
        if (kind.StartsWith("room"))
        {
            // A cave room for the 0.4 sight view: three hexes across and three high, a tunnel out of it to the
            // north and one to the south, a pillar in the room, a step up at its south side and a ledge at its north.
            const int f = -6;
            for (int q = sq - 4; q <= sq + 4; q++)
                for (int r = sr - 4; r <= sr + 4; r++)
                {
                    int d = Hex.Distance(q, r, sq, sr);
                    if (d > 3) continue;
                    for (int up = 0; up < (d <= 2 ? 3 : 2); up++) Cell(q, r, f + up);
                }
            for (int i = 4; i <= 7; i++) for (int up = 0; up < 2; up++) { Cell(sq, sr - i, f + up); Cell(sq, sr + i, f + up); }
            Cell(sq + 5, sr + 6, f); Cell(sq + 5, sr + 6, f + 1);   // nothing leads to this one: it must stay unseen
            for (int up = 0; up < 3; up++) Cell(sq + 1, sr + 1, f + up, TileKind.Stone);     // the pillar, in front
            Cell(sq - 1, sr + 2, f, TileKind.Stone); Cell(sq, sr + 2, f, TileKind.Stone);   // the step, in front
            Cell(sq - 1, sr - 2, f, TileKind.Stone); Cell(sq, sr - 3, f, TileKind.Stone); Cell(sq - 1, sr - 2, f + 1, TileKind.Stone);   // the ledge, behind
            spawn.Z = f;
            if (kind == "room-south") (spawn.X, spawn.Y) = (Hex.Center(sq - 2, sr + 3).X, Hex.Center(sq - 2, sr + 3).Y + 6f);   // pressed against the south wall
            if (kind == "room-tunnel") (spawn.X, spawn.Y) = Hex.Center(sq, sr - 6);
            _host.SetState(HostSim.HostId, spawn);
            return;
        }
        const int floor = -5;
        for (int level = -1; level >= floor; level--) Cell(sq, sr, level);
        if (kind == "tunnel")
        {
            for (int i = 1; i <= 3; i++) { Cell(sq + i, sr, floor); Cell(sq + i, sr, floor + 1); }
            Cell(sq + 2, sr - 1, floor); Cell(sq + 2, sr - 1, floor + 1);
        }
        if (gravel > 0)
        {
            Cell(sq, sr, floor + 2, TileKind.Stone);
            for (int i = 0; i < gravel; i++) Cell(sq, sr, floor + 3 + i, TileKind.Gravel);
            _plug = (sq, sr, floor + 2);
        }
        spawn.Z = floor;
        if (kind == "tunnel" && gravel == 0) (spawn.X, spawn.Y) = Hex.Center(sq + 2, sr);
        _host.SetState(HostSim.HostId, spawn);
    }

    /// <summary>Every building piece in oak, maple and pine (0.4.4), one set beside the next, south of the start.</summary>
    void Woods()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int up = 0) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up));
        void Wall(int q, int r, int line, WallKind kind, int up = 0)
        {
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, line);
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(WorldEdits.WallData(hd) | (int)kind << 2), Level: lv + up));
        }
        void Hang(int q, int r, int line, DoorKind kind)
        {
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, line);
            _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, hq, hr, Data: new Door(hq, hr, (byte)hd, lv, false, 0, kind).PlaceData, Level: lv));
        }
        for (int w = 0; w < 3; w++)
        {
            var wood = (Wood)w;
            var made = BuildMaterial.Of(wood);
            int q = sq - 9 + w * 7, r = sr + 12 - (w * 7) / 2;   // each set a little east of the last, on the same row of the screen
            var (log, beam, post) = w == 0 ? (BlockKind.OakLog, BlockKind.OakBeam, BlockKind.OakPost) : w == 1 ? (BlockKind.MapleLog, BlockKind.MapleBeam, BlockKind.OakPost) : (BlockKind.PineLog, BlockKind.PineBeam, BlockKind.OakPost);
            var (wall, fence) = w == 0 ? (WallKind.OakWall, WallKind.OakFence) : w == 1 ? (WallKind.MapleWall, WallKind.MapleFence) : (WallKind.PineWall, WallKind.PineFence);
            var platform = w == 0 ? BlockCatalog.OakPlatform : w == 1 ? BlockCatalog.MaplePlatform : BlockCatalog.PinePlatform;
            var stairs = w == 0 ? BlockCatalog.OakStairs : w == 1 ? BlockCatalog.MapleStairs : BlockCatalog.PineStairs;
            var railed = w == 0 ? BlockCatalog.OakRailStairs : w == 1 ? BlockCatalog.MapleRailStairs : BlockCatalog.PineRailStairs;
            // A wall two high running east with a door in it, then a fence with a gate.
            for (int up = 0; up < 2; up++) { Wall(q, r, Hex.East, wall, up); Wall(q + 2, r - 1, Hex.West, wall, up); }
            _host.ApplyEdit(new EditOp(EditKind.PlaceWallStairs, q, r - 1, Data: (byte)(0 | 4 | w << 4), Level: lv));
            for (int up = 0; up < 2; up++) Wall(q, r - 1, 0, wall, up);
            Hang(q + 2, r - 1, Hex.East, (DoorKind)(w * 2));
            Wall(q + 4, r - 2, Hex.West, wall); Wall(q + 4, r - 2, Hex.West, wall, 1);
            Wall(q, r + 2, Hex.East, fence); Wall(q + 2, r + 1, Hex.West, fence);
            Hang(q + 2, r + 1, Hex.East, (DoorKind)(w * 2 + 1));
            // A log, a beam and a post; a platform on the post and a low one beside it.
            Put(q - 1, r + 3, log); Put(q, r + 3, beam); Put(q + 1, r + 3, post);
            Put(q + 1, r + 3, platform.Kind, 2); Put(q + 2, r + 2, platform.Low);
            // A stair block and a railed one.
            Put(q + 3, r + 2, stairs.Turned(0)); Put(q + 4, r + 1, railed.Turned(1));
            // Floor: two tiles of Floor B and one of Floor A.
            foreach (var (fq, fr, shape) in new[] { (q + 1, r + 4, FloorShape.Kite), (q + 2, r + 4, FloorShape.Kite), (q + 3, r + 3, FloorShape.Triangle), (q + 2, r + 3, FloorShape.Kite) })
                _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, fq, fr, Peer: WorldEdits.FloorPeer(made, shape), Data: WorldEdits.WholeFloor, Level: World.NaturalHeight(fq, fr)));
        }
    }

    /// <summary>A log with a sconce on each side, a two-beam post with sconces up high and a torch on top, and one on the ground.</summary>
    void Torches()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int up = 0) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up));
        Put(sq + 3, sr - 1, BlockKind.OakLog);
        for (int i = 0; i < 6; i++) Put(sq + 3 + Hex.Neighbors[i].Dq, sr - 1 + Hex.Neighbors[i].Dr, BlockKindExtensions.SideTorch((i + 3) % 6));
        Put(sq - 3, sr + 1, BlockKind.OakBeam);
        Put(sq - 3, sr + 1, BlockKind.OakBeam, 1);
        Put(sq - 3, sr + 1, BlockKind.Torch, 2);
        Put(sq - 4, sr + 2, BlockKindExtensions.SideTorch(1), 1);
        Put(sq - 2, sr + 1, BlockKindExtensions.SideTorch(3), 1);
        Put(sq, sr + 2, BlockKind.Torch);
    }

    /// <summary>A room round the start: four walls two storeys high, a post with a sconce at each corner, a platform roof.</summary>
    void Room()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int up = 0) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up));
        void Wall(int q, int r, int dir, int up)
        {
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv + up));
        }
        const int w = 3, d = 2;
        for (int up = 0; up < 2; up++)
        {
            foreach (int q in new[] { sq - w, sq + w })
                foreach (int r in new[] { sr - d, sr + d }) Put(q, r, BlockKind.OakBeam, up);
            for (int q = sq - w; q < sq + w; q++) { Wall(q, sr - d, 0, up); Wall(q, sr + d, 0, up); }
            for (int r = sr - d; r < sr + d; r++) { Wall(sq - w, r, 5, up); Wall(sq + w, r, 5, up); }
        }
        for (int q = sq - w; q <= sq + w; q++)
            for (int r = sr - d; r <= sr + d; r++) Put(q, r, BlockKind.OakPlatform, 2);
        // Torches hung on the posts, in the posts' own cells: front sides, and rear ones that show only their flame.
        Put(sq - w, sr + d, BlockKindExtensions.TorchOn(4), 1);
        foreach (int face in new[] { 4, 2 }) Put(sq - w, sr - d, BlockKindExtensions.TorchOn(face), 1);
        foreach (int face in new[] { 0, 4, 1 }) Put(sq + w, sr - d, BlockKindExtensions.TorchOn(face), 1);
        Put(sq + w, sr - d, BlockKindExtensions.TorchOn(0));
        Put(sq + 1, sr + 1, BlockKind.Torch);
        Put(sq - 1, sr - 1, BlockKind.Torch);
        // A beam standing on a platform outside, with torches on it: they light the platform under it.
        Put(sq + w + 3, sr, BlockKind.OakPlatform); Put(sq + w + 3, sr, BlockKind.OakBeam); Put(sq + w + 3, sr, BlockKind.OakBeam, 1);
        Put(sq + w + 4, sr, BlockKind.OakPlatform); Put(sq + w + 3, sr + 1, BlockKind.OakPlatform);
        Put(sq + w + 3, sr, BlockKindExtensions.TorchOn(5)); Put(sq + w + 3, sr, BlockKindExtensions.TorchOn(0), 1);
        // And one standing on bare ground, two high, with a torch only on the upper beam.
        Put(sq + w + 5, sr - 1, BlockKind.OakBeam); Put(sq + w + 5, sr - 1, BlockKind.OakBeam, 1);
        Put(sq + w + 5, sr - 1, BlockKindExtensions.TorchOn(4), 1);
    }

    /// <summary>Oak Platforms: two laid on the ground, a raised deck on a post, and some in the pack to place.</summary>
    /// <summary>
    /// A two-storey house for the interior view (0.4): a ring of walls two levels high round a boarded floor, a second
    /// storey the same on a floor of platforms, a platform roof, a door to the south, a cot and a torch downstairs and
    /// a workbench upstairs. The ground under it is levelled first.
    /// </summary>
    void House(string where)
    {
        // "beam-north4" and the like: the same house with a stack of Maple Beams at each of its six corners (0.5).
        bool beams = where.StartsWith("beam-");
        if (beams) where = where[5..];
        // "tall-...": built right up to the height limit, a floor every other level (Miller's tower, 0.5).
        bool tall = where.StartsWith("tall-");
        if (tall) where = where[5..];
        bool tower = where.StartsWith("tower");   // taller storeys, with wall stairs up the back wall to a second floor
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        int high = tall ? IslandWorld.MaxLevel - lv : 4;
        int flat = where.StartsWith("away") ? 13 : where.StartsWith("north") || where.StartsWith("nw") ? 8 : 5;   // level ground out to where you stand
        for (int q = sq - flat - 1; q <= sq + flat + 1; q++)
            for (int r = sr - flat - 1; r <= sr + flat + 1; r++)
            {
                if (Hex.Distance(q, r, sq, sr) > flat) continue;
                int h = World.NaturalHeight(q, r);
                for (int level = h - 1; level >= lv; level--) _host.ApplyEdit(new EditOp(EditKind.DigGround, q, r, Level: level));
                for (int level = h; level < lv; level++) _host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: level));
            }
        void Put(int q, int r, BlockKind kind, int up = 0) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up));
        var ring = new List<(int Q, int R)>();
        {
            int q = sq + Hex.Neighbors[4].Dq * 2, r = sr + Hex.Neighbors[4].Dr * 2;
            for (int side = 0; side < 6; side++)
                for (int step = 0; step < 2; step++) { ring.Add((q, r)); q += Hex.Neighbors[side].Dq; r += Hex.Neighbors[side].Dr; }
        }
        for (int i = 0; i < ring.Count; i++)
        {
            var (q, r) = ring[i];
            var (nq, nr) = ring[(i + 1) % ring.Count];
            int dir = Array.IndexOf(Hex.Neighbors, (nq - q, nr - r));
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, dir);
            bool door = (q, r) == (sq, sr + 2) || (nq, nr) == (sq, sr + 2);   // the two sections that meet at the south corner: one is the door
            for (int up = 0; up < (tower ? 6 : high); up++)
            {
                if (door && dir == Array.IndexOf(Hex.Neighbors, (sq - q, sr + 2 - r)) && up < 2) { if (up == 0) _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, hq, hr, Data: (byte)hd, Level: lv)); continue; }
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv + up));
            }
        }
        for (int q = sq - 2; q <= sq + 2; q++)
            for (int r = sr - 2; r <= sr + 2; r++)
            {
                if (Hex.Distance(q, r, sq, sr) > 2) continue;
                _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q, r, Data: WorldEdits.WholeFloor, Level: lv));
                if (tower) { if (Hex.Distance(q, r, ring[9].Q, ring[9].R) > 1) Put(q, r, BlockKind.OakPlatform, 4); if (where == "tower-landing" && (q, r) == ring[10]) Put(q, r, BlockKind.OakPlatform, 2); continue; }
                for (int up = 2; up < high; up += 2) Put(q, r, BlockKind.OakPlatform, up);
                if (!tall) Put(q, r, BlockKind.OakPlatform, 4);
            }
        if (tower)
            for (int i = 9; i >= 8; i--)
            {
                // Two flights up the inside of the back left wall, from the west corner to the north one.
                var (q, r) = ring[i];
                var (nq, nr) = ring[i + 1];
                var (hq, hr, hd) = WorldEdits.WallHome(q, r, Array.IndexOf(Hex.Neighbors, (nq - q, nr - r)));
                var (ax, ay) = Hex.Center(hq, hr);
                var (bx, by) = Hex.Center(hq + Hex.Neighbors[hd].Dq, hr + Hex.Neighbors[hd].Dr);
                var (cx, cy) = Hex.Center(sq, sr);
                bool left = (cx - ax) * (by - ay) - (cy - ay) * (bx - ax) > 0;
                bool up = (hq, hr) != (q, r);   // climbing toward ring[i]
                _host.ApplyEdit(new EditOp(EditKind.PlaceWallStairs, hq, hr, Data: (byte)(hd | (up ? 4 : 0) | (left ? 8 : 0)), Level: lv + (i == 9 ? 0 : 1) + (where == "tower-landing" ? 2 : 0)));
            }
        if (beams)
            for (int i = 0; i < ring.Count; i += 2)
                for (int up = 0; up < high; up++) Put(ring[i].Q, ring[i].R, BlockKind.MapleBeam, up);
        Put(sq - 1, sr, BlockKind.SimpleCot0);
        Put(sq + 1, sr - 1, BlockKind.Torch);
        Put(sq + 1, sr + 1, BlockKind.OakBeam); Put(sq + 1, sr + 1, BlockKind.OakBeam, 1);   // a post holding the upper floor, in front of where you stand
        Put(sq - 1, sr, BlockKind.Workbench0, 2);
        Put(sq + 1, sr - 1, BlockKind.Torch, 2);
        // A shed off to the east, apart from the house: its own structure.
        Put(sq + 5, sr - 1, BlockKind.OakLog); Put(sq + 5, sr - 1, BlockKind.OakLog, 1); Put(sq + 5, sr - 1, BlockKind.OakPlatform, 2);
        var spawn = _host.States[HostSim.HostId];
        var (dq, dr, up2) = where switch
        {
            "upstairs" => (0, 0, 2), "roof" => (0, 0, 4), "behind" => (0, -3, 0), "front" => (0, 4, 0), "beside" => (4, -2, 0), "door" => (0, 2, 0), _ => (0, 0, 0),
        };
        // "north4", "nw5": that many tiles away to the north or the north west, so the house stands in front of you (0.5).
        if (where.StartsWith("north") && int.TryParse(where[5..], out int far)) (dq, dr) = (0, -far);
        if (where.StartsWith("nw") && int.TryParse(where[2..], out far)) (dq, dr) = (-far, 0);
        // "away4_9": four tiles west and nine north, so the house stands to the south east near the bottom of the view.
        if (where.StartsWith("away") && where[4..].Split('_') is [var aw, var an] && int.TryParse(aw, out int west) && int.TryParse(an, out int north)) (dq, dr) = (-west, -north);
        (spawn.X, spawn.Y) = Hex.Center(sq + dq, sr + dr);
        spawn.Z = lv + up2;
        if (tower)
        {
            var (ax, ay) = Hex.Center(ring[9].Q, ring[9].R);
            var (bx, by) = Hex.Center(ring[8].Q, ring[8].R);
            var (cx, cy) = Hex.Center(sq, sr);
            float t = 0.8f;
            spawn.X = ax + (bx - ax) * t; spawn.Y = ay + (by - ay) * t;
            float len = MathF.Sqrt((cx - spawn.X) * (cx - spawn.X) + (cy - spawn.Y) * (cy - spawn.Y));
            spawn.X += (cx - spawn.X) / len * 4f; spawn.Y += (cy - spawn.Y) / len * 4f;
            spawn.Z = lv + 1 + t + (where == "tower-landing" ? 2 : 0);
        }
        _host.SetState(HostSim.HostId, spawn);
    }

    void Platforms(bool under, bool roof)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int up = 0) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up));
        Put(sq + 2, sr, BlockKind.OakPlatform);
        Put(sq + 3, sr, BlockKind.OakPlatform);
        // A post two logs high with a deck across its top and out to three sides.
        Put(sq - 2, sr + 1, BlockKind.OakLog);
        Put(sq - 2, sr + 1, BlockKind.OakLog, 1);
        Put(sq - 2, sr + 1, BlockKind.OakPlatform, 2);
        Put(sq - 3, sr + 1, BlockKind.OakPlatform, 2);
        Put(sq - 2, sr + 2, BlockKind.OakPlatform, 2);
        Put(sq - 1, sr + 1, BlockKind.OakPlatform, 2);
        if (under) { Put(sq, sr, BlockKind.OakPlatform, 2); Put(sq + 1, sr - 1, BlockKind.OakPlatform, 2); }
        if (under)
        {
            // A two-storey wall between two posts right in front of where you stand: the indoor lens clears a view through it.
            foreach (int dq in new[] { -1, 3 })
                for (int up = 0; up < 2; up++) Put(sq + dq, sr + 2, BlockKind.OakBeam, up);
            for (int i = 0; i < 4; i++)
                for (int up = 0; up < 2; up++)
                {
                    var (hq, hr, hd) = WorldEdits.WallHome(sq - 1 + i, sr + 2, 0);
                    _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv + up));
                }
            // Torches in front of you too: one standing, one hung on a post. The lens leaves them out with the rest.
            Put(sq, sr + 1, BlockKind.Torch);
            Put(sq + 1, sr + 1, BlockKind.OakBeam);
            Put(sq + 1, sr, BlockKindExtensions.SideTorch(5));
            // And one behind you, which stays.
            Put(sq, sr - 1, BlockKind.Torch);
        }
        if (roof)
        {
            // A roofed room: posts two high with a sconce on each, a platform roof right across, a torch standing inside.
            foreach (var (dq, dr) in new[] { (4, -3), (7, -3), (4, 0), (7, -5) })
            {
                Put(sq + dq, sr + dr, BlockKind.OakBeam); Put(sq + dq, sr + dr, BlockKind.OakBeam, 1);
                Put(sq + dq, sr + dr + 1, BlockKindExtensions.SideTorch(2), 1);   // hung on the post to its north
            }
            for (int dq = 3; dq <= 8; dq++)
                for (int dr = -6; dr <= 1; dr++)
                    if (dq + dr >= 0 && dq + dr <= 5) Put(sq + dq, sr + dr, BlockKind.OakPlatform, 2);
            Put(sq + 5, sr - 2, BlockKind.Torch);
        }
        // Walls under the deck, two storeys of them: the deck lies over their tops.
        foreach (int dir in new[] { 0, 3, 5 })
            for (int up = 0; up < 2; up++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(sq - 2, sr + 1, dir);
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv + up));
            }
        // One beam with a platform level with its top beside it: a step.
        Put(sq + 1, sr + 2, BlockKind.OakBeam);
        Put(sq + 2, sr + 2, BlockKind.OakPlatform, 1);
        // A log built on a platform, a torch on another, and a platform laid in round the beam's foot.
        Put(sq + 2, sr, BlockKind.OakLog);
        Put(sq + 3, sr, BlockKind.Torch);
        Put(sq + 1, sr + 2, BlockKind.OakPlatform);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakPlatform, 6);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakPlanks, 14);
    }

    /// <summary>A few beams, logs and walls in every direction, some two storeys high.</summary>
    /// <summary>
    /// Walls running due east (0.3): an oak wall two sections long from a beam behind you, two storeys high; a fence,
    /// a window frame and a stone wall in front; and an oak wall joining an east run to one running south-east.
    /// </summary>
    void EastWalls()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Wall(int q, int r, int line, WallKind kind = WallKind.OakWall, int up = 0)
        {
            var (hq, hr, hd) = WorldEdits.WallHome(q, r, line);
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(WorldEdits.WallData(hd) | (int)kind << 2), Level: lv + up));
        }
        // Since 0.3.1 a section is a half: out from a centre to the middle of the edge beyond. Two make the 0.3.0 length.
        void Whole(int q, int r, WallKind kind = WallKind.OakWall, int up = 0) { Wall(q, r, Hex.East, kind, up); Wall(q + 2, r - 1, Hex.West, kind, up); }
        _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq - 2, sr - 1, Data: (byte)BlockKind.OakBeam, Level: lv));
        for (int up = 0; up < 2; up++)
            for (int i = 0; i < 2; i++) Whole(sq - 2 + 2 * i, sr - 1 - i, up: up);
        Whole(sq - 3, sr + 3, WallKind.OakFence);
        Whole(sq - 1, sr + 2, WallKind.OakFence);
        Whole(sq + 1, sr + 1, WallKind.WoodWindowFrame);
        Wall(sq + 3, sr, Hex.East, WallKind.StoneWall);   // a single half, centre to edge
        Wall(sq + 7, sr - 2, Hex.West, WallKind.StoneWall);   // and one in from an edge to the centre two columns on
        // A corner: due east, then on south-east.
        Whole(sq + 3, sr - 3);
        Wall(sq + 5, sr - 4, 0);
        Wall(sq + 6, sr - 4, 0);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWall, 10);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakFence, 4);
    }

    void Walls(bool onTop = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Do(EditKind kind, int q, int r, int data, int up = 0)
        {
            var (hq, hr, hd) = kind == EditKind.PlaceWall ? WorldEdits.WallHome(q, r, data) : (q, r, data);
            _host.ApplyEdit(new EditOp(kind, hq, hr, Data: (byte)hd, Level: lv + up));
        }
        Do(EditKind.PlaceBlock, sq + 2, sr - 1, (int)BlockKind.OakBeam);
        Do(EditKind.PlaceBlock, sq + 5, sr - 1, (int)BlockKind.OakBeam);
        Do(EditKind.PlaceBlock, sq, sr + 1, (int)BlockKind.OakLog);
        for (int i = 0; i < 3; i++) Do(EditKind.PlaceWall, sq + 2 + i, sr - 1, 0);          // beam to beam, south-east
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq + 2 - i, sr - 1 + i, 4);      // beam to log, south-west
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq + 5, sr - 1 + i, 5);          // beam to an empty tile, south
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq - 4 + i, sr - 1, 0);          // empty tile to empty tile
        Do(EditKind.PlaceBlock, sq - 2, sr + 2, (int)BlockKind.OakBeam);
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq - 2, sr + 2 - i, 2);          // beam, north to an empty tile (seen end on)
        // A second storey on some of them, to check that the higher wall draws over the lower one.
        Do(EditKind.PlaceBlock, sq + 2, sr - 1, (int)BlockKind.OakBeam, 1);
        Do(EditKind.PlaceBlock, sq, sr + 1, (int)BlockKind.OakLog, 1);
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq + 2 - i, sr - 1 + i, 4, 1);
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq - 4 + i, sr - 1, 0, 1);
        for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sq + 5, sr - 1 + i, 5, 1);
        if (onTop)
        {
            // Standing on the middle of the beam-to-beam wall.
            var st = _host.States[HostSim.HostId];
            var (ax, ay) = Hex.Center(sq + 3, sr - 1);
            var (bx, by) = Hex.Center(sq + 4, sr - 1);
            (st.X, st.Y, st.Z) = ((ax + bx) / 2, (ay + by) / 2, lv + 1);
            _host.SetState(HostSim.HostId, st);
        }
    }

    /// <summary>
    /// Oak Doors in two-high walls, one along each of the three wall directions; with open, the
    /// second and third stand open, one to each side. Three more doors and planks in the bag.
    /// </summary>
    /// <summary>Test aid (--demo-doors=back-far, open-far): hinge the demo doors at their far end.</summary>
    bool FarHinges;
    /// <summary>Test aid (--demo-doors=...-roof): a deck over the first run of walls, so they sort as walls under a platform do.</summary>
    bool DoorsRoofed;
    /// <summary>Test aid (--demo-doors=east, east-open): doors and a gate on due east-west lines instead (0.3.1).</summary>
    bool EastDoors;
    void Doors(bool open, bool back = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Run(int q, int r, int dir, int steps, int doorAt, int swing, bool fence = false, int doorAt2 = -1)
        {
            for (int i = 0; i < steps; i++)
            {
                var (cq, cr, cd) = Hex.RunSection(q, r, dir, i);
                var (hq, hr, hd) = WorldEdits.WallHome(cq, cr, cd);
                if (i != doorAt && i != doorAt2)
                {
                    for (int up = 0; up < (fence ? 1 : Door.Height); up++)
                    {
                        if (fence) { _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(WorldEdits.WallData(hd) | (int)WallKind.OakFence << 2), Level: lv)); continue; }
                        // A Wood Window Frame upstairs beside each door, and one downstairs at the start of each run.
                        bool window = (up == 1 && i == doorAt + 1) || (up == 0 && i == 0);
                        _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(WorldEdits.WallData(hd) | (window ? (int)WallKind.WoodWindowFrame << 2 : 0)), Level: lv + up));
                    }
                    continue;
                }
                var door = new Door(hq, hr, (byte)hd, lv, FarHinges, (sbyte)swing, fence ? DoorKind.OakFenceGate : DoorKind.OakDoor);
                _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, hq, hr, Data: door.PlaceData, Level: lv));
                if (swing != 0) _host.ApplyEdit(new EditOp(EditKind.SetDoor, hq, hr, Data: door.SwingData, Level: lv));
            }
        }
        if (DoorsRoofed)
            for (int i = 0; i <= 5; i++)
                for (int back2 = 0; back2 < 2; back2++)
                    _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq - 3 + i, sr - 2 - back2, Data: (byte)BlockKind.OakPlatform, Level: lv + 2));
        int way = back ? -1 : 1;                               // --demo-doors=back: every door open the other way, away from the camera
        if (EastDoors)
        {
            Run(sq - 5, sr + 1, Hex.East, 6, 2, open ? -way : 0, doorAt2: 3);         // in front of you, due east-west, face on to the camera: an east and a west half
            Run(sq - 3, sr - 2, Hex.East, 6, 3, open ? way : 0, fence: true);         // behind you, a fence with a gate
            Run(sq + 3, sr - 1, 1, 3, 1, open ? way : 0);                             // to the right, one along a hex axis to compare
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakDoor, 3);
            return;
        }
        Run(sq - 3, sr - 2, 0, 5, 2, back ? -1 : FarHinges && open ? 1 : 0);           // behind you, running south-east
        Run(sq + 2, sr + 1, 1, 4, 1, open ? way : 0);          // to the right, running north-east
        Run(sq - 3, sr + 3, 2, 4, 1, open ? -way : 0);         // to the left, running north (seen end on)
        // A door, then an Wooden Post, then a one-storey wall on from it, in front of you: how the three meet.
        {
            int q = sq - 1, r = sr + 2;
            var door = new Door(q, r, 0, lv, true, 0);
            _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, q, r, Data: door.PlaceData, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.OakPost, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, q + 1, r, Data: 0, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, q + 2, r, Data: 0, Level: lv));
        }
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakDoor, 3);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakPlanks, 12);
    }

    /// <summary>Oak Stairs turned each of the six ways in a ring round you, a flight up onto a platform on beams to the right, and some to place.</summary>
    /// <summary>Oak Wall Stairs on walls running each of the three ways, on the near and the far side, one flight up to a platform.</summary>
    void WallStairs(bool onThem, bool roofed = false, bool kinds = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        // With kinds: each run is of another kind of wall (stone, fence, window frame), since stairs go on any (0.2.4).
        int made = 0;
        void Wall(int q, int r, int dir, int flags = -1)
        {
            var kind = kinds ? (WallKind)(new[] { 3, 3, 1, 2, 3, 0 })[made++ % 6] : WallKind.OakWall;
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(dir | (int)kind << 2), Level: lv));
            if (flags >= 0) _host.ApplyEdit(new EditOp(EditKind.PlaceWallStairs, q, r, Data: (byte)(dir | flags << 2), Level: lv));
        }
        // South-east run: plain wall, then stairs on the near side up to a platform on a beam.
        Wall(sq + 1, sr - 2, 0); Wall(sq + 2, sr - 2, 0, 0b01);
        Put(sq + 4, sr - 2, BlockKind.OakBeam, lv); Put(sq + 4, sr - 2, BlockKind.OakPlatform, lv + 1); Put(sq + 3, sr - 2, BlockKind.OakPlatform, lv + 1);
        // North-east run: stairs on the near side, then on the far side coming back down.
        Wall(sq - 4, sr + 1, 1, 0b01); Wall(sq - 3, sr, 1, 0b10);
        // Two walls running north, stairs on the left of one and the right of the other.
        Wall(sq - 1, sr + 3, 2, 0b11); Wall(sq + 2, sr + 2, 2, 0b00);
        if (onThem)
        {
            // Half way up the first flight.
            var st = _host.States[HostSim.HostId];
            var (ax, ay) = Hex.Center(sq + 2, sr - 2);
            var (bx, by) = Hex.Center(sq + 3, sr - 2);
            float ux = (bx - ax) / Hex.Width, uy = (by - ay) / Hex.Width;
            (st.X, st.Y, st.Z) = ((ax + bx) / 2 - uy * 5.5f, (ay + by) / 2 + ux * 5.5f, lv + 0.5f);
            _host.SetState(HostSim.HostId, st);
        }
        if (roofed)
        {
            // A floor laid over the tops of the walls and out to each side: the stairs are under it.
            foreach (var (q, r) in new[] { (sq + 2, sr - 2), (sq - 4, sr + 1), (sq - 3, sr), (sq - 1, sr + 3), (sq + 2, sr + 2) })
                for (int dq = -1; dq <= 2; dq++)
                    for (int dr = -2; dr <= 1; dr++)
                        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q + dq, r + dr, Data: WorldEdits.WholeFloor, Level: lv + 1));
        }
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWallStairs, 6);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWall, 6);
    }

    /// <summary>
    /// Simple Cots (0.2.4) turned each of their three ways in a row in front of you: on the grass, on a platform,
    /// on Oak Floor boards; a Workbench behind you. Some to place, and what makes them. With asleep you start lying on the middle one.
    /// </summary>
    void Cots(bool asleep)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        Put(sq - 2, sr + 2, BlockKindExtensions.Cot(0), lv);
        Put(sq, sr + 2, BlockKind.OakPlatform, lv);
        Put(sq, sr + 2, BlockKindExtensions.Cot(1), lv);
        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + 2, sr + 1, Data: WorldEdits.WholeFloor, Level: lv));
        Put(sq + 2, sr + 1, BlockKindExtensions.Cot(2), lv);
        // The fourth way (0.3), end on: a cot on the left, a Workbench and a Masonry Slab on the right.
        Put(sq - 3, sr + 1, BlockKindExtensions.Cot(3), lv);
        Put(sq + 3, sr - 1, BlockKindExtensions.Furniture(BlockKind.Workbench0, 3), lv);
        Put(sq + 3, sr - 3, BlockKindExtensions.Furniture(BlockKind.MasonrySlab0, 3), lv);
        // A Workbench behind you (0.2.4), and what its recipes take.
        Put(sq + 1, sr - 2, BlockKindExtensions.Furniture(BlockKind.Workbench0, 0), lv);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.Workbench, 1);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.Rock, 10);
        if (asleep) _host.Sleep(HostSim.HostId, sq, sr + 2, lv);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.SimpleCot, 3);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.Stick, 10);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.Fiber, 10);
    }

    /// <summary>
    /// Stonework (0.2.4) round the start: a Masonry Slab each way round in front of you, a Stone Kiln and a Workbench
    /// beside you, and behind you a Stone Wall, pillars, a Stone Platform, Stone Floor and Stone Stair Blocks. What the
    /// recipes take is in your pack.
    /// </summary>
    /// <summary>A tall Stone Pillar on the tile south of you: it stands between you and the camera (picking goes through it, 0.2.4).</summary>
    void PillarInFront()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        for (int up = 0; up < 4; up++) _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq, sr + 1, Data: (byte)BlockKind.StonePillar, Level: lv + up));
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.StonePillar, 6);
    }

    /// <summary>Basalt (0.5.1): an outcrop of columns stepping up to the west, and the dressed pieces beside it to the east.</summary>
    void Basalt()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        // The outcrop: columns of one to four cells, taller to the north-west, with a ragged edge.
        for (int dq = -9; dq <= -1; dq++)
            for (int row = -5; row <= 4; row++)
            {
                int q = sq + dq, r = sr + row - (dq - (dq & 1)) / 2;
                float n = Hash.Unit(77, q, r, 9);
                int tall = Math.Clamp(1 + (int)((-dq * 0.35f - row * 0.3f) + n * 1.6f), 0, 4);
                if (dq is -9 or -1 || row is -5 or 4) tall = Math.Min(tall, n < 0.45f ? 0 : 1);
                for (int up = 0; up < tall; up++) _host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Basalt, Level: lv + up));
            }
        // The pieces: a wall of three sections two high between pillars, a platform on a pillar, stairs, floors of both cuts.
        int q0 = sq + 2, r0 = sr - 2;
        for (int i = 0; i < 3; i++)
            for (int up = 0; up < 2; up++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(q0 + i, r0 - 1, 0);
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)WallKind.BasaltWall << 2), Level: lv + up));
            }
        for (int up = 0; up < 2; up++) { Put(q0, r0 - 1, BlockKind.BasaltPillar, lv + up); Put(q0 + 3, r0 - 1, BlockKind.BasaltPillar, lv + up); }
        Put(q0 + 1, r0 + 1, BlockKind.BasaltPillar, lv);
        Put(q0 + 1, r0 + 1, BlockKind.BasaltPlatform, lv + 1); Put(q0 + 2, r0, BlockKind.BasaltPlatform, lv + 1);
        Put(q0 + 3, r0 + 1, BlockCatalog.BasaltStairs.Turned(2), lv);
        Put(q0 + 4, r0 + 1, BlockCatalog.BasaltRailStairs.Turned(6), lv);
        foreach (var (fq, fr, shape) in new[] { (q0, r0 + 3, FloorShape.Kite), (q0 + 1, r0 + 3, FloorShape.Kite), (q0 + 2, r0 + 2, FloorShape.Triangle), (q0 + 3, r0 + 2, FloorShape.Triangle) })
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, fq, fr, Peer: WorldEdits.FloorPeer(BuildMaterial.Basalt, shape), Data: WorldEdits.WholeFloor, Level: lv));
        var inv = _host.InventoryOf(HostSim.HostId);
        for (var item = ItemId.BasaltBlock; item <= ItemId.BasaltRailStairs; item++) inv?.Add(item, 20);
    }

    /// <summary>Oathstone (0.5.1): each finish in a row from west to east: a wall between two blocks, a platform, stairs and floors of both cuts.</summary>
    void Oathstone()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        var inv = _host.InventoryOf(HostSim.HostId);
        for (int v = 0; v < 4; v++)
        {
            var made = BuildMaterial.Oathstones[v];
            int q0 = sq - 9 + v * 5, r0 = sr - 1 - (q0 - sq) / 2;
            for (int q = q0 - 1; q <= q0 + 4; q++)
                for (int r = r0 - 3 - (q - q0) / 2; r <= r0 + 4 - (q - q0) / 2; r++)
                    for (int up = 0; up < 6; up++) _host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv + up));
            void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
            var block = BlockCatalog.OathstoneBlocks[v].Kind; var deck = BlockCatalog.OathstonePlatforms[v].Kind; var stairs = BlockCatalog.OathstoneStairs[v];
            var wall = (WallKind)((int)WallKind.OathPolishedWall + v);
            for (int i = 0; i < 3; i++)
                for (int up = 0; up < 2; up++)
                {
                    var (hq, hr, hd) = WorldEdits.WallHome(q0 + i, r0 - 2, 0);
                    _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)wall << 2), Level: lv + up));
                }
            for (int up = 0; up < 2; up++) { Put(q0, r0 - 2, block, lv + up); Put(q0 + 3, r0 - 2, block, lv + up); }
            var (eq, er, ed) = WorldEdits.WallHome(q0, r0 + 3, Hex.East);
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, eq, er, Data: (byte)(ed | (int)wall << 2), Level: lv));
            var (nq, nr, nd) = WorldEdits.WallHome(q0 + 3, r0 + 1, 2);
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, nq, nr, Data: (byte)(nd | (int)wall << 2), Level: lv));
            Put(q0 + 1, r0, block, lv);
            Put(q0 + 1, r0, deck, lv + 1); Put(q0 + 2, r0 - 1, deck, lv + 1);
            Put(q0 + 1, r0 + 1, stairs.Turned(2), lv);
            Put(q0 + 2, r0 + 1, stairs.Turned(6), lv);
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q0, r0 + 1, Peer: WorldEdits.FloorPeer(made, FloorShape.Kite), Data: WorldEdits.WholeFloor, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q0, r0 + 2, Peer: WorldEdits.FloorPeer(made, FloorShape.Kite), Data: WorldEdits.WholeFloor, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q0 + 1, r0 + 2, Peer: WorldEdits.FloorPeer(made, FloorShape.Triangle), Data: WorldEdits.WholeFloor, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q0 + 2, r0 + 2, Peer: WorldEdits.FloorPeer(made, FloorShape.Triangle), Data: WorldEdits.WholeFloor, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q0 + 3, r0 + 2, Peer: WorldEdits.FloorPeer(made, FloorShape.Kite), Data: 0b010101, Level: lv));
            foreach (var (gq, gr, up) in new[] { (q0, r0 + 4, 0), (q0, r0 + 5, 0), (q0 + 1, r0 + 4, 0), (q0 + 2, r0 + 3, 0), (q0 + 2, r0 + 4, 0), (q0 + 1, r0 + 5, 0), (q0 + 3, r0 + 3, 0), (q0 + 3, r0 + 4, 0), (q0 + 2, r0 + 5, 0), (q0, r0 + 4, 1), (q0 + 1, r0 + 4, 1), (q0 + 2, r0 + 3, 1), (q0 + 3, r0 + 3, 1) })
                _host.ApplyEdit(new EditOp(EditKind.FillGround, gq, gr, Data: (byte)((int)TileKind.OathPolished + v), Level: lv + up));
            for (int piece = 0; piece < 6; piece++) inv?.Add((ItemId)((int)ItemId.OathPolishedBlock + v * 6 + piece), 20);
        }
    }

    void Stone(bool fueled, bool marble = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        // With marble (0.3.3) the same pieces are put up in marble.
        BlockKind Made(BlockKind k) => !marble ? k : k == BlockKind.StonePillar ? BlockKind.MarblePillar : k == BlockKind.StonePlatform ? BlockKind.MarblePlatform
            : k.IsStairs() && BlockCatalog.Find(k) is StairBlock st && st.Material == BuildMaterial.Stone ? BlockKindExtensions.Stairs(BlockKind.MarbleStairs0, k.StairDir()) : k;
        void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)Made(kind), Level: level));
        var wallKind = marble ? WallKind.MarbleWall : WallKind.StoneWall;
        byte floorBit = marble ? WorldEdits.MarbleFloorBit : WorldEdits.StoneFloorBit;
        for (int turn = 0; turn < 3; turn++) Put(sq - 2 + turn * 2, sr + 3 - turn, BlockKindExtensions.Furniture(BlockKind.MasonrySlab0, turn), lv);
        Put(sq + 2, sr - 1, BlockKind.StoneKiln, lv);
        if (fueled) _host.ApplyEdit(new EditOp(EditKind.KilnFuel, sq + 2, sr - 1, Peer: new KilnFuel(2, 1, 3, false).Pack(), Level: lv));
        Put(sq - 2, sr, BlockKindExtensions.Furniture(BlockKind.Workbench0, 1), lv);
        // Behind: a wall of three sections two high, with a pillar at each end.
        for (int i = 0; i < 3; i++)
            for (int up = 0; up < 2; up++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(sq - 2 + i, sr - 2, 0);
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)wallKind << 2), Level: lv + up));
            }
        Put(sq - 2, sr - 2, BlockKind.StonePillar, lv); Put(sq - 2, sr - 2, BlockKind.StonePillar, lv + 1);
        Put(sq + 1, sr - 2, BlockKind.StonePillar, lv); Put(sq + 1, sr - 2, BlockKind.StonePillar, lv + 1);
        // To the east: a pillar holding a platform, stairs up to it, and a tile of floor at its foot, half stone and half oak.
        Put(sq + 4, sr - 1, BlockKind.StonePillar, lv);
        Put(sq + 4, sr - 1, BlockKind.StonePlatform, lv + 1);
        Put(sq + 5, sr - 1, BlockKind.StonePlatform, lv + 1);
        Put(sq + 4, sr, BlockKindExtensions.Stairs(BlockKind.StoneStairs0, 2), lv);
        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + 3, sr + 1, Data: (byte)(WorldEdits.WholeFloor | floorBit), Level: lv));
        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + 4, sr + 1, Data: (byte)(0b000111 | floorBit), Level: lv));
        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + 4, sr + 1, Data: 0b111000, Level: lv));
        var inv = _host.InventoryOf(HostSim.HostId);
        foreach (var (item, n) in new[] { (ItemId.StoneBlock, 6), (ItemId.OakPlanks, 14), (ItemId.Rock, 10), (ItemId.Stick, 10), (ItemId.Fiber, 12), (ItemId.OakLog, 6), (ItemId.Fero, 12),
            (ItemId.RawSpam, 3), (ItemId.Incendium, 4), (ItemId.Charcoal, 3), (ItemId.StoneBrick, 20), (ItemId.StoneFloor, 12), (ItemId.StoneWall, 6), (ItemId.StoneStairs, 2), (ItemId.StoneKiln, 1), (ItemId.SimplePickaxe, 1), (ItemId.MarbleBlock, 6), (ItemId.MarbleFloor, 6), (ItemId.MarbleWall, 4) })
            inv?.Add(item, n);
    }

    /// <summary>Grub Roots (0.2.4): a patch of dirt with roots and sprouts in it, Sporks about, and the items in hand.</summary>
    void Grub(string mode)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv));
        // Bare dirt for three hexes round a spot east of you, where the ground is level with you.
        int cq = sq + 3, cr = sr - 1;
        for (int dq = -2; dq <= 2; dq++)
            for (int dr = -2; dr <= 2; dr++)
            {
                int q = cq + dq, r = cr + dr;
                if (Hex.Distance(cq, cr, q, r) > 2 || World.ColumnTop(q, r) != lv || World.TreeAt(q, r) != null) continue;
                if (World.Edits.BlockAt(q, r, lv) != BlockKind.None) _host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv));
                // Tilled Soil (0.3.1) in the middle, where the roots grow; dirt round it.
                var ground = Hex.Distance(cq, cr, q, r) <= 1 ? TileKind.TilledSoil : TileKind.Dirt;
                _host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)ground, Level: lv - 1));
            }
        Put(cq, cr, BlockKind.GrubRoot); Put(cq + 1, cr - 1, BlockKind.GrubRoot); Put(cq - 1, cr + 1, BlockKind.GrubRoot); Put(cq + 1, cr, BlockKind.GrubRoot);
        foreach (var (q, r) in new[] { (cq - 1, cr), (cq, cr + 1), (cq, cr - 1) })
        {
            Put(q, r, BlockKind.GrubSprout);
            _host.ApplyEdit(new EditOp(EditKind.GrubSprout, q, r, _host.Clock.TotalDays + SimConfig.GrubGrowDays, Level: lv));
        }
        // Cells holding several plants (0.3.3: up to seven): 7, 4 and 2 sprouts, 5 and 3 roots.
        foreach (var (q, r, n) in new[] { (cq - 1, cr, 7), (cq, cr + 1, 4), (cq, cr - 1, 2), (cq, cr, 5), (cq + 1, cr, 3) })
            _host.ApplyEdit(new EditOp(EditKind.CropCount, q, r, Data: (byte)n, Level: lv));
        // 0.3.3: two cells of Fertile Tilled Soil on the west side, and Spork Droppings lying on the dirt.
        foreach (var (q, r) in new[] { (cq - 1, cr + 1), (cq - 1, cr) })
            if (World.CellKind(q, r, lv - 1) == TileKind.TilledSoil) _host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.FertileTilledSoil, Level: lv - 1));
        foreach (var (q, r) in new[] { (cq + 2, cr - 1), (cq - 2, cr + 2) })
            if (World.ColumnTop(q, r) == lv && World.Edits.BlockAt(q, r, lv) == BlockKind.None)
            {
                Put(q, r, BlockKind.SporkDroppings);
                _host.ApplyEdit(new EditOp(EditKind.GrubSprout, q, r, _host.Clock.TotalDays + SimConfig.GrubGrowDays, Level: lv));
            }
        var inv = _host.InventoryOf(HostSim.HostId);
        foreach (var (item, n) in new[] { (ItemId.GrubRoot, 6), (ItemId.GrilledGrubRoot, 2), (ItemId.GrubRootSeeds, 8), (ItemId.SimpleShovel, 1), (ItemId.StoneHoe, 1), (ItemId.FeroHoe, 1), (ItemId.SporkDroppings, 12), (ItemId.Fertilizer, 2) }) inv?.Add(item, n);
        var me = _host.States[HostSim.HostId];
        int AddSpork(float dx, float dy, float fx = 1f, float fy = 0f)
        {
            int id = World.Mobs.Add(MobKind.Spork, me.X + dx, me.Y + dy, lv);
            World.Mobs.Face(id, fx, fy);
            return id;
        }
        if (mode == "love")
        {
            int a = AddSpork(-34, 22), b = AddSpork(34, 30, -1f);
            World.Mobs.Change<Core.Sim.Spork>(a, m => { m.Love = Core.Sim.Spork.LoveSeconds; m.Tame = true; });
            World.Mobs.Change<Core.Sim.Spork>(b, m => { m.Love = Core.Sim.Spork.LoveSeconds; m.Tame = true; m.SetMale(true); });   // a sow and a boar (0.3.3)
        }
        else if (mode == "boars")
        {
            // A sow and a boar side by side (0.3.3), and below you a boar still waiting to breed again: hold a Grub Root over it.
            int sow = AddSpork(-40, -12);
            World.Mobs.Change<Core.Sim.Spork>(sow, m => { m.Act = MobAct.Idle; m.ActTime = 99f; m.WandersLeft = 0; });
            int boar = AddSpork(22, -12, -1f), resting = AddSpork(0, 34, -1f);
            World.Mobs.Change<Core.Sim.Spork>(boar, m => { m.SetMale(true); m.Act = MobAct.Idle; m.ActTime = 99f; m.WandersLeft = 0; });
            World.Mobs.Change<Core.Sim.Spork>(resting, m => { m.SetMale(true); m.Tame = true; m.BreedAt = _host.Clock.TotalDays + 0.3; m.Act = MobAct.Idle; m.ActTime = 99f; });
        }
        else if (mode == "root")
        {
            // Rooting right beside a Grub Root: it turns it up, stands over it, and eats it five seconds on.
            var (gx, gy) = Hex.Center(cq, cr);
            int id = World.Mobs.Add(MobKind.Spork, gx - 14f, gy + 4f, lv);
            World.Mobs.Face(id, 1f, 0f);
            World.Mobs.Change<Core.Sim.Spork>(id, m => { m.Act = MobAct.Root; m.ActTime = 1.5f; });
        }
        else
        {
            int inLove = AddSpork(-30, 26), baby = AddSpork(18, 34, -1f);
            AddSpork(-52, -8, 1f, 0.4f);
            World.Mobs.Change<Core.Sim.Spork>(inLove, m => { m.Love = Core.Sim.Spork.LoveSeconds; m.Tame = true; });
            World.Mobs.MakeBaby(baby, _host.Clock.TotalDays + Core.Sim.Spork.BabyGrowDays);
        }
    }

    /// <summary>Stairs climbing all six ways round you, and a flight up onto a deck. <paramref name="railed"/> (0.3): railed ones, oak and stone in turn.</summary>
    void Stairs(bool onThem = false, bool railed = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Put(int q, int r, BlockKind kind, int level) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        BlockKind Flight(int d) => !railed ? BlockKindExtensions.Stairs(d)
            : BlockKindExtensions.Stairs(d % 2 == 0 ? BlockKind.OakRailStairs0 : BlockKind.StoneRailStairs0, d);
        // Each flight two tiles out from you, climbing away from you; and since 0.3 one four columns east and west, climbing that way.
        for (int d = 0; d < 6; d++)
            Put(sq + Hex.Neighbors[d].Dq * 2, sr + Hex.Neighbors[d].Dr * 2, Flight(d), lv);
        for (int d = Hex.East; d <= Hex.West; d++)
            Put(sq + Hex.Lines[d].Dq * 2, sr + Hex.Lines[d].Dr * 2, Flight(d), lv);
        // South-east of that ring: a flight climbing south-east onto a deck two tiles long, held up by a beam.
        int fq = sq + 4, fr = sr + 1;
        Put(fq, fr, railed ? BlockKindExtensions.Stairs(BlockKind.OakRailStairs0, 0) : BlockKindExtensions.Stairs(0), lv);
        Put(fq + 1, fr, BlockKind.OakBeam, lv);
        Put(fq + 1, fr, BlockKind.OakPlatform, lv + 1);
        Put(fq + 2, fr, BlockKind.OakPlatform, lv + 1);
        if (onThem)
        {
            var st = _host.States[HostSim.HostId];
            (st.X, st.Y) = Hex.Center(fq, fr);
            st.Z = lv + 0.5f;
            _host.SetState(HostSim.HostId, st);
        }
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWallStairs, 6);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWall, 6);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakStairs, 6);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakPlanks, 8);
        if (railed)
        {
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakRailStairs, 4);
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.StoneRailStairs, 4);
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakFence, 4);
        }
    }

    /// <summary>An Oak Floor behind the start with walls along two of its edges, a smaller patch beside you, and some to lay.</summary>
    void Floor(bool overVoid = false, bool roof = false, bool under = false, bool corner = false, bool parapet = false)
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        if (corner)
        {
            // A tall Wooden Post with walls leaving it north-west and south-east, and boards on the tops of those walls right up to the post.
            int pq = sq + 1, pr = sr - 2;
            _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, pq, pr, Data: (byte)BlockKind.OakPost, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, pq, pr, Data: (byte)BlockKind.OakPost, Level: lv + 1));
            foreach (int dir in new[] { 3, 0 })
            {
                var (dq, dr) = Hex.Neighbors[dir];
                for (int i = 0; i < 2; i++)
                {
                    var (hq, hr, hd) = WorldEdits.WallHome(pq + dq * i, pr + dr * i, dir);
                    _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv));
                }
                for (int i = 1; i <= 2; i++)
                    _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, pq + dq * i, pr + dr * i, Data: WorldEdits.WholeFloor, Level: lv + 1));
            }
            _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, pq, pr, Data: WorldEdits.WholeFloor, Level: lv + 1));
            if (parapet)
            {
                // The same again one storey up: the boards become a roof, with a low wall round its edge and boards on that wall's top.
                _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, pq, pr, Data: (byte)BlockKind.OakPost, Level: lv + 2));
                foreach (var (dq, dr) in new[] { (-1, 1), (0, 1), (-1, 2), (1, 1), (0, 2) })
                    _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, pq + dq, pr + dr, Data: WorldEdits.WholeFloor, Level: lv + 1));
                foreach (int dir in new[] { 3, 0 })
                {
                    var (dq, dr) = Hex.Neighbors[dir];
                    for (int i = 0; i < 2; i++)
                    {
                        var (hq, hr, hd) = WorldEdits.WallHome(pq + dq * i, pr + dr * i, dir);
                        _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv + 1));
                    }
                    _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, pq + dq, pr + dr, Data: WorldEdits.WholeFloor, Level: lv + 2));
                }
                _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, pq, pr, Data: WorldEdits.WholeFloor, Level: lv + 2));
            }
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakFloor, 20);
            return;
        }
        void Lay(int aq, int ar, int bq, int br)
        {
            foreach (var (q, r, mask) in ItemUse.FloorArea(aq, ar, bq, br))
                if (ItemUse.FloorHeld(World, q, r, lv)) _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, q, r, Data: mask, Level: lv));
        }
        void Wall(int q, int r, int dir, int steps)
        {
            var (dq, dr) = Hex.Neighbors[dir];
            for (int i = 0; i < steps; i++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(q + dq * i, r + dr * i, dir);
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)hd, Level: lv));
            }
        }
        // Three steps south-east by two steps north-east, from a corner behind and to the left of you.
        Lay(sq - 3, sr - 1, sq + 2, sr - 3);
        Wall(sq - 3, sr - 1, 1, 2);
        Wall(sq - 1, sr - 3, 0, 3);
        if (!overVoid) Lay(sq + 2, sr + 1, sq + 4, sr + 1 - 1 + 1 + 1);
        if (overVoid)
        {
            // A pit three deep to the right of the start, with boards from its near edge part of the way across.
            for (int dr = -1; dr <= 1; dr++)
                for (int dq = 2; dq <= 6; dq++)
                    for (int d = 1; d <= 3; d++)
                        _host.ApplyEdit(new EditOp(EditKind.DigGround, sq + dq, sr + dr, Level: lv - d));
            foreach (var (dq, dr, mask) in new[] { (2, 0, WorldEdits.WholeFloor), (3, 0, WorldEdits.WholeFloor), (3, -1, WorldEdits.WholeFloor), (4, -1, WorldEdits.WholeFloor), (4, 0, (byte)0b011100), (2, 1, (byte)0b000110) })
                _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + dq, sr + dr, Data: mask, Level: lv));
        }
        if (roof)
        {
            // Boards up on the top of the long wall and out over the room from it; a window in the other wall; things to swap with.
            for (int i = 0; i <= 3; i++)
            {
                _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq - 1 + i, sr - 3, Data: WorldEdits.WholeFloor, Level: lv + 1));
                if (i < 3) _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq - 1 + i, sr - 2, Data: WorldEdits.WholeFloor, Level: lv + 1));
            }
            // One of the wall sections under the boards is a window frame (for the light: it must not show through the floor).
            _host.ApplyEdit(new EditOp(EditKind.RemoveWall, sq, sr - 3, Data: 0, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.PlaceWall, sq, sr - 3, Data: (byte)((int)WallKind.WoodWindowFrame << 2), Level: lv));
            // "under": a second storey of wall, and boards from its top out over the start, so you stand under them (the indoor view).
            if (under)
            {
                for (int i = 0; i < 3; i++) _host.ApplyEdit(new EditOp(EditKind.PlaceWall, sq - 1 + i, sr - 3, Data: 0, Level: lv + 1));
                for (int dr = -3; dr <= 1; dr++)
                    for (int dq = -1; dq <= 2; dq++)
                        _host.ApplyEdit(new EditOp(EditKind.PlaceFloor, sq + dq, sr + dr, Data: WorldEdits.WholeFloor, Level: lv + 2));
                // A beam post under one corner of it: the boards on its top are part of the roof too.
                _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq + 2, sr + 1, Data: (byte)BlockKind.OakBeam, Level: lv));
                _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq + 2, sr + 1, Data: (byte)BlockKind.OakBeam, Level: lv + 1));
            }
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.WoodWindowFrame, 6);
            _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakWall, 6);
        }
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakFloor, 20);
        _host.InventoryOf(HostSim.HostId)?.Add(ItemId.OakPlatform, 2);
    }

    /// <summary>Oak Fences between Wooden Posts in each wall direction, a row of posts and a log to compare, and some to build with.</summary>
    void Fences()
    {
        var (sq, sr) = World.SpawnTile;
        int lv = World.NaturalHeight(sq, sr);
        void Post(int q, int r) => _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPost, Level: lv));
        void Run(int q, int r, int dir, int steps)
        {
            var (dq, dr) = Hex.Neighbors[dir];
            Post(q, r);
            Post(q + dq * steps, r + dr * steps);
            for (int i = 0; i < steps; i++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(q + dq * i, r + dr * i, dir);
                _host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)WallKind.OakFence << 2), Level: lv));
            }
        }
        Run(sq - 3, sr - 2, 0, 4);      // behind you, running south-east
        // A gate in it: the third section out, swapped for a gate (open with --demo-doors=open as well).
        {
            var (gq, gr, gd) = WorldEdits.WallHome(sq - 1, sr - 2, 0);
            _host.ApplyEdit(new EditOp(EditKind.RemoveWall, gq, gr, Data: (byte)gd, Level: lv));
            var gate = new Door(gq, gr, (byte)gd, lv, false, 0, DoorKind.OakFenceGate);
            _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, gq, gr, Data: gate.PlaceData, Level: lv));
        }
        // And one on its own, open, between two posts to the right.
        {
            Post(sq + 4, sr - 2);
            Post(sq + 5, sr - 2);
            var (gq, gr, gd) = WorldEdits.WallHome(sq + 4, sr - 2, 0);
            var gate = new Door(gq, gr, (byte)gd, lv, false, 1, DoorKind.OakFenceGate);
            _host.ApplyEdit(new EditOp(EditKind.PlaceDoor, gq, gr, Data: gate.PlaceData, Level: lv));
            _host.ApplyEdit(new EditOp(EditKind.SetDoor, gq, gr, Data: gate.SwingData, Level: lv));
        }
        Run(sq + 2, sr + 1, 1, 3);      // to the right, running north-east
        Run(sq - 3, sr + 3, 2, 3);      // to the left, running north
        for (int i = 0; i < 3; i++) Post(sq + i, sr + 3 - i / 2);
        _host.ApplyEdit(new EditOp(EditKind.PlaceBlock, sq + 3, sr + 2, Data: (byte)BlockKind.OakLog, Level: lv));
        var inv = _host.InventoryOf(HostSim.HostId);
        inv?.Add(ItemId.OakFence, 5);
        inv?.Add(ItemId.WoodWindowFrame, 4);
        inv?.Add(ItemId.OakPost, 4);
        inv?.Add(ItemId.Fiber, 6);
        inv?.Add(ItemId.OakFenceGate, 2);
    }

    /// <summary>Items lying in a ring around the spawn point.</summary>
    void Drops(int count)
    {
        var (sq, sr) = World.SpawnTile;
        var (cx, cy) = Hex.Center(sq, sr);
        for (int i = 0; i < count; i++)
        {
            float a = i * MathF.Tau / count;
            World.Drops.Spawn(i % 3 == 2 ? ItemId.OakAcorn : ItemId.OakLog, 1, cx + MathF.Cos(a) * 34f, cy + MathF.Sin(a) * 34f, 2f);
        }
    }
}
