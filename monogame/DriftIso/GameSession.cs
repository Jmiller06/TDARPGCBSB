using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Drift.Core.Items;
using Drift.Core.Net;
using Drift.Core.Save;
using Drift.Core.Sim;
using Drift.Core.World;
using LiteNetLib;
using LiteNetLib.Utils;
using Microsoft.Xna.Framework;

namespace Drift.Iso;

/// <summary>
/// One running world, as host or client. The rules (PlayerSim, ClientPrediction,
/// HostInputQueue, Snapshot) are the shared Drift.Core code, and only the
/// transport and timing are MonoGame/LiteNetLib specific.
///
/// Host-authoritative: the host simulates every player and sends a snapshot
/// to everyone each tick. Clients send only their inputs, predict their own
/// movement, and draw other players slightly in the past.
/// </summary>
public sealed class GameSession : IDisposable
{
    const int HostId = 1;
    const int InputRedundancy = 3;       // resend recent inputs to survive packet loss
    const float InterpDelayTicks = 3f;   // draw remote players ~100 ms in the past
    const float FastTimeScale = 40f;

    readonly LaunchOptions _options;
    /// <summary>Null in single player: the world runs locally with no socket open.</summary>
    readonly NetLink? _net;
    public bool IsHost => _net?.IsHost ?? true;
    public bool IsOffline => _net == null;
    public IslandWorld? World { get; private set; }
    public readonly DayNightClock Clock = new();
    public string Status { get; private set; } = "Connecting...";
    /// <summary>Set when the session should end, with the reason shown in the menu.</summary>
    public string? EndReason { get; private set; }

    int _myId;
    int _tick;
    int _inputSeq;
    double _accumulator;
    readonly List<InputFrame> _recentInputs = new();

    // Host only.
    readonly SortedDictionary<int, PlayerState> _states = new();
    readonly Dictionary<int, PlayerState> _prevStates = new();
    readonly Dictionary<int, HostInputQueue> _queues = new();
    int _joinCount;

    // Client only.
    ClientPrediction? _prediction;
    PlayerState _localPrev;
    readonly Dictionary<int, List<(int Tick, PlayerState State)>> _remoteHistory = new();
    float _renderTick;
    int _latestTick = -1;

    readonly List<PlayerVisual> _visuals = new();

    // Items and world changes.
    readonly Dictionary<int, Inventory> _inventories = new();   // host: everyone's
    readonly Dictionary<int, double> _lastUse = new();          // host: per player, in session seconds
    readonly List<EditOp> _pendingEdits = new();                // host: to broadcast this tick
    double _myLastUse = -10;
    // Names and saving.
    string _myName = "";
    readonly Dictionary<int, string> _names = new();            // everyone here, by peer id ("" if they set none)
    /// <summary>Host: players who aren't here now, by name, to give back their spot and items when they return.</summary>
    readonly Dictionary<string, PlayerSave> _away = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<int> _greeted = new();                     // host: peers whose first Hello we've had
    int _dropsSent;                                             // host: Drops.Version last broadcast
    readonly List<KeyValuePair<int, PlayerState>> _dropPlayers = new();   // client: scratch list
    double _now;                                                // seconds since the session started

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
    public double Now => _now;
    public const double SwingSeconds = 0.25;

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

    /// <summary>Host: build the world, new or from a save, and put the host in it.</summary>
    void StartWorld(int seed, WorldSave? save)
    {
        if (save == null)
        {
            if (_options.StartTime is { } tod) Clock.TimeOfDay = tod;
            World = new IslandWorld(seed);
            AddPlayer(HostId);
        }
        else
        {
            World = save.Restore(Clock);
            _dropsSent = World.Drops.Version;
            AddPlayer(HostId);
            foreach (var p in save.Players)
            {
                if (p.IsHost) PutBack(HostId, p);
                else if (p.Name.Length > 0) _away[p.Name] = p;
            }
        }
        _names[HostId] = _myName;
    }

    /// <summary>Host: a returning player gets their saved place and items.</summary>
    void PutBack(int id, PlayerSave p)
    {
        _states[id] = p.State;
        _prevStates[id] = p.State;
        _inventories[id].CopyFrom(p.Inventory);
        _inventories[id].EnsureStarterTools();   // saves from before a tool existed
    }

    /// <summary>Host: the world as it stands, to write to disk. Players who left are kept in it.</summary>
    public WorldSave? ToSave()
    {
        if (!IsHost || World == null) return null;
        var save = WorldSave.Capture(World, Clock);
        foreach (var (id, s) in _states)
        {
            string name = _names.GetValueOrDefault(id, "");
            if (id != HostId && name.Length == 0) continue;   // nameless guests can't be matched up later
            save.Players.Add(WorldSave.PlayerOf(name, id == HostId, s, _inventories[id]));
        }
        foreach (var p in _away.Values)
            if (!save.Players.Exists(q => !q.IsHost && string.Equals(q.Name, p.Name, StringComparison.OrdinalIgnoreCase))) save.Players.Add(p);
        return save;
    }

