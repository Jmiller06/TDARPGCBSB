using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Dungeons;
using Driftlanders.Core.Items;
using Driftlanders.Core.Save;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// One play-through of a dungeon on the host (0.5.1): a private copy of its areas, each a world of its own that is
/// built the first time someone walks into it and kept, as it was left, while the run lasts.
///
/// Who shares a run (Miller, 2026-12-28): it belongs to the player who opened it; friends who go in with them play
/// in it. A player who leaves is cut from it, and going back in gives them a run of their own. The run ends when
/// the last player leaves.
/// </summary>
public sealed class DungeonRun
{
    public int Id { get; init; }
    public DungeonDef Def { get; init; } = new();
    /// <summary>The player who opened it (their id while they are in the game).</summary>
    public int Owner { get; init; }
    /// <summary>The areas walked into so far, by name.</summary>
    public Dictionary<string, HostSim> Areas { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>The players in it now.</summary>
    public HashSet<int> Members { get; } = new();
    /// <summary>The players who were in it and left: they cannot come back into this run.</summary>
    public HashSet<int> Left { get; } = new();
}

/// <summary>
/// Everything one host runs (0.5.1): the sandbox world (<see cref="Home"/>) and the dungeon areas being played, each
/// a <see cref="HostSim"/> with a world of its own. Every player is in exactly one of them; this class moves players
/// between them, steps the ones with somebody in them, and says who is where so that the game sends each player
/// only the news of the world they are in.
///
/// Single player and the Dungeon Builder's Test Play are the same thing with nobody else in it.
/// </summary>
public sealed class HostRealm
{
    /// <summary>The sandbox world. It always runs, whether or not anyone is in it.</summary>
    public HostSim Home { get; }

    /// <summary>Finds a dungeon by name (the front end knows where the files are). Null: none by that name.</summary>
    public Func<string, DungeonDef?>? DungeonByName;

    readonly List<DungeonRun> _runs = new();
    readonly Dictionary<int, HostSim> _simOf = new();          // players in a dungeon area; everyone else is at Home
    readonly Dictionary<int, DungeonRun> _runOf = new();
    readonly Dictionary<int, PlayerState> _returnTo = new();   // where they stood in the sandbox world when they went in
    readonly Dictionary<int, string> _areaOf = new();
    readonly HashSet<int> _onExit = new();                     // standing on an exit they arrived on, or have not stepped off yet
    int _nextWorldId = 1, _nextRunId = 1;

    public HostRealm(HostSim home)
    {
        Home = home;
        Wire(home);
    }

    /// <summary>The runs open now.</summary>
    public IReadOnlyList<DungeonRun> Runs => _runs;

    /// <summary>Every world the host is running: the sandbox world first, then each dungeon area.</summary>
    public IEnumerable<HostSim> Sims
    {
        get
        {
            yield return Home;
            foreach (var run in _runs) foreach (var sim in run.Areas.Values) yield return sim;
        }
    }

    /// <summary>The world a player is in.</summary>
    public HostSim SimOf(int id) => _simOf.GetValueOrDefault(id, Home);

    /// <summary>The run a player is in, or null in the sandbox world.</summary>
    public DungeonRun? RunOf(int id) => _runOf.GetValueOrDefault(id);

    /// <summary>The name of the dungeon area a player is in, or null in the sandbox world.</summary>
    public string? AreaOf(int id) => _areaOf.GetValueOrDefault(id);

    /// <summary>The area a dungeon world is of, or null for the sandbox world.</summary>
    public AreaDef? AreaOf(HostSim sim)
    {
        foreach (var run in _runs)
            foreach (var (name, s) in run.Areas)
                if (s == sim) return run.Def.Area(name);
        return null;
    }

    /// <summary>The ids of the players in a world.</summary>
    public IEnumerable<int> PlayersIn(HostSim sim) => sim.States.Keys;

    // ---------------------------------------------------------------- news

