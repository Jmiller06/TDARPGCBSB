using System.IO;
using System.Linq;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>
/// Guards for what must not change by accident: worlds saved by released
/// versions keep loading, and a seed keeps growing the same world (saved
/// edits are stored by hex, so a shifted world would put them in the wrong place).
/// If one of these fails, the change needs a save upgrade path, not a new number here.
/// </summary>
public class CompatTests
{
    static string Fixture(string name) => Path.Combine(System.AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>A hash of everything around the spawn point: ground, blocks, walls and trees.</summary>
    public static ulong Fingerprint(IslandWorld world, int radius = 40)
    {
        ulong h = 14695981039346656037UL;
        void Mix(int v) { unchecked { h ^= (uint)v; h *= 1099511628211UL; } }
        var (sq, sr) = world.SpawnTile;
        for (int q = sq - radius; q <= sq + radius; q++)
            for (int r = sr - radius; r <= sr + radius; r++)
            {
                for (int level = -3; level <= 15; level++)
                {
                    Mix((int)world.CellKind(q, r, level));
                    // Tall grass (0.2.3) and Grub Roots (0.2.4) are new ground cover; everything else must be as it was.
                    var block = world.Edits.BlockAt(q, r, level);
                    Mix(block is BlockKind.TallGrass or BlockKind.GrubRoot ? 0 : (int)block);
                    for (int dir = 0; dir < 3; dir++) Mix(world.Edits.HasWall(q, r, dir, level) ? 1 : 0);
                }
                var tree = world.TreeAt(q, r);
                Mix(tree is { } t ? 1 + (int)t.Size : 0);
                Mix(world.Edits.HasSapling(q, r) ? 1 : 0);
            }
        return h;
    }

    [Theory]
    [InlineData(1, 9241365218410088882UL)]
    [InlineData(42, 4700707882048179249UL)]
    [InlineData(123456789, 15583637575097652380UL)]
    public void ASeedGrowsTheSameWorldAsIn011(int seed, ulong expected)
    {
        Assert.Equal(expected, Fingerprint(new IslandWorld(seed)));
    }

    [Fact]
    public void AWorldSavedBy011StillLoadsTheSame()
    {
        var bytes = File.ReadAllBytes(Fixture("world-0.1.1.sav"));
        var save = WorldSave.Decode(bytes);
        Assert.NotNull(save);
        Assert.Equal(42, save!.Seed);
        Assert.Equal(35, save.Edits.Count);
        Assert.Equal(new[] { "Miller", "Robin" }, save.Players.Select(p => p.Name).ToArray());
        Assert.True(save.Players[0].IsHost);
        Assert.Equal("DriftersHatchetx1,Torchx5,Ferox10", string.Join(",", save.Players[0].Inventory.Rows.Select(s => $"{s.Id}x{s.Count}")));
        Assert.Equal("DriftersHatchetx1,Torchx5,Ferox10,OakAcornx2,OakLogx2", string.Join(",", save.Players[1].Inventory.Rows.Select(s => $"{s.Id}x{s.Count}")));

        var clock = new DayNightClock();
        var world = save.Restore(clock);
        Assert.Equal(2, world.Drops.All.Count);
        Assert.Equal(13072115404794246662UL, Fingerprint(world));

        // Written back out, it is the same file byte for byte.
        var again = WorldSave.Capture(world, clock);
        again.Players.AddRange(save.Players);
        Assert.Equal(bytes, again.Encode());
    }
}
