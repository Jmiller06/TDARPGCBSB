using System;
using System.IO;
using Drift.Core.Save;

namespace Drift.Iso;

/// <summary>
/// What the game keeps on disk between runs: the options (display name) and
/// the one saved world. It lives in the user's app data folder, outside the
/// install folder, so updates never touch it.
/// </summary>
public static class GameData
{
    public const int MaxNameLength = 16;

    /// <summary>Folder for saves and options. Set DRIFT_DATA_DIR (or --data-dir) to move it, e.g. for tests.</summary>
    public static string Dir { get; set; } =
        Environment.GetEnvironmentVariable("DRIFT_DATA_DIR") is { Length: > 0 } d ? d
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Driftlanders");

    static string OptionsPath => Path.Combine(Dir, "options.txt");
    static string WorldPath => Path.Combine(Dir, "world.sav");

    static string? _name;

    /// <summary>The name other players see. Empty until one is set in Options.</summary>
    public static string DisplayName
    {
        get
        {
            if (_name != null) return _name;
            _name = "";
            try
            {
                if (File.Exists(OptionsPath))
                    foreach (var line in File.ReadAllLines(OptionsPath))
                        if (line.StartsWith("name=")) _name = CleanName(line[5..]);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            return _name;
        }
    }

    /// <summary>Letters, digits, spaces and a few marks, at most MaxNameLength long.</summary>
    public static string CleanName(string raw)
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in raw)
            if (IsNameChar(c) && sb.Length < MaxNameLength) sb.Append(c);
        return sb.ToString().Trim();
    }

    public static bool IsNameChar(char c) => c < 128 && (char.IsLetterOrDigit(c) || c is ' ' or '-' or '_' or '.' or '\'' or '!');

    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SaveDisplayName(string name)
    {
        _name = CleanName(name);
        return Write(OptionsPath, System.Text.Encoding.UTF8.GetBytes($"name={_name}\n"));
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