    /// <summary>Change the name others see for this player.</summary>
    public void SetMyName(string name)
    {
        _myName = name;
        if (IsHost) { _names[HostId] = name; SendNames(); }
        else if (World != null) SendHello();
    }

    void SendHello()
    {
        var w = _net!.Begin(NetLink.Msg.Hello);
        w.Put(_myName);
        _net.SendAll(DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host: tell everyone who is who.</summary>
    readonly Dictionary<int, ItemId> _held = new();   // what each player has selected on their toolbar, shown in their hand

    /// <summary>Tell everyone which item is in your hand (the one selected on the toolbar, if you have any).</summary>
    public void SetHeld(ItemId item)
    {
        if (_held.GetValueOrDefault(_myId) == item) return;
        _held[_myId] = item;
        if (IsHost) SendHeld();
        else if (_net != null)
        {
            var w = _net.Begin(NetLink.Msg.Held);
            w.Put((byte)item);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
    }

    void SendHeld()
    {
        if (_net == null || _net.PeerCount == 0) return;
        var w = _net.Begin(NetLink.Msg.Held);
        w.Put((byte)_held.Count);
        foreach (var (id, item) in _held) { w.Put(id); w.Put((byte)item); }
        _net.SendAll(DeliveryMethod.ReliableOrdered);
    }

    void SendNames()
    {
        SendHeld();
        if (_net == null || _net.PeerCount == 0) return;
        var w = _net.Begin(NetLink.Msg.Names);
        w.Put((byte)_names.Count);
        foreach (var (id, name) in _names) { w.Put(id); w.Put(name); }
        _net.SendAll(DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host: a player says who they are. The first time, they get back what a player of that name left behind.</summary>
    void HostHello(int id, string raw)
    {
        if (!_states.ContainsKey(id)) return;
        string name = GameData.CleanName(raw);
        _names[id] = name;
        if (_greeted.Add(id) && name.Length > 0 && _away.Remove(name, out var saved))
        {
            PutBack(id, saved);
            SendInventory(id);
            Console.WriteLine($"[drift] player {id} is {name}, back where they left off");
        }
        SendNames();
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

    public static (GameSession? Session, string? Error) Join(LaunchOptions options, string address, int port, string name = "")
    {
        var (link, error) = NetLink.Join(address, port);
        if (link == null) return (null, error);
        var s = new GameSession(options, link) { Status = $"Connecting to {address}:{port}...", _myName = name };
        Console.WriteLine($"[drift] joining {address}:{port}");
        return (s, null);
    }

    /// <summary>Host of a shared world: the try at opening the port on the router, for the menu to report.</summary>
    public PortForward? Forward { get; private set; }

    public void Dispose()
    {
        Forward?.Dispose();
        _net?.Dispose();
    }

    public int MyId => _myId;
    public int PlayerCount => IsHost ? _states.Count : _remoteHistory.Count + (_prediction != null ? 1 : 0);
    public PlayerState? MyState => IsHost ? (_states.TryGetValue(HostId, out var s) ? s : null) : _prediction?.State;
    public ClientPrediction? Prediction => _prediction;
    public int Tick => IsHost ? _tick : _latestTick;
    public int Ping => _net?.Ping ?? 0;

    // ---------------------------------------------------------------- host

    void OnPeerJoined(int id)
    {
        Console.WriteLine($"[drift] player {id} joined");
        AddPlayer(id);
        var w = _net!.Begin(NetLink.Msg.Welcome);
        w.Put(id);
        w.Put(World!.Seed);
        w.Put(_tick);
        _net.SendTo(id, DeliveryMethod.ReliableOrdered);

        // Then everything players have changed so far, and their starting items.
        w = _net.Begin(NetLink.Msg.Edits);
        w.Put(EditOp.EncodeList(World.Edits.ToOps()));
        _net.SendTo(id, DeliveryMethod.ReliableOrdered);
        SendInventory(id);
        SendDrops(id);
    }

    /// <summary>Host: send the whole list of dropped items, to one player or (0) everyone.</summary>
    void SendDrops(int to = 0)
    {
        if (_net == null || _net.PeerCount == 0) return;
        var w = _net.Begin(NetLink.Msg.Drops);
        w.Put(World!.Drops.Encode());
        if (to == 0) _net.SendAll(DeliveryMethod.ReliableOrdered);
        else _net.SendTo(to, DeliveryMethod.ReliableOrdered);
    }

    void SendInventory(int id)
    {
        if (_net == null || id == HostId || !_inventories.TryGetValue(id, out var inv)) return;
        var w = _net.Begin(NetLink.Msg.Inventory);
        w.Put(inv.Encode());
        _net.SendTo(id, DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host: one player uses an item. Validated here, whatever the client claims.</summary>
    void HostUse(int id, ItemId item)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (_now - _lastUse.GetValueOrDefault(id, -10) < SimConfig.UseCooldown * 0.8) return; // a little slack for jitter
        _lastUse[id] = _now;
        int before = inv.Version, firstEdit = _pendingEdits.Count;
        ItemUse.Use(World!, item, s, inv, Clock.TotalDays, id, _pendingEdits);
        StampHits(firstEdit, item);
        if (inv.Version != before) SendInventory(id);
    }

    /// <summary>
    /// Use the item in the selected toolbar slot (axe: chop, acorn: plant).
    /// Returns false while the cooldown is running.
    /// </summary>
    public bool UseItem(ItemId item)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < SimConfig.UseCooldown) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item); // feel instant, even before the host answers
        if (IsHost) HostUse(HostId, item);
        else
        {
            var w = _net!.Begin(NetLink.Msg.UseItem);
            w.Put((byte)item);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
        return true;
    }

    /// <summary>Host: one player crafts a recipe. Checked against what they really hold.</summary>
    void HostCraft(int id, byte recipeId, int times = 1)
    {
        if (RecipeCatalog.Get(recipeId) is not { } recipe || !_inventories.TryGetValue(id, out var inv)) return;
        if (Crafting.Craft(inv, recipe, Math.Max(1, times)) > 0) SendInventory(id);
    }

    /// <summary>Craft a recipe, up to <paramref name="times"/> times over. The result arrives in the inventory when the host has checked it.</summary>
    public void Craft(Recipe recipe, int times = 1)
    {
        if (World == null) return;
        times = Math.Clamp(times, 1, ushort.MaxValue);
        if (IsHost) HostCraft(HostId, recipe.Id, times);
        else
        {
            var w = _net!.Begin(NetLink.Msg.Craft);
            w.Put(recipe.Id);
            w.Put((ushort)times);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
    }

    /// <summary>Time between uses: quicker for putting blocks down, and for faster tools (Fero: 20% faster).</summary>
    static double CooldownFor(ItemId item)
    {
        if (!ItemCatalog.Exists(item)) return SimConfig.UseCooldown;
        var def = ItemCatalog.Get(item);
        if (def.Places != BlockKind.None || def.Fills != TileKind.Sky) return SimConfig.UseCooldown * 0.6;
        return SimConfig.UseCooldown / def.Speed;
    }

    void StartSwing(int id, ItemId item)
    {
        if (ItemCatalog.ToolOf(item) == ToolKind.None) return;
        SwingStart[id] = _now;
        SwingItem[id] = item;
    }

    /// <summary>Host: note on this use's hit effects which tool made them, so everyone draws the right swing.</summary>
    void StampHits(int firstEdit, ItemId item)
    {
        for (int i = firstEdit; i < _pendingEdits.Count; i++)
            if (_pendingEdits[i].Kind is EditKind.ChopHit or EditKind.DigHit) _pendingEdits[i] = _pendingEdits[i] with { Data = (byte)item };
    }

    /// <summary>Host: one player uses an item on the face they picked with the mouse. Validated here.</summary>
    void HostUseAt(int id, ItemId item, Pick pick)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (_now - _lastUse.GetValueOrDefault(id, -10) < CooldownFor(item) * 0.8) return;
        _lastUse[id] = _now;
        int before = inv.Version, firstEdit = _pendingEdits.Count;
        ItemUse.UseAt(World!, item, s, inv, pick, Clock.TotalDays, id, _states.Values, _pendingEdits);
        StampHits(firstEdit, item);
        if (inv.Version != before) SendInventory(id);
    }

    /// <summary>Host: one player takes the torch they picked back into their inventory.</summary>
    void HostTakeAt(int id, Pick pick)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PickUpTorch(World!, s, inv, pick, _pendingEdits);
        if (inv.Version != before) SendInventory(id);
    }

    /// <summary>Take the picked torch back into the inventory (right click with torches in hand).</summary>
    public void TakeAt(Pick pick)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (IsHost) HostTakeAt(HostId, pick);
        else
        {
            var w = _net!.Begin(NetLink.Msg.TakeAt);
            w.Put(pick.Q); w.Put(pick.R); w.Put(pick.Level);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
    }

    /// <summary>Use the selected item on the selected face: place a block against it, chop, or plant.</summary>
    public bool UseItemAt(ItemId item, Pick pick)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < CooldownFor(item)) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item);
        if (IsHost) HostUseAt(HostId, item, pick);
        else
        {
            var w = _net!.Begin(NetLink.Msg.UseAt);
            w.Put((byte)item); w.Put(pick.Q); w.Put(pick.R); w.Put(pick.Level); w.Put(pick.Side);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
        return true;
    }

    /// <summary>Host: one player runs a wall from a cell along a hex axis. Checked again here.</summary>
    void HostPlaceWall(int id, int q, int r, int level, int dir, int length)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceWall(World!, s, inv, q, r, level, dir, length, _pendingEdits);
        if (inv.Version != before) SendInventory(id);
    }

    /// <summary>Run a wall from cell (q, r, level) for length steps toward neighbour dir (0 to 5).</summary>
    public void PlaceWall(int q, int r, int level, int dir, int length)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (IsHost) HostPlaceWall(HostId, q, r, level, dir, length);
        else
        {
            var w = _net!.Begin(NetLink.Msg.PlaceWall);
            w.Put(q); w.Put(r); w.Put(level); w.Put((byte)dir); w.Put((byte)length);
            _net.SendAll(DeliveryMethod.ReliableOrdered);
        }
    }

