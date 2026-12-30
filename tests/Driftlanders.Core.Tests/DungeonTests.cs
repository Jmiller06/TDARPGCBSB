using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Dungeons;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Dungeons (0.5.1): area and dungeon files, the host running more than one world, going in and out, and the sealed rules inside.</summary>
public class DungeonTests
{
    /// <summary>Two areas: a Hall (arrival, an exit to the Vault's "Door", an exit out) and a Vault (arrival "Door", an exit back).</summary>
    static DungeonDef TwoRooms()
    {
        var hall = new AreaDef { Name = "Hall", Cols = 23, Rows = 15 };
        hall.Edits.Add(new EditOp(EditKind.PlaceBlock, 2, 0, Data: (byte)BlockKind.OakLog, Level: 0));
        hall.Markers.Add(new Marker(MarkerKind.Arrival, "Start", -3, 0, 0));
        hall.Markers.Add(new Marker(MarkerKind.Exit, "To Vault", 4, 0, 0, "Vault", "Door"));
        hall.Markers.Add(new Marker(MarkerKind.Exit, "Out", -6, 0, 0));
        var vault = new AreaDef { Name = "Vault", Cols = 11, Rows = 9, Surroundings = Surroundings.Rock, Dark = true };
        vault.Markers.Add(new Marker(MarkerKind.Arrival, "Far", -3, 0, 0));
        vault.Markers.Add(new Marker(MarkerKind.Arrival, "Door", 2, 0, 0));
        vault.Markers.Add(new Marker(MarkerKind.Exit, "Back", 4, -2, 0, "Hall", "Start"));
        var d = new DungeonDef { Name = "Test Depths", StartArea = "Hall" };
        d.Areas.Add(hall);
        d.Areas.Add(vault);
        return d;
    }

    static HostRealm NewRealm(DungeonDef? def = null, int players = 1)
    {
        var home = new HostSim(new IslandWorld(42), new DayNightClock());
        home.AddPlayer(HostSim.HostId);
        home.SetHostName("Miller");
        for (int id = 2; id <= players; id++) { home.AddPlayer(id); home.Hello(id, $"Friend{id}"); }
        var dungeon = def ?? TwoRooms();
        return new HostRealm(home) { DungeonByName = name => name.ToLowerInvariant() == dungeon.Name.ToLowerInvariant() ? dungeon : null };
    }

    static void Run(HostRealm realm, int ticks)
    {
        for (int i = 0; i < ticks; i++)
        {
            foreach (var sim in realm.Sims) sim.Now += SimConfig.TickSeconds;
            realm.Step(0, 0, false);
        }
    }

    /// <summary>Stands a player on a hex of the area they are in (relative to its middle).</summary>
    static void Stand(HostRealm realm, int id, int q, int r)
    {
        var sim = realm.SimOf(id);
        var (oq, or) = sim.World.CanvasOrigin;
        var (x, y) = Hex.Center(oq + q, or + r);
        var s = sim.States[id];
        s.X = x; s.Y = y; s.Z = 0; s.OnGround = true;
        sim.SetState(id, s);
    }

    // ---------------------------------------------------------------- files

    [Fact]
    public void AnAreaComesBackFromItsFileAndFromTheWireAsItWas()
    {
        var area = TwoRooms().Area("Vault")!;
        area.Edits.Add(new EditOp(EditKind.PlaceBlock, 1, -1, Data: (byte)BlockKind.OakLog, Level: 0));
        foreach (var back in new[] { AreaDef.FromJson(area.ToJson())!, AreaDef.Decode(area.Encode())! })
        {
            Assert.Equal("Vault", back.Name);
            Assert.Equal((11, 9), (back.Cols, back.Rows));
            Assert.Equal(Surroundings.Rock, back.Surroundings);
            Assert.True(back.Dark);
            Assert.Equal(area.Markers, back.Markers);
            Assert.Equal(area.Edits.Select(e => (e.Kind, e.Q, e.R, e.Level, e.Data)), back.Edits.Select(e => (e.Kind, e.Q, e.R, e.Level, e.Data)));
        }
        Assert.Null(AreaDef.FromJson("{\"format\":\"something else\"}"));
        Assert.Null(AreaDef.Decode(new byte[] { 1, 2, 3 }));
    }

