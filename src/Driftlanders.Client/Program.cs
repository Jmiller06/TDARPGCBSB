using Driftlanders.Client;
using Velopack;

// Must run first: when Setup.exe or the updater starts the game to install,
// update or uninstall it, Velopack handles that here and exits.
VelopackApp.Build().Run();

var options = LaunchOptions.Parse(args);
using var game = new DriftGame(options);
game.Run();
