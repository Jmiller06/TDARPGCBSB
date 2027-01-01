using System;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Driftlanders.Core.Save;
using Velopack;
using Velopack.Sources;

namespace Driftlanders.Client;

/// <summary>
/// Keeps an installed copy of the game up to date from the GitHub repo's
/// Releases. At start it asks GitHub for the newest release; the title screen
/// then asks the player, and only on their yes is it downloaded and restarted
/// into (Miller, 0.5.2). A copy that wasn't installed with Setup.exe (a dev
/// build run with `dotnet run`) does nothing.
/// </summary>
public sealed class Updater
{
    public const string RepoUrl = "https://github.com/Jmiller06/TDARPGCBSB";

    /// <summary>One line for the menu: what the updater is doing, or "" when there's nothing to say.</summary>
    public string Status { get; private set; } = "";

    /// <summary>The newer version on offer, until the player says yes to it; null when there is none.</summary>
    public string? Offered { get; private set; }

    /// <summary>The offered version can't load the worlds this one saves.</summary>
    public bool BreaksSaves { get; private set; }

    /// <summary>The update the player said yes to is downloaded: call ApplyAndRestart when it's a good moment (not mid-game).</summary>
    public bool ReadyToRestart { get; private set; }

    UpdateManager? _manager;
    UpdateInfo? _update;

    /// <summary>Starts the check in the background. Never throws: no network just means no update today.</summary>
    public void Start()
    {
        try
        {
            _manager = new UpdateManager(new GithubSource(RepoUrl, accessToken: null, prerelease: false));
            if (!_manager.IsInstalled) return;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[drift] updater unavailable: {e.Message}");
            return;
        }
        Status = "Checking for updates...";
        Task.Run(Check);
    }

    async Task Check()
    {
        try
        {
            _update = await _manager!.CheckForUpdatesAsync();
            Status = "";
            if (_update?.TargetFullRelease is { } release) Offer(release.Version.ToString(), BreaksSavesIn(release.NotesMarkdown));
        }
        catch (Exception e)
        {
            Console.WriteLine($"[drift] update check failed: {e.Message}");
            Status = "";
        }
    }

    /// <summary>Puts a version on offer. (Called from outside only as a test aid: with no real update behind it, a yes does nothing.)</summary>
    public void Offer(string version, bool breaksSaves)
    {
        BreaksSaves = breaksSaves;
        Offered = version;
    }

    /// <summary>The player said yes: downloads the update, after which the title screen restarts into it.</summary>
    public void Accept()
    {
        if (Offered is not { } version) return;
        Offered = null;
        Status = $"Downloading update {version}...";
        if (_update != null) Task.Run(() => Download(version));
    }

    async Task Download(string version)
    {
        try
        {
            await _manager!.DownloadUpdatesAsync(_update!, p => Status = $"Downloading update {version}... {p}%");
            Status = $"Update {version} ready, restarting...";
            ReadyToRestart = true;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[drift] update download failed: {e.Message}");
            Status = "The update could not be downloaded.";
            Offered = version;   // the button is there to try again
        }
    }

    /// <summary>Swaps in the downloaded version and starts the game again.</summary>
    public void ApplyAndRestart()
    {
        if (!ReadyToRestart || _manager == null || _update == null) return;
        ReadyToRestart = false;
        try { _manager.ApplyUpdatesAndRestart(_update); }
        catch (Exception e) { Console.WriteLine($"[drift] could not apply update: {e.Message}"); Status = ""; }
    }

    /// <summary>
    /// Does a release with these notes fail to load the worlds this version saves? The release workflow writes the oldest
    /// save format a version loads (<see cref="WorldSave.OldestReadable"/>) into its notes, as "Loads saves from format 3 on."
    /// Each version is compared with this one directly, so a break is seen across skipped releases too. Releases from before 0.5.2 don't say.
    /// </summary>
    public static bool BreaksSavesIn(string? notes, int mine = WorldSave.FormatVersion) =>
        Regex.Match(notes ?? "", @"Loads saves from format (\d{1,9}) on") is { Success: true } m && int.Parse(m.Groups[1].Value) > mine;
}
