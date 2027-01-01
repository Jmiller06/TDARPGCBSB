using Driftlanders.Client;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Talking to the Herald (Miller, 0.4.3): E or a click goes on, Escape backs out.</summary>
public class DialogueBoxTests
{
    [Fact]
    public void ALineWritesItselfOutAPressShowsItAllThenGoesOnAndTheLastPressCloses()
    {
        var box = new DialogueBox();
        box.Start(new Dialogue(Driftlanders.Core.Quests.Npcs.Herald.Name, Driftlanders.Core.Quests.Npcs.Herald.Portrait, Driftlanders.Core.Quests.Npcs.Herald.Idle));
        Assert.Equal("BE NOT AFRAID.", box.CurrentLine);
        box.Advance();                       // shows the rest of the first line
        Assert.Equal(0, box.Line);
        box.Advance();                       // on to the second
        Assert.Equal(1, box.Line);
        Assert.StartsWith("WELCOME, DRIFTER.", box.CurrentLine);
        box.Update(10f);                     // all written out
        box.Advance();                       // the end
        Assert.False(box.Open);
    }

    [Fact]
    public void EscapeClosesAtAnyLine()
    {
        var box = new DialogueBox();
        box.Start(new Dialogue(Driftlanders.Core.Quests.Npcs.Herald.Name, Driftlanders.Core.Quests.Npcs.Herald.Portrait, Driftlanders.Core.Quests.Npcs.Herald.Idle));
        box.Close();
        Assert.False(box.Open);
    }
}
