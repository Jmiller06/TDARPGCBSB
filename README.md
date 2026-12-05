# The Drift

A top-down co-op sandbox ARPG set in the Drift, an endless cloudy sky realm of
floating islands. Built with Godot 4 (.NET) and C#. Plan:
[Sandbox ARPG plan](https://claude.ai/artifact/T12ZkiS1nwYEYuFEDgYLT4).

This is the **Milestone 0 prototype**: the engine trial. What's in it:

- An endless sky of seeded floating islands (tiny to large), streamed in chunks
  around the camera, with cliff faces under their southern edges and a
  drifting cloud sea below.
- Walking (WASD, arrows or a gamepad stick). Walk off an edge and you fall into
  the clouds, lose 15 HP and reappear at the last safe spot; at 0 HP you're sent
  back to the start island.
- A day and night cycle (8 minutes) with no sun: the sky brightens and dims.
  Nights are truly dark, so each player carries a small lantern.
- Host or join over the network, 2 to 8 players. The host is authoritative;
  joining players predict their own movement so it feels instant.

![Two players](docs/screenshots/two-players.png)

## Run it on Windows

You need two downloads, once:

1. **Godot 4.7.2, .NET edition.** From <https://godotengine.org/download/windows/>
   pick **Godot Engine - .NET** (not the plain one). Unzip it anywhere, for
   example `C:\Godot`. There's no installer; you run the `.exe` inside.
2. **.NET 8 SDK.** From <https://dotnet.microsoft.com/download/dotnet/8.0>, the
   **SDK** for Windows x64. Run the installer. (A newer SDK such as .NET 9 or 10
   also works.)

Then:

1. Clone or download this repository.
2. Start `Godot_v4.7.2-stable_mono_win64.exe`. In the Project Manager click
   **Import**, browse to the repository's `game` folder, select
   `project.godot`, and click **Import** (or **Import & Edit**).
3. Wait for the first import to finish, then press **F5** (or the ▶ Play button
   at the top right). Godot builds the C# code the first time; this takes a few
   seconds.
4. In the menu click **Host a world**. You're on the start island.

### Try multiplayer on one PC

1. In the editor open **Debug > Customize Run Instances...**
2. Tick **Enable Multiple Instances** and set the count to **2**.
3. In the table, set instance 1's **Arguments** to `-- --host` and instance 2's
   to `-- --join=127.0.0.1`.
4. Press **F5**. Two windows open: one hosts, the other joins it.

### Play with friends

- Same house or LAN: you click **Host a world**; they type your PC's local IP
  (run `ipconfig` in PowerShell and look for *IPv4 Address*) and click **Join**.
- Over the internet: forward **UDP port 7777** on your router to your PC, and
  friends join with your public IP. (Steam networking or a relay is planned for
  later so nobody has to do this.)
- The first time you host, Windows Firewall asks whether Godot may use the
  network: allow it on private networks.

Everyone needs the same version of the game. They can run it from the editor
the same way, or you can export a Windows build for them (**Project > Export**,
add a Windows preset, and download export templates when Godot offers).

### Controls

| Key | Does |
| --- | --- |
| WASD / arrows / left stick | Move |
| Z | Zoom out to see nearby islands |
| T (hold, host only) | Speed up time to see night fall |
| F3 | Debug overlay (seed, tile, island, ping, prediction) |
| Esc | Leave the world |

## How the code is laid out

```
src/Drift.Core/        Game rules in plain C#. No Godot types allowed.
  World/               Seeded island generation (IslandWorld), noise, hashing
  Sim/                 Player movement and falling (PlayerSim), day/night clock
  Net/                 Snapshot format, client prediction, host input queue
tests/Drift.Core.Tests xUnit tests for the rules
game/                  The Godot project. Only drawing, input and networking.
  scripts/             GameSession (host/client loop), IslandRenderer, views, UI
  art/                 Placeholder art made by tools/make_placeholder_art.py
tools/                 Helper scripts
```

The split is the plan's "keep the engine choice reversible" rule: everything
that decides what happens lives in `Drift.Core` and is unit tested; Godot only
shows it. If Godot ever disappoints, the core moves to MonoGame as is.

Networking in one paragraph: the host runs the simulation at a fixed 30 ticks
a second and sends every client a small snapshot each tick. Clients send only
their inputs. A client moves its own player immediately using the same
`PlayerSim` code, then, when a snapshot arrives, takes the host's position and
replays the inputs the host hasn't seen yet (`ClientPrediction`). Other players
are drawn about 100 ms in the past, smoothly between two snapshots. The world
itself is never sent: everyone generates the same islands from the seed.

Open `game/TheDrift.sln` in Visual Studio or Rider to work on the code. To run
the tests: `dotnet test tests/Drift.Core.Tests`.

### Command-line options

Pass these after `--` (for example in Customize Run Instances, or
`Godot.exe --path game -- --host --seed=42`): `--host`, `--join=IP`,
`--port=7777`, `--seed=N`, `--time=0.5` (0 midnight, 0.5 noon), `--zoom=0.5`,
`--bot` or `--bot=edge` (walks by itself), `--log`, `--quit-after=SECONDS`,
`--screenshot=PATH`. See `game/scripts/LaunchOptions.cs`.

## Placeholder art

`tools/make_placeholder_art.py` draws everything in `game/art/`. Swap in real
art (PixelLab or an asset pack) by replacing those PNGs with the same sizes:
`tiles.png` is a row of 16x16 tiles in the order grass, dark grass, flowers,
dirt, stone, cliff face, lower cliff; `player.png` is 16x16 and is tinted per
player, so lighter is better.
