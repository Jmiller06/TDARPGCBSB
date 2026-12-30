using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Driftlanders.Core.Canvas;

namespace Driftlanders.Core.Dungeons;

/// <summary>
/// A dungeon (0.5.1): a hand-built, instanced place apart from the sandbox world, made of areas joined by exits.
/// On disk it is a folder: one dungeon file (<see cref="FileName"/>: its name, tier, theme, the area a run starts in
/// and the order of its areas) and one <see cref="AreaDef"/> file for each area.
/// </summary>
public sealed class DungeonDef
{
    public const string FileName = "dungeon.json";
    public const string Format = "Driftlanders dungeon";
    public const int FormatVersion = 1;

    public string Name { get; set; } = "";
    /// <summary>The tier of progression it is balanced for (1 is everything in the game as of 0.5).</summary>
    public int Tier { get; set; } = 1;
    public string Theme { get; set; } = "";
    /// <summary>The area a run starts in. Empty: the first one.</summary>
    public string StartArea { get; set; } = "";

    /// <summary>Its areas, in the order the builder lists them.</summary>
    public List<AreaDef> Areas { get; } = new();

    public AreaDef? Area(string name) => Areas.FirstOrDefault(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>The area a run starts in, or null for a dungeon with no areas yet.</summary>
    public AreaDef? Start => Area(StartArea) ?? Areas.FirstOrDefault();

    /// <summary>A name for a new area that no other area has: "Area 1", "Area 2", or "NAME copy" and so on for a copy.</summary>
    public string FreeAreaName(string like = "")
    {
        if (like.Length > 0)
        {
            string copy = Blueprint.CleanName(like + " copy");
            if (copy.Length > 0 && Area(copy) == null) return copy;
            like = like.Length > 30 ? like[..30] : like;
        }
        for (int n = like.Length > 0 ? 2 : 1; ; n++)
        {
            string name = like.Length > 0 ? $"{like} {n}" : $"Area {n}";
            if (Area(name) == null) return name;
        }
    }

    /// <summary>Gives an area a new name, and points every exit (and the start) that named it at the new name. False if the name is taken or empty.</summary>
    public bool RenameArea(AreaDef area, string to)
    {
        to = Blueprint.CleanName(to);
        if (to.Length == 0 || (Area(to) is { } other && other != area)) return false;
        string from = area.Name;
        area.Name = to;
        foreach (var a in Areas)
            for (int i = 0; i < a.Markers.Count; i++)
                if (string.Equals(a.Markers[i].TargetArea, from, StringComparison.OrdinalIgnoreCase)) a.Markers[i] = a.Markers[i] with { TargetArea = to };
        if (string.Equals(StartArea, from, StringComparison.OrdinalIgnoreCase)) StartArea = to;
        return true;
    }

    /// <summary>
    /// What a designer should look at before playing (the plan's "Checks", first cut): no areas, an area with no arrival
    /// point, exits that lead to an area or arrival point that isn't there, and no way out.
    /// </summary>
    public List<string> Problems()
    {
        var list = new List<string>();
        if (Areas.Count == 0) { list.Add("The dungeon has no areas yet."); return list; }
        bool wayOut = false;
        foreach (var a in Areas)
        {
            if (!a.Arrivals.Any()) list.Add($"{a.Name} has no arrival point: players arrive in its middle.");
            foreach (var m in a.Markers.Where(m => m.Kind == MarkerKind.Exit))
            {
                if (m.TargetArea.Length == 0) { wayOut = true; continue; }
                if (Area(m.TargetArea) is not { } to) list.Add($"{a.Name}: exit {m.Name} leads to {m.TargetArea}, which is not an area.");
                else if (m.TargetArrival.Length > 0 && !to.Arrivals.Any(x => string.Equals(x.Name, m.TargetArrival, StringComparison.OrdinalIgnoreCase)))
                    list.Add($"{a.Name}: exit {m.Name} leads to {m.TargetArrival} in {to.Name}, which is not an arrival point there.");
            }
        }
        if (!wayOut) list.Add("No exit leads out of the dungeon: players leave with /leave.");
        return list;
    }

    // ---------------------------------------------------------------- file

    sealed class FileModel
    {
        [JsonPropertyName("format")] public string Format { get; set; } = DungeonDef.Format;
        [JsonPropertyName("version")] public int Version { get; set; } = FormatVersion;
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("tier")] public int Tier { get; set; } = 1;
        [JsonPropertyName("theme")] public string Theme { get; set; } = "";
        [JsonPropertyName("startArea")] public string StartArea { get; set; } = "";
        [JsonPropertyName("areas")] public List<string> Areas { get; set; } = new();
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    /// <summary>The dungeon file's text. The areas are written apart, one file each.</summary>
    public string ToJson() => JsonSerializer.Serialize(new FileModel
    {
        Name = Name, Tier = Tier, Theme = Theme, StartArea = StartArea, Areas = Areas.Select(a => a.Name).ToList(),
    }, Json);

    /// <summary>
    /// Reads a dungeon file; <paramref name="readArea"/> is asked for each area's file text by the area's name (null
    /// for one that is missing, which is then left out). Null for anything that is not a dungeon file.
    /// </summary>
    public static DungeonDef? FromJson(string text, Func<string, string?> readArea)
    {
        try
        {
            var model = JsonSerializer.Deserialize<FileModel>(text);
            if (model == null || model.Format != Format || model.Version > FormatVersion) return null;
            var d = new DungeonDef { Name = model.Name ?? "", Tier = Math.Max(1, model.Tier), Theme = model.Theme ?? "", StartArea = model.StartArea ?? "" };
            foreach (string name in model.Areas)
            {
                if (d.Area(name) != null || readArea(name) is not { } areaText || AreaDef.FromJson(areaText) is not { } area) continue;
                area.Name = name;
                d.Areas.Add(area);
            }
            return d;
        }
        catch (JsonException) { return null; }
    }
}
