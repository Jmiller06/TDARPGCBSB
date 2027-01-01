using System;
using System.Collections.Generic;

namespace Driftlanders.Core.Items;

/// <summary>Where a recipe can be made: anywhere, or only near a crafting station of that kind (0.2.4).</summary>
public enum CraftStation : byte { None = 0, Workbench = 1, MasonrySlab = 2, Kiln = 3 }

/// <summary>
/// One thing you can craft: the inputs it uses up, what it makes, and the crafting station it needs, if any.
/// Id is sent over the network: never reuse or renumber one.
/// </summary>
/// <param name="ByClass">
/// Each input that belongs to a material class (0.3.3) stands for its whole class: any Low Quality Leather will
/// do where the recipe names Spork Leather. The icon shown is the named item's.
/// </param>
public sealed record Recipe(byte Id, ItemStack[] Inputs, ItemStack Output, CraftStation Station = CraftStation.None, bool ByClass = false)
{
    public bool Uses(ItemId item)
    {
        foreach (var i in Inputs) if (Accepts(i, item)) return true;
        return false;
    }

    /// <summary>Does this item count toward that input: the item itself, or (by class) another of its class.</summary>
    public bool Accepts(ItemStack input, ItemId item) =>
        input.Id == item || ByClass && ClassOf(input) is var c && c != MaterialClass.None && ItemCatalog.Find(item)?.Class == c;

    /// <summary>The class an input stands for, or None when it means just that item.</summary>
    public MaterialClass ClassOf(ItemStack input) => ByClass ? ItemCatalog.Find(input.Id)?.Class ?? MaterialClass.None : MaterialClass.None;
}

/// <summary>The recipe book. Add new recipes here.</summary>
public static class RecipeCatalog
{
    /// <summary>Made only near a Workbench: every recipe that needs fiber, for now (Miller, 0.2.4).</summary>
    const CraftStation W = CraftStation.Workbench;
    /// <summary>Made at a Masonry Slab (cutting stone) or a Stone Kiln (cooking and smelting; each craft burns fuel), 0.2.4.</summary>
    const CraftStation M = CraftStation.MasonrySlab, K = CraftStation.Kiln;

