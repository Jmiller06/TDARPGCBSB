using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>What a player does to a Stone Kiln's fuel (0.2.4). Values go over the network: only append.</summary>
public enum KilnAction : byte
{
    AddCharcoal = 0, TakeCharcoal = 1, AddIncendium = 2, TakeIncendium = 3,
    /// <summary>Switch which fuel is lit next.</summary>
    ToggleFuel = 4,
}

/// <summary>
/// The Stone Kiln (Miller, 0.2.4): a crafting station that burns fuel. Charcoal lasts 5 crafts a piece, Incendium 10.
/// Fuel goes in and comes out a piece at a time with + and -, until a piece is lit: then it burns on.
/// </summary>
public static partial class ItemUse
{
    /// <summary>Why a player can't do that to the kiln in cell (q, r, level), or null if they can.</summary>
    public static string? KilnProblem(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, KilnAction action)
    {
        if (s.Mode != PlayerMode.Walking) return "You can't do that right now.";
        if (world.Edits.BlockAt(q, r, level) != BlockKind.StoneKiln) return "There is no kiln there.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        if (Hex.Distance(pq, pr, q, r) > IslandWorld.StationReach || MathF.Abs(level - s.Z) > 1.5f) return "That kiln is too far away.";
        var fuel = world.Edits.KilnAt(q, r, level);
        return action switch
        {
            KilnAction.AddCharcoal => !inv.Has(ItemId.Charcoal) ? "You have no Charcoal." : fuel.Charcoal >= KilnFuel.MaxPieces ? "The kiln is full." : null,
            KilnAction.AddIncendium => !inv.Has(ItemId.Incendium) ? "You have no Incendium." : fuel.Incendium >= KilnFuel.MaxPieces ? "The kiln is full." : null,
            KilnAction.TakeCharcoal => fuel.Charcoal == 0 ? "No unlit Charcoal in the kiln." : null,
            KilnAction.TakeIncendium => fuel.Incendium == 0 ? "No unlit Incendium in the kiln." : null,
            KilnAction.ToggleFuel => null,
            _ => "Unknown.",
        };
    }

    /// <summary>Host: puts fuel in, takes unlit fuel out, or switches which fuel is lit next.</summary>
    public static bool UseKiln(IslandWorld world, in PlayerState s, Inventory inv, int q, int r, int level, KilnAction action, List<EditOp> edits)
    {
        if (KilnProblem(world, s, inv, q, r, level, action) != null) return false;
        var f = world.Edits.KilnAt(q, r, level);
        switch (action)
        {
            case KilnAction.AddCharcoal: inv.Remove(ItemId.Charcoal); f = f with { Charcoal = (byte)(f.Charcoal + 1) }; break;
            case KilnAction.TakeCharcoal: inv.Add(ItemId.Charcoal); f = f with { Charcoal = (byte)(f.Charcoal - 1) }; break;
            case KilnAction.AddIncendium: inv.Remove(ItemId.Incendium); f = f with { Incendium = (byte)(f.Incendium + 1) }; break;
            case KilnAction.TakeIncendium: inv.Add(ItemId.Incendium); f = f with { Incendium = (byte)(f.Incendium - 1) }; break;
            case KilnAction.ToggleFuel: f = f with { UseIncendium = !f.UseIncendium }; break;
        }
        SetKiln(world, q, r, level, f, edits);
        return true;
    }

    static void SetKiln(IslandWorld world, int q, int r, int level, KilnFuel fuel, List<EditOp> edits)
    {
        var op = new EditOp(EditKind.KilnFuel, q, r, Peer: fuel.Pack(), Level: level);
        world.Edits.Apply(op);
        edits.Add(op);
    }

    /// <summary>The kiln in reach of a player with the most crafts' worth of fuel in it, or null if none has any.</summary>
    public static (int Q, int R, int Level)? FueledKiln(IslandWorld world, in PlayerState s)
    {
        (int, int, int)? best = null;
        int most = 0;
        foreach (var k in world.StationsNear(CraftStation.Kiln, s.X, s.Y, s.Z))
        {
            int left = world.Edits.KilnAt(k.Q, k.R, k.Level).CraftsLeft;
            if (left > most) { most = left; best = k; }
        }
        return best;
    }

    /// <summary>Crafts the fuel of the best kiln in reach allows (0 if none).</summary>
    public static int KilnCraftsLeft(IslandWorld world, in PlayerState s) =>
        FueledKiln(world, s) is { } k ? world.Edits.KilnAt(k.Q, k.R, k.Level).CraftsLeft : 0;

    /// <summary>Host: a kiln burns fuel for <paramref name="crafts"/> crafts, and puffs smoke.</summary>
    public static void BurnKiln(IslandWorld world, int q, int r, int level, int crafts, List<EditOp> edits)
    {
        var f = world.Edits.KilnAt(q, r, level);
        for (int i = 0; i < crafts && f.Burn(out var after); i++) f = after;
        SetKiln(world, q, r, level, f, edits);
        edits.Add(new EditOp(EditKind.KilnPuff, q, r, Level: level));
    }

    /// <summary>A kiln taken down lets fall the fuel that was never lit.</summary>
    static void SpillKilnFuel(IslandWorld world, int q, int r, int level)
    {
        var f = world.Edits.KilnAt(q, r, level);
        var (x, y) = Hex.Center(q, r);
        if (f.Charcoal > 0) world.Drops.Spawn(ItemId.Charcoal, f.Charcoal, x, y, level + 0.5f, 3f);
        if (f.Incendium > 0) world.Drops.Spawn(ItemId.Incendium, f.Incendium, x, y, level + 0.5f, 3f);
    }
}
