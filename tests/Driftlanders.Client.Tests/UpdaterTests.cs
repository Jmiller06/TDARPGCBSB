using Driftlanders.Core.Save;
using Xunit;

namespace Driftlanders.Client.Tests;

/// <summary>Asking before an update, and knowing when one can't load old saves (Miller, 0.5.2).</summary>
public class UpdaterTests
{
    [Theory]
    [InlineData("Loads saves from format 3 on.\n", 3, false)]
    [InlineData("Loads saves from format 2 on.", 3, false)]
    [InlineData("New things.\n\nLoads saves from format 4 on.", 3, true)]
    [InlineData("Loads saves from format 6 on.", 3, true)]   // releases in between were skipped
    [InlineData("", 3, false)]
    [InlineData(null, 3, false)]
    public void AReleaseBreaksSavesWhenItsOldestFormatIsNewerThanOurs(string? notes, int mine, bool breaks) =>
        Assert.Equal(breaks, Updater.BreaksSavesIn(notes, mine));

    [Fact]
    public void ThisVersionLoadsItsOwnSaves() => Assert.InRange(WorldSave.OldestReadable, 1, WorldSave.FormatVersion);

    [Fact]
    public void NothingIsDownloadedUntilThePlayerSaysYes()
    {
        var updater = new Updater();
        updater.Offer("1.2.3", breaksSaves: true);
        Assert.Equal(("1.2.3", true, "", false), (updater.Offered, updater.BreaksSaves, updater.Status, updater.ReadyToRestart));
        updater.Accept();
        Assert.Null(updater.Offered);
        Assert.Contains("1.2.3", updater.Status);
    }
}
