using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

public class CaveTests
{
    /// <summary>A player on the start island of seed 42, two hexes west of spawn, and the deep grass hex east of them.</summary>
    static (IslandWorld World, PlayerState S, int Q, int R) Setup()
    {
        var world = new IslandWorld(42);
        var (q, r) = world.SpawnTile;
        q -= 2;
        var (x, y) = Hex.Center(q, r);
        Assert.True(world.GroundBottom(q + 1, r) <= -6);
        return (world, PlayerState.SpawnAt(x, y), q + 1, r);
    }

    static void Cell(IslandWorld world, int q, int r, int level, TileKind kind = TileKind.Sky) =>
        world.Edits.Apply(kind == TileKind.Sky ? new EditOp(EditKind.DigGround, q, r, Level: level) : new EditOp(EditKind.FillGround, q, r, Data: (byte)kind, Level: level));

    static ItemId ToolFor(TileKind kind) => kind.IsSoil() ? ItemId.SimpleShovel : ItemId.SimplePickaxe;

    [Fact]
    public void YouCanDigACellOutFromUnderTheOnesAboveIt()
    {
        var (world, s, q, r) = Setup();
        var kind = world.CellKind(q, r, -2);
        var above = world.CellKind(q, r, -1);
        var inv = TestKit.Starter();
        var players = new[] { s };
        // Its south-west face, two cells down the side of the column.
        var pick = new Pick(q, r, -2, 4);
        Assert.True(ItemUse.WouldActAt(world, ToolFor(kind), s, pick, players));
        UseOutcome last = default;
        for (int i = 0; i < ItemUse.HitsToDig(kind); i++) last = ItemUse.UseAt(world, ToolFor(kind), s, inv, pick, 0, 1, players, new List<EditOp>()).Outcome;
        Assert.Equal(UseOutcome.Dug, last);

        Assert.False(world.IsSolid(q, r, -2));
        Assert.Equal(above, world.CellKind(q, r, -1));
        Assert.Equal(0, world.NaturalHeight(q, r));
        Assert.Contains(world.Drops.All, d => d.Item == ItemCatalog.ItemFor(kind));

        // The top still holds you; inside the hollow you stand on the cell below it and bump the one above.
        var (cx, cy) = Hex.Center(q, r);
        Assert.Equal(0, world.FloorBelowAtPixel(cx, cy, 0f));
        Assert.Equal(-2, world.FloorBelowAtPixel(cx, cy, -1.5f));
        Assert.True(world.SolidOverAtPixel(cx, cy, -1, SimConfig.BodyRadius));
        Assert.False(world.BodyBlockedAtPixel(cx, cy, -2f, SimConfig.BodyRadius, 0.9f, 0f));
        Assert.True(world.BodyBlockedAtPixel(cx, cy, -2f, SimConfig.BodyRadius, SimConfig.BodyHeight, 0f));

        var back = WorldSave.Decode(WorldSave.Capture(world, new DayNightClock()).Encode())!.Restore(new DayNightClock());
        for (int level = -4; level <= 0; level++) Assert.Equal(world.CellKind(q, r, level), back.CellKind(q, r, level));
    }

    [Fact]
    public void GroundBlocksGoAgainstAnyFace()
    {
        var (world, s, q, r) = Setup();
        var inv = TestKit.Starter();
        inv.Add(ItemId.DirtBlock, 2);
        var players = new[] { s };
        var edits = new List<EditOp>();
        // One on top of the hex in front, then one against that one's east side: out over the next hex.
        Assert.Equal(UseOutcome.Filled, ItemUse.UseAt(world, ItemId.DirtBlock, s, inv, new Pick(q, r, -1), 0, 1, players, edits).Outcome);
        Assert.Equal(UseOutcome.Filled, ItemUse.UseAt(world, ItemId.DirtBlock, s, inv, new Pick(q, r, 0, 0), 0, 1, players, edits).Outcome);
        Assert.Equal(TileKind.Dirt, world.CellKind(q + 1, r, 0));
        Assert.Equal(1, world.NaturalHeight(q + 1, r));
        Assert.Equal(0, inv.Count(ItemId.DirtBlock));
    }

