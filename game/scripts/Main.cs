using System;
using Godot;

namespace Drift.Game;

/// <summary>
/// Root of the game. Shows the menu, or starts hosting/joining straight
/// away when launched with --host or --join.
/// </summary>
public partial class Main : Node
{
    LaunchOptions _options = new();
    MainMenu? _menu;
    GameSession? _session;
    double _elapsed;

    public override void _Ready()
    {
        InputSetup.Register();
        _options = LaunchOptions.FromCommandLine();

        _menu = new MainMenu { Name = "Menu" };
        _menu.HostPressed += (seed, port) => StartSession(host: true, address: null, port, seed);
        _menu.JoinPressed += (address, port) => StartSession(host: false, address, port, null);
        AddChild(_menu);

        if (_options.AutoStart)
            StartSession(_options.Host, _options.JoinAddress, _options.Port, _options.Seed);
    }

    void StartSession(bool host, string? address, int port, int? seed)
    {
        EndSession(null);
        // Every peer must use the same node path for RPCs to line up.
        _session = new GameSession(_options) { Name = "Session" };
        _session.Ended += EndSession;
        AddChild(_session);
        _menu!.Visible = false;

        var error = host
            ? _session.StartHost(port, seed ?? (int)(GD.Randi() & 0x7fffffff))
            : _session.StartClient(address ?? "127.0.0.1", port);
        if (error != null)
            EndSession(error);
    }

    void EndSession(string? reason)
    {
        if (_session != null)
        {
            _session.Shutdown();
            _session.QueueFree();
            _session = null;
        }
        if (_menu != null)
        {
            _menu.Visible = true;
            _menu.SetStatus(reason ?? "");
        }
        DisplayServer.WindowSetTitle("The Drift");
        if (reason != null) GD.Print($"[drift] session ended: {reason}");
    }

    public override void _Process(double delta)
    {
        _elapsed += delta;
        if (_options.QuitAfter > 0 && _elapsed >= _options.QuitAfter)
        {
            if (!string.IsNullOrEmpty(_options.Screenshot))
            {
                var img = GetViewport().GetTexture().GetImage();
                img.SavePng(_options.Screenshot);
                GD.Print($"[drift] screenshot saved to {_options.Screenshot}");
            }
            _options.QuitAfter = 0;
            GetTree().Quit();
        }
    }
}
