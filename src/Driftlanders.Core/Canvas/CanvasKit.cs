using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;

namespace Driftlanders.Core.Canvas;

/// <summary>
/// What a builder on a Creator Canvas holds (Miller, 0.4.2): every placeable in the game, and the best tool of each
/// kind to take things back down with, in numbers that never run out.
/// </summary>
public static class CanvasKit
{
    /// <summary>How many of each item the canvas keeps in hand; it is filled back up whenever it falls below half.</summary>
    public const int Stock = 999;

    /// <summary>The tools in the kit: a hatchet for oak, a pickaxe for stone, a spade for ground, a hoe for tilling.</summary>
    public static readonly ItemId[] Tools = { ItemId.FeroAxe, ItemId.FeroPickaxe, ItemId.FeroShovel, ItemId.FeroHoe };

    /// <summary>Every item in the kit: the tools, then every placeable in catalog order.</summary>
    public static IReadOnlyList<ItemId> Items { get; } = Tools.Concat(ItemCatalog.All.Where(i => i.IsPlaceable).Select(i => i.Id)).Distinct().ToList();

    /// <summary>Tops up every item of the kit that has fallen below half. Returns whether anything changed.</summary>
    public static bool Fill(Inventory inv)
    {
        bool changed = false;
        foreach (var id in Items)
        {
            int have = inv.Count(id);
            if (have >= Stock / 2) continue;
            inv.Add(id, Stock - have);
            changed = true;
        }
        return changed;
    }
}