    [Fact]
    public void ADungeonFileListsItsAreasAndReadsEachFromItsOwnFile()
    {
        var d = TwoRooms();
        var files = d.Areas.ToDictionary(a => a.Name, a => a.ToJson());
        var back = DungeonDef.FromJson(d.ToJson(), name => files.GetValueOrDefault(name))!;
        Assert.Equal("Test Depths", back.Name);
        Assert.Equal(new[] { "Hall", "Vault" }, back.Areas.Select(a => a.Name));
        Assert.Equal("Hall", back.Start!.Name);
        Assert.Equal(3, back.Area("hall")!.Markers.Count);
        // A missing area file leaves that area out and the rest stands.
        Assert.Single(DungeonDef.FromJson(d.ToJson(), name => name == "Vault" ? files[name] : null)!.Areas);
    }

    [Fact]
    public void RenamingAnAreaKeepsExitsAndTheStartPointingAtIt()
    {
        var d = TwoRooms();
        Assert.False(d.RenameArea(d.Area("Hall")!, "Vault"));   // taken
        Assert.True(d.RenameArea(d.Area("Hall")!, "Great Hall"));
        Assert.Equal("Great Hall", d.StartArea);
        Assert.Equal("Great Hall", d.Area("Vault")!.Markers.Single(m => m.Kind == MarkerKind.Exit).TargetArea);
    }

    [Fact]
    public void TheChecksNameExitsThatLeadNowhere()
    {
        var d = TwoRooms();
        Assert.Empty(d.Problems());
        d.Area("Hall")!.Markers.Add(new Marker(MarkerKind.Exit, "Lost", 0, 3, 0, "Cellar"));
        d.Area("Hall")!.Markers.Add(new Marker(MarkerKind.Exit, "Half lost", 0, 4, 0, "Vault", "Window"));
        var problems = d.Problems();
        Assert.Contains(problems, p => p.Contains("Lost") && p.Contains("Cellar"));
        Assert.Contains(problems, p => p.Contains("Window"));
    }

    // ---------------------------------------------------------------- area worlds

    [Fact]
    public void AnAreaWorldIsAsBigAsItsFileSaysWithItsSurroundingsRoundIt()
    {
        var sky = new AreaDef { Cols = 41, Rows = 31 }.CreateWorld(edit: true);
        var (oq, or) = sky.CanvasOrigin;
        Assert.True(sky.IsCanvas && !sky.IsDungeon);
        Assert.True(sky.OnCanvas(oq + 20, or - 10));    // 20 columns east of the middle (and level with it)
        Assert.False(sky.OnCanvas(oq + 21, or - 10));
        Assert.Equal(IslandWorld.NoGround, sky.NaturalHeight(oq + 30, or - 15));
        Assert.Equal(TileKind.Grass, sky.GetTile(oq, or));

        var rock = new AreaDef { Cols = 11, Rows = 9, Surroundings = Surroundings.Rock }.CreateWorld(edit: false);
        Assert.True(rock.IsDungeon && !rock.IsCanvas);
        Assert.Equal(0, rock.NaturalHeight(oq, or));
        Assert.Equal(TileKind.Stone, rock.GetTile(oq, or));
        Assert.Equal(IslandWorld.RockRim, rock.NaturalHeight(oq + 30, or));   // solid rock all round, standing over the floor

        var nothing = new AreaDef { Cols = 11, Rows = 9, Surroundings = Surroundings.Void }.CreateWorld(edit: false);
        Assert.Equal(IslandWorld.NoGround, nothing.NaturalHeight(oq + 30, or));
        Assert.Equal(Surroundings.Void, nothing.Surroundings);
    }

