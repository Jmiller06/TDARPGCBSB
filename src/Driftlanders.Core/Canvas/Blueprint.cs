using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Canvas;

/// <summary>
/// A pre-built structure (Miller, 0.4.2): everything built on a Creator Canvas, measured from the canvas's middle hex
/// and its ground (level 0 is where a block standing on the ground sits). The game can lay one into a world as it is
/// (<see cref="ApplyTo"/>, for structures the world grows) or read what it takes to build (<see cref="Materials"/>,
/// for a player rebuilding it with their own things).
///
/// On disk it is a small JSON file (<see cref="Extension"/>): a name, the materials, and the list of edits, each a
/// kind, a hex (q, r), a level and the kind's data byte, exactly as the world stores them.
/// </summary>
public sealed class Blueprint
{
    public const string Extension = ".dstruct.json";
    public const string Format = "Driftlanders structure";
    public const int FormatVersion = 1;

    public string Name { get; set; } = "";

    /// <summary>The edits, relative to hex (0, 0) and the canvas's ground.</summary>
    public List<EditOp> Edits { get; } = new();

    /// <summary>The kinds of edit a structure holds: what a builder puts in or takes out, nothing that grows or is only an effect.</summary>
    public static bool Keeps(EditKind kind) => kind is EditKind.DigGround or EditKind.FillGround or EditKind.PlaceBlock or EditKind.PlaceWall
        or EditKind.PlaceDoor or EditKind.SetDoor or EditKind.PlaceFloor or EditKind.PlaceWallStairs or EditKind.CropCount or EditKind.KilnFuel;

    public bool IsEmpty => Edits.Count == 0;

    /// <summary>Everything built on a canvas, as a structure.</summary>
    public static Blueprint Capture(IslandWorld canvas, string name = "")
    {
        var bp = new Blueprint { Name = name };
        var (oq, or) = canvas.CanvasOrigin;
        foreach (var op in canvas.Edits.ToOps())
            if (Keeps(op.Kind)) bp.Edits.Add(op with { Q = op.Q - oq, R = op.R - or, Day = 0 });
        return bp;
    }

    /// <summary>
    /// Lays the structure into a world with its hex (0, 0) on (<paramref name="q"/>, <paramref name="r"/>) and its ground
    /// level at <paramref name="level"/> (0 puts it on ground whose surface is at level 0, as on the canvas). What it puts
    /// in a cell replaces what was there. Returns the edits, to send to players.
    /// </summary>
    public List<EditOp> ApplyTo(IslandWorld world, int q, int r, int level = 0)
    {
        var moved = Placed(q, r, level);
        foreach (var op in moved) world.Edits.Apply(op);
        return moved;
    }

    /// <summary>The edits moved to stand on (<paramref name="q"/>, <paramref name="r"/>) at <paramref name="level"/>, not yet put in any world.</summary>
    public List<EditOp> Placed(int q, int r, int level = 0) => Edits.Select(op => op with { Q = op.Q + q, R = op.R + r, Level = op.Level + level }).ToList();

    /// <summary>How far its furthest hex is from (0, 0), in hexes.</summary>
    public int Radius => Edits.Count == 0 ? 0 : Edits.Max(op => Hex.Distance(0, 0, op.Q, op.R));

    /// <summary>What it takes to build: each item and how many, most first.</summary>
    public List<(ItemId Item, int Count)> Materials()
    {
        var need = new Dictionary<ItemId, int>();
        void Add(ItemId id, int n = 1) { if (id != ItemId.None && n > 0) need[id] = need.GetValueOrDefault(id) + n; }
        foreach (var op in Edits)
        {
            switch (op.Kind)
            {
                case EditKind.PlaceBlock: Add(ItemCatalog.ItemFor((BlockKind)op.Data)); break;
                case EditKind.FillGround: Add(ItemCatalog.ItemFor((TileKind)op.Data)); break;
                case EditKind.PlaceWall: Add(ItemUse.WallItem((WallKind)(op.Data >> 2))); break;
                case EditKind.PlaceDoor: Add(ItemUse.DoorItem((DoorKind)((op.Data >> 5) & 1))); break;
                case EditKind.PlaceWallStairs: Add(ItemId.OakWallStairs); break;
                case EditKind.PlaceFloor:
                    var floor = (op.Data & WorldEdits.StoneFloorBit) != 0 ? ItemId.StoneFloor : (op.Data & WorldEdits.MarbleFloorBit) != 0 ? ItemId.MarbleFloor : ItemId.OakFloor;
                    Add(floor, System.Numerics.BitOperations.PopCount((uint)(op.Data & WorldEdits.WholeFloor)));
                    break;
            }
        }
        return need.Select(kv => (kv.Key, kv.Value)).OrderByDescending(m => m.Value).ThenBy(m => m.Key).ToList();
    }

    /// <summary>The hexes it covers, relative to (0, 0): its footprint, for finding room for it in a world.</summary>
    public HashSet<(int Q, int R)> Footprint() => Edits.Select(op => (op.Q, op.R)).ToHashSet();

    /// <summary>The lowest and highest level anything of it is at, or (0, 0) when it is empty.</summary>
    public (int Lo, int Hi) Levels() => Edits.Count == 0 ? (0, 0) : (Edits.Min(op => op.Level), Edits.Max(op => op.Level));

    // ---------------------------------------------------------------- file

    sealed class FileModel
    {
        [JsonPropertyName("format")] public string Format { get; set; } = Blueprint.Format;
        [JsonPropertyName("version")] public int Version { get; set; } = FormatVersion;
        [JsonPropertyName("name")] public string Name { get; set; } = "";
        [JsonPropertyName("materials")] public Dictionary<string, int> Materials { get; set; } = new();
        [JsonPropertyName("edits")] public List<EditModel> Edits { get; set; } = new();
    }

    sealed class EditModel
    {
        [JsonPropertyName("kind")] public string Kind { get; set; } = "";
        [JsonPropertyName("q")] public int Q { get; set; }
        [JsonPropertyName("r")] public int R { get; set; }
        [JsonPropertyName("level")] public int Level { get; set; }
        [JsonPropertyName("data")] public int Data { get; set; }
        [JsonPropertyName("extra")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] public int Extra { get; set; }
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string ToJson()
    {
        var model = new FileModel { Name = Name };
        foreach (var (item, n) in Materials()) model.Materials[item.ToString()] = n;
        foreach (var op in Edits)
            model.Edits.Add(new EditModel { Kind = op.Kind.ToString(), Q = op.Q, R = op.R, Level = op.Level, Data = op.Data, Extra = op.Peer });
        return JsonSerializer.Serialize(model, Json);
    }

    /// <summary>Null for anything that is not a structure file this version can read.</summary>
    public static Blueprint? FromJson(string text)
    {
        try
        {
            var model = JsonSerializer.Deserialize<FileModel>(text);
            if (model == null || model.Format != Format || model.Version > FormatVersion) return null;
            var bp = new Blueprint { Name = model.Name ?? "" };
            foreach (var e in model.Edits)
            {
                if (!Enum.TryParse<EditKind>(e.Kind, out var kind) || !Keeps(kind) || e.Data is < 0 or > 255) continue;
                bp.Edits.Add(new EditOp(kind, e.Q, e.R, Peer: e.Extra, Data: (byte)e.Data, Level: e.Level));
            }
            return bp;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>A name made safe for a file name: letters, digits, spaces, dashes and underscores, at most 40 of them.</summary>
    public static string CleanName(string name)
    {
        var chars = name.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '_').Take(40).ToArray();
        return new string(chars).Trim();
    }
}
