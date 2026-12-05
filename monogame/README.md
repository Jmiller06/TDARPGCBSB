# The Drift, isometric prototype (MonoGame)

An alternate take on Milestone 0, built to compare against the Godot 4
top-down prototype in the rest of this repository. Same game, same rules,
different engine and camera:

- **Isometric** view (2:1 diamond tiles) instead of top-down 3/4.
- **MonoGame 3.8 (DesktopGL)** instead of Godot. Plain C#, plain `dotnet run`.
- **Shared rules.** It uses the exact same `src/Drift.Core` project as the Godot
  version (world generation, movement, falling, day/night, snapshots, client
  prediction). Only drawing, input and networking are new, so the comparison is
  about engine and camera, not about the rules.

| Day | Night, two players |
| --- | --- |
| ![Day](docs/day.png) | ![Night](docs/night-two-players.png) |
| ![Zoomed out](docs/zoomed-out.png) | ![Falling](docs/falling.png) |

What's in it, same as the Godot prototype:

- An endless seeded sky of floating islands, with cliff faces hanging under
  their front edges and two layers of cloud sea drifting far below.
- Walking (WASD, arrows or a gamepad stick). Up on the keyboard walks straight
  up the screen. Walk off an edge and you drop into the clouds, lose 15 HP and
  reappear at the last safe spot; at 0 HP you're sent back to the start island.
- An 8 minute day and night cycle with no sun. Nights are truly dark; every
  player carries a lantern that lights a pool of ground around them.
- Host or join, 2 to 8 players, host-authoritative with client prediction.

## Run it on Windows

You need the **.NET 8 SDK** once (skip if you already set it up for the Godot
version): <https://dotnet.microsoft.com/download/dotnet/8.0>, the **SDK** for
Windows x64. A newer SDK (9 or 10) also works. Nothing else: MonoGame comes
from NuGet automatically and there is no content pipeline to install.

Then, in PowerShell:

```powershell
cd path\to\TDARPGCBSB\monogame\DriftIso
dotnet run
```

The first run downloads packages and builds (about a minute). A window opens
with the menu: click **Host a world** (or press F1).

Or open `monogame\DriftIso.sln` in Visual Studio or Rider, set **DriftIso** as
the startup project and press F5.

### Try multiplayer on one PC

Build once, then start two copies in two PowerShell windows:

```powershell
cd path\to\TDARPGCBSB\monogame\DriftIso
dotnet build
dotnet run --no-build -- --host
```

```powershell
cd path\to\TDARPGCBSB\monogame\DriftIso
dotnet run --no-build -- --join=127.0.0.1
```

(`--no-build` stops the two copies fighting over the build output.)

### Play with friends

- Same house or LAN: you host; they type your PC's local IP into the menu's
  address line (run `ipconfig` and look for *IPv4 Address*) and click **Join**.
- Over the internet: forward **UDP port 7777** on your router to your PC, and
  friends join with your public IP.
- The first time you host, Windows Firewall asks whether `DriftIso` may use the
  network: allow it on private networks.
- To hand friends a build: `dotnet publish -c Release -r win-x64 --self-contained`
  and zip the `bin\Release\net8.0\win-x64\publish` folder. They don't need .NET.

This version and the Godot version can't play together (different network
libraries), but they generate the same islands from the same seed.

### Controls

| Key | Does |
| --- | --- |
| WASD / arrows / left stick | Move |
| Z | Zoom out to see nearby islands |
| T (hold, host only) | Speed up time to see night fall |
| F3 | Debug overlay (seed, tile, island, ping, prediction) |
| F11 | Fullscreen |
| Esc | Leave the world (quits from the menu) |

### Command-line options

Same as the Godot version, after `--`: `--host`, `--join=IP`, `--port=7777`,
`--seed=N`, `--time=0.5` (0 midnight, 0.5 noon), `--zoom=0.5`, `--bot` or
`--bot=edge`, `--log`, `--quit-after=SECONDS`, `--screenshot=PATH`, plus
`--windowed=1600x900`. Example: `dotnet run -- --host --seed=42 --time=0.9`.

## How the code is laid out

```
monogame/
  DriftIso.sln          Opens the game, Drift.Core and both test projects
  DriftIso/
    Program.cs          Entry point
    DriftGame.cs        MonoGame Game: menu, render targets, lighting, HUD
    GameSession.cs      Host/client loop (port of the Godot GameSession)
    NetLink.cs          LiteNetLib wrapper: host, join, send bytes
    WorldRenderer.cs    Sky, cloud sea, islands and players in draw order
    Iso.cs              The isometric projection and input mapping
    TerrainCache.cs     Caches generated tiles per chunk
    Art.cs              Placeholder textures, drawn in code at startup
    PixelFont.cs        Tiny built-in 5x7 font
  DriftIso.Tests/       Tests for the projection maths
../src/Drift.Core       Shared game rules (unchanged)
```

Things worth knowing when comparing the two:

- **Isometric is only a projection.** The world is still the core's square tile
  grid; `Iso.ToScreen` turns it into diamonds and `Iso.ScreenDirToWorld` turns
  "up on the keyboard" into a world direction, so the same `PlayerSim` drives
  both versions.
- **Draw order** is the main extra cost of isometric. `WorldRenderer` draws
  tiles one diagonal at a time, back to front, and slots each player in just
  in front of the diagonal under their feet, so nearer cliffs hide players
  behind them (including someone falling off the far side of an island).
  Taller things later (trees, walls, buildings) will need the same sorting,
  and art for them must be drawn in isometric too.
- **What MonoGame needed by hand** that Godot gave for free: the networking
  library (LiteNetLib, reliable UDP), the fixed 30 Hz tick loop, a light map
  for night (a render target multiplied over the scene), text (a bitmap font,
  since there's no content pipeline yet), and the menu.
- **Placeholder art** is generated in `Art.cs`. To use real art, load PNGs with
  `Texture2D.FromFile` there and keep the sizes: tile tops are 32x16 diamonds,
  cliff faces 16 px wide, the player 16x24 with feet at the bottom centre.

Run all tests from the `monogame` folder with `dotnet test`.