    /// <summary>Miller, 0.5.1: "a new area to not have a ground, just a single starter block ... unless it is a stone surroundings".</summary>
    [Fact]
    public void ANewAreaHasNoFloorButOneStarterBlockUnlessItIsInRock()
    {
        foreach (var around in new[] { Surroundings.Sky, Surroundings.Void })
        {
            var area = AreaDef.New("Loft", 23, 15, around);
            Assert.Equal(new[] { AreaDef.StarterBlock }, area.Edits);
            foreach (bool edit in new[] { true, false })
            {
                var world = area.CreateWorld(edit);
                var (oq, or) = world.CanvasOrigin;
                Assert.Equal(0, world.ColumnTop(oq, or));                       // the starter block, its top where a floor's would be
                Assert.Equal(TileKind.Stone, world.CellKind(oq, or, -1));
                Assert.Equal(TileKind.Sky, world.CellKind(oq, or, -2));          // one block, not a column
                foreach (var (q, r) in world.CanvasHexes())
                    if ((q, r) != (oq, or)) Assert.False(world.IsGround(q, r));
                Assert.True(world.OnCanvas(oq + 5, or));                       // the area is as big as it was asked to be all the same
            }
            // It is an edit like any other: saved, sent, and the builder may take it out again.
            var back = AreaDef.FromJson(area.ToJson())!;
            Assert.True(back.Bare && !back.HasFloor && back.Edits.Count == 1);
            Assert.True(AreaDef.Decode(area.Encode())!.Bare);
            Assert.True(area.Clone("Copy").Bare);
        }

        var cave = AreaDef.New("Cave", 23, 15, Surroundings.Rock);
        Assert.Empty(cave.Edits);
        var rock = cave.CreateWorld(edit: true);
        var (cq, cr) = rock.CanvasOrigin;
        Assert.True(rock.IsGround(cq + 5, cr) && rock.ColumnTop(cq + 5, cr) == 0);

        // An area made before this keeps its floor (its file says nothing of being bare).
        var old = AreaDef.FromJson(new AreaDef { Name = "Hall" }.ToJson())!;
        var hall = old.CreateWorld(edit: true);
        Assert.True(old.HasFloor && hall.IsGround(hall.CanvasOrigin.Q + 5, hall.CanvasOrigin.R));
    }

    /// <summary>Miller, 0.5.1: "change the background and dimensions of a dungeon area after creation".</summary>
    [Fact]
    public void AnAreasSizeAndSurroundingsCanBeChangedAfterItIsMade()
    {
        var area = new AreaDef { Name = "Hall", Cols = 23, Rows = 15, Surroundings = Surroundings.Sky };
        area.Edits.Add(new EditOp(EditKind.PlaceBlock, 0, 0, Data: (byte)BlockKind.StonePillar, Level: 0));     // in the middle
        area.Edits.Add(new EditOp(EditKind.PlaceBlock, 9, -4, Data: (byte)BlockKind.StonePillar, Level: 0));    // out by the east edge
        area.Markers.Add(new Marker(MarkerKind.Arrival, "Arrival 1", 0, 1, 0));
        area.Markers.Add(new Marker(MarkerKind.Exit, "Exit 1", -9, 5, 0));
        Assert.True(AreaDef.OnFloor(9, -4, 23, 15) && AreaDef.OnFloor(-9, 5, 23, 15));

        // Bigger, and in rock: nothing is lost, and what was built is where it was.
        Assert.Equal((0, 0), area.OffFloor(40, 30));
        Assert.Equal((0, 0), area.Reshape(40, 30, Surroundings.Rock));
        Assert.Equal((40, 30, Surroundings.Rock, 2, 2), (area.Cols, area.Rows, area.Surroundings, area.Edits.Count, area.Markers.Count));
        var world = area.CreateWorld(edit: true);
        var (oq, or) = world.CanvasOrigin;
        Assert.Equal(BlockKind.StonePillar, world.Edits.BlockAt(oq + 9, or - 4, world.NaturalHeight(oq + 9, or - 4)));
        Assert.True(world.OnCanvas(oq + 15, or - 7));
        Assert.Equal(Surroundings.Rock, world.Surroundings);

        // Smaller: what the floor leaves off its edge goes, and the count says so beforehand.
        Assert.Equal((1, 1), area.OffFloor(9, 7));
        Assert.Equal((1, 1), area.Reshape(9, 7, Surroundings.Void));
        Assert.Equal(new[] { (0, 0) }, area.Edits.Select(e => (e.Q, e.R)));
        Assert.Equal(new[] { "Arrival 1" }, area.Markers.Select(m => m.Name));
        // Out of range sizes are held to the limits, and it survives its file.
        area.Reshape(1000, 1, Surroundings.Sky);
        Assert.Equal((AreaDef.MaxCols, AreaDef.MinRows), (area.Cols, area.Rows));
        var back = AreaDef.FromJson(area.ToJson())!;
        Assert.Equal((area.Cols, area.Rows, Surroundings.Sky, 1, 1), (back.Cols, back.Rows, back.Surroundings, back.Edits.Count, back.Markers.Count));
    }

