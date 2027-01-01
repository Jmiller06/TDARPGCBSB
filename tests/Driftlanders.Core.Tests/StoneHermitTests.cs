using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Stone Nodes, nodes growing back on Rocky islands, and the Stone Hermit (Miller, 0.4.4).</summary>
public class StoneHermitTests
{
    static HostSim NewHost(int seed = 42, float time = 0.5f)
    {
        var host = new HostSim(new IslandWorld(seed), new DayNightClock(time));
        host.AddPlayer(HostSim.HostId);
        host.InventoryOf(HostSim.HostId)!.Add(ItemId.SimplePickaxe);
        host.World.Mobs.DoomMinDays = host.World.Mobs.DoomMaxDays = 1000f;
        host.World.Mobs.GrablinsOut = false;
        return host;
    }

    static void Run(HostSim host, float seconds, Func<bool>? until = null)
    {
        for (int i = 0; i < (int)MathF.Ceiling(seconds / SimConfig.TickSeconds); i++)
        {
            host.Now += SimConfig.TickSeconds;
            host.Step(0, 0, false, clockScale: 0f);
            if (until != null && until()) return;
        }
    }

    static IEnumerable<(int Q, int R, int Level, BlockKind Kind)> RockyNodes(IslandWorld world)
    {
        var island = world.NearRocky;
        var (cq, cr) = Hex.FromPixel(island.CenterX * IslandWorld.UnitSize, island.CenterY * IslandWorld.UnitSize);
        int reach = (int)(island.Radius * 1.15f) + 4;
        for (int q = cq - reach; q <= cq + reach; q++)
            for (int r = cr - reach * 3 / 2; r <= cr + reach * 3 / 2; r++)
                if (world.IslandAtTile(q, r) == island && world.NaturalFeature(q, r) is { } f && f.Kind.IsNode()) yield return (q, r, f.Level, f.Kind);
    }

    [Fact]
    public void NodesOnRockyIslandsAreHalfStoneAThirdFeroAndASixthIncendium()
    {
        int stone = 0, fero = 0, incendium = 0, hermits = 0, big = 0;
        foreach (int seed in new[] { 1, 2, 3, 42, 99, 1234, -7, 5000 })
            foreach (var n in RockyNodes(new IslandWorld(seed)))
            {
                if (n.Kind.IsStoneNode()) stone++;
                else if (n.Kind == BlockKind.FeroNode) fero++;
                else incendium++;
                if (n.Kind.HidesHermit()) hermits++;
                if (n.Kind == BlockKind.BigHermitNode) big++;
            }
        float all = stone + fero + incendium;
        Assert.True(all > 1500, $"{all} nodes");
        Assert.InRange(stone / all, 0.46f, 0.54f);
        Assert.InRange(fero / all, 0.295f, 0.37f);
        Assert.InRange(incendium / all, 0.135f, 0.20f);
        Assert.InRange(hermits / (float)stone, 0.12f, 0.20f);
        Assert.InRange(big / (float)hermits, 0.35f, 0.65f);
    }

    [Fact]
    public void AStoneNodeHoldsStoneAndOneTimeInSixSomethingFiner()
    {
        var world = new IslandWorld(7);
        var pieces = new int[6];
        var extra = new Dictionary<ItemId, int>();
        for (int q = 0; q < 200; q++)
            for (int r = 0; r < 200; r++)
            {
                var y = ItemUse.NodeYield(world, BlockCatalog.StoneNode, q, r);
                pieces[y.Ore]++;
                Assert.Equal(0, y.Rocks);
                Assert.InRange(y.Bonus, 0, 1);
                extra[y.BonusItem] = extra.GetValueOrDefault(y.BonusItem) + 1;
            }
        Assert.Equal(new[] { 0, 0 }, pieces[..2]);
        foreach (int n in pieces[2..]) Assert.InRange(n / 40000f, 0.23f, 0.27f);
        foreach (var item in new[] { ItemId.Fero, ItemId.Incendium, ItemId.BloodQuartz }) Assert.InRange(extra[item] / 40000f, 0.050f, 0.062f);
        Assert.Equal(4, extra.Count);
    }

