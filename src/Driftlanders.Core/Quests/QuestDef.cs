using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Quests;

/// <summary>The three lists of the quest screen (Miller, 0.5.2), each with a star of its own colour: green, gold, silver.</summary>
public enum QuestCategory : byte { Tutorial = 0, MainStory = 1, Side = 2 }

/// <summary>What an objective asks for. Names are written in quest files: only add.</summary>
public enum ObjectiveKind : byte
{
    /// <summary>Speak with an NPC.</summary>
    Talk = 0,
    /// <summary>Hold so many of an item, or of any item of a class (any log).</summary>
    Gather = 1,
    /// <summary>Craft so many of an item, counted from when the objective starts.</summary>
    Craft = 2,
    /// <summary>Kill so many of a kind of creature, counted from when the objective starts.</summary>
    Slay = 3,
}

/// <summary>
/// One objective of a quest. They are done in order, one at a time.
/// </summary>
public sealed class ObjectiveDef
{
    public ObjectiveKind Kind { get; set; }
    /// <summary>Talk: who to speak with. Any other kind: who says <see cref="Waiting"/> if spoken to meanwhile ("" for nobody).</summary>
    public string Npc { get; set; } = "";
    /// <summary>Gather, Craft: the item, by its <see cref="ItemId"/> name ("" when a class is asked for).</summary>
    public string Item { get; set; } = "";
    /// <summary>Gather: any item of this <see cref="MaterialClass"/>, by name ("" when one item is asked for).</summary>
    public string Class { get; set; } = "";
    /// <summary>Slay: the creature, by its <see cref="MobKind"/> name.</summary>
    public string Mob { get; set; } = "";
    public int Count { get; set; } = 1;
    /// <summary>What the tracker says. Empty: made from the rest ("Speak with the Herald of Serenity").</summary>
    public string Text { get; set; } = "";
    /// <summary>Talk: what the NPC says when spoken to, which completes the objective.</summary>
    public List<string> Lines { get; set; } = new();
    /// <summary>Any other kind: what <see cref="Npc"/> says if spoken to before it is done.</summary>
    public List<string> Waiting { get; set; } = new();

    public ItemId? ItemId => Enum.TryParse<ItemId>(Item, out var id) && ItemCatalog.Exists(id) && id != Items.ItemId.None ? id : null;
    public MaterialClass? ClassId => Enum.TryParse<MaterialClass>(Class, out var c) && c != MaterialClass.None ? c : null;
    public MobKind? MobId => Enum.TryParse<MobKind>(Mob, out var m) ? m : null;

    /// <summary>The tracker's line for it, without the count.</summary>
    public string Label
    {
        get
        {
            if (Text.Length > 0) return Text;
            string what = ItemId is { } id ? ItemCatalog.Get(id).Name : ClassId is { } c ? QuestText.ClassName(c) : MobId is { } m ? QuestText.MobName(m) : "?";
            return Kind switch
            {
                ObjectiveKind.Talk => $"Speak with {(Npcs.Find(Npc) is { } n ? QuestText.The(n.Name) : "?")}",
                ObjectiveKind.Gather => $"Gather {Count} {what}",
                ObjectiveKind.Craft => $"Craft {Count} {what}",
                _ => $"Slay {Count} {what}",
            };
        }
    }
}

public readonly record struct QuestReward(string Item, int Count)
{
    public ItemId? ItemId => Enum.TryParse<ItemId>(Item, out var id) && ItemCatalog.Exists(id) && id != Items.ItemId.None ? id : null;
}

/// <summary>
/// A quest (Miller, 0.5.2): who gives it and when, its objectives in order, what is said along the way, and what it
/// gives at the end. Quests are data: each is a JSON file (<see cref="Extension"/>), written with the Quest Designer
/// (tools/quest-designer.html) and built into the game from Quests/Data.
/// </summary>
public sealed class QuestDef
{
    public const string Extension = ".quest.json";
    public const string Format = "Driftlanders quest";
    public const int FormatVersion = 1;

