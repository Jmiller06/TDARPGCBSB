using Drift.Iso;

var options = LaunchOptions.Parse(args);
using var game = new DriftGame(options);
game.Run();
