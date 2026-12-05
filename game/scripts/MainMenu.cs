using System;
using Godot;

namespace Drift.Game;

/// <summary>Bare-bones menu: host a world or join one by IP.</summary>
public partial class MainMenu : CanvasLayer
{
    public event Action<int?, int>? HostPressed;
    public event Action<string, int>? JoinPressed;

    LineEdit _seed = null!, _address = null!, _port = null!;
    Label _status = null!;

    public override void _Ready()
    {
        Layer = 10;
        var backdrop = new ColorRect { Color = new Color(0.62f, 0.74f, 0.86f) };
        backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(backdrop);

        var center = new CenterContainer();
        center.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(center);

        var panel = new PanelContainer();
        center.AddChild(panel);
        var box = new VBoxContainer { CustomMinimumSize = new Vector2(220, 0) };
        box.AddThemeConstantOverride("separation", 4);
        panel.AddChild(box);

        var title = new Label { Text = "The Drift", HorizontalAlignment = HorizontalAlignment.Center };
        title.AddThemeFontSizeOverride("font_size", 24);
        box.AddChild(title);
        box.AddChild(Small("Milestone 0 prototype", HorizontalAlignment.Center));

        box.AddChild(new HSeparator());
        _seed = Field(box, "World seed (blank = random)", "");
        _port = Field(box, "Port", LaunchOptions.DefaultPort.ToString());
        var host = new Button { Text = "Host a world" };
        host.Pressed += () => HostPressed?.Invoke(int.TryParse(_seed.Text, out var s) ? s : null, Port());
        box.AddChild(host);

        box.AddChild(new HSeparator());
        _address = Field(box, "Host address", "127.0.0.1");
        var join = new Button { Text = "Join" };
        join.Pressed += () => JoinPressed?.Invoke(_address.Text.Trim(), Port());
        box.AddChild(join);

        _status = Small("", HorizontalAlignment.Center);
        _status.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        box.AddChild(_status);

        host.GrabFocus();
    }

    int Port() => int.TryParse(_port.Text, out var p) ? p : LaunchOptions.DefaultPort;

    public void SetStatus(string text)
    {
        if (_status != null) _status.Text = text;
    }

    static Label Small(string text, HorizontalAlignment align = HorizontalAlignment.Left)
    {
        var l = new Label { Text = text, HorizontalAlignment = align };
        l.AddThemeFontSizeOverride("font_size", 10);
        return l;
    }

    static LineEdit Field(VBoxContainer box, string label, string value)
    {
        box.AddChild(Small(label));
        var edit = new LineEdit { Text = value, PlaceholderText = label };
        edit.AddThemeFontSizeOverride("font_size", 12);
        box.AddChild(edit);
        return edit;
    }
}
