using Driftlanders.Core.Canvas;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using LiteNetLib;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>What the renderer needs each frame: who and what to draw where, with their swings, steps and hurt flashes.</summary>
public sealed partial class GameSession
{
    /// <summary>Everyone to draw this frame, smoothed between ticks. Also returns where the camera should look.</summary>
    /// <summary>Height (levels) of the player the camera follows, smoothed like their position.</summary>
    public float FocusZ { get; private set; }

    public IReadOnlyList<PlayerVisual> Visuals(out Vector2? focus)
    {
        _visuals.Clear();
        focus = null;
        float frac = (float)(_accumulator / SimConfig.TickSeconds);

        if (_host != null)
        {
            foreach (var (id, s) in _host.States)
            {
                var prev = _host.PrevStates[id];
                var pos = Smooth(prev, s, frac);
                var shown = s with { Z = MathHelper.Lerp(prev.Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), Held.GetValueOrDefault(id), WalkPhase(id, pos, shown), Slash(id), SlashAngle(id), HurtOf(id, shown), Outfits.Pieces(WornBy(id)), Hands(id)));
                MoveSounds(id, _visuals[^1]);
                if (id == HostId && s.Mode is PlayerMode.Walking or PlayerMode.Dead) { focus = pos; FocusZ = shown.Z; }
            }
        }
        else
        {
            if (_prediction != null)
            {
                var s = _prediction.State;
                var pos = Smooth(_localPrev, s, frac);
                var shown = s with { Z = MathHelper.Lerp(_localPrev.Z, s.Z, frac) };
                _visuals.Add(new PlayerVisual(pos, shown, WorldRenderer.PlayerColor(_myId - 1), NameOf(_myId), Swing(_myId), SwingItem.GetValueOrDefault(_myId), Held.GetValueOrDefault(_myId), WalkPhase(_myId, pos, shown), Slash(_myId), SlashAngle(_myId), HurtOf(_myId, shown), Outfits.Pieces(WornBy(_myId)), Hands(_myId)));
                MoveSounds(_myId, _visuals[^1]);
                if (s.Mode is PlayerMode.Walking or PlayerMode.Dead) { focus = pos; FocusZ = shown.Z; }
            }
            foreach (var (id, history) in _remoteHistory)
            {
                var s = Interpolate(history, _renderTick);
                _visuals.Add(new PlayerVisual(new Vector2(s.X, s.Y), s, WorldRenderer.PlayerColor(id - 1), NameOf(id), Swing(id), SwingItem.GetValueOrDefault(id), Held.GetValueOrDefault(id), WalkPhase(id, new Vector2(s.X, s.Y), s), Slash(id), SlashAngle(id), HurtOf(id, s), Outfits.Pieces(WornBy(id)), Hands(id)));
                MoveSounds(id, _visuals[^1]);
            }
        }
        Sfx.Listener = focus ?? Sfx.Listener;
        return _visuals;
    }

    /// <summary>Axe swing progress 0..1, or -1 when not swinging.</summary>
    float Slash(int id) => SlashStart.TryGetValue(id, out var t) && _now - t.At < SwingSeconds ? (float)((_now - t.At) / SwingSeconds) : -1f;
    float SlashAngle(int id) => SlashStart.TryGetValue(id, out var t) ? t.Angle : 0f;

    readonly Dictionary<int, (Vector2 Pos, float Z, float Walked)> _mobShown = new();
    readonly List<MobVisual> _mobVisuals = new();
    readonly Dictionary<int, float> _mobAir = new();
    readonly HashSet<int> _mobSeen = new();

    /// <summary>
    /// The creatures to draw this frame. The list itself moves in steps (30 a second on the host, 15 for
    /// those who joined), so each one is eased toward where it really is.
    /// </summary>
    public IReadOnlyList<MobVisual> MobVisuals(double dt)
    {
        _mobVisuals.Clear();
        if (World == null) return _mobVisuals;
        _mobSeen.Clear();
        float ease = MathF.Min(1f, (float)dt * 14f);
        foreach (var m in World.Mobs.All)
        {
            _mobSeen.Add(m.Id);
            var target = new Vector2(m.X, m.Y);
            var (pos, z, walked) = _mobShown.TryGetValue(m.Id, out var shown) ? shown : (target, m.Z, 0f);
            if (Vector2.Distance(pos, target) > 60f) pos = target;
            var next = pos + (target - pos) * ease;
            // (Following, courting or going to a root it stops and starts: it walks only while it covers ground.)
            bool stopStart = m.Act is MobAct.Follow or MobAct.Court or MobAct.Eye;
            if (m.Kind == MobKind.Grablin) stopStart = m.Act != MobAct.Grab && m.Act != MobAct.Poof;   // a Grablin scurries whenever it moves
            if (m.Kind == MobKind.StoneHermit) stopStart = m.Act is MobAct.Charge or MobAct.Scuttle;
            walked = m.Act is MobAct.Wander or MobAct.Flee or MobAct.Strike && m.Kind != MobKind.Grablin || stopStart && Vector2.Distance(target, pos) > 0.6f ? walked + Vector2.Distance(next, pos) : 0f;
            z += (m.Z - z) * ease;
            _mobShown[m.Id] = (next, z, walked);
            // How high a Doom Dropper is comes in steps too.
            float air = _mobAir.TryGetValue(m.Id, out float shownAir) && MathF.Abs(shownAir - m.Air) < 120f ? shownAir + (m.Air - shownAir) * MathF.Min(1f, (float)dt * 20f) : m.Air;
            if (m.Kind == MobKind.DoomDropper) _mobAir[m.Id] = air;
            _mobVisuals.Add(new MobVisual(next, z, m, walked, air));
            MobSounds(m, next);
        }
        if (_mobShown.Count > _mobSeen.Count)
            foreach (var id in _mobShown.Keys.Where(id => !_mobSeen.Contains(id)).ToList()) { MobGone(id, _mobShown[id].Pos); _mobShown.Remove(id); _mobAir.Remove(id); }
        return _mobVisuals;
    }

    readonly Dictionary<int, (int Health, double At)> _hurt = new();
    /// <summary>How long a player keeps flashing red after losing health.</summary>
    public const float HurtSeconds = 0.3f;

    /// <summary>0 to 1 through the red flash of a player who just lost health, else -1.</summary>
    float HurtOf(int id, in PlayerState s)
    {
        var (health, at) = _hurt.TryGetValue(id, out var h) ? h : (s.Health, -10.0);
        if (s.Health < health) { at = _now; Sfx.Play("player_hurt", new Vector2(s.X, s.Y), HurtVolume, 0.08f); }
        _hurt[id] = (s.Health, at);
        return _now - at < HurtSeconds ? (float)((_now - at) / HurtSeconds) : -1f;
    }

    float Swing(int id) => SwingStart.TryGetValue(id, out var t) && _now - t < SwingSeconds ? (float)((_now - t) / SwingSeconds) : -1f;

    static Vector2 Smooth(PlayerState prev, PlayerState s, float frac) => prev.Mode == s.Mode
        ? new Vector2(MathHelper.Lerp(prev.X, s.X, frac), MathHelper.Lerp(prev.Y, s.Y, frac))
        : new Vector2(s.X, s.Y);

    /// <summary>The name over a player's head: the one they chose, else "Host" or "Player N".</summary>
    string NameOf(int id)
    {
        if (IsOffline) return "";
        if (Names.GetValueOrDefault(id, "") is { Length: > 0 } chosen) return chosen;
        return (id == HostId ? "Host" : $"Player {id}") + (id == _myId ? " (you)" : "");
    }

    public string LogLine(double elapsed)
    {
        var sb = new StringBuilder($"[drift] {(IsOffline ? "solo" : IsHost ? "host" : $"client {_myId}")} t={elapsed:0.0}s time={Clock.ClockText} players:");
        foreach (var v in _visuals.OrderBy(v => v.Name))
            sb.Append($" {(v.Name.Length == 0 ? "you" : v.Name.Replace(" (you)", ""))}@({v.WorldPos.X:0},{v.WorldPos.Y:0})");
        if (MyState is { } m) sb.Append($" myHP={m.Health} mode={m.Mode}");
        if (_prediction != null) sb.Append($" corr={_prediction.LastCorrection:0.00}");
        sb.Append(" items:");
        foreach (var r in MyInventory.Rows) sb.Append($" {r.Id}x{r.Count}");
        if (World != null) sb.Append($" saplings={World.Edits.Saplings.Count} drops={World.Drops.All.Count} mobs={World.Mobs.All.Count} spam={MyInventory.Count(ItemId.RawSpam)}");
        return sb.ToString();
    }

    /// <summary>World pixels a player covers in one turn of the walk animation (two steps).</summary>
    const float WalkStride = 36f, RunStrideScale = 1.3f, CrouchStrideScale = 0.7f;
    readonly Dictionary<int, (Vector2 Last, float Walked, int Still)> _walks = new();

    /// <summary>
    /// How far through the walk animation a player is, 0 to 1, or -1 when they stand still or are in the air.
    /// It follows the ground they cover rather than the clock, so the feet don't slide.
    /// </summary>
    float WalkPhase(int id, Vector2 pos, PlayerState state)
    {
        var (last, walked, still) = _walks.TryGetValue(id, out var w) ? w : (pos, 0f, 99);
        float step = Vector2.Distance(pos, last);
        if (step > 40f) step = 0f;   // a respawn, not a stride
        if (step > 0.02f) { walked += step; still = 0; } else still++;
        // A few drawn frames can show the same spot between two ticks; only then is it standing.
        if (still > 4) walked = 0f;
        _walks[id] = (pos, walked, still);
        if (still > 4 || !state.OnGround || state.Mode != PlayerMode.Walking) return -1f;
        // Strides by pace, so the feet keep up: longer running, shorter crouched.
        float stride = state.Sprinting ? WalkStride * RunStrideScale : state.Crouched ? WalkStride * CrouchStrideScale : WalkStride;
        return walked / stride % 1f;
    }
}
