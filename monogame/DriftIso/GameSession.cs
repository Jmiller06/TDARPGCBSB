using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Drift.Core.Net;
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

    public static (GameSession? Session, string? Error) Host(LaunchOptions options, int port, int seed)
    {
        var (link, error) = NetLink.Host(port);
        if (link == null) return (null, error);
        var s = new GameSession(options, link) { _myId = HostId, Status = "" };
        if (options.StartTime is { } tod) s.Clock.TimeOfDay = tod;
        s.World = new IslandWorld(seed);
        s.AddPlayer(HostId);
        Console.WriteLine($"[drift] hosting on port {port}, seed {seed}");
        return (s, null);
    }

    /// <summary>
    /// Single player: the same host simulation, minus the network. Nothing is
    /// opened, so it works with no connection and no firewall prompt.
    /// </summary>
    public static GameSession Solo(LaunchOptions options, int seed)
    {
        var s = new GameSession(options, null) { _myId = HostId, Status = "" };
        if (options.StartTime is { } tod) s.Clock.TimeOfDay = tod;
        s.World = new IslandWorld(seed);
        s.AddPlayer(HostId);
        Console.WriteLine($"[drift] single player, seed {seed}");
        return s;
    }

    public static (GameSession? Session, string? Error) Join(LaunchOptions options, string address, int port)
    {
        var (link, error) = NetLink.Join(address, port);
        if (link == null) return (null, error);
        var s = new GameSession(options, link) { Status = $"Connecting to {address}:{port}..." };
        Console.WriteLine($"[drift] joining {address}:{port}");
        return (s, null);
    }

    public void Dispose() => _net?.Dispose();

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
    }

    void OnPeerLeft(int id)
    {
        Console.WriteLine($"[drift] player {id} left");
        _states.Remove(id);
        _prevStates.Remove(id);
        _queues.Remove(id);
    }

    void AddPlayer(int id)
    {
        var (sx, sy) = World!.SpawnTile;
        // Spread arrivals in a small ring around the spawn point.
        float angle = _joinCount++ * 2.4f;
        float r = _joinCount == 1 ? 0 : 20f;
        var spawn = PlayerState.SpawnAt(
            (sx + 0.5f) * IslandWorld.TileSize + MathF.Cos(angle) * r,
            (sy + 0.5f) * IslandWorld.TileSize + MathF.Sin(angle) * r);
        _states[id] = spawn;
        _prevStates[id] = spawn;
        if (id != HostId) _queues[id] = new HostInputQueue();
    }

    void HostTick(Vector2 localMove, bool fastTime)
    {
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            _prevStates[id] = s;
            var input = id == HostId
                ? new InputFrame(++_inputSeq, localMove.X, localMove.Y)
                : _queues[id].Next();
            PlayerSim.Step(ref s, input, World!);
            _states[id] = s;
        }

        Clock.Advance(SimConfig.TickSeconds * (fastTime ? FastTimeScale : 1f));
        _tick++;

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
                        queue.Enqueue(new InputFrame(seq, r.GetFloat(), r.GetFloat()));
                    }
                    break;

                case NetLink.Msg.Welcome when !IsHost:
                    _myId = r.GetInt();
                    int seed = r.GetInt();
                    _renderTick = r.GetInt();
                    World = new IslandWorld(seed);
                    Status = "";
                    Console.WriteLine($"[drift] welcomed as player {_myId} into world with seed {seed}");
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

    void ClientTick(Vector2 localMove)
    {
        if (_prediction == null) return;
        _localPrev = _prediction.State;
        var input = new InputFrame(++_inputSeq, localMove.X, localMove.Y);
        _prediction.ApplyLocalInput(input);

        _recentInputs.Add(input);
        if (_recentInputs.Count > InputRedundancy) _recentInputs.RemoveAt(0);
        var w = _net!.Begin(NetLink.Msg.Inputs);
        w.Put(input.Seq);
        w.Put((byte)_recentInputs.Count);
        foreach (var i in _recentInputs) { w.Put(i.MoveX); w.Put(i.MoveY); }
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
    public void Update(double dt, Vector2 worldMove, bool fastTime)
    {
        _net?.Poll();
        if (World == null) return;

        _accumulator += dt;
        int steps = 0;
        while (_accumulator >= SimConfig.TickSeconds && steps < 5)
        {
            _accumulator -= SimConfig.TickSeconds;
            steps++;
            if (IsHost) HostTick(worldMove, fastTime);
            else ClientTick(worldMove);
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
                _visuals.Add(new PlayerVisual(pos, s, WorldRenderer.PlayerColor(id - 1), NameOf(id)));
                if (id == HostId && s.Mode == PlayerMode.Walking) focus = pos;
            }
        }
        else
        {
            if (_prediction != null)
            {
                var s = _prediction.State;
                var pos = Smooth(_localPrev, s, frac);
                _visuals.Add(new PlayerVisual(pos, s, WorldRenderer.PlayerColor(_myId - 1), NameOf(_myId)));
                if (s.Mode == PlayerMode.Walking) focus = pos;
            }
            foreach (var (id, history) in _remoteHistory)
            {
                var s = Interpolate(history, _renderTick);
                _visuals.Add(new PlayerVisual(new Vector2(s.X, s.Y), s, WorldRenderer.PlayerColor(id - 1), NameOf(id)));
            }
        }
        return _visuals;
    }

    static Vector2 Smooth(PlayerState prev, PlayerState s, float frac) => prev.Mode == s.Mode
        ? new Vector2(MathHelper.Lerp(prev.X, s.X, frac), MathHelper.Lerp(prev.Y, s.Y, frac))
        : new Vector2(s.X, s.Y);

    string NameOf(int id) => IsOffline ? "" : (id == HostId ? "Host" : $"Player {id}") + (id == _myId ? " (you)" : "");

    public string LogLine(double elapsed)
    {
        var sb = new StringBuilder($"[drift] {(IsOffline ? "solo" : IsHost ? "host" : $"client {_myId}")} t={elapsed:0.0}s time={Clock.ClockText} players:");
        foreach (var v in _visuals.OrderBy(v => v.Name))
            sb.Append($" {(v.Name.Length == 0 ? "you" : v.Name.Replace(" (you)", ""))}@({v.WorldPos.X:0},{v.WorldPos.Y:0})");
        if (MyState is { } m) sb.Append($" myHP={m.Health} mode={m.Mode}");
        if (_prediction != null) sb.Append($" corr={_prediction.LastCorrection:0.00}");
        return sb.ToString();
    }
}
