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

/// <summary>The session's network side: what the host sends, chat, the messages each side takes, and a joined player's snapshots and prediction.</summary>
public sealed partial class GameSession
{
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
}