    /// <summary>Everyone's current state (host: true; client: predicted self plus latest snapshot), for placement checks.</summary>
    public IEnumerable<PlayerState> AllPlayers()
    {
        if (IsHost) { foreach (var s in _states.Values) yield return s; yield break; }
        if (_prediction != null) yield return _prediction.State;
        foreach (var h in _remoteHistory.Values) if (h.Count > 0) yield return h[^1].State;
    }

    /// <summary>Effects of an edit, on every machine.</summary>
    void OnEditEffect(EditOp op)
    {
        if (op.Kind == EditKind.ChopHit)
        {
            TreeShakeUntil[(op.X, op.Y)] = _now + 0.3;
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.DigHit)
        {
            GroundHitUntil[(op.X, op.Y, op.Level)] = _now + 0.1;
            if (op.Peer != _myId) StartSwing(op.Peer, (ItemId)op.Data);
        }
        else if (op.Kind == EditKind.RemoveTree) TreeShakeUntil.Remove((op.X, op.Y));
    }

    void OnPeerLeft(int id)
    {
        Console.WriteLine($"[drift] player {id} left");
        // A named player's place and items wait for them, and go into the save.
        if (_names.GetValueOrDefault(id, "") is { Length: > 0 } name && _states.TryGetValue(id, out var left) && _inventories.TryGetValue(id, out var items))
            _away[name] = WorldSave.PlayerOf(name, false, left, items);
        _states.Remove(id);
        _prevStates.Remove(id);
        _queues.Remove(id);
        _inventories.Remove(id);
        _lastUse.Remove(id);
        _names.Remove(id);
        _held.Remove(id);
        _greeted.Remove(id);
        SendNames();
    }

