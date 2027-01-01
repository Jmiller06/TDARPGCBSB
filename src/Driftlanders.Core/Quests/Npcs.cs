using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Quests;

/// <summary>
/// Someone to talk to: the id quests know them by, their name, their portrait (a file in art/portraits/), the creature
/// they are in the world, and what they say when they have nothing about a quest to say.
/// </summary>
public sealed record Npc(string Id, string Name, string Portrait, MobKind Kind, IReadOnlyList<string> Idle);

/// <summary>The NPCs of the Drift. A new one is one more line here (and a line in the Quest Designer's lists, which a test keeps in step).</summary>
public static class Npcs
{
    /// <summary>The Herald of Serenity, first spoken to on the altar (Miller, 0.4.3).</summary>
    public static readonly Npc Herald = new("herald", "Herald of Serenity", "herald", MobKind.Herald, new[]
    {
        "BE NOT AFRAID.",
        "WELCOME, DRIFTER. I AM THE HERALD OF SERENITY, AND YOU ARE SAFE ON MY ALTAR.",
    });

    public static readonly IReadOnlyList<Npc> All = new[] { Herald };

    public static Npc? Find(string id) => All.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.OrdinalIgnoreCase));
    public static Npc? Of(MobKind kind) => All.FirstOrDefault(n => n.Kind == kind);

    /// <summary>How near (world pixels across, levels up or down) an NPC has to be to talk to them.</summary>
    public const float TalkReach = 44f, TalkLevels = 2.5f;

    /// <summary>The NPC a player is near enough to talk to, or null.</summary>
    public static Npc? Near(IslandWorld world, in PlayerState s)
    {
        foreach (var m in world.Mobs.All)
            if (Of(m.Kind) is { } npc && (m.X - s.X) * (m.X - s.X) + (m.Y - s.Y) * (m.Y - s.Y) <= TalkReach * TalkReach && MathF.Abs(m.Z - s.Z) <= TalkLevels) return npc;
        return null;
    }
}
