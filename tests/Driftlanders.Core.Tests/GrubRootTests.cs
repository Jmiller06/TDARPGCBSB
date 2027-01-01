using System.Collections.Generic;
using System;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>0.2.4: Grub Roots, their seeds, and what Sporks do about them (rooting them up, following, mating, babies), and Sporks in saves.</summary>
public class GrubRootTests
{
    static HostSim NewHost(float time = 0.0f, int seed = 42)
    {
        // Night, so no wild Sporks turn up and muddle the count.
        var host = new HostSim(new IslandWorld(seed), new DayNightClock(time));
        host.AddPlayer(HostSim.HostId);
        return host;
    }

    static void Run(HostSim host, double seconds, float clockScale = 0f)
    {
        for (int i = 0; i < seconds / SimConfig.TickSeconds; i++) { host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, clockScale); }
    }

    /// <summary>Turns the ground of the tile east of the spawn tile to dirt and returns that tile and the level things stand at on it.</summary>
    static (int Q, int R, int Level) DirtTile(HostSim host, int dq = 1, int dr = 0)
    {
        var (sq, sr) = host.World.SpawnTile;
        int q = sq + dq, r = sr + dr, lv = host.World.ColumnTop(q, r);
        if (host.World.Edits.BlockAt(q, r, lv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv));
        host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: lv - 1));
        Assert.Equal(TileKind.Dirt, host.World.CellKind(q, r, lv - 1));
        return (q, r, lv);
    }

    static void Move(HostSim host, float x, float y, float z)
    {
        var st = host.States[1];
        st.X = x; st.Y = y; st.Z = z;
        host.SetState(1, st);
    }

    static void Use(HostSim host, ItemId item, Pick pick)
    {
        host.Now += 1;
        host.UseAt(HostSim.HostId, item, pick);
    }

    [Fact]
    public void TheItemsAndRecipesAreTheOnesAskedFor()
    {
        Assert.Equal(new[] { 47, 48, 49 }, new[] { (int)ItemId.GrubRoot, (int)ItemId.GrilledGrubRoot, (int)ItemId.GrubRootSeeds });
        Assert.Equal(new[] { 45, 46 }, new[] { (int)BlockKind.GrubRoot, (int)BlockKind.GrubSprout });
        Assert.Equal(24, (int)EditKind.GrubSprout);
        Assert.Equal(29, (int)Msg.FeedMob);
        Assert.Equal(new[] { 10, 11, 12 }, new[] { (int)MobAct.Follow, (int)MobAct.Eye, (int)MobAct.Court });
        Assert.Equal(2, ItemCatalog.Get(ItemId.GrubRoot).Heals);
        Assert.Equal(5, ItemCatalog.Get(ItemId.GrilledGrubRoot).Heals);
        Assert.True(ItemCatalog.Get(ItemId.GrubRoot).IsConsumable && ItemCatalog.Get(ItemId.GrilledGrubRoot).IsConsumable);
        var seeds = RecipeCatalog.Making(ItemId.GrubRootSeeds).Single(r => r.Inputs.Single().Id == ItemId.GrubRoot);   // (0.3.3: Spork Droppings make one too)
        Assert.Equal((ItemId.GrubRoot, 1, 2, CraftStation.None), (seeds.Inputs.Single().Id, seeds.Inputs.Single().Count, seeds.Output.Count, seeds.Station));
        var grilled = RecipeCatalog.Making(ItemId.GrilledGrubRoot).Single();
        Assert.Equal((ItemId.GrubRoot, 1, 1, CraftStation.Kiln), (grilled.Inputs.Single().Id, grilled.Inputs.Single().Count, grilled.Output.Count, grilled.Station));
    }

    [Fact]
    public void GrubRootsGrowInBareDirtAndNowhereElse()
    {
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        int roots = 0, dirt = 0;
        for (int q = sq - 60; q <= sq + 60; q++)
            for (int r = sr - 60; r <= sr + 60; r++)
            {
                if (!world.IsGround(q, r)) continue;
                bool isDirt = world.GetTile(q, r) == TileKind.Dirt;
                if (isDirt) dirt++;
                if (world.NaturalFeature(q, r) is not { Kind: BlockKind.GrubRoot } f) continue;
                roots++;
                Assert.True(isDirt, "a Grub Root grew on something that is not dirt");
                Assert.Equal(world.NaturalHeight(q, r), f.Level);
                Assert.Equal(BlockKind.GrubRoot, world.Edits.BlockAt(q, r, f.Level));
            }
        Assert.True(dirt > 50, $"only {dirt} dirt tiles to look at");
        Assert.InRange(roots, dirt / 25, dirt / 4);
    }

    [Theory]
    [InlineData(ItemId.DriftersHatchet)]
    [InlineData(ItemId.SimpleShovel)]
    public void AHatchetOrAShovelPopsANaturalOneOutAndDiggingUnderItDoesToo(ItemId tool)
    {
        var host = NewHost();
        var world = host.World;
        var (sq, sr) = world.SpawnTile;
        // The nearest natural Grub Root: go and stand next to it.
        var found = (from q in Enumerable.Range(sq - 80, 161) from r in Enumerable.Range(sr - 80, 161)
                     where world.NaturalFeature(q, r) is { Kind: BlockKind.GrubRoot }
                     orderby Hex.Distance(sq, sr, q, r) select (Q: q, R: r)).First();
        int lv = world.NaturalHeight(found.Q, found.R);
        var (cx, cy) = Hex.Center(found.Q, found.R);
        Move(host, cx + 14f, cy, lv);
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.SimpleShovel);
        Use(host, tool, new Pick(found.Q, found.R, lv));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(found.Q, found.R, lv));
        Assert.Contains(world.Drops.All, d => d.Item == ItemId.GrubRoot);
        // It does not come back when the world is saved and loaded.
        var again = WorldSave.Decode(WorldSave.Capture(world, host.Clock).Encode())!.Restore(new DayNightClock());
        Assert.Equal(BlockKind.None, again.Edits.BlockAt(found.Q, found.R, lv));
    }

    [Fact]
    public void DiggingTheDirtFromUnderOneKnocksItOutFirst()
    {
        var host = NewHost();
        var (q, r, lv) = DirtTile(host);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.SimpleShovel);
        for (int i = 0; i < SimConfig.SoilHits; i++) Use(host, ItemId.SimpleShovel, new Pick(q, r, lv - 1, 0));
        Assert.False(host.World.GroundAt(q, r, lv - 1), $"hits {host.World.Edits.DigHits.GetValueOrDefault((q, r, lv - 1))}");
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
        Assert.Contains(host.World.Drops.All, d => d.Item == ItemId.GrubRoot);
    }

    [Fact]
    public void AWorldFromBeforeGrubRootsGetsNoneOverDirtThatWasDug()
    {
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        var at = (from q in Enumerable.Range(sq - 80, 161) from r in Enumerable.Range(sr - 80, 161)
                  where world.NaturalFeature(q, r) is { Kind: BlockKind.GrubRoot } select (Q: q, R: r)).First();
        int lv = world.NaturalHeight(at.Q, at.R);
        // An old save: the dirt was dug with no word of a root on it.
        var old = new IslandWorld(42);
        old.Edits.Apply(new EditOp(EditKind.DigGround, at.Q, at.R, Level: lv - 1));
        Assert.Equal(BlockKind.None, old.Edits.BlockAt(at.Q, at.R, lv));
        Assert.DoesNotContain(old.Edits.BlocksIn(at.Q, at.R), b => b.Value == BlockKind.GrubRoot);
    }

    [Fact]
    public void SeedsGoInTilledSoilOnlyAndGrowIntoAGrubRootAfterADay()
    {
        var host = NewHost();
        var inv = host.InventoryOf(HostSim.HostId)!;
        inv.Add(ItemId.GrubRootSeeds, 3);
        var (sq, sr) = host.World.SpawnTile;
        // Not on grass.
        int glv = host.World.ColumnTop(sq - 1, sr);
        if (host.World.Edits.BlockAt(sq - 1, sr, glv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, sq - 1, sr, Level: glv));
        Assert.NotEqual(TileKind.Dirt, host.World.CellKind(sq - 1, sr, glv - 1));
        Assert.False(ItemUse.WouldActAt(host.World, ItemId.GrubRootSeeds, host.States[1], new Pick(sq - 1, sr, glv - 1), host.States.Values));
        Use(host, ItemId.GrubRootSeeds, new Pick(sq - 1, sr, glv - 1));
        Assert.Equal(3, inv.Count(ItemId.GrubRootSeeds));

        var (q, r, lv) = DirtTile(host);
        // Not on plain dirt either since 0.3.1 (Miller): till it with a hoe first.
        Assert.False(ItemUse.WouldActAt(host.World, ItemId.GrubRootSeeds, host.States[1], new Pick(q, r, lv - 1), host.States.Values));
        inv.Add(ItemId.StoneHoe);
        host.Now += 1;   // a hoe waits 1.5 s after the last use
        Use(host, ItemId.StoneHoe, new Pick(q, r, lv - 1));
        Assert.Equal(TileKind.TilledSoil, host.World.CellKind(q, r, lv - 1));
        Assert.True(ItemUse.WouldActAt(host.World, ItemId.GrubRootSeeds, host.States[1], new Pick(q, r, lv - 1), host.States.Values));
        Use(host, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Assert.Equal(2, inv.Count(ItemId.GrubRootSeeds));
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(q, r, lv));
        // A second lot joins the first (0.3.3: up to seven to a cell), and the cell's timer starts again from it.
        host.Now += 1;
        Run(host, SimConfig.DayLengthSeconds * 0.3 / 60, clockScale: 60f);
        Use(host, ItemId.GrubRootSeeds, new Pick(q, r, lv - 1));
        Assert.Equal(1, inv.Count(ItemId.GrubRootSeeds));
        Assert.Equal(2, host.World.Edits.CropsAt(q, r, lv));
        Assert.Equal(host.Clock.TotalDays + SimConfig.GrubGrowDays, host.World.Edits.GrubSprouts[(q, r, lv)], 3);

        // Most of a day: still a sprout, also after a save and load. Then the day is up.
        Run(host, SimConfig.DayLengthSeconds * 0.9 / 60, clockScale: 60f);
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(q, r, lv));
        var clock2 = new DayNightClock();
        var host2 = new HostSim(WorldSave.Decode(host.ToSave().Encode())!.Restore(clock2), clock2);
        host2.AddPlayer(HostSim.HostId);
        Assert.Equal(BlockKind.GrubSprout, host2.World.Edits.BlockAt(q, r, lv));
        Run(host2, SimConfig.DayLengthSeconds * 0.2 / 60, clockScale: 60f);
        Assert.Equal(BlockKind.GrubRoot, host2.World.Edits.BlockAt(q, r, lv));
        Assert.Equal(2, host2.World.Edits.CropsAt(q, r, lv));   // two roots, saved and ripened
        Assert.Empty(host2.World.Edits.GrubSprouts);
        Run(host, SimConfig.DayLengthSeconds * 0.2 / 60, clockScale: 60f);
        Assert.Equal(BlockKind.GrubRoot, host.World.Edits.BlockAt(q, r, lv));
    }

    [Fact]
    public void ASporkRootingByOneTurnsItUpAndEatsItAfterFiveSecondsUnlessSomeoneTakesIt()
    {
        foreach (bool taken in new[] { false, true })
        {
            var host = NewHost();
            var (q, r, lv) = DirtTile(host, 4, 0);
            host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)BlockKind.GrubRoot, Level: lv));
            var (cx, cy) = Hex.Center(q, r);
            int id = host.World.Mobs.Add(MobKind.Spork, cx - 12f, cy, lv);
            host.World.Mobs.Change<Spork>(id, m => { m.Act = MobAct.Root; m.ActTime = 0.5f; });
            Run(host, 1.0);
            Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, lv));
            var drop = host.World.Drops.All.Single(d => d.Item == ItemId.GrubRoot);
            Assert.Equal(MobAct.Eye, host.World.Mobs.All.OfType<Spork>().ToList().Single().Act);
            Run(host, 3.0);
            Assert.Contains(host.World.Drops.All, d => d.Id == drop.Id);   // not yet
            if (taken) host.World.Drops.Take(drop.Id);
            int health = host.World.Mobs.All.OfType<Spork>().ToList().Single().Health;
            host.World.Mobs.Change<Spork>(id, m => { m.Health = 30; });
            Run(host, 2.5);
            Assert.DoesNotContain(host.World.Drops.All, d => d.Item == ItemId.GrubRoot);
            Assert.NotEqual(MobAct.Eye, host.World.Mobs.All.OfType<Spork>().ToList().Single().Act);
            Assert.Equal(taken ? 30 : 40, host.World.Mobs.All.OfType<Spork>().ToList().Single().Health);   // eating it does the Spork good
            Assert.Equal(0, host.InventoryOf(HostSim.HostId)!.Count(ItemId.GrubRoot));
        }
    }

    [Fact]
    public void SporksFollowWhoeverHoldsAGrubRootAndStopWhenItIsPutAway()
    {
        var host = NewHost();
        var s = host.States[1];
        int id = host.World.Mobs.Add(MobKind.Spork, s.X + 90f, s.Y, s.Z);
        Run(host, 1.0);
        var before = host.World.Mobs.All.OfType<Spork>().ToList().Single();
        Assert.True(MathF.Abs(before.X - s.X) > 50f, $"it came over by itself: {before.X - s.X}, {before.Act}");
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.GrubRoot);
        host.SetHeld(HostSim.HostId, ItemId.GrubRoot);
        Run(host, 4.0);
        var near = host.World.Mobs.All.OfType<Spork>().ToList().Single();
        float dist = MathF.Sqrt((near.X - s.X) * (near.X - s.X) + (near.Y - s.Y) * (near.Y - s.Y));
        Assert.Equal(MobAct.Follow, near.Act);
        Assert.InRange(dist, 8f, Spork.FollowStop + 6f);
        host.SetHeld(HostSim.HostId, ItemId.DriftersHatchet);
        Run(host, 0.2);
        Assert.NotEqual(MobAct.Follow, host.World.Mobs.All.OfType<Spork>().ToList().Single().Act);
    }

    [Fact]
    public void FeedingTwoSporksMakesABabyThatIsHalfASporkAndGrowsUpInADay()
    {
        var host = NewHost();
        var inv = host.InventoryOf(HostSim.HostId)!;
        var s = host.States[1];
        inv.Add(ItemId.GrubRoot, 3);
        int a = host.World.Mobs.Add(MobKind.Spork, s.X + 20f, s.Y + 6f, s.Z), b = host.World.Mobs.Add(MobKind.Spork, s.X - 20f, s.Y + 6f, s.Z);
        int far = host.World.Mobs.Add(MobKind.Spork, s.X + 60f, s.Y, s.Z);
        host.World.Mobs.Change<Spork>(b, m => m.SetMale(true));   // a boar and a sow (0.3.3)
        Assert.False(host.FeedMob(HostSim.HostId, far));   // out of reach
        Assert.True(host.FeedMob(HostSim.HostId, a));
        Assert.False(host.FeedMob(HostSim.HostId, a));     // once is enough
        Assert.Equal(2, inv.Count(ItemId.GrubRoot));
        Run(host, 3.0);
        Assert.Equal(3, host.World.Mobs.All.OfType<Spork>().ToList().Count);        // one alone in that mood: nothing
        Assert.True(host.FeedMob(HostSim.HostId, b));
        Assert.Equal(1, inv.Count(ItemId.GrubRoot));
        host.World.Mobs.Change<Spork>(far, m => { m.X = s.X + 600f; });   // out of the way
        Run(host, 6.0);
        Assert.True(host.World.Mobs.All.OfType<Spork>().ToList().Any(m => m.Baby), string.Join(" | ", host.World.Mobs.All.OfType<Spork>().ToList().Select(m => $"{m.Id} {m.X - s.X:0},{m.Y - s.Y:0} {m.Act} love {m.Love:0.0} male {m.Male} z {m.Z}")));
        var baby = host.World.Mobs.All.OfType<Spork>().ToList().Single(m => m.Baby);
        Assert.Equal(4, host.World.Mobs.All.OfType<Spork>().ToList().Count);
        Assert.Equal(Spork.MaxHealth / 2, baby.Health);
        Assert.All(host.World.Mobs.All.OfType<Spork>().ToList().Where(m => m.Id == a || m.Id == b), m => Assert.Equal(0f, m.Love));
        Assert.False(host.FeedMob(HostSim.HostId, baby.Id));   // babies are not fed into it

        // It hits back half as hard, and leaves nothing.
        host.World.Mobs.Change<Spork>(a, m => { m.X = s.X + 500f; }); host.World.Mobs.Change<Spork>(b, m => { m.X = s.X + 500f; });
        host.World.Mobs.Change<Spork>(baby.Id, m => { m.X = s.X; m.Y = s.Y + 12f; m.FaceX = 0; m.FaceY = -1; m.Act = MobAct.Idle; m.ActTime = 5f; m.Male = false; });
        host.World.Mobs.Attack(host.World, s, 0, 1, 10, out int missed);
        Assert.Equal(0, missed);   // a swing through the air passes over a baby (0.3.3)
        Assert.Equal(Spork.BabyHealth, host.World.Mobs.All.OfType<Spork>().Single(m => m.Id == baby.Id).Health);
        host.World.Mobs.Attack(host.World, s, 0, 1, 10, out int counter, out _, out _, ToolKind.Axe, target: baby.Id);   // aimed at it, it is hit
        Assert.Equal(Spork.CounterDamage / 2, counter);
        // A day on, it is a grown Spork.
        var grown = NewHost();
        int kid = grown.World.Mobs.Add(MobKind.Spork, s.X + 20f, s.Y, s.Z);
        grown.World.Mobs.MakeBaby(kid, grown.Clock.TotalDays + Spork.BabyGrowDays);
        Run(grown, SimConfig.DayLengthSeconds * 0.9 / 60, clockScale: 60f);
        Assert.True(grown.World.Mobs.All.OfType<Spork>().ToList().Single(m => m.Id == kid).Baby);   // (wild ones turn up as the day goes by)
        Run(grown, SimConfig.DayLengthSeconds * 0.2 / 60, clockScale: 60f);
        var adult = grown.World.Mobs.All.OfType<Spork>().ToList().Single(m => m.Id == kid);
        Assert.False(adult.Baby);
        Assert.Equal(Spork.MaxHealth, adult.Health);
        // Killed as a baby: no Raw Spam.
        var doomed = NewHost();
        int d = doomed.World.Mobs.Add(MobKind.Spork, s.X, s.Y + 12f, s.Z);
        doomed.World.Mobs.MakeBaby(d, 99);
        for (int i = 0; i < 3; i++) doomed.World.Mobs.Attack(doomed.World, doomed.States[1], 0, 1, 10, out _, out _, out _, ToolKind.Axe, target: d);
        Assert.Empty(doomed.World.Mobs.All.OfType<Spork>().ToList());
        Assert.DoesNotContain(doomed.World.Drops.All, x => x.Item == ItemId.RawSpam);
    }

    [Fact]
    public void SporksAreSavedWithTheWorldAndKeptOnesAreNotForgottenFarAway()
    {
        var host = NewHost();
        var s = host.States[1];
        int wild = host.World.Mobs.Add(MobKind.Spork, s.X + 30f, s.Y + 10f, s.Z);
        int kept = host.World.Mobs.Add(MobKind.Spork, s.X - 30f, s.Y + 10f, s.Z);
        int baby = host.World.Mobs.Add(MobKind.Spork, s.X, s.Y + 30f, s.Z);
        host.World.Mobs.Change<Spork>(wild, m => { m.Health = 20; });
        host.World.Mobs.Change<Spork>(kept, m => { m.Love = 12f; m.Tame = true; });
        host.World.Mobs.MakeBaby(baby, 3.5);
        host.World.Mobs.AddDropper(s.X + 50f, s.Y, s.Z);   // Doom Droppers are not kept
        var bytes = host.ToSave().Encode();
        var clock = new DayNightClock();
        var world = WorldSave.Decode(bytes)!.Restore(clock);
        var back = world.Mobs.All.OfType<Spork>().OrderBy(m => m.X).ToList();
        Assert.Equal(3, back.Count);
        Assert.All(back, m => Assert.Equal(MobKind.Spork, m.Kind));
        Assert.Equal((s.X - 30f, s.Y + 10f, 12f, true, false), (back[0].X, back[0].Y, back[0].Love, back[0].Tame, back[0].Baby));
        Assert.Equal((true, 3.5, Spork.BabyHealth), (back[1].Baby, back[1].GrowAt, back[1].Health));
        Assert.Equal((s.X + 30f, 20, false), (back[2].X, back[2].Health, back[2].Tame));
        Assert.Equal(3, back.Select(m => m.Id).Distinct().Count());
        // Saving it again gives the same bytes; a world with no Sporks saves as it always did.
        Assert.Equal(WorldSave.Capture(world, clock).Sporks, host.World.Mobs.EncodeSave());
        var empty = NewHost();
        Assert.Empty(WorldSave.Capture(empty.World, empty.Clock).Sporks);

        // Everyone goes far off: the wild one is forgotten, the two the players had a hand in stay.
        var far = new HostSim(world, clock);
        far.AddPlayer(HostSim.HostId);
        Move(far, s.X + 3000f, s.Y, s.Z);
        Run(far, 0.5);
        Assert.Equal(2, far.World.Mobs.All.OfType<Spork>().ToList().Count(m => m.Kind == MobKind.Spork));
        Assert.All(far.World.Mobs.All.OfType<Spork>().ToList(), m => Assert.True(m.Tame));
    }

    [Fact]
    public void BabiesAndMatingModeGoOverTheWire()
    {
        var mobs = new Mobs();
        int a = mobs.Add(MobKind.Spork, 10, 20, 3), b = mobs.Add(MobKind.Spork, 30, 20, 3);
        mobs.MakeBaby(a, 2);
        mobs.Change<Spork>(b, m => { m.Love = 5f; m.Act = MobAct.Court; });
        var other = new Mobs();
        Assert.True(other.Decode(mobs.Encode()));
        Assert.Equal((true, false, MobAct.Idle), (((Spork)other.All[0]).Baby, ((Spork)other.All[0]).Love > 0, other.All[0].Act));
        Assert.Equal((false, true, MobAct.Court), (((Spork)other.All[1]).Baby, ((Spork)other.All[1]).Love > 0, other.All[1].Act));
    }

    [Fact]
    public void ASwingThroughTheAirHarvestsGrassGrubRootsAndRocksInItsArcAndNothingElse()
    {
        var host = NewHost();
        var (sq, sr) = host.World.SpawnTile;
        var s = host.States[1];
        int lv = host.World.ColumnTop(sq, sr);
        // South of you (the way you face): grass, a root and a rock side by side; a torch among them; a rock behind you.
        var south = Hex.Neighbors[Hex.South]; var se = Hex.Neighbors[Hex.SouthEast]; var sw = Hex.Neighbors[Hex.SouthWest];
        void Clear(int q, int r) { if (host.World.Edits.BlockAt(q, r, lv) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: lv)); }
        void Put(int q, int r, BlockKind kind) { Clear(q, r); host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: lv)); }
        Put(sq + south.Dq, sr + south.Dr, BlockKind.TallGrass);
        Put(sq + se.Dq, sr + se.Dr, BlockKind.GrubRoot);
        Put(sq + sw.Dq, sr + sw.Dr, BlockKind.Rock);
        Put(sq - south.Dq, sr - south.Dr, BlockKind.Rock);
        Put(sq + south.Dq * 2, sr + south.Dr * 2, BlockKind.GrubSprout);
        var (fx, fy) = Hex.Center(sq + south.Dq, sr + south.Dr);
        float ax = fx - s.X, ay = fy - s.Y;
        host.Now += 1;
        host.Attack(HostSim.HostId, ItemId.DriftersHatchet, ax, ay, tryUse: false);
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(sq + south.Dq, sr + south.Dr, lv));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(sq + se.Dq, sr + se.Dr, lv));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(sq + sw.Dq, sr + sw.Dr, lv));
        Assert.Equal(BlockKind.Rock, host.World.Edits.BlockAt(sq - south.Dq, sr - south.Dr, lv));              // behind you
        Assert.Equal(BlockKind.GrubSprout, host.World.Edits.BlockAt(sq + south.Dq * 2, sr + south.Dr * 2, lv));   // a sprout is left to grow
        Assert.Contains(host.World.Drops.All, d => d.Item == ItemId.GrubRoot);
        Assert.Contains(host.World.Drops.All, d => d.Item == ItemId.Rock);
        Assert.Contains(host.World.Drops.All, d => d.Item == ItemId.Fiber);
    }

    /// <summary>A ring of fence two hexes out from a tile: twelve sections, corner to corner.</summary>
    static void FenceRing(HostSim host, int cq, int cr, int lv)
    {
        int q = cq + Hex.Neighbors[4].Dq * 2, r = cr + Hex.Neighbors[4].Dr * 2;
        for (int side = 0; side < 6; side++)
            for (int step = 0; step < 2; step++)
            {
                var (hq, hr, hd) = WorldEdits.WallHome(q, r, side);
                host.ApplyEdit(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)WallKind.OakFence << 2), Level: lv));
                q += Hex.Neighbors[side].Dq; r += Hex.Neighbors[side].Dr;
            }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void SporksDoNotGetOverAFence(int round)
    {
        var host = NewHost();
        var (sq, sr) = host.World.SpawnTile;
        // Somewhere near the start with no tree within four hexes, and ground all round.
        var w0 = host.World;
        var (cq, cr) = (from dq0 in Enumerable.Range(-20, 41) from dr0 in Enumerable.Range(-20, 41)
                        let q0 = sq + dq0 let r0 = sr + dr0
                        where Hex.Distance(sq, sr, q0, r0) >= 6
                            && (from a in Enumerable.Range(-4, 9) from b in Enumerable.Range(-4, 9) where Hex.Distance(0, 0, a, b) <= 4 select (a, b)).All(o => w0.IsGround(q0 + o.a, r0 + o.b) && w0.TreeAt(q0 + o.a, r0 + o.b) == null)
                        orderby Hex.Distance(sq, sr, q0, r0) select (q0, r0)).First();
        int lv = host.World.ColumnTop(cq, cr);
        var (cx, cy) = Hex.Center(cq, cr);
        // Level the ground under and round the pen, so only the fence is in question; in round 3 the middle is a block higher.
        for (int dq = -4; dq <= 4; dq++)
            for (int dr = -4; dr <= 4; dr++)
            {
                int q = cq + dq, r = cr + dr, d = Hex.Distance(cq, cr, q, r);
                if (d > 4) continue;
                if (host.World.Edits.BlockAt(q, r, host.World.ColumnTop(q, r)) != BlockKind.None) host.ApplyEdit(new EditOp(EditKind.RemoveBlock, q, r, Level: host.World.ColumnTop(q, r)));
                Assert.Null(host.World.TreeAt(q, r));
                for (int level = host.World.ColumnTop(q, r) - 1; level >= lv; level--) host.ApplyEdit(new EditOp(EditKind.DigGround, q, r, Level: level));
                for (int level = host.World.ColumnTop(q, r); level < lv; level++) host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: level));
                if (round == 3 && d <= 1) host.ApplyEdit(new EditOp(EditKind.FillGround, q, r, Data: (byte)TileKind.Dirt, Level: lv));
            }
        FenceRing(host, cq, cr, lv);
        // Round 2: an Oak Post at each corner of the ring, as fences are built (they got out over these).
        if (round == 2)
            for (int side = 0; side < 6; side++)
                host.ApplyEdit(new EditOp(EditKind.PlaceBlock, cq + Hex.Neighbors[side].Dq * 2, cr + Hex.Neighbors[side].Dr * 2, Data: (byte)BlockKind.OakPost, Level: lv));
        var rng = new Random(round);
        var ids = new List<int>();
        for (int i = 0; i < 6; i++) ids.Add(host.World.Mobs.Add(MobKind.Spork, cx + rng.Next(-8, 9), cy + rng.Next(-8, 9), host.World.ColumnTop(cq, cr)));
        // The player stands outside holding a Grub Root, and the Sporks are sent running every so often, every which way.
        Move(host, cx + 70f, cy, lv);
        host.InventoryOf(1)!.Add(ItemId.GrubRoot);
        host.SetHeld(1, ItemId.GrubRoot);
        float limit = Hex.Width * 2 + 1f;
        for (int t = 0; t < 30 * 120; t++)
        {
            if (t % 45 == 0)
            {
                int id = ids[rng.Next(ids.Count)];
                double a = rng.NextDouble() * Math.PI * 2;
                host.World.Mobs.Change<Spork>(id, m => { m.Act = MobAct.Flee; m.ActTime = 2f; m.FaceX = (float)Math.Cos(a); m.FaceY = (float)Math.Sin(a); });
            }
            if (t == 30 * 60) Move(host, cx - 40f, cy + 60f, lv);
            host.Now += SimConfig.TickSeconds; host.Step(0, 0, false, 0f);
            foreach (var m in host.World.Mobs.All.OfType<Spork>().ToList())
                Assert.True(MathF.Sqrt((m.X - cx) * (m.X - cx) + (m.Y - cy) * (m.Y - cy)) < limit, $"Spork {m.Id} got out at tick {t}: {m.X - cx:0.0},{m.Y - cy:0.0} z {m.Z} {m.Act}");
        }
        Assert.Equal(6, host.World.Mobs.All.OfType<Spork>().ToList().Count);
    }

    [Fact]
    public void NoWildSporkTurnsUpNearWallsOrFences()
    {
        var world = new IslandWorld(42);
        var (sq, sr) = world.SpawnTile;
        var at = (from q in Enumerable.Range(sq - 30, 61) from r in Enumerable.Range(sr - 30, 61) where Spork.CanSpawnAt(world, q, r) select (Q: q, R: r)).First();
        var (hq, hr, hd) = WorldEdits.WallHome(at.Q + 4, at.R, 0);
        world.Edits.Apply(new EditOp(EditKind.PlaceWall, hq, hr, Data: (byte)(hd | (int)WallKind.OakFence << 2), Level: world.ColumnTop(hq, hr)));
        Assert.False(Spork.CanSpawnAt(world, at.Q, at.R));
        world.Edits.Apply(new EditOp(EditKind.RemoveWall, hq, hr, Data: (byte)hd, Level: world.ColumnTop(hq, hr)));
        Assert.True(Spork.CanSpawnAt(world, at.Q, at.R));
    }

    [Fact]
    public void SporksDoNotStandInTheSameSpot()
    {
        var host = NewHost();
        var s = host.States[1];
        // Five put down on the very same point, and then all called to the player's side.
        for (int i = 0; i < 5; i++) host.World.Mobs.Add(MobKind.Spork, s.X + 40f, s.Y + 10f, s.Z);
        host.World.Mobs.MakeBaby(host.World.Mobs.All.OfType<Spork>().ToList()[4].Id, 99);
        float Closest() => (from a in host.World.Mobs.All.OfType<Spork>().ToList() from b in host.World.Mobs.All.OfType<Spork>().ToList() where a.Id < b.Id
                            select MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y)) / (a.Baby || b.Baby ? 0.8f : 1f)).Min();
        Run(host, 2.0);
        Assert.True(Closest() > Spork.Gap - 1.5f, $"two are {Closest():0.0} apart");
        host.InventoryOf(1)!.Add(ItemId.GrubRoot);
        host.SetHeld(1, ItemId.GrubRoot);
        for (int i = 0; i < 8; i++)
        {
            Run(host, 1.0);
            Assert.True(Closest() > Spork.Gap - 2.5f, $"following, two are {Closest():0.0} apart");
        }
        Assert.All(host.World.Mobs.All.OfType<Spork>().ToList(), m => Assert.True(MathF.Sqrt((m.X - s.X) * (m.X - s.X) + (m.Y - s.Y) * (m.Y - s.Y)) < 50f, "one was crowded right out"));
    }
}
