using Drift.Core.Sim;
using Godot;

namespace Drift.Game;

/// <summary>Draws one player: tinted sprite, name tag, and a lantern glow for the dark.</summary>
public partial class PlayerView : Node2D
{
    static readonly Color[] Tints =
    {
        new(0.95f, 0.55f, 0.35f), new(0.40f, 0.70f, 0.95f), new(0.60f, 0.85f, 0.45f), new(0.90f, 0.75f, 0.30f),
        new(0.80f, 0.50f, 0.90f), new(0.95f, 0.45f, 0.60f), new(0.40f, 0.85f, 0.80f), new(0.85f, 0.85f, 0.85f),
    };

    Sprite2D _sprite = null!;
    Label _tag = null!;
    PointLight2D _light = null!;
    readonly string _name;
    readonly Color _tint;

    public PlayerView(string name, int colorIndex)
    {
        _name = name;
        _tint = Tints[((colorIndex % Tints.Length) + Tints.Length) % Tints.Length];
    }

    public override void _Ready()
    {
        _sprite = new Sprite2D
        {
            Texture = GD.Load<Texture2D>("res://art/player.png"),
            Offset = new Vector2(0, -8), // feet at the node's origin
            Modulate = _tint,
        };
        AddChild(_sprite);

        _tag = new Label
        {
            Text = _name,
            Position = new Vector2(-30, -30),
            Size = new Vector2(60, 10),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        _tag.AddThemeFontSizeOverride("font_size", 8);
        _tag.AddThemeColorOverride("font_outline_color", Colors.Black);
        _tag.AddThemeConstantOverride("outline_size", 3);
        AddChild(_tag);

        // A small warm lantern. At night it is most of what you can see.
        _light = new PointLight2D
        {
            Texture = GD.Load<Texture2D>("res://art/light.png"),
            TextureScale = 1.6f,
            Color = new Color(1f, 0.78f, 0.5f),
            Position = new Vector2(0, -6),
        };
        AddChild(_light);
    }

    public void SetNight(float darkness) => _light.Energy = 0.2f + 1.1f * darkness;

    public void Show(Vector2 position, in PlayerState s)
    {
        Position = position;
        if (s.FaceX < -0.1f) _sprite.FlipH = true;
        else if (s.FaceX > 0.1f) _sprite.FlipH = false;

        if (s.Mode == PlayerMode.Falling)
        {
            // Sink and shrink into the clouds, drawn behind the island.
            float t = Mathf.Clamp(s.FallTime / SimConfig.FallDuration, 0f, 1f);
            ZIndex = -50;
            _sprite.Scale = Vector2.One * (1f - 0.7f * t);
            _sprite.Position = new Vector2(0, 40f * t * t);
            _sprite.Modulate = new Color(_tint, 1f - t);
            _tag.Visible = false;
        }
        else
        {
            ZIndex = 1;
            _sprite.Scale = Vector2.One;
            _sprite.Position = Vector2.Zero;
            _sprite.Modulate = _tint;
            _tag.Visible = true;
        }
    }
}