    [Fact]
    public void GravelFallsWhenWhatHoldsItGoes()
    {
        var (world, _, q, r) = Setup();
        Cell(world, q, r, 0, TileKind.Gravel);
        Cell(world, q, r, 1, TileKind.Gravel);
        var edits = new List<EditOp>();
        Assert.Empty(GravelFall.Settle(world, q, r, edits));

        // Hollow out two cells under the cell it sits on, then take that cell.
        Cell(world, q, r, -2);
        Cell(world, q, r, -3);
        Assert.Empty(GravelFall.Settle(world, q, r, edits));
        Cell(world, q, r, -1);
        var fall = Assert.Single(GravelFall.Settle(world, q, r, edits));
        Assert.Equal(new GravelFall.Fall(q, r, 0, -3, 2), fall);
        Assert.Equal(TileKind.Gravel, world.CellKind(q, r, -3));
        Assert.Equal(TileKind.Gravel, world.CellKind(q, r, -2));
        Assert.Equal(-1, world.NaturalHeight(q, r));

        // A late joiner replaying the edits ends up with the same column.
        var other = new IslandWorld(42);
        foreach (var op in world.Edits.ToOps()) other.Edits.Apply(op);
        for (int level = -5; level <= 2; level++) Assert.Equal(world.CellKind(q, r, level), other.CellKind(q, r, level));

        // Over open sky there's nothing to land on: it's gone.
        int sq = q + 500, sr = r;
        Assert.False(world.IsGround(sq, sr));
        Cell(world, sq, sr, 0, TileKind.Gravel);
        Assert.Null(Assert.Single(GravelFall.Settle(world, sq, sr, edits)).To);
        Assert.Equal(IslandWorld.NoGround, world.NaturalHeight(sq, sr));
    }

    /// <summary>The player at the bottom of a three-deep shaft, with a stone plug two cells over their feet holding two gravel.</summary>
    static (IslandWorld World, PlayerState S, int Q, int R) UnderGravel()
    {
        var (world, s, _, _) = Setup();
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        for (int level = -1; level >= -3; level--) Cell(world, q, r, level);
        Cell(world, q, r, -1, TileKind.Stone);
        Cell(world, q, r, 0, TileKind.Gravel);
        Cell(world, q, r, 1, TileKind.Gravel);
        s.Z = -3;
        Assert.Null(GravelFall.BuriedCell(world, s));
        return (world, s, q, r);
    }

    [Fact]
    public void GravelLandingOnYouHurtsPerCellAndKnocksYouIntoTheNextSpace()
    {
        var (world, s, q, r) = UnderGravel();
        // Room beside us, to the east.
        Cell(world, q + 1, r, -3);
        Cell(world, q + 1, r, -2);
        Cell(world, q, r, -1);
        var fall = Assert.Single(GravelFall.Settle(world, q, r, new List<EditOp>()));
        Assert.True(GravelFall.Hit(world, ref s, fall));
        Assert.Equal(SimConfig.MaxHealth - 20, s.Health);
        Assert.Equal((q + 1, r), Hex.FromPixel(s.X, s.Y));
        Assert.Null(GravelFall.BuriedCell(world, s));
        for (int i = 0; i < 10; i++) PlayerSim.Step(ref s, new InputFrame(i, 0, 0), world);
        Assert.Equal(-3f, s.Z);

        // Someone standing clear of the column isn't touched.
        var bystander = s;
        Assert.False(GravelFall.Hit(world, ref bystander, fall));
    }

