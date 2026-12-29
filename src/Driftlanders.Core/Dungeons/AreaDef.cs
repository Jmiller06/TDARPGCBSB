using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Net;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Dungeons;

/// <summary>What lies round an area's floor (Miller's plan, 0.5.1).</summary>
public enum Surroundings : byte
{
    /// <summary>The floor floats in the open sky of the Drift, as the Creator Canvas does.</summary>
    Sky = 0,
    /// <summary>Solid rock on every side, standing higher than the floor: a room in the ground.</summary>
    Rock = 1,
    /// <summary>Nothing at all, and the sky is black.</summary>
    Void = 2,
}

/// <summary>The kinds of marker an area holds: things that are not blocks. More come with later steps (chests, switches, spawns).</summary>
public enum MarkerKind : byte
{
    /// <summary>A named spot players arrive at.</summary>
    Arrival = 0,
    /// <summary>A tile that takes whoever steps on it to an arrival point of another area, or out of the dungeon.</summary>
    Exit = 1,
}

/// <summary>
/// One marker of an area: where it is (hex relative to the area's middle, and the level its feet stand at), its name,
/// and, for an exit, where it leads. An exit with no target area leads out of the dungeon.
/// </summary>
public sealed record Marker(MarkerKind Kind, string Name, int Q, int R, int Level, string TargetArea = "", string TargetArrival = "");

/// <summary>
/// One area of a dungeon (0.5.1): a room or cluster of rooms built on a canvas of its own size. It holds what a
/// structure holds (the edits, measured from the area's middle hex and its floor) and, beside them, the markers.
///
/// On disk it is a JSON file (<see cref="Extension"/>); to joining players it travels as bytes (<see cref="Encode"/>).
/// </summary>
public sealed class AreaDef
{
    public const string Extension = ".darea.json";
    public const string Format = "Driftlanders dungeon area";
    public const int FormatVersion = 1;

    /// <summary>The size of the Creator Canvas, in hex columns and rows: about one screen.</summary>
    public const int DefaultCols = 23, DefaultRows = 15;
    public const int MinCols = 5, MaxCols = 120, MinRows = 5, MaxRows = 90;

    public string Name { get; set; } = "";
    /// <summary>Which floor of the dungeon it is on (for the map, later).</summary>
    public int Floor { get; set; }
    /// <summary>How big its floor is, in hex columns (east to west) and rows (north to south).</summary>
    public int Cols { get; set; } = DefaultCols;
    public int Rows { get; set; } = DefaultRows;
    public Surroundings Surroundings { get; set; }
    /// <summary>Lit as at midnight (only what the designer placed gives light) instead of as at noon.</summary>
    public bool Dark { get; set; }

    /// <summary>
    /// No floor is made for it: everything in it is built (Miller, 0.5.1: "a new area to not have a ground, just a single
    /// starter block ... unless it is a stone surroundings"). An area in rock has its stone floor all the same. Areas made
    /// before this have their floor still.
    /// </summary>
    public bool Bare { get; set; }

    /// <summary>Does a floor come with the area, under what is built?</summary>
    public bool HasFloor => !Bare || Surroundings == Surroundings.Rock;

    /// <summary>The block a new area without a floor starts with: stone in the middle, its top at the floor's level.</summary>
    public static readonly EditOp StarterBlock = new(EditKind.FillGround, 0, 0, Data: (byte)TileKind.Stone, Level: -1);

    /// <summary>
    /// A new area as the builder makes one: an arrival point in its middle and, in the sky or the void, nothing under it
    /// but one starter block to build out from. In rock it has its stone floor.
    /// </summary>
    public static AreaDef New(string name, int cols, int rows, Surroundings around)
    {
        var area = new AreaDef { Name = name, Cols = cols, Rows = rows, Surroundings = around, Dark = around != Surroundings.Sky, Bare = true };
        area.Markers.Add(new Marker(MarkerKind.Arrival, "Arrival 1", 0, 0, 0));
        if (!area.HasFloor) area.Edits.Add(StarterBlock);
        return area;
    }

    /// <summary>The edits, relative to the middle hex and the floor, as in a structure.</summary>
    public List<EditOp> Edits { get; } = new();
    public List<Marker> Markers { get; } = new();

    /// <summary>The area's shape with the limits applied.</summary>
    public (int Cols, int Rows) Size => (Math.Clamp(Cols, MinCols, MaxCols), Math.Clamp(Rows, MinRows, MaxRows));

    public IEnumerable<Marker> Arrivals => Markers.Where(m => m.Kind == MarkerKind.Arrival);

