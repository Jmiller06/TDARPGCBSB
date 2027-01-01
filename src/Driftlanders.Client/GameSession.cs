using Driftlanders.Core.Canvas;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using LiteNetLib;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// One running world on this machine, as host, client or single player.
///
/// The rules live in Driftlanders.Core: a host (and single player) runs a
/// <see cref="HostSim"/>; a client predicts its own movement with
/// <see cref="ClientPrediction"/> and draws other players slightly in the
/// past. This class only wires those to the network, the frame timing and
/// the things the renderer needs (swings, shakes, who to draw where).
/// </summary>
public sealed partial class GameSession : IDisposable
{
    const int HostId = HostSim.HostId;
    const float InterpDelayTicks = 3f;   // draw remote players ~100 ms in the past
    const float FastTimeScale = 40f;

    readonly LaunchOptions _options;
    /// <summary>Null in single player: the world runs locally with no socket open.</summary>
    readonly NetLink? _net;
    public bool IsHost => _net?.IsHost ?? true;
    public bool IsOffline => _net == null;
    public IslandWorld? World
    {
        get => _world;
        private set { _world = value; if (value != null) value.Edits.BeforeApply = BeforeEdit; }
    }
    IslandWorld? _world;
    /// <summary>The clock of the world this player is in (a dungeon area has one of its own, standing still).</summary>
    public DayNightClock Clock => _host?.Clock ?? _clock;
    readonly DayNightClock _clock = new();
    public string Status { get; private set; } = "Connecting...";
    /// <summary>Set when the session should end, with the reason shown in the menu.</summary>
    public string? EndReason { get; private set; }

    int _myId;
    double _accumulator;
    double _now;                         // seconds since the session started
    double _myLastUse = -10;
    string _myName = "";

    /// <summary>Host and single player: the rules and everyone's true state in the world this player is in now.</summary>
    HostSim? _host;
    /// <summary>Host and single player: every world this machine runs (0.5.1), the sandbox world and the dungeon areas being played.</summary>
    HostRealm? _realm;
    /// <summary>Which of the host's worlds this player is in: 0 the sandbox world, others dungeon areas.</summary>
    int _worldId;
    /// <summary>The dungeon area this player is in, or null in the sandbox world.</summary>
    public string? AreaName { get; private set; }
    /// <summary>The Dungeon Builder's Test Play: the dungeon being tried out. Leaving it ends the test.</summary>
    public Driftlanders.Core.Dungeons.DungeonDef? Testing { get; private set; }
    /// <summary>Test Play: the player walked out of the dungeon (or left it), so the test is over.</summary>
    public bool TestOver { get; private set; }
    /// <summary>Counts up each time this player is put into another world, for the game to rebuild what it draws with.</summary>
    public int WorldChanges { get; private set; }
    DemoScenes? _demo;

    // Client only.
    ClientPrediction? _prediction;
    PlayerState _localPrev;
    int _inputSeq;
    readonly List<InputFrame> _recentInputs = new();
    readonly Dictionary<int, List<(int Tick, PlayerState State)>> _remoteHistory = new();
    float _renderTick;
    int _latestTick = -1;
    readonly Dictionary<int, string> _clientNames = new();   // the host's latest list
    readonly Dictionary<int, ItemId> _clientHeld = new();    // the host's latest list, plus my own
    readonly Dictionary<int, Equipment> _clientWorn = new();   // what the others wear, from the latest snapshot (0.3.3)
    readonly List<KeyValuePair<int, PlayerState>> _dropPlayers = new();   // scratch list

    readonly List<PlayerVisual> _visuals = new();

    IReadOnlyDictionary<int, string> Names => _realm != null ? _hostNames : _clientNames;
    readonly Dictionary<int, string> _hostNames = new();   // host: everyone's name, whichever world they are in
    IReadOnlyDictionary<int, ItemId> Held => _host?.Held ?? _clientHeld;
    readonly HashSet<int> _clientOffOut = new();   // the host's latest list of who holds Alt, plus me (0.4.1)
    bool OffOut(int id) => _host != null ? _host.OffOut.Contains(id) : _clientOffOut.Contains(id);

