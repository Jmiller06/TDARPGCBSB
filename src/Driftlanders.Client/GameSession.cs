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
    public readonly DayNightClock Clock = new();
    public string Status { get; private set; } = "Connecting...";
    /// <summary>Set when the session should end, with the reason shown in the menu.</summary>
    public string? EndReason { get; private set; }

    int _myId;
    double _accumulator;
    double _now;                         // seconds since the session started
    double _myLastUse = -10;
    string _myName = "";

    /// <summary>Host and single player: the world's rules and everyone's true state.</summary>
    HostSim? _host;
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

    IReadOnlyDictionary<int, string> Names => _host?.Names ?? _clientNames;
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
    public static GameSession Canvas(LaunchOptions options, Blueprint? start, string name = "")
    {
        var s = new GameSession(options, null) { _myId = HostId, Status = "", _myName = name };
        s.Clock.TimeOfDay = options.StartTime ?? 0.5f;
        s.World = IslandWorld.CreateCanvas();
        if (start != null) { var (oq, or) = s.World.CanvasOrigin; start.ApplyTo(s.World, oq, or); }
        var host = s._host = new HostSim(s.World, s.Clock);
        host.InventoryChanged += s.SendInventory;
        host.NamesChanged += s.SendNames;
        host.HeldChanged += s.SendHeld;
        host.DropsChanged += () => s.SendDrops();
        host.EditsApplied += s.OnHostEdits;
        host.AddPlayer(HostId);
        s.MyInventory = host.InventoryOf(HostId)!;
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

    /// <summary>Host: build the world, new or from a save, and put the host in it.</summary>
    void StartWorld(int seed, WorldSave? save)
    {
        if (save == null)
        {
            if (_options.StartTime is { } tod) Clock.TimeOfDay = tod;
            World = new IslandWorld(seed);
            if (!_options.NoAltar) Driftlanders.Core.Canvas.Landmarks.Raise(World, System.Array.Empty<EditOp>());
        }
        else World = save.Restore(Clock, landmarks: true);

        var host = _host = new HostSim(World, Clock);
        host.StructureByName = GameData.LoadStructure;
        host.ExtraStartItems.AddRange(_options.Give);
        if (_options.StartLogs > 0) host.ExtraStartItems.Add((ItemId.OakLog, _options.StartLogs));
        host.InventoryChanged += SendInventory;
        host.NamesChanged += SendNames;
        host.HeldChanged += SendHeld;
        host.DropsChanged += () => SendDrops();
        host.EditsApplied += OnHostEdits;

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
    public WorldSave? ToSave() => _host?.ToSave();

    /// <summary>Host of a shared world: the try at opening the port on the router, for the menu to report.</summary>
    public PortForward? Forward { get; private set; }

    public void Dispose()
    {
        Forward?.Dispose();
        _net?.Dispose();
    }

    public int MyId => _myId;
    public int PlayerCount => _host != null ? _host.States.Count : _remoteHistory.Count + (_prediction != null ? 1 : 0);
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

    // ---------------------------------------------------------------- what this player does

    /// <summary>The name others see for this player.</summary>
    public string MyName => _myName;

    /// <summary>Change the name others see for this player.</summary>
    public void SetMyName(string name)
    {
        _myName = name;
        if (_host != null) _host.SetHostName(name);
        else if (World != null) _net!.Send(new HelloMsg(_myName).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Tell everyone which item is in your hand (the one selected on the toolbar, if you have any).</summary>
    /// <param name="offOut">Left Alt is held (0.4.1): the off hand's item is out.</param>
    public void SetHeld(ItemId item, bool offOut = false)
    {
        if (_host != null) { _host.SetHeld(HostId, item, offOut); return; }
        if (_clientHeld.GetValueOrDefault(_myId) == item && _clientOffOut.Contains(_myId) == offOut) return;
        _clientHeld[_myId] = item;
        if (offOut) _clientOffOut.Add(_myId); else _clientOffOut.Remove(_myId);
        _net!.Send(new HeldMsg(item, offOut).Encode(), DeliveryMethod.ReliableOrdered);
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
        if (_host != null) { _host.Now = _now; _host.Use(HostId, item); }
        else _net!.Send(new UseItemMsg(item).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>Creator Canvas: take away what is picked, whatever it is (Delete, 0.4.2). The canvas is always played alone.</summary>
    public bool CanvasErase(Pick pick) => _host != null && World is { IsCanvas: true } && _host.CanvasErase(_myId, pick);

    /// <summary>Creator Canvas: jump between noon and midnight (the canvas clock stands still, 0.4.2).</summary>
    public void ToggleCanvasDayNight()
    {
        if (World is not { IsCanvas: true }) return;
        Clock.TimeOfDay = Clock.IsNight ? 0.5f : 0f;
    }

    /// <summary>Use the selected item on the selected face: place a block against it, chop, or plant.</summary>
    public bool UseItemAt(ItemId item, Pick pick)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < HostSim.CooldownFor(item, MyState?.Talents ?? default)) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item);
        if (_host != null) { _host.Now = _now; _host.UseAt(HostId, item, pick); }
        else _net!.Send(new UseAtMsg(item, pick).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>
    /// Swing a weapon. <paramref name="dir"/> is where it is aimed in world space (zero: the way you face).
    /// With <paramref name="tryUse"/> the host first tries the tool on what you face, and swings only if that does nothing.
    /// </summary>
    /// <param name="target">The creature the mouse is on (0.3.3): the swing goes at it, and only so does it hit a baby.</param>
    public bool Attack(ItemId item, Vector2 dir, bool tryUse, int target = 0)
    {
        if (World == null || item == ItemId.None || _now - _myLastUse < HostSim.CooldownFor(item, MyState?.Talents ?? default)) return false;
        if (MyState is not { Mode: PlayerMode.Walking }) return false;
        _myLastUse = _now;
        StartSwing(_myId, item);
        if (_host != null) { _host.Now = _now; _host.Attack(HostId, item, dir.X, dir.Y, tryUse, target); }
        else _net!.Send(new AttackMsg(item, dir.X, dir.Y, tryUse, (ushort)target).Encode(), DeliveryMethod.ReliableOrdered);
        return true;
    }

    /// <summary>Eat or drink one of an item. The host checks it and sends the new inventory and health.</summary>
    /// <summary>Hold the Grub Root in hand out to a Spork (0.2.4): it eats it and goes into mating mode.</summary>
    public void FeedMob(int mob)
    {
        if (MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.FeedMob(HostId, mob);
        else _net!.Send(new FeedMobMsg(mob).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put on an item (0.3.3): in a slot, or with none wherever it goes. The host checks it and sends the new inventory.</summary>
    public void Equip(ItemId item, EquipSlot? slot = null)
    {
        if (World == null || MyState is not { } me || me.Mode == PlayerMode.Dead) return;
        if (_host != null) _host.Equip(HostId, item, slot);
        else _net!.Send(new EquipMsg(item, slot is { } at ? (byte)at : EquipMsg.AnySlot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put a talent point in a talent (0.4.1). The host checks the rules; the new ranks come back in the snapshot.</summary>
    public void LearnTalent(Talent talent)
    {
        if (World == null || MyState is not { } me || TalentTree.Problem(me, talent) != null) return;
        if (_host != null) _host.LearnTalent(HostId, talent);
        else _net!.Send(new LearnTalentMsg((byte)talent).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take off what is worn in a slot, back into the inventory (0.3.3).</summary>
    public void Unequip(EquipSlot slot)
    {
        if (World == null) return;
        if (_host != null) _host.Unequip(HostId, slot);
        else _net!.Send(new EquipMsg(ItemId.None, (byte)slot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>What a player wears (0.3.3), for drawing them; null when nothing is known.</summary>
    /// <summary>What a player has in each hand (0.4.1), and whether their off hand's item is out.</summary>
    HandsShown Hands(int id) => WornBy(id) is { } worn ? new HandsShown(worn[EquipSlot.MainHand], worn[EquipSlot.OffHand], OffOut(id)) : default;

    public Equipment? WornBy(int id) =>
        _host != null ? _host.InventoryOf(id)?.Worn : id == _myId ? MyInventory.Worn : _clientWorn.GetValueOrDefault(id);

    public void Consume(ItemId item)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.Consume(HostId, item);
        else _net!.Send(new ConsumeMsg(item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take the picked torch back into the inventory (right click with torches in hand).</summary>
    public void TakeAt(Pick pick)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.TakeAt(HostId, pick);
        else _net!.Send(new TakeAtMsg(pick.Q, pick.R, pick.Level, pick.IsHung ? pick.Side : (sbyte)-1).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Run a wall from cell (q, r, level) for length steps toward neighbour dir (0 to 5).</summary>
    public void PlaceWall(int q, int r, int level, int dir, int length, WallKind kind = WallKind.OakWall)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceWall(HostId, q, r, level, dir, length, kind);
        else _net!.Send(new PlaceWallMsg(q, r, level, (byte)dir, (byte)length, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Take up one piece of the Oak Floor in a cell with the hatchet in hand.</summary>
    public void TakeFloorPiece(ItemId tool, int q, int r, int level, int piece)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.TakeFloorPiece(HostId, tool, q, r, level, piece);
        else _net!.Send(new TakeFloorPieceMsg(q, r, level, (byte)piece, (ushort)tool).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Swap the wall sections from cell (q, r, level) toward dir, length of them, for sections of this kind.</summary>
    public void SwapWalls(int q, int r, int level, int dir, int length, WallKind kind)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.SwapWalls(HostId, q, r, level, dir, length, kind);
        else _net!.Send(new SwapWallsMsg(q, r, level, (byte)dir, (byte)length, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Hang a door on the section from cell (q, r, level) toward neighbour dir (0 to 5).</summary>
    public void PlaceDoor(int q, int r, int level, int dir, DoorKind kind = DoorKind.OakDoor)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceDoor(HostId, q, r, level, dir, kind);
        else _net!.Send(new PlaceDoorMsg(q, r, level, (byte)dir, (byte)kind).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Build Oak Wall Stairs into the wall section from home hex (q, r) toward dir (0 to 2) at this level.</summary>
    public void PlaceWallStairs(int q, int r, int dir, int level, bool up, bool left, Wood wood = Wood.Oak)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceWallStairs(HostId, q, r, dir, level, up, left, wood);
        else _net!.Send(new PlaceWallStairsMsg(q, r, level, (byte)dir, (byte)((up ? 1 : 0) | (left ? 2 : 0) | (int)wood << 2)).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Put Oak Stairs in cell (q, r, level), climbing toward neighbour dir (0 to 5); or a Simple Cot turned dir sixths.</summary>
    public void PlaceStairs(int q, int r, int level, int dir, ItemId item = ItemId.OakStairs)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceStairs(HostId, q, r, level, dir, item);
        else _net!.Send(new PlaceStairsMsg(q, r, level, (byte)dir, item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Lie down to sleep on the cot in cell (q, r, level) (0.2.4).</summary>
    public void Sleep(int q, int r, int level)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.Sleep(HostId, q, r, level);
        else _net!.Send(new SleepMsg(q, r, level).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Fuel a Stone Kiln, take unlit fuel out of it, or switch its fuel (0.2.4).</summary>
    public void UseKiln(int q, int r, int level, KilnAction action)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.UseKiln(HostId, q, r, level, action);
        else _net!.Send(new KilnMsg(q, r, level, action).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Dead (0.2.4): come back at the cot you last slept on, or at the origin.</summary>
    public void Respawn(bool atCot)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Dead }) return;
        if (_host != null) _host.Respawn(HostId, atCot);
        else _net!.Send(new RespawnMsg(atCot).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Test aid (host only): drop dead on the spot.</summary>
    public void DebugDie()
    {
        if (_host == null || !_host.States.TryGetValue(HostId, out var s) || s.Mode == PlayerMode.Dead) return;
        PlayerSim.Die(ref s);
        _host.SetState(HostId, s);
    }

    /// <summary>Have I a cot to respawn at (the last one I slept on, still standing)?</summary>
    public bool HasSpawnCot => MyState is { HasSpawn: true };

    /// <summary>When the last night was slept away (session seconds), for the fade back in; negative before any.</summary>
    public double DawnAt { get; private set; } = -100;

    /// <summary>How many players are asleep, and how many there are, as last seen.</summary>
    public (int Asleep, int Players) SleepCount()
    {
        int asleep = 0, all = 0;
        foreach (var p in AllPlayers()) { all++; if (p.Mode == PlayerMode.Sleeping) asleep++; }
        return (asleep, all);
    }

    /// <summary>Lay Oak Floor over the area from cell (aq, ar, level) to tile (bq, br).</summary>
    public void PlaceFloor(int aq, int ar, int level, int bq, int br, int piece = 255, ItemId item = ItemId.OakFloor)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.PlaceFloor(HostId, aq, ar, level, bq, br, piece, item);
        else _net!.Send(new PlaceFloorMsg(aq, ar, level, bq, br, (byte)piece, item).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Open or shut a door (or with take, chop it down), named by its home hex, direction and foot.</summary>
    public void UseDoor(Door d, bool take)
    {
        if (World == null || MyState is not { Mode: PlayerMode.Walking }) return;
        if (_host != null) _host.UseDoor(HostId, d.Q, d.R, d.Level, d.Dir, take);
        else _net!.Send(new DoorMsg(d.Q, d.R, d.Level, d.Dir, take).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Craft a recipe, up to <paramref name="times"/> times over. The result arrives in the inventory when the host has checked it.</summary>
    public void Craft(Recipe recipe, int times = 1)
    {
        if (World == null) return;
        times = Math.Clamp(times, 1, ushort.MaxValue);
        _craftedAt = _now;
        Sfx.Play("craft", CraftVolume);
        if (_host != null) _host.Craft(HostId, recipe.Id, times);
        else _net!.Send(new CraftMsg(recipe.Id, (ushort)times).Encode(), DeliveryMethod.ReliableOrdered);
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

    // ---------------------------------------------------------------- host: sending

    bool HasPeers => _net != null && _net.PeerCount > 0;

    void OnPeerJoined(int id)
    {
        Console.WriteLine($"[drift] player {id} joined");
        var host = _host!;
        host.AddPlayer(id);
        _net!.SendTo(id, new WelcomeMsg(id, World!.Seed, host.Tick).Encode(), DeliveryMethod.ReliableOrdered);
        // Then everything players have changed so far, and their starting items.
        _net.SendTo(id, Wire.Packet(Msg.Edits, EditOp.EncodeList(World.Edits.ToOps())), DeliveryMethod.ReliableOrdered);
        SendInventory(id);
        SendDrops(id);
    }

    void OnPeerLeft(int id)
    {
        Console.WriteLine($"[drift] player {id} left");
        _host!.RemovePlayer(id);
    }

    /// <summary>Host: send the whole list of dropped items, to one player or (0) everyone.</summary>
    void SendDrops(int to = 0)
    {
        if (!HasPeers) return;
        var packet = Wire.Packet(Msg.Drops, World!.Drops.Encode());
        if (to == 0) _net!.Send(packet, DeliveryMethod.ReliableOrdered);
        else _net!.SendTo(to, packet, DeliveryMethod.ReliableOrdered);
    }

    void SendInventory(int id)
    {
        if (_net == null || id == HostId || _host?.InventoryOf(id) is not { } inv) return;
        _net.SendTo(id, Wire.Packet(Msg.Inventory, inv.Encode()), DeliveryMethod.ReliableOrdered);
    }

    void SendHeld()
    {
        if (!HasPeers) return;
        _net!.Send(new HeldAllMsg(_host!.Held.ToList(), _host.OffOut.ToList()).Encode(), DeliveryMethod.ReliableOrdered);
    }

    // ---------------------------------------------------------------- chat

    readonly List<ChatLine> _chat = new();
    /// <summary>The chat so far, oldest first (the last 60 lines).</summary>
    public IReadOnlyList<ChatLine> ChatLines => _chat;

    void AddChat(int from, string text)
    {
        string who = from == 0 ? "" : Names.GetValueOrDefault(from, "") is { Length: > 0 } chosen ? chosen : from == HostId ? "Host" : $"Player {from}";
        _chat.Add(new ChatLine(who, text, _now));
        if (_chat.Count > 60) _chat.RemoveAt(0);
        if (Sfx.Log) Console.WriteLine($"[chat] {(who.Length > 0 ? who + ": " : "")}{text}");
    }

    /// <summary>Say a line in the chat, or run it as a command when it starts with a slash.</summary>
    public void Say(string text)
    {
        text = Chat.Clean(text);
        if (text.Length == 0 || World == null) return;
        if (_host != null) HostChat(_host, HostId, text);
        else _net!.Send(new ChatMsg(0, text).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host: a line from one player goes to everyone; a command's answer goes back to that player alone.</summary>
    void HostChat(HostSim host, int from, string text)
    {
        host.Now = _now;
        if (host.Say(from, text, out string? reply) is { } line)
        {
            AddChat(from, line);
            if (HasPeers) _net!.Send(new ChatMsg(from, line).Encode(), DeliveryMethod.ReliableOrdered);
        }
        if (reply == null) return;
        if (from == HostId) AddChat(0, reply);
        else _net?.SendTo(from, new ChatMsg(0, reply).Encode(), DeliveryMethod.ReliableOrdered);
    }

    /// <summary>Host: tell everyone who is who (and what they hold, for players who just arrived).</summary>
    void SendNames()
    {
        SendHeld();
        if (!HasPeers) return;
        _net!.Send(new NamesMsg(_host!.Names.ToList()).Encode(), DeliveryMethod.ReliableOrdered);
    }

    void OnHostEdits(IReadOnlyList<EditOp> edits)
    {
        foreach (var op in edits) OnEditEffect(op);
        if (HasPeers) _net!.Send(Wire.Packet(Msg.Edits, EditOp.EncodeList(edits)), DeliveryMethod.ReliableOrdered);
    }

    void HostTick(Vector2 localMove, bool jump, bool fastTime)
    {
        var host = _host!;
        host.Now = _now;
        _demo?.Tick(_now);
        host.Step(localMove.X, localMove.Y, jump, _options.Still ? 0f : fastTime ? FastTimeScale : 1f, _sprint, _crouch);
        if (HasPeers) _net!.Send(Wire.Packet(Msg.Snapshot, host.Snapshot().Encode()), DeliveryMethod.Sequenced, channel: 2);
        // Creatures go out 15 times a second; once more when the last one is gone.
        int mobs = World!.Mobs.All.Count;
        if (HasPeers && host.Tick % 2 == 0 && (mobs > 0 || _mobsSent > 0))
        {
            _net!.Send(Wire.Packet(Msg.Mobs, World.Mobs.Encode()), DeliveryMethod.Sequenced, channel: 1);
            _mobsSent = mobs;
        }
    }
    int _mobsSent;

    // ---------------------------------------------------------------- messages

    void OnReceived(int from, Msg type, byte[] payload)
    {
        if (_host != null) OnHostReceived(_host, from, type, payload);
        else OnClientReceived(type, payload);
    }

    /// <summary>Host: a player asks for something. Everything is checked again in HostSim.</summary>
    void OnHostReceived(HostSim host, int from, Msg type, byte[] payload)
    {
        host.Now = _now;
        (_hostRouter ??= HostRoutes()).Route(type, (host, from), payload);
    }

    MessageRouter<(HostSim Host, int From)>? _hostRouter;

    /// <summary>What the host listens for from players, message by message.</summary>
    MessageRouter<(HostSim Host, int From)> HostRoutes() => new MessageRouter<(HostSim Host, int From)>()
        .On<InputsMsg>((c, m) => { foreach (var frame in m.Frames) c.Host.EnqueueInput(c.From, frame); })
        .On<UseItemMsg>((c, m) => c.Host.Use(c.From, m.Item))
        .On<UseAtMsg>((c, m) => c.Host.UseAt(c.From, m.Item, m.Pick))
        .On<AttackMsg>((c, m) => c.Host.Attack(c.From, m.Item, m.DirX, m.DirY, m.TryUse, m.Target))
        .On<FeedMobMsg>((c, m) => c.Host.FeedMob(c.From, m.Mob))
        .On<LearnTalentMsg>((c, m) => { if (TalentTree.Exists(m.Talent)) c.Host.LearnTalent(c.From, (Talent)m.Talent); })
        .On<ConsumeMsg>((c, m) => c.Host.Consume(c.From, m.Item))
        .On<EquipMsg>((c, m) =>
        {
            if (m.Item == ItemId.None) { if (m.Slot < Equipment.Slots) c.Host.Unequip(c.From, (EquipSlot)m.Slot); }
            else c.Host.Equip(c.From, m.Item, m.Slot < Equipment.Slots ? (EquipSlot)m.Slot : null);
        })
        .On<TakeAtMsg>((c, m) => c.Host.TakeAt(c.From, new Pick(m.Q, m.R, m.Level, m.Side)))
        .On<PlaceWallMsg>((c, m) => c.Host.PlaceWall(c.From, m.Q, m.R, m.Level, m.Dir, m.Length, (WallKind)Math.Min(m.Kind, (byte)WallKindExtensions.Last)))
        .On<TakeFloorPieceMsg>((c, m) => c.Host.TakeFloorPiece(c.From, (ItemId)m.Tool, m.Q, m.R, m.Level, m.Piece))
        .On<SwapWallsMsg>((c, m) => c.Host.SwapWalls(c.From, m.Q, m.R, m.Level, m.Dir, m.Length, (WallKind)Math.Min(m.Kind, (byte)WallKindExtensions.Last)))
        .On<PlaceWallStairsMsg>((c, m) => c.Host.PlaceWallStairs(c.From, m.Q, m.R, m.Dir, m.Level, (m.Flags & 1) != 0, (m.Flags & 2) != 0, (Wood)Math.Min((m.Flags >> 2) & 3, 2)))
        .On<PlaceStairsMsg>((c, m) => c.Host.PlaceStairs(c.From, m.Q, m.R, m.Level, m.Dir, m.Item))
        .On<RespawnMsg>((c, m) => c.Host.Respawn(c.From, m.AtCot))
        .On<SleepMsg>((c, m) => c.Host.Sleep(c.From, m.Q, m.R, m.Level))
        .On<PlaceFloorMsg>((c, m) => c.Host.PlaceFloor(c.From, m.Q, m.R, m.Level, m.Q2, m.R2, m.Piece, m.Item))
        .On<KilnMsg>((c, m) => c.Host.UseKiln(c.From, m.Q, m.R, m.Level, m.Action))
        .On<PlaceDoorMsg>((c, m) => c.Host.PlaceDoor(c.From, m.Q, m.R, m.Level, m.Dir, (DoorKind)Math.Min(m.Kind, (byte)DoorKindExtensions.Last)))
        .On<DoorMsg>((c, m) => c.Host.UseDoor(c.From, m.Q, m.R, m.Level, m.Dir, m.Take))
        .On<CraftMsg>((c, m) => c.Host.Craft(c.From, m.RecipeId, m.Times))
        .On<HelloMsg>((c, m) =>
        {
            if (c.Host.Hello(c.From, m.Name)) Console.WriteLine($"[drift] player {c.From} is {c.Host.Names[c.From]}, back where they left off");
        })
        .On<HeldMsg>((c, m) => c.Host.SetHeld(c.From, m.Item, m.OffOut))
        .On<ChatMsg>((c, m) => HostChat(c.Host, c.From, m.Text));

    /// <summary>Client: news from the host.</summary>
    void OnClientReceived(Msg type, byte[] payload) => (_clientRouter ??= ClientRoutes()).Route(type, this, payload);

    MessageRouter<GameSession>? _clientRouter;

    /// <summary>What a joining player listens for from the host, message by message.</summary>
    static MessageRouter<GameSession> ClientRoutes() => new MessageRouter<GameSession>()
        .On<WelcomeMsg>((g, welcome) =>
        {
            g._myId = welcome.PlayerId;
            g._renderTick = welcome.Tick;
            g.World = new IslandWorld(welcome.Seed);
            g.Status = "";
            Console.WriteLine($"[drift] welcomed as player {g._myId} into world with seed {welcome.Seed}");
            g._net!.Send(new HelloMsg(g._myName).Encode(), DeliveryMethod.ReliableOrdered);
        })
        .OnBytes(Msg.Snapshot, (g, payload) => g.OnSnapshot(payload))
        .OnBytes(Msg.Edits, (g, payload) =>
        {
            if (g.World == null || EditOp.DecodeList(payload) is not { } ops) return;
            // The first list is everything changed before we came: no need to hear it all at once.
            g._quietEdits = !g._gotEdits || ops.Count > QuietEditCount;
            g._gotEdits = true;
            foreach (var op in ops) { g.World.Edits.Apply(op); g.OnEditEffect(op); }
            g._quietEdits = false;
        })
        .OnBytes(Msg.Inventory, (g, payload) => { if (Inventory.Decode(payload) is { } inv) g.MyInventory.CopyFrom(inv); })
        .OnBytes(Msg.Mobs, (g, payload) => g.World?.Mobs.Decode(payload))
        .On<ChatMsg>((g, said) => { if (Chat.Clean(said.Text) is { Length: > 0 } shown) g.AddChat(said.From, shown); })
        .OnBytes(Msg.Drops, (g, payload) => g.World?.Drops.Decode(payload))
        .On<NamesMsg>((g, names) =>
        {
            g._clientNames.Clear();
            foreach (var (who, name) in names.Names) g._clientNames[who] = name;
        })
        .On<HeldAllMsg>((g, all) =>
        {
            foreach (var (who, item) in all.Held)
                if (who != g._myId) g._clientHeld[who] = ItemCatalog.Exists(item) ? item : ItemId.None;
            bool mine = g._clientOffOut.Contains(g._myId);
            g._clientOffOut.Clear();
            if (all.OffOut != null) foreach (int who in all.OffOut) g._clientOffOut.Add(who);
            if (mine) g._clientOffOut.Add(g._myId); else g._clientOffOut.Remove(g._myId);
        });

    // ---------------------------------------------------------------- client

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
            if (!_clientWorn.TryGetValue(p.PeerId, out var worn)) _clientWorn[p.PeerId] = worn = new Equipment();
            worn.FromBytes(p.Worn ?? System.Array.Empty<byte>());
            if (!_remoteHistory.TryGetValue(p.PeerId, out var history))
                _remoteHistory[p.PeerId] = history = new();
            history.Add((snap.Tick, p.State));
            if (history.Count > 30) history.RemoveAt(0);
        }
        foreach (var id in _remoteHistory.Keys.Where(id => !present.Contains(id)).ToList())
        {
            _remoteHistory.Remove(id);
            _clientWorn.Remove(id);
        }
    }

    void ClientTick(Vector2 localMove, bool jump)
    {
        if (_prediction == null) return;
        _localPrev = _prediction.State;
        var input = new InputFrame(++_inputSeq, localMove.X, localMove.Y, jump, _sprint, _crouch);
        _prediction.SpeedFactor = MyInventory.Worn.SpeedFactor;   // boots (0.3.3); the host walks you at the same speed
        _prediction.ApplyLocalInput(input);

        // Animate dropped items the way the host does; only the host hands them out.
        _dropPlayers.Clear();
        _dropPlayers.Add(new(_myId, _prediction.State));
        foreach (var (id, h) in _remoteHistory) if (h.Count > 0) _dropPlayers.Add(new(id, h[^1].State));
        World!.Drops.Step(World, SimConfig.TickSeconds, _dropPlayers, null);

        _recentInputs.Add(input);
        if (_recentInputs.Count > InputsMsg.Redundancy) _recentInputs.RemoveAt(0);
        _net!.Send(new InputsMsg(_recentInputs).Encode(), DeliveryMethod.Unreliable, channel: 1);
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

    /// <summary>Everyone to draw this frame, smoothed between ticks. Also returns where the camera should look.</summary>
    /// <summary>Height (levels) of the player the camera follows, smoothed like their position.</summary>
    public float FocusZ { get; private set; }

    public IReadOnlyList<PlayerVisual> Visuals(out Vector2? focus)
    {
        _visuals.Clear();
        focus = null;
        float frac = (float)(_accumulator / SimConfig.TickSeconds);

        if (_host != null)
        {
            foreach (var (id, s) in _host.States)
            {
                var prev = _host.PrevStates[id];
                var pos = Smooth(prev, s, frac);
                var shown = s with { Z = MathHelper.Lerp(prev.Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), Held.GetValueOrDefault(id), WalkPhase(id, pos, shown), Slash(id), SlashAngle(id), HurtOf(id, shown), Outfits.Pieces(WornBy(id)), Hands(id)));
                MoveSounds(id, _visuals[^1]);
                if (id == HostId && s.Mode is PlayerMode.Walking or PlayerMode.Dead) { focus = pos; FocusZ = shown.Z; }
            }
        }
        else
        {
            if (_prediction != null)
            {
                var s = _prediction.State;
                var pos = Smooth(_localPrev, s, frac);
                var shown = s with { Z = MathHelper.Lerp(_localPrev.Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(_myId - 1), NameOf(_myId), Swing(_myId), SwingItem.GetValueOrDefault(_myId), Held.GetValueOrDefault(_myId), WalkPhase(_myId, pos, shown), Slash(_myId), SlashAngle(_myId), HurtOf(_myId, shown), Outfits.Pieces(WornBy(_myId)), Hands(_myId)));
                MoveSounds(_myId, _visuals[^1]);
                if (s.Mode is PlayerMode.Walking or PlayerMode.Dead) { focus = pos; FocusZ = shown.Z; }
            }
            foreach (var (id, history) in _remoteHistory)
            {
                var s = Interpolate(history, _renderTick);
                _visuals.Add(new PlayerVisual(new Vector2(s.X, s.Y), s, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), Held.GetValueOrDefault(id), WalkPhase(id, new Vector2(s.X, s.Y), s), Slash(id), SlashAngle(id), HurtOf(id, s), Outfits.Pieces(WornBy(id)), Hands(id)));
                MoveSounds(id, _visuals[^1]);
            }
        }
        Sfx.Listener = focus ?? Sfx.Listener;
        return _visuals;
    }

    /// <summary>Axe swing progress 0..1, or -1 when not swinging.</summary>
    float Slash(int id) => SlashStart.TryGetValue(id, out var t) && _now - t.At < SwingSeconds ? (float)((_now - t.At) / SwingSeconds) : -1f;
    float SlashAngle(int id) => SlashStart.TryGetValue(id, out var t) ? t.Angle : 0f;

    readonly Dictionary<int, (Vector2 Pos, float Z, float Walked)> _mobShown = new();
    readonly List<MobVisual> _mobVisuals = new();
    readonly Dictionary<int, float> _mobAir = new();
    readonly HashSet<int> _mobSeen = new();

    /// <summary>
    /// The creatures to draw this frame. The list itself moves in steps (30 a second on the host, 15 for
    /// those who joined), so each one is eased toward where it really is.
    /// </summary>
    public IReadOnlyList<MobVisual> MobVisuals(double dt)
    {
        _mobVisuals.Clear();
        if (World == null) return _mobVisuals;
        _mobSeen.Clear();
        float ease = MathF.Min(1f, (float)dt * 14f);
        foreach (var m in World.Mobs.All)
        {
            _mobSeen.Add(m.Id);
            var target = new Vector2(m.X, m.Y);
            var (pos, z, walked) = _mobShown.TryGetValue(m.Id, out var shown) ? shown : (target, m.Z, 0f);
            if (Vector2.Distance(pos, target) > 60f) pos = target;
            var next = pos + (target - pos) * ease;
            // (Following, courting or going to a root it stops and starts: it walks only while it covers ground.)
            bool stopStart = m.Act is MobAct.Follow or MobAct.Court or MobAct.Eye;
            if (m.Kind == MobKind.Grablin) stopStart = m.Act != MobAct.Grab && m.Act != MobAct.Poof;   // a Grablin scurries whenever it moves
            if (m.Kind == MobKind.StoneHermit) stopStart = m.Act is MobAct.Charge or MobAct.Scuttle;
            walked = m.Act is MobAct.Wander or MobAct.Flee or MobAct.Strike && m.Kind != MobKind.Grablin || stopStart && Vector2.Distance(target, pos) > 0.6f ? walked + Vector2.Distance(next, pos) : 0f;
            z += (m.Z - z) * ease;
            _mobShown[m.Id] = (next, z, walked);
            // How high a Doom Dropper is comes in steps too.
            float air = _mobAir.TryGetValue(m.Id, out float shownAir) && MathF.Abs(shownAir - m.Air) < 120f ? shownAir + (m.Air - shownAir) * MathF.Min(1f, (float)dt * 20f) : m.Air;
            if (m.Kind == MobKind.DoomDropper) _mobAir[m.Id] = air;
            _mobVisuals.Add(new MobVisual(next, z, m, walked, air));
            MobSounds(m, next);
        }
        if (_mobShown.Count > _mobSeen.Count)
            foreach (var id in _mobShown.Keys.Where(id => !_mobSeen.Contains(id)).ToList()) { MobGone(id, _mobShown[id].Pos); _mobShown.Remove(id); _mobAir.Remove(id); }
        return _mobVisuals;
    }

    readonly Dictionary<int, (int Health, double At)> _hurt = new();
    /// <summary>How long a player keeps flashing red after losing health.</summary>
    public const float HurtSeconds = 0.3f;

    /// <summary>0 to 1 through the red flash of a player who just lost health, else -1.</summary>
    float HurtOf(int id, in PlayerState s)
    {
        var (health, at) = _hurt.TryGetValue(id, out var h) ? h : (s.Health, -10.0);
        if (s.Health < health) { at = _now; Sfx.Play("player_hurt", new Vector2(s.X, s.Y), HurtVolume, 0.08f); }
        _hurt[id] = (s.Health, at);
        return _now - at < HurtSeconds ? (float)((_now - at) / HurtSeconds) : -1f;
    }

    float Swing(int id) => SwingStart.TryGetValue(id, out var t) && _now - t < SwingSeconds ? (float)((_now - t) / SwingSeconds) : -1f;

    static Vector2 Smooth(PlayerState prev, PlayerState s, float frac) => prev.Mode == s.Mode
        ? new Vector2(MathHelper.Lerp(prev.X, s.X, frac), MathHelper.Lerp(prev.Y, s.Y, frac))
        : new Vector2(s.X, s.Y);

    /// <summary>The name over a player's head: the one they chose, else "Host" or "Player N".</summary>
    string NameOf(int id)
    {
        if (IsOffline) return "";
        if (Names.GetValueOrDefault(id, "") is { Length: > 0 } chosen) return chosen;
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
        if (World != null) sb.Append($" saplings={World.Edits.Saplings.Count} drops={World.Drops.All.Count} mobs={World.Mobs.All.Count} spam={MyInventory.Count(ItemId.RawSpam)}");
        return sb.ToString();
    }

    /// <summary>World pixels a player covers in one turn of the walk animation (two steps).</summary>
    const float WalkStride = 36f, RunStrideScale = 1.3f, CrouchStrideScale = 0.7f;
    readonly Dictionary<int, (Vector2 Last, float Walked, int Still)> _walks = new();

    /// <summary>
    /// How far through the walk animation a player is, 0 to 1, or -1 when they stand still or are in the air.
    /// It follows the ground they cover rather than the clock, so the feet don't slide.
    /// </summary>
    float WalkPhase(int id, Vector2 pos, PlayerState state)
    {
        var (last, walked, still) = _walks.TryGetValue(id, out var w) ? w : (pos, 0f, 99);
        float step = Vector2.Distance(pos, last);
        if (step > 40f) step = 0f;   // a respawn, not a stride
        if (step > 0.02f) { walked += step; still = 0; } else still++;
        // A few drawn frames can show the same spot between two ticks; only then is it standing.
        if (still > 4) walked = 0f;
        _walks[id] = (pos, walked, still);
        if (still > 4 || !state.OnGround || state.Mode != PlayerMode.Walking) return -1f;
        // Strides by pace, so the feet keep up: longer running, shorter crouched.
        float stride = state.Sprinting ? WalkStride * RunStrideScale : state.Crouched ? WalkStride * CrouchStrideScale : WalkStride;
        return walked / stride % 1f;
    }
}
