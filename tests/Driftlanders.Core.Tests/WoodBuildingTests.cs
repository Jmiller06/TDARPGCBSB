using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Maple and pine counterparts of every oak building piece (Miller, 0.4.4).</summary>
public class WoodBuildingTests
{
    static readonly string[] Pieces = { "Planks", "Wall", "Platform", "Door", "Fence", "Post", "FenceGate", "Floor", "FloorA", "Stairs", "WallStairs", "RailStairs" };

    [Theory]
    [InlineData("Maple", 91)]
    [InlineData("Pine", 103)]
    public void EveryOakBuildingPieceHasOneInThisWoodWithARecipe(string wood, int first)
    {
        for (int i = 0; i < Pieces.Length; i++)
        {
            var id = Enum.Parse<ItemId>(wood + Pieces[i]);
            Assert.Equal(first + i, (int)id);   // saved and sent: fixed
            Assert.True(ItemCatalog.Exists(id));
            Assert.StartsWith(Pieces[i] == "RailStairs" ? "Railed " + wood : wood, ItemCatalog.Get(id).Name);
            Assert.Contains(RecipeCatalog.All, r => r.Output.Id == id);
            // Nothing of this wood is made from another wood.
            foreach (var r in RecipeCatalog.All.Where(r => r.Output.Id == id))
                Assert.DoesNotContain(r.Inputs, s => s.Id.ToString().StartsWith("Oak") || s.Id.ToString().StartsWith(wood == "Maple" ? "Pine" : "Maple"));
        }
        // The same amounts as oak: a recipe for recipe match.
        int Count(string w) => RecipeCatalog.All.Count(r => Pieces.Any(p => r.Output.Id.ToString() == w + p));
        Assert.Equal(Count("Oak"), Count(wood));
    }

    [Fact]
    public void TheNumbersAreFixed()
    {
        Assert.Equal(new[] { 118, 119, 120, 121, 128, 129, 136 }, new[] { BlockKind.MaplePlatform, BlockKind.MaplePlatformLow, BlockKind.MaplePost, BlockKind.MapleStairs0, BlockKind.MapleStairs7, BlockKind.MapleRailStairs0, BlockKind.MapleRailStairs7 }.Select(k => (int)k));
        Assert.Equal(new[] { 137, 138, 139, 140, 147, 148, 155 }, new[] { BlockKind.PinePlatform, BlockKind.PinePlatformLow, BlockKind.PinePost, BlockKind.PineStairs0, BlockKind.PineStairs7, BlockKind.PineRailStairs0, BlockKind.PineRailStairs7 }.Select(k => (int)k));
        Assert.Equal(new[] { 5, 6, 7, 8 }, new[] { WallKind.MapleWall, WallKind.MapleFence, WallKind.PineWall, WallKind.PineFence }.Select(k => (int)k));
        Assert.Equal(new[] { 2, 3, 4, 5 }, new[] { DoorKind.MapleDoor, DoorKind.MapleFenceGate, DoorKind.PineDoor, DoorKind.PineFenceGate }.Select(k => (int)k));
        Assert.Equal(new[] { 0, 1, 2 }, new[] { (int)Wood.Oak, (int)Wood.Maple, (int)Wood.Pine });
    }

    [Fact]
    public void EachPieceKnowsItsWoodAndAHatchetTakesItBack()
    {
        foreach (var (wood, made) in new[] { (Wood.Maple, BuildMaterial.Maple), (Wood.Pine, BuildMaterial.Pine) })
        {
            Assert.Equal(ToolKind.Axe, made.TakenWith);
            Assert.Equal(HitSound.Wood, made.Sound);
            Assert.Same(made, BuildMaterial.Of(wood));
            string w = wood.ToString();
            foreach (var kind in Enum.GetValues<BlockKind>().Where(k => k.ToString().StartsWith(w)))
                Assert.Same(made, kind.Material());
            foreach (var kind in Enum.GetValues<WallKind>().Where(k => k.ToString().StartsWith(w)))
            {
                Assert.Same(made, kind.Material());
                Assert.Equal(kind.ToString().EndsWith("Fence"), kind.IsFence());
                Assert.Equal(kind.IsFence(), kind.LetsLightThrough());
                Assert.Equal(Enum.Parse<ItemId>(kind.ToString()), ItemUse.WallItem(kind));
            }
            foreach (var kind in Enum.GetValues<DoorKind>().Where(k => k.ToString().StartsWith(w)))
            {
                Assert.Equal(wood, kind.Wood());
                Assert.Equal(kind.ToString().EndsWith("Gate"), kind.IsGate());
                Assert.Equal(Enum.Parse<ItemId>(kind.ToString()), ItemUse.DoorItem(kind));
            }
            Assert.True(BlockKindExtensions.Stairs(Enum.Parse<BlockKind>(w + "Stairs3"), 6).ToString() == w + "Stairs6");
            Assert.True(Enum.Parse<BlockKind>(w + "RailStairs2").IsRailedStairs());
            Assert.True(Enum.Parse<BlockKind>(w + "PlatformLow").IsLowPlatform());
        }
        Assert.Equal(Wood.Oak, DoorKind.OakFenceGate.Wood());
        Assert.True(DoorKind.OakFenceGate.IsGate() && !DoorKind.OakDoor.IsGate());
    }

