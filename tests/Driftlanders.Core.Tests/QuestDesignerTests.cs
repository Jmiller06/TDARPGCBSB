using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Driftlanders.Core.Items;
using Driftlanders.Core.Quests;
using Driftlanders.Core.Sim;
using Xunit;

namespace Driftlanders.Core.Tests;

/// <summary>
/// The Quest Designer (tools/quest-designer.html) carries the game's lists of NPCs, items, classes and creatures for
/// its pick-lists. This keeps them in step: it fails when the game has moved on, and run with DRIFT_UPDATE_TOOL=1 it
/// writes the new lists into the tool.
/// </summary>
public class QuestDesignerTests
{
    const string Open = "/*GAME-DATA*/", Close = "/*END-GAME-DATA*/";

    static string ToolPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Driftlanders.sln"))) dir = dir.Parent;
        return Path.Combine(dir!.FullName, "tools", "quest-designer.html");
    }

    static string GameData() => "\nconst GAME = " + JsonSerializer.Serialize(new
    {
        npcs = Npcs.All.Select(n => new { id = n.Id, name = n.Name }),
        items = ItemCatalog.All.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).Select(i => new { id = i.Id.ToString(), name = i.Name }),
        classes = Enum.GetValues<MaterialClass>().Where(c => c != MaterialClass.None).Select(c => new { id = c.ToString(), name = QuestText.ClassName(c) }),
        mobs = Enum.GetValues<MobKind>().Where(m => Npcs.Of(m) == null).Select(m => new { id = m.ToString(), name = QuestText.MobName(m) }),
    }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) + ";\n";

    [Fact]
    public void TheDesignersListsAreTheGames()
    {
        string path = ToolPath(), html = File.ReadAllText(path);
        int a = html.IndexOf(Open, StringComparison.Ordinal) + Open.Length, b = html.IndexOf(Close, StringComparison.Ordinal);
        Assert.True(a >= Open.Length && b > a);
        string want = GameData();
        if (html[a..b] != want && Environment.GetEnvironmentVariable("DRIFT_UPDATE_TOOL") == "1")
        {
            File.WriteAllText(path, html[..a] + want + html[b..]);
            return;
        }
        Assert.True(html[a..b] == want, "tools/quest-designer.html has old lists: run this test once with DRIFT_UPDATE_TOOL=1.");
        Assert.Contains($"SPEECH_CHARS = {QuestText.SpeechChars}, SPEECH_ROWS = {QuestText.SpeechRows}", html);
    }
}