    /// <summary>The arrival point of this name, else the first one, else null (players then arrive in the middle).</summary>
    public Marker? ArrivalNamed(string name) =>
        Arrivals.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase)) ?? Arrivals.FirstOrDefault();

    /// <summary>A name for a new marker of a kind that no other marker of the area has: "Arrival 1", "Exit 2".</summary>
    public string FreeMarkerName(MarkerKind kind)
    {
        for (int n = 1; ; n++)
        {
            string name = $"{kind} {n}";
            if (!Markers.Any(m => string.Equals(m.Name, name, StringComparison.OrdinalIgnoreCase))) return name;
        }
    }

    /// <summary>Is a hex, measured from the area's middle, on a floor of this many columns and rows? (As <see cref="IslandWorld.OnCanvas"/> has it.)</summary>
    public static bool OnFloor(int q, int r, int cols, int rows)
    {
        var (x, y) = Hex.Center(q, r);
        return MathF.Abs(x) <= cols * Hex.ColStep / 2f && MathF.Abs(y) <= rows * Hex.Width / 2f;
    }

    /// <summary>How many edits and markers lie off a floor of this size: what <see cref="Reshape"/> to it would drop.</summary>
    public (int Edits, int Markers) OffFloor(int cols, int rows) =>
        (Edits.Count(op => !OnFloor(op.Q, op.R, cols, rows)), Markers.Count(m => !OnFloor(m.Q, m.R, cols, rows)));

    /// <summary>
    /// Changes the area's size and what lies round it after it was made (Miller, 0.5.1). Everything is measured from
    /// the middle, so the floor grows or shrinks evenly on every side and what is built stays where it is. What a
    /// smaller floor leaves hanging off its edge is dropped, markers too; returns how many of each.
    /// </summary>
    public (int Edits, int Markers) Reshape(int cols, int rows, Surroundings around)
    {
        cols = Math.Clamp(cols, MinCols, MaxCols); rows = Math.Clamp(rows, MinRows, MaxRows);
        var lost = OffFloor(cols, rows);
        Edits.RemoveAll(op => !OnFloor(op.Q, op.R, cols, rows));
        Markers.RemoveAll(m => !OnFloor(m.Q, m.R, cols, rows));
        Cols = cols; Rows = rows; Surroundings = around;
        return lost;
    }

    /// <summary>A copy that shares nothing with this one.</summary>
    public AreaDef Clone(string? name = null)
    {
        var copy = new AreaDef { Name = name ?? Name, Floor = Floor, Cols = Cols, Rows = Rows, Surroundings = Surroundings, Dark = Dark, Bare = Bare };
        copy.Edits.AddRange(Edits);
        copy.Markers.AddRange(Markers);
        return copy;
    }

    /// <summary>What is built on a canvas of this area now, put in place of the edits it held.</summary>
    public void CaptureEdits(IslandWorld canvas)
    {
        Edits.Clear();
        Edits.AddRange(Blueprint.Capture(canvas).Edits);
    }

    /// <summary>The world of this area: to build in (<paramref name="edit"/>, a canvas) or to play in (a dungeon world).</summary>
    public IslandWorld CreateWorld(bool edit)
    {
        var world = IslandWorld.CreateArea(this, edit);
        var (oq, or) = world.CanvasOrigin;
        foreach (var op in Edits) world.Edits.Apply(op with { Q = op.Q + oq, R = op.R + or });
        if (ArrivalNamed("") is { } first) world.ArrivalTile = (oq + first.Q, or + first.R);
        return world;
    }

    // ---------------------------------------------------------------- file

    sealed class FileModel
    {
        [JsonPropertyName("format")] public string Format { get; set; } = AreaDef.Format;
        [JsonPropertyName("version")] public int Version { get; set; } = FormatVersion;
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("floor")] public int Floor { get; set; }
        [JsonPropertyName("cols")] public int Cols { get; set; } = DefaultCols;
        [JsonPropertyName("rows")] public int Rows { get; set; } = DefaultRows;
        [JsonPropertyName("surroundings")] public string Surroundings { get; set; } = "Sky";
        [JsonPropertyName("dark")] public bool Dark { get; set; }
        [JsonPropertyName("bare")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public bool Bare { get; set; }
        [JsonPropertyName("markers")] public List<MarkerModel> Markers { get; set; } = new();
        /// <summary>The blocks, in the structure file's own layout, so the two stay one format.</summary>
        [JsonPropertyName("structure")] public JsonElement Structure { get; set; }
    }

    sealed class MarkerModel
    {
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("q")] public int Q { get; set; }
        [JsonPropertyName("r")] public int R { get; set; }
        [JsonPropertyName("level")] public int Level { get; set; }
        [JsonPropertyName("targetArea")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? TargetArea { get; set; }
        [JsonPropertyName("targetArrival")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public string? TargetArrival { get; set; }
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson()
    {
        var bp = new Blueprint { Name = Name };
        bp.Edits.AddRange(Edits);
        var model = new FileModel
        {
            Name = Name, Floor = Floor, Cols = Cols, Rows = Rows, Surroundings = Surroundings.ToString(), Dark = Dark, Bare = Bare,
            Structure = JsonDocument.Parse(bp.ToJson()).RootElement.Clone(),
        };
        foreach (var m in Markers)
            model.Markers.Add(new MarkerModel
            {
                Kind = m.Kind.ToString(), Name = m.Name, Q = m.Q, R = m.R, Level = m.Level,
                TargetArea = m.TargetArea.Length > 0 ? m.TargetArea : null, TargetArrival = m.TargetArrival.Length > 0 ? m.TargetArrival : null,
            });
        return JsonSerializer.Serialize(model, Json);
    }

    /// <summary>Null for anything that is not an area file this version can read.</summary>
    public static AreaDef? FromJson(string text)
    {
        try
        {
            var model = JsonSerializer.Deserialize<FileModel>(text);
            if (model == null || model.Format != Format || model.Version > FormatVersion) return null;
            var area = new AreaDef
            {
                Name = model.Name ?? "", Floor = model.Floor, Cols = model.Cols, Rows = model.Rows, Dark = model.Dark, Bare = model.Bare,
                Surroundings = Enum.TryParse<Surroundings>(model.Surroundings, true, out var around) ? around : Surroundings.Sky,
            };
            if (model.Structure.ValueKind == JsonValueKind.Object && Blueprint.FromJson(model.Structure.GetRawText()) is { } bp) area.Edits.AddRange(bp.Edits);
            foreach (var m in model.Markers)
                if (Enum.TryParse<MarkerKind>(m.Kind, true, out var kind))
                    area.Markers.Add(new Marker(kind, m.Name ?? "", m.Q, m.R, m.Level, m.TargetArea ?? "", m.TargetArrival ?? ""));
            return area;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return null; }
    }

    // ---------------------------------------------------------------- wire

    /// <summary>The area as bytes, for the host to send to a player who walks into it.</summary>
    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((byte)FormatVersion);
        Wire.WriteString(w, Name);
        w.Write((short)Floor);
        w.Write((short)Cols); w.Write((short)Rows);
        w.Write((byte)Surroundings);
        w.Write(Dark);
        var edits = EditOp.EncodeList(Edits);
        w.Write(edits.Length); w.Write(edits);
        w.Write((ushort)Markers.Count);
        foreach (var m in Markers)
        {
            w.Write((byte)m.Kind);
            Wire.WriteString(w, m.Name);
            w.Write(m.Q); w.Write(m.R); w.Write((short)m.Level);
            Wire.WriteString(w, m.TargetArea);
            Wire.WriteString(w, m.TargetArrival);
        }
        w.Write(Bare);
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Null for bytes that are cut short or from another version.</summary>
    public static AreaDef? Decode(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data, false));
            if (r.ReadByte() != FormatVersion) return null;
            var area = new AreaDef { Name = Wire.ReadString(r, 80), Floor = r.ReadInt16(), Cols = r.ReadInt16(), Rows = r.ReadInt16() };
            byte around = r.ReadByte();
            area.Surroundings = around <= (byte)Surroundings.Void ? (Surroundings)around : Surroundings.Sky;
            area.Dark = r.ReadBoolean();
            int n = r.ReadInt32();
            if (n < 0 || n > 32_000_000) return null;
            var bytes = r.ReadBytes(n);
            if (bytes.Length != n || EditOp.DecodeList(bytes) is not { } edits) return null;
            area.Edits.AddRange(edits);
            int markers = r.ReadUInt16();
            for (int i = 0; i < markers; i++)
            {
                byte kind = r.ReadByte();
                string name = Wire.ReadString(r, 80);
                int q = r.ReadInt32(), rr = r.ReadInt32(), level = r.ReadInt16();
                string toArea = Wire.ReadString(r, 80), toArrival = Wire.ReadString(r, 80);
                if (kind <= (byte)MarkerKind.Exit) area.Markers.Add(new Marker((MarkerKind)kind, name, q, rr, level, toArea, toArrival));
            }
            area.Bare = r.ReadBoolean();
            return area;
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ArgumentException) { return null; }
    }
}
