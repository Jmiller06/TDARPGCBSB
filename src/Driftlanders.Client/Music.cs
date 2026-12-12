using System;
using System.IO;
using Microsoft.Xna.Framework.Media;

namespace Driftlanders.Client;

/// <summary>
/// Music: OGG files in music/, streamed by MonoGame's MediaPlayer. "Adrift" plays at
/// noon every game day. Silent if there is no audio device or the file is missing.
/// </summary>
public static class Music
{
    /// <summary>Master volume times music volume, set from Options.</summary>
    public static float Volume
    {
        get => _volume;
        set { _volume = Math.Clamp(value, 0f, 1f); try { MediaPlayer.Volume = _volume; } catch (Exception) { } }
    }
    static float _volume = 0.6f;
    static string _dir = "";
    static Song? _playing;
    /// <summary>Test aid (--sound-log): print each song as it starts.</summary>
    public static bool Log;
    public static bool Enabled = true;

    public static void Init(string dir) => _dir = dir;

    public static bool IsPlaying
    {
        get { try { return MediaPlayer.State == MediaState.Playing; } catch (Exception) { return false; } }
    }

    public static void Play(string name)
    {
        if (Log) Console.WriteLine($"[sound] music {name}");
        if (!Enabled) return;
        string path = Path.Combine(_dir, name + ".ogg");
        if (!File.Exists(path)) return;
        try
        {
            Stop();
            // MonoGame opens the song by the path in the Uri; keep it relative to where we run from when we can.
            string rel = Path.GetRelativePath(Environment.CurrentDirectory, path);
            var uri = Path.IsPathRooted(rel) ? new Uri(path) : new Uri(rel, UriKind.Relative);
            _playing = Song.FromUri(name, uri);
            MediaPlayer.IsRepeating = false;
            MediaPlayer.Volume = _volume;
            MediaPlayer.Play(_playing);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[drift] music off: {e.GetType().Name}: {e.Message}");
            Enabled = false;
        }
    }

    public static void Stop()
    {
        try { if (_playing != null) MediaPlayer.Stop(); } catch (Exception) { }
        _playing?.Dispose();
        _playing = null;
    }
}
