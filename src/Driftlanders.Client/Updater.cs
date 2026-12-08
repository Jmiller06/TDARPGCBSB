using System;
using System.Threading.Tasks;
using Velopack;
using Velopack.Sources;

namespace Driftlanders.Client;

/// <summary>
/// Keeps an installed copy of the game up to date from the GitHub repo's
/// Releases. At start it asks GitHub for the newest release, downloads it in
/// the background, and (from the menu) restarts into it. A copy that wasn't
/// installed with Setup.exe (a dev build run with `dotnet run`) does nothing.
/// </summary>
public sealed class Updater
{
    public const string RepoUrl = "https://github.com/Jmiller06/TDARPGCBSB";

    /// <summary>One line for the menu: what the updater is doing, or "" when there's nothing to say.</summary>
    public string Status { get; private set; } = "";

    /// <summary>An update is downloaded: call ApplyAndRestart when it's a good moment (not mid-game).</summary>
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
        Task.Run(CheckAndDownload);
    }

    async Task CheckAndDownload()
    {
        try
        {
            _update = await _manager!.CheckForUpdatesAsync();
            if (_update == null) { Status = ""; return; }
            string v = _update.TargetFullRelease.Version.ToString();
            Status = $"Downloading update {v}...";
            await _manager.DownloadUpdatesAsync(_update, p => Status = $"Downloading update {v}... {p}%");
            Status = $"Update {v} ready, restarting...";
            ReadyToRestart = true;
        }
        catch (Exception e)
        {
            Console.WriteLine($"[drift] update check failed: {e.Message}");
            Status = "";
        }
    }

    /// <summary>
    /// Swaps in the downloaded version and starts the game again. If this is
    /// never called (the player went straight into a game), Velopack applies
    /// the download the next time the game starts.
    /// </summary>
    public void ApplyAndRestart()
    {
        if (!ReadyToRestart || _manager == null || _update == null) return;
        ReadyToRestart = false;
        try { _manager.ApplyUpdatesAndRestart(_update); }
        catch (Exception e) { Console.WriteLine($"[drift] could not apply update: {e.Message}"); Status = ""; }
    }
}
