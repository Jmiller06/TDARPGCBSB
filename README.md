# Driftlanders

A co-op sandbox ARPG set in the Drift, an endless cloudy sky realm of floating
islands. Plan: [Sandbox ARPG plan](https://claude.ai/artifact/T12ZkiS1nwYEYuFEDgYLT4).

Built with MonoGame 3.8 (DesktopGL), a 3/4 view of a hex
grid (flat-top hexes, 32x16 on screen), plain C# and plain `dotnet run`. Game rules (world generation,
movement, falling, day/night, snapshots, client prediction) live in the
engine-free `src/Driftlanders.Core` project; `src/Driftlanders.Client` only draws, reads input and
does networking.

| Day | Night, two players |
| --- | --- |
| ![Day](docs/day.png) | ![Night](docs/night-two-players.png) |
| ![Zoomed out](docs/zoomed-out.png) | ![Falling](docs/falling.png) |
| ![Oak groves](docs/trees.png) | ![Chopping and planting](docs/chopping.png) |
| ![Inventory](docs/inventory.png) | ![Building with logs](docs/building.png) |

What's in it:

- An endless seeded sky of floating islands on a hex grid, with cliff faces
  hanging under their front edges and two layers of cloud sea drifting far below.
- Walking (WASD, arrows or a gamepad stick). Up on the keyboard walks straight
  up the screen. Walk off an edge and you drop into the clouds, lose 15 HP and
  reappear at the last safe spot; at 0 HP you're sent back to the start island.
- Oak trees in three heights, growing in groves on grass (never on edges or
  near the spawn point). Trunks block movement and you slide around them;
  a canopy turns see-through when someone is behind it.
- **Inventory and toolbar.** Press **I** for the inventory: a list with
  filters (All, Tools, Materials, Seeds; click or Tab). Drag an item onto the
  toolbar, or hover it and press a number to put it in that slot. The toolbar
  has 10 slots, 1 to 9 then 0; pick one with the number keys or mouse wheel.
  Drag a slot onto another to swap, off the bar (or right-click) to clear.
- **Height.** The world is hex columns: the ground rises in gentle 1 and 2
  block plateaus (flat around the spawn point). Walking up a block needs a
  jump (**Space**, peaks a little over one block); walking off a ledge just
  drops you. Everything natural is hexagonal: islands, tiles, tree crowns,
  clouds and log blocks.
- **Selection.** The face under the mouse is selected whenever it's within
  3 hexes of you and within 3 levels of your height, whatever item you hold:
  the top of the ground or of a log, a log's front walls, the island's own
  side walls and cliff edges, or (pointing just beside a log, or at the
  grass around its base) that side of the log. The outline is green when the
  item would do something there, red when a log or acorn can't go there,
  pale otherwise. Click or press **E** to use the item on it: the axe chops
  the tree or takes that log back, an acorn plants, a log goes against the
  face. With the mouse off the world (or on a gamepad), tools act on what
  you face.
- **Building.** Logs go on top of or beside whatever you select, so you can
  build walls, overhangs and bridges out over the sky (a block just needs
  to touch another block or the ground). Each log is half a tile wide,
  about a tree trunk's girth, and one level tall, and it collides like a
  post: you can walk between two side by side, and along the tops of a row
  of them. A see-through ghost shows where the next one goes. You bump your
  head on low ones and fit under anything two levels up. Logs and higher
  ground that hide you turn see-through, like tree canopies.
- **Shadows.** A log with open space under it casts its hex shadow straight
  down (light is overhead), fainter the bigger the drop.
- **Height shading.** Each level down is drawn 10% darker (full brightness
  from 2 levels up), so plateaus and stacks read apart.
- **Worn Hatchet.** Everyone starts with one (shovels and pickaxes are crafted from a stick and 5 rocks). Use it facing a tree (E or
  left click) to chop: small oaks take 3 hits, medium 4, tall 5. A felled oak
  gives 2, 3 or 5 Oak Logs by height, plus one Oak Acorn.
- **Sporks and combat.** Sporks, six-legged wild pigs, turn up by day in
  clumps of one to three. They amble about and root in the ground. Click with
  a hatchet when nothing to chop is under the mouse and it swings through the
  air toward the mouse (E swings the way you face). A Worn Hatchet fells a
  Spork in 5 hits; a Fero Hatchet hits 20% harder. A Spork that is hit runs
  for a few seconds; hit one while it is facing you and it gores you for 10
  health first. A dead one drops **Raw Spam**: hold it and click or press
  E to eat it for 5 health.