    static readonly Catalog<byte, Recipe> Recipes = new(r => r.Id,
        new(1, new[] { new ItemStack(ItemId.OakLog, 1) }, new ItemStack(ItemId.OakBeam, 1)),
        new(2, new[] { new ItemStack(ItemId.OakBeam, 1) }, new ItemStack(ItemId.OakPlanks, 4)),
        new(3, new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Incendium, 1) }, new ItemStack(ItemId.Torch, 6)),
        new(4, new[] { new ItemStack(ItemId.SimpleAxe, 1), new ItemStack(ItemId.FeroIngot, 5) }, new ItemStack(ItemId.FeroAxe, 1), W),   // from the Simple Axe since 0.5.2 (Miller), not the hatchet; ingots and a Workbench since 0.2.4
        new(5, new[] { new ItemStack(ItemId.SimpleShovel, 1), new ItemStack(ItemId.FeroIngot, 5) }, new ItemStack(ItemId.FeroShovel, 1), W),   // ingots and a Workbench since 0.2.4
        new(6, new[] { new ItemStack(ItemId.SimplePickaxe, 1), new ItemStack(ItemId.FeroIngot, 5) }, new ItemStack(ItemId.FeroPickaxe, 1), W),   // ingots and a Workbench since 0.2.4
        new(7, new[] { new ItemStack(ItemId.OakLog, 1) }, new ItemStack(ItemId.OakPlanks, 4)),
        new(8, new[] { new ItemStack(ItemId.OakPlanks, 2) }, new ItemStack(ItemId.OakWall, 1)),
        new(9, new[] { new ItemStack(ItemId.Gravel, 1) }, new ItemStack(ItemId.Rock, 10)),
        new(10, new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Rock, 5), new ItemStack(ItemId.Fiber, 3) }, new ItemStack(ItemId.SimpleShovel, 1), W),
        new(11, new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Rock, 5), new ItemStack(ItemId.Fiber, 3) }, new ItemStack(ItemId.SimplePickaxe, 1), W),
        new(12, new[] { new ItemStack(ItemId.OakPlanks, 7) }, new ItemStack(ItemId.OakPlatform, 1)),
        new(13, new[] { new ItemStack(ItemId.OakPlanks, 6) }, new ItemStack(ItemId.OakDoor, 1)),
        new(14, new[] { new ItemStack(ItemId.OakPlanks, 1), new ItemStack(ItemId.Fiber, 2), new ItemStack(ItemId.Stick, 2) }, new ItemStack(ItemId.OakFence, 1), W),
        new(15, new[] { new ItemStack(ItemId.Stick, 3), new ItemStack(ItemId.Fiber, 2) }, new ItemStack(ItemId.OakPost, 1), W),
        new(16, new[] { new ItemStack(ItemId.OakFence, 1), new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 2) }, new ItemStack(ItemId.OakFenceGate, 1), W),
        new(17, new[] { new ItemStack(ItemId.OakPlatform, 1) }, new ItemStack(ItemId.OakFloor, 6)),
        new(18, new[] { new ItemStack(ItemId.Stick, 6), new ItemStack(ItemId.Fiber, 5) }, new ItemStack(ItemId.WoodWindowFrame, 1), W),
        new(19, new[] { new ItemStack(ItemId.OakLog, 4) }, new ItemStack(ItemId.OakStairs, 1)),
        new(20, new[] { new ItemStack(ItemId.OakBeam, 4) }, new ItemStack(ItemId.OakStairs, 1)),
        new(21, new[] { new ItemStack(ItemId.OakPlanks, 4) }, new ItemStack(ItemId.OakWallStairs, 1)),
        new(22, new[] { new ItemStack(ItemId.Stick, 10), new ItemStack(ItemId.Fiber, 10) }, new ItemStack(ItemId.SimpleCot, 1), W),
        new(23, new[] { new ItemStack(ItemId.OakPlanks, 8), new ItemStack(ItemId.Stick, 4) }, new ItemStack(ItemId.Workbench, 1), ByClass: true),   // planks of any wood (Miller, 0.4.4)
        // Stone (Miller, 0.2.4).
        new(24, new[] { new ItemStack(ItemId.StoneBlock, 1), new ItemStack(ItemId.OakPlanks, 7), new ItemStack(ItemId.Rock, 5), new ItemStack(ItemId.Stick, 5), new ItemStack(ItemId.Fiber, 6) }, new ItemStack(ItemId.MasonrySlab, 1), W, ByClass: true),   // planks of any wood (Miller, 0.4.4)
        new(25, new[] { new ItemStack(ItemId.StoneBlock, 1) }, new ItemStack(ItemId.StonePillar, 4), M),
        new(26, new[] { new ItemStack(ItemId.StonePillar, 1) }, new ItemStack(ItemId.StoneBrick, 4), M),
        new(27, new[] { new ItemStack(ItemId.StoneBrick, 7) }, new ItemStack(ItemId.StonePlatform, 1), M),
        new(28, new[] { new ItemStack(ItemId.StonePlatform, 1) }, new ItemStack(ItemId.StoneFloor, 6), M),
        new(29, new[] { new ItemStack(ItemId.StoneBrick, 2) }, new ItemStack(ItemId.StoneWall, 1), M),
        new(30, new[] { new ItemStack(ItemId.StonePillar, 2) }, new ItemStack(ItemId.StoneStairs, 1), M),
        new(31, new[] { new ItemStack(ItemId.StoneBrick, 8) }, new ItemStack(ItemId.StoneStairs, 1), M),
        new(32, new[] { new ItemStack(ItemId.StoneBrick, 12) }, new ItemStack(ItemId.StoneKiln, 1), M),   // my choice: Miller gave none
        // The kiln (each craft burns fuel).
        new(33, new[] { new ItemStack(ItemId.OakLog, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        new(34, new[] { new ItemStack(ItemId.OakBeam, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        new(35, new[] { new ItemStack(ItemId.RawSpam, 1) }, new ItemStack(ItemId.CookedSpam, 1), K),
        new(36, new[] { new ItemStack(ItemId.Fero, 1) }, new ItemStack(ItemId.FeroIngot, 1), K),
        // Grub Roots (Miller, 0.2.4).
        new(37, new[] { new ItemStack(ItemId.GrubRoot, 1) }, new ItemStack(ItemId.GrubRootSeeds, 2)),
        new(38, new[] { new ItemStack(ItemId.GrubRoot, 1) }, new ItemStack(ItemId.GrilledGrubRoot, 1), K),
        // Railed stairs (Miller, 0.3): a stair block and two fences.
        new(39, new[] { new ItemStack(ItemId.OakStairs, 1), new ItemStack(ItemId.OakFence, 2) }, new ItemStack(ItemId.OakRailStairs, 1)),
        new(40, new[] { new ItemStack(ItemId.StoneStairs, 1), new ItemStack(ItemId.OakFence, 2) }, new ItemStack(ItemId.StoneRailStairs, 1)),
        // Hoes (Miller, 0.3.1): fiber, so at a Workbench; the Fero one like the other Fero tools.
        new(41, new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Rock, 3), new ItemStack(ItemId.Fiber, 3) }, new ItemStack(ItemId.StoneHoe, 1), W),
        new(42, new[] { new ItemStack(ItemId.StoneHoe, 1), new ItemStack(ItemId.FeroIngot, 5) }, new ItemStack(ItemId.FeroHoe, 1), W),
        // The first thing to wear (Miller, 0.3.3): a cloak of Grablin fur, made at a Workbench.
        new(43, new[] { new ItemStack(ItemId.GrablinFur, 10), new ItemStack(ItemId.Fiber, 10) }, new ItemStack(ItemId.GrablinFurCloak, 1), W),
        // Leather Tunic (Miller, 0.3.3): any Low Quality Leather, at a Workbench.
        new(44, new[] { new ItemStack(ItemId.SporkLeather, 10), new ItemStack(ItemId.Fiber, 10) }, new ItemStack(ItemId.LeatherTunic, 1), W, ByClass: true),
        // Leather Trousers (Miller, 0.3.3): the same, for the legs.
        new(45, new[] { new ItemStack(ItemId.SporkLeather, 10), new ItemStack(ItemId.Fiber, 10) }, new ItemStack(ItemId.LeatherTrousers, 1), W, ByClass: true),
        // Grablin Fur Hat (Miller, 0.3.3): fiber, so at a Workbench.
        new(46, new[] { new ItemStack(ItemId.GrablinFur, 5), new ItemStack(ItemId.Fiber, 5) }, new ItemStack(ItemId.GrablinFurHat, 1), W),
        new(47, new[] { new ItemStack(ItemId.SporkLeather, 5), new ItemStack(ItemId.GrablinFur, 5), new ItemStack(ItemId.Fiber, 5) }, new ItemStack(ItemId.SurvivorBoots, 1), W, ByClass: true),
        // Marble (Miller, 0.3.3): every stone piece again, cut from marble at the Masonry Slab.
        new(48, new[] { new ItemStack(ItemId.MarbleBlock, 1) }, new ItemStack(ItemId.MarblePillar, 4), M),
        new(49, new[] { new ItemStack(ItemId.MarblePillar, 1) }, new ItemStack(ItemId.MarbleBrick, 4), M),
        new(50, new[] { new ItemStack(ItemId.MarbleBrick, 7) }, new ItemStack(ItemId.MarblePlatform, 1), M),
        new(51, new[] { new ItemStack(ItemId.MarblePlatform, 1) }, new ItemStack(ItemId.MarbleFloor, 6), M),
        new(52, new[] { new ItemStack(ItemId.MarbleBrick, 2) }, new ItemStack(ItemId.MarbleWall, 1), M),
        new(53, new[] { new ItemStack(ItemId.MarblePillar, 2) }, new ItemStack(ItemId.MarbleStairs, 1), M),
        new(54, new[] { new ItemStack(ItemId.MarbleBrick, 8) }, new ItemStack(ItemId.MarbleStairs, 1), M),
        new(55, new[] { new ItemStack(ItemId.MarbleStairs, 1), new ItemStack(ItemId.OakFence, 2) }, new ItemStack(ItemId.MarbleRailStairs, 1)),
        // Spork Droppings (Miller, 0.3.3): one makes a seed, seven make Fertilizer (0.4.2; was ten).
        new(56, new[] { new ItemStack(ItemId.SporkDroppings, 1) }, new ItemStack(ItemId.GrubRootSeeds, 1)),
        new(57, new[] { new ItemStack(ItemId.SporkDroppings, 7) }, new ItemStack(ItemId.Fertilizer, 1)),
        // Floor A and Floor B (Miller, 0.4.2): the same slices cut the other way, one for one, either way.
        new(58, new[] { new ItemStack(ItemId.OakFloor, 1) }, new ItemStack(ItemId.OakFloorA, 1)),
        new(59, new[] { new ItemStack(ItemId.OakFloorA, 1) }, new ItemStack(ItemId.OakFloor, 1)),
        new(60, new[] { new ItemStack(ItemId.StoneFloor, 1) }, new ItemStack(ItemId.StoneFloorA, 1)),
        new(61, new[] { new ItemStack(ItemId.StoneFloorA, 1) }, new ItemStack(ItemId.StoneFloor, 1)),
        new(62, new[] { new ItemStack(ItemId.MarbleFloor, 1) }, new ItemStack(ItemId.MarbleFloorA, 1)),
        new(63, new[] { new ItemStack(ItemId.MarbleFloorA, 1) }, new ItemStack(ItemId.MarbleFloor, 1)),
        // Stone Hermit meat (Miller, 0.4.4).
        new(64, new[] { new ItemStack(ItemId.RawHermitMeat, 1) }, new ItemStack(ItemId.CookedHermitMeat, 1), K),
        // Rope Ladder (Miller, 0.4.4): 2 sticks and 4 fiber each, made anywhere, so you can get out of where you are.
        new(65, new[] { new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 4) }, new ItemStack(ItemId.RopeLadder, 1)),
        // Maple (Miller, 0.4.4): a log cuts into a beam, and both burn down to charcoal like oak.
        new(66, new[] { new ItemStack(ItemId.MapleLog, 1) }, new ItemStack(ItemId.MapleBeam, 1)),
        new(67, new[] { new ItemStack(ItemId.MapleLog, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        new(68, new[] { new ItemStack(ItemId.MapleBeam, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        // Pine (Miller, 0.4.4), the same.
        new(69, new[] { new ItemStack(ItemId.PineLog, 1) }, new ItemStack(ItemId.PineBeam, 1)),
        new(70, new[] { new ItemStack(ItemId.PineLog, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        new(71, new[] { new ItemStack(ItemId.PineBeam, 1) }, new ItemStack(ItemId.Charcoal, 1), K),
        // Maple building pieces (Miller, 0.4.4): the oak recipes again, in maple. (No post: the one Wooden Post serves all woods, Miller.)
        new(72, new[] { new ItemStack(ItemId.MapleBeam, 1) }, new ItemStack(ItemId.MaplePlanks, 4)),
        new(73, new[] { new ItemStack(ItemId.MapleLog, 1) }, new ItemStack(ItemId.MaplePlanks, 4)),
        new(74, new[] { new ItemStack(ItemId.MaplePlanks, 2) }, new ItemStack(ItemId.MapleWall, 1)),
        new(75, new[] { new ItemStack(ItemId.MaplePlanks, 7) }, new ItemStack(ItemId.MaplePlatform, 1)),
        new(76, new[] { new ItemStack(ItemId.MaplePlanks, 6) }, new ItemStack(ItemId.MapleDoor, 1)),
        new(77, new[] { new ItemStack(ItemId.MaplePlanks, 1), new ItemStack(ItemId.Fiber, 2), new ItemStack(ItemId.Stick, 2) }, new ItemStack(ItemId.MapleFence, 1), W),
        new(78, new[] { new ItemStack(ItemId.MapleFence, 1), new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 2) }, new ItemStack(ItemId.MapleFenceGate, 1), W),
        new(79, new[] { new ItemStack(ItemId.MaplePlatform, 1) }, new ItemStack(ItemId.MapleFloor, 6)),
        new(80, new[] { new ItemStack(ItemId.MapleFloor, 1) }, new ItemStack(ItemId.MapleFloorA, 1)),
        new(81, new[] { new ItemStack(ItemId.MapleFloorA, 1) }, new ItemStack(ItemId.MapleFloor, 1)),
        new(82, new[] { new ItemStack(ItemId.MapleLog, 4) }, new ItemStack(ItemId.MapleStairs, 1)),
        new(83, new[] { new ItemStack(ItemId.MapleBeam, 4) }, new ItemStack(ItemId.MapleStairs, 1)),
        new(84, new[] { new ItemStack(ItemId.MaplePlanks, 4) }, new ItemStack(ItemId.MapleWallStairs, 1)),
        new(85, new[] { new ItemStack(ItemId.MapleStairs, 1), new ItemStack(ItemId.MapleFence, 2) }, new ItemStack(ItemId.MapleRailStairs, 1)),
        // Pine building pieces (Miller, 0.4.4): the oak recipes again, in pine. (No post: the one Wooden Post serves all woods, Miller.)
        new(86, new[] { new ItemStack(ItemId.PineBeam, 1) }, new ItemStack(ItemId.PinePlanks, 4)),
        new(87, new[] { new ItemStack(ItemId.PineLog, 1) }, new ItemStack(ItemId.PinePlanks, 4)),
        new(88, new[] { new ItemStack(ItemId.PinePlanks, 2) }, new ItemStack(ItemId.PineWall, 1)),
        new(89, new[] { new ItemStack(ItemId.PinePlanks, 7) }, new ItemStack(ItemId.PinePlatform, 1)),
        new(90, new[] { new ItemStack(ItemId.PinePlanks, 6) }, new ItemStack(ItemId.PineDoor, 1)),
        new(91, new[] { new ItemStack(ItemId.PinePlanks, 1), new ItemStack(ItemId.Fiber, 2), new ItemStack(ItemId.Stick, 2) }, new ItemStack(ItemId.PineFence, 1), W),
        new(92, new[] { new ItemStack(ItemId.PineFence, 1), new ItemStack(ItemId.Stick, 2), new ItemStack(ItemId.Fiber, 2) }, new ItemStack(ItemId.PineFenceGate, 1), W),
        new(93, new[] { new ItemStack(ItemId.PinePlatform, 1) }, new ItemStack(ItemId.PineFloor, 6)),
        new(94, new[] { new ItemStack(ItemId.PineFloor, 1) }, new ItemStack(ItemId.PineFloorA, 1)),
        new(95, new[] { new ItemStack(ItemId.PineFloorA, 1) }, new ItemStack(ItemId.PineFloor, 1)),
        new(96, new[] { new ItemStack(ItemId.PineLog, 4) }, new ItemStack(ItemId.PineStairs, 1)),
        new(97, new[] { new ItemStack(ItemId.PineBeam, 4) }, new ItemStack(ItemId.PineStairs, 1)),
        new(98, new[] { new ItemStack(ItemId.PinePlanks, 4) }, new ItemStack(ItemId.PineWallStairs, 1)),
        new(99, new[] { new ItemStack(ItemId.PineStairs, 1), new ItemStack(ItemId.PineFence, 2) }, new ItemStack(ItemId.PineRailStairs, 1)),
        // Basalt (Miller, 0.5.1): every stone piece again, cut from basalt at the Masonry Slab, as marble is.
        new(100, new[] { new ItemStack(ItemId.BasaltBlock, 1) }, new ItemStack(ItemId.BasaltPillar, 4), M),
        new(101, new[] { new ItemStack(ItemId.BasaltPillar, 1) }, new ItemStack(ItemId.BasaltBrick, 4), M),
        new(102, new[] { new ItemStack(ItemId.BasaltBrick, 7) }, new ItemStack(ItemId.BasaltPlatform, 1), M),
        new(103, new[] { new ItemStack(ItemId.BasaltPlatform, 1) }, new ItemStack(ItemId.BasaltFloor, 6), M),
        new(104, new[] { new ItemStack(ItemId.BasaltBrick, 2) }, new ItemStack(ItemId.BasaltWall, 1), M),
        new(105, new[] { new ItemStack(ItemId.BasaltPillar, 2) }, new ItemStack(ItemId.BasaltStairs, 1), M),
        new(106, new[] { new ItemStack(ItemId.BasaltBrick, 8) }, new ItemStack(ItemId.BasaltStairs, 1), M),
        new(107, new[] { new ItemStack(ItemId.BasaltStairs, 1), new ItemStack(ItemId.OakFence, 2) }, new ItemStack(ItemId.BasaltRailStairs, 1)),
        new(108, new[] { new ItemStack(ItemId.BasaltFloor, 1) }, new ItemStack(ItemId.BasaltFloorA, 1)),
        new(109, new[] { new ItemStack(ItemId.BasaltFloorA, 1) }, new ItemStack(ItemId.BasaltFloor, 1)),
        // Fero from under the ground smelts to Ferium (Miller, 0.5.1); recipe 36 is now Sky Fero to Sky Ferium.
        new(110, new[] { new ItemStack(ItemId.DeepFero, 1) }, new ItemStack(ItemId.Ferium, 1), K),
        // Simple Axe (Miller, 0.5.2): the same as the other simple tools.
        new(111, new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Rock, 5), new ItemStack(ItemId.Fiber, 3) }, new ItemStack(ItemId.SimpleAxe, 1), W));

    public static IReadOnlyList<Recipe> All => Recipes.All;

    public static Recipe? Get(byte id) => Recipes.Find(id);

    /// <summary>Recipes that make this item, in book order.</summary>
    public static IEnumerable<Recipe> Making(ItemId item)
    {
        foreach (var r in Recipes) if (r.Output.Id == item) yield return r;
    }

    /// <summary>What the item panel lists: the recipes that make the item first (Miller, 0.2.3), then those it goes into.</summary>
    public static IEnumerable<Recipe> ForItem(ItemId item)
    {
        foreach (var r in Making(item)) yield return r;
        foreach (var r in UsedIn(item)) if (r.Output.Id != item) yield return r;
    }

    /// <summary>Recipes that use this item as an ingredient, in book order.</summary>
    public static IEnumerable<Recipe> UsedIn(ItemId item)
    {
        foreach (var r in Recipes) if (r.Uses(item)) yield return r;
    }
}

/// <summary>Crafting rules. The host runs Craft; everyone can ask CanCraft to decide what to show.</summary>
public static class Crafting
{
    /// <summary>How much the inventory holds toward an input: of that item, or of everything in its class.</summary>
    public static int Have(Inventory inv, Recipe recipe, ItemStack input)
    {
        if (recipe.ClassOf(input) == MaterialClass.None) return inv.Count(input.Id);
        int n = 0;
        foreach (var row in inv.Rows) if (recipe.Accepts(input, row.Id)) n += row.Count;
        return n;
    }

    public static bool CanCraft(Inventory inv, Recipe recipe)
    {
        foreach (var i in recipe.Inputs) if (Have(inv, recipe, i) < i.Count) return false;
        return true;
    }

    /// <summary>How many times over the inventory could make this recipe.</summary>
    public static int MaxCrafts(Inventory inv, Recipe recipe)
    {
        int most = int.MaxValue;
        foreach (var i in recipe.Inputs) if (i.Count > 0) most = Math.Min(most, Have(inv, recipe, i) / i.Count);
        return most == int.MaxValue ? 0 : most;
    }

    /// <summary>Makes the recipe up to <paramref name="times"/> times over, as far as the inputs go. Returns how many were made.</summary>
    public static int Craft(Inventory inv, Recipe recipe, int times) => Craft(inv, recipe, times, 0f, null);

    /// <summary>
    /// As <see cref="Craft(Inventory, Recipe, int)"/>, and each craft has this chance of making its output twice
    /// (the Craftiness talent, 0.4.1). <paramref name="extra"/> says how many crafts came out double.
    /// </summary>
    public static int Craft(Inventory inv, Recipe recipe, int times, float doubleChance, Random? rng) => Craft(inv, recipe, times, doubleChance, rng, out _);

    public static int Craft(Inventory inv, Recipe recipe, int times, float doubleChance, Random? rng, out int extra)
    {
        extra = 0;
        int n = Math.Min(times, MaxCrafts(inv, recipe));
        if (n <= 0) return 0;
        foreach (var i in recipe.Inputs) Take(inv, recipe, i, i.Count * n);
        if (doubleChance > 0f)
            for (int k = 0; k < n; k++)
                if (doubleChance >= 1f || (rng ?? Random.Shared).NextDouble() < doubleChance) extra++;
        inv.Add(recipe.Output.Id, recipe.Output.Count * (n + extra));
        return n;
    }

    /// <summary>Takes the inputs and adds the output. False (and no change) if something is missing.</summary>
    public static bool Craft(Inventory inv, Recipe recipe) => Craft(inv, recipe, 1) == 1;

    /// <summary>Uses up an input: the named item first, then others of its class, in inventory order.</summary>
    static void Take(Inventory inv, Recipe recipe, ItemStack input, int count)
    {
        int own = Math.Min(count, inv.Count(input.Id));
        if (own > 0) inv.Remove(input.Id, own);
        count -= own;
        while (count > 0)
        {
            ItemStack? next = null;
            foreach (var row in inv.Rows) if (row.Id != input.Id && recipe.Accepts(input, row.Id)) { next = row; break; }
            if (next is not { } r) return;
            int take = Math.Min(count, r.Count);
            inv.Remove(r.Id, take);
            count -= take;
        }
    }
}
