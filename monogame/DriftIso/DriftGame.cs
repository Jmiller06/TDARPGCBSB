using System;
using System.IO;
using System.Text;
using Drift.Core.Items;
using Drift.Core.Sim;
using Drift.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Drift.Iso;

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
    MouseState _prevMouse;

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
            SynchronizeWithVerticalRetrace = true,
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
        // Preserve: we hop to the light map mid-frame and come back to the scene.
        _scene = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW, WorldRenderer.ViewH, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        _light = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW, WorldRenderer.ViewH);
        Window.TextInput += OnTextInput;

        if (_options.AutoStart)
        {
            if (_options.Solo || _options.Host) StartWorld(_options.Host, _options.Load);
            else { _address = _options.JoinAddress!; StartJoin(); }
            if (_session != null) { _menuOpen = _options.Menu; if (_options.Options) OpenOptions(); }
        }
        else
        {
            if (_options.Screen == "choose") ChooseWorld(false);
            if (_options.Screen == "join") OpenJoin();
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
        _ui = new InventoryUi(_art, _font) { Open = _options.OpenInventory };
        _ui.CraftRequested = (recipe, times) => _session?.Craft(recipe, times);
        _ui.ForceCraftMode = _options.CraftMod == "shift" ? 1 : _options.CraftMod == "all" ? 2 : 0;
        if (_options.Inspect is { } inspect && Enum.TryParse<ItemId>(inspect, true, out var inspected)) _ui.Inspect(inspected);
        _renderer = null;
        _cameraPlaced = false;
        Window.Title = session.IsOffline ? "Driftlanders - single player"
            : session.IsHost ? $"Driftlanders - hosting on port {_options.Port}" : "Driftlanders - joining";
    }

    void EndSession(string reason)
    {
        Console.WriteLine($"[drift] session ended: {reason}");
        _session?.Dispose();
        _session = null;
        _renderer = null;
        _menuStatus = reason;
        CloseMenus();
        _title = TitleScreen.Main;
        Window.Title = "Driftlanders";
    }

    // ---------------------------------------------------------------- update

    bool Pressed(KeyboardState k, Keys key) => k.IsKeyDown(key) && !_prevKeys.IsKeyDown(key);

    protected override void Update(GameTime gameTime)
    {
        double dt = gameTime.ElapsedGameTime.TotalSeconds;
        _elapsed += dt;
        var keys = IsActive || _options.Bot != null ? Keyboard.GetState() : default;
        var mouse = Mouse.GetState();
        var pad = GamePad.GetState(PlayerIndex.One);

        if (Pressed(keys, Keys.F11)) _graphics.ToggleFullScreen();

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
            if (Pressed(keys, Keys.Escape)) Exit();
            else if (Pressed(keys, Keys.F1)) ChooseWorld(false);
            else if (Pressed(keys, Keys.F2)) ChooseWorld(true);
            else if (Pressed(keys, Keys.F3)) OpenJoin();
        }
        else
        {
            var ui = _ui!;
            if (Pressed(keys, Keys.Escape) && ui.Open) ui.Open = false;
            else if (Pressed(keys, Keys.Escape)) { _menuOpen = true; _menuNote = ""; }
            else
            {
                if (Pressed(keys, Keys.F3)) _debug = !_debug;
                // Z steps through three zoom levels: normal, close (twice the size), far (half).
                if (Pressed(keys, Keys.Z)) _zoom = _zoom < 1f ? 1f : _zoom < 2f ? 2f : 0.5f;
                var m = _options.FakeMouse is { } fm ? new Point(fm[Math.Min(_fakeClicks, fm.Count - 1)].X, fm[Math.Min(_fakeClicks, fm.Count - 1)].Y) : WindowToView(mouse.Position);
                ui.Update(_session.MyInventory, k => Pressed(keys, k), IsActive ? mouse : _prevMouse, _prevMouse, m);

                _botJump = false;
                var move = _options.Bot is "chop" or "build" ? ChopBotMove(ui)
                    : _options.Bot == "dig" ? DigBotMove(ui) : Iso.ScreenDirToWorld(ReadScreenMove(keys, pad));
                bool jump = keys.IsKeyDown(Keys.Space) || pad.IsButtonDown(Buttons.A) || _botJump;
                _session.Update(dt, move, jump, fastTime: keys.IsKeyDown(Keys.T));

                // Selected face: the top or side of the ground or a block under the mouse, if it's in
                // reach (3 hexes, 3 levels). Shown for every item; E or click acts on it (blocks go
                // against it). Without one (mouse off the world, gamepad), tools act on what you face.
                var hold = Enum.TryParse<ItemId>(_options.Select, true, out var sel) ? sel : ItemId.OakLog;
                if (_options.StartLogs > 0 && _options.Bot == null && _session.MyInventory.Has(hold) && ui.Toolbar.SelectedItem != hold)
                { ui.Toolbar.Assign(2, hold); ui.Toolbar.Selected = 2; }
                var item = ui.Toolbar.SelectedItem;
                _session.SetHeld(_session.MyInventory.Has(item) ? item : ItemId.None);
                bool placing = item != ItemId.None && (ItemCatalog.Get(item).Places != BlockKind.None || ItemCatalog.Get(item).Fills != TileKind.Sky);
                bool overUi = ui.MouseOverUi(m);
                if (_options.Bot is not ("build" or "dig"))
                    _placeTarget = (_options.Bot == null && IsActive || _options.FakeMouse != null) && !overUi ? HoveredFace(m) : null;

                // Interact with the selected item: E, or left click on the world (not on the UI).
                bool clickHeld = IsActive && mouse.LeftButton == ButtonState.Pressed && !overUi;
                bool clickPressed = clickHeld && _prevMouse.LeftButton == ButtonState.Released;
                if (_options.ClickEvery > 0 && _elapsed - _lastFakeClick >= _options.ClickEvery && _elapsed > 1.5)
                { _lastFakeClick = _elapsed; clickPressed = clickHeld = true; _fakeClicks++; }
                if (_renderer != null) _renderer.PickWalls = ItemCatalog.ToolOf(item) == ToolKind.Axe;
                // Walls take two picks: the tile one starts in, then a tile in line with it.
                bool walling = item == ItemId.OakWall && _session.MyInventory.Has(item);
                _wallRun = null;
                if (!walling || _session.World == null || _session.MyState is not { Mode: PlayerMode.Walking }) _wallStart = null;
                else
                {
                    bool press = Pressed(keys, Keys.E) || clickPressed;
                    if (IsActive && mouse.RightButton == ButtonState.Pressed) _wallStart = null;
                    (int Q, int R, int Level)? hover = _placeTarget is { } hp ? ItemUse.WallCell(_session.World, hp) : null;
                    if (_wallStart is not { } ws) { if (press && hover != null) _wallStart = hover; }
                    else if (hover is { } h)
                    {
                        _wallRun = SnapLine(ws.Q, ws.R, h.Q, h.R);
                        if (press && _wallRun is not { } run) _wallStart = null;   // the same tile again: never mind
                        else if (press && ItemUse.WallProblem(_session.World, _session.MyState.Value, _session.MyInventory, ws.Q, ws.R, ws.Level, _wallRun!.Value.Dir, _wallRun.Value.Length) == null)
                        {
                            _session.PlaceWall(ws.Q, ws.R, ws.Level, _wallRun.Value.Dir, _wallRun.Value.Length);
                            _wallStart = null;
                            _wallRun = null;
                        }
                    }
                }
                // Right click with torches in hand takes the torch under the mouse back.
                bool rightPressed = IsActive && !overUi && mouse.RightButton == ButtonState.Pressed && _prevMouse.RightButton == ButtonState.Released;
                if (_options.TakeAt > 0 && _elapsed >= _options.TakeAt) { _options.TakeAt = 0; rightPressed = true; }
                // A rock comes up with a right click whatever you hold.
                if (rightPressed && _placeTarget is { } torch && _session.World is { } tw && _session.MyState is { } ts
                    && (item == ItemId.Torch || tw.Edits.BlockAt(torch.Q, torch.R, torch.Level) == BlockKind.Rock)
                    && ItemUse.CanPickUpTorch(tw, ts, torch))
                    _session.TakeAt(torch);
                // Blocks: one per press, so a held button doesn't build a tower by accident. Tools: keep going while held.
                bool act = walling ? false : placing ? Pressed(keys, Keys.E) || clickPressed || _botWantsUse
                                   : keys.IsKeyDown(Keys.E) || clickHeld || _botWantsUse;
                if (act && item != ItemId.None)
                {
                    if (_placeTarget is { } pt)
                    {
                        if (WouldActHere(item, pt)) _session.UseItemAt(item, pt);
                    }
                    else if (!placing) _session.UseItem(item);
                }
                // Test aid: craft the first recipe in the book a few times.
                if (_crafted < _options.CraftTimes && _elapsed > 1.0 + _crafted * 0.1)
                {
                    _crafted++;
                    _session.Craft(RecipeCatalog.All[0]);
                }
                ui.Sync(_session.MyInventory, _session.Now);
                if (_options.SaveAt > 0 && _elapsed >= _options.SaveAt) { _options.SaveAt = 0; SaveGame(); }

                if (_session.EndReason is { } reason) EndSession(reason);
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

        if (_options.QuitAfter > 0 && _elapsed >= _options.QuitAfter)
        {
            _options.QuitAfter = 0;
            if (!string.IsNullOrEmpty(_options.Screenshot)) _screenshotPending = true;
            else Exit();
        }
        base.Update(gameTime);
    }

    bool _screenshotPending;
    bool _botWantsUse, _botJump, _building;
    double _lastFakeClick;
    int _fakeClicks;
    Pick? _placeTarget;
    /// <summary>Building a wall: the cell picked first, and where the mouse would run it to.</summary>
    (int Q, int R, int Level)? _wallStart;
    (int Dir, int Length)? _wallRun;
    string _wallNote = "";

    /// <summary>
    /// The straight run from hex a that best matches pointing at hex b: the
    /// nearest of the six directions, and how many steps along it. Null for the same hex.
    /// </summary>
    static (int Dir, int Length)? SnapLine(int aq, int ar, int bq, int br)
    {
        if (aq == bq && ar == br) return null;
        var (ax, ay) = Hex.Center(aq, ar);
        var (bx, by) = Hex.Center(bq, br);
        int best = 0;
        float bestDot = float.MinValue;
        for (int i = 0; i < 6; i++)
        {
            var (nx, ny) = Hex.Center(Hex.Neighbors[i].Dq, Hex.Neighbors[i].Dr);
            float dot = ((bx - ax) * nx + (by - ay) * ny) / (nx * nx + ny * ny);
            if (dot > bestDot) { bestDot = dot; best = i; }
        }
        return (best, Math.Clamp((int)MathF.Round(bestDot), 1, ItemUse.MaxWallLength));
    }

    /// <summary>The face under the mouse, among those within reach.</summary>
    Pick? HoveredFace(Point mouseView)
    {
        if (_renderer == null || _session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return null;
        // Ground between you and the camera is see-through and the mouse goes past it; Shift picks it instead.
        var keys = Keyboard.GetState();
        bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift);
        // Underground you can only pick what you could see from where you stand: nothing through solid rock.
        bool sightOnly = _renderer.Underground;
        const float Eye = 1.2f;
        bool Ok(Pick p) => ItemUse.InReach(world, s, p) && (!sightOnly || p.IsWall || world.CanSeeCell(s.X, s.Y, s.Z + Eye, p.Q, p.R, p.Level));
        var pick = _renderer.PickFace(mouseView.ToVector2(), Nearby(s), Ok, shift);
        _ghostUnderMouse = !shift && _renderer.PickFace(mouseView.ToVector2(), Nearby(s), Ok, true) is { IsWall: false } g
            && _renderer.IsGhost(g.Q, g.R, g.Level);
        // With an axe out, a tree under the mouse is what's selected (unless a block or wall the axe takes is).
        _treeTarget = null;
        bool axe = _ui != null && ItemCatalog.ToolOf(_ui.Toolbar.SelectedItem) == ToolKind.Axe;
        bool onBlock = pick is { } pk && (pk.IsWall || world.Edits.BlockAt(pk.Q, pk.R, pk.Level) != BlockKind.None);
        if (axe && !onBlock && _renderer.PickTree(mouseView.ToVector2(), Nearby(s)) is { } tree)
        {
            var under = new Pick(tree.Q, tree.R, world.NaturalHeight(tree.Q, tree.R) - 1);
            if (Ok(under)) { _treeTarget = tree; _ghostUnderMouse = false; return under; }
        }
        return pick;
    }

    /// <summary>The tree under the mouse while an axe is held; the selection is then the ground it stands on.</summary>
    (int Q, int R)? _treeTarget;

    /// <summary>The mouse is over a see-through block that Shift would pick.</summary>
    bool _ghostUnderMouse;

    /// <summary>Hexes within PlaceRange steps of the player (sky ones too: blocks can hang out there).</summary>
    static System.Collections.Generic.IEnumerable<(int Q, int R)> Nearby(PlayerState s)
    {
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        int n = SimConfig.PlaceRange;
        for (int r = pr - n; r <= pr + n; r++)
            for (int q = pq - n; q <= pq + n; q++)
                if (Hex.Distance(q, r, pq, pr) <= n) yield return (q, r);
    }

    bool WouldActHere(ItemId item, Pick p) =>
        _session?.World is { } w && _session.MyState is { } s && _session.MyInventory.Has(item)
        && ItemUse.WouldActAt(w, item, s, p, _session.AllPlayers());

    /// <summary>
    /// Test bot (--bot=dig): stands still and digs the hexes around it, one
    /// column at a time as deep as it can reach, with whichever tool fits.
    /// </summary>
    Vector2 DigBotMove(InventoryUi ui)
    {
        _botWantsUse = false;
        _placeTarget = null;
        if (_session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return Vector2.Zero;
        var (sq, sr) = Hex.FromPixel(s.X, s.Y);
        foreach (var c in Nearby(s))
        {
            if (Hex.Distance(c.Q, c.R, sq, sr) != 1) continue;
            int top = world.NaturalHeight(c.Q, c.R);
            if (top == IslandWorld.NoGround) continue;
            var pick = new Pick(c.Q, c.R, top - 1);
            foreach (var row in _session.MyInventory.Rows)
            {
                if (ItemCatalog.ToolOf(row.Id) is not (ToolKind.Shovel or ToolKind.Pickaxe) || !WouldActHere(row.Id, pick)) continue;
                ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(row.Id));
                _placeTarget = pick;
                _botWantsUse = true;
                return Vector2.Zero;
            }
        }
        return Vector2.Zero;
    }

    /// <summary>
    /// Test bot (--bot=chop): walks to the nearest tree, chops it down, plants
    /// the acorn, and moves on. Returns a world-space move.
    /// </summary>
    Vector2 ChopBotMove(InventoryUi ui)
    {
        _botWantsUse = false;
        if (_session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return Vector2.Zero;
        var inv = _session.MyInventory;

        // Build bot: once it has a few logs, stack them around itself and hop about.
        if (_options.Bot == "build" && inv.Count(ItemId.OakLog) >= 1 && (inv.Count(ItemId.OakLog) >= 6 || _building))
        {
            _building = true;
            ui.Toolbar.Assign(2, ItemId.OakLog);
            ui.Toolbar.Selected = 2;
            _placeTarget = null;
            var (sq, sr) = Hex.FromPixel(s.X, s.Y);
            foreach (var c in Nearby(s))
            {
                int top = world.ColumnTop(c.Q, c.R);
                if (top == IslandWorld.NoGround) continue;
                // Build a beam off the side of a 3-high post, else stack posts.
                var side = new Pick(c.Q, c.R, 2, 0);
                if (world.Edits.BlockAt(c.Q, c.R, 2) != BlockKind.None && WouldActHere(ItemId.OakLog, side)) { _placeTarget = side; break; }
                var onTop = new Pick(c.Q, c.R, top - 1);
                if (Hex.Distance(c.Q, c.R, sq, sr) == 2 && (c.Q + c.R * 3) % 4 == 0 && top < 3 && WouldActHere(ItemId.OakLog, onTop))
                { _placeTarget = onTop; break; }
            }
            _botWantsUse = _placeTarget != null;
            _botJump = ((int)(_elapsed * 2)) % 3 == 0;
            return Vector2.Zero;
        }

        // Felled trees leave their logs and acorn on the ground: walk over them.
        Drop? nearest = null; float nearestD = 80f;
        foreach (var d in world.Drops.All)
        {
            float dist = Vector2.Distance(new Vector2(d.X, d.Y), new Vector2(s.X, s.Y));
            if (dist < nearestD && MathF.Abs(d.Z - s.Z) < 1f) { nearestD = dist; nearest = d; }
        }
        if (nearest is { } drop)
        {
            var to = new Vector2(drop.X - s.X, drop.Y - s.Y);
            return to.Length() < 0.5f ? Vector2.Zero : Vector2.Normalize(to);
        }

        if (inv.Has(ItemId.OakAcorn))
        {
            ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(ItemId.OakAcorn));
            var (pq, pr) = ItemUse.PlantTile(s);
            if (world.CanPlantAt(pq, pr))
            { _botWantsUse = true; return Vector2.Zero; }
            return new Vector2(-s.FaceY, s.FaceX); // turn until there's room
        }

        ui.Toolbar.Selected = Math.Max(0, ui.Toolbar.SlotOf(ItemId.SimpleAxe));
        if (ItemUse.ChopTarget(world, s) != null) { _botWantsUse = true; return Vector2.Zero; }

        var (tx, ty) = Hex.FromPixel(s.X, s.Y);
        Tree? best = null; float bestD = float.MaxValue;
        for (int y = ty - 12; y <= ty + 12; y++)
            for (int x = tx - 12; x <= tx + 12; x++)
                if (world.TreeAt(x, y) is { } t && world.IsGround(x - 1, y))
                {
                    float d = Vector2.Distance(new Vector2(t.X, t.Y), new Vector2(s.X, s.Y));
                    if (d < bestD) { bestD = d; best = t; }
                }
        if (best is not { } goal) return Vector2.Zero;
        // Approach from the west side of the trunk.
        var dir = new Vector2(goal.X - 10 - s.X, goal.Y - s.Y);
        if (dir.Length() < 2f) return new Vector2(1, 0);
        dir.Normalize();
        return dir;
    }
    double _fps = 60;
    int _crafted;

    /// <summary>Movement as the player sees it on screen: x right, y down.</summary>
    Vector2 ReadScreenMove(KeyboardState k, GamePadState pad)
    {
        if (_options.Bot != null)
        {
            float t = (float)_elapsed;
            if (_options.Bot == "edge" && t < 6f) return new Vector2(1, 0.5f);
            return new Vector2(MathF.Cos(t * 1.5f), MathF.Sin(t * 1.5f));
        }
        var v = Vector2.Zero;
        if (k.IsKeyDown(Keys.A) || k.IsKeyDown(Keys.Left)) v.X -= 1;
        if (k.IsKeyDown(Keys.D) || k.IsKeyDown(Keys.Right)) v.X += 1;
        if (k.IsKeyDown(Keys.W) || k.IsKeyDown(Keys.Up)) v.Y -= 1;
        if (k.IsKeyDown(Keys.S) || k.IsKeyDown(Keys.Down)) v.Y += 1;
        var stick = pad.ThumbSticks.Left;
        if (stick.LengthSquared() > 0.04f) v += new Vector2(stick.X, -stick.Y);
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }

    // ---------------------------------------------------------------- draw

    protected override void Draw(GameTime gameTime)
    {
        double fdt = gameTime.ElapsedGameTime.TotalSeconds;
        if (fdt > 0) _fps += (1.0 / fdt - _fps) * 0.05;
        GraphicsDevice.SetRenderTarget(_scene);
        if (_session?.World is { } world)
        {
            DrawWorld(world, gameTime.TotalGameTime.TotalSeconds, gameTime.ElapsedGameTime.TotalSeconds);
            DrawGameMenus();
        }
        else DrawMenu();
        _clicked = false;

        GraphicsDevice.SetRenderTarget(null);
        GraphicsDevice.Clear(Color.Black);
        _sb.Begin(samplerState: SamplerState.PointClamp);
        _sb.Draw(_scene, ViewRect(), Color.White);
        _sb.End();

        if (_screenshotPending)
        {
            _screenshotPending = false;
            SaveScreenshot(_options.Screenshot!);
            Exit();
        }
        base.Draw(gameTime);
    }

    void DrawWorld(IslandWorld world, double time, double dt)
    {
        if (_options.Still) time = 0;   // test aid: nothing drifts or flickers
        var session = _session!;
        if (_renderer == null)
        {
            _renderer = new WorldRenderer(world, _art, _font);
            var (sx, sy) = world.SpawnTile;
            _renderer.Camera = Iso.HexCenter(sx, sy);
        }
        var players = session.Visuals(out var focus);
        if (focus is { } f)
        {
            var target = Iso.ToScreen(f.X, f.Y) + new Vector2(0, -8 - session.FocusZ * Art.LevelPx);
            if (!_cameraPlaced) { _renderer.Camera = target; _cameraPlaced = true; }
            else _renderer.Camera = Vector2.Lerp(_renderer.Camera, target, 1f - MathF.Exp(-8f * (float)dt));
        }
        _renderer.Zoom = _zoom;
        _renderer.ShakeUntil = session.TreeShakeUntil;
        _renderer.GroundHitUntil = session.GroundHitUntil;
        _renderer.Now = session.Now;
        _renderer.Target = AimTarget(session, world);
        // A face under the mouse: its border in green, the block it belongs to in yellow.
        _renderer.TargetBlock = _placeTarget != null && _renderer.Target is { } shown && shown.Pick == _placeTarget;
        // A tree picked with the axe: the tree itself is outlined, not the ground under it.
        _renderer.TreeTarget = null;
        if (_treeTarget is { } tr && _placeTarget is { } onTree && onTree.Q == tr.Q && onTree.R == tr.R)
        {
            _renderer.TreeTarget = (tr.Q, tr.R, new Color(70, 255, 70));
            _renderer.Target = null;
        }
        else if (_placeTarget == null && _ui != null && ItemCatalog.ToolOf(_ui.Toolbar.SelectedItem) == ToolKind.Axe
            && _renderer.Target is { Pick: { IsWall: false, Side: < 0 } fp } && world.TreeAt(fp.Q, fp.R) != null)
        {
            // No mouse pick: the tree the axe would hit in front of you, marked the same way.
            _renderer.TreeTarget = (fp.Q, fp.R, new Color(70, 255, 70));
            _renderer.Target = null;
        }
        _renderer.Viewer = session.MyState is { Mode: PlayerMode.Walking } me ? (me.X, me.Y, me.Z) : null;
        // Full brightness follows you down, so the ground around you keeps its steps of shade underground.
        float shadeTarget = 2f + MathF.Min(0f, session.FocusZ);
        _renderer.ShadeRef += (shadeTarget - _renderer.ShadeRef) * (1f - MathF.Exp(-5f * (float)dt));
        if (_ui?.Toolbar.SelectedItem is { } held && held != ItemId.None && ItemCatalog.Get(held).Places is var gk && gk != BlockKind.None)
            _renderer.GhostKind = gk.IsTorch() && _placeTarget is { } onFace && ItemUse.TorchSpot(world, onFace) is { } spot ? spot.Kind : gk;
        _renderer.GhostWall = null;
        _renderer.Marker = null;
        _wallNote = "";
        if (_ui?.Toolbar.SelectedItem == ItemId.OakWall && session.MyInventory.Has(ItemId.OakWall) && session.MyState is { Mode: PlayerMode.Walking } ws)
        {
            Color good = new(140, 255, 140), bad = new(255, 110, 110);
            if (_wallStart is { } from)
            {
                _renderer.Marker = (from.Q, from.R, from.Level, Color.White);
                _wallNote = "Pick a second tile in line with the first. Right click cancels.";
                if (_wallRun is { } run)
                {
                    string? problem = ItemUse.WallProblem(world, ws, session.MyInventory, from.Q, from.R, from.Level, run.Dir, run.Length);
                    int cost = ItemUse.WallCost(world, from.Q, from.R, from.Level, run.Dir, run.Length);
                    _renderer.GhostWall = (from.Q, from.R, from.Level, run.Dir, run.Length, problem == null ? good : bad);
                    _wallNote = problem ?? $"Click to build: uses {cost} Oak Wall{(cost == 1 ? "" : "s")}. Right click cancels.";
                }
            }
            else
            {
                _wallNote = "Oak Wall: pick the tile it starts in.";
                if (_placeTarget is { } hp)
                {
                    var cell = ItemUse.WallCell(world, hp);
                    _renderer.Marker = (cell.Q, cell.R, cell.Level, good);
                }
            }
        }

        float brightness = session.Clock.SkyBrightness;
        float darkness = 1f - brightness;

        _renderer.DrawSky(_sb, brightness, time);
        _renderer.DrawWorld(_sb, players, darkness);

        // Day and night: build a light map (ambient colour plus each lantern),
        // then multiply the scene by it. Nights are meant to be truly dark.
        GraphicsDevice.SetRenderTarget(_light);
        GraphicsDevice.Clear(Color.Lerp(new Color(18, 20, 38), Color.White, brightness));
        _sb.Begin(blendState: BlendState.Additive);
        var warm = new Color(255, 196, 120) * (darkness * 0.95f);
        var core = new Color(255, 230, 180) * (darkness * 0.5f);
        foreach (var l in _renderer.Lights)
        {
            float r = 78f * _zoom * (1f + 0.03f * MathF.Sin((float)time * 9f + l.X));  // a little flicker
            // Squashed 2:1 so the pool of light lies flat on the ground.
            _sb.Draw(_art.Light, new Rectangle((int)(l.X - r * 1.2f), (int)(l.Y - r * 0.5f), (int)(r * 2.4f), (int)(r * 1.2f)), warm);
            float c = r * 0.4f;
            _sb.Draw(_art.Light, new Rectangle((int)(l.X - c), (int)(l.Y - c), (int)(c * 2), (int)(c * 2)), core);
        }
        // Incendium showing in the rock glows on its own: a small orange pool, no flicker.
        var ember = new Color(255, 150, 60) * (darkness * 0.8f);
        foreach (var g in _renderer.Glows)
        {
            float r = 20f * _zoom;
            _sb.Draw(_art.Light, new Rectangle((int)(g.X - r), (int)(g.Y - r), (int)(r * 2), (int)(r * 2)), ember);
        }
        _sb.End();

        GraphicsDevice.SetRenderTarget(_scene);
        _sb.Begin(blendState: Multiply, samplerState: SamplerState.PointClamp);
        _sb.Draw(_light, Vector2.Zero, Color.White);
        _sb.End();

        DrawHud(session);
    }

    /// <summary>
    /// The face to outline. With the mouse over one in reach: that face, green
    /// if the selected item would do something there, red if a block or acorn
    /// can't go there, pale otherwise; holding blocks also shows a see-through
    /// log where it would go. Without one: what the selected tool would hit in
    /// front of the player.
    /// </summary>
    (Pick Pick, Color Color, bool Ghost)? AimTarget(GameSession session, IslandWorld world)
    {
        if (_ui == null || session.MyState is not { Mode: PlayerMode.Walking } s) return null;
        var item = _ui.Toolbar.SelectedItem;
        bool placing = item != ItemId.None && ItemCatalog.Get(item).Places != BlockKind.None;
        if (item == ItemId.OakWall && session.MyInventory.Has(item)) return null;   // walls show their own marker and ghost
        // Buried: a digging tool goes for the ground around your feet, wherever you point.
        if (ItemCatalog.ToolOf(item) is ToolKind.Shovel or ToolKind.Pickaxe && GravelFall.BuriedCell(world, s) is { } feet)
            return (new Pick(feet.Q, feet.R, feet.Level), ItemUse.CanDig(world, item, feet.Q, feet.R, feet.Level) ? new Color(140, 255, 140) : new Color(255, 110, 110), false);
        if (_placeTarget is { } pt)
        {
            bool has = session.MyInventory.Has(item);
            var brightGreen = new Color(70, 255, 70);
            if (WouldActHere(item, pt)) return (pt, brightGreen, placing);
            // Something to place that can't go here shows red; otherwise the face is simply marked.
            bool puts = item != ItemId.None && ItemCatalog.Get(item).IsPlaceable;
            return (pt, puts && has ? new Color(255, 110, 110) : brightGreen, false);
        }
        switch (item)
        {
            case ItemId.SimpleShovel or ItemId.FeroShovel or ItemId.SimplePickaxe or ItemId.FeroPickaxe:
                return ItemUse.FacingDigCell(world, item, s) is { } cell ? (new Pick(cell.Q, cell.R, cell.Level), new Color(255, 240, 200), false) : null;
            case ItemId.SimpleAxe or ItemId.FeroAxe:
                if (ItemUse.ChopTarget(world, s) is { } t)
                    return (new Pick(t.TileX, t.TileY, world.NaturalHeight(t.TileX, t.TileY) - 1), new Color(255, 240, 200), false);
                return null;
            case ItemId.OakAcorn when session.MyInventory.Has(ItemId.OakAcorn):
                var (x, y) = ItemUse.PlantTile(s);
                int nat = world.NaturalHeight(x, y);
                if (nat == IslandWorld.NoGround) return null;
                return (new Pick(x, y, nat - 1), world.CanPlantAt(x, y) ? new Color(140, 255, 140) : new Color(255, 110, 110), false);
            default:
                return null;
        }
    }

    void DrawHud(GameSession session)
    {
        _sb.Begin(samplerState: SamplerState.PointClamp);
        string role = session.IsOffline ? "Single player" : session.IsHost ? "Hosting" : "Joined";
        int n = session.PlayerCount;
        string hp = session.MyState is { } st ? $"HP {Math.Max(0, st.Health)}/{SimConfig.MaxHealth}" : "";
        string players = session.IsOffline ? "" : $" | {n} player{(n == 1 ? "" : "s")}";
        string status = $"{role}{players} | {hp} | {session.Clock.ClockText}{(session.Clock.IsNight ? " night" : "")}";
        _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, 13), new Color(0, 0, 0, 110));
        _font.Draw(_sb, status, new Vector2(4, 3), Color.White);

        if (_debug && _renderer != null)
        {
            var sb = new StringBuilder();
            var world = session.World!;
            sb.AppendLine($"seed {world.Seed}  tick {session.Tick}  fps {_fps:0}");
            if (session.MyState is { } m)
            {
                var (tx, ty) = Hex.FromPixel(m.X, m.Y);
                var island = world.IslandAtTile(tx, ty);
                sb.AppendLine($"hex {tx},{ty}  island {(island is { } i ? $"{i.Size} r={i.Radius:0.0}" : "-")}  difficulty {world.DifficultyAtTile(tx, ty):0.0}");
            }
            sb.AppendLine($"tiles drawn {_renderer.TilesDrawn}  chunks {_renderer.Tiles.ChunkCount}");
            if (!session.IsHost && session.Prediction is { } p)
                sb.AppendLine($"unacked inputs {p.PendingCount}  last correction {p.LastCorrection:0.00}px  ping {session.Ping} ms");
            _sb.Draw(_art.Pixel, new Rectangle(0, 14, WorldRenderer.ViewW, 40), new Color(0, 0, 0, 110));
            _font.Draw(_sb, sb.ToString(), new Vector2(4, 17), new Color(200, 255, 200));
        }
        else if (session.Status.Length > 0)
        {
            int w = _font.Measure(session.Status);
            _font.Draw(_sb, session.Status, new Vector2((WorldRenderer.ViewW - w) / 2, 170), Color.White);
        }
        string help = session.IsHost ? "E/click use  Space jump  I items  T time  Z zoom  Esc menu" : "E/click use  Space jump  I items  Z zoom  Esc menu";
        _font.Draw(_sb, help, new Vector2(WorldRenderer.ViewW - _font.Measure(help) - 4, 3), Color.White * 0.6f);
        if (_wallNote.Length == 0 && session.World is { } hw && session.MyState is { } hs)
        {
            if (GravelFall.BuriedCell(hw, hs) != null) _wallNote = "Buried! Dig yourself out with a shovel.";
            else if (_ghostUnderMouse && _placeTarget != null) _wallNote = _renderer?.Underground == true ? "Hold Shift to pick the hidden block in front." : "Hold Shift to pick the see-through block in front.";
        }
        if (_wallNote.Length > 0 && _ui is not { Open: true })
        {
            int nw = _font.Measure(_wallNote);
            _sb.Draw(_art.Pixel, new Rectangle((WorldRenderer.ViewW - nw) / 2 - 4, 294, nw + 8, 11), new Color(0, 0, 0, 120));
            _font.Draw(_sb, _wallNote, new Vector2((WorldRenderer.ViewW - nw) / 2, 296), Color.White);
        }
        _ui?.Draw(_sb, session.MyInventory);
        _sb.End();
    }

    void DrawCentered(string text, int y, Color color, int scale)
    {
        int w = _font.Measure(text) * scale;
        _font.Draw(_sb, text, new Vector2((WorldRenderer.ViewW - w) / 2, y), color, scale);
    }

    /// <summary>Largest 16:9 rectangle that fits the window, centred.</summary>
    Rectangle ViewRect()
    {
        var pp = GraphicsDevice.PresentationParameters;
        float scale = MathF.Min(pp.BackBufferWidth / (float)WorldRenderer.ViewW, pp.BackBufferHeight / (float)WorldRenderer.ViewH);
        if (scale >= 1f) scale = MathF.Floor(scale * 2f) / 2f; // whole or half steps keep pixels even
        int w = (int)(WorldRenderer.ViewW * scale), h = (int)(WorldRenderer.ViewH * scale);
        return new Rectangle((pp.BackBufferWidth - w) / 2, (pp.BackBufferHeight - h) / 2, w, h);
    }

    Point WindowToView(Point p)
    {
        var r = ViewRect();
        return new Point((p.X - r.X) * WorldRenderer.ViewW / Math.Max(1, r.Width), (p.Y - r.Y) * WorldRenderer.ViewH / Math.Max(1, r.Height));
    }

    void SaveScreenshot(string path)
    {
        using var big = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW * 2, WorldRenderer.ViewH * 2);
        GraphicsDevice.SetRenderTarget(big);
        _sb.Begin(samplerState: SamplerState.PointClamp);
        _sb.Draw(_scene, new Rectangle(0, 0, big.Width, big.Height), Color.White);
        _sb.End();
        GraphicsDevice.SetRenderTarget(null);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        big.SaveAsPng(fs, big.Width, big.Height);
        Console.WriteLine($"[drift] screenshot saved to {path}");
    }

    protected override void UnloadContent()
    {
        _session?.Dispose();
        _art?.Dispose();
        _scene?.Dispose();
        _light?.Dispose();
    }
}