- **Oak Acorn.** Use it on open inland grass to plant a sapling; one in-game
  day later (8 minutes, or hold T) it grows into an oak. The tile you're
  aiming at is outlined (green: you can plant there, red: you can't).
- Chopping and planting are host-authoritative and synced to everyone,
  including players who join later. Items aren't saved yet: leaving a world
  loses them.
- An 8 minute day and night cycle with no sun. Nights are truly dark; every
  player carries a lantern that lights a pool of ground around them.
- **Single player** (offline, no network at all), or host or join co-op with
  2 to 8 players, host-authoritative with client prediction.

## Run it on Windows

You need the **.NET 8 SDK** once: <https://dotnet.microsoft.com/download/dotnet/8.0>, the **SDK** for
Windows x64. A newer SDK (9 or 10) also works. Nothing else: MonoGame comes
from NuGet automatically and there is no content pipeline to install.

Then, in PowerShell:

```powershell
cd path\to\TDARPGCBSB\src\Driftlanders.Client
dotnet run
```

The first run downloads packages and builds (about a minute). A window opens
with the menu: click **Single player** (or press F1) to play offline, or
**Host a world** (F2) to let friends join.

Or open `Driftlanders.sln` in Visual Studio or Rider, set **Driftlanders.Client** as
the startup project and press F5.

### Try multiplayer on one PC

Build once, then start two copies in two PowerShell windows:

```powershell
cd path\to\TDARPGCBSB\src\Driftlanders.Client
dotnet build
dotnet run --no-build -- --host
```

```powershell
cd path\to\TDARPGCBSB\src\Driftlanders.Client
dotnet run --no-build -- --join=127.0.0.1
```

(`--no-build` stops the two copies fighting over the build output.)

### Play with friends

- Same house or LAN: you host; they click **Join by IP** (F3) and type or
  paste (Ctrl+V) your PC's local IP into the box (run `ipconfig` and look for
  *IPv4 Address*), then click **Join**.
- Over the internet: when you host, the game asks your router to open
  **UDP port 7777** by itself (UPnP). The Esc menu says whether that worked and
  shows the address to give your friends, with a **Copy my IP** button. If it
  says the port could not be opened, forward UDP 7777 to your PC on the router
  by hand. `--no-upnp` turns the automatic try off.
- The first time you host, Windows Firewall asks whether `DriftIso` may use the
  network: allow it on private networks.
- To hand friends a build: `dotnet publish -c Release -r win-x64 --self-contained`
  and zip the `bin\Release\net8.0\win-x64\publish` folder. They don't need .NET.

### Controls

| Key | Does |
| --- | --- |
| WASD / arrows / left stick | Move |
| E / left click | Use the selected item on the selected hex (chop, plant, place a log) |
| Space / gamepad A | Jump |
| 1 to 0, mouse wheel | Pick a toolbar slot |
| I | Inventory (Tab: next filter, Esc: close) |
| Z | Zoom out to see nearby islands |
| T (hold, single player or host) | Speed up time to see night fall |
| F3 | Debug overlay (seed, tile, island, ping, prediction) |
| F11 | Fullscreen |
| Esc | Leave the world (quits from the menu) |

### Command-line options

After `--`: `--solo` (single player), `--host`, `--join=IP`, `--port=7777`,
`--seed=N`, `--time=0.5` (0 midnight, 0.5 noon), `--zoom=0.5`, `--bot` or
`--bot=edge`, `--bot=chop` (chops trees and plants acorns), `--bot=build` (also stacks logs and builds a beam off one), `--logs=N` (start with N logs), `--mouse=x,y;x,y --click-every=0.4` (scripted clicks at view points), `--inventory`, `--demo-platforms` (Oak Platforms on the ground, on a post and beside a beam)
(start with it open), `--log`, `--quit-after=SECONDS`, `--screenshot=PATH`, plus
`--windowed=1600x900`. Example: `dotnet run -- --host --seed=42 --time=0.9`.

## Releases and auto update

Friends install the game once with `Driftlanders-win-Setup.exe` from the
repo's [Releases page](https://github.com/Jmiller06/TDARPGCBSB/releases).
After that the game updates itself: each time it starts it asks GitHub for
the newest release, downloads it while the menu is up, and restarts into it.
If you're already in a game by then, the update is applied the next time the
game starts. The version is shown in the menu's bottom-left corner.

To publish a new version:

1. Merge what you want released into `main`.
2. On GitHub: **Actions > Publish release > Run workflow**, type the new
   version (three numbers, bigger than the last one, for example `0.2.0`)
   and press **Run workflow**.
3. A few minutes later the release is on the Releases page and installed
   copies pick it up on their next start.

