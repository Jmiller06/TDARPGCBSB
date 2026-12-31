using System.IO;
using Driftlanders.Client;
using Driftlanders.Core.Items;
using Xunit;

namespace Driftlanders.Client.Tests;

public class OptionsFileTests
{
    [Fact]
    public void VolumesAndNameShareTheOptionsFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "drift-options-" + Path.GetRandomFileName());
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "options.txt"), "name=Miller\n");
        GameData.Dir = dir;

        Assert.Equal("Miller", GameData.DisplayName);
        Assert.Equal(0.7f, GameData.GetVolume("volume_music", 0.7f));   // not set yet: the default
        Assert.Null(GameData.SetVolume("volume_music", 0.4f));
        Assert.Null(GameData.SaveDisplayName("Io"));

        var lines = File.ReadAllLines(Path.Combine(dir, "options.txt"));
        Assert.Contains("name=Io", lines);
        Assert.Contains("volume_music=0.4", lines);
        Assert.Equal(0.4f, GameData.GetVolume("volume_music", 0.7f), 3);
        Assert.Equal(1f, GameData.GetVolume("volume_master", 2f));       // clamped
    }

    [Fact]
    public void FavoritesAreKeptInTheOptionsFile()
    {
        var dir = Path.Combine(Path.GetTempPath(), "drift-options-" + Path.GetRandomFileName());
        GameData.Dir = dir;
        GameData.Favorites = new() { ItemId.OakWall, ItemId.Torch };
        Assert.True(GameData.Favorites.SetEquals(new[] { ItemId.Torch, ItemId.OakWall }));
        Assert.Contains(File.ReadAllLines(Path.Combine(dir, "options.txt")), l => l.StartsWith("favorites="));
        GameData.Favorites = new();
        Assert.Empty(GameData.Favorites);
    }
}