    /// <summary>This player's items. On a client it's the host's latest copy.</summary>
    public Inventory MyInventory { get; private set; } = new();

    /// <summary>Trees recently hit, and until when they shake (session seconds).</summary>
    public readonly Dictionary<(int, int), double> TreeShakeUntil = new();
    /// <summary>Players recently swinging an axe, and when the swing started.</summary>
    public readonly Dictionary<int, double> SwingStart = new();
    /// <summary>The tool each player last swung, for drawing the swing.</summary>
    public readonly Dictionary<int, ItemId> SwingItem = new();
    /// <summary>Hexes of ground recently hit with a tool, and until when they jolt (session seconds).</summary>
    public readonly Dictionary<(int, int, int), double> GroundHitUntil = new();
    /// <summary>Smoke from kilns (0.2.4): the kiln's cell and when a craft in it made it puff.</summary>
    public readonly List<(int Q, int R, int Level, double At)> KilnPuffs = new();
    /// <summary>Things nothing breaks that a tool just struck (0.4.2): the cell and when, for the blue shimmer.</summary>
    public readonly List<(int Q, int R, int Level, double At)> Shimmers = new();
    public double Now => _now;
    public const double SwingSeconds = 0.25;
    /// <summary>Weapon swings through the air: when each player's last one started, and which way (radians, world space).</summary>
    public readonly Dictionary<int, (double At, float Angle)> SlashStart = new();

    GameSession(LaunchOptions options, NetLink? net)
    {
        _options = options;
        _net = net;
        if (net == null) return;
        net.Received += OnReceived;
        if (net.IsHost)
        {
            net.PeerJoined += OnPeerJoined;
            net.PeerLeft += OnPeerLeft;
        }
        else
        {
            net.Connected += () => Status = "Connected, waiting for the world...";
            net.Disconnected += reason => EndReason ??= reason;
        }
    }

    // ---------------------------------------------------------------- starting

    /// <param name="save">A saved world to carry on from, or null for a new one grown from the seed.</param>
    public static (GameSession? Session, string? Error) Host(LaunchOptions options, int port, int seed, string name = "", WorldSave? save = null)
    {
        var (link, error) = NetLink.Host(port);
        if (link == null) return (null, error);
        var s = new GameSession(options, link) { _myId = HostId, Status = "", _myName = name };
        // Friends over the internet need the port sent on to this PC: ask the router to do it.
        if (!options.NoUpnp) s.Forward = new PortForward(port);
        s.StartWorld(seed, save);
        Console.WriteLine($"[drift] hosting on port {port}, seed {s.World!.Seed}{(save != null ? " (saved world)" : "")}");
        return (s, null);
    }

    /// <summary>
    /// Single player: the same host simulation, minus the network. Nothing is
    /// opened, so it works with no connection and no firewall prompt.
    /// </summary>
    public static GameSession Solo(LaunchOptions options, int seed, string name = "", WorldSave? save = null)
    {
        var s = new GameSession(options, null) { _myId = HostId, Status = "", _myName = name };
        s.StartWorld(seed, save);
        Console.WriteLine($"[drift] single player, seed {s.World!.Seed}{(save != null ? " (saved world)" : "")}");
        return s;
    }

    /// <summary>
    /// A Creator Canvas (Miller, 0.4.2): a flat patch of ground to design structures on, offline, at noon, with
    /// every placeable in hand. <paramref name="start"/>, if given, is built on it to begin with.
    /// </summary>
    /// <param name="area">A dungeon area to build in (0.5.1): the canvas takes its size, surroundings and light, and starts with what it holds.</param>
    public static GameSession Canvas(LaunchOptions options, Blueprint? start, string name = "", Driftlanders.Core.Dungeons.AreaDef? area = null)
    {
        var s = new GameSession(options, null) { _myId = HostId, Status = "", _myName = name };
        s._clock.TimeOfDay = options.StartTime ?? (area is { Dark: true } ? 0f : 0.5f);
        s.World = area != null ? area.CreateWorld(edit: true) : IslandWorld.CreateCanvas();
        if (start != null) { var (oq, or) = s.World.CanvasOrigin; start.ApplyTo(s.World, oq, or); }
        var host = s.Adopt(new HostSim(s.World, s._clock));
        host.AddPlayer(HostId);
        s.MyInventory = host.InventoryOf(HostId)!;
        if (area == null) s._demo = DemoScenes.Start(host, options);   // test aid: a demo scene set up on the canvas
        host.SetHostName(name);
        Console.WriteLine($"[drift] creator canvas{(start is { IsEmpty: false } ? $", {start.Edits.Count} edits loaded" : "")}");
        return s;
    }

