using System;
using System.Globalization;

namespace Driftlanders.Client;

/// <summary>
/// Command-line options, for example:
///   dotnet run -- --host --seed=42
///   --solo                 start a single player world right away (no network)
///   --host                 start hosting right away
///   --join=127.0.0.1       join a host right away
///   --port=7777            port to host on or join
///   --seed=1234            world seed when hosting (random if left out)
///   --bot / --bot=edge     move automatically (circle, or walk off the edge)
///   --bot=chop             chop the nearest trees and plant their acorns
///   --bot=dig              dig the hexes around you with the shovel and pickaxe
///   --drops=8              start with items lying around the spawn point (test aid)
///   --select=OakBeam       with --logs: hold this item once you have it (test aid)
///   --give=Torch:5,Fero:10 start with these items (test aid)
///   --inspect=OakLog       open that item's description and crafting panel (test aid)
///   --craft=3              craft the first recipe this many times (test aid)
///   --load                 with --solo or --host: carry on from the saved world
///   --name=Miller          display name for this run
///   --data-dir=path        where the save and options live (default: app data folder)
///   --menu / --options     start with the in-game menu or Options open (test aid)
///   --screen=choose        show the New World / Saved World screen (test aid)
///   --save-at=5            save the world after this many seconds (test aid)
///   --inventory            start with the inventory open
///   --time=0.5             starting time of day when hosting (0 midnight, 0.5 noon)
///   --zoom=0.5             start zoomed out
///   --still                clouds don't drift, so two runs draw the same picture (test aid)
///   --sprint, --crouch     hold Shift or Ctrl the whole time (test aids)
///   --log                  print player positions once a second
///   --perf                 no frame limit; print frame timings when the run ends
///   --no-atlas             draw each picture from its own texture, as before 0.5
///   --quit-after=10        quit after this many seconds
///   --screenshot=path.png  save a screenshot just before quitting
///   --windowed=1280x720    window size (default 1280x720)
/// </summary>
public sealed class LaunchOptions
{
    public const int DefaultPort = 7777;

