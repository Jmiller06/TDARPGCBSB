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
}
