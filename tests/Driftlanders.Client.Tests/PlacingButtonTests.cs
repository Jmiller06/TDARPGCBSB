using System.Collections.Generic;
using System.Linq;
using Driftlanders.Client;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Everything that is put down goes down with the right button, and only that (Miller, 0.5.2).</summary>
public class PlacingButtonTests
{
    static readonly DriftGame.PlayInput Left = new(false, false, ClickPressed: true, ClickHeld: true, RightPressed: false, RightHeld: false);
    static readonly DriftGame.PlayInput Right = new(false, false, ClickPressed: false, ClickHeld: false, RightPressed: true, RightHeld: true);

    public static IEnumerable<object[]> Placeables => ItemCatalog.All.Where(i => i.IsPlaceable).Select(i => new object[] { i.Id });

    [Theory]
    [MemberData(nameof(Placeables))]
    public void RightPlacesAndLeftDoesNot(ItemId item)
    {
        Assert.True(Right.For(item) is { ClickPressed: true, ClickHeld: true, RightPressed: false, RightHeld: false });
        Assert.True(Left.For(item) is { ClickPressed: false, ClickHeld: false, RightPressed: true, RightHeld: true });
    }

    [Fact]
    public void WallsDoorsFloorsStairsAndSeedsAreAllPlaceable()
    {
        foreach (var item in new[] { ItemId.OakWall, ItemId.StoneWall, ItemId.WoodWindowFrame, ItemId.OakDoor, ItemId.OakFloor, ItemId.OakWallStairs, ItemId.OakAcorn, ItemId.OakLog, ItemId.Torch })
            Assert.True(ItemCatalog.Get(item).IsPlaceable, item.ToString());
        Assert.All(ItemCatalog.All.Where(i => i.Places != BlockKind.None || i.Fills != TileKind.Sky), i => Assert.True(i.IsPlaceable));
    }

    [Fact]
    public void ToolsAndEmptyHandsKeepTheLeftButton()
    {
        foreach (var item in new[] { ItemId.None, ItemId.DriftersHatchet, ItemId.GrubRoot }) Assert.Equal(Left, Left.For(item));
    }
}
