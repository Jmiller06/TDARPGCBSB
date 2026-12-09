using System.Collections.Generic;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Net;

/// <summary>
/// The host keeps one of these per remote player. Inputs arrive over the
/// network in bursts; the host consumes exactly one per tick so the client's
/// prediction and the host's simulation step in lockstep.
/// </summary>
public sealed class HostInputQueue
{
    const int MaxBuffered = 6;
    readonly Queue<InputFrame> _queue = new();
    InputFrame _last;

    public int LastProcessedSeq { get; private set; }

    public void Enqueue(InputFrame input)
    {
        // Drop duplicates and late arrivals; unreliable channels can reorder.
        if (input.Seq <= LastProcessedSeq || input.Seq <= _last.Seq) return;
        _last = input;
        _queue.Enqueue(input);
        // If a client floods us (or lagged and caught up), skip the backlog
        // rather than letting it run permanently behind.
        while (_queue.Count > MaxBuffered) _queue.Dequeue();
    }

    /// <summary>The input to simulate this tick.</summary>
    public InputFrame Next()
    {
        if (_queue.Count > 0)
        {
            var next = _queue.Dequeue();
            LastProcessedSeq = next.Seq;
            return next;
        }
        // Nothing arrived this tick: stand still rather than guess. The
        // client's prediction gets a small correction, which is better than
        // the host moving a player who has already let go of the keys.
        return new InputFrame(LastProcessedSeq, 0f, 0f);
    }
}
