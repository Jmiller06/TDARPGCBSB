using Driftlanders.Client;
using Velopack;

// Must run first: when Setup.exe or the updater starts the game to install,
// update or uninstall it, Velopack handles that here and exits.
// It is not to apply a waiting download on its own: updating is up to the player (0.5.2).
VelopackApp.Build().SetAutoApplyOnStartup(false).Run();

var options = LaunchOptions.Parse(args);
using var game = new DriftGame(options);
game.Run();