    [Fact]
    public void WhatIsBuiltOnAnAreaCanvasIsCapturedAndBuiltAgainInThePlayedWorld()
    {
        var area = new AreaDef { Name = "Room" };
        var canvas = area.CreateWorld(edit: true);
        var (oq, or) = canvas.CanvasOrigin;
        canvas.Edits.Apply(new EditOp(EditKind.PlaceBlock, oq + 3, or - 1, Data: (byte)BlockKind.OakLog, Level: 0));
        area.CaptureEdits(canvas);
        var played = area.CreateWorld(edit: false);
        Assert.Equal(BlockKind.OakLog, played.Edits.BlockAt(oq + 3, or - 1, 0));
    }

    // ---------------------------------------------------------------- in and out

    [Fact]
    public void EnteringPutsYouAtTheStartAreasArrivalPointInAWorldOfItsOwn()
    {
        var realm = NewRealm();
        var before = realm.Home.States[HostSim.HostId];
        string? line = realm.Say(HostSim.HostId, "/dungeon test depths", out string? reply);
        Assert.Null(line);
        Assert.Contains("Test Depths", reply);

        var sim = realm.SimOf(HostSim.HostId);
        Assert.NotSame(realm.Home, sim);
        Assert.True(sim.World.IsDungeon);
        Assert.NotEqual(0, sim.WorldId);
        Assert.Empty(realm.Home.States);
        var (oq, or) = sim.World.CanvasOrigin;
        Assert.Equal((oq - 3, or), Hex.FromPixel(sim.States[HostSim.HostId].X, sim.States[HostSim.HostId].Y));
        Assert.Equal(BlockKind.OakLog, sim.World.Edits.BlockAt(oq + 2, or, 0));   // the area's blocks are there
        Assert.Equal("Miller", sim.Names[HostSim.HostId]);                        // and their name came with them

        Run(realm, 30);
        Assert.Equal(sim.WorldId, sim.Snapshot().World);
        Assert.Single(sim.Snapshot().Players);

        realm.Say(HostSim.HostId, "/leave", out reply);
        Assert.Same(realm.Home, realm.SimOf(HostSim.HostId));
        var after = realm.Home.States[HostSim.HostId];
        Assert.Equal((before.X, before.Y, before.Z), (after.X, after.Y, after.Z));
        Assert.Empty(realm.Runs);   // the last one out: the copy is gone
    }

    [Fact]
    public void WalkingOntoAnExitTakesYouToItsArrivalPointAndOutOfTheDungeon()
    {
        var realm = NewRealm();
        realm.Enter(HostSim.HostId, "Test Depths");
        var hall = realm.SimOf(HostSim.HostId);
        Run(realm, 1);
        Stand(realm, HostSim.HostId, 4, 0);
        Run(realm, 2);
        var vault = realm.SimOf(HostSim.HostId);
        Assert.NotSame(hall, vault);
        Assert.Equal("Vault", realm.AreaOf(HostSim.HostId));
        var (oq, or) = vault.World.CanvasOrigin;
        Assert.Equal((oq + 2, or), Hex.FromPixel(vault.States[HostSim.HostId].X, vault.States[HostSim.HostId].Y));   // "Door", not the first arrival
        Assert.Equal(0f, vault.Clock.TimeOfDay);   // a dark area stands at midnight

        // Back through the Vault's exit to the Hall: the same world as before, not a new copy.
        Stand(realm, HostSim.HostId, 4, -2);
        Run(realm, 2);
        Assert.Same(hall, realm.SimOf(HostSim.HostId));

        // And the exit that leads nowhere leads out.
        Stand(realm, HostSim.HostId, -6, 0);
        Run(realm, 2);
        Assert.Same(realm.Home, realm.SimOf(HostSim.HostId));
        Assert.Empty(realm.Runs);
    }

