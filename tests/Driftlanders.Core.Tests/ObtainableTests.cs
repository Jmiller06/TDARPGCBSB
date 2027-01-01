using System.Linq;
using Driftlanders.Core.Items;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>The inventory hides what can't be come by in play (Miller, 0.5.2).</summary>
public class ObtainableTests
{
    /// <summary>
    /// The whole list, so a new item fails here until it has a source (a recipe, or a line in Obtainable.Found) or is
    /// put down as a builder's own.
    /// </summary>
    [Fact]
    public void Only_the_builders_pieces_cannot_be_had_in_play()
    {
        var builders = new[]
        {
            ItemId.Aetherite, ItemId.AetheritePillar, ItemId.CosmiumPlatform, ItemId.CosmiumFloor, ItemId.CosmiumFloorA,
            ItemId.AetheriumBrazier, ItemId.AetherCrystal,
        }.Concat(Enumerable.Range((int)ItemId.OathPolishedBlock, ItemId.OathCobbleGround - ItemId.OathPolishedBlock + 1).Select(i => (ItemId)i));
        Assert.Equal(builders.OrderBy(i => i), ItemCatalog.All.Select(i => i.Id).Where(i => !Obtainable.Has(i)).OrderBy(i => i));
    }
}
