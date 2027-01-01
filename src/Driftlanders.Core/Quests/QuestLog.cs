using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Driftlanders.Core.Quests;

/// <summary>Where a player is in one quest: the objective they are on and how far into it, or that it is complete.</summary>
public readonly record struct QuestProgress(string Quest, int Step, int Count, bool Complete, bool Tracked);

/// <summary>
/// A player's quests (Miller, 0.5.2): the ones they have, in the order they got them, and how far along each is. It
/// lives with their items (<see cref="Items.Inventory.Quests"/>), so it is saved, sent to them and carried between
/// the host's worlds the way their items are. Quests are known by id; one whose quest is no longer in the game is kept
/// but not shown.
/// </summary>
public sealed class QuestLog
{
    readonly List<QuestProgress> _entries = new();

    public IReadOnlyList<QuestProgress> Entries => _entries;
    public bool Any => _entries.Count > 0;

    public QuestProgress? Find(string quest)
    {
        foreach (var e in _entries) if (e.Quest == quest) return e;
        return null;
    }

    public bool Has(string quest) => Find(quest) != null;
    public bool Done(string quest) => Find(quest) is { Complete: true };

    /// <summary>The quests still being done.</summary>
    public IEnumerable<QuestProgress> Active => _entries.Where(e => !e.Complete);

    public void Set(QuestProgress p)
    {
        for (int i = 0; i < _entries.Count; i++)
            if (_entries[i].Quest == p.Quest) { _entries[i] = p; return; }
        _entries.Add(p);
    }

    public void Clear() => _entries.Clear();

    public void CopyFrom(QuestLog other)
    {
        _entries.Clear();
        _entries.AddRange(other._entries);
    }

    public bool SameAs(QuestLog other) => _entries.SequenceEqual(other._entries);

    public byte[] Encode()
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write((ushort)_entries.Count);
        foreach (var e in _entries)
        {
            w.Write(e.Quest);
            w.Write((byte)((e.Complete ? 1 : 0) | (e.Tracked ? 2 : 0)));
            w.Write((ushort)e.Step);
            w.Write(e.Count);
        }
        w.Flush();
        return ms.ToArray();
    }

    /// <summary>Reads what <see cref="Encode"/> wrote; false (and an empty log) if it is cut short.</summary>
    public bool Decode(byte[] data)
    {
        _entries.Clear();
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int n = r.ReadUInt16();
            for (int i = 0; i < n; i++)
            {
                string quest = r.ReadString();
                int flags = r.ReadByte();
                int step = r.ReadUInt16();
                int count = r.ReadInt32();
                if (quest.Length > 0 && !Has(quest)) _entries.Add(new QuestProgress(quest, step, Math.Max(0, count), (flags & 1) != 0, (flags & 2) != 0));
            }
            return true;
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or FormatException) { _entries.Clear(); return false; }
    }
}