    public bool Solo;
    public bool Host;
    public string? JoinAddress;
    public int Port = DefaultPort;
    public int? Seed;
    public string? Bot;
    public float? StartTime;
    public float Zoom = 1f;
    public bool Log;
    public bool OpenInventory;
    public float QuitAfter;
    public string? Screenshot;
    public int WindowW = 1280, WindowH = 720;
    /// <summary>Skip the update check (it's also skipped when a game is started from the command line).</summary>
    public bool NoUpdate;
    /// <summary>--perf (0.5): no frame limit, and frame timings printed when the run ends.</summary>
    public bool Perf;
    /// <summary>Test aid: clouds stand still, so screenshots of the same scene always match.</summary>
    public bool Still;
    /// <summary>Test aid (0.4.3): the camera looks this many screen pixels above the player (to frame the altar).</summary>
    public float CameraUp;
    /// <summary>Test aid (0.4.3): talk to the Herald this many seconds in, if near it; and go this many presses into the talk.</summary>
    public double TalkAt;
    public int TalkSkip;
    /// <summary>Test aid (0.4.3): the host starts on the hex this far (axial q, r) from the spawn hex.</summary>
    public (int Dq, int Dr, float Under)? StandAt;
    /// <summary>Test aid (0.4.2): a new world without the Altar of Serenity at its origin, so the demo scenes built there show.</summary>
    public bool NoAltar;
    /// <summary>Test aids, --sprint and --crouch: hold Shift or Ctrl the whole time.</summary>
    public bool Sprint, Crouch;
    /// <summary>Test aid, --offhand: hold left Alt the whole time (0.4.1).</summary>
    public bool OffHand;
    /// <summary>--mute: no sound effects.</summary>
    public bool Mute;
    /// <summary>--sound-log: print every sound effect played.</summary>
    public bool SoundLog;
    /// <summary>Test aid, --doll-sheet: draw every player move, facing and frame in a grid instead of the world.</summary>
    public bool DollSheet;
    /// <summary>Test aid: pretend the mouse is at these points of the 640x360 view (the next one after each fake click).</summary>
    public System.Collections.Generic.List<(int X, int Y)>? FakeMouse;
    /// <summary>Test aid: click at the (fake) mouse this often, in seconds.</summary>
    public float ClickEvery;
    /// <summary>Test aid: the first fake click is held down for good (--hold-click), to look at a drag.</summary>
    public bool HoldClick;
    /// <summary>Test aid: the host's own starting oak logs.</summary>
    public int StartLogs;
    /// <summary>Test aid: this many items lying in a ring around the spawn point.</summary>
    public int StartDrops;
    /// <summary>Test aid: this many Sporks stand near the spawn point at the start.</summary>
    public int StartSporks;
    /// <summary>Test aid: this many Night Grablins near the spawn point ("3", "3:joy", "3:stalk", "3:poof").</summary>
    public string? Grablins;
    /// <summary>Test aid: the host starts with this much experience.</summary>
    public int StartXp;
    /// <summary>Test aid, --wear=Item[,Item]: start with these and wearing them (0.3.3).</summary>
    public string[] Wear = System.Array.Empty<string>();
    /// <summary>Test aid, --character: the Character panel starts open (0.3.3).</summary>
    public bool OpenCharacter;
    /// <summary>Test aid: open the Talent panel (0.4.1).</summary>
    public bool OpenTalents;
    /// <summary>Test aids (0.5.2): open the quest screen; leave the quests folder unread.</summary>
    public bool OpenQuests, NoQuestFolder;
    /// <summary>Test aid: talent ranks to start with, "MightOfArms:5,Acclimation:2" (0.4.1). Needs the XP to pay for them.</summary>
    public string? Learn;
    /// <summary>Test aid (0.4.4): "nodes" puts a Stone Node and two Stone Hermits passing for one beside you; anything else adds a hermit you just struck.</summary>
    public string? Hermit;
    /// <summary>Test aid: a Doom Dropper at the start. "" = falling on you from the top, a number = that many seconds into its fall, "ground" = sitting near you, "dazed" = the same but stunned.</summary>
    public string? Doom;
    /// <summary>Test aid: start standing right behind ground this many levels higher (1 or 2).</summary>
    public int DemoLedge;
    /// <summary>Test aid: start with a few beams, logs and walls standing by the spawn point.</summary>
    public bool DemoWalls;
    /// <summary>Test aid: --demo-walls=on starts you standing on top of one of the walls.</summary>
    public bool DemoWallsOn;
    /// <summary>Test aid: --demo-walls=east puts up walls, fences, windows and stone running due east (0.3) instead.</summary>
    public bool DemoWallsEast;
    /// <summary>Test aid: --demo-doors (shut) or --demo-doors=open.</summary>
    public string? DemoDoors;
    /// <summary>Test aid: --demo-fences.</summary>
    public bool DemoFences;
    /// <summary>Test aid: an Oak Floor laid inside walls by the start, and some to lay.</summary>
    public bool DemoFloor;
    /// <summary>Test aid: --demo-floor=void digs a pit in front of the start with boards part of the way across it.</summary>
    public string? DemoFloorMode;
    /// <summary>Test aid: Oak Stairs turned each of the six ways, a flight up to a platform, and some to place.</summary>
    public bool DemoStairs;
    /// <summary>Test aid with --demo-stairs: =on starts you half way up the long flight; =N holds the stairs turned N sixths; =railed (or railed-on) puts railed stairs down instead (0.3).</summary>
    public string? DemoStairsMode;
    /// <summary>Test aid: Simple Cots turned each of their three ways by the start, on grass, a platform and floorboards; =asleep lies you down on one; =N holds a cot turned N sixths.</summary>
    public string? DemoCot;
    /// <summary>Test aid (0.2.4): the stone pieces, a Masonry Slab each way round and a Stone Kiln by the start, with what their recipes take; =cold leaves the kiln without fuel.</summary>
    public string? DemoStone;
    /// <summary>Test scene: a dirt patch with Grub Roots, sprouts and Sporks (a baby, one in mating mode). "love": two about to mate; "root": one rooting by a Grub Root.</summary>
    public string? DemoGrub;
    /// <summary>Test aid: which recipe --craft makes (its id; the first in the book if unset), and when it starts (--craft-at=S, else 1 s in).</summary>
    public int CraftRecipe = -1;
    public float CraftAt = 1f;
    /// <summary>Test aid: how far the cot in hand starts turned (from --demo-cot=N).</summary>
    public int DemoCotTurn => int.TryParse(DemoCot, out int n) ? ((n % 6) + 6) % 6 : 0;
    /// <summary>Test aid: press E on the nearest cot this many seconds in.</summary>
    public float SleepAt;
    /// <summary>Test aid (single player or host): you drop dead this many seconds in.</summary>
    public float DieAt;
    /// <summary>Test aid: press a respawn button this many seconds in (--respawn-at=S or S,cot).</summary>
    public float RespawnAt;
    public bool RespawnAtCot;
    /// <summary>Test aid: press E on the nearest door this many seconds in.</summary>
    public float DoorAt;
    /// <summary>Test aid: Oak Platforms near the start (flooring, a raised deck, a step) and some in the pack.</summary>
    /// <summary>Test aid: a two-storey house with furniture, and you inside, upstairs, on its roof, behind it, beside it or in front of it.</summary>
    public string? DemoHouse;
    public bool DemoPlatforms;
    /// <summary>Test aid, --demo-platforms=under: the raised deck reaches over where you start, so you stand under it.</summary>
    public bool DemoUnderDeck;
    /// <summary>Test aid, --demo-platforms=roof: a torch-lit room of posts with a platform roof.</summary>
    public bool DemoRoof;
    /// <summary>Test aid: with --demo-platforms=room, start inside a walled, roofed room (for the indoor lens).</summary>
    public bool DemoRoom;
    /// <summary>Test aid: start with torches standing and hung on every side of a log by the spawn point.</summary>
    public bool DemoTorches;
    /// <summary>Test aid (0.4.4): every building piece in oak, maple and pine, side by side south of the start.</summary>
    public bool DemoWoods;
    /// <summary>When hosting, don't ask the router to open the port (UPnP).</summary>
    public bool NoUpnp;
    /// <summary>Test aid: start on the starting island's coast facing its Nth neighbour island (1 is the first).</summary>
    public int DemoCoast;
    /// <summary>Test aid (0.3.3): --demo-island=rocky|meadows|small|medium|large|huge, or rocky-large: start on the nearest such island.</summary>
    public string? DemoIsland;
    /// <summary>Test aid: this many seconds in, right click at the (fake) mouse.</summary>
    public float TakeAt;
    /// <summary>Test aid: start at the bottom of a dug shaft, "tunnel" (with a tunnel leading east) or "shaft" (closed in).</summary>
    public string? DemoCave;
    /// <summary>Test aid: hold the surface at this opacity (0 to 1) as if part way through the fade between surface and underground view.</summary>
    public float? HoldFade;
    /// <summary>Test aid, with DemoCave: this many cells of gravel are held over your head, and let go after 3 seconds.</summary>
    public int DemoGravel;
    /// <summary>Test aid: open this item's description panel (an ItemId name); craft the first recipe this many times.</summary>
    /// <summary>With --solo or --host: carry on from the saved world instead of a new one.</summary>
    public bool Load;
    /// <summary>Display name for this run, instead of the one saved in Options.</summary>
    public string? Name;
    /// <summary>Test aids: start with the in-game menu or Options open, show a title sub-screen ("choose"), save after this many seconds.</summary>
    public bool Menu, Options, Help;
    /// <summary>Test aid: a middle click at the (fake) mouse at this many seconds.</summary>
    public double CopyAt;
    public string? Screen;
    public float SaveAt;
    /// <summary>Test aid: extra items every player starts with.</summary>
    public readonly System.Collections.Generic.List<(Driftlanders.Core.Items.ItemId Item, int Count)> Give = new();
    public string? Inspect;
    /// <summary>Test aid: --filter=Label, the inventory tab to open on.</summary>
    public string? Filter;
    /// <summary>Test aid: how many recipes the --inspect panel is scrolled down.</summary>
    public int RecipeScroll;
    /// <summary>Test aid, with --logs: hold this item (an ItemId name) instead of logs once you have it.</summary>
    public string? Select;
    public int CraftTimes;
    /// <summary>Test aids: lines to say in the chat at the start (split at |), and text to leave typed in the open chat line.</summary>
    public string? Say, ChatType;
    /// <summary>Test aid: text typed in the inventory's search box (0.4.1).</summary>
    public string? Search;
    /// <summary>Test aid: draw the CRAFT buttons as if Shift ("shift") or Ctrl+Shift ("all") were held.</summary>
    public string? CraftMod;

