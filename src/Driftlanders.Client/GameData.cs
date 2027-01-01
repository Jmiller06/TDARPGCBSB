using Driftlanders.Core.Canvas;
using System.Linq;
using System;
using Driftlanders.Core.Items;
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

    /// <summary>The starred items (0.5.2), kept as item numbers. Ones this version doesn't know are left out.</summary>
    public static HashSet<ItemId> Favorites
    {
        get => Settings.GetValueOrDefault("favorites", "").Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(x => byte.TryParse(x, out var id) ? (ItemId)id : ItemId.None).Where(ItemCatalog.Exists).ToHashSet();
        set { Settings["favorites"] = string.Join(',', value.Select(x => (int)x).Order()); SaveSettings(); }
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

    // ---------------------------------------------------------------- quests (0.5.2)

    /// <summary>
    /// Where a designer's quest files go to be tried out: each *.quest.json here is in the game beside the built-in
    /// ones, and takes the place of a built-in one with its id. (To build one in for everyone it goes in the source's
    /// Quests/Data folder.)
    /// </summary>
    public static string QuestsDir => Path.Combine(Dir, "quests");

    /// <summary>Reads the quests folder into the game. Returns what to tell whoever asked.</summary>
    public static string LoadQuests()
    {
        var found = new List<Driftlanders.Core.Quests.QuestDef>();
        var notes = new List<string>();
        try
        {
            Directory.CreateDirectory(QuestsDir);
            foreach (var file in Directory.GetFiles(QuestsDir, "*" + Driftlanders.Core.Quests.QuestDef.Extension).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
            {
                string name = Path.GetFileName(file);
                if (Driftlanders.Core.Quests.QuestDef.FromJson(File.ReadAllText(file)) is not { } q) { notes.Add($"{name} is not a quest file."); continue; }
                var wrong = q.Problems();
                if (wrong.Count > 0) notes.Add($"{name}: {wrong[0]}");
                else found.Add(q);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { notes.Add("The quests folder could not be read."); }
        Driftlanders.Core.Quests.QuestCatalog.SetExtra(found);
        foreach (var note in notes) Console.WriteLine($"[drift] quests: {note}");
        string said = found.Count == 0 ? "No quests in the quests folder." : $"{found.Count} quest{(found.Count == 1 ? "" : "s")} from the quests folder: {string.Join(", ", found.Select(q => q.Name))}.";
        return notes.Count == 0 ? said : said + " " + string.Join(" ", notes);
    }

    // ---------------------------------------------------------------- Creator Canvas (0.4.2)

    /// <summary>Where exported structures go, one file each: the folder to share them from, and to drop others' into.</summary>
    public static string StructuresDir => Path.Combine(Dir, "structures");
    /// <summary>The canvas as it was last saved, to carry on from.</summary>
    static string CanvasPath => Path.Combine(Dir, "canvas" + Blueprint.Extension);

    public static bool HasCanvas => File.Exists(CanvasPath);

    public static Blueprint? LoadCanvas() => ReadBlueprint(CanvasPath);

    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SaveCanvas(Blueprint bp) => Write(CanvasPath, System.Text.Encoding.UTF8.GetBytes(bp.ToJson()));

    /// <summary>Writes a structure into the structures folder under its name. Returns the file's path, or what went wrong.</summary>
    public static (string? Path, string? Error) ExportStructure(Blueprint bp)
    {
        string name = Blueprint.CleanName(bp.Name);
        if (name.Length == 0) return (null, "Give it a name first.");
        try { Directory.CreateDirectory(StructuresDir); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return (null, $"Could not save: {e.Message}"); }
        string path = Path.Combine(StructuresDir, name + Blueprint.Extension);
        return Write(path, System.Text.Encoding.UTF8.GetBytes(bp.ToJson())) is { } error ? (null, error) : (path, null);
    }

    /// <summary>The structures in the structures folder: name and path, newest first.</summary>
    public static List<(string Name, string Path)> ListStructures()
    {
        var list = new List<(string, string, DateTime)>();
        try
        {
            if (Directory.Exists(StructuresDir))
                foreach (var f in Directory.GetFiles(StructuresDir, "*" + Blueprint.Extension))
                    list.Add((Path.GetFileName(f)[..^Blueprint.Extension.Length], f, File.GetLastWriteTime(f)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(x => x.Item3).Select(x => (x.Item1, x.Item2)).ToList();
    }

    /// <summary>A structure from the structures folder by name (any case), or null.</summary>
    public static Blueprint? LoadStructure(string name)
    {
        foreach (var (n, path) in ListStructures())
            if (string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) return ReadBlueprint(path);
        return null;
    }

    public static Blueprint? ReadBlueprint(string path)
    {
        try { return File.Exists(path) ? Blueprint.FromJson(File.ReadAllText(path)) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---------------------------------------------------------------- dungeons (0.5.1)

    /// <summary>Where dungeon projects are kept, a folder each: the dungeon file and one file per area.</summary>
    public static string DungeonsDir => Path.Combine(Dir, "dungeons");

    static string DungeonDir(string name) => Path.Combine(DungeonsDir, Blueprint.CleanName(name));

    /// <summary>The dungeon projects in the dungeons folder, by name, the one worked on last first.</summary>
    public static List<string> ListDungeons()
    {
        var list = new List<(string Name, DateTime At)>();
        try
        {
            if (Directory.Exists(DungeonsDir))
                foreach (var d in Directory.GetDirectories(DungeonsDir))
                {
                    string file = Path.Combine(d, Driftlanders.Core.Dungeons.DungeonDef.FileName);
                    if (File.Exists(file)) list.Add((Path.GetFileName(d), Directory.GetFiles(d).Max(File.GetLastWriteTime)));
                }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(x => x.At).Select(x => x.Name).ToList();
    }

    /// <summary>A dungeon from the dungeons folder by name (any case), with all its areas, or null.</summary>
    public static Driftlanders.Core.Dungeons.DungeonDef? LoadDungeon(string name)
    {
        name = Blueprint.CleanName(name);
        if (name.Length == 0) return null;
        try
        {
            string? dir = Directory.Exists(DungeonsDir)
                ? Directory.GetDirectories(DungeonsDir).FirstOrDefault(d => string.Equals(Path.GetFileName(d), name, StringComparison.OrdinalIgnoreCase)) : null;
            if (dir == null) return null;
            string file = Path.Combine(dir, Driftlanders.Core.Dungeons.DungeonDef.FileName);
            if (!File.Exists(file)) return null;
            return Driftlanders.Core.Dungeons.DungeonDef.FromJson(File.ReadAllText(file), area =>
            {
                string path = Path.Combine(dir, Blueprint.CleanName(area) + Driftlanders.Core.Dungeons.AreaDef.Extension);
                return File.Exists(path) ? File.ReadAllText(path) : null;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Writes a dungeon project: its file and every area's, and takes away the files of areas it no longer has.</summary>
    /// <returns>Null when saved, or what went wrong.</returns>
    public static string? SaveDungeon(Driftlanders.Core.Dungeons.DungeonDef dungeon)
    {
        string name = Blueprint.CleanName(dungeon.Name);
        if (name.Length == 0) return "Give the dungeon a name first.";
        string dir = DungeonDir(name);
        try
        {
            Directory.CreateDirectory(dir);
            var keep = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var area in dungeon.Areas)
            {
                string path = Path.Combine(dir, Blueprint.CleanName(area.Name) + Driftlanders.Core.Dungeons.AreaDef.Extension);
                keep.Add(Path.GetFileName(path));
                if (Write(path, System.Text.Encoding.UTF8.GetBytes(area.ToJson())) is { } error) return error;
            }
            foreach (var old in Directory.GetFiles(dir, "*" + Driftlanders.Core.Dungeons.AreaDef.Extension))
                if (!keep.Contains(Path.GetFileName(old))) File.Delete(old);
            return Write(Path.Combine(dir, Driftlanders.Core.Dungeons.DungeonDef.FileName), System.Text.Encoding.UTF8.GetBytes(dungeon.ToJson()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return $"Could not save: {e.Message}"; }
    }
}