    /// <summary>A player's items changed (their id).</summary>
    public event Action<int>? InventoryChanged;
    /// <summary>Someone's name changed, or someone came, left or changed worlds.</summary>
    public event Action? NamesChanged;
    /// <summary>Someone holds a different item.</summary>
    public event Action? HeldChanged;
    /// <summary>The dropped items of a world changed.</summary>
    public event Action<HostSim>? DropsChanged;
    /// <summary>A tick's changes to one world.</summary>
    public event Action<HostSim, IReadOnlyList<EditOp>>? EditsApplied;
    /// <summary>A baby Spork was born in a world.</summary>
    public event Action<HostSim, int>? MobBorn;
    /// <summary>A player went from one world to another (their id, the world left, the world entered).</summary>
    public event Action<int, HostSim, HostSim>? Moved;
    /// <summary>A player came out of a dungeon into the sandbox world (their id).</summary>
    public event Action<int>? LeftDungeon;

    void Wire(HostSim sim)
    {
        sim.InventoryChanged += id => InventoryChanged?.Invoke(id);
        sim.NamesChanged += () => NamesChanged?.Invoke();
        sim.HeldChanged += () => HeldChanged?.Invoke();
        sim.DropsChanged += () => DropsChanged?.Invoke(sim);
        sim.EditsApplied += edits => EditsApplied?.Invoke(sim, edits);
        sim.MobBorn += mob => MobBorn?.Invoke(sim, mob);
    }

    /// <summary>Everyone's display name, whichever world they are in.</summary>
    public IEnumerable<KeyValuePair<int, string>> Names => Sims.SelectMany(s => s.Names);
    /// <summary>The item in everyone's hand, whichever world they are in.</summary>
    public IEnumerable<KeyValuePair<int, ItemId>> Held => Sims.SelectMany(s => s.Held);
    public IEnumerable<int> OffOut => Sims.SelectMany(s => s.OffOut);

    // ---------------------------------------------------------------- going in and out

    /// <summary>
    /// A player goes into a dungeon, in a run of their own, at the arrival point of its starting area. From inside
    /// another run they leave that one first. Returns what to tell them, and whether they went.
    /// </summary>
    public (bool Ok, string Note) Enter(int id, string dungeon)
    {
        if (dungeon.Length == 0) return (false, "Which one? /dungeon NAME, or /dungeon join PLAYER to go into the one a friend is in.");
        if (DungeonByName?.Invoke(dungeon) is not { } def) return (false, $"No dungeon called {dungeon}.");
        return Enter(id, def);
    }

    /// <summary>A player goes into a dungeon in a run of their own, starting in <paramref name="area"/> (or its starting area).</summary>
    public (bool Ok, string Note) Enter(int id, DungeonDef def, string area = "")
    {
        if ((def.Area(area) ?? def.Start) is not { } start) return (false, $"{def.Name} has no areas yet.");
        if (!SimOf(id).States.TryGetValue(id, out var me)) return (false, "");
        if (me.Mode != PlayerMode.Walking) return (false, "You can't go in just now.");
        if (_runOf.ContainsKey(id)) Leave(id);
        var run = new DungeonRun { Id = _nextRunId++, Def = def, Owner = id };
        _runs.Add(run);
        GoInto(id, run, start, "");
        return (true, $"You enter {def.Name}.");
    }

    /// <summary>
    /// A player goes into the run another player is in (a friend going in with them), beside wherever that player
    /// arrived in the area they are in now. Not into a run they have already left: going back gives a run of their own.
    /// </summary>
    public (bool Ok, string Note) Join(int id, int friend)
    {
        if (id == friend) return (false, "That is you.");
        if (_runOf.GetValueOrDefault(friend) is not { } run) return (false, "They are not in a dungeon.");
        if (_runOf.GetValueOrDefault(id) == run) return (false, "You are in it with them already.");
        if (run.Left.Contains(id)) return (false, $"You left that run of {run.Def.Name}. /dungeon {run.Def.Name} starts your own.");
        if (!SimOf(id).States.TryGetValue(id, out var me) || me.Mode != PlayerMode.Walking) return (false, "You can't go in just now.");
        if (run.Def.Area(_areaOf.GetValueOrDefault(friend, "")) is not { } area) return (false, "They are not in a dungeon.");
        if (_runOf.ContainsKey(id)) Leave(id);
        GoInto(id, run, area, "");
        return (true, $"You enter {run.Def.Name}.");
    }

