using System;
using System.IO;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// The MonoGame game: a small menu, then a GameSession drawn in a 3/4 hex view.
/// Everything is drawn into a 640x360 render target and scaled up to the
/// window, so pixels stay crisp at any window size.
/// </summary>
public sealed partial class DriftGame : Game
{
    readonly GraphicsDeviceManager _graphics;
    readonly LaunchOptions _options;
    SpriteBatch _sb = null!;
    Art _art = null!;
    PixelFont _font = null!;
    RenderTarget2D _scene = null!, _light = null!;
    readonly System.Collections.Generic.List<Texture2D?> _lightPics = new();
    /// <summary>Zoomed out, the world is drawn here, bigger than the view, and the HUD goes on <see cref="_scene"/> over it.</summary>
    RenderTarget2D? _worldBig;
    /// <summary>This frame's world is in <see cref="_worldBig"/>.</summary>
    bool _bigWorld;

    GameSession? _session;
    InventoryUi? _ui;
    WorldRenderer? _renderer;
    string _menuStatus = "";
    readonly Updater _updater = new();
    string _address = "127.0.0.1";
    bool _debug;
    float _zoom;
    bool _cameraPlaced;
    double _elapsed, _logTimer;
    KeyboardState _prevKeys;
    readonly ChatBox _chat = new();
    MouseState _prevMouse;
    /// <summary>An NPC talking to you (0.4.3).</summary>
    readonly DialogueBox _dialogue = new();

    /// <summary>Keeps the brighter of the two, colour by colour (the glow mask over the light map, 0.4.3).</summary>
    static readonly BlendState Brightest = new()
    {
        ColorBlendFunction = BlendFunction.Max,
        ColorSourceBlend = Blend.One,
        ColorDestinationBlend = Blend.One,
        AlphaBlendFunction = BlendFunction.Max,
        AlphaSourceBlend = Blend.One,
        AlphaDestinationBlend = Blend.One,
    };

    static readonly BlendState Multiply = new()
    {
        ColorBlendFunction = BlendFunction.Add,
        ColorSourceBlend = Blend.DestinationColor,
        ColorDestinationBlend = Blend.Zero,
        AlphaSourceBlend = Blend.Zero,
        AlphaDestinationBlend = Blend.One,
    };

