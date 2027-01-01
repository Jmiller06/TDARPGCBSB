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

    [Fact]
    public void Favorites_lead_the_list_by_name_whether_you_have_any_or_not()
    {
        var rows = new System.Collections.Generic.List<ItemStack>
        {
            new(ItemId.Torch, 0), new(ItemId.OakLog, 5), new(ItemId.OakBeam, 0), new(ItemId.StoneWall, 2), new(ItemId.GrubRoot, 1), new(ItemId.OakAcorn, 0),
        };
        int n = ItemListPanel.Arrange(rows, new System.Collections.Generic.HashSet<ItemId> { ItemId.Torch, ItemId.StoneWall, ItemId.OakBeam, ItemId.Rock });
        Assert.Equal(3, n);   // a favorite that is not on this tab counts for nothing
        Assert.Equal(new[] { ItemId.OakBeam, ItemId.StoneWall, ItemId.Torch, ItemId.GrubRoot, ItemId.OakLog, ItemId.OakAcorn }, rows.Select(x => x.Id));
    }

    [Fact]
    public void Unobtainable_items_are_listed_only_to_who_holds_them()
    {
        var play = Inventory.Starter();
        Assert.True(ItemListPanel.Shows(play, ItemId.StoneWall));
        Assert.False(ItemListPanel.Shows(play, ItemId.Aetherite));
        Assert.False(ItemListPanel.Shows(play, ItemId.OathBrickWall));
        var kit = new Inventory();
        Driftlanders.Core.Canvas.CanvasKit.Fill(kit);
        Assert.All(ItemCatalog.All, i => Assert.True(ItemListPanel.Shows(kit, i.Id), i.Name));
    }
}
