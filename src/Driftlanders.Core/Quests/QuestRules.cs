using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Quests;

/// <summary>What a talk with an NPC came to: who spoke and what they said.</summary>
public sealed record Speech(string Npc, IReadOnlyList<string> Lines);

/// <summary>
/// The rules of quests (Miller, 0.5.2), run by the host on a player's items and log. A quest starts by itself, or when
/// its giver is spoken to, once the quest it comes after is complete. Its objectives are done in order; after the last
/// it is complete and gives its rewards. Everything here takes the list of quests to go by, so tests can bring their own.
/// </summary>
public static class QuestRules
{
    /// <summary>The quest can be started now: not had yet, and what it comes after is complete.</summary>
    public static bool Available(QuestLog log, QuestDef q) => !log.Has(q.Id) && (q.After.Length == 0 || log.Done(q.After));

    /// <summary>How many of what a Gather objective asks for are held.</summary>
    public static int Held(Inventory inv, ObjectiveDef step)
    {
        if (step.ItemId is { } item) return inv.Count(item);
        if (step.ClassId is not { } cls) return 0;
        int n = 0;
        foreach (var row in inv.Rows) if (ItemCatalog.Get(row.Id).Class == cls) n += row.Count;
        return n;
    }

    /// <summary>How far along an objective is, for the tracker: what is held for Gather, the running count for the rest.</summary>
    public static int CountOf(Inventory inv, ObjectiveDef step, in QuestProgress p) =>
        Math.Min(step.Count, step.Kind == ObjectiveKind.Gather ? Held(inv, step) : p.Count);

    /// <summary>
    /// Brings a player's quests up to date with what they hold: starts the quests that start by themselves, moves past
    /// the Gather objectives that are met, completes what is finished and gives its rewards. Returns the experience to
    /// award; <paramref name="changed"/> says whether the log (or the items, by a reward) changed.
    /// </summary>
    public static int Refresh(Inventory inv, out bool changed, IReadOnlyList<QuestDef>? quests = null)
    {
        quests ??= QuestCatalog.All;
        var log = inv.Quests;
        int xp = 0;
        changed = false;
        for (int pass = 0; pass < 64; pass++)   // one change can set off another (a quest completes, the next starts)
        {
            bool again = false;
            foreach (var q in quests)
                if (q.Giver.Length == 0 && q.Steps.Count > 0 && Available(log, q)) { log.Set(new QuestProgress(q.Id, 0, 0, false, true)); again = true; }
            foreach (var p in log.Active.ToList())
            {
                if (QuestCatalog.Find(quests, p.Quest) is not { } q) continue;
                if (p.Step >= q.Steps.Count) { xp += Complete(inv, q, p); again = true; continue; }
                var step = q.Steps[p.Step];
                bool met = step.Kind == ObjectiveKind.Gather ? Held(inv, step) >= step.Count : step.Kind != ObjectiveKind.Talk && p.Count >= step.Count;
                if (met) { log.Set(p with { Step = p.Step + 1, Count = 0 }); again = true; }
            }
            if (!again) break;
            changed = true;
        }
        return xp;
    }

    static int Complete(Inventory inv, QuestDef q, in QuestProgress p)
    {
        inv.Quests.Set(p with { Step = q.Steps.Count, Count = 0, Complete = true, Tracked = false });
        foreach (var r in q.RewardItems) if (r.ItemId is { } item) inv.Add(item, r.Count);
        return q.RewardXp;
    }