    /// <summary>What saves know it by: never change it once players have the quest.</summary>
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public QuestCategory Category { get; set; } = QuestCategory.Side;
    /// <summary>What the quest screen says about it.</summary>
    public string Summary { get; set; } = "";
    /// <summary>Where it sorts within its category on the quest screen, low first.</summary>
    public int Order { get; set; }
    /// <summary>The NPC who gives it when spoken to. Empty: it starts by itself as soon as it can.</summary>
    public string Giver { get; set; } = "";
    /// <summary>The quest that has to be complete first ("" for none).</summary>
    public string After { get; set; } = "";
    /// <summary>What the giver says as they give it.</summary>
    public List<string> Offer { get; set; } = new();
    public List<ObjectiveDef> Steps { get; set; } = new();
    public int RewardXp { get; set; }
    public List<QuestReward> RewardItems { get; set; } = new();

    /// <summary>What is wrong with it, in words for its designer; empty when it is sound.</summary>
    public List<string> Problems(Func<string, bool>? questExists = null)
    {
        var p = new List<string>();
        if (Id.Length == 0) p.Add("It has no id.");
        else if (Id.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '-')) || Id.Length > 48) p.Add("Its id may hold only letters, digits and dashes, 48 at most.");
        if (Name.Trim().Length == 0) p.Add("It has no name.");
        if (Steps.Count == 0) p.Add("It has no objectives.");
        if (Giver.Length > 0 && Npcs.Find(Giver) == null) p.Add($"Nobody is called {Giver}.");
        if (After == Id && Id.Length > 0) p.Add("It comes after itself.");
        else if (After.Length > 0 && questExists != null && !questExists(After)) p.Add($"It comes after {After}, which is no quest.");
        for (int i = 0; i < Steps.Count; i++)
        {
            var s = Steps[i];
            string at = $"Objective {i + 1}";
            if (s.Npc.Length > 0 && Npcs.Find(s.Npc) == null) p.Add($"{at}: nobody is called {s.Npc}.");
            if (s.Kind != ObjectiveKind.Talk && s.Count < 1) p.Add($"{at}: it asks for none.");
            switch (s.Kind)
            {
                case ObjectiveKind.Talk: if (s.Npc.Length == 0) p.Add($"{at}: it does not say who to speak with."); break;
                case ObjectiveKind.Gather: if (s.ItemId == null && s.ClassId == null) p.Add($"{at}: it does not say what to gather."); break;
                case ObjectiveKind.Craft: if (s.ItemId == null) p.Add($"{at}: it does not say what to craft."); break;
                case ObjectiveKind.Slay: if (s.MobId == null) p.Add($"{at}: it does not say what to slay."); break;
            }
        }
        foreach (var line in Offer.Concat(Steps.SelectMany(s => s.Lines.Concat(s.Waiting))))
            if (QuestText.SpeechRowsOf(line) > QuestText.SpeechRows) p.Add($"Too long for one speech box: \"{line[..Math.Min(30, line.Length)]}...\"");
        foreach (var r in RewardItems) if (r.ItemId == null || r.Count < 1) p.Add($"Reward {r.Item}: no such item, or none of it.");
        if (RewardXp < 0) p.Add("Its experience reward is less than nothing.");
        return p;
    }

    // ---------------------------------------------------------------- files

    sealed class Model
    {
        [JsonPropertyName("format")] public string? Format { get; set; }
        [JsonPropertyName("version")] public int Version { get; set; } = FormatVersion;
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
        [JsonPropertyName("category")] public string? Category { get; set; }
        [JsonPropertyName("summary")] public string? Summary { get; set; }
        [JsonPropertyName("order")] public int Order { get; set; }
        [JsonPropertyName("giver")] public string? Giver { get; set; }
        [JsonPropertyName("after")] public string? After { get; set; }
        [JsonPropertyName("offer")] public List<string>? Offer { get; set; }
        [JsonPropertyName("steps")] public List<StepModel>? Steps { get; set; }
        [JsonPropertyName("rewardXp")] public int RewardXp { get; set; }
        [JsonPropertyName("rewardItems")] public List<RewardModel>? RewardItems { get; set; }
    }

    sealed class StepModel
    {
        [JsonPropertyName("kind")] public string? Kind { get; set; }
        [JsonPropertyName("npc")] public string? Npc { get; set; }
        [JsonPropertyName("item")] public string? Item { get; set; }
        [JsonPropertyName("class")] public string? Class { get; set; }
        [JsonPropertyName("mob")] public string? Mob { get; set; }
        [JsonPropertyName("count")] public int Count { get; set; } = 1;
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("lines")] public List<string>? Lines { get; set; }
        [JsonPropertyName("waiting")] public List<string>? Waiting { get; set; }
    }

    sealed class RewardModel
    {
        [JsonPropertyName("item")] public string? Item { get; set; }
        [JsonPropertyName("count")] public int Count { get; set; } = 1;
    }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public string ToJson() => JsonSerializer.Serialize(new Model
    {
        Format = Format, Id = Id, Name = Name, Category = Category.ToString(), Summary = Summary, Order = Order, Giver = Giver, After = After, Offer = Offer,
        Steps = Steps.Select(s => new StepModel { Kind = s.Kind.ToString(), Npc = s.Npc, Item = s.Item, Class = s.Class, Mob = s.Mob, Count = s.Count, Text = s.Text, Lines = s.Lines, Waiting = s.Waiting }).ToList(),
        RewardXp = RewardXp, RewardItems = RewardItems.Select(r => new RewardModel { Item = r.Item, Count = r.Count }).ToList(),
    }, Json);

    /// <summary>Null for anything that is not a quest file this version reads.</summary>
    public static QuestDef? FromJson(string json)
    {
        try
        {
            if (JsonSerializer.Deserialize<Model>(json) is not { } m || m.Format != Format || m.Version > FormatVersion) return null;
            static List<string> Said(List<string>? lines) => (lines ?? new()).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Trim()).ToList();
            return new QuestDef
            {
                Id = (m.Id ?? "").Trim(), Name = (m.Name ?? "").Trim(),
                Category = Enum.TryParse<QuestCategory>(m.Category, true, out var c) && Enum.IsDefined(c) ? c : QuestCategory.Side,
                Summary = (m.Summary ?? "").Trim(), Order = m.Order, Giver = (m.Giver ?? "").Trim(), After = (m.After ?? "").Trim(), Offer = Said(m.Offer),
                Steps = (m.Steps ?? new()).Select(s => new ObjectiveDef
                {
                    Kind = Enum.TryParse<ObjectiveKind>(s.Kind, true, out var k) && Enum.IsDefined(k) ? k : ObjectiveKind.Talk,
                    Npc = (s.Npc ?? "").Trim(), Item = (s.Item ?? "").Trim(), Class = (s.Class ?? "").Trim(), Mob = (s.Mob ?? "").Trim(),
                    Count = Math.Clamp(s.Count, 1, 9999), Text = (s.Text ?? "").Trim(), Lines = Said(s.Lines), Waiting = Said(s.Waiting),
                }).ToList(),
                RewardXp = Math.Max(0, m.RewardXp),
                RewardItems = (m.RewardItems ?? new()).Select(r => new QuestReward((r.Item ?? "").Trim(), r.Count)).ToList(),
            };
        }
        catch (JsonException) { return null; }
    }
}

