using System;
using System.Threading;
using System.Threading.Tasks;
using Mono.Nat;

namespace Driftlanders.Client;

/// <summary>
/// Asks the home router to send the game's port to this PC while a world is
/// hosted (UPnP or NAT-PMP, through Mono.Nat), so friends can join over the
/// internet without the host setting up port forwarding by hand. Not every
/// router allows it; when none answers, the host is told to forward the port
/// themselves. Everything here runs off the game thread and never throws into it.
/// </summary>
public sealed class PortForward : IDisposable
{
    public enum State { Searching, Open, Failed }

    readonly int _port;
    readonly object _lock = new();
    readonly CancellationTokenSource _giveUp = new();
    INatDevice? _device;
    Mapping? _mapping;
    bool _disposed;

    public State Current { get; private set; } = State.Searching;
    /// <summary>The address friends on the internet join with, once the router has told us.</summary>
    public string? PublicAddress { get; private set; }
    /// <summary>One or two short lines for the host about how it went.</summary>
    public string Note { get; private set; }

    /// <summary>How long to wait for a router to answer before giving up.</summary>
    public static readonly TimeSpan SearchTime = TimeSpan.FromSeconds(8);

    public PortForward(int port)
    {
        _port = port;
        Note = "Asking your router to open the port...";
        try
        {
            NatUtility.DeviceFound += OnDeviceFound;
            NatUtility.StartDiscovery();
        }
        catch (Exception e) { Fail(e.Message); return; }
        _ = Task.Delay(SearchTime, _giveUp.Token).ContinueWith(t =>
        {
            if (t.IsCanceled) return;
            lock (_lock) if (Current == State.Searching) Fail("no router answered");
        }, TaskScheduler.Default);
    }

    async void OnDeviceFound(object? sender, DeviceEventArgs e)
    {
        lock (_lock)
        {
            if (_disposed || _device != null) return;   // the first router that answers is the one
            _device = e.Device;
        }
        try
        {
            var mapping = await e.Device.CreatePortMapAsync(new Mapping(Protocol.Udp, _port, _port, 0, "Driftlanders"));
            string? address = null;
            try { address = (await e.Device.GetExternalIPAsync())?.ToString(); } catch (Exception) { }
            bool late;
            lock (_lock)
            {
                late = _disposed;
                if (!late)
                {
                    _mapping = mapping;
                    PublicAddress = address;
                    Current = State.Open;
                    Note = address != null ? $"Port {_port} is open. Friends join with\n{address}" : $"Port {_port} is open on your router.";
                }
            }
            if (late) { try { await e.Device.DeletePortMapAsync(mapping); } catch (Exception) { } }
            Console.WriteLine($"[drift] UPnP: {Note.Replace('\n', ' ')}");
        }
        catch (Exception ex)
        {
            lock (_lock) { _device = null; if (Current == State.Searching) Fail(ex.Message); }
        }
        finally { StopSearch(); }
    }

    void Fail(string why)
    {
        Current = State.Failed;
        Note = $"Port {_port} could not be opened.\nForward UDP {_port} on your router.";
        Console.WriteLine($"[drift] UPnP: could not open port {_port} ({why})");
        StopSearch();
    }

    void StopSearch()
    {
        try { _giveUp.Cancel(); NatUtility.DeviceFound -= OnDeviceFound; NatUtility.StopDiscovery(); } catch (Exception) { }
    }

    /// <summary>Stops hosting: the router is asked to close the port again (waits a moment for it, no longer).</summary>
    public void Dispose()
    {
        INatDevice? device; Mapping? mapping;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            device = _device; mapping = _mapping;
        }
        StopSearch();
        if (device != null && mapping != null)
        {
            try { device.DeletePortMapAsync(mapping).Wait(TimeSpan.FromSeconds(2)); } catch (Exception) { }
        }
    }
}
