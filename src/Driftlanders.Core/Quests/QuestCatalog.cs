using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Driftlanders.Core.Quests;

/// <summary>
/// Every quest in the game: the ones built in (the files of Quests/Data), and beside them the ones the front end
/// finds in the player's quests folder, where a designer tries quests out before they are built in. A quest from the
/// folder takes the place of a built-in one with the same id.
/// </summary>
public static class QuestCatalog
{
    static readonly IReadOnlyList<QuestDef> BuiltIn = LoadBuiltIn();
    static volatile IReadOnlyList<QuestDef> _all = BuiltIn;
    static volatile IReadOnlyList<QuestDef> _extra = Array.Empty<QuestDef>();

    /// <summary>Every quest, built-in ones first, each group in the order of its ids.</summary>
    public static IReadOnlyList<QuestDef> All => _all;

    /// <summary>The quests from outside the game's own files (a designer's folder, or sent by the host).</summary>
    public static IReadOnlyList<QuestDef> Extra => _extra;

    public static QuestDef? Find(string id) => Find(_all, id);

    public static QuestDef? Find(IReadOnlyList<QuestDef> quests, string id)
    {
        foreach (var q in quests) if (q.Id == id) return q;
        return null;
    }

    /// <summary>Sets the quests that come from outside the game's own files. Unsound ones are left out.</summary>
    public static void SetExtra(IEnumerable<QuestDef> extra)
    {
        var sound = extra.Where(q => q.Problems().Count == 0).GroupBy(q => q.Id).Select(g => g.Last()).OrderBy(q => q.Id, StringComparer.Ordinal).ToList();
        _extra = sound;
        _all = BuiltIn.Where(b => sound.All(s => s.Id != b.Id)).Concat(sound).ToList();
    }

    static IReadOnlyList<QuestDef> LoadBuiltIn()
    {
        var list = new List<QuestDef>();
        var asm = typeof(QuestCatalog).Assembly;
        foreach (string name in asm.GetManifestResourceNames().Where(n => n.StartsWith("Quests.", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal))
        {
            using var stream = asm.GetManifestResourceStream(name);
            if (stream == null) continue;
            using var reader = new StreamReader(stream);
            if (QuestDef.FromJson(reader.ReadToEnd()) is { } q) list.Add(q);
        }
        return list.OrderBy(q => q.Id, StringComparer.Ordinal).ToList();
    }
}
