using Godot;

namespace Drift.Game;

/// <summary>Text overlay: status, health, time of day, controls.</summary>
public partial class Hud : CanvasLayer
{
    Label _status = null!, _debug = null!, _help = null!;
    public bool DebugVisible { get => _debug.Visible; set => _debug.Visible = value; }

    public override void _Ready()
    {
        Layer = 5;
        _status = MakeLabel(new Vector2(6, 4), 10);
        _debug = MakeLabel(new Vector2(6, 40), 8);
        _debug.Visible = false;
        _help = MakeLabel(new Vector2(6, 340), 8);
        _help.Text = "WASD / arrows: move    Z: zoom out    T: speed up time (host)    F3: debug    Esc: leave";
    }

    Label MakeLabel(Vector2 pos, int size)
    {
        var l = new Label { Position = pos };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.8f));
        l.AddThemeConstantOverride("outline_size", 3);
        AddChild(l);
        return l;
    }

    public void SetStatus(string text) => _status.Text = text;
    public void SetDebug(string text) => _debug.Text = text;
}
