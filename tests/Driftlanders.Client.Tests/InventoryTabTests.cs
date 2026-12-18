using System.Linq;
using Driftlanders.Client;
using Driftlanders.Core.Items;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>The inventory tabs (Miller, 0.3.3: Equipment, Consumables and Materials tabs, arrows to step through them).</summary>
public class InventoryTabTests
{
    static readonly string[] Kinds = { "Equipment", "Tools", "Materials", "Consumables", "Building", "Seeds", "Furniture" };

    [Fact]
    public void Every_item_is_under_exactly_one_kind_of_tab()
    {
        foreach (var item in ItemCatalog.All)
            Assert.True(Kinds.Count(k => ItemListPanel.FilterLists(k, item.Id)) == 1, $"{item.Name}: {string.Join(", ", Kinds.Where(k => ItemListPanel.FilterLists(k, item.Id)))}");
    }

    [Fact]
    public void Gear_food_and_raw_materials_have_their_own_tabs()
    {
        Assert.True(ItemListPanel.FilterLists("Equipment", ItemId.SurvivorBoots));
        Assert.False(ItemListPanel.FilterLists("Tools", ItemId.GrablinFurCloak));
        Assert.True(ItemListPanel.FilterLists("Consumables", ItemId.RawSpam));
        Assert.True(ItemListPanel.FilterLists("Materials", ItemId.GrablinFur));
        Assert.False(ItemListPanel.FilterLists("Materials", ItemId.RawSpam));
        Assert.False(ItemListPanel.FilterLists("Materials", ItemId.OakWall));
        Assert.True(ItemListPanel.FilterLists("Building", ItemId.OakWall));
        Assert.Equal(new[] { "Craftable", "All" }, ItemListPanel.FilterLabels.Take(2));
    }
}
