using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Xunit;

namespace Driftlanders.Client.Tests;

public class ItemDetailTextTests
{
    [Fact]
    public void StatsAndDescriptionsFitAboveTheRecipes()
    {
        var all = new TalentRanks().With(Talent.MightOfArms, 5).With(Talent.HatchetSpecialist, 5).With(Talent.Handiness, 5);
        foreach (var item in ItemCatalog.All)
        {
            var stats = ItemStats.Of(item, all);
            if (stats.Count == 0) continue;
            int lines = UiPanel.Wrap(item.Description, ItemDetailPanel.TextW).Count(c => c == '\n') + 1;
            Assert.True(lines <= ItemDetailPanel.TextLines(true), $"{item.Name}: {lines} lines");
            string row = string.Join("  ", stats);
            Assert.True(row.Length * PixelFont.Advance <= ItemDetailPanel.TextW, row);
        }
    }
}
