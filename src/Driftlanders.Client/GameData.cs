using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Save;

namespace Driftlanders.Client;

/// <summary>
/// What the game keeps on disk between runs: the options (display name) and
/// the one saved world. It lives in the user's app data folder, outside the
/// install folder, so updates never touch it.
/// </summary>
public static class GameData
{
    public const int MaxNameLength = Driftlanders.Core.Sim.PlayerNames.MaxLength;

    /// <summary>Folder for saves and options. Set DRIFT_DATA_DIR (or --data-dir) to move it, e.g. for tests.</summary>
    public static string Dir { get; set; } =
        Environment.GetEnvironmentVariable("DRIFT_DATA_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Driftlanders");

    static string OptionsPath => Path.Combine(Dir, "options.txt");
    static string WorldPath => Path.Combine(Dir, "world.sav");

    static Dictionary<string, string>? _settings;

    /// <summary>Everything in options.txt, one key=value a line.</summary>
    static Dictionary<string, string> Settings
    {
        get
        {
            if (_settings != null) return _settings;
            _settings = new();
            try
            {
                if (File.Exists(OptionsPath))
                    foreach (var line in File.ReadAllLines(OptionsPath))
                        if (line.IndexOf('=') is var eq and > 0) _settings[line[..eq]] = line[(eq + 1)..];
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return _settings;
        }
    }

    static string? SaveSettings()
    {
        var sb = new System.Text.StringBuilder();
        foreach (var (k, v) in Settings) sb.Append(k).Append('=').Append(v).Append('\n');
        return Write(OptionsPath, System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
    }

    /// <summary>The name other players see. Empty until one is set in Options.</summary>
    public static string DisplayName => CleanName(Settings.GetValueOrDefault("name", ""));

    /// <summary>A volume from Options, 0 to 1 in steps of a tenth.</summary>
    public static float GetVolume(string key, float fallback) =>
        float.TryParse(Settings.GetValueOrDefault(key, ""), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, 0f, 1f) : Math.Clamp(fallback, 0f, 1f);

    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SetVolume(string key, float value)
    {
        Settings[key] = Math.Clamp(value, 0f, 1f).ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture);
        return SaveSettings();
    }

    /// <summary>Letters, digits, spaces and a few marks, at most MaxNameLength long.</summary>
    public static string CleanName(string raw) => Driftlanders.Core.Sim.PlayerNames.Clean(raw);

    public static bool IsNameChar(char c) => Driftlanders.Core.Sim.PlayerNames.IsNameChar(c);

    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SaveDisplayName(string name)
    {
        Settings["name"] = CleanName(name);
        return SaveSettings();
    }

    public static bool HasWorld => File.Exists(WorldPath);

    /// <summary>When the saved world was last written, for the menu.</summary>
    public static DateTime? WorldSavedAt => HasWorld ? File.GetLastWriteTime(WorldPath) : null;

    public static WorldSave? LoadWorld()
    {
        try { return HasWorld ? WorldSave.Decode(File.ReadAllBytes(WorldPath)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SaveWorld(WorldSave save) => Write(WorldPath, save.Encode());

    /// <summary>Writes beside the file, then swaps it in, so a crash mid-write can't ruin the old one.</summary>
    static string? Write(string path, byte[] data)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            File.Move(tmp, path, overwrite: true);
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"Could not save: {e.Message}";
        }
    }
}
