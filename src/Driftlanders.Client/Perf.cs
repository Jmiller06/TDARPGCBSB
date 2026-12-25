using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Driftlanders.Client;

/// <summary>
/// Frame timing for <c>--perf</c> (0.5): how long Update and Draw take on the processor, how much memory a frame
/// asks for, and how many pictures and batches go to the graphics card. Printed once when the run ends.
/// Named parts of a frame can be timed with <see cref="Begin"/> and <see cref="End"/> (one at a time, or the
/// memory count of the outer one is lost).
/// </summary>
public static class Perf
{
    public static bool On;
    static readonly List<float> _update = new(), _draw = new(), _alloc = new();
    static readonly Dictionary<string, (double Ms, long Calls, long Bytes)> _parts = new();
    [ThreadStatic] static long _partBytes;
    static long _t0, _a0, _draws, _sprites, _textures, _targets;
    static int _gen0, _gen1, _gen2, _frames;
    static bool _warm;
    static readonly Dictionary<string, double> _thisFrame = new();
    static readonly List<(double Ms, string What)> _slow = new();
    static double _updateMs;

    static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static void StartUpdate() { if (On) { _t0 = Stopwatch.GetTimestamp(); _a0 = GC.GetAllocatedBytesForCurrentThread(); } }
    public static void EndUpdate() { if (On && _warm) { _updateMs = Ms(Stopwatch.GetTimestamp() - _t0); _update.Add((float)_updateMs); _alloc.Add(GC.GetAllocatedBytesForCurrentThread() - _a0); } }
    public static void StartDraw() { if (On) { _t0 = Stopwatch.GetTimestamp(); _a0 = GC.GetAllocatedBytesForCurrentThread(); } }

    public static void EndDraw(Microsoft.Xna.Framework.Graphics.GraphicsMetrics m)
    {
        if (!On) return;
        _frames++;
        // The first frames build caches and compile code: they are left out.
        if (!_warm) { if (_frames >= 30) { _warm = true; _gen0 = GC.CollectionCount(0); _gen1 = GC.CollectionCount(1); _gen2 = GC.CollectionCount(2); _parts.Clear(); } return; }
        double drawMs = Ms(Stopwatch.GetTimestamp() - _t0);
        _draw.Add((float)drawMs);
        // The slowest frames, with what took the time in them: hitches hide in the averages.
        if (_slow.Count < 6 || drawMs + _updateMs > _slow[^1].Ms)
        {
            var what = new List<KeyValuePair<string, double>>(_thisFrame);
            what.Sort((a, b) => b.Value.CompareTo(a.Value));
            var text = new System.Text.StringBuilder($"update {_updateMs:0.0}");
            for (int i = 0; i < what.Count && i < 3; i++) text.Append($", {what[i].Key} {what[i].Value:0.0}");
            _slow.Add((drawMs + _updateMs, $"frame {_frames}: {text}"));
            _slow.Sort((a, b) => b.Ms.CompareTo(a.Ms));
            if (_slow.Count > 6) _slow.RemoveAt(6);
        }
        _thisFrame.Clear();
        if (_alloc.Count > 0) _alloc[^1] += GC.GetAllocatedBytesForCurrentThread() - _a0;
        _draws += m.DrawCount; _sprites += m.SpriteCount; _textures += m.TextureCount; _targets += m.TargetCount;
    }

    public static long Begin()
    {
        if (!On) return 0;
        _partBytes = GC.GetAllocatedBytesForCurrentThread();
        return Stopwatch.GetTimestamp();
    }

    public static void End(string part, long began)
    {
        if (!On) return;
        _parts.TryGetValue(part, out var p);
        _thisFrame.TryGetValue(part, out double sofar);
        _thisFrame[part] = sofar + Ms(Stopwatch.GetTimestamp() - began);
        _parts[part] = (p.Ms + Ms(Stopwatch.GetTimestamp() - began), p.Calls + 1, p.Bytes + GC.GetAllocatedBytesForCurrentThread() - _partBytes);
    }

    static string Line(string name, List<float> v, string unit, double scale = 1)
    {
        if (v.Count == 0) return $"{name}: none";
        var s = new List<float>(v); s.Sort();
        double sum = 0; foreach (float x in s) sum += x;
        float At(double q) => s[Math.Min(s.Count - 1, (int)(q * s.Count))];
        return $"{name}: mean {sum / s.Count * scale:0.00} {unit}, median {At(0.5) * scale:0.00}, 95% {At(0.95) * scale:0.00}, 99% {At(0.99) * scale:0.00}, worst {s[^1] * scale:0.00}";
    }

    public static void Report()
    {
        if (!On || _draw.Count == 0) return;
        int n = _draw.Count;
        Console.WriteLine($"[perf] frames {n}");
        Console.WriteLine("[perf] " + Line("update", _update, "ms"));
        Console.WriteLine("[perf] " + Line("draw", _draw, "ms"));
        Console.WriteLine("[perf] " + Line("memory asked for a frame", _alloc, "KB", 1 / 1024.0));
        Console.WriteLine($"[perf] a frame: {_draws / (double)n:0} batches, {_sprites / (double)n:0} pictures, {_textures / (double)n:0} texture changes, {_targets / (double)n:0} target changes");
        Console.WriteLine($"[perf] garbage collections: gen0 {GC.CollectionCount(0) - _gen0}, gen1 {GC.CollectionCount(1) - _gen1}, gen2 {GC.CollectionCount(2) - _gen2}");
        foreach (var slow in _slow) Console.WriteLine($"[perf] slow, {slow.Ms:0.0} ms: {slow.What}");
        var parts = new List<KeyValuePair<string, (double Ms, long Calls, long Bytes)>>(_parts);
        parts.Sort((a, b) => b.Value.Ms.CompareTo(a.Value.Ms));
        foreach (var p in parts)
            Console.WriteLine($"[perf]   {p.Key}: {p.Value.Ms / n:0.000} ms a frame, {p.Value.Calls / (double)n:0.0} calls a frame, {p.Value.Bytes / 1024.0 / n:0.0} KB a frame");
    }
}
