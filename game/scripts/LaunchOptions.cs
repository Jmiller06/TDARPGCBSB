using System;
using Godot;

namespace Drift.Game;

/// <summary>
/// Command-line options, passed after "--" (for example: godot -- --host).
/// In the editor, set them under Debug > Customize Run Instances.
///   --host                 start hosting right away
///   --join=127.0.0.1       join a host right away
///   --port=7777            port to host on or join
///   --seed=1234            world seed when hosting (random if left out)
///   --bot / --bot=edge     move automatically (circle, or walk off the edge)
///   --time=0.5             starting time of day when hosting (0 midnight, 0.5 noon)
///   --zoom=0.5             start zoomed out
///   --log                  print player positions once a second
///   --quit-after=10        quit after this many seconds
///   --screenshot=path.png  save a screenshot just before quitting
/// </summary>
public sealed class LaunchOptions
{
    public const int DefaultPort = 7777;

    public bool Host;
    public string? JoinAddress;
    public int Port = DefaultPort;
    public int? Seed;
    public string? Bot;
    public float? StartTime;
    public float Zoom = 1f;
    public bool Log;
    public float QuitAfter;
    public string? Screenshot;

    public bool AutoStart => Host || JoinAddress != null;

    public static LaunchOptions FromCommandLine()
    {
        var o = new LaunchOptions();
        foreach (var raw in OS.GetCmdlineUserArgs())
        {
            var parts = raw.TrimStart('-').Split('=', 2);
            string key = parts[0].ToLowerInvariant();
            string? val = parts.Length > 1 ? parts[1] : null;
            switch (key)
            {
                case "host": o.Host = true; break;
                case "join": o.JoinAddress = string.IsNullOrWhiteSpace(val) ? "127.0.0.1" : val; break;
                case "port": if (int.TryParse(val, out var p)) o.Port = p; break;
                case "seed": if (int.TryParse(val, out var s)) o.Seed = s; break;
                case "bot": o.Bot = val ?? "circle"; break;
                case "time": if (float.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out var tod)) o.StartTime = tod; break;
                case "zoom": if (float.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out var z)) o.Zoom = z; break;
                case "log": o.Log = true; break;
                case "quit-after": if (float.TryParse(val, System.Globalization.CultureInfo.InvariantCulture, out var q)) o.QuitAfter = q; break;
                case "screenshot": o.Screenshot = val; break;
                default: GD.PushWarning($"Unknown option: {raw}"); break;
            }
        }
        return o;
    }
}
