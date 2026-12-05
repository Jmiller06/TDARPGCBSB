using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Drift.Core.Net;
using Drift.Core.Sim;
using Drift.Core.World;
using Godot;

namespace Drift.Game;

/// <summary>
/// One running world, as host or client.
///
/// Host-authoritative: the host simulates every player with the shared rules
/// in Drift.Core and sends a snapshot to everyone each tick. Clients only send
/// their inputs; they predict their own movement so it feels instant and
/// accept the host's correction, and they draw other players slightly in the
/// past, smoothly interpolated between snapshots.
/// </summary>
public partial class GameSession : Node2D
{
    const int MaxClients = 7;            // 8 players including the host
    const int InputRedundancy = 3;       // resend recent inputs to survive packet loss
    const float InterpDelayTicks = 3f;   // draw remote players ~100 ms in the past
    const float FastTimeScale = 40f;

    public event Action<string?>? Ended;

    readonly LaunchOptions _options;
    bool _isHost;
    IslandWorld? _world;
    readonly DayNightClock _clock = new();
    int _tick;
    int _inputSeq;
    readonly List<InputFrame> _recentInputs = new();
    double _elapsed, _logTimer;

    // Host only: the true state of every player.
    readonly Dictionary<long, PlayerState> _states = new();
    readonly Dictionary<long, HostInputQueue> _queues = new();
    readonly Dictionary<long, PlayerState> _prevStates = new();
    int _joinCount;

    // Client only.
    ClientPrediction? _prediction;
    PlayerState _localPrev;
    readonly Dictionary<long, List<(int Tick, PlayerState State)>> _remoteHistory = new();
    float _renderTick;
    int _latestTick = -1;

    // Shared presentation.
    readonly Dictionary<long, PlayerView> _views = new();
    IslandRenderer? _islands;
    SkyBackdrop _sky = null!;
    CanvasModulate _ambient = null!;
    Camera2D _camera = null!;
    Hud _hud = null!;
    Node2D _actors = null!;

    public GameSession(LaunchOptions options) => _options = options;
    public GameSession() : this(new LaunchOptions()) { } // Godot needs a parameterless constructor

    long MyId => Multiplayer.GetUniqueId();

    public override void _Ready()
    {
        _sky = new SkyBackdrop { Name = "Sky" };
        AddChild(_sky);
        _ambient = new CanvasModulate { Name = "Daylight" };
        AddChild(_ambient);
        _actors = new Node2D { Name = "Actors", YSortEnabled = true, ZIndex = 1 };
        AddChild(_actors);
        _camera = new Camera2D { Name = "Camera", PositionSmoothingEnabled = true, PositionSmoothingSpeed = 8f };
        _camera.Zoom = Vector2.One * _options.Zoom;
        AddChild(_camera);
        _hud = new Hud { Name = "Hud" };
        AddChild(_hud);
        _hud.SetStatus("Connecting...");
    }

    // ---------------------------------------------------------------- startup

    /// <returns>An error message, or null on success.</returns>
    public string? StartHost(int port, int seed)
    {
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateServer(port, MaxClients);
        if (err != Error.Ok)
            return $"Could not host on port {port} ({err}). Is another copy already hosting?";
        Multiplayer.MultiplayerPeer = peer;
        _isHost = true;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;

        if (_options.StartTime is { } tod) _clock.TimeOfDay = tod;
        BuildWorld(seed);
        AddPlayer(1);
        DisplayServer.WindowSetTitle($"The Drift - hosting on port {port}");
        GD.Print($"[drift] hosting on port {port}, seed {seed}");
        return null;
    }

    public string? StartClient(string address, int port)
    {
        var peer = new ENetMultiplayerPeer();
        var err = peer.CreateClient(address, port);
        if (err != Error.Ok)
            return $"Could not connect to {address}:{port} ({err}).";
        Multiplayer.MultiplayerPeer = peer;
        _isHost = false;

        Multiplayer.ConnectedToServer += () => _hud.SetStatus("Connected, waiting for the world...");
        Multiplayer.ConnectionFailed += () => End($"Could not reach {address}:{port}.");
        Multiplayer.ServerDisconnected += () => End("The host closed the world.");

        _hud.SetStatus($"Connecting to {address}:{port}...");
        DisplayServer.WindowSetTitle($"The Drift - joining {address}:{port}");
        GD.Print($"[drift] joining {address}:{port}");
        return null;
    }

