using System.Reflection;

namespace Driftlanders.Client;

/// <summary>
/// The game's version, from &lt;Version&gt; in Driftlanders.Client.csproj. Releases are
/// built from it, the updater compares against it, and a host only lets in
/// players on the same one.
/// </summary>
public static class GameVersion
{
    public static readonly string Current = Read();

    static string Read()
    {
        var v = typeof(GameVersion).Assembly.GetName().Version;
        return v == null ? "0.0.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }
}