    [Fact]
    public void BrokenNodesOnRockyIslandsComeBackOneInSixEachMidnight()
    {
        var host = NewHost();
        var world = host.World;
        var nodes = RockyNodes(world).ToList();
        // An Incendium Node on the starting island, which stays gone.
        var home = (from q in Enumerable.Range(-60, 160) from r in Enumerable.Range(-60, 160)
                    where world.IslandAtTile(q, r) == world.StartIsland && world.NaturalFeature(q, r) is { Kind: BlockKind.IncendiumNode } select (q, r, world.NaturalFeature(q, r)!.Value.Level)).First();
        foreach (var n in nodes) world.Edits.Apply(new EditOp(EditKind.RemoveBlock, n.Q, n.R, Level: n.Level));
        world.Edits.Apply(new EditOp(EditKind.RemoveBlock, home.q, home.r, Level: home.Level));
        // One has the ground dug from under it, one has something built where it was.
        var dug = nodes[0]; var built = nodes[1];
        world.Edits.Apply(new EditOp(EditKind.DigGround, dug.Q, dug.R, Level: dug.Level - 1));
        world.Edits.Apply(new EditOp(EditKind.PlaceBlock, built.Q, built.R, Data: (byte)BlockKind.OakBeam, Level: built.Level));

        int Back() => nodes.Count(n => world.Edits.BlockAt(n.Q, n.R, n.Level).IsNode());
        var sent = new List<EditOp>();
        host.EditsApplied += ops => sent.AddRange(ops.Where(o => o.Kind == EditKind.PlaceBlock));
        void Midnight() { host.Clock.TimeOfDay = 0.99999f; host.Step(0, 0, false); host.Step(0, 0, false); }
        Run(host, 1f);
        Assert.Equal(0, Back());
        host.Clock.TimeOfDay = 0.9995f;
        for (int i = 0; i < 30 * 5 && host.Clock.TimeOfDay > 0.5f; i++) host.Step(0, 0, false);
        int first = Back();
        Assert.InRange(first / (float)nodes.Count, 0.08f, 0.25f);
        Assert.Equal(first, sent.Count);   // everyone else hears of them
        for (int i = 0; i < 120; i++) Midnight();   // (at 60, one in some 130 runs had a node still to come)
        Assert.Equal(nodes.Count - 2, Back());
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(dug.Q, dug.R, dug.Level));
        Assert.Equal(BlockKind.OakBeam, world.Edits.BlockAt(built.Q, built.R, built.Level));
        Assert.Equal(BlockKind.None, world.Edits.BlockAt(home.q, home.r, home.Level));
        // Ore comes back as the ore it was; stone as stone, hermit or not. And it is all there after saving.
        var again = new IslandWorld(42);
        foreach (var op in world.Edits.ToOps()) again.Edits.Apply(op);
        foreach (var n in nodes.Skip(2))
        {
            var now = world.Edits.BlockAt(n.Q, n.R, n.Level);
            Assert.True(n.Kind.IsStoneNode() ? now.IsStoneNode() : now == n.Kind);
            Assert.Equal(now, again.Edits.BlockAt(n.Q, n.R, n.Level));
        }
    }

    [Fact]
    public void SleepingThroughMidnightCountsAndDawnAloneDoesNot()
    {
        foreach (var (from, crosses) in new[] { (0.9f, true), (0.1f, false) })
        {
            var host = NewHost(time: from);
            var nodes = RockyNodes(host.World).ToList();
            foreach (var n in nodes) host.World.Edits.Apply(new EditOp(EditKind.RemoveBlock, n.Q, n.R, Level: n.Level));
            var s = host.States[1];
            var (q, r) = Hex.FromPixel(s.X, s.Y);
            int top = host.World.ColumnTop(q + 1, r);
            host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q + 1, r, Data: (byte)BlockKind.SimpleCot0, Level: top));
            host.Sleep(1, q + 1, r, top);
            Assert.Equal(PlayerMode.Sleeping, host.States[1].Mode);
            Run(host, 10f, () => host.States[1].Mode != PlayerMode.Sleeping);
            Assert.Equal(SimConfig.DawnTime, host.Clock.TimeOfDay, 3);
            Assert.Equal(crosses, nodes.Any(n => host.World.Edits.BlockAt(n.Q, n.R, n.Level).IsNode()));
        }
    }

    // ---------------------------------------------------------------- the hermit

    /// <summary>A host with the player beside a hermit still passing for a stone, two hexes south of them.</summary>
    static (HostSim Host, int Q, int R, int Level) BesideHermit(BlockKind kind = BlockKind.BigHermitNode)
    {
        var host = NewHost();
        var s = host.States[1];
        var (q, r) = Hex.FromPixel(s.X, s.Y);
        r += 1;
        int level = host.World.ColumnTop(q, r);
        host.ApplyEdit(new EditOp(EditKind.PlaceBlock, q, r, Data: (byte)kind, Level: level));
        return (host, q, r, level);
    }

    static StoneHermit? Hermit(HostSim host) => host.World.Mobs.All.OfType<StoneHermit>().FirstOrDefault();

    [Fact]
    public void AtRestItIsAStoneNodeToEveryoneAndOnlyAPickaxeWakesIt()
    {
        Assert.Same(BlockCatalog.StoneNode, BlockCatalog.Get(BlockKind.SmallHermitNode));
        Assert.Same(BlockCatalog.StoneNode, BlockCatalog.Get(BlockKind.BigHermitNode));
        var (host, q, r, level) = BesideHermit(BlockKind.SmallHermitNode);
        host.Now += 1;
        host.UseAt(1, ItemId.DriftersHatchet, new Pick(q, r, level));
        Assert.Null(Hermit(host));
        Assert.Equal(BlockKind.SmallHermitNode, host.World.Edits.BlockAt(q, r, level));
        host.Now += 1;
        host.UseAt(1, ItemId.SimplePickaxe, new Pick(q, r, level));
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, level));
        var m = Hermit(host)!;
        Assert.Equal((MobAct.Rise, false, StoneHermit.MaxHealth - 8), (m.Act, m.Big, m.Health));
        Assert.Empty(host.World.Drops.All);
    }

    [Fact]
    public void WokenItChargesThroughThePlayerAndKnocksThemBack()
    {
        var (host, q, r, level) = BesideHermit();
        var before = host.States[1];
        host.UseAt(1, ItemId.SimplePickaxe, new Pick(q, r, level));
        var m = Hermit(host)!;
        float side = m.Y - before.Y;
        Assert.True(side > 0);
        Run(host, 3f, () => m.Act == MobAct.Charge);
        Assert.Equal(MobAct.Charge, m.Act);
        Run(host, 3f, () => m.Act != MobAct.Charge);
        var after = host.States[1];
        Assert.True(after.Y < before.Y - 15f, $"moved {after.Y - before.Y}");
        Assert.Equal(before.Health, after.Health);
        Assert.True(m.Y < before.Y, "it went on past where they stood");
        // Then short bursts, stopping between them, facing the player.
        var acts = new HashSet<MobAct>();
        Run(host, 6f, () => { acts.Add(m.Act); return false; });
        Assert.Equal(new[] { MobAct.Idle, MobAct.Scuttle }, acts.OrderBy(a => a));
        var p = host.States[1];
        float dx = p.X - m.X, dy = p.Y - m.Y, d = MathF.Sqrt(dx * dx + dy * dy);
        Assert.True((dx * m.FaceX + dy * m.FaceY) / d > 0.8f);
        Assert.InRange(d, 8f, 90f);
        Assert.Equal(before.Health, p.Health);
    }

    /// <summary>A hermit up and resting beside the player, facing them or away.</summary>
    static (HostSim, StoneHermit) Up(bool facing)
    {
        var host = NewHost();
        var s = host.States[1];
        int id = host.World.Mobs.AddHermit(s.X, s.Y + 14f, s.Z, true, 1);
        var m = host.World.Mobs.Find<StoneHermit>(id)!;
        m.Act = MobAct.Idle; m.ActTime = 5f;
        host.World.Mobs.Face(id, 0, facing ? -1 : 1);
        return (host, m);
    }

    static void Swing(HostSim host, ItemId item)
    {
        host.Now += 1;
        host.Attack(1, item, 0, 1, tryUse: false);
    }

    [Fact]
    public void APickaxeInItsFaceIsAnsweredFromBehindItIsNot()
    {
        var (host, m) = Up(facing: true);
        var before = host.States[1];
        Swing(host, ItemId.SimplePickaxe);
        Assert.Equal(before.Health - 15, host.States[1].Health);
        Assert.InRange(before.Y - host.States[1].Y, 15f, 23f);
        Assert.Equal(MobAct.Snap, m.Act);
        Assert.Equal(StoneHermit.MaxHealth - 8, m.Health);

        (host, m) = Up(facing: false);
        Swing(host, ItemId.SimplePickaxe);
        Assert.Equal(before.Health, host.States[1].Health);
        Assert.Equal(StoneHermit.MaxHealth - 8, m.Health);

        // A hatchet does nothing to it, and it doesn't mind.
        (host, m) = Up(facing: true);
        Swing(host, ItemId.DriftersHatchet);
        Assert.Equal((before.Health, StoneHermit.MaxHealth), (host.States[1].Health, m.Health));
    }

    [Fact]
    public void EightBlowsKillItAndItLeavesStoneAndMeat()
    {
        var stone = new HashSet<int>();
        var meat = new HashSet<int>();
        for (int k = 0; k < 40; k++)
        {
            var host = NewHost(seed: 100 + k);
            var s = host.States[1];
            // The blow that wakes it is the first.
            host.World.Mobs.AddHermit(s.X, s.Y + 14f, s.Z, false, 1, ItemCatalog.Get(ItemId.SimplePickaxe).Damage);
            for (int i = 2; i <= 8; i++)
            {
                Assert.NotNull(Hermit(host));
                Hermit(host)!.FaceY = 1f; Hermit(host)!.FaceX = 0f;
                Swing(host, ItemId.SimplePickaxe);
            }
            Assert.Null(Hermit(host));
            Assert.Equal(3, host.States[1].Xp);
            stone.Add(host.World.Drops.All.Where(d => d.Item == ItemId.StoneBlock).Sum(d => d.Count));
            meat.Add(host.World.Drops.All.Where(d => d.Item == ItemId.RawHermitMeat).Sum(d => d.Count));
        }
        Assert.Equal(new[] { 2, 3, 4, 5 }, stone.OrderBy(n => n));
        Assert.Equal(new[] { 1, 2 }, meat.OrderBy(n => n));
    }

    [Fact]
    public void ItsMeatCooksInTheKiln()
    {
        var recipe = Assert.Single(RecipeCatalog.Making(ItemId.CookedHermitMeat));
        Assert.Equal(CraftStation.Kiln, recipe.Station);
        Assert.Equal(new[] { new ItemStack(ItemId.RawHermitMeat, 1) }, recipe.Inputs);
        Assert.Equal((3, 15), (ItemCatalog.Get(ItemId.RawHermitMeat).Heals, ItemCatalog.Get(ItemId.CookedHermitMeat).Heals));
    }

    [Fact]
    public void ItGetsUpWhenTheGroundIsDugFromUnderIt()
    {
        var (host, q, r, level) = BesideHermit();
        host.ApplyEdit(new EditOp(EditKind.DigGround, q, r, Level: level - 1));
        Run(host, 0.1f);
        Assert.Equal(BlockKind.None, host.World.Edits.BlockAt(q, r, level));
        Assert.NotNull(Hermit(host));
        Assert.Empty(host.World.Drops.All);
    }

    [Fact]
    public void ItsSizeGoesOverTheWire()
    {
        var a = new Mobs();
        a.AddHermit(10, 20, 1, big: true);
        a.AddHermit(30, 20, 1, big: false);
        var b = new Mobs();
        Assert.True(b.Decode(a.Encode()));
        Assert.Equal(new[] { 1.05f, 0.95f }, b.All.Cast<StoneHermit>().Select(m => m.Scale));
        Assert.All(b.All, m => Assert.Equal(MobAct.Rise, m.Act));
    }
}
