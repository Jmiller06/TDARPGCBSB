using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Canvas;

/// <summary>
/// Structures built into every world (Miller, 0.4.2): the Altar of Serenity, made on the Creator Canvas, stands at the
/// origin, on the spawn hex of the starting island. The game carries it as a structure file built into it.
///
/// A new world gets it as it begins. A saved world that doesn't have it, whole, gets it when it is loaded: everything
/// players did in the altar's hexes from just under its foot upward is undone (the ground there grows back as the seed
/// made it), the rocks and grass the seed left there are taken, and the altar is built. A world that already has it
/// whole is left alone, so what players build on it afterwards stays.
/// </summary>
public static class Landmarks
{
    public const string AltarName = "altar_of_serenity";

    static Blueprint? _altar;

    /// <summary>The Altar of Serenity, as Miller built it on the canvas.</summary>
    public static Blueprint Altar => _altar ??= Load(AltarName);

    static Blueprint Load(string name)
    {
        using var stream = typeof(Landmarks).Assembly.GetManifestResourceStream($"Structures.{name}{Blueprint.Extension}")
            ?? throw new InvalidOperationException($"The game has no structure called {name}.");
        using var reader = new StreamReader(stream);
        return Blueprint.FromJson(reader.ReadToEnd()) ?? throw new InvalidOperationException($"The structure {name} can't be read.");
    }

    /// <summary>Where the altar stands in a world: its middle on the spawn hex, its foot on the ground there.</summary>
    public static (int Q, int R, int Level) AltarSpot(IslandWorld world)
    {
        var (q, r) = world.SpawnTile;
        return (q, r, world.Gen(q, r).Height);
    }

    /// <summary>
    /// Is a point (world pixels, height in levels) on the Altar of Serenity: over one of its hexes, no lower than its
    /// foot? There no one can be hurt, hostile creatures don't set foot, and Doom Droppers don't come (Miller, 0.4.3).
    /// False in a world without the altar.
    /// </summary>
    public static bool Shelters(IslandWorld world, float x, float y, float z)
    {
        if (world.IsCanvas) return false;
        if (world.AltarArea is not { } area)
        {
            if (Sim.Herald.Spot(world) == null) return false;   // no altar (yet): its middle platform isn't there
            area = (AltarHexes(world), AltarSpot(world).Level);
            world.AltarArea = area;
        }
        return z >= area.Foot - 0.01f && area.Hexes.Contains(Hex.FromPixel(x, y));
    }

    /// <summary>Is this player standing (or lying, or swooning) on the altar?</summary>
    public static bool Shelters(IslandWorld world, in Sim.PlayerState p) => Shelters(world, p.X, p.Y, p.Z);

    /// <summary>The hexes the altar covers in a world.</summary>
    public static HashSet<(int Q, int R)> AltarHexes(IslandWorld world)
    {
        var (q, r, _) = AltarSpot(world);
        return Altar.Footprint().Select(h => (h.Q + q, h.R + r)).ToHashSet();
    }

    /// <summary>
    /// Builds a fresh world (nothing applied to it yet) from <paramref name="saved"/>, the edits of a save (none for a
    /// new world), with the landmarks in it. Returns the edits it applied.
    /// </summary>
    public static List<EditOp> Raise(IslandWorld fresh, IReadOnlyList<EditOp> saved)
    {
        var ops = WithLandmarks(fresh, saved);
        foreach (var op in ops) fresh.Edits.Apply(op);
        if (!fresh.IsCanvas) fresh.ArrivalTile = ArrivalBy(fresh);
        return ops;
    }

    /// <summary>The edits of a save as they are once the landmarks are in: unchanged when they are there already.</summary>
    public static List<EditOp> WithLandmarks(IslandWorld world, IReadOnlyList<EditOp> saved)
    {
        if (world.IsCanvas) return saved.ToList();
        var (q0, r0, foot) = AltarSpot(world);
        var hexes = AltarHexes(world);
        var altar = new List<EditOp>();
        // The rocks, nodes and tall grass the seed left in its hexes go first.
        foreach (var (q, r) in hexes)
            if (world.NaturalFeature(q, r) is { } n && n.Level >= foot - 1)
                altar.Add(new EditOp(EditKind.RemoveBlock, q, r, Level: n.Level));
        altar.AddRange(Altar.Placed(q0, r0, foot));

        var have = new HashSet<EditOp>(saved);
        if (altar.All(have.Contains)) return saved.ToList();

        var ops = saved.Where(op => !Under(op, hexes, foot)).ToList();
        ops.AddRange(altar);
        return ops;
    }

    /// <summary>
    /// Does an edit change something the altar takes the place of? Anything in its hexes from the cell under its foot
    /// upward (the ground it stands on grows back), and walls, doors and wall stairs with an end in one of them.
    /// </summary>
    static bool Under(EditOp op, HashSet<(int Q, int R)> hexes, int foot)
    {
        switch (op.Kind)
        {
            case EditKind.PlaceWall or EditKind.RemoveWall or EditKind.PlaceDoor or EditKind.SetDoor or EditKind.PlaceWallStairs:
            {
                if (op.Level < foot) return false;
                if (hexes.Contains((op.Q, op.R))) return true;
                int dir = op.Kind is EditKind.PlaceWall or EditKind.RemoveWall ? WorldEdits.WallDirOf(op.Data) : op.Data & 3;
                if (dir < 0 || dir >= Hex.Lines.Length) return false;
                return hexes.Contains((op.Q + Hex.Lines[dir].Dq, op.R + Hex.Lines[dir].Dr));
            }
            case EditKind.RemoveTree or EditKind.PlantSapling or EditKind.GrowTree:
                return hexes.Contains((op.Q, op.R));
            default:
                return op.Level >= foot - 1 && hexes.Contains((op.Q, op.R));
        }
    }

    /// <summary>
    /// Where players appear once the altar stands on the spawn hex: the nearest open hex just in front of it (south,
    /// toward the camera), so they see it first thing.
    /// </summary>
    public static (int Q, int R) ArrivalBy(IslandWorld world)
    {
        var (q0, r0, _) = AltarSpot(world);
        var hexes = AltarHexes(world);
        var (ox, oy) = Hex.Center(q0, r0);
        (int Q, int R) best = (q0, r0);
        float bestScore = float.MaxValue;
        int reach = Altar.Radius + 3;
        for (int q = q0 - reach; q <= q0 + reach; q++)
            for (int r = r0 - reach; r <= r0 + reach; r++)
            {
                if (hexes.Contains((q, r)) || Hex.Distance(q, r, q0, r0) > reach) continue;
                if (!world.IsGround(q, r) || world.TreeAt(q, r) != null || world.Edits.BlockAt(q, r, world.ColumnTop(q, r)) != BlockKind.None) continue;
                // Not hard against it: one hex of room between.
                if (Hex.Neighbors.Any(n => hexes.Contains((q + n.Dq, r + n.Dr)))) continue;
                var (x, y) = Hex.Center(q, r);
                if (y <= oy) continue;
                float score = (y - oy) + MathF.Abs(x - ox) * 2f;
                if (score < bestScore) { bestScore = score; best = (q, r); }
            }
        return best;
    }
}
