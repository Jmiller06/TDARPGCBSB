using System.Collections.Generic;
using System.Linq;

namespace Driftlanders.Core.Items;

/// <summary>
/// Which items a player can come by in ordinary play (Miller, 0.5.2): what the Drift gives up by itself, and all that
/// can be crafted from it, step by step. The rest (Aetherite, Cosmium, Oathstone and so on) is for the builders, and
/// the inventory doesn't list it to a player who holds none.
/// </summary>
public static class Obtainable
{
    /// <summary>What needs no crafting: the hatchet you start with, and what is dug, felled, broken, cut or dropped. A new find goes here.</summary>
    static readonly ItemId[] Found =
    {
        ItemId.DriftersHatchet,
        // Dug out of the ground, and the ore in it.
        ItemId.GrassBlock, ItemId.LushGrassBlock, ItemId.DirtBlock, ItemId.Gravel, ItemId.StoneBlock, ItemId.MarbleBlock, ItemId.BasaltBlock, ItemId.DeepFero,
        // Rocks, nodes and tall grass.
        ItemId.Rock, ItemId.Incendium, ItemId.Fero, ItemId.BloodQuartz, ItemId.Fiber,
        // Trees and plants.
        ItemId.OakLog, ItemId.OakAcorn, ItemId.MapleLog, ItemId.MapleSeed, ItemId.PineLog, ItemId.Pinecone, ItemId.Stick, ItemId.GrubRoot,
        // Creatures.
        ItemId.RawSpam, ItemId.SporkLeather, ItemId.SporkDroppings, ItemId.GrablinFur, ItemId.DoomCore, ItemId.RawHermitMeat,
    };

    static readonly HashSet<ItemId> Items = WithCrafts(Found);

    public static bool Has(ItemId item) => Items.Contains(item);

    static HashSet<ItemId> WithCrafts(IEnumerable<ItemId> found)
    {
        var have = found.ToHashSet();
        bool more = true;
        while (more)
        {
            more = false;
            foreach (var recipe in RecipeCatalog.All)
                if (!have.Contains(recipe.Output.Id) && recipe.Inputs.All(i => have.Any(h => recipe.Accepts(i, h))))
                    more |= have.Add(recipe.Output.Id);
        }
        return have;
    }
}
