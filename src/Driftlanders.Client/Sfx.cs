using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Audio;

namespace Driftlanders.Client;

/// <summary>
/// Sound effects: WAVs in sounds/ (made by tools/make-sounds.py), loaded by name. A name with
/// numbered variants (step_0, step_1, ...) plays one of them at random, with a little pitch
/// jitter so repeats don't sound mechanical. Sounds placed in the world get quieter and pan
/// with distance from the listener. With no audio device (or --mute) everything is silent.
/// </summary>
public static class Sfx
{
    static readonly Dictionary<string, List<SoundEffect>> _sounds = new();
    static readonly Dictionary<string, double> _lastPlayed = new();
    static readonly Random _rng = new();
    static bool _ok;
    static double _clock;

    /// <summary>All effects together, 0 to 1: master volume times effects volume, set from Options.</summary>
    /// <summary>Effects volume from Options. Setting it also turns the running loops (wind, fire) up or down at once.</summary>
    public static float Volume
    {
        get => _volume;
        set { _volume = value; RefreshLoops(); }
    }
    static float _volume = 0.8f;
    static readonly Dictionary<string, SoundEffectInstance> _loops = new();
    static readonly Dictionary<string, float> _loopLevel = new();
    /// <summary>Where the ears are: the player the camera follows.</summary>
    public static Vector2? Listener;
    /// <summary>Sounds closer than this are at full volume; past HearRange they can't be heard.</summary>
    public const float NearRange = 120f, HearRange = 650f;

    public static bool Enabled => _ok;
    /// <summary>Test aid (--sound-log): print each sound as it is asked for, heard or not.</summary>
    public static bool Log;

    public static void Load(string dir)
    {
        _ok = false;
        if (!Directory.Exists(dir)) return;
        try
        {
            foreach (var path in Directory.GetFiles(dir, "*.wav"))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                int us = name.LastIndexOf('_');
                if (us > 0 && int.TryParse(name[(us + 1)..], out _)) name = name[..us];
                using var fs = File.OpenRead(path);
                var fx = SoundEffect.FromStream(fs);
                if (!_sounds.TryGetValue(name, out var list)) _sounds[name] = list = new();
                list.Add(fx);
            }
            _ok = _sounds.Count > 0;
        }
        catch (Exception e)
        {
            // No sound card, no OpenAL: play on in silence.
            Console.WriteLine($"[drift] sound off: {e.GetType().Name}: {e.Message}");
            _sounds.Clear();
        }
        if (_ok) Console.WriteLine($"[drift] loaded {_sounds.Count} sounds");
    }

    public static void Advance(double dt) => _clock += dt;

    /// <summary>
    /// A looping sound (wind, fire), kept going while it is asked for each frame. The level eases
    /// toward the volume given, so it fades in and out; at 0 it pauses.
    /// </summary>
    public static void Loop(string name, float volume, float dt)
    {
        if (!_ok || !_sounds.TryGetValue(name, out var list)) return;
        float level = _loopLevel.GetValueOrDefault(name);
        level += (volume - level) * MathF.Min(1f, dt * 2f);
        if (MathF.Abs(level - volume) < 0.002f) level = volume;
        _loopLevel[name] = level;
        try
        {
            if (!_loops.TryGetValue(name, out var inst))
            {
                if (level <= 0.001f) return;
                _loops[name] = inst = list[0].CreateInstance();
                inst.IsLooped = true;
            }
            inst.Volume = Math.Clamp(level * Volume, 0f, 1f);
            if (level <= 0.001f) { if (inst.State == SoundState.Playing) inst.Pause(); }
            else if (inst.State != SoundState.Playing) inst.Play();
        }
        catch (Exception) { }
    }

    /// <summary>
    /// Put the effects volume into the loops now, not on their next Loop call: the game is paused
    /// under the Options menu in single player, so nothing else would touch them until it resumes.
    /// </summary>
    static void RefreshLoops()
    {
        foreach (var (name, inst) in _loops)
        {
            try { inst.Volume = Math.Clamp(_loopLevel.GetValueOrDefault(name) * _volume, 0f, 1f); }
            catch (Exception) { }
        }
    }

    /// <summary>Stop every loop at once (leaving a game).</summary>
    public static void StopLoops()
    {
        foreach (var inst in _loops.Values) { try { inst.Stop(); } catch (Exception) { } }
        _loopLevel.Clear();
    }

    /// <summary>Play a sound with no place in the world (or the listener's own).</summary>
    public static void Play(string name, float volume = 1f, float pitchJitter = 0.06f) => Play(name, null, volume, pitchJitter);

    /// <summary>Play a sound at a spot in the world: quieter the farther from the listener.</summary>
    public static void Play(string name, Vector2? at, float volume = 1f, float pitchJitter = 0.06f)
    {
        if (Log) Console.WriteLine($"[sound] {_clock:0.00} {name} vol={volume:0.00}{(at is { } a && Listener is { } l ? $" dist={Vector2.Distance(a, l):0}" : "")}");
        if (!_ok || Volume <= 0f || !_sounds.TryGetValue(name, out var list)) return;
        float pan = 0f;
        if (at is { } p && Listener is { } ear)
        {
            float d = Vector2.Distance(p, ear);
            if (d >= HearRange) return;
            if (d > NearRange) volume *= 1f - (d - NearRange) / (HearRange - NearRange);
            pan = Math.Clamp(Iso.ToScreen(p.X - ear.X, p.Y - ear.Y).X / 300f, -0.6f, 0.6f);
        }
        // The same sound twice in one moment (two hits landing together) just sounds louder.
        string key = name;
        if (_lastPlayed.TryGetValue(key, out var last) && _clock - last < 0.035) return;
        _lastPlayed[key] = _clock;
        var fx = list[_rng.Next(list.Count)];
        float pitch = ((float)_rng.NextDouble() * 2f - 1f) * pitchJitter;
        try { fx.Play(Math.Clamp(volume * Volume, 0f, 1f), pitch, pan); }
        catch (Exception) { /* too many voices: skip this one */ }
    }
}
