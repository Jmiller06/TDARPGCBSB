using Godot;

namespace Drift.Game;

/// <summary>
/// The endless cloud sea beneath the islands: two slow parallax layers over
/// a sky colour that follows the time of day.
/// </summary>
public partial class SkyBackdrop : Node2D
{
    static readonly Color DaySky = new(0.62f, 0.74f, 0.86f);
    static readonly Color NightSky = new(0.015f, 0.02f, 0.05f);

    public override void _Ready()
    {
        ZIndex = -100;
        var tex = GD.Load<Texture2D>("res://art/clouds.png");
        AddLayer(tex, scroll: 0.35f, drift: new Vector2(-3, 1), alpha: 0.45f, offset: Vector2.Zero);
        AddLayer(tex, scroll: 0.6f, drift: new Vector2(-7, 2), alpha: 0.8f, offset: new Vector2(130, 70));
    }

    void AddLayer(Texture2D tex, float scroll, Vector2 drift, float alpha, Vector2 offset)
    {
        var size = tex.GetSize();
        var layer = new Parallax2D
        {
            ScrollScale = new Vector2(scroll, scroll),
            RepeatSize = size,
            RepeatTimes = 8,
            Autoscroll = drift,
            ScrollOffset = offset,
        };
        layer.AddChild(new Sprite2D { Texture = tex, Centered = false, Modulate = new Color(1, 1, 1, alpha) });
        AddChild(layer);
    }

    /// <summary>brightness: 0 = starless night, 1 = broad daylight.</summary>
    public void SetBrightness(float brightness)
        => RenderingServer.SetDefaultClearColor(NightSky.Lerp(DaySky, brightness));
}
