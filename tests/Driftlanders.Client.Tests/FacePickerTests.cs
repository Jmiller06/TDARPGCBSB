using System.Linq;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Driftlanders.Client;
using Microsoft.Xna.Framework;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>What the mouse points at, worked out without a window.</summary>
public class FacePickerTests
{
    static (IslandWorld World, FacePicker Picker) Make()
    {
        var world = new IslandWorld(42);
        var tiles = new TerrainCache(world);
        var picker = new FacePicker(world, tiles, new UndergroundView(world, tiles), (c, level, kind) => new Rectangle((int)c.X - 4, (int)(c.Y - level * Art.LevelPx) - 6, 8, 6));
        return (world, picker);
    }

    static (int Q, int R)[] Around(int q, int r) =>
        (from dq in Enumerable.Range(-3, 7) from dr in Enumerable.Range(-3, 7) select (q + dq, r + dr)).ToArray();

    /// <summary>The middle of the top of the ground in a hex, where it is drawn.</summary>
    static Vector2 TopCentre(IslandWorld world, int q, int r) => Iso.HexCenter(q, r) - new Vector2(0, world.ColumnTop(q, r) * Art.LevelPx);

    [Fact]
    public void PointingAtTheMiddleOfAHexPicksTheTopOfItsGround()
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        var pick = picker.PickFace(TopCentre(world, q, r), Around(q, r), _ => true);
        Assert.Equal(new Pick(q, r, world.ColumnTop(q, r) - 1), pick);
    }

    [Fact]
    public void ABlockInFrontIsPickedBeforeTheGroundBehindIt()
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakBeam, Level: top));

        // The middle of the beam's top, one level up from the ground.
        var pick = picker.PickFace(TopCentre(world, q, r), Around(q, r), _ => true);
        Assert.NotNull(pick);
        Assert.Equal((q, r, top), (pick!.Value.Q, pick.Value.R, pick.Value.Level));
        Assert.True(pick.Value.IsTop);
    }

    [Theory]
    [InlineData(BlockKind.OakBeam)]
    [InlineData(BlockKind.OakLog)]
    [InlineData(BlockKind.OakPost)]
    [InlineData(BlockKind.MapleBeam)]
    [InlineData(BlockKind.MapleLog)]
    [InlineData(BlockKind.PineBeam)]
    [InlineData(BlockKind.PineLog)]
    public void TheGroundShowingRoundAStandingBlockIsPickedAsThatGround(BlockKind kind)
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        var ground = TopCentre(world, q, r);
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: top));
        // Beside the block's foot, left and right, and in front of it: the tile's own surface.
        foreach (var off in new[] { new Vector2(-13, 0), new Vector2(13, 0), new Vector2(0, 7), new Vector2(-11, 3) })
            Assert.Equal(new Pick(q, r, top - 1), picker.PickFace(ground + off, Around(q, r), _ => true));
        // Up behind the block's top its far sides can still be pointed at, to build or hang a torch there.
        var behind = picker.PickFace(ground + new Vector2(0, -Art.LevelPx - Art.LogH / 2f - 2), Around(q, r), p => (p.Q, p.R) == (q, r));
        Assert.Equal((q, r, top), (behind!.Value.Q, behind.Value.R, behind.Value.Level));
        Assert.False(behind.Value.IsTop);
    }

    [Fact]
    public void FacesTheCallerRefusesAreSkipped()
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        Assert.Null(picker.PickFace(TopCentre(world, q, r), Around(q, r), _ => false));
        var other = picker.PickFace(TopCentre(world, q, r), Around(q, r), p => (p.Q, p.R) != (q, r));
        Assert.True(other == null || (other.Value.Q, other.Value.R) != (q, r));
    }

    [Fact]
    public void AWallIsOnlyOfferedWhenAskedFor()
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        int top = world.ColumnTop(q, r);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, q, r, Data: 0, Level: top));
        // Part way along the wall and half way up it.
        var at = Iso.HexCenter(q, r) + new Vector2(Art.WallRun / 2f, Art.WallRise / 2f - top * Art.LevelPx - Art.WallTexH / 2f);

        Assert.False(picker.PickFace(at, Around(q, r), _ => true)?.IsWall ?? false);
        var wall = picker.PickFace(at, Around(q, r), _ => true, pickWalls: true);
        Assert.True(wall?.IsWall);
        Assert.Equal((q, r, top, 0), (wall!.Value.Q, wall.Value.R, wall.Value.Level, wall.Value.WallDir));
    }

    /// <summary>Miller, 0.4.4: the planks show which side of a platform is selected, the northern ones as much as the others.</summary>
    [Theory]
    [InlineData(BlockKind.OakPlatform)]
    [InlineData(BlockKind.OakPlatformLow)]
    [InlineData(BlockKind.StonePlatform)]
    public void EachOuterPlankOfAPlatformIsTheSideItLiesAlong(BlockKind kind)
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        int level = world.ColumnTop(q, r) + 3;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        var deck = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx + (kind.IsLowPlatform() ? Art.PlatformThick : 0));

        Assert.Equal(new Pick(q, r, level, Pick.Floor), picker.PickFace(deck, Around(q, r), _ => true));
        for (sbyte side = 0; side < 6; side++)
        {
            // The middle of the plank: three quarters of the way out to the edge shared with that neighbour.
            var (dq, dr) = Hex.Neighbors[side];
            var toEdge = (Iso.HexCenter(q + dq, r + dr) - Iso.HexCenter(q, r)) / 2f;
            var pick = picker.PickFace(deck + toEdge * 0.75f, Around(q, r), _ => true);
            Assert.Equal(new Pick(q, r, level, side), pick);

            // A platform put there goes on in that direction at the same height.
            bool high = !kind.IsLowPlatform();
            Assert.Equal((q + dq, r + dr, level, high), ItemUse.PlatformCell(world, pick!.Value with { High = high }));
        }
        // The thickness of the boards under the front rim is the front side.
        Assert.Equal(new Pick(q, r, level, (sbyte)Hex.South), picker.PickFace(deck + new Vector2(0, Iso.HexH / 2f + 2), Around(q, r), _ => true));
    }

    [Fact]
    public void TheEmptySpaceUnderAHighPlatformIsStillItsFrontSide()
    {
        var (world, picker) = Make();
        var (q, r) = world.SpawnTile;
        int level = world.ColumnTop(q, r) + 3;
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.OakPlatform, Level: level));
        var deck = Iso.HexCenter(q, r) - new Vector2(0, level * Art.LevelPx);
        var pick = picker.PlatformSpacePick(deck + new Vector2(0, Iso.HexH / 2f + 9), Around(q, r), _ => true);
        Assert.Equal(new Pick(q, r, level, (sbyte)Hex.South), pick);
        Assert.False(picker.OnTopHalf(deck + new Vector2(0, Iso.HexH / 2f + 9), pick!.Value));
        // Its planks are not part of the empty space: they are picked as planks.
        Assert.Null(picker.PlatformSpacePick(deck, Around(q, r), _ => true));
    }
}