    /// <summary>A player comes out of the dungeon they are in, back to where they stood in the sandbox world. False if they are in none.</summary>
    public bool Leave(int id)
    {
        if (!_runOf.TryGetValue(id, out var run)) return false;
        var from = SimOf(id);
        if (from.TakeOut(id) is not { } t) return false;
        Home.PutIn(t, BackHome(id, t.State));
        Forget(id, run, left: true);
        Moved?.Invoke(id, from, Home);
        NamesChanged?.Invoke();
        LeftDungeon?.Invoke(id);
        return true;
    }

    /// <summary>How a player stands when they come back out: where they went in, on their feet, as hale as they are now.</summary>
    PlayerState BackHome(int id, PlayerState now)
    {
        var back = _returnTo.GetValueOrDefault(id, now);
        var s = now;
        s.X = back.X; s.Y = back.Y; s.Z = back.Z; s.SafeX = back.SafeX; s.SafeY = back.SafeY;
        s.VZ = 0; s.OnGround = back.OnGround; s.FallTime = 0; s.Crouched = false; s.Sprinting = false;
        if (s.Mode == PlayerMode.Dead) { s.Health = s.MaxHealth; }
        s.Mode = PlayerMode.Walking;
        return s;
    }

    void Forget(int id, DungeonRun run, bool left)
    {
        run.Members.Remove(id);
        if (left) run.Left.Add(id);
        _simOf.Remove(id);
        _runOf.Remove(id);
        _areaOf.Remove(id);
        _returnTo.Remove(id);
        _onExit.Remove(id);
        if (run.Members.Count == 0) _runs.Remove(run);   // the last one out: the copy is thrown away
    }

    /// <summary>Moves a player into an area of a run, at one of its arrival points (the named one, else its first, else its middle).</summary>
    void GoInto(int id, DungeonRun run, AreaDef area, string arrival)
    {
        var from = SimOf(id);
        if (!run.Areas.TryGetValue(area.Name, out var to))
        {
            var world = area.CreateWorld(edit: false);
            var clock = new DayNightClock { TimeOfDay = area.Dark ? 0f : 0.5f };
            to = new HostSim(world, clock) { WorldId = _nextWorldId++ };
            Wire(to);
            run.Areas[area.Name] = to;
        }
        if (from == to || from.TakeOut(id) is not { } t) return;
        if (from == Home) _returnTo[id] = t.State;

        var (oq, or) = to.World.CanvasOrigin;
        var spot = area.ArrivalNamed(arrival);
        int q = oq + (spot?.Q ?? 0), r = or + (spot?.R ?? 0);
        var (cx, cy) = Hex.Center(q, r);
        // Friends arriving on the same spot stand in a small ring round it, where there is floor to stand on.
        int n = to.States.Count;
        float x = cx, y = cy;
        if (n > 0)
        {
            float angle = n * 2.4f, ring = Hex.Width * 0.45f;
            float rx = cx + MathF.Cos(angle) * ring, ry = cy + MathF.Sin(angle) * ring;
            if (to.World.FloorBelowAtPixel(rx, ry, (spot?.Level ?? 0) + 0.5f) != IslandWorld.NoGround) { x = rx; y = ry; }
        }
        var s = t.State;
        s.X = x; s.Y = y; s.SafeX = cx; s.SafeY = cy;
        int floor = to.World.FloorBelowAtPixel(x, y, (spot?.Level ?? 0) + 0.5f);
        s.Z = floor != IslandWorld.NoGround ? floor : spot?.Level ?? 0;
        s.VZ = 0; s.OnGround = true; s.FallTime = 0; s.Mode = PlayerMode.Walking; s.Crouched = false; s.Sprinting = false;
        to.PutIn(t, s);

        run.Members.Add(id);
        _simOf[id] = to;
        _runOf[id] = run;
        _areaOf[id] = area.Name;
        _onExit.Add(id);   // not straight back out of an exit they happen to arrive on
        Moved?.Invoke(id, from, to);
        NamesChanged?.Invoke();
    }

    /// <summary>A player left the game. From a dungeon they are first put back where they went in, so that is where they are saved.</summary>
    public void RemovePlayer(int id)
    {
        if (_runOf.TryGetValue(id, out var run))
        {
            var from = SimOf(id);
            if (from.TakeOut(id) is { } t) Home.PutIn(t, BackHome(id, t.State));
            Forget(id, run, left: true);
        }
        Home.RemovePlayer(id);
    }