    [Fact]
    public void ArrivingOnAnExitDoesNotSendYouStraightBack()
    {
        var d = TwoRooms();
        d.Area("Vault")!.Markers.Add(new Marker(MarkerKind.Exit, "Under the door", 2, 0, 0, "Hall", "Start"));
        var realm = NewRealm(d);
        realm.Enter(HostSim.HostId, "Test Depths");
        Run(realm, 1);
        Stand(realm, HostSim.HostId, 4, 0);
        Run(realm, 10);
        Assert.Equal("Vault", realm.AreaOf(HostSim.HostId));
        Stand(realm, HostSim.HostId, 0, 0);   // step off it...
        Run(realm, 2);
        Stand(realm, HostSim.HostId, 2, 0);   // ...and on again
        Run(realm, 2);
        Assert.Equal("Hall", realm.AreaOf(HostSim.HostId));
    }

    [Fact]
    public void SomePlayersCanBeInADungeonWhileOthersStayInTheSandboxWorld()
    {
        var realm = NewRealm(players: 3);
        realm.Enter(2, "Test Depths");
        Run(realm, 10);
        Assert.Equal(new[] { 1, 3 }, realm.Home.Snapshot().Players.Select(p => p.PeerId));
        Assert.Equal(new[] { 2 }, realm.SimOf(2).Snapshot().Players.Select(p => p.PeerId));
        Assert.Equal(3, realm.Names.Count());

        // Inputs sent by the one inside move them inside.
        float x0 = realm.SimOf(2).States[2].X;
        for (int i = 1; i <= 20; i++) realm.SimOf(2).EnqueueInput(2, new InputFrame(i, -1, 0));
        Run(realm, 20);
        Assert.True(realm.SimOf(2).States[2].X < x0 - 5f);
        Assert.Equal(20, realm.SimOf(2).LastInputSeq(2));
    }

    [Fact]
    public void AFriendJoinsTheRunOfThePlayerWhoOpenedItButNotAfterLeavingIt()
    {
        var realm = NewRealm(players: 3);
        realm.Enter(HostSim.HostId, "Test Depths");
        realm.Say(2, "/dungeon join Miller", out string? reply);
        Assert.Contains("Test Depths", reply);
        Assert.Same(realm.SimOf(HostSim.HostId), realm.SimOf(2));
        Assert.Single(realm.Runs);

        // Player 3 opens the same dungeon alone: a second copy of it runs beside the first.
        realm.Enter(3, "Test Depths");
        Assert.Equal(2, realm.Runs.Count);
        Assert.NotSame(realm.SimOf(HostSim.HostId), realm.SimOf(3));

        // Leaving cuts you from the run; coming back is a run of your own (Miller, 2026-12-28).
        realm.Leave(2);
        realm.Say(2, "/dungeon join Miller", out reply);
        Assert.Contains("left", reply);
        Assert.Same(realm.Home, realm.SimOf(2));
        realm.Enter(2, "Test Depths");
        Assert.Equal(3, realm.Runs.Count);
        Assert.NotSame(realm.SimOf(HostSim.HostId), realm.SimOf(2));
    }

    [Fact]
    public void APlayerWhoDropsOutInsideIsSavedWhereTheyWentIn()
    {
        var realm = NewRealm(players: 2);
        var before = realm.Home.States[2];
        realm.Enter(2, "Test Depths");
        Run(realm, 5);
        var save = realm.ToSave();
        var saved = save.Players.Single(p => p.Name == "Friend2").State;
        Assert.Equal((before.X, before.Y), (saved.X, saved.Y));

        realm.RemovePlayer(2);
        Assert.Empty(realm.Runs);
        Assert.Equal((before.X, before.Y), (realm.Home.Away["Friend2"].State.X, realm.Home.Away["Friend2"].State.Y));
    }

