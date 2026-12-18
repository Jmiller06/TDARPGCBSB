namespace Driftlanders.Client;

/// <summary>
/// Crouching from Ctrl (Miller, 0.3.3): held, you crouch; a quick double tap locks the crouch on so Ctrl can be let go,
/// and another double tap lets it off. A single tap while locked leaves it locked.
/// </summary>
public sealed class CrouchToggle
{
    /// <summary>Most seconds between two taps that still count as a double tap.</summary>
    public const double DoubleTapSeconds = 0.35;

    bool _wasDown;
    double _lastPress = double.NegativeInfinity;

    /// <summary>Whether the crouch is locked on.</summary>
    public bool Locked { get; private set; }

    /// <summary>One frame: whether the key is down now and the time in seconds. Returns whether to crouch.</summary>
    public bool Update(bool down, double now)
    {
        if (down && !_wasDown)
        {
            if (now - _lastPress <= DoubleTapSeconds) { Locked = !Locked; _lastPress = double.NegativeInfinity; }
            else _lastPress = now;
        }
        _wasDown = down;
        return down || Locked;
    }

    /// <summary>Lets the lock off (a new game, dying).</summary>
    public void Reset() { Locked = false; _wasDown = false; _lastPress = double.NegativeInfinity; }
}