    /// <summary>
    /// A player speaks with an NPC. Objectives to speak with them are done, and they say those lines; then they give
    /// every quest of theirs that can start, saying each one's offer. With nothing of that, they say what a quest
    /// waiting on the player has them say, or failing that their own lines. Returns the experience to award.
    /// </summary>
    public static int Talk(Inventory inv, Npc npc, out Speech speech, IReadOnlyList<QuestDef>? quests = null)
    {
        quests ??= QuestCatalog.All;
        var log = inv.Quests;
        var lines = new List<string>();
        int xp = Refresh(inv, out _, quests);
        // Objectives to speak with them, and the quests they then give, until there is no more of either.
        for (int pass = 0; pass < 64; pass++)
        {
            bool again = false;
            foreach (var p in log.Active.ToList())
            {
                if (QuestCatalog.Find(quests, p.Quest) is not { } q || p.Step >= q.Steps.Count) continue;
                var step = q.Steps[p.Step];
                if (step.Kind != ObjectiveKind.Talk || !Is(step.Npc, npc)) continue;
                lines.AddRange(step.Lines);
                log.Set(p with { Step = p.Step + 1, Count = 0 });
                again = true;
            }
            xp += Refresh(inv, out _, quests);
            foreach (var q in quests)
            {
                if (!Is(q.Giver, npc) || q.Steps.Count == 0 || !Available(log, q)) continue;
                lines.AddRange(q.Offer);
                log.Set(new QuestProgress(q.Id, 0, 0, false, true));
                again = true;
            }
            if (!again) break;
            xp += Refresh(inv, out _, quests);
        }
        if (lines.Count == 0)
            foreach (var p in log.Active)
                if (QuestCatalog.Find(quests, p.Quest) is { } q && p.Step < q.Steps.Count && q.Steps[p.Step] is { Kind: not ObjectiveKind.Talk } step && Is(step.Npc, npc) && step.Waiting.Count > 0)
                { lines.AddRange(step.Waiting); break; }
        if (lines.Count == 0) lines.AddRange(npc.Idle);
        speech = new Speech(npc.Id, lines);
        return xp;
    }

    /// <summary>Something countable happened (a craft, a kill): the objectives that count it move on. True if any did.</summary>
    public static bool Note(Inventory inv, ObjectiveKind kind, string what, int times, IReadOnlyList<QuestDef>? quests = null)
    {
        quests ??= QuestCatalog.All;
        bool any = false;
        foreach (var p in inv.Quests.Active.ToList())
        {
            if (QuestCatalog.Find(quests, p.Quest) is not { } q || p.Step >= q.Steps.Count) continue;
            var step = q.Steps[p.Step];
            if (step.Kind != kind || times <= 0 || p.Count >= step.Count) continue;
            if (!string.Equals(kind == ObjectiveKind.Slay ? step.Mob : step.Item, what, StringComparison.Ordinal)) continue;
            inv.Quests.Set(p with { Count = Math.Min(step.Count, p.Count + times) });
            any = true;
        }
        return any;
    }

    /// <summary>
    /// The star over an NPC's head for this player, by the category of the quest it is for: one whose objective is to
    /// speak with them, before one they have to give. Main Story before Tutorial before Side. Null: no star.
    /// </summary>
    public static QuestCategory? Mark(QuestLog log, Npc npc, IReadOnlyList<QuestDef>? quests = null)
    {
        quests ??= QuestCatalog.All;
        QuestCategory? best = null;
        void Take(QuestCategory c) { if (best is not { } b || Rank(c) < Rank(b)) best = c; }
        foreach (var p in log.Active)
            if (QuestCatalog.Find(quests, p.Quest) is { } q && p.Step < q.Steps.Count && q.Steps[p.Step] is { Kind: ObjectiveKind.Talk } step && Is(step.Npc, npc)) Take(q.Category);
        if (best != null) return best;
        foreach (var q in quests)
            if (Is(q.Giver, npc) && q.Steps.Count > 0 && Available(log, q)) Take(q.Category);
        return best;
    }

    static int Rank(QuestCategory c) => c switch { QuestCategory.MainStory => 0, QuestCategory.Tutorial => 1, _ => 2 };
    static bool Is(string id, Npc npc) => string.Equals(id, npc.Id, StringComparison.OrdinalIgnoreCase);
}