    void AddPlayer(int id)
    {
        var (sx, sy) = World!.SpawnTile;
        // Spread arrivals in a small ring around the spawn point.
        float angle = _joinCount++ * 2.4f;
        float r = _joinCount == 1 ? 0 : 20f;
        var (cx, cy) = Hex.Center(sx, sy);
        var spawn = PlayerState.SpawnAt(cx + MathF.Cos(angle) * r, cy + MathF.Sin(angle) * r);
        _states[id] = spawn;
        _prevStates[id] = spawn;
        if (id != HostId) _queues[id] = new HostInputQueue();
        var inv = Inventory.Starter();
        foreach (var (give, n) in _options.Give) inv.Add(give, n);
        if (_options.StartLogs > 0) inv.Add(ItemId.OakLog, _options.StartLogs);
        _inventories[id] = inv;
        if (id == _myId) MyInventory = inv;
        if (id == _myId && IsHost && _options.DemoCoast > 0 && World.StartNeighbours.Count > 0)
        {
            // Walk from the middle toward that neighbour and stop two hexes short of the sky.
            var to = World.StartNeighbours[Math.Min(_options.DemoCoast, World.StartNeighbours.Count) - 1];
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
            _states[id] = spawn;
            _prevStates[id] = spawn;
        }
        if (id == _myId && IsHost && _options.DemoCave != null)
        {
            void Cell(int q, int r, int level, TileKind kind = TileKind.Sky)
            {
                var op = kind == TileKind.Sky ? new EditOp(EditKind.DigGround, q, r, Level: level) : new EditOp(EditKind.FillGround, q, r, Data: (byte)kind, Level: level);
                World.Edits.Apply(op);
                _pendingEdits.Add(op);
            }
            const int floor = -5;
            for (int level = -1; level >= floor; level--) Cell(sx, sy, level);
            if (_options.DemoCave == "tunnel")
            {
                for (int i = 1; i <= 3; i++) { Cell(sx + i, sy, floor); Cell(sx + i, sy, floor + 1); }
                Cell(sx + 2, sy - 1, floor); Cell(sx + 2, sy - 1, floor + 1);
            }
            if (_options.DemoGravel > 0)
            {
                Cell(sx, sy, floor + 2, TileKind.Stone);
                for (int i = 0; i < _options.DemoGravel; i++) Cell(sx, sy, floor + 3 + i, TileKind.Gravel);
                _demoPlug = (sx, sy, floor + 2);
            }
            spawn.Z = floor;
            if (_options.DemoCave == "tunnel" && _options.DemoGravel == 0) (spawn.X, spawn.Y) = Hex.Center(sx + 2, sy);
            _states[id] = spawn;
            _prevStates[id] = spawn;
        }
        if (id == _myId && IsHost && _options.DemoTorches)
        {
            int lv = World.NaturalHeight(sx, sy);
            void Put(int q, int r, BlockKind kind, int up = 0)
            {
                var op = new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv + up);
                World.Edits.Apply(op);
                _pendingEdits.Add(op);
            }
            // A log with a sconce on each side, a two-log post with sconces up high and a torch on top, and one on the ground.
            Put(sx + 3, sy - 1, BlockKind.OakLog);
            for (int i = 0; i < 6; i++) Put(sx + 3 + Hex.Neighbors[i].Dq, sy - 1 + Hex.Neighbors[i].Dr, BlockKindExtensions.SideTorch((i + 3) % 6));
            Put(sx - 3, sy + 1, BlockKind.OakBeam);
            Put(sx - 3, sy + 1, BlockKind.OakBeam, 1);
            Put(sx - 3, sy + 1, BlockKind.Torch, 2);
            Put(sx - 4, sy + 2, BlockKindExtensions.SideTorch(1), 1);
            Put(sx - 2, sy + 1, BlockKindExtensions.SideTorch(3), 1);
            Put(sx, sy + 2, BlockKind.Torch);
        }
        if (id == _myId && IsHost && _options.DemoWalls)
        {
            int lv = World.NaturalHeight(sx, sy);
            void Do(EditKind kind, int q, int r, int data, int up = 0)
            {
                var (hq, hr, hd) = kind == EditKind.PlaceWall ? WorldEdits.WallHome(q, r, data) : (q, r, data);
                var op = new EditOp(kind, hq, hr, Data: (byte)hd, Level: lv + up);
                World.Edits.Apply(op);
                _pendingEdits.Add(op);
            }
            Do(EditKind.PlaceBlock, sx + 2, sy - 1, (int)BlockKind.OakBeam);
            Do(EditKind.PlaceBlock, sx + 5, sy - 1, (int)BlockKind.OakBeam);
            Do(EditKind.PlaceBlock, sx, sy + 1, (int)BlockKind.OakLog);
            for (int i = 0; i < 3; i++) Do(EditKind.PlaceWall, sx + 2 + i, sy - 1, 0);          // beam to beam, south-east
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx + 2 - i, sy - 1 + i, 4);      // beam to log, south-west
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx + 5, sy - 1 + i, 5);          // beam to an empty tile, south
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx - 4 + i, sy - 1, 0);          // empty tile to empty tile
            Do(EditKind.PlaceBlock, sx - 2, sy + 2, (int)BlockKind.OakBeam);
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx - 2, sy + 2 - i, 2);          // beam, north to an empty tile (seen end on)
            // A second storey on some of them, to check that the higher wall draws over the lower one.
            Do(EditKind.PlaceBlock, sx + 2, sy - 1, (int)BlockKind.OakBeam, 1);
            Do(EditKind.PlaceBlock, sx, sy + 1, (int)BlockKind.OakLog, 1);
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx + 2 - i, sy - 1 + i, 4, 1);
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx - 4 + i, sy - 1, 0, 1);
            for (int i = 0; i < 2; i++) Do(EditKind.PlaceWall, sx + 5, sy - 1 + i, 5, 1);
        }
        for (int i = 0; id == _myId && i < _options.StartDrops; i++)
        {
            float a = i * MathF.Tau / _options.StartDrops;
            World.Drops.Spawn(i % 3 == 2 ? ItemId.OakAcorn : ItemId.OakLog, 1, cx + MathF.Cos(a) * 34f, cy + MathF.Sin(a) * 34f, 2f);
        }
    }

    readonly HashSet<(int, int)> _settled = new();
    (int Q, int R, int Level)? _demoPlug;
    readonly Dictionary<int, float> _buriedFor = new();

    void HostTick(Vector2 localMove, bool jump, bool fastTime)
    {
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            _prevStates[id] = s;
            var input = id == HostId
                ? new InputFrame(++_inputSeq, localMove.X, localMove.Y, jump)
                : _queues[id].Next();
            PlayerSim.Step(ref s, input, World!);
            _states[id] = s;
        }

        if (!_options.Still) Clock.Advance(SimConfig.TickSeconds * (fastTime ? FastTimeScale : 1f));
        _tick++;

        // Dropped items fall, slide to players near them, and get picked up.
        World!.Drops.Step(World, SimConfig.TickSeconds, _states, (peer, item, count) =>
        {
            if (!_inventories.TryGetValue(peer, out var inv)) return;
            inv.Add(item, count);
            SendInventory(peer);
        });
        if (World.Drops.Version != _dropsSent) { _dropsSent = World.Drops.Version; SendDrops(); }

        ItemUse.GrowSaplings(World!, Clock.TotalDays, _states.Values, _pendingEdits);

        if (_demoPlug is { } plug && _now > 3)
        {
            _demoPlug = null;
            var op = new EditOp(EditKind.DigGround, plug.Q, plug.R, Level: plug.Level);
            World.Edits.Apply(op);
            _pendingEdits.Add(op);
        }
        // Gravel left hanging by this tick's digging comes down, on whoever is under it.
        _settled.Clear();
        for (int i = 0; i < _pendingEdits.Count; i++)
        {
            var op = _pendingEdits[i];
            if (op.Kind is not (EditKind.DigGround or EditKind.FillGround or EditKind.RemoveBlock) || !_settled.Add((op.X, op.Y))) continue;
            foreach (var fall in GravelFall.Settle(World, op.X, op.Y, _pendingEdits))
                foreach (var id in _states.Keys.ToList())
                {
                    var s = _states[id];
                    if (GravelFall.Hit(World, ref s, fall)) _states[id] = s;
                }
            // Torches that stood on, or hung from, what just went come loose.
            ItemUse.BreakLooseTorches(World, op.X, op.Y, _pendingEdits);
        }
        // Anyone buried runs out of air.
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            float air = _buriedFor.GetValueOrDefault(id);
            if (GravelFall.Suffocate(World, ref s, ref air, SimConfig.TickSeconds)) _states[id] = s;
            _buriedFor[id] = air;
        }

        if (_pendingEdits.Count > 0)
        {
            foreach (var op in _pendingEdits) OnEditEffect(op);
            if (_net != null && _net.PeerCount > 0)
            {
                var ew = _net.Begin(NetLink.Msg.Edits);
                ew.Put(EditOp.EncodeList(_pendingEdits));
                _net.SendAll(DeliveryMethod.ReliableOrdered);
            }
            _pendingEdits.Clear();
        }

        if (_net == null || _net.PeerCount == 0) return;
        var snapshot = new Snapshot
        {
            Tick = _tick,
            TimeOfDay = Clock.TimeOfDay,
            Players = _states.Select(kv => new PlayerSnapshot(
                kv.Key, kv.Key == HostId ? _inputSeq : _queues[kv.Key].LastProcessedSeq, kv.Value)).ToList(),
        };
        var w = _net.Begin(NetLink.Msg.Snapshot);
        w.Put(snapshot.Encode());
        _net.SendAll(DeliveryMethod.Sequenced, channel: 2);
    }

    // ---------------------------------------------------------------- messages

    void OnReceived(int from, NetLink.Msg type, NetDataReader r)
    {
        try
        {
            switch (type)
            {
                case NetLink.Msg.Inputs when IsHost:
                    if (!_queues.TryGetValue(from, out var queue)) return;
                    int lastSeq = r.GetInt();
                    int count = Math.Min((int)r.GetByte(), InputRedundancy);
                    for (int i = 0; i < count; i++)
                    {
                        int seq = lastSeq - (count - 1 - i);
                        queue.Enqueue(new InputFrame(seq, r.GetFloat(), r.GetFloat(), r.GetBool()));
                    }
                    break;

                case NetLink.Msg.UseItem when IsHost:
                    HostUse(from, (ItemId)r.GetByte());
                    break;

                case NetLink.Msg.Hello when IsHost:
                    HostHello(from, r.GetString(64));
                    break;

                case NetLink.Msg.Held when IsHost:
                    {
                    var held = (ItemId)r.GetByte();
                    _held[from] = ItemCatalog.Exists(held) ? held : ItemId.None;
                    SendHeld();
                    }
                    break;

                case NetLink.Msg.Held when !IsHost:
                    {
                    int n = r.GetByte();
                    for (int i = 0; i < n; i++)
                    {
                        int who = r.GetInt();
                        var held = (ItemId)r.GetByte();
                        if (who != _myId) _held[who] = ItemCatalog.Exists(held) ? held : ItemId.None;
                    }
                    }
                    break;

                case NetLink.Msg.Names when !IsHost:
                    {
                    _names.Clear();
                    int n = r.GetByte();
                    for (int i = 0; i < n; i++) { int who = r.GetInt(); _names[who] = r.GetString(64); }
                    }
                    break;

                case NetLink.Msg.Craft when IsHost:
                    {
                    byte recipeId = r.GetByte();
                    HostCraft(from, recipeId, r.AvailableBytes >= 2 ? r.GetUShort() : 1);
                    }
                    break;

                case NetLink.Msg.PlaceWall when IsHost:
                    {
                    int q = r.GetInt(), rr = r.GetInt(), level = r.GetInt();
                    HostPlaceWall(from, q, rr, level, r.GetByte(), r.GetByte());
                    }
                    break;

                case NetLink.Msg.TakeAt when IsHost:
                    {
                    int q = r.GetInt(), rr = r.GetInt(), level = r.GetInt();
                    HostTakeAt(from, new Pick(q, rr, level));
                    }
                    break;

                case NetLink.Msg.UseAt when IsHost:
                    {
                    var item = (ItemId)r.GetByte();
                    int q = r.GetInt(), rr = r.GetInt(), level = r.GetInt();
                    sbyte side = r.GetSByte();
                    if (side >= -1 && side < Pick.WallSide + 3) HostUseAt(from, item, new Pick(q, rr, level, side));
                    }
                    break;

                case NetLink.Msg.Inventory when !IsHost:
                    if (Inventory.Decode(r.GetRemainingBytes()) is { } inv) MyInventory.CopyFrom(inv);
                    break;

                case NetLink.Msg.Drops when !IsHost:
                    World?.Drops.Decode(r.GetRemainingBytes());
                    break;

                case NetLink.Msg.Edits when !IsHost:
                    if (World == null) break;
                    if (EditOp.DecodeList(r.GetRemainingBytes()) is { } ops)
                        foreach (var op in ops) { World.Edits.Apply(op); OnEditEffect(op); }
                    break;

                case NetLink.Msg.Welcome when !IsHost:
                    _myId = r.GetInt();
                    int seed = r.GetInt();
                    _renderTick = r.GetInt();
                    World = new IslandWorld(seed);
                    Status = "";
                    Console.WriteLine($"[drift] welcomed as player {_myId} into world with seed {seed}");
                    SendHello();
                    break;

                case NetLink.Msg.Snapshot when !IsHost:
                    OnSnapshot(r.GetRemainingBytes());
                    break;
            }
        }
        catch (Exception e) when (e is ArgumentException or IndexOutOfRangeException)
        {
            // Malformed packet: ignore it rather than crash.
        }
    }

    void OnSnapshot(byte[] data)
    {
        if (World == null) return; // not welcomed yet
        var snap = Snapshot.Decode(data);
        if (snap == null || snap.Tick <= _latestTick) return;
        _latestTick = snap.Tick;
        Clock.TimeOfDay = snap.TimeOfDay;

        var present = new HashSet<int>();
        foreach (var p in snap.Players)
        {
            present.Add(p.PeerId);
            if (p.PeerId == _myId)
            {
                if (_prediction == null)
                {
                    _prediction = new ClientPrediction(World, p.State);
                    _localPrev = p.State;
                }
                else _prediction.Reconcile(p.State, p.LastInputSeq);
                continue;
            }
            if (!_remoteHistory.TryGetValue(p.PeerId, out var history))
                _remoteHistory[p.PeerId] = history = new();
            history.Add((snap.Tick, p.State));
            if (history.Count > 30) history.RemoveAt(0);
        }
        foreach (var id in _remoteHistory.Keys.Where(id => !present.Contains(id)).ToList())
            _remoteHistory.Remove(id);
    }

    void ClientTick(Vector2 localMove, bool jump)
    {
        if (_prediction == null) return;
        _localPrev = _prediction.State;
        var input = new InputFrame(++_inputSeq, localMove.X, localMove.Y, jump);
        _prediction.ApplyLocalInput(input);

        // Animate dropped items the way the host does; only the host hands them out.
        _dropPlayers.Clear();
        _dropPlayers.Add(new(_myId, _prediction.State));
        foreach (var (id, h) in _remoteHistory) if (h.Count > 0) _dropPlayers.Add(new(id, h[^1].State));
        World!.Drops.Step(World, SimConfig.TickSeconds, _dropPlayers, null);

        _recentInputs.Add(input);
        if (_recentInputs.Count > InputRedundancy) _recentInputs.RemoveAt(0);
        var w = _net!.Begin(NetLink.Msg.Inputs);
        w.Put(input.Seq);
        w.Put((byte)_recentInputs.Count);
        foreach (var i in _recentInputs) { w.Put(i.MoveX); w.Put(i.MoveY); w.Put(i.Jump); }
        _net.SendAll(DeliveryMethod.Unreliable, channel: 1);
    }

    static PlayerState Interpolate(List<(int Tick, PlayerState State)> history, float tick)
    {
        if (tick <= history[0].Tick) return history[0].State;
        for (int i = 1; i < history.Count; i++)
        {
            if (history[i].Tick >= tick)
            {
                var (t0, a) = history[i - 1];
                var (t1, b) = history[i];
                float f = (tick - t0) / Math.Max(1, t1 - t0);
                if (a.Mode != b.Mode) return f < 0.5f ? a : b; // snap across a respawn
                var s = b;
                s.X = MathHelper.Lerp(a.X, b.X, f);
                s.Y = MathHelper.Lerp(a.Y, b.Y, f);
                s.Z = MathHelper.Lerp(a.Z, b.Z, f);
                return s;
            }
        }
        return history[^1].State;
    }

    // ---------------------------------------------------------------- loop

    /// <summary>
    /// Runs network events and as many fixed 30 Hz ticks as the frame time
    /// covers. <paramref name="worldMove"/> is already in world space.
    /// </summary>
    bool _jumpLatch;

    public void Update(double dt, Vector2 worldMove, bool jump, bool fastTime)
    {
        // Remember a jump press until the next tick, so a quick tap between ticks isn't lost.
        _jumpLatch |= jump;
        _now += dt;
        _net?.Poll();
        if (World == null) return;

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

    /// <summary>Everyone to draw this frame, smoothed between ticks. Also returns where the camera should look.</summary>
    /// <summary>Height (levels) of the player the camera follows, smoothed like their position.</summary>
    public float FocusZ { get; private set; }

    public IReadOnlyList<PlayerVisual> Visuals(out Vector2? focus)
    {
        _visuals.Clear();
        focus = null;
        float frac = (float)(_accumulator / SimConfig.TickSeconds);

        if (IsHost)
        {
            foreach (var (id, s) in _states)
            {
                var pos = Smooth(_prevStates[id], s, frac);
                var shown = s with { Z = MathHelper.Lerp(_prevStates[id].Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), _held.GetValueOrDefault(id)));
                if (id == HostId && s.Mode == PlayerMode.Walking) { focus = pos; FocusZ = shown.Z; }
            }
        }
        else
        {
            if (_prediction != null)
            {
                var s = _prediction.State;
                var pos = Smooth(_localPrev, s, frac);
                var shown = s with { Z = MathHelper.Lerp(_localPrev.Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(_myId - 1), NameOf(_myId), Swing(_myId), SwingItem.GetValueOrDefault(_myId), _held.GetValueOrDefault(_myId)));
                if (s.Mode == PlayerMode.Walking) { focus = pos; FocusZ = shown.Z; }
            }
            foreach (var (id, history) in _remoteHistory)
            {
                var s = Interpolate(history, _renderTick);
                _visuals.Add(new PlayerVisual(new Vector2(s.X, s.Y), s, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), _held.GetValueOrDefault(id)));
            }
        }
        return _visuals;
    }

    /// <summary>Axe swing progress 0..1, or -1 when not swinging.</summary>
    float Swing(int id) => SwingStart.TryGetValue(id, out var t) && _now - t < SwingSeconds ? (float)((_now - t) / SwingSeconds) : -1f;

    static Vector2 Smooth(PlayerState prev, PlayerState s, float frac) => prev.Mode == s.Mode
        ? new Vector2(MathHelper.Lerp(prev.X, s.X, frac), MathHelper.Lerp(prev.Y, s.Y, frac))
        : new Vector2(s.X, s.Y);

    /// <summary>The name over a player's head: the one they chose, else "Host" or "Player N".</summary>
    string NameOf(int id)
    {
        if (IsOffline) return "";
        if (_names.GetValueOrDefault(id, "") is { Length: > 0 } chosen) return chosen;
        return (id == HostId ? "Host" : $"Player {id}") + (id == _myId ? " (you)" : "");
    }

    public string LogLine(double elapsed)
    {
        var sb = new StringBuilder($"[drift] {(IsOffline ? "solo" : IsHost ? "host" : $"client {_myId}")} t={elapsed:0.0}s time={Clock.ClockText} players:");
        foreach (var v in _visuals.OrderBy(v => v.Name))
            sb.Append($" {(v.Name.Length == 0 ? "you" : v.Name.Replace(" (you)", ""))}@({v.WorldPos.X:0},{v.WorldPos.Y:0})");
        if (MyState is { } m) sb.Append($" myHP={m.Health} mode={m.Mode}");
        if (_prediction != null) sb.Append($" corr={_prediction.LastCorrection:0.00}");
        sb.Append(" items:");
        foreach (var r in MyInventory.Rows) sb.Append($" {r.Id}x{r.Count}");
        if (World != null) sb.Append($" saplings={World.Edits.Saplings.Count} drops={World.Drops.All.Count}");
        return sb.ToString();
    }
}
