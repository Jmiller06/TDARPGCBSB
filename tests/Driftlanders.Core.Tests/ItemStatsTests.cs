using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Xunit;

namespace Driftlanders.Core.Tests;

public class ItemStatsTests
{
    static string Of(ItemId item, TalentRanks talents = default) => string.Join(", ", ItemStats.Of(ItemCatalog.Get(item), talents));

    [Theory]
    [InlineData(ItemId.DriftersHatchet, "Damage 10, Speed 2.9/s")]
    [InlineData(ItemId.FeroAxe, "Damage 12, Speed 3.4/s")]
    [InlineData(ItemId.FeroPickaxe, "Damage 10, Speed 3.4/s")]
    [InlineData(ItemId.SimpleShovel, "Speed 2.9/s")]
    [InlineData(ItemId.StoneHoe, "Speed 0.7/s")]
    [InlineData(ItemId.FeroHoe, "Speed 0.8/s")]
    [InlineData(ItemId.LeatherTunic, "Armor 2")]
    [InlineData(ItemId.SurvivorBoots, "Armor 1, Move speed +5%")]
    [InlineData(ItemId.OakLog, "")]
    [InlineData(ItemId.Torch, "")]
    public void ToolsAndEquipmentSayTheirStats(ItemId item, string stats) => Assert.Equal(stats, Of(item));

    [Fact]
    public void TalentsShowAsWhatTheyAdd()
    {
        var t = new TalentRanks().With(Talent.MightOfArms, 5).With(Talent.HatchetSpecialist, 5).With(Talent.Handiness, 2);
        Assert.Equal("Damage 10 +5, Speed 2.9 +1.0/s", Of(ItemId.DriftersHatchet, t));
        Assert.Equal("Damage 8 +2, Speed 2.9 +0.2/s", Of(ItemId.SimplePickaxe, t));
        Assert.Equal("Armor 2", Of(ItemId.LeatherTunic, t));
    }
}
