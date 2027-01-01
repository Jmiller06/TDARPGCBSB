using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Items;
using Driftlanders.Core.Net;
using Driftlanders.Core.Quests;
using Driftlanders.Core.Save;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>Quests (Miller, 0.5.2): the rules, the Herald's first two, saving and the wire.</summary>
public class QuestTests
{
    const string First = "speak-with-the-herald", Second = "gather-resources";

    /// <summary>A world with the altar and the Herald, and the host standing by it.</summary>
    static HostSim NewHost()
    {
        var world = new IslandWorld(77);
        Landmarks.Raise(world, Array.Empty<EditOp>());
        var host = new HostSim(world, new DayNightClock()) { Quests = true };
        host.AddPlayer(HostSim.HostId);
        var herald = world.Mobs.All.OfType<Herald>().Single();
        var s = host.States[HostSim.HostId];
        s.X = herald.X; s.Y = herald.Y + 20f; s.Z = herald.Z - 1f; s.OnGround = true;
        host.SetState(HostSim.HostId, s);
        return host;
    }

    static void Tick(HostSim host, int n = 1) { for (int i = 0; i < n; i++) host.Step(0, 0, false, 0f); }

    [Fact]
    public void TheBuiltInQuestsAreSound()
    {
        Assert.Contains(QuestCatalog.All, q => q.Id == First);
        Assert.Contains(QuestCatalog.All, q => q.Id == Second);
        foreach (var q in QuestCatalog.All) Assert.Empty(q.Problems(id => QuestCatalog.Find(id) != null));
        Assert.Equal(QuestCatalog.All.Count, QuestCatalog.All.Select(q => q.Id).Distinct().Count());
        Assert.Equal(QuestCategory.MainStory, QuestCatalog.Find(First)!.Category);
        Assert.Equal(QuestCategory.Tutorial, QuestCatalog.Find(Second)!.Category);
    }

    [Fact]
    public void TheHeraldsTwoQuestsPlayOutAsMillerWroteThem()
    {
        var host = NewHost();
        var inv = host.InventoryOf(HostSim.HostId)!;
        var herald = Npcs.Herald;
        Tick(host);
        // You arrive with the first quest, tracked, and the Herald wears the gold star.
        Assert.Equal(new QuestProgress(First, 0, 0, false, true), Assert.Single(inv.Quests.Entries));
        Assert.Equal(QuestCategory.MainStory, QuestRules.Mark(inv.Quests, herald));

        var said = host.Talk(HostSim.HostId)!;
        Assert.Equal("herald", said.Npc);
        Assert.Equal(2, said.Lines.Count);
        Assert.StartsWith("Greetings, Drifter.", said.Lines[0]);
        Assert.StartsWith("That tool you brought with you", said.Lines[1]);
        Assert.True(inv.Quests.Done(First));
        Assert.Equal(new QuestProgress(Second, 0, 0, false, true), inv.Quests.Find(Second));
        Assert.Null(QuestRules.Mark(inv.Quests, herald));   // nothing to speak about until the logs are in

        // Spoken to meanwhile, it reminds you.
        Assert.Equal(new[] { "Return to me when you have gathered 20 Logs." }, host.Talk(HostSim.HostId)!.Lines);

        // Logs of any tree count; at 20 the objective is done and the Herald wears the green star.
        inv.Add(ItemId.OakLog, 12);
        inv.Add(ItemId.PineLog, 7);
        Tick(host);
        var step = QuestCatalog.Find(Second)!.Steps[0];
        Assert.Equal(19, QuestRules.CountOf(inv, step, inv.Quests.Find(Second)!.Value));
        Assert.Equal(0, inv.Quests.Find(Second)!.Value.Step);
        inv.Add(ItemId.MapleLog, 1);
        Tick(host);
        Assert.Equal(1, inv.Quests.Find(Second)!.Value.Step);
        Assert.Equal(QuestCategory.Tutorial, QuestRules.Mark(inv.Quests, herald));
        inv.Remove(ItemId.OakLog, 12);   // using the logs afterwards takes nothing back
        Tick(host);
        Assert.Equal(1, inv.Quests.Find(Second)!.Value.Step);

        said = host.Talk(HostSim.HostId)!;
        Assert.StartsWith("Well done.", Assert.Single(said.Lines));
        Assert.True(inv.Quests.Done(Second));
        Assert.Empty(inv.Quests.Active);
        // With no quest to speak of, it says what it always said.
        Assert.Equal(herald.Idle, host.Talk(HostSim.HostId)!.Lines);
        Assert.Null(QuestRules.Mark(inv.Quests, herald));
    }

    [Fact]
    public void TalkingNeedsTheNpcNear()
    {
        var host = NewHost();
        Tick(host);
        var s = host.States[HostSim.HostId];
        s.X += 200f;
        host.SetState(HostSim.HostId, s);
        Assert.Null(host.Talk(HostSim.HostId));
        Assert.False(host.InventoryOf(HostSim.HostId)!.Quests.Done(First));
    }

    [Fact]
    public void QuestsAreSavedWithThePlayerAndSentWithTheirItems()
    {
        var host = NewHost();
        Tick(host);
        host.Talk(HostSim.HostId);
        host.TrackQuest(HostSim.HostId, Second, false);
        var inv = host.InventoryOf(HostSim.HostId)!;
        var back = Inventory.Decode(inv.Encode())!;
        Assert.True(inv.Quests.SameAs(back.Quests));
        Assert.Equal(inv.Rows, back.Rows);

        var save = WorldSave.Decode(host.ToSave().Encode())!;
        var q = save.Players.Single(p => p.IsHost).Inventory.Quests;
        Assert.True(q.Done(First));
        Assert.Equal(new QuestProgress(Second, 0, 0, false, false), q.Find(Second));

        // An inventory with no quests is the bytes it always was.
        var plain = Inventory.Starter();
        Assert.Equal(2 + 5, plain.Encode().Length);
    }