    [Fact]
    public void WithNowhereToGoYouAreBuriedSuffocateAndDigOutWithAShovel()
    {
        var (world, s, q, r) = UnderGravel();
        Cell(world, q, r, -1);
        var fall = Assert.Single(GravelFall.Settle(world, q, r, new List<EditOp>()));
        Assert.True(GravelFall.Hit(world, ref s, fall));
        Assert.Equal(80, s.Health);
        Assert.Equal((q, r, -3), GravelFall.BuriedCell(world, s));

        // Stuck fast, and losing 10 a second.
        float x = s.X, air = 0;
        for (int i = 0; i < SimConfig.TicksPerSecond * 2 + 1; i++)
        {
            PlayerSim.Step(ref s, new InputFrame(i, 1, 0, Jump: true), world);
            GravelFall.Suffocate(world, ref s, ref air, SimConfig.TickSeconds);
        }
        Assert.Equal(x, s.X);
        Assert.Equal(-3f, s.Z);
        Assert.Equal(60, s.Health);

        // The shovel goes for the gravel round your feet, whatever you point at. The pickaxe can't.
        var inv = TestKit.Starter();
        var edits = new List<EditOp>();
        Assert.Null(ItemUse.FacingDigCell(world, ItemId.SimplePickaxe, s));
        Assert.Equal((q, r, -3), ItemUse.FacingDigCell(world, ItemId.SimpleShovel, s));
        var elsewhere = new Pick(q + 2, r, -1);
        Assert.True(ItemUse.WouldActAt(world, ItemId.SimpleShovel, s, elsewhere, new[] { s }));
        for (int i = 0; i < SimConfig.SoilHits; i++) ItemUse.UseAt(world, ItemId.SimpleShovel, s, inv, elsewhere, 0, 1, new[] { s }, edits);
        Assert.False(world.GroundAt(q, r, -3));

        // The one above drops into its place: no new hurt, still buried. Dig again and you're out.
        fall = Assert.Single(GravelFall.Settle(world, q, r, edits));
        GravelFall.Hit(world, ref s, fall);
        Assert.Equal(60, s.Health);
        Assert.NotNull(GravelFall.BuriedCell(world, s));
        for (int i = 0; i < SimConfig.SoilHits; i++) ItemUse.Use(world, ItemId.SimpleShovel, s, inv, 0, 1, edits);
        Assert.Empty(GravelFall.Settle(world, q, r, edits));
        Assert.Null(GravelFall.BuriedCell(world, s));
        air = 0.9f;
        Assert.False(GravelFall.Suffocate(world, ref s, ref air, SimConfig.TickSeconds));
        Assert.Equal(0f, air);
    }

    [Fact]
    public void SuffocatingToNothingKillsYouAndYouRespawnAtTheStart()
    {
        var (world, s, q, r) = UnderGravel();
        Cell(world, q, r, -1);
        GravelFall.Hit(world, ref s, GravelFall.Settle(world, q, r, new List<EditOp>())[0]);
        float air = 0;
        for (int i = 0; i < SimConfig.TicksPerSecond * 9 && GravelFall.BuriedCell(world, s) != null; i++)
            GravelFall.Suffocate(world, ref s, ref air, SimConfig.TickSeconds);
        Assert.Equal(PlayerMode.Dead, s.Mode);
        PlayerSim.Respawn(ref s, world);
        Assert.Equal(SimConfig.MaxHealth, s.Health);
        Assert.Equal(world.SpawnTile, Hex.FromPixel(s.X, s.Y));
    }

    [Fact]
    public void YouSeeTheWallsOfYourTunnelButNotWhatIsBehindThem()
    {
        var world = new IslandWorld(42);
        var (q, r) = world.SpawnTile;
        // A pocket two cells tall, well under the surface, in solid ground.
        int level = world.NaturalHeight(q, r) - 4;
        Assert.True(world.GroundBottom(q, r) < level - 1);
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r, Level: level));
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r, Level: level + 1));
        var (x, y) = Hex.Center(q, r);
        float eye = level + 1.2f;

        // The floor, the roof and every wall of the pocket are in sight.
        Assert.True(world.CanSeeCell(x, y, eye, q, r, level - 1));
        Assert.True(world.CanSeeCell(x, y, eye, q, r, level + 2));
        foreach (var (dq, dr) in Hex.Neighbors)
        {
            Assert.True(world.GroundAt(q + dq, r + dr, level));
            Assert.True(world.CanSeeCell(x, y, eye, q + dq, r + dr, level));
            // The cell behind each wall, and the surface overhead, are not.
            Assert.False(world.CanSeeCell(x, y, eye, q + dq * 2, r + dr * 2, level));
        }
        Assert.False(world.CanSeeCell(x, y, eye, q + 1, r, world.NaturalHeight(q + 1, r) - 1));

        // Open the wall to the south: now the cell beyond it shows.
        world.Edits.Apply(new EditOp(EditKind.DigGround, q, r + 1, Level: level));
        Assert.True(world.CanSeeCell(x, y, eye, q, r + 2, level));
    }
}
