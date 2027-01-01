using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Marble (Miller, 0.3.3): found in Rocky islands, with a marble twin of every stone recipe but Rocks.</summary>
public class MarbleTests
{
    static ItemId MarbleOf(ItemId stone) => System.Enum.Parse<ItemId>(stone.ToString().Replace("Stone", "Marble"));

    [Fact]
    public void EveryStonePieceRecipeHasAMarbleTwin()
    {
        var pieces = new[] { ItemId.StonePillar, ItemId.StoneBrick, ItemId.StonePlatform, ItemId.StoneFloor, ItemId.StoneWall, ItemId.StoneStairs, ItemId.StoneRailStairs };
        foreach (var piece in pieces)
        {
            var stone = RecipeCatalog.Making(piece).ToList();
            var marble = RecipeCatalog.Making(MarbleOf(piece)).ToList();
            Assert.Equal(stone.Count, marble.Count);
            for (int i = 0; i < stone.Count; i++)
            {
                Assert.Equal(stone[i].Station, marble[i].Station);
                Assert.Equal(stone[i].Output.Count, marble[i].Output.Count);
                Assert.Equal(stone[i].Inputs.Select(x => (x.Id.ToString().Replace("Stone", "Marble"), x.Count)), marble[i].Inputs.Select(x => (x.Id.ToString(), x.Count)));
            }
        }
        Assert.Equal(new ItemStack(ItemId.MarblePillar, 4), RecipeCatalog.Making(ItemId.MarblePillar).Single().Output);
        Assert.Equal(ItemId.MarbleBlock, RecipeCatalog.Making(ItemId.MarblePillar).Single().Inputs.Single().Id);
        // No marble rocks.
        Assert.DoesNotContain(System.Enum.GetNames<ItemId>(), n => n == "MarbleRock");
    }

    [Fact]
    public void DugMarbleIsAMarbleBlockAPickaxeDigs()
    {
        Assert.Equal(ItemId.MarbleBlock, ItemCatalog.ItemFor(TileKind.Marble));
        Assert.True(TileKind.Marble.IsRock());
        Assert.Equal(TileKind.Marble, ((GroundItem)ItemCatalog.Get(ItemId.MarbleBlock)).Fills);
    }

    [Fact]
    public void MarbleFloorIsLaidKeptAndTakenUpAsMarble()
    {
        var world = new IslandWorld(7);
        var (q, r) = world.SpawnTile;
        var (cx, cy) = Hex.Center(q, r);
        var s = PlayerState.SpawnAt(cx, cy);
        int top = world.ColumnTop(q, r);
        s.Z = top;
        var inv = new Inventory();
        inv.Add(ItemId.MarbleFloor, 3);
        inv.Add(ItemId.OakFloor, 3);
        var edits = new List<EditOp>();
        for (int k = 0; k < 3; k++) Assert.Equal(UseOutcome.Placed, ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, k, edits, ItemId.MarbleFloor).Outcome);
        for (int k = 3; k < 6; k++) ItemUse.PlaceFloorPiece(world, s, inv, q + 1, r, top, k, edits, ItemId.OakFloor);
        Assert.Equal(0b000111, world.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Marble));
        Assert.Equal(BuildMaterial.Marble, world.Edits.BoardMaterial(q + 1, r, top, 1));
        Assert.Equal(BuildMaterial.Oak, world.Edits.BoardMaterial(q + 1, r, top, 4));
        // Saved and loaded, it is the same.
        var copy = new IslandWorld(7);
        foreach (var op in world.Edits.ToOps()) copy.Edits.Apply(op);
        Assert.Equal(0b000111, copy.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Marble));
        Assert.Equal(0, copy.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Stone));
        // A pickaxe takes one marble piece up as Marble Floor; the oak stays.
        inv.Add(ItemId.SimplePickaxe);
        Assert.Equal("Needs a hatchet or axe.", ItemUse.TakeFloorPieceProblem(world, s, inv, ItemId.SimplePickaxe, q + 1, r, top, 4));
        Assert.Equal(UseOutcome.TookBlock, ItemUse.TakeFloorPiece(world, s, inv, ItemId.SimplePickaxe, q + 1, r, top, 1, edits).Outcome);
        Assert.Equal(1, world.Drops.All.Where(d => d.Item == ItemId.MarbleFloor).Sum(d => d.Count));
        Assert.Equal(0b000101, world.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Marble));
        Assert.Equal(0b111000, world.Edits.BoardsOf(q + 1, r, top, BuildMaterial.Oak));
    }

    [Fact]
    public void MarbleBuildsLikeStoneAndAPickaxeTakesItBack()
    {
        Assert.True(BlockKind.MarblePillar.IsSolid());
        Assert.True(BlockKind.MarblePillar.IsStone());
        Assert.True(BlockKind.MarbleStairs3.IsStairs());
        Assert.True(BlockKind.MarbleRailStairs7.IsRailedStairs());
        Assert.True(BlockKind.MarblePlatform.IsPlatform());
        Assert.Equal(BuildMaterial.Marble, WallKind.MarbleWall.Material());
        Assert.True(WallKind.MarbleWall.IsStone());
        Assert.Equal(ItemId.MarbleWall, ItemUse.WallItem(WallKind.MarbleWall));
        Assert.Equal(ToolKind.Pickaxe, BuildMaterial.Marble.TakenWith);
    }
}