    // ---------------------------------------------------------------- chat

    /// <summary>
    /// A player typed a line into the chat: the commands that move between worlds are answered here, everything else
    /// by the world they are in (<see cref="HostSim.Say"/>).
    /// </summary>
    public string? Say(int id, string raw, out string? reply)
    {
        reply = null;
        string line = Chat.Clean(raw);
        var sim = SimOf(id);
        if (line.Length == 0 || line[0] != '/' || !sim.States.ContainsKey(id)) return sim.Say(id, raw, out reply);
        var parts = line.Split(' ', 2);
        string rest = parts.Length == 2 ? parts[1].Trim() : "";
        switch (parts[0].ToLowerInvariant())
        {
            case "/dungeon":
                if (rest.StartsWith("join", StringComparison.OrdinalIgnoreCase) && (rest.Length == 4 || rest[4] == ' '))
                {
                    string who = rest[4..].Trim();
                    var friend = Names.FirstOrDefault(n => n.Value.Length > 0 && string.Equals(n.Value, who, StringComparison.OrdinalIgnoreCase));
                    // With no name: whoever is in a dungeon, if that is one player's run only.
                    if (who.Length == 0 && _runs.Count(r => !r.Members.Contains(id)) == 1) reply = Join(id, _runs.First(r => !r.Members.Contains(id)).Members.First()).Note;
                    else if (who.Length == 0) reply = "Whose? /dungeon join PLAYER.";
                    else reply = friend.Key == 0 ? $"Nobody here is called {who}." : Join(id, friend.Key).Note;
                }
                else reply = Enter(id, rest).Note;
                return null;
            case "/leave":
                reply = Leave(id) ? "You leave the dungeon." : "You are not in a dungeon.";
                return null;
            default:
                return sim.Say(id, raw, out reply);
        }
    }

    // ---------------------------------------------------------------- tick

    /// <summary>
    /// One tick of every world with someone in it (the sandbox world always): the host's own input goes to the world
    /// the host is in. Then anyone who has walked onto an exit is taken where it leads.
    /// </summary>
    public void Step(float moveX, float moveY, bool jump, float clockScale = 1f, bool sprint = false, bool crouch = false)
    {
        foreach (var sim in Sims.ToList())
            if (sim == Home || sim.HasPlayers) sim.Step(moveX, moveY, jump, sim == Home ? clockScale : 0f, sprint, crouch);
        TakeExits();
    }

    void TakeExits()
    {
        if (_runOf.Count == 0) return;
        foreach (var (id, run) in _runOf.ToList())
        {
            var sim = SimOf(id);
            if (!sim.States.TryGetValue(id, out var s) || run.Def.Area(_areaOf.GetValueOrDefault(id, "")) is not { } area) continue;
            var (oq, or) = sim.World.CanvasOrigin;
            var (pq, pr) = Hex.FromPixel(s.X, s.Y);
            Marker? under = null;
            foreach (var m in area.Markers)
                if (m.Kind == MarkerKind.Exit && m.Q + oq == pq && m.R + or == pr && MathF.Abs(s.Z - m.Level) < 0.6f) { under = m; break; }
            if (under == null) { _onExit.Remove(id); continue; }
            if (s.Mode != PlayerMode.Walking || !s.OnGround || _onExit.Contains(id)) continue;
            if (under.TargetArea.Length == 0) Leave(id);
            else if (run.Def.Area(under.TargetArea) is { } next) GoInto(id, run, next, under.TargetArrival);
            else _onExit.Add(id);   // leads nowhere: nothing happens (the builder's checks say so)
        }
    }

    // ---------------------------------------------------------------- saving

    /// <summary>The sandbox world as it stands, to write to disk. Players in a dungeon are saved where they went in.</summary>
    public WorldSave ToSave()
    {
        var inside = new List<PlayerSave>();
        foreach (var (id, sim) in _simOf)
        {
            string name = sim.Names.GetValueOrDefault(id, "");
            if (id != HostSim.HostId && name.Length == 0) continue;
            if (sim.States.TryGetValue(id, out var s) && sim.InventoryOf(id) is { } inv)
                inside.Add(WorldSave.PlayerOf(name, id == HostSim.HostId, BackHome(id, s), inv));
        }
        return Home.ToSave(inside);
    }
}
