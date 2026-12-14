using System;
using System.Linq;
using Driftlanders.Core;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class CatalogTests
{
    sealed record Thing(int Id, string Name);

    [Fact]
    public void FindsByKeyAndKeepsTheOrderWritten()
    {
        var c = new Catalog<int, Thing>(t => t.Id, new Thing(3, "c"), new Thing(1, "a"), new Thing(2, "b"));
        Assert.Equal("a", c.Get(1).Name);
        Assert.Null(c.Find(9));
        Assert.True(c.Has(2));
        Assert.False(c.Has(9));
        Assert.Equal(new[] { 3, 1, 2 }, c.All.Select(t => t.Id));
        Assert.Equal(3, c.Count);
    }

    [Fact]
    public void AKeyListedTwiceIsRefused() =>
        Assert.Throws<ArgumentException>(() => new Catalog<int, Thing>(t => t.Id, new Thing(1, "a"), new Thing(1, "b")));

    [Fact]
    public void TheGameCatalogsCoverTheirEnums()
    {
        foreach (var id in Enum.GetValues<ItemId>()) if (id != ItemId.None) Assert.True(ItemCatalog.Exists(id), id.ToString());
        foreach (var kind in Enum.GetValues<BlockKind>()) if (kind != BlockKind.None) Assert.NotNull(BlockCatalog.Find(kind));
        Assert.Equal(RecipeCatalog.All.Count, RecipeCatalog.All.Select(r => r.Id).Distinct().Count());
        for (int i = 0; i < RecipeCatalog.All.Count; i++) Assert.Equal(i + 1, RecipeCatalog.All[i].Id);   // book order is id order
    }
}