    /// <summary>On a Creator Canvas: everything built on it, as a structure.</summary>
    public Blueprint? CanvasBlueprint(string name = "") => World is { IsCanvas: true } w ? Blueprint.Capture(w, name) : null;

    public static (GameSession? Session, string? Error) Join(LaunchOptions options, string address, int port, string name = "")
    {
        var (link, error) = NetLink.Join(address, port);
        if (link == null) return (null, error);
        var s = new GameSession(options, link) { Status = $"Connecting to {address}:{port}...", _myName = name };
        Console.WriteLine($"[drift] joining {address}:{port}");
        return (s, null);
    }

    /// <summary>
    /// The Dungeon Builder's Test Play (0.5.1): a dungeon played alone and offline, going in at <paramref name="area"/>,
    /// by the very same rules as a dungeon entered from a world. The world outside is a bare stand-in that nobody
    /// sees: walking out of the dungeon (or /leave) ends the test (<see cref="TestOver"/>).
    /// </summary>
    public static GameSession TestPlay(LaunchOptions options, Driftlanders.Core.Dungeons.DungeonDef dungeon, string area, string name = "")
    {
        var s = new GameSession(options, null) { _myId = HostId, Status = "", _myName = name, Testing = dungeon };
        s.World = new IslandWorld(1);
        var host = s.Adopt(new HostSim(s.World, s._clock));
        s._realm!.DungeonByName = asked => string.Equals(asked, dungeon.Name, StringComparison.OrdinalIgnoreCase) ? dungeon : GameData.LoadDungeon(asked);
        host.ExtraStartItems.AddRange(options.Give);
        host.AddPlayer(HostId);
        s.MyInventory = host.InventoryOf(HostId)!;
        host.SetHostName(name);
        var (ok, note) = s._realm.Enter(HostId, dungeon, area);
        if (!ok) { s.TestOver = true; s.EndReason = note; }
        Console.WriteLine($"[drift] test play of {dungeon.Name}, area {s.AreaName ?? "-"}");
        return s;
    }

    /// <summary>Host: takes a world's rules as the world everyone starts in, and listens to everything the host runs.</summary>
    HostSim Adopt(HostSim home)
    {
        _host = home;
        var realm = _realm = new HostRealm(home);
        realm.InventoryChanged += SendInventory;
        realm.NamesChanged += SendNames;
        realm.HeldChanged += SendHeld;
        realm.DropsChanged += sim => SendDrops(sim);
        realm.EditsApplied += OnHostEdits;
        realm.Moved += OnMoved;
        realm.LeftDungeon += id => { if (id == HostId && Testing != null) TestOver = true; };
        return home;
    }

