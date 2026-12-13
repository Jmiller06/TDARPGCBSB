using System;

namespace Driftlanders.Core.World;

/// <summary>Trees: where the seed grows them, where players may plant, and bumping into trunks.</summary>
public sealed partial class IslandWorld
{
    /// <summary>Levels above its ground that a tree takes up: no blocks go there.</summary>
    public const int TreeSpan = 6;

    /// <summary>Trees stay this many tiles away from the spawn point, so arrivals have room.</summary>
    public const int SpawnClearing = 5;

    /// <summary>
    /// The tree on a tile, if any. Oaks grow on grass, never on a tile at the
    /// island's edge, and cluster into groves where a slow noise field is high.
    /// Like the terrain, this is a pure function of the seed.
    /// </summary>
    public Tree? TreeAt(int q, int r)
    {
        if (Edits.IsGrown(q, r))
        {
            var (cx, cy) = Hex.Center(q, r);
            return new Tree(q, r, cx, cy, PlantedTreeSize(q, r));
        }
        if (Edits.IsRemoved(q, r) || BlocksInTreeSpace(q, r)) return null;
        return NaturalTreeAt(q, r);
    }

    /// <summary>Whether blocks fill any of the space a tree on this hex would take up.</summary>
    public bool BlocksInTreeSpace(int q, int r)
    {
        int h = NaturalHeight(q, r);
        return h != NoGround && Edits.AnyBlockIn(q, r, h, h + TreeSpan);
    }

    /// <summary>How big a planted acorn grows. Decided by the spot, so everyone agrees.</summary>
    public TreeSize PlantedTreeSize(int q, int r)
    {
        float roll = Hash.Unit(Seed, q, r, salt: 30);
        return roll < 0.4f ? TreeSize.Small : roll < 0.85f ? TreeSize.Medium : TreeSize.Tall;
    }

    /// <summary>True for grass and dirt tiles (dirt: Miller, 0.2.3) away from the island's edge: where oaks can grow.</summary>
    public bool IsFertile(int q, int r)
    {
        if (!GetTile(q, r).IsGrass() && GetTile(q, r) != TileKind.Dirt) return false;
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!IsGround(q + dq, r + dr)) return false;
        return true;
    }

    /// <summary>An acorn can go here: fertile, no blocks where the tree would grow, and no tree or sapling already.</summary>
    public bool CanPlantAt(int q, int r) => IsFertile(q, r) && !BlocksInTreeSpace(q, r) && TreeAt(q, r) == null && !Edits.HasSapling(q, r)
        && Edits.BlockAt(q, r, NaturalHeight(q, r)) == BlockKind.None;

    Tree? NaturalTreeAt(int q, int r)
    {
        // Decided by what the seed grew, not by what's there now, so digging nearby never conjures a tree.
        if (!Gen(q, r).Surface.IsGrass()) return null;

        var (sx, sy) = SpawnTile;
        if (Hex.Distance(q, r, sx, sy) <= SpawnClearing) return null;

        var (u, v) = Units(q, r);
        float grove = ValueNoise.Fbm(Seed + 101, u / 9f, v / 9f, 2);
        float chance = grove > 0.62f ? 0.45f : grove > 0.5f ? 0.12f : 0.025f;
        if (Hash.Unit(Seed, q, r, salt: 20) >= chance) return null;

        // Keep a full ring of ground around the trunk so trees never hang off cliffs.
        foreach (var (dq, dr) in Hex.Neighbors)
            if (!IsGround(q + dq, r + dr)) return null;

        float jx = (Hash.Unit(Seed, q, r, salt: 21) - 0.5f) * 6f;
        float jy = (Hash.Unit(Seed, q, r, salt: 22) - 0.5f) * 6f;
        float roll = Hash.Unit(Seed, q, r, salt: 23);
        var size = roll < 0.3f ? TreeSize.Small : roll < 0.75f ? TreeSize.Medium : TreeSize.Tall;
        var (cx, cy) = Hex.Center(q, r);
        return new Tree(q, r, cx + jx, cy + jy, size);
    }

    /// <summary>
    /// True if a body of the given radius at (px, py), standing at height
    /// <paramref name="z"/> (levels), would overlap a tree trunk. You can pass
    /// over a tree if you're high enough above its base.
    /// </summary>
    public bool HitsTree(float px, float py, float radius, float z = float.NaN)
    {
        var (hq, hr) = Hex.FromPixel(px, py);
        float reach = radius + Tree.TrunkRadius;
        for (int i = -1; i < 6; i++)
        {
            int q = hq, r = hr;
            if (i >= 0) { q += Hex.Neighbors[i].Dq; r += Hex.Neighbors[i].Dr; }
            if (TreeAt(q, r) is not { } t) continue;
            if (!float.IsNaN(z) && z >= NaturalHeight(q, r) + 2.5f) continue;
            float dx = px - t.X, dy = py - t.Y;
            if (dx * dx + dy * dy < reach * reach) return true;
        }
        return false;
    }
}