    public void Shutdown()
    {
        if (Multiplayer.MultiplayerPeer is ENetMultiplayerPeer peer)
            peer.Close();
        Multiplayer.MultiplayerPeer = null;
        RenderingServer.SetDefaultClearColor(new Color(0.62f, 0.74f, 0.86f));
    }

    void End(string? reason) => Callable.From(() => Ended?.Invoke(reason)).CallDeferred();

    void BuildWorld(int seed)
    {
        _world = new IslandWorld(seed);
        _islands = new IslandRenderer(_world) { Name = "Islands" };
        _islands.SetLoadRadius(_camera.Zoom.X < 1f ? 2 : 1);
        AddChild(_islands);
        MoveChild(_islands, _sky.GetIndex() + 1);
        var (sx, sy) = _world.SpawnTile;
        _camera.Position = new Vector2((sx + 0.5f) * IslandWorld.TileSize, (sy + 0.5f) * IslandWorld.TileSize);
        _camera.ResetSmoothing();
    }

    // ---------------------------------------------------------------- host

    void OnPeerConnected(long id)
    {
        GD.Print($"[drift] player {id} joined");
        AddPlayer(id);
        RpcId(id, MethodName.Welcome, _world!.Seed, _tick);
    }

    void OnPeerDisconnected(long id)
    {
        GD.Print($"[drift] player {id} left");
        _states.Remove(id);
        _prevStates.Remove(id);
        _queues.Remove(id);
        RemoveView(id);
    }