    /// <summary>Test aids for the Creator Canvas (0.4.2): open it at the start (--canvas, or --canvas=FILE with a structure on it),
    /// the layer shown, a panel open (export, import, reset, exit), a name typed for export, and when to export and save.</summary>
    public bool Canvas;
    public string? CanvasFile, CanvasPanel, ExportAs;
    public int? CanvasLayer;
    public float ExportAt;

    /// <summary>Test aids for dungeons (0.5.1): go into a dungeon once the world has started (--dungeon=NAME or NAME:AREA; a joined
    /// player asks the host by chat), open the Dungeon Builder (--builder, --builder=NAME for a project's area list, --builder=NAME:AREA
    /// for an area on the canvas), Test Play a dungeon (--test-play=NAME or NAME:AREA), open a marker's settings on the canvas
    /// (--marker=N), pick a marker tool (--marker-tool=exit), and move the canvas's view (--pan=x,y in screen pixels).</summary>
    public string? Dungeon, Builder, TestPlay, MarkerTool;
    public bool BuilderOpen;
    public int? Marker;
    public (float X, float Y)? Pan;

    public bool AutoStart => Solo || Host || JoinAddress != null;

    /// <summary>A number as it is written on the command line: a point for the decimals whatever the PC's language.</summary>
    static bool Number(string? text, out float value) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    static bool Number(string? text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);

