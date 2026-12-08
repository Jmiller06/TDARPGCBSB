using System;
using System.Net;
using System.Net.Sockets;
using LiteNetLib;
using LiteNetLib.Utils;

namespace Drift.Iso;

/// <summary>
/// Thin wrapper over LiteNetLib (reliable UDP). It only moves byte messages; what they mean lives in
/// GameSession and in Drift.Core's Snapshot format.
///
/// Peer ids: the host is 1, and each
/// joining player gets a number from 2 upward.
/// </summary>
public sealed class NetLink : IDisposable
{
    public const string ConnectKey = "driftlanders";
    public const int MaxClients = 7; // 8 players including the host

    public enum Msg : byte { Welcome = 1, Inputs = 2, Snapshot = 3, UseItem = 4, Inventory = 5, Edits = 6, UseAt = 7, Drops = 8, Craft = 9, Hello = 10, Names = 11, PlaceWall = 12, TakeAt = 13, Held = 14 }

    readonly EventBasedNetListener _listener = new();
    readonly NetManager _net;
    readonly NetDataWriter _writer = new();
    NetPeer? _server;

    public bool IsHost { get; }

    /// <summary>Host: a player connected (their peer id).</summary>
    public event Action<int>? PeerJoined;
    /// <summary>Host: a player left.</summary>
    public event Action<int>? PeerLeft;
    /// <summary>A message arrived: (from peer id, type, payload).</summary>
    public event Action<int, Msg, NetDataReader>? Received;
    /// <summary>Client: connection to the host was lost or refused (reason).</summary>
    public event Action<string>? Disconnected;
    public event Action? Connected;

    NetLink(bool host)
    {
        IsHost = host;
        _net = new NetManager(_listener)
        {
            AutoRecycle = true,
            UnconnectedMessagesEnabled = false,
            DisconnectTimeout = 8000,
            ChannelsCount = 3,
        };

        _listener.ConnectionRequestEvent += req =>
        {
            // A joiner sends the key and their game version. Only the same version gets in:
            // both sides run the same rules code, so a mismatch would go wrong in odd ways.
            if (!IsHost || !req.Data.TryGetString(out var key) || key != ConnectKey) { req.Reject(); return; }
            req.Data.TryGetString(out var theirVersion);
            string? refusal = theirVersion != GameVersion.Current
                ? $"The host is on version {GameVersion.Current}, you are on {theirVersion ?? "an older one"}. Update both and try again."
                : _net.ConnectedPeersCount >= MaxClients ? "That world is full." : null;
            if (refusal == null) { req.Accept(); return; }
            var why = new NetDataWriter();
            why.Put(refusal);
            req.Reject(why);
        };
        _listener.PeerConnectedEvent += peer =>
        {
            if (IsHost) PeerJoined?.Invoke(IdOf(peer));
            else Connected?.Invoke();
        };
        _listener.PeerDisconnectedEvent += (peer, info) =>
        {
            if (IsHost) PeerLeft?.Invoke(IdOf(peer));
            else Disconnected?.Invoke(info.Reason switch
            {
                DisconnectReason.ConnectionFailed => "Could not reach the host.",
                DisconnectReason.Timeout => "Lost connection to the host.",
                DisconnectReason.ConnectionRejected => info.AdditionalData != null && info.AdditionalData.TryGetString(out var why)
                    ? why : "The host turned us away (full, or a different version).",
                DisconnectReason.RemoteConnectionClose => "The host closed the world.",
                _ => $"Disconnected ({info.Reason}).",
            });
        };
        _listener.NetworkReceiveEvent += (peer, reader, channel, method) =>
        {
            if (reader.AvailableBytes < 1) return;
            var type = (Msg)reader.GetByte();
            Received?.Invoke(IsHost ? IdOf(peer) : 1, type, reader);
        };
    }

    static int IdOf(NetPeer peer) => peer.Id + 2;

    /// <returns>The link, or null with an error message.</returns>
    public static (NetLink? Link, string? Error) Host(int port)
    {
        var link = new NetLink(host: true);
        if (!link._net.Start(port))
        {
            link.Dispose();
            return (null, $"Could not host on port {port}. Is another copy already hosting?");
        }
        return (link, null);
    }

    public static (NetLink? Link, string? Error) Join(string address, int port)
    {
        var link = new NetLink(host: false);
        if (!link._net.Start())
        {
            link.Dispose();
            return (null, "Could not open a network socket.");
        }
        try
        {
            var hello = new NetDataWriter();
            hello.Put(ConnectKey);
            hello.Put(GameVersion.Current);
            link._server = link._net.Connect(address, port, hello);
        }
        catch (Exception e) when (e is SocketException or ArgumentException or FormatException)
        {
            link.Dispose();
            return (null, $"Bad address '{address}'.");
        }
        if (link._server == null)
        {
            link.Dispose();
            return (null, $"Could not connect to {address}:{port}.");
        }
        return (link, null);
    }

    public void Poll() => _net.PollEvents();

    public int PeerCount => _net.ConnectedPeersCount;

    /// <summary>Round trip time to the host in ms, for the debug overlay.</summary>
    public int Ping => _server?.Ping * 2 ?? 0;

    public NetDataWriter Begin(Msg type)
    {
        _writer.Reset();
        _writer.Put((byte)type);
        return _writer;
    }

    /// <summary>Host: send the message in Begin()'s writer to one player.</summary>
    public void SendTo(int peerId, DeliveryMethod method, byte channel = 0)
    {
        var peer = _net.GetPeerById(peerId - 2);
        peer?.Send(_writer, channel, method);
    }

    /// <summary>Host: send to every player. Client: send to the host.</summary>
    public void SendAll(DeliveryMethod method, byte channel = 0) => _net.SendToAll(_writer, channel, method);

    public void Dispose() => _net.Stop();
}