    void AddPlayer(long id)
    {
        var (sx, sy) = _world!.SpawnTile;
        // Spread arrivals in a small ring around the spawn point.
        float angle = _joinCount++ * 2.4f;
        float r = _joinCount == 1 ? 0 : 20f;
        var spawn = PlayerState.SpawnAt(
            (sx + 0.5f) * IslandWorld.TileSize + Mathf.Cos(angle) * r,
            (sy + 0.5f) * IslandWorld.TileSize + Mathf.Sin(angle) * r);
        _states[id] = spawn;
        _prevStates[id] = spawn;
        if (id != 1) _queues[id] = new HostInputQueue();
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 1)]
    void SubmitInputs(int lastSeq, float[] moves)
    {
        if (!_isHost) return;
        long sender = Multiplayer.GetRemoteSenderId();
        if (!_queues.TryGetValue(sender, out var queue)) return;
        int count = Math.Min(moves.Length / 2, InputRedundancy);
        for (int i = 0; i < count; i++)
        {
            int seq = lastSeq - (count - 1 - i);
            queue.Enqueue(new InputFrame(seq, moves[i * 2], moves[i * 2 + 1]));
        }
    }

    void HostTick(Vector2 localMove, float dt)
    {
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            _prevStates[id] = s;
            var input = id == 1
                ? new InputFrame(++_inputSeq, localMove.X, localMove.Y)
                : _queues[id].Next();
            PlayerSim.Step(ref s, input, _world!, dt);
            _states[id] = s;
        }

        float timeScale = Input.IsActionPressed("fast_time") ? FastTimeScale : 1f;
        _clock.Advance(dt * timeScale);
        _tick++;

        var snapshot = new Snapshot
        {
            Tick = _tick,
            TimeOfDay = _clock.TimeOfDay,
            Players = _states.Select(kv => new PlayerSnapshot(
                (int)kv.Key, kv.Key == 1 ? _inputSeq : _queues[kv.Key].LastProcessedSeq, kv.Value)).ToList(),
        };
        if (Multiplayer.GetPeers().Length > 0)
            Rpc(MethodName.ReceiveSnapshot, snapshot.Encode());
    }

    // ---------------------------------------------------------------- client

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    void Welcome(int seed, int tick)
    {
        GD.Print($"[drift] welcomed into world with seed {seed}");
        BuildWorld(seed);
        _renderTick = tick;
    }

    [Rpc(MultiplayerApi.RpcMode.Authority, TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered, TransferChannel = 2)]
    void ReceiveSnapshot(byte[] data)
    {
        if (_world == null) return; // not welcomed yet
        var snap = Snapshot.Decode(data);
        if (snap == null || snap.Tick <= _latestTick) return;
        _latestTick = snap.Tick;
        _clock.TimeOfDay = snap.TimeOfDay;

        var present = new HashSet<long>();
        foreach (var p in snap.Players)
        {
            present.Add(p.PeerId);
            if (p.PeerId == MyId)
            {
                if (_prediction == null)
                {
                    _prediction = new ClientPrediction(_world, p.State);
                    _localPrev = p.State;
                    _camera.Position = new Vector2(p.State.X, p.State.Y);
                    _camera.ResetSmoothing();
                }
                else
                {
                    _prediction.Reconcile(p.State, p.LastInputSeq);
                }
                continue;
            }
            if (!_remoteHistory.TryGetValue(p.PeerId, out var history))
                _remoteHistory[p.PeerId] = history = new();
            history.Add((snap.Tick, p.State));
            if (history.Count > 30) history.RemoveAt(0);
        }

        foreach (var id in _remoteHistory.Keys.Where(id => !present.Contains(id)).ToList())
        {
            _remoteHistory.Remove(id);
            RemoveView(id);
        }
    }

    void ClientTick(Vector2 localMove)
    {
        if (_prediction == null) return;
        _localPrev = _prediction.State;
        var input = new InputFrame(++_inputSeq, localMove.X, localMove.Y);
        _prediction.ApplyLocalInput(input);

        _recentInputs.Add(input);
        if (_recentInputs.Count > InputRedundancy) _recentInputs.RemoveAt(0);
        var moves = new float[_recentInputs.Count * 2];
        for (int i = 0; i < _recentInputs.Count; i++)
        {
            moves[i * 2] = _recentInputs[i].MoveX;
            moves[i * 2 + 1] = _recentInputs[i].MoveY;
        }
        RpcId(1, MethodName.SubmitInputs, input.Seq, moves);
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
                // Snap rather than slide across a respawn.
                if (a.Mode != b.Mode) return f < 0.5f ? a : b;
                var s = b;
                s.X = Mathf.Lerp(a.X, b.X, f);
                s.Y = Mathf.Lerp(a.Y, b.Y, f);
                return s;
            }
        }
        return history[^1].State;
    }

    // ---------------------------------------------------------------- loop

    public override void _PhysicsProcess(double delta)
    {
        if (_world == null) return;
        var move = ReadMove();
        if (_isHost) HostTick(move, (float)delta);
        else ClientTick(move);
    }

    Vector2 ReadMove()
    {
        if (_options.Bot != null)
        {
            float t = (float)_elapsed;
            if (_options.Bot == "edge" && t < 6f) return Vector2.Right;
            return new Vector2(Mathf.Cos(t * 1.5f), Mathf.Sin(t * 1.5f));
        }
        return Input.GetVector("move_left", "move_right", "move_up", "move_down");
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (Input.IsActionJustPressed("leave")) { End("You left the world."); return; }
        if (Input.IsActionJustPressed("toggle_debug")) _hud.DebugVisible = !_hud.DebugVisible;
        if (Input.IsActionJustPressed("toggle_zoom"))
        {
            _camera.Zoom = _camera.Zoom.X < 1f ? Vector2.One : Vector2.One * 0.5f;
            _islands?.SetLoadRadius(_camera.Zoom.X < 1f ? 2 : 1);
        }
        if (_world == null) return;

        float frac = (float)Engine.GetPhysicsInterpolationFraction();
        float darkness = 1f - _clock.SkyBrightness;
        Vector2? me = null;

        if (_isHost)
        {
            foreach (var (id, s) in _states)
            {
                var prev = _prevStates[id];
                var pos = prev.Mode == s.Mode
                    ? new Vector2(Mathf.Lerp(prev.X, s.X, frac), Mathf.Lerp(prev.Y, s.Y, frac))
                    : new Vector2(s.X, s.Y);
                ViewFor(id).Show(pos, s);
                if (id == 1 && s.Mode == PlayerMode.Walking) me = pos;
            }
        }
        else
        {
            if (_prediction != null)
            {
                var s = _prediction.State;
                var pos = _localPrev.Mode == s.Mode
                    ? new Vector2(Mathf.Lerp(_localPrev.X, s.X, frac), Mathf.Lerp(_localPrev.Y, s.Y, frac))
                    : new Vector2(s.X, s.Y);
                ViewFor(MyId).Show(pos, s);
                if (s.Mode == PlayerMode.Walking) me = pos;
            }

            // Run a local clock that trails the newest snapshot, so remote
            // players are drawn smoothly between two known positions.
            _renderTick += (float)delta * SimConfig.TicksPerSecond;
            float target = _latestTick - InterpDelayTicks;
            if (Math.Abs(target - _renderTick) > 15f) _renderTick = target;
            else _renderTick += (target - _renderTick) * 0.05f;

            foreach (var (id, history) in _remoteHistory)
            {
                var s = Interpolate(history, _renderTick);
                ViewFor(id).Show(new Vector2(s.X, s.Y), s);
            }
        }

        foreach (var view in _views.Values) view.SetNight(darkness);

        if (me is { } focus) _camera.Position = focus; // hold the camera still while falling
        _islands?.UpdateAround(_camera.GetScreenCenterPosition());

        // Day and night: tint everything, and shift the sky colour behind it.
        float b = _clock.SkyBrightness;
        _ambient.Color = new Color(0.07f, 0.08f, 0.15f).Lerp(Colors.White, b);
        _sky.SetBrightness(b);

        UpdateHud();
        LogIfAsked(delta);
    }

    PlayerView ViewFor(long id)
    {
        if (_views.TryGetValue(id, out var view)) return view;
        string name = id == 1 ? "Host" : $"Player {id % 1000}";
        if (id == MyId) name += " (you)";
        int color = id == 1 ? 0 : (int)(id % 7) + 1;
        view = new PlayerView(name, color) { Name = $"Player{id}" };
        _actors.AddChild(view);
        _views[id] = view;
        return view;
    }

    void RemoveView(long id)
    {
        if (_views.Remove(id, out var view)) view.QueueFree();
    }

    PlayerState? MyState => _isHost
        ? (_states.TryGetValue(1, out var s) ? s : null)
        : _prediction?.State;

    void UpdateHud()
    {
        int players = _isHost ? _states.Count : _remoteHistory.Count + (_prediction != null ? 1 : 0);
        var role = _isHost ? "Hosting" : "Joined";
        string hp = MyState is { } st ? $"HP {Math.Max(0, st.Health)}/{SimConfig.MaxHealth}" : "";
        _hud.SetStatus($"{role}  |  {players} player{(players == 1 ? "" : "s")}  |  {hp}  |  {_clock.ClockText}{(_clock.IsNight ? " night" : "")}");

        if (!_hud.DebugVisible) return;
        var sb = new StringBuilder();
        sb.AppendLine($"seed {_world!.Seed}  tick {(_isHost ? _tick : _latestTick)}  fps {Engine.GetFramesPerSecond()}");
        if (MyState is { } m)
        {
            int tx = (int)Mathf.Floor(m.X / IslandWorld.TileSize), ty = (int)Mathf.Floor(m.Y / IslandWorld.TileSize);
            var island = _world.IslandAtTile(tx, ty);
            sb.AppendLine($"tile {tx},{ty}  island {(island is { } i ? $"{i.Size} r={i.Radius:0.0}" : "-")}  difficulty {_world.DifficultyAtTile(tx, ty):0.0}");
        }
        if (!_isHost && _prediction != null)
        {
            sb.AppendLine($"unacked inputs {_prediction.PendingCount}  last correction {_prediction.LastCorrection:0.00}px");
            if (Multiplayer.MultiplayerPeer is ENetMultiplayerPeer peer && peer.GetPeer(1) is { } host)
                sb.AppendLine($"ping {host.GetStatistic(ENetPacketPeer.PeerStatistic.RoundTripTime):0} ms");
        }
        _hud.SetDebug(sb.ToString());
    }

    void LogIfAsked(double delta)
    {
        if (!_options.Log) return;
        _logTimer += delta;
        if (_logTimer < 1.0) return;
        _logTimer = 0;
        var sb = new StringBuilder($"[drift] {(_isHost ? "host" : $"client {MyId}")} t={_elapsed:0.0}s time={_clock.ClockText} players:");
        foreach (var (id, view) in _views.OrderBy(kv => kv.Key))
            sb.Append($" {id}@({view.Position.X:0},{view.Position.Y:0})");
        if (MyState is { } m) sb.Append($" myHP={m.Health} mode={m.Mode}");
        if (_prediction != null) sb.Append($" corr={_prediction.LastCorrection:0.00}");
        GD.Print(sb.ToString());
    }
}
