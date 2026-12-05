using Godot;

namespace Drift.Game;

/// <summary>
/// Registers input actions in code so the prototype works with no editor
/// setup. Later these can move to Project Settings > Input Map for rebinding.
/// </summary>
public static class InputSetup
{
    public static void Register()
    {
        Add("move_left", Key.A, Key.Left, JoyAxis.LeftX, -1);
        Add("move_right", Key.D, Key.Right, JoyAxis.LeftX, 1);
        Add("move_up", Key.W, Key.Up, JoyAxis.LeftY, -1);
        Add("move_down", Key.S, Key.Down, JoyAxis.LeftY, 1);
        Add("fast_time", Key.T);
        Add("toggle_debug", Key.F3);
        Add("toggle_zoom", Key.Z);
        Add("leave", Key.Escape);
    }

    static void Add(string action, Key key, Key? alt = null, JoyAxis? axis = null, float axisDir = 0)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, 0.25f);
        InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key });
        if (alt is { } a)
            InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = a });
        if (axis is { } ax)
            InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = ax, AxisValue = axisDir });
    }
}