Good to know:

- The installer isn't code-signed, so Windows shows "Windows protected your
  PC" the first time; choose **More info > Run anyway**.
- A host only lets in players on the same version, and tells the others
  which version each side has.
- A copy run with `dotnet run` (not installed) never updates itself, and
  `--no-update` turns the check off. It uses [Velopack](https://velopack.io)
  (`Updater.cs`, `.github/workflows/release.yml`).

## How the code is laid out

```
Driftlanders.sln              Opens everything
src/Driftlanders.Core/        The rules, in plain C# with no engine types. Unit tested.
  World/                      Hex grid, island generation, ground and blocks (Blocks.cs is the block catalogue),
                              collision, trees, and WorldEdits (what players changed)
  Sim/                        PlayerSim (movement), ItemUse.* (what each item does), Drops, GravelFall,
                              HostSim (the host's side of a world: players, items, requests, ticks)
  Items/                      Item catalogue, inventory, recipes
  Net/                        Messages (one Encode/Decode per message), Snapshot, client prediction
  Save/                       WorldSave (the save file)
src/Driftlanders.Client/      The game window (MonoGame). Its exe is still called DriftIso.exe.
  Program.cs, DriftGame*.cs   Entry point; the Game class in parts: core, Menus, Play (input), Draw, Bots (test aids)
  GameSession.cs              One running world: wires HostSim or the client prediction to the network and the screen
  NetLink.cs                  LiteNetLib wrapper: host, join, send bytes
  WorldRenderer*.cs           Drawing in parts: core loop, Sky, Terrain, Walls, Actors
  UndergroundView.cs          Which ground is see-through when you are underground
  FacePicker.cs               What the mouse points at
  Ui.cs                       Toolbar and inventory panel
  Iso.cs, TerrainCache.cs     The 3/4 projection; cached generated columns
  Art*.cs, PixelFont.cs       Placeholder textures drawn in code; tiny built-in font
  DemoScenes.cs               The --demo-* test scenes
tests/Driftlanders.Core.Tests/    Rules tests, including CompatTests (a 0.1.1 save must keep loading)
tests/Driftlanders.Client.Tests/  Projection, mouse picking and wire layout tests
tools/                        ref-shots.sh + compare-shots.py (screenshots that must not change), coop-check.sh
```

Adding things:

- **A block:** append a value to `BlockKind`, add its line to `BlockCatalog` (`World/Blocks.cs`), give its item a
  line in `ItemCatalog` with `Places` set, and a picture in `Art.SolidBlockLook`.
- **An item or recipe:** a line in `ItemCatalog` or `RecipeCatalog`.
- **A network message:** a value in `Msg` and a record with `Encode`/`Decode` in `Net/Messages.cs`, then handle it in
  `GameSession.OnHostReceived` or `OnClientReceived`.
- **A host rule:** a method on `HostSim`, with a test in `HostSimTests` (no window or network needed).

Numbers in `ItemId`, `BlockKind`, `TileKind`, `EditKind` and `Msg` are stored in saves or sent over the network:
only ever append. Before changing the save format, give `WorldSave.Decode` a reader for the old one.

Things worth knowing:

- **The hex grid lives in the rules.** `Driftlanders.Core/World/Hex.cs` has the
  maths (axial q, r coordinates, pixel to hex, neighbours, distance). Players
  still move freely in pixels; the grid only decides what ground you're on,
  where trees stand and which hex you aim at. `Iso.ToScreen` just squashes
  the ground plane vertically for the 3/4 view.
- **Draw order.** `WorldRenderer` draws hexes one row at a time, back to
  front, and slots each player and tree in after the last row that starts
  above their feet, so nearer cliffs and trees hide things behind them
  (including someone falling off the far side of an island). Taller things
  later (walls, buildings) need the same sorting.
- **Built by hand** (no engine editor): the networking
  library (LiteNetLib, reliable UDP), the fixed 30 Hz tick loop, a light map
  for night (a render target multiplied over the scene), text (a bitmap font,
  since there's no content pipeline yet), and the menu.
- **Placeholder art** is generated in `Art.cs`. Trees can already be replaced
  without code: drop `oak_small.png`, `oak_medium.png`, `oak_tall.png` into
  `src/Driftlanders.Client/art/` (see the README there). For other art, load PNGs the same
  way in `Art.cs` and keep the sizes: tile tops are 32x16 flat-top hexes,
  a level of side faces 32x20 (south-west 8 px, south 16, south-east 8), the player 16x24 with feet at the bottom centre.

Run all tests from the repository folder with `dotnet test`. They also run on GitHub for every pull request.