    static QuestDef Quest(string id, params ObjectiveDef[] steps) => new() { Id = id, Name = id, Steps = steps.ToList() };

    [Fact]
    public void CraftsAndKillsAreCountedFromWhenTheirObjectiveStartsAndRewardsAreGiven()
    {
        var quests = new List<QuestDef>
        {
            Quest("make", new ObjectiveDef { Kind = ObjectiveKind.Craft, Item = "OakBeam", Count = 3 }, new ObjectiveDef { Kind = ObjectiveKind.Slay, Mob = "Spork", Count = 2 }),
        };
        quests[0].RewardXp = 25;
        quests[0].RewardItems.Add(new QuestReward("Torch", 4));
        var inv = new Inventory();
        Assert.Equal(0, QuestRules.Refresh(inv, out bool changed, quests));
        Assert.True(changed);
        Assert.False(QuestRules.Note(inv, ObjectiveKind.Slay, "Spork", 1, quests));   // not its turn yet
        Assert.True(QuestRules.Note(inv, ObjectiveKind.Craft, "OakBeam", 2, quests));
        Assert.False(QuestRules.Note(inv, ObjectiveKind.Craft, "OakPlanks", 2, quests));
        Assert.True(QuestRules.Note(inv, ObjectiveKind.Craft, "OakBeam", 5, quests));
        QuestRules.Refresh(inv, out _, quests);
        Assert.Equal(new QuestProgress("make", 1, 0, false, true), inv.Quests.Find("make"));
        QuestRules.Note(inv, ObjectiveKind.Slay, "Spork", 1, quests);
        QuestRules.Note(inv, ObjectiveKind.Slay, "Spork", 1, quests);
        Assert.Equal(25, QuestRules.Refresh(inv, out _, quests));
        Assert.True(inv.Quests.Done("make"));
        Assert.Equal(4, inv.Count(ItemId.Torch));
        Assert.Equal(0, QuestRules.Refresh(inv, out changed, quests));   // and only once
        Assert.False(changed);
    }

    [Fact]
    public void AQuestWaitsForTheOneItComesAfterAndForItsGiver()
    {
        var a = Quest("a", new ObjectiveDef { Kind = ObjectiveKind.Gather, Item = "Rock", Count = 2 });
        var b = Quest("b", new ObjectiveDef { Kind = ObjectiveKind.Talk, Npc = "herald", Lines = { "B done." } });
        b.After = "a"; b.Giver = "herald"; b.Offer.Add("Here is B."); b.Category = QuestCategory.Side;
        var quests = new List<QuestDef> { a, b };
        var inv = new Inventory();
        QuestRules.Refresh(inv, out _, quests);
        Assert.False(inv.Quests.Has("b"));
        Assert.Null(QuestRules.Mark(inv.Quests, Npcs.Herald, quests));
        inv.Add(ItemId.Rock, 2);
        QuestRules.Refresh(inv, out _, quests);
        Assert.True(inv.Quests.Done("a"));
        Assert.False(inv.Quests.Has("b"));   // its giver has to be spoken to
        Assert.Equal(QuestCategory.Side, QuestRules.Mark(inv.Quests, Npcs.Herald, quests));
        QuestRules.Talk(inv, Npcs.Herald, out var said, quests);
        Assert.Equal(new[] { "Here is B.", "B done." }, said.Lines);   // given, and its first objective was to speak with them
        Assert.True(inv.Quests.Done("b"));
    }

    [Fact]
    public void QuestFilesRoundTripAndSayWhatIsWrongWithThem()
    {
        var q = QuestCatalog.Find(Second)!;
        var back = QuestDef.FromJson(q.ToJson())!;
        Assert.Equal(q.ToJson(), back.ToJson());
        Assert.Equal("Use your Hatchet to gather 20 Logs from trees", back.Steps[0].Label);
        Assert.Equal("Speak with the Herald of Serenity", QuestCatalog.Find(First)!.Steps[0].Label);
        Assert.Equal("Gather 5 Rock", new ObjectiveDef { Kind = ObjectiveKind.Gather, Item = "Rock", Count = 5 }.Label);
        Assert.Null(QuestDef.FromJson("{}"));
        Assert.Null(QuestDef.FromJson("not json"));

        var bad = Quest("bad id!", new ObjectiveDef { Kind = ObjectiveKind.Talk }, new ObjectiveDef { Kind = ObjectiveKind.Gather, Item = "Nope" });
        bad.After = "nowhere"; bad.Giver = "nobody";
        Assert.Equal(5, bad.Problems(_ => false).Count);
    }

    [Fact]
    public void QuestMessagesRoundTrip()
    {
        var speech = SpeechMsg.Decode(new SpeechMsg("herald", new[] { "One.", "Two." }).Encode()[1..])!.Value;
        Assert.Equal("herald", speech.Npc);
        Assert.Equal(new[] { "One.", "Two." }, speech.Lines);
        Assert.Equal(new TrackQuestMsg("a", true), TrackQuestMsg.Decode(new TrackQuestMsg("a", true).Encode()[1..]));
        Assert.Equal(new[] { "{}" }, QuestsMsg.Decode(new QuestsMsg(new[] { "{}" }).Encode()[1..])!.Value.Files);
        Assert.Equal(new[] { 34, 35, 36, 37 }, new[] { (int)Msg.Talk, (int)Msg.Speech, (int)Msg.TrackQuest, (int)Msg.Quests });
    }
}