    public DriftGame(LaunchOptions options)
    {
        _options = options;
        _zoom = options.Zoom;
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = options.WindowW,
            PreferredBackBufferHeight = options.WindowH,
            SynchronizeWithVerticalRetrace = !options.Perf,   // --perf runs flat out, to time the frames
        };
        IsFixedTimeStep = false;   // the session runs its own fixed 30 Hz ticks
        IsMouseVisible = true;
        Window.AllowUserResizing = true;
        Window.Title = "Driftlanders";
        // Scripted runs (bots, tests) go straight into a game: leave them alone.
        if (!options.AutoStart && !options.NoUpdate) _updater.Start();
    }

    protected override void LoadContent()
    {
        _sb = new SpriteBatch(GraphicsDevice);
        _art = new Art(GraphicsDevice);
        _font = new PixelFont(_art.Pixel);
        Sfx.Log = _options.SoundLog;
        if (!_options.Mute) Sfx.Load(System.IO.Path.Combine(AppContext.BaseDirectory, "sounds"));
        Music.Init(System.IO.Path.Combine(AppContext.BaseDirectory, "music"));
        Music.Log = _options.SoundLog;
        Music.Enabled = !_options.Mute;
        ApplyVolumes();
        // Preserve: we hop to the light map mid-frame and come back to the scene.
        _scene = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW, WorldRenderer.ViewH, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _light = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW, WorldRenderer.ViewH);
        Window.TextInput += OnTextInput;

        if (_options.TestPlay is { } testing && GameData.LoadDungeon(testing.Split(':')[0]) is { } tested)
        {
            // Test aid: straight into a Test Play of a dungeon.
            _dungeon = tested;
            if ((tested.Area(testing.Contains(':') ? testing.Split(':', 2)[1] : "") ?? tested.Start) is { } first) StartTestPlay(first);
        }
        else if (_options.BuilderOpen)
        {
            // Test aid: straight into the Dungeon Builder, at its project list, a project's areas, or an area on the canvas.
            OpenBuilder();
            if (_options.Builder is { } open)
            {
                OpenProject(open.Split(':')[0]);
                if (open.Contains(':') && _dungeon != null)
                {
                    string areaName = open.Split(':', 2)[1];
                    if (areaName == "new") OpenNewArea();
                    else if (areaName.StartsWith("new=")) { OpenNewArea(); var made = areaName[4..].Split(','); _bText = made[0]; if (made.Length > 1 && Enum.TryParse<Driftlanders.Core.Dungeons.Surroundings>(made[1], true, out var madeIn)) _newAround = madeIn; CreateArea(); }   // test aid: NAME:new=AREA[,sky|rock|void]
                    else if (areaName.StartsWith("size=") && _dungeon.Area(areaName[5..]) is { } toShape) { OpenReshape(toShape); _newCols = Math.Max(Driftlanders.Core.Dungeons.AreaDef.MinCols, _newCols - 8); }   // test aid: NAME:size=AREA
                    else if (_dungeon.Area(areaName) is { } onCanvas)
                    {
                        OpenArea(onCanvas);
                        if (_options.CanvasLayer is { } areaLayer) _layer = areaLayer;
                        if (_options.Pan is { } pan) _canvasPan = new Vector2(pan.X, pan.Y);
                        if (_options.Marker is { } marker) OpenMarker(marker);
                        if (_options.MarkerTool is { } tool && Enum.TryParse<Driftlanders.Core.Dungeons.MarkerKind>(tool, true, out var kind)) PickMarkerTool(kind);
                        if (_options.CanvasPanel is { } areaPanel && Enum.TryParse<CanvasPanel>(areaPanel, true, out var ap)) _canvasPanel = ap;
                    }
                }
            }
        }
        else if (_options.Canvas)
        {
            // Test aid: straight into the Creator Canvas, with a structure file on it if one is named.
            StartCanvas(_options.CanvasFile is { } file ? GameData.ReadBlueprint(file) : null, fresh: _options.CanvasFile == null);
            if (_options.CanvasLayer is { } layer) _layer = layer;
            if (_options.CanvasPanel is { } panel && Enum.TryParse<CanvasPanel>(panel, true, out var cp)) { if (cp == CanvasPanel.Import) OpenImport(); else _canvasPanel = cp; }
            if (_options.ExportAs is { } exportAs) { _exportName = exportAs; }
        }
        else if (_options.AutoStart)
        {
            if (_options.Solo || _options.Host) StartWorld(_options.Host, _options.Load);
            else { _address = _options.JoinAddress!; StartJoin(); }
            if (_session != null) { _menuOpen = _options.Menu; _helpOpen = _options.Help; if (_options.Options) OpenOptions(); }
        }
        else
        {
            if (_options.Screen == "choose") ChooseWorld(false);
            if (_options.Screen == "join") OpenJoin();
            if (_options.Screen?.StartsWith("update") == true) _updater.Offer("9.9.9", _options.Screen != "update");
            if (_options.Screen == "update-warning") _updateAsk = UpdateAsk.BreaksSaves;
            if (_options.Options) OpenOptions();
        }
    }

    // ---------------------------------------------------------------- menu

    int NewSeed() => _options.Seed ?? Random.Shared.Next(1, int.MaxValue);

    void StartJoin()
    {
        string addr = _address.Trim();
        int port = _options.Port;
        int colon = addr.LastIndexOf(':');
        if (colon > 0 && int.TryParse(addr[(colon + 1)..], out var p)) { port = p; addr = addr[..colon]; }
        var (session, error) = GameSession.Join(_options, addr.Length == 0 ? "127.0.0.1" : addr, port, PlayerName);
        Begin(session, error);
    }

    void Begin(GameSession? session, string? error)
    {
        if (session == null) { _menuStatus = error ?? "Something went wrong."; Console.WriteLine($"[drift] {_menuStatus}"); return; }
        _session = session;
        _worldSeen = session.WorldChanges;
        _worldFade = 0f;
        _crouchToggle.Reset();
        _ui = new InventoryUi(_art, _font) { Open = _options.OpenInventory };
        _ui.CraftRequested = (recipe, times) => _session?.Craft(recipe, times);
        _ui.Favorites = GameData.Favorites;
        _ui.FavoritesChanged = () => GameData.Favorites = _ui.Favorites;
        _ui.CharacterOpen = _options.OpenCharacter;
        _ui.EquipRequested = (item, slot) => _session?.Equip(item, slot);
        _ui.UnequipRequested = slot => _session?.Unequip(slot);
        _ui.TalentsOpen = _options.OpenTalents;
        _ui.QuestsOpen = _options.OpenQuests;
        _ui.TrackRequested = (quest, tracked) => _session?.TrackQuest(quest, tracked);
        if (_options.Search is { } search) _ui.SetSearch(search);
        _ui.TalentRequested = t => _session?.LearnTalent(t);
        _ui.Me = () => _session?.MyState;
        _ui.MyName = () => _session?.MyName ?? "";
        _ui.StationNear = station => _session?.World is { } sw && _session.MyState is { } me && sw.StationNear(station, me.X, me.Y, me.Z);
        // The kiln the fuel panel works: the nearest in reach.
        (int Q, int R, int Level)? Kiln() => _session?.World is { } kw && _session.MyState is { Mode: PlayerMode.Walking } km
            && kw.StationsNear(CraftStation.Kiln, km.X, km.Y, km.Z) is { Count: > 0 } near ? near[0] : null;
        _ui.KilnNear = () => Kiln() is { } k ? _session!.World!.Edits.KilnAt(k.Q, k.R, k.Level) : null;
        _ui.KilnCrafts = () => _session?.World is { } kw && _session.MyState is { } km ? ItemUse.KilnCraftsLeft(kw, km) : 0;
        _ui.KilnUse = action => { if (Kiln() is { } k) _session?.UseKiln(k.Q, k.R, k.Level, action); };
        _ui.ForceCraftMode = _options.CraftMod == "shift" ? 1 : _options.CraftMod == "all" ? 2 : 0;
        if (_options.Filter != null) _ui.StartFilter = _options.Filter;
        if (_options.Inspect is { } inspect && Enum.TryParse<ItemId>(inspect, true, out var inspected)) { _ui.Inspect(inspected); _ui.RecipeScroll = _options.RecipeScroll; }
        _renderer = null;
        _cameraPlaced = false;
        Window.Title = session.IsOffline ? "Driftlanders - single player"
            : session.IsHost ? $"Driftlanders - hosting on port {_options.Port}" : "Driftlanders - joining";
    }

    void EndSession(string reason)
    {
        Console.WriteLine($"[drift] session ended: {reason}");
        Music.Stop();
        Sfx.StopLoops();
        _session?.Dispose();
        _session = null;
        _renderer = null;
        _editArea = null;
        _markerTool = null;
        _markerSel = -1;
        _menuStatus = reason;
        CloseMenus();
        _title = TitleScreen.Main;
        Window.Title = "Driftlanders";
    }

    // ---------------------------------------------------------------- update

    bool Pressed(KeyboardState k, Keys key) => k.IsKeyDown(key) && !_prevKeys.IsKeyDown(key);

    /// <summary>
    /// F11 (Miller, 0.5.1): borderless full screen. The window covers the desktop at the desktop's own resolution and
    /// the display mode is never switched, so there is no flicker and Alt+Tab is instant. F11 again brings the window back as it was.
    /// </summary>
    void ToggleBorderless()
    {
        _graphics.HardwareModeSwitch = false;
        if (!_graphics.IsFullScreen)
        {
            _windowed = (Window.ClientBounds.Width, Window.ClientBounds.Height);   // as it is now, after any resizing by hand
            var desktop = GraphicsAdapter.DefaultAdapter.CurrentDisplayMode;
            _graphics.PreferredBackBufferWidth = desktop.Width;
            _graphics.PreferredBackBufferHeight = desktop.Height;
            _graphics.IsFullScreen = true;
        }
        else
        {
            _graphics.IsFullScreen = false;
            (_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight) = _windowed;
        }
        _graphics.ApplyChanges();
    }

    (int W, int H) _windowed;

    protected override void Update(GameTime gameTime)
    {
        Perf.StartUpdate();
        double dt = gameTime.ElapsedGameTime.TotalSeconds;
        _elapsed += dt;
        var keys = IsActive || _options.Bot != null ? Keyboard.GetState() : default;
        var mouse = Mouse.GetState();
        var pad = GamePad.GetState(PlayerIndex.One);

        if (Pressed(keys, Keys.F11)) ToggleBorderless();

        // A button clicked last frame acts now, then this frame's click is noted for the buttons drawn next.
        if (_pending is { } action) { _pending = null; action(); }
        _mouseView = WindowToView(mouse.Position);
        _clicked = IsActive && mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;

        if (UpdateMenus(keys))
        {
            // A menu is up. Single player waits; a shared world carries on with us standing still.
            if (_session is { IsOffline: false } live)
            {
                live.Update(dt, Vector2.Zero, false, false);
                if (live.EndReason is { } why) EndSession(why);
            }
            if (_session != null && _options.SaveAt > 0 && _elapsed >= _options.SaveAt) { _options.SaveAt = 0; SaveGame(); }
        }
        else if (_session == null)
        {
            // Only restart into an update from the menu, never out from under a game.
            if (_updater.ReadyToRestart) _updater.ApplyAndRestart();
            // Escape does nothing here: leaving the game is the Exit to Desktop button.
            if (Pressed(keys, Keys.F1)) ChooseWorld(false);
            else if (Pressed(keys, Keys.F2)) ChooseWorld(true);
            else if (Pressed(keys, Keys.F3)) OpenJoin();
            else if (Pressed(keys, Keys.F4)) StartCanvas();
            else if (Pressed(keys, Keys.F5)) OpenBuilder();
        }
        else
        {
            var ui = _ui!;
            UpdateDeath(_session);
            bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
            // Test aids: lines said at the start, and a line left half typed.
            if (_options.Say is { } say && _elapsed > 0.4 && _session.World != null) { _options.Say = null; foreach (string line in say.Split('|')) _session.Say(line); }
            if (_options.Dungeon is { } goInto && _elapsed > 0.6 && _session.World != null) { _options.Dungeon = null; _session.Say("/dungeon " + goInto); }
            if (_options.ChatType is { } typing && _elapsed > 0.5) { _options.ChatType = null; _chat.Show(_elapsed); _chat.Paste(typing, _elapsed); }
            if (_session.Testing != null && (_session.TestOver || (Pressed(keys, Keys.Escape) && !ui.Open && !ui.CharacterOpen && !ui.TalentsOpen && !ui.QuestsOpen && !_chat.Open && !_dialogue.Open)))
            {
                // Test Play (0.5.1): Escape, or walking out of the dungeon, goes back to the builder.
                EndTestPlay(_session.TestOver ? _session.EndReason ?? "You walked out of the dungeon: the test is over." : "");
            }
            else if (OnCanvas && UpdateCanvasKeys(keys, dt))
            {
                UpdatePlay(dt, default, mouse, pad);
            }
            else if (OnCanvas && Pressed(keys, Keys.Escape))
            {
                // No game menu on the canvas: Escape closes the inventory, or else asks about going back to the menu.
                if (ui.Open || ui.CharacterOpen || ui.TalentsOpen || ui.QuestsOpen) { ui.Open = false; ui.CharacterOpen = false; ui.TalentsOpen = false; ui.QuestsOpen = false; }
                else _canvasPanel = CanvasPanel.Exit;
            }
            else if (_dialogue.Open)
            {
                // Talking to an NPC (0.4.3): E or a click goes on, Escape backs out; the world goes on without your hands.
                _dialogue.Update((float)dt);
                bool click = IsActive && mouse.LeftButton == ButtonState.Pressed && _prevMouse.LeftButton == ButtonState.Released;
                if (Pressed(keys, Keys.Escape)) _dialogue.Close();
                else if (Pressed(keys, Keys.E) || click) _dialogue.Advance();
                UpdatePlay(dt, default, new MouseState(mouse.X, mouse.Y, mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released), pad);
            }
            else if (_chat.Open)
            {
                // Typing a line: the keys go to the chat and to nothing else. Enter sends it, Escape drops it.
                if (Pressed(keys, Keys.Enter)) { if (_chat.Submit(_elapsed) is { Length: > 0 } line) _session.Say(line); }
                else if (Pressed(keys, Keys.Escape)) _chat.Close();
                else if (ctrl && Pressed(keys, Keys.V)) _chat.Paste(Clipboard.GetText(), _elapsed);
                UpdatePlay(dt, default, mouse, pad);
            }
            else if (ui.SearchFocused && ui.Open)
            {
                // Typing in the inventory's search box (Miller, 0.4.1): the keys go there. Enter or Escape leaves the box; what is in it stays (0.5.2).
                if (Pressed(keys, Keys.Enter) || Pressed(keys, Keys.Escape)) ui.SearchFocused = false;
                else if (ctrl && Pressed(keys, Keys.V)) ui.SetSearch(Clipboard.GetText());
                UpdatePlay(dt, default, mouse, pad);
            }
            else if (Pressed(keys, Keys.Enter)) _chat.Show(_elapsed);
            else if (Pressed(keys, Keys.Escape) && (ui.Open || ui.CharacterOpen || ui.TalentsOpen || ui.QuestsOpen)) { ui.Open = false; ui.CharacterOpen = false; ui.TalentsOpen = false; ui.QuestsOpen = false; }
            else if (Pressed(keys, Keys.Escape)) { _menuOpen = true; _menuNote = ""; }
            else
            {
                // A click on an area's canvas that is for a marker (0.5.1) is not also a click on the world.
                // (Test aid: with a marker tool out, the scripted click puts the marker down.)
                bool scripted = _markerTool != null && _options.FakeMouse != null && _options.ClickEvery > 0 && _elapsed > 1.5 && _elapsed - _lastFakeClick >= _options.ClickEvery;
                if (scripted && AreaClick(MousePoint(mouse))) { _lastFakeClick = _elapsed; _fakeClicks++; }
                else if (_clicked && AreaClick(MousePoint(mouse)))
                {
                    _clicked = false;
                    mouse = new MouseState(mouse.X, mouse.Y, mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
                }
                UpdatePlay(dt, keys, mouse, pad);
            }
        }

        if (_options.Log && _session != null)
        {
            _logTimer += dt;
            if (_logTimer >= 1.0)
            {
                _logTimer = 0;
                Console.WriteLine(_session.LogLine(_elapsed));
                if (_placeTarget is { } lp) Console.WriteLine($"[drift] selected {lp} -> {lp.PlaceCell}");
            }
        }

        _prevKeys = keys;
        _prevMouse = mouse;

        if (_options.ExportAt > 0 && _elapsed >= _options.ExportAt && OnCanvas) { _options.ExportAt = 0; if (_editArea == null) ExportCanvas(); SaveCanvas(); }
        if (_options.QuitAfter > 0 && _elapsed >= _options.QuitAfter)
        {
            _options.QuitAfter = 0;
            if (!string.IsNullOrEmpty(_options.Screenshot)) _screenshotPending = true;
            else { Perf.Report(); Exit(); }
        }
        base.Update(gameTime);
        Perf.EndUpdate();
    }


    protected override void UnloadContent()
    {
        Music.Stop();
        _session?.Dispose();
        _art?.Dispose();
        _scene?.Dispose();
        _light?.Dispose();
        _worldBig?.Dispose();
    }
}
