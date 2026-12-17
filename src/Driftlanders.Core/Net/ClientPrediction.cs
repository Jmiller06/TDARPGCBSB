using System.Collections.Generic;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Net;

/// <summary>
/// Client-side prediction for the local player. Inputs are applied
/// immediately so movement feels instant, and kept until the host
/// acknowledges them. When a snapshot arrives, the host's state is taken as
/// truth and the inputs it has not seen yet are replayed on top of it.
/// </summary>
public sealed class ClientPrediction
{
    readonly IslandWorld _world;
    readonly List<InputFrame> _pending = new();

    public PlayerState State;

    /// <summary>Distance, in pixels, of the last correction. Handy for a debug overlay.</summary>
    public float LastCorrection { get; private set; }

    /// <summary>What the local player's worn items multiply walking speed by; must match the host's (0.3.3).</summary>
    public float SpeedFactor { get; set; } = 1f;

    public int PendingCount => _pending.Count;

    public ClientPrediction(IslandWorld world, PlayerState initial)
    {
        _world = world;
        State = initial;
    }

    public void ApplyLocalInput(InputFrame input)
    {
        _pending.Add(input);
        if (_pending.Count > 120) _pending.RemoveAt(0); // host stopped answering; don't grow forever
        PlayerSim.Step(ref State, input, _world, speedFactor: SpeedFactor);
    }

    public void Reconcile(PlayerState authoritative, int lastAckedSeq)
    {
        _pending.RemoveAll(i => i.Seq <= lastAckedSeq);

        var replay = authoritative;
        foreach (var input in _pending)
            PlayerSim.Step(ref replay, input, _world, speedFactor: SpeedFactor);

        float dx = replay.X - State.X, dy = replay.Y - State.Y;
        LastCorrection = System.MathF.Sqrt(dx * dx + dy * dy);
        State = replay;
    }
}