/// <summary>Names the quest texts are made of.</summary>
public static class QuestText
{
    public static string ClassName(MaterialClass c) => c switch
    {
        MaterialClass.LowQualityLeather => "Low Quality Leather", MaterialClass.WoodLog => "Logs", MaterialClass.WoodBeam => "Beams", MaterialClass.WoodPlanks => "Planks",
        _ => c.ToString(),
    };

    public static string MobName(MobKind m) => m switch
    {
        MobKind.DoomDropper => "Doom Droppers", MobKind.Grablin => "Night Grablins", MobKind.StoneHermit => "Stone Hermits", MobKind.Spork => "Sporks", _ => m.ToString(),
    };

    public static string CategoryName(QuestCategory c) => c switch { QuestCategory.Tutorial => "Tutorial", QuestCategory.MainStory => "Main Story", _ => "Side Quests" };

    /// <summary>What one speech box holds: letters across and rows down (the client's DialogueBox is built to these).</summary>
    public const int SpeechChars = 59, SpeechRows = 4;

    /// <summary>How many rows of a speech box a line takes, wrapped at spaces.</summary>
    public static int SpeechRowsOf(string line)
    {
        int rows = 1, len = 0;
        foreach (var w in line.Split(' '))
        {
            if (len > 0 && len + 1 + w.Length > SpeechChars) { rows++; len = 0; }
            else if (len > 0) len++;
            len += w.Length;
        }
        return rows;
    }

    /// <summary>"the Herald of Serenity": a title takes "the", a plain name would not.</summary>
    public static string The(string name) => name.Contains(" of ", StringComparison.Ordinal) ? "the " + name : name;
}
