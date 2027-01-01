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

What's in it (0.3):

- **The Drift.** An endless seeded sky of floating islands on a hex grid: a big starting island with a few
  neighbours in sight, cliffs hanging under their edges, cloud seas far below. An 8 minute day and night with no
  sun; nights are dark, and torches and your lantern light them.
- **A world of blocks.** The ground is hex columns of grass, dirt, gravel and stone that you can dig anywhere
  with a shovel or pickaxe, down into tunnels and shafts (the view cuts away so you can see yourself underground).
  Gravel falls. Ores: Incendium and Fero.
- **Building.** Oak and stone come in the same families: blocks (logs, beams, posts, pillars), platforms, floors
  laid a part of a tile at a time, walls, fences and window frames run between two tiles, doors and gates, stair
  blocks and wall stairs, torches standing or hung on a face. The face under the mouse is always selected; a ghost
  shows what you are about to place.
- **Crafting.** Recipes in the inventory (I), some needing a station near you: Workbench, Masonry Slab, and a
  Stone Kiln that burns Charcoal or Incendium to cook and smelt.
- **Creatures.** Sporks, six-legged wild pigs, wander by day, can be fed Grub Roots, follow you, mate and have
  babies; Doom Droppers, stone skulls, fall on you from the sky. Hatchets, axes and pickaxes are your weapons.
- **Living.** Health, food, a Simple Cot to sleep until dawn and to wake at when you die, item drops, a chat box
  (Enter) with a few slash commands, sound effects and music.
- **Dungeons (0.5.1, foundations).** Hand-built, instanced places apart from the sandbox world. The Dungeon Builder
  (title screen, F5) keeps each dungeon as a project of areas, each built on a canvas of its own size with open sky,
  solid rock or black void round it, with arrival points and exits between areas, and Test Play. In a world,
  `/dungeon NAME` goes in, `/dungeon join PLAYER` goes into the run a friend is in, `/leave` comes back out. Nothing
  can be dug, taken or built inside. Some players can be in a dungeon while others stay in the world.
- **Saving and co-op.** Worlds are saved. Single player offline, or host or join by IP with 2 to 8 players,
  host-authoritative with client prediction. The game updates itself from GitHub Releases.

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
| E / left click | Use the selected item on the selected face; E also opens doors, sleeps in a cot, crafts at a station |
| R | Turn stairs and furniture before placing |
| Enter | Chat |
| Space / gamepad A | Jump |
| 1 to 0, mouse wheel | Pick a toolbar slot |
| I | Inventory (Tab: next filter, Esc: close) |
| Z | Zoom out to see nearby islands |
| T (hold, single player or host) | Speed up time to see night fall |
| F3 | Debug overlay (seed, tile, island, ping, prediction) |
| F11 | Fullscreen |
| Esc | Menu |

### Command-line options

After `--`: `--solo` (single player), `--host`, `--join=IP`, `--port=7777`,
`--seed=N`, `--time=0.5` (0 midnight, 0.5 noon), `--zoom=0.5`, `--bot` or
`--bot=edge`, `--bot=chop` (chops trees and plants acorns), `--bot=build` (also stacks logs and builds a beam off one), `--logs=N` (start with N logs), `--mouse=x,y;x,y --click-every=0.4` (scripted clicks at view points), `--inventory`, `--demo-platforms` (Oak Platforms on the ground, on a post and beside a beam)
(start with it open), `--log`, `--quit-after=SECONDS`, `--screenshot=PATH`, plus
`--windowed=1600x900`. Example: `dotnet run -- --host --seed=42 --time=0.9`.

## Releases and auto update

Friends install the game once with `Driftlanders-win-Setup.exe` from the
repo's [Releases page](https://github.com/Jmiller06/TDARPGCBSB/releases).
After that the game offers its own updates: each time it starts it asks GitHub
for the newest release, and if there is one the title screen asks before
downloading it and restarting into it, with a warning that existing saves may
not work properly. "Not Now" leaves a button under Options to update later.
The version is shown in the menu's bottom-left corner.

