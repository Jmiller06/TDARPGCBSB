using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The Stone Hoe and Fero Hoe and Tilled Soil (Miller, 0.3.1).</summary>
public class HoeTests
{
    static HostSim NewHost()
    {
        var clock = new DayNightClock();
        var host = new HostSim(new IslandWorld(7), clock);
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    [Fact]
    public void TheRecipesAndCooldownsAreTheOnesAskedFor()
    {
        var stone = RecipeCatalog.Get(41)!;
        Assert.Equal(new ItemStack(ItemId.StoneHoe, 1), stone.Output);
        Assert.Equal(new[] { new ItemStack(ItemId.Stick, 1), new ItemStack(ItemId.Rock, 3), new ItemStack(ItemId.Fiber, 3) }, stone.Inputs);
        var fero = RecipeCatalog.Get(42)!;
        Assert.Equal(new ItemStack(ItemId.FeroHoe, 1), fero.Output);
        Assert.Equal(1.5, HostSim.CooldownFor(ItemId.StoneHoe), 3);
        Assert.Equal(1.2, HostSim.CooldownFor(ItemId.FeroHoe), 3);
        Assert.Equal(ToolKind.Hoe, ItemCatalog.ToolOf(ItemId.StoneHoe));
    }

    [Fact]
    public void AHoeTillsGrassOrDirtOnceACooldownAndDiggingItGivesDirt()
    {
        var host = NewHost();
        var inv = host.InventoryOf(HostSim.HostId)!;
        inv.Add(ItemId.StoneHoe);
        inv.Add(ItemId.SimpleShovel);
        var (sq, sr) = host.World.SpawnTile;
        int A(int q, int r)
        {
            int lv = host.World.ColumnTop(q, r);
            if (host.World.Edits.BlockAt(q, r, lv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv));
            return lv - 1;
        }
        int g = A(sq + 1, sr), d = A(sq, sr + 1);
        host.ApplyEdit(new EditOp(EditKind.FillGround, sq, sr + 1, Data: (byte)TileKind.Dirt, Level: d));
        Assert.True(host.World.CellKind(sq + 1, sr, g).IsGrass());

        host.Now = 10;
        host.UseAt(HostSim.HostId, ItemId.StoneHoe, new Pick(sq + 1, sr, g));
        Assert.Equal(TileKind.TilledSoil, host.World.CellKind(sq + 1, sr, g));
        // Too soon after: the dirt waits.
        host.Now = 10.5;
        host.UseAt(HostSim.HostId, ItemId.StoneHoe, new Pick(sq, sr + 1, d));
        Assert.Equal(TileKind.Dirt, host.World.CellKind(sq, sr + 1, d));
        host.Now = 11.6;
        host.UseAt(HostSim.HostId, ItemId.StoneHoe, new Pick(sq, sr + 1, d));
        Assert.Equal(TileKind.TilledSoil, host.World.CellKind(sq, sr + 1, d));

        // Stone doesn't till; tilled soil isn't dirt, so grass doesn't spread over it.
        Assert.False(ItemUse.CanTill(host.World, new Pick(sq + 1, sr, g - 10)));
        Assert.Equal(ItemId.DirtBlock, ItemCatalog.ItemFor(TileKind.TilledSoil));
        Assert.True(TileKind.TilledSoil.IsSoil());
        for (int i = 0; i < SimConfig.SoilHits; i++)
        {
            host.Now += 1;
            host.UseAt(HostSim.HostId, ItemId.SimpleShovel, new Pick(sq + 1, sr, g));
        }
        Assert.Equal(TileKind.Sky, host.World.CellKind(sq + 1, sr, g));
        Assert.Contains(host.World.Drops.All, drop => drop.Item == ItemId.DirtBlock);
    }
}