    [Fact]
    public void WoodIsKeptWithTheWorldAndComesBackAsItsOwnItems()
    {
        var world = new IslandWorld(3);
        var (q, r) = world.SpawnTile;
        int lv = world.NaturalHeight(q, r);
        var e = world.Edits;
        e.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(WorldEdits.WallData(0) | (int)WallKind.MapleWall << 2), Level: lv));
        e.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: (byte)(WorldEdits.WallData(1) | (int)WallKind.PineFence << 2), Level: lv));
        e.Apply(new EditOp(EditKind.PlaceWallStairs, q, r, Data: (byte)(0 | 4 | (int)Wood.Maple << 4), Level: lv));
        var door = new Door(q + 3, r, 0, lv, true, 0, DoorKind.PineFenceGate);
        e.Apply(new EditOp(EditKind.PlaceDoor, door.Q, door.R, Data: door.PlaceData, Level: lv));
        // One tile of floor in three makes: oak, maple and pine pieces side by side, and a tile of maple triangles.
        e.Apply(new EditOp(EditKind.PlaceFloor, q - 2, r, Peer: WorldEdits.FloorPeer(BuildMaterial.Oak, FloorShape.Kite), Data: 0b000011, Level: lv));
        e.Apply(new EditOp(EditKind.PlaceFloor, q - 2, r, Peer: WorldEdits.FloorPeer(BuildMaterial.Maple, FloorShape.Kite), Data: 0b001100, Level: lv));
        e.Apply(new EditOp(EditKind.PlaceFloor, q - 2, r, Peer: WorldEdits.FloorPeer(BuildMaterial.Pine, FloorShape.Kite), Data: 0b110000, Level: lv));
        e.Apply(new EditOp(EditKind.PlaceFloor, q - 3, r, Peer: WorldEdits.FloorPeer(BuildMaterial.Maple, FloorShape.Triangle), Data: WorldEdits.WholeFloor, Level: lv));
        e.Apply(new EditOp(EditKind.PlaceBlock, q, r + 3, Data: (byte)BlockKind.MapleRailStairs6, Level: lv));

        void Check(WorldEdits w)
        {
            Assert.Equal(WallKind.MapleWall, w.WallKindAt(q, r, 0, lv));
            Assert.Equal(WallKind.PineFence, w.WallKindAt(q, r, 1, lv));
            Assert.Equal(Wood.Maple, w.WallStairAt(q, r, 0, lv)!.Value.Wood);
            Assert.Contains(w.Doors, d => d.Kind == DoorKind.PineFenceGate && d.HingeFar && d.Q == door.Q);
            Assert.Equal(0b000011, w.BoardsOf(q - 2, r, lv, BuildMaterial.Oak));
            Assert.Equal(0b001100, w.BoardsOf(q - 2, r, lv, BuildMaterial.Maple));
            Assert.Equal(0b110000, w.BoardsOf(q - 2, r, lv, BuildMaterial.Pine));
            Assert.Same(BuildMaterial.Pine, w.BoardMaterial(q - 2, r, lv, 5));
            Assert.Equal(WorldEdits.WholeFloor, w.BoardsTakenWith(q - 2, r, lv, ToolKind.Axe));
            Assert.Equal(0, w.BoardsTakenWith(q - 2, r, lv, ToolKind.Pickaxe));
            Assert.Equal(FloorShape.Triangle, w.ShapeAt(q - 3, r, lv));
            Assert.Equal(WorldEdits.WholeFloor, w.MapleBoardsAt(q - 3, r, lv));
            Assert.Equal(BlockKind.MapleRailStairs6, w.BlockAt(q, r + 3, lv));
        }
        Check(e);
        // A save, or what a late joiner is sent.
        var later = new IslandWorld(3);
        foreach (var op in EditOp.DecodeList(EditOp.EncodeList(e.ToOps()))!) later.Edits.Apply(op);
        Check(later.Edits);

        // Taken up, each piece drops as the floor item of its own wood and shape.
        var edits = new List<EditOp>();
        var s = PlayerState.SpawnAt(Hex.Center(q, r).X, Hex.Center(q, r).Y);
        s.Z = lv;
        var inv = TestKit.Starter();
        Assert.Equal(UseOutcome.TookBlock, ItemUse.TakeFloorPiece(world, s, inv, ItemId.SimpleAxe, q - 2, r, lv, 2, edits).Outcome);
        Assert.Equal(UseOutcome.TookBlock, ItemUse.TakeFloorPiece(world, s, inv, ItemId.SimpleAxe, q - 3, r, lv, 0, edits).Outcome);
        Assert.Single(world.Drops.All, d => d.Item == ItemId.MapleFloor);
        Assert.Single(world.Drops.All, d => d.Item == ItemId.MapleFloorA);
        // What is left keeps what it is made of.
        Assert.Equal(0b001000, e.BoardsOf(q - 2, r, lv, BuildMaterial.Maple));
        Assert.Equal(0b110000, e.BoardsOf(q - 2, r, lv, BuildMaterial.Pine));
        Assert.Equal(0b000011, e.BoardsOf(q - 2, r, lv, BuildMaterial.Oak));
    }
}