To publish a new version:

1. Merge what you want released into `main`.
2. On GitHub: **Actions > Publish release > Run workflow**, type the new
   version (three numbers, bigger than the last one, for example `0.2.0`)
   and press **Run workflow**.
3. A few minutes later the release is on the Releases page and installed
   copies offer it on their next start.

If the new version can't load older saves, raise `OldestReadable` (and
`FormatVersion`) in `WorldSave.cs` before releasing. The workflow puts that
number in the release notes, and players on versions whose saves are older get a
second warning before they update.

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
  Catalog.cs                  Catalog<TKey, TDef>: the one lookup table behind items, blocks and recipes
  World/                      Hex grid, island generation, ground, collision, trees, WorldEdits (what players changed)
    Blocks.cs, BlockTypes.cs  The block catalogue and the block families (classes)
    BuildMaterial.cs          Oak and Stone: what takes them back, how they sound, their floor
  Items/                      ItemTypes.cs (the item families), Items.cs (the item catalogue), Inventory, Recipes
  Sim/                        PlayerSim (movement), ItemUse.* (the work behind each item), Drops, GravelFall,
                              HostSim (the host's side of a world: players, items, requests, ticks)
    Creatures/                Mob (base class), Spork, DoomDropper, MobFactory, Mobs (the herd)
  Net/                        Messages (IMessage<T> records and MessageRouter), Snapshot, client prediction
  Save/                       WorldSave (the save file)
src/Driftlanders.Client/      The game window (MonoGame). Its exe is still called DriftIso.exe.
  Program.cs, DriftGame*.cs   Entry point; the Game class in parts: core, Menus, Play (input), Aim (what the mouse is on),
                              Building (walls, doors, floors), Draw, Death, Bots, Canvas
  GameSession*.cs             One running world, in parts: core (start, loop), Actions (what this player does),
                              Net (messages, chat, snapshots), Visuals (who to draw where), Sounds
  NetLink.cs                  LiteNetLib wrapper: host, join, send bytes
  WorldRenderer*.cs           Drawing in parts: core loop, Sky, Terrain, Walls, Doors, Actors, Light, Picking
  Views/                      ViewFactory<TModel, TView>; one view class per block family and per creature
  Painter.cs                  The one depth rule: everything drawn is sorted by level, floor or standing, row
  Atlas.cs                    The shared sheet the world's pictures are drawn from, so a frame is a few batches
  Perf.cs                     Frame timings for --perf
  Ui/                         InventoryUi and its panels (UiPanel: Toolbar, ItemList, ItemDetail, Kiln)
  UndergroundView.cs          Which ground is see-through when you are underground
  FacePicker.cs               What the mouse points at
  Iso.cs, TerrainCache.cs     The 3/4 projection; cached generated columns
  Art*.cs, PixelFont.cs       Textures drawn in code or loaded from art/; tiny built-in font
  DemoScenes.cs               The --demo-* test scenes
tests/Driftlanders.Core.Tests/    Rules tests, including CompatTests (a 0.1.1 save must keep loading)
tests/Driftlanders.Client.Tests/  Projection, mouse picking, draw order, view factory and wire layout tests
tools/                        ref-shots.sh + compare-shots.py (screenshots that must not change), coop-check.sh
```

### The class families (0.3)

Each kind of thing is one object of a class in a family. Code asks the object ("what breaks you?", "what do you
do here?") and does not list kinds. A new kind is a new line in a catalogue; a new sort of behaviour is a new
subclass.

```
BlockType                         World/BlockTypes.cs; one shared object per kind, the world still stores a byte per cell
  CoreBlock                       solid blocks: Oak Log, Oak Beam, Wooden Post, Stone Pillar
  PlatformBlock                   Oak Platform, Stone Platform
  StairBlock                      stair blocks, six turns
  TorchBlock                      standing, on a ground face, hung on a block
  FurnitureBlock                  stands on a floor, can be turned
    CotBlock                      Simple Cot
    StationBlock                  Workbench, Masonry Slab, Stone Kiln
  LooseBlock                      lies on the ground: Rock, Incendium node, Tall Grass
    PlantBlock                    Grub Root and its sprout

Item                              Items/ItemTypes.cs; WouldActAt / UseAt / UseFacing say what it does
  MaterialItem, ConsumableItem
  ToolItem                        AxeItem, DiggingToolItem (ShovelItem, PickaxeItem)
  PlaceableItem
    BlockItem                     CoreBlockItem (StairsItem), FurnitureItem
    PlatformItem, LooseItem, GroundItem, RunItem (walls, fences, windows), DoorItem, FloorItem, WallStairsItem
    SeedItem                      AcornItem, GrubSeedsItem

Mob                               Sim/Creatures/; one object per living creature, made by MobFactory
  Spork, DoomDropper

IMessage<T>                       Net/Messages.cs; every network message, sent to its handler by a MessageRouter
BlockView, MobView                Client Views/; how each family is drawn, picked by a ViewFactory
UiPanel                           Client Ui/; the panels of the inventory screen
```

Adding things:

- **A block like one we have** (say a new solid block): append a value to `BlockKind`, add a field for it in
  `BlockCatalog` (`World/Blocks.cs`) using the family's class, and give its item a line in `ItemCatalog`
  (`Items/Items.cs`) with the matching item class (`CoreBlockItem` here). Its picture goes in `Art.SolidBlockLook`.
- **A new family of block:** a subclass of `BlockType`, a view class in `Views/WorldRenderer.BlockViews.cs` and one
  `.For<YourBlock>(...)` line in the factory at the top of that file.
- **An item:** a line in `ItemCatalog`. If it does something no item does yet, a subclass of `Item` (or of the
  nearest family) that overrides `WouldActAt` and `UseAt`.
- **A recipe:** a line in `RecipeCatalog` with the next free number.
- **A building material** (after Oak and Stone): a field in `BuildMaterial`, then the block, wall and floor kinds
  that are made of it.
- **A creature:** append to `MobKind`, write its class under `Sim/Creatures/` (override `Step` and `TakeBlow`),
  add it to `MobFactory`, and give it a view in `Views/WorldRenderer.MobViews.cs`.
- **A network message:** a value in `Msg` and a record that implements `IMessage<T>` in `Net/Messages.cs`, then one
  `On<T>` line in `GameSession.HostRoutes` or `ClientRoutes`.
- **A panel on the inventory screen:** a subclass of `UiPanel`, added to the list in `InventoryUi`.
- **A host rule:** a method on `HostSim`, with a test in `HostSimTests` (no window or network needed).
- **Anything drawn in the world:** place it with `Painter` (`Cell`, `Floor` or `Stand`) and draw; never add a
  "draw this before that" special case.

Numbers in `ItemId`, `BlockKind`, `TileKind`, `EditKind`, `WallKind`, `MobKind`, `Msg` and recipe ids are stored in
saves or sent over the network: only ever append. Before changing the save format, give `WorldSave.Decode` a reader
for the old one. The tests pin all of these.

After a change that should not alter the picture, run `tools/ref-shots.sh before` on the old build and
`tools/ref-shots.sh after` on the new one, then `python3 tools/compare-shots.py before after`. The `grub` and `doom`
scenes can differ by a few pixels from run to run (creature animation).

Things worth knowing:

- **The hex grid lives in the rules.** `Driftlanders.Core/World/Hex.cs` has the
  maths (axial q, r coordinates, pixel to hex, neighbours, distance). Players
  still move freely in pixels; the grid only decides what ground you're on,
  where trees stand and which hex you aim at. `Iso.ToScreen` just squashes
  the ground plane vertically for the 3/4 view.
- **Draw order.** Everything in the world is drawn through `Painter`, which sorts by one rule: lower levels
  first; within a level, what lies on the floor before what stands; then north to south. Tall things are cut
  into one band per level so they sort with what is beside them.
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
