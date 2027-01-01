using System;
using System.Collections.Generic;
using System.Globalization;
using Driftlanders.Core.Sim;

namespace Driftlanders.Core.Items;

/// <summary>One number in an item's description: what it is, what the item gives, and what the player's talents add ("" for nothing).</summary>
public readonly record struct ItemStat(string Name, string Value, string Bonus = "", string Unit = "")
{
    public override string ToString() => $"{Name} {Value}{(Bonus == "" ? "" : " " + Bonus)}{Unit}";
}

/// <summary>
/// The stats in the description of a tool or a piece of equipment (Miller, 0.5.2): damage, speed, armour. Read off the
/// same numbers the game plays by, so they can't say anything else.
/// </summary>
public static class ItemStats
{
    public static List<ItemStat> Of(Item item, TalentRanks talents = default)
    {
        var stats = new List<ItemStat>();
        if (item is WearableItem wear)
        {
            stats.Add(new("Armor", wear.Armor.ToString(CultureInfo.InvariantCulture)));
            if (wear.SpeedBonus != 0f) stats.Add(new("Move speed", $"{(wear.SpeedBonus > 0f ? "+" : "")}{MathF.Round(wear.SpeedBonus * 100f):0}%"));
            return stats;
        }
        if (item.Damage > 0)
        {
            int more = talents.Damage(item.Id, item.Damage) - item.Damage;
            stats.Add(new("Damage", item.Damage.ToString(CultureInfo.InvariantCulture), more > 0 ? $"+{more}" : ""));
        }
        if (item.Tool != ToolKind.None)
        {
            // Uses a second. The bonus is the difference of the rounded figures, so the two always add up.
            double own = PerSecond(item.Id, default), now = PerSecond(item.Id, talents);
            stats.Add(new("Speed", Text(own), now > own ? "+" + Text(now - own) : "", "/s"));
        }
        return stats;
    }

    static double PerSecond(ItemId item, TalentRanks talents) => Math.Round(1.0 / HostSim.CooldownFor(item, talents), 1);
    static string Text(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
}