    // ---------------------------------------------------------------- sealed inside

    [Fact]
    public void NothingIsDugTakenOrBuiltInsideADungeon()
    {
        var realm = NewRealm();
        realm.Home.InventoryOf(HostSim.HostId)!.Add(ItemId.OakLog, 5);
        realm.Home.InventoryOf(HostSim.HostId)!.Add(ItemId.SimpleShovel);
        realm.Enter(HostSim.HostId, "Test Depths");
        var sim = realm.SimOf(HostSim.HostId);
        var (oq, or) = sim.World.CanvasOrigin;
        var edits = new List<EditOp>();
        sim.EditsApplied += list => edits.AddRange(list);

        sim.Now = 10; sim.UseAt(HostSim.HostId, ItemId.OakLog, new Pick(oq - 3, or + 1, -1));          // build
        sim.Now = 20; sim.UseAt(HostSim.HostId, ItemId.SimpleShovel, new Pick(oq - 3, or + 1, -1));    // dig
        sim.Now = 30; sim.UseAt(HostSim.HostId, ItemId.FeroPickaxe, new Pick(oq + 2, or, 0));        // chop at what stands there
        Run(realm, 3);

        Assert.Empty(edits);
        Assert.Equal(BlockKind.None, sim.World.Edits.BlockAt(oq - 3, or + 1, 0));
        Assert.Equal(0, sim.World.NaturalHeight(oq - 3, or + 1));
        Assert.Equal(5, sim.InventoryOf(HostSim.HostId)!.Count(ItemId.OakLog));
    }

    [Fact]
    public void NothingTurnsUpByItselfInADungeonAndItsClockStandsStill()
    {
        var realm = NewRealm();
        realm.Enter(HostSim.HostId, "Test Depths");
        var sim = realm.SimOf(HostSim.HostId);
        float home = realm.Home.Clock.TimeOfDay;
        Run(realm, 300);
        Assert.Empty(sim.World.Mobs.All);
        Assert.Equal(0.5f, sim.Clock.TimeOfDay);
        Assert.NotEqual(home, realm.Home.Clock.TimeOfDay);   // the sandbox world goes on meanwhile
    }

    [Fact]
    public void DyingInsideBringsYouBackAtTheAreasArrivalPoint()
    {
        var realm = NewRealm();
        realm.Enter(HostSim.HostId, "Test Depths");
        var sim = realm.SimOf(HostSim.HostId);
        Stand(realm, HostSim.HostId, 1, 2);
        var s = sim.States[HostSim.HostId];
        PlayerSim.Die(ref s);
        sim.SetState(HostSim.HostId, s);
        sim.Respawn(HostSim.HostId, atCot: true);
        var back = sim.States[HostSim.HostId];
        var (oq, or) = sim.World.CanvasOrigin;
        Assert.Equal(PlayerMode.Walking, back.Mode);
        Assert.Equal((oq - 3, or), Hex.FromPixel(back.X, back.Y));
        Assert.Same(sim, realm.SimOf(HostSim.HostId));
    }

    [Fact]
    public void TheMessageThatPutsAPlayerInAnotherWorldComesBackAsItWas()
    {
        var bytes = TwoRooms().Area("Vault")!.Encode();
        var back = EnterWorldMsg.Decode(new EnterWorldMsg(7, 42, 900, bytes).Encode()[1..])!.Value;
        Assert.Equal((7, 42, 900), (back.World, back.Seed, back.Tick));
        Assert.Equal(bytes, back.Area);
        Assert.Empty(EnterWorldMsg.Decode(new EnterWorldMsg(0, 42, 3, System.Array.Empty<byte>()).Encode()[1..])!.Value.Area);
        Assert.Null(EnterWorldMsg.Decode(new byte[] { 1, 2, 3 }));
        // A snapshot says which world it is of.
        Assert.Equal(5, Snapshot.Decode(new Snapshot { World = 5, Tick = 1 }.Encode())!.World);
    }
}