    /// <summary>Host: build the world, new or from a save, and put the host in it.</summary>
    void StartWorld(int seed, WorldSave? save)
    {
        if (save == null)
        {
            if (_options.StartTime is { } tod) _clock.TimeOfDay = tod;
            World = new IslandWorld(seed);
            if (!_options.NoAltar) Driftlanders.Core.Canvas.Landmarks.Raise(World, System.Array.Empty<EditOp>());
        }
        else World = save.Restore(_clock, landmarks: true);

        var host = Adopt(new HostSim(World, _clock));
        host.StructureByName = GameData.LoadStructure;
        if (!_options.NoQuestFolder) GameData.LoadQuests();   // the designer's quests folder (0.5.2), beside the built-in ones
        host.ReloadQuests = () => { string said = GameData.LoadQuests(); SendQuests(); return said; };
        _realm!.DungeonByName = GameData.LoadDungeon;
        host.ExtraStartItems.AddRange(_options.Give);
        if (_options.StartLogs > 0) host.ExtraStartItems.Add((ItemId.OakLog, _options.StartLogs));
        if (_options.StartLogs > 0 && System.Enum.TryParse<ItemId>(_options.Select, true, out var held) && held is not (ItemId.None or ItemId.OakLog)) host.ExtraStartItems.Add((held, _options.StartLogs));   // (--select: some of what is held, too)

        host.AddPlayer(HostId);
        MyInventory = host.InventoryOf(HostId)!;
        _demo = DemoScenes.Start(host, _options);
        // Test aid (0.4.3): stand on a hex this far from the spawn hex (on the altar, by the Herald), on top of what is there
        // (or, with a third number, on the highest floor no higher than that: in a cave).
        if (_options.StandAt is { } at)
        {
            var (sq, sr) = World.SpawnTile;
            var (sx, sy) = Hex.Center(sq + at.Dq, sr + at.Dr);
            var st = host.States[HostId];
            st.X = sx; st.Y = sy + 4f; st.Z = World.FloorBelowAtPixel(sx, sy + 4f, at.Under);
            st.SafeX = st.X; st.SafeY = st.Y;
            host.SetState(HostId, st);
        }
        // Test aid: stand just behind (north of) ground that is a set number of levels higher.
        if (_options.DemoLedge > 0)
        {
            var (sq, sr) = World.SpawnTile;
            bool found = false;
            for (int ring = 1; ring < 40 && !found; ring++)
                for (int q = sq - ring; q <= sq + ring && !found; q++)
                    for (int r = sr - ring; r <= sr + ring && !found; r++)
                    {
                        int top = World.ColumnTop(q, r);
                        if (top == IslandWorld.NoGround || World.TreeAt(q, r) != null || World.TreeAt(q, r + 1) != null) continue;
                        if (World.ColumnTop(q, r + 1) != top + _options.DemoLedge || World.ColumnTop(q - 1, r + 1) != top + _options.DemoLedge) continue;
                        var (cx, cy) = Hex.Center(q, r);
                        var st = PlayerState.SpawnAt(cx - 2, cy + 5);
                        st.Z = top;
                        host.SetState(HostId, st);
                        found = true;
                    }
        }
        // Test aid: a Doom Dropper already on its way down, or (ground) one sitting a little way off.
        if (_options.Doom is "ground" or "dazed") { var me = host.States[HostId]; int dropper = World.Mobs.AddDropper(me.X + 46f, me.Y + 10f, me.Z); if (_options.Doom == "dazed") World.Mobs.Daze(dropper); }
        else if (_options.Doom != null) { World.Mobs.DropOn(World, HostId, host.States[HostId]); if (float.TryParse(_options.Doom, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float skip)) for (float t = 0; t < skip; t += SimConfig.TickSeconds) World.Mobs.Step(World, SimConfig.TickSeconds, host.States, false); }
        // Test aid: experience to start with.
        foreach (var name in _options.Wear)
            if (Enum.TryParse<ItemId>(name, true, out var wear)) { host.InventoryOf(HostId)!.Add(wear); host.Equip(HostId, wear); }
        if (_options.StartXp > 0) { var me = host.States[HostId]; Progression.Award(ref me, _options.StartXp); me.Health = me.MaxHealth; host.SetState(HostId, me); }
        // Test aid: talent ranks bought with those levels' points (0.4.1), in the order given.
        foreach (var part in (_options.Learn ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            var bits = part.Split(':');
            if (!Enum.TryParse<Talent>(bits[0], true, out var t)) continue;
            int n = bits.Length > 1 && int.TryParse(bits[1], out var k) ? k : 1;
            for (int i = 0; i < n; i++) host.LearnTalent(HostId, t);
        }
        // Test aid: Night Grablins in a ring round the spawn point; "N:joy" gives the first a prize, "N:stalk" sets them on you.
        if (_options.Grablins is { } grablins)
        {
            var parts = grablins.Split(':');
            int.TryParse(parts[0], out int count);
            World.Mobs.GrablinsOut = false;
            for (int i = 0; i < count; i++)
            {
                var me = host.States[HostId];
                float a = i * 2.4f + 0.3f, ring = 40f + 8f * (i % 3);
                float x = me.X + MathF.Cos(a) * ring, y = me.Y + MathF.Sin(a) * ring;
                int top = World.ColumnTopAtPixel(x, y);
                if (top == IslandWorld.NoGround) continue;
                int id = World.Mobs.AddGrablin(x, y, top, parts.Length > 1 && parts[1] == "stalk" ? HostId : 0);
                if (i == 0 && parts.Length > 1 && parts[1] == "joy") World.Mobs.Change<Grablin>(id, g => { g.Held = Driftlanders.Core.Items.ItemId.Torch; g.HeldCount = 1; g.Act = MobAct.Joy; g.CircleX = x + 16; g.CircleY = y; });
                if (parts.Length > 1 && parts[1] == "poof") World.Mobs.Change<Grablin>(id, g => { g.Act = MobAct.Poof; g.ActTime = Grablin.PoofSeconds * (0.5f + 0.15f * i); });
            }
        }
        // Test aid: a Stone Node and both sizes of Stone Hermit passing for one beside you ("nodes"), or a hermit just struck by you.
        if (_options.Hermit is { } hermit)
        {
            var me = host.States[HostId];
            var (hq, hr) = Hex.FromPixel(me.X, me.Y);
            void Node(int dq, int dr, BlockKind kind) { if (World.ColumnTop(hq + dq, hr + dr) is var top && top != IslandWorld.NoGround) host.ApplyEdit(new EditOp(EditKind.PlaceBlock, hq + dq, hr + dr, Data: (byte)kind, Level: top)); }
            Node(-2, 1, BlockKind.SmallHermitNode); Node(0, 1, BlockKind.StoneNode); Node(2, -1, BlockKind.BigHermitNode);
            // (Where the ground between is level, so it has room to charge.)
            for (int i = 0; hermit != "nodes" && i < 12; i++)
            {
                float a = i * MathF.PI / 6f, ux = MathF.Cos(a), uy = MathF.Sin(a);
                bool level = true;
                for (float d = 8f; d <= 56f; d += 8f) level &= World.ColumnTopAtPixel(me.X + ux * d, me.Y + uy * d) == (int)me.Z;
                if (!level && i < 11) continue;
                World.Mobs.AddHermit(me.X + ux * 44f, me.Y + uy * 44f, me.Z, big: true, struckBy: HostId, damage: 8);
                break;
            }
        }
        // Test aid: Sporks in a ring round the spawn point.
        for (int i = 0; i < _options.StartSporks; i++)
        {
            var me = host.States[HostId];
            float a = i * 2.4f + 0.6f, ring = 44f + 10f * (i % 3);
            float x = me.X + MathF.Cos(a) * ring, y = me.Y + MathF.Sin(a) * ring;
            if (World.ColumnTopAtPixel(x, y) is var top && top != IslandWorld.NoGround) World.Mobs.Add(MobKind.Spork, x, y, top);
        }
        if (save != null) host.RestorePlayers(save);
        host.SetHostName(_myName);
    }

    /// <summary>Host: the world as it stands, to write to disk. Players who left are kept in it.</summary>
    public WorldSave? ToSave() => _realm?.ToSave();

    /// <summary>Host of a shared world: the try at opening the port on the router, for the menu to report.</summary>
    public PortForward? Forward { get; private set; }

    public void Dispose()
    {
        Forward?.Dispose();
        _net?.Dispose();
    }

    public int MyId => _myId;
    public int PlayerCount => _realm != null ? _realm.Sims.Sum(sim => sim.States.Count) : _remoteHistory.Count + (_prediction != null ? 1 : 0);
    public PlayerState? MyState => _host != null ? (_host.States.TryGetValue(HostId, out var s) ? s : null) : _prediction?.State;
    public ClientPrediction? Prediction => _prediction;
    public int Tick => _host?.Tick ?? _latestTick;
    public int Ping => _net?.Ping ?? 0;

    /// <summary>Everyone's current state (host: true; client: predicted self plus latest snapshot), for placement checks.</summary>
    public IEnumerable<PlayerState> AllPlayers()
    {
        if (_host != null) { foreach (var s in _host.States.Values) yield return s; yield break; }
        if (_prediction != null) yield return _prediction.State;
        foreach (var h in _remoteHistory.Values) if (h.Count > 0) yield return h[^1].State;
    }

    // ---------------------------------------------------------------- effects

    void StartSwing(int id, ItemId item)
    {
        if (ItemCatalog.ToolOf(item) == ToolKind.None) return;
        SwingStart[id] = _now;
        SwingItem[id] = item;
    }

    /// <summary>Effects of an edit, on every machine.</summary>
    void OnEditEffect(EditOp op)
    {
        EditSound(op);
        if (op.Kind == EditKind.ChopHit)
        {
            TreeShakeUntil[(op.Q, op.R)] = _now + 0.3;
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.DigHit)
        {
            GroundHitUntil[(op.Q, op.R, op.Level)] = _now + 0.1;
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.Shimmer)
        {
            Shimmers.RemoveAll(p => _now - p.At > WorldRenderer.ShimmerSeconds || (p.Q, p.R, p.Level) == (op.Q, op.R, op.Level));
            Shimmers.Add((op.Q, op.R, op.Level, _now));
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.Swing)
        {
            // A swing through the air: the arc shows for everyone, the swinger included.
            SlashStart[op.Peer] = (_now, op.Q * MathF.PI / 180f);
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.RemoveTree) TreeShakeUntil.Remove((op.Q, op.R));
        else if (op.Kind == EditKind.Dawn) DawnAt = _now;
        else if (op.Kind == EditKind.KilnPuff)
        {
            KilnPuffs.RemoveAll(p => _now - p.At > WorldRenderer.PuffSeconds);
            KilnPuffs.Add((op.Q, op.R, op.Level, _now));
        }
    }

    // ---------------------------------------------------------------- loop and drawing

    /// <summary>
    /// Runs network events and as many fixed 30 Hz ticks as the frame time
    /// covers. <paramref name="worldMove"/> is already in world space.
    /// </summary>
    bool _jumpLatch;

    /// <summary>Shift (sprint) and Ctrl (crouch) as held this frame.</summary>
    bool _sprint, _crouch;

    public void Update(double dt, Vector2 worldMove, bool jump, bool fastTime, bool sprint = false, bool crouch = false)
    {
        _sprint = sprint;
        _crouch = crouch;
        // Remember a jump press until the next tick, so a quick tap between ticks isn't lost.
        _jumpLatch |= jump;
        _now += dt;
        Sfx.Advance(dt);
        _soundDt = (float)dt;
        _net?.Poll();
        if (World == null) return;
        WorldSounds();

        _accumulator += dt;
        int steps = 0;
        while (_accumulator >= SimConfig.TickSeconds && steps < 5)
        {
            _accumulator -= SimConfig.TickSeconds;
            steps++;
            if (IsHost) HostTick(worldMove, _jumpLatch, fastTime);
            else ClientTick(worldMove, _jumpLatch);
            _jumpLatch = false;
        }
        if (steps == 5) _accumulator = 0; // too far behind (debugger pause, window drag): skip ahead

        if (!IsHost)
        {
            // Trail the newest snapshot so remote players move smoothly between two known positions.
            _renderTick += (float)dt * SimConfig.TicksPerSecond;
            float target = _latestTick - InterpDelayTicks;
            if (Math.Abs(target - _renderTick) > 15f) _renderTick = target;
            else _renderTick += (target - _renderTick) * 0.05f;
        }
    }
}