    public static LaunchOptions Parse(string[] args)
    {
        var o = new LaunchOptions();
        foreach (var raw in args)
        {
            if (raw == "--") continue;
            var parts = raw.TrimStart('-').Split('=', 2);
            string key = parts[0].ToLowerInvariant();
            string? val = parts.Length > 1 ? parts[1] : null;
            switch (key)
            {
                case "solo": o.Solo = true; break;
                case "no-atlas": WorldRenderer.NoAtlas = true; break;
                case "perf": o.Perf = true; Driftlanders.Client.Perf.On = true; break;
                case "canvas": o.Canvas = true; o.CanvasFile = string.IsNullOrWhiteSpace(val) ? null : val; break;
                case "dungeon": o.Dungeon = val; break;
                case "builder": o.BuilderOpen = true; o.Builder = string.IsNullOrWhiteSpace(val) ? null : val; break;
                case "test-play": o.TestPlay = val; break;
                case "marker": if (int.TryParse(val, out var mk)) o.Marker = mk; break;
                case "marker-tool": o.MarkerTool = val; break;
                case "pan": { var xy = (val ?? "").Split(','); if (xy.Length == 2 && Number(xy[0], out float px) && Number(xy[1], out float py)) o.Pan = (px, py); } break;
                case "canvas-layer": if (int.TryParse(val, out var cl)) o.CanvasLayer = cl; break;
                case "canvas-panel": o.CanvasPanel = val; break;
                case "export-as": o.ExportAs = val; break;
                case "export-at": if (Number(val, out float ea)) o.ExportAt = ea; break;
                case "host": o.Host = true; break;
                case "join": o.JoinAddress = string.IsNullOrWhiteSpace(val) ? "127.0.0.1" : val; break;
                case "port": if (int.TryParse(val, out var p)) o.Port = p; break;
                case "seed": if (int.TryParse(val, out var s)) o.Seed = s; break;
                case "bot": o.Bot = val ?? "circle"; break;
                case "time": if (Number(val, out float t)) o.StartTime = t; break;
                case "zoom": if (Number(val, out float z)) o.Zoom = z; break;
                case "log": o.Log = true; break;
                case "inventory": o.OpenInventory = true; break;
                case "quit-after": if (Number(val, out float q)) o.QuitAfter = q; break;
                case "screenshot": o.Screenshot = val; break;
                case "mouse":
                    foreach (var pt in (val ?? "").Split(';'))
                    {
                        var xy = pt.Split(',');
                        if (xy.Length == 2 && int.TryParse(xy[0], out var mx) && int.TryParse(xy[1], out var my)) (o.FakeMouse ??= new()).Add((mx, my));
                    }
                    break;
                case "click-every": if (Number(val, out float ce)) o.ClickEvery = ce; break;
                case "logs": if (int.TryParse(val, out var nl)) o.StartLogs = nl; break;
                case "select": o.Select = val; break;
                case "load": o.Load = true; break;
                case "name": o.Name = GameData.CleanName(val ?? ""); break;
                case "data-dir": if (!string.IsNullOrEmpty(val)) GameData.Dir = val; break;
                case "menu": o.Menu = true; break;
                case "options": o.Options = true; break;
                case "copy-at": if (Number(val, out float copyAt)) o.CopyAt = copyAt; break;
                case "help-screen": o.Menu = o.Help = true; break;
                case "screen": o.Screen = val; break;   // choose, join, or the update prompts: update, update-breaks, update-warning
                case "save-at": if (Number(val, out float sa)) o.SaveAt = sa; break;
                case "give":
                    foreach (var part in (val ?? "").Split(','))
                    {
                        var kv = part.Split(':');
                        if (Enum.TryParse<Driftlanders.Core.Items.ItemId>(kv[0], true, out var gid))
                            o.Give.Add((gid, kv.Length > 1 && int.TryParse(kv[1], out var gn) ? gn : 1));
                    }
                    break;
                case "inspect": o.Inspect = val; break;
                case "hold-click": o.HoldClick = true; break;
                case "filter": o.Filter = val; break;
                case "recipe-scroll": o.RecipeScroll = int.TryParse(val, out int rs) ? rs : 0; break;
                case "craft": int.TryParse(val, out o.CraftTimes); break;
                case "say": o.Say = val; break;
                case "chat-type": o.ChatType = val ?? ""; break;
                case "search": o.Search = val ?? ""; break;
                case "craft-mod": o.CraftMod = val; break;
                case "drops": int.TryParse(val, out o.StartDrops); break;
                case "sporks": int.TryParse(val, out o.StartSporks); break;
                case "grablins": o.Grablins = val ?? "1"; break;
                case "xp": int.TryParse(val, out o.StartXp); break;
                case "wear": o.Wear = (val ?? "").Split(',', System.StringSplitOptions.RemoveEmptyEntries); break;
                case "character": o.OpenCharacter = true; break;
                case "talents": o.OpenTalents = true; break;
                case "quests": o.OpenQuests = true; break;
                case "no-quest-folder": o.NoQuestFolder = true; break;
                case "learn": o.Learn = val; break;
                case "hermit": o.Hermit = val ?? ""; break;
                case "doom": o.Doom = val ?? ""; break;
                case "demo-ledge": if (!int.TryParse(val, out o.DemoLedge)) o.DemoLedge = 1; break;
                case "demo-walls": o.DemoWalls = true; o.DemoWallsOn = val == "on"; o.DemoWallsEast = val == "east"; break;
                case "demo-doors": o.DemoDoors = val ?? "shut"; break;
                case "demo-fences": o.DemoFences = true; break;
                case "demo-floor": o.DemoFloor = true; o.DemoFloorMode = val; break;
                case "demo-stairs": o.DemoStairs = true; o.DemoStairsMode = val; break;
                case "demo-cot": o.DemoCot = val ?? ""; break;
                case "demo-stone": o.DemoStone = val ?? "lit"; break;
                case "demo-grub": o.DemoGrub = val ?? "all"; break;
                case "craft-recipe": int.TryParse(val, out o.CraftRecipe); break;
                case "craft-at": Number(val, out o.CraftAt); break;
                case "sleep-at": Number(val, out o.SleepAt); break;
                case "die-at": Number(val, out o.DieAt); break;
                case "respawn-at":
                    o.RespawnAtCot = val?.EndsWith(",cot") == true;
                    Number(val?.Replace(",cot", ""), out o.RespawnAt);
                    break;
                case "door-at": Number(val, out o.DoorAt); break;
                case "demo-house": o.DemoHouse = val ?? "inside"; break;
                case "demo-platforms": o.DemoPlatforms = true; o.DemoUnderDeck = val == "under"; o.DemoRoof = val == "roof"; o.DemoRoom = val == "room"; break;
                case "demo-torches": o.DemoTorches = true; break;
                case "demo-woods": o.DemoWoods = true; break;
                case "no-upnp": o.NoUpnp = true; break;
                case "demo-island": o.DemoIsland = val ?? "rocky"; break;
                case "demo-coast": if (!int.TryParse(val, out o.DemoCoast)) o.DemoCoast = 1; break;
                case "take-at": Number(val, out o.TakeAt); break;
                case "hold-fade": o.HoldFade = Number(val, out float hf) ? hf : 0.5f; break;
                case "demo-cave": o.DemoCave = string.IsNullOrEmpty(val) ? "tunnel" : val; break;
                case "demo-gravel": int.TryParse(val, out o.DemoGravel); break;
                case "no-update": o.NoUpdate = true; break;
                case "still": o.Still = true; break;
                case "talk-at": Number(val, out o.TalkAt); break;
                case "talk-skip": int.TryParse(val, out o.TalkSkip); break;
                case "stand-at": if (val?.Split(',') is [var sq, var sr, .. var su] && int.TryParse(sq, out int dq) && int.TryParse(sr, out int dr)) o.StandAt = (dq, dr, su is [var un] && Number(un, out float under) ? under : 20f); break;
                case "camera-up": Number(val, out o.CameraUp); break;
                case "no-altar": o.NoAltar = true; break;
                case "sprint": o.Sprint = true; break;
                case "crouch": o.Crouch = true; break;
                case "offhand": o.OffHand = true; break;
                case "mute": o.Mute = true; break;
                case "sound-log": o.SoundLog = true; break;
                case "doll-sheet": o.DollSheet = true; break;
                case "windowed":
                    var wh = (val ?? "").Split('x');
                    if (wh.Length == 2 && int.TryParse(wh[0], out var w) && int.TryParse(wh[1], out var h)) { o.WindowW = w; o.WindowH = h; }
                    break;
                default: Console.WriteLine($"[drift] unknown option: {raw}"); break;
            }
        }
        return o;
    }
}
