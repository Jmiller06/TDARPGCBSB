using System;
using Driftlanders.Core.Save;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// The menus: the title screen, the choice between a new and the saved world,
/// the in-game menu on Escape, and Options. Buttons are drawn and clicked in
/// one place (Button); what a click does runs at the start of the next update.
/// </summary>
public sealed partial class DriftGame
{
    enum TitleScreen { Main, ChooseWorld }

    TitleScreen _title;
    /// <summary>On the world choice: is it for hosting (else single player)?</summary>
    bool _chooseForHost;
    /// <summary>The in-game menu is up (Escape).</summary>
    bool _menuOpen;
    /// <summary>Options is up, over the title screen or over the in-game menu.</summary>
    bool _optionsOpen;
    /// <summary>The Help panel is up (Miller, 0.5.1: the controls moved off the top of the screen into the pause menu).</summary>
    bool _helpOpen;
    /// <summary>The Join by IP box is up, over the title screen.</summary>
    bool _joinOpen;
    string _nameEdit = "";
    string _optionsStatus = "", _menuNote = "";
    bool _confirmOverwrite;
    /// <summary>The host's address was just copied from the menu.</summary>
    bool _copied;

    /// <summary>A click that happened this update, for Button to claim while drawing.</summary>
    bool _clicked;
    Point _mouseView;
    /// <summary>What the claimed click does, run at the start of the next update (never mid-draw).</summary>
    Action? _pending;

    static readonly Color Dim = new(0, 0, 0, 150);
    static readonly Color PanelBg = new(16, 20, 32, 235), PanelLine = new(90, 110, 150);

    string PlayerName => _options.Name ?? GameData.DisplayName;

    // ---------------------------------------------------------------- actions

    void ChooseWorld(bool host)
    {
        _title = TitleScreen.ChooseWorld;
        _chooseForHost = host;
        _menuStatus = "";
    }

    void StartWorld(bool host, bool saved)
    {
        WorldSave? save = null;
        if (saved)
        {
            save = GameData.LoadWorld();
            if (save == null) { _menuStatus = GameData.HasWorld ? "The saved world could not be read." : "No saved world yet."; return; }
        }
        if (host)
        {
            var (session, error) = GameSession.Host(_options, _options.Port, NewSeed(), PlayerName, save);
            Begin(session, error);
        }
        else Begin(GameSession.Solo(_options, NewSeed(), PlayerName, save), null);
        // Your quick slots come back the way you left them.
        if (_session != null && save is { Toolbar.Length: > 0 }) _ui?.RestoreToolbar(save.Toolbar);
        if (_session != null) _title = TitleScreen.Main;
    }

    void OpenJoin()
    {
        _joinOpen = true;
        _menuStatus = "";
    }

    /// <summary>Where the question about an update on offer stands. It is asked once each time the game starts; the button under Options asks it again.</summary>
    enum UpdateAsk { First, BreaksSaves, Declined }
    UpdateAsk _updateAsk;

    /// <summary>The update question is up, over the title screen (and nothing else).</summary>
    bool AskingToUpdate => _updater.Offered != null && _updateAsk != UpdateAsk.Declined && _session == null && !_optionsOpen && !_joinOpen
        && _builder == BuilderScreen.None && _title == TitleScreen.Main;

    /// <summary>Yes to the update: on to the second warning if it breaks old saves, else it downloads.</summary>
    void AcceptUpdate()
    {
        if (_updater.BreaksSaves && _updateAsk == UpdateAsk.First) { _updateAsk = UpdateAsk.BreaksSaves; return; }
        _updateAsk = UpdateAsk.Declined;   // (should the download fail, the button offers it again)
        _updater.Accept();
    }

    /// <summary>The question before an update (Miller, 0.5.2), and the extra warning when the new version can't load old saves.</summary>
    void DrawUpdateAsk()
    {
        bool breaks = _updateAsk == UpdateAsk.BreaksSaves;
        int cx = WorldRenderer.ViewW / 2;
        var panel = new Rectangle(cx - 170, 100, 340, 152);
        Panel(panel, breaks ? "OLD SAVES WILL NOT LOAD" : "UPDATE AVAILABLE");
        string[] lines = breaks
            ? new[] { $"Version {_updater.Offered} cannot load worlds saved", "in the version you have now.", "", "If you update, you will not be able", "to open your saved world again." }
            : new[] { $"Version {_updater.Offered} is out. You have {GameVersion.Current}.", "", "Warning: after updating, existing saves", "may not work properly." };
        for (int i = 0; i < lines.Length; i++)
            DrawCentered(lines[i], panel.Y + 42 + i * 13, breaks && i >= 3 ? new Color(255, 140, 140) : i >= 2 ? new Color(255, 225, 150) : Color.White, 1);
        Button(new Rectangle(panel.X + 16, panel.Bottom - 34, 148, 22), breaks ? "Update Anyway" : "Update", AcceptUpdate);
        Button(new Rectangle(panel.Right - 16 - 148, panel.Bottom - 34, 148, 22), "Not Now  (Esc)", () => _updateAsk = UpdateAsk.Declined);
    }

    static bool IsAddressChar(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or ':';

    /// <summary>Puts the clipboard's text in the address box, in place of what was there (stray spaces and the like dropped).</summary>
    void PasteAddress()
    {
        var sb = new System.Text.StringBuilder();
        foreach (char c in Clipboard.GetText())
            if (IsAddressChar(c) && sb.Length < 40) sb.Append(c);
        if (sb.Length > 0) { _address = sb.ToString(); _menuStatus = ""; }
        else _menuStatus = "Nothing to paste: the clipboard holds no address.";
    }

    void OpenOptions()
    {
        _optionsOpen = true;
        _nameEdit = PlayerName;
        _optionsStatus = "";
    }

    void SaveName()
    {
        string name = GameData.CleanName(_nameEdit);
        _nameEdit = name;
        _options.Name = null;   // a typed name replaces one given on the command line
        _optionsStatus = GameData.SaveDisplayName(name) ?? (name.Length == 0 ? "Name cleared." : $"Saved. You are {name}.");
        _session?.SetMyName(name);
    }

    /// <summary>Saves the world to disk. Returns whether it is safely saved (false: not the host, a confirmation is needed, or the write failed).</summary>
    bool SaveGame()
    {
        if (_session is { Testing: not null } or { World.IsCanvas: true }) { _menuNote = "Nothing to save here."; return false; }   // a test or a canvas is never the saved world
        if (_session is not { IsHost: true } session || session.ToSave() is not { } save)
        {
            _menuNote = "Only the host can save the world.";
            return false;
        }
        // One save profile: saving a different world replaces the one on disk, so ask once.
        if (!_confirmOverwrite && GameData.LoadWorld() is { } onDisk && onDisk.Seed != save.Seed)
        {
            _confirmOverwrite = true;
            _menuNote = "This replaces your other saved\nworld. Press the button again.";
            return false;
        }
        _confirmOverwrite = false;
        if (_ui != null) save.Toolbar = _ui.Toolbar.Encode();
        string? error = GameData.SaveWorld(save);
        _menuNote = error ?? "World saved.";
        Console.WriteLine($"[drift] {_menuNote} ({save.Players.Count} players, {save.Edits.Count} edits)");
        return error == null;
    }

    /// <summary>The host saves the world and leaves; if the save doesn't go through, they stay, with the reason shown. Anyone else just leaves.</summary>
    void SaveAndExit()
    {
        if (_session is { IsHost: true } && !SaveGame()) return;
        EndSession("");
    }

    void CloseMenus()
    {
        _menuOpen = _optionsOpen = _helpOpen = false;
        _copied = false;
        _menuNote = "";
        _confirmOverwrite = false;
    }

    /// <summary>Escape and Enter while a menu is up. Returns true if a menu handled this frame's keys.</summary>
    bool UpdateMenus(KeyboardState keys)
    {
        if (_optionsOpen)
        {
            if (Pressed(keys, Keys.Escape)) _optionsOpen = false;
            else if (Pressed(keys, Keys.Enter)) SaveName();
            return true;
        }
        if (_session != null)
        {
            if (!_menuOpen) return false;
            if (_helpOpen) { if (Pressed(keys, Keys.Escape)) _helpOpen = false; return true; }
            if (Pressed(keys, Keys.Escape)) CloseMenus();
            return true;
        }
        if (AskingToUpdate)
        {
            if (Pressed(keys, Keys.Escape)) _updateAsk = UpdateAsk.Declined;
            return true;
        }
        if (_joinOpen)
        {
            bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
            if (Pressed(keys, Keys.Escape)) _joinOpen = false;
            else if (Pressed(keys, Keys.Enter)) { StartJoin(); if (_session != null) _joinOpen = false; }
            else if (ctrl && Pressed(keys, Keys.V)) PasteAddress();
            else if (ctrl && Pressed(keys, Keys.C)) Clipboard.SetText(_address);
            return true;
        }
        if (_title == TitleScreen.ChooseWorld)
        {
            if (Pressed(keys, Keys.Escape)) _title = TitleScreen.Main;
            return true;
        }
        if (UpdateBuilderKeys(keys)) return true;
        return false;
    }

    void OnTextInput(object? sender, TextInputEventArgs e)
    {
        if (BuilderTextInput(e)) return;
        if (CanvasTextInput(e)) return;
        if (_session != null && _chat.Open && !_menuOpen && !_optionsOpen)
        {
            var mods = Keyboard.GetState();
            if (mods.IsKeyDown(Keys.LeftControl) || mods.IsKeyDown(Keys.RightControl)) return;   // Ctrl+V is handled as a key
            if (e.Key == Keys.Back) _chat.Type('\b', _elapsed);
            else if (!char.IsControl(e.Character)) _chat.Type(e.Character, _elapsed);
            return;
        }
        if (_session != null && _ui is { SearchFocused: true, Open: true } inv && !_menuOpen && !_optionsOpen)
        {
            var held2 = Keyboard.GetState();
            if (held2.IsKeyDown(Keys.LeftControl) || held2.IsKeyDown(Keys.RightControl)) return;   // Ctrl+V is handled as a key
            inv.TypeSearch(e.Key == Keys.Back ? '\b' : e.Character);
            return;
        }
        if (_optionsOpen)
        {
            if (e.Key == Keys.Back) { if (_nameEdit.Length > 0) _nameEdit = _nameEdit[..^1]; }
            else if (GameData.IsNameChar(e.Character) && _nameEdit.Length < GameData.MaxNameLength) _nameEdit += e.Character;
            _optionsStatus = "";
            return;
        }
        if (_session != null || !_joinOpen) return;
        var held = Keyboard.GetState();
        if (held.IsKeyDown(Keys.LeftControl) || held.IsKeyDown(Keys.RightControl)) return;   // Ctrl+V and Ctrl+C are handled as keys
        if (e.Key == Keys.Back) { if (_address.Length > 0) _address = _address[..^1]; return; }
        char c = e.Character;
        if (_address.Length < 40 && IsAddressChar(c))
            _address += c;
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Draws a button; a click on it this frame queues <paramref name="onClick"/>.</summary>
    void Button(Rectangle r, string text, Action onClick, bool enabled = true)
    {
        bool hover = enabled && r.Contains(_mouseView);
        _sb.Draw(_art.Pixel, r, !enabled ? new Color(44, 50, 62) : hover ? new Color(60, 90, 140) : new Color(40, 64, 104));
        _sb.Draw(_art.Pixel, new Rectangle(r.X, r.Bottom - 2, r.Width, 2), new Color(20, 32, 56));
        int w = _font.Measure(text);
        _font.Draw(_sb, text, new Vector2(r.X + (r.Width - w) / 2, r.Y + (r.Height - PixelFont.GlyphH) / 2), enabled ? Color.White : Color.White * 0.4f);
        if (hover && _clicked) { _clicked = false; _pending = () => { Sfx.Play("ui_click", 0.6f, 0f); onClick(); }; }
    }

    void Panel(Rectangle r, string title)
    {
        _sb.Draw(_art.Pixel, r, PanelBg);
        _sb.Draw(_art.Pixel, new Rectangle(r.X, r.Y, r.Width, 1), PanelLine);
        _sb.Draw(_art.Pixel, new Rectangle(r.X, r.Bottom - 1, r.Width, 1), PanelLine);
        _sb.Draw(_art.Pixel, new Rectangle(r.X, r.Y, 1, r.Height), PanelLine);
        _sb.Draw(_art.Pixel, new Rectangle(r.Right - 1, r.Y, 1, r.Height), PanelLine);
        int w = _font.Measure(title) * 2;
        _font.Draw(_sb, title, new Vector2(r.X + (r.Width - w) / 2, r.Y + 10), Color.White, 2);
    }

    void DrawSkyBackdrop()
    {
        GraphicsDevice.Clear(new Color(150, 186, 222));
        // A few clouds so the menu isn't a flat panel.
        for (int i = 0; i < 7; i++)
        {
            float x = (float)(((_options.Still ? 0 : _elapsed) * (6 + i) + i * 137) % 760) - 60;
            _sb.Draw(_art.Cloud, new Vector2(x, 40 + i * 44), null, Color.White * 0.7f, 0, new Vector2(48, 22), 1.5f + (i % 3) * 0.4f, SpriteEffects.None, 0);
        }
        _font.Draw(_sb, $"v{GameVersion.Current}", new Vector2(4, WorldRenderer.ViewH - 11), new Color(40, 60, 90));
    }

    void DrawMenu()
    {
        _sb.Begin(samplerState: SamplerState.PointClamp);
        DrawSkyBackdrop();
        int cx = WorldRenderer.ViewW / 2;
        if (_optionsOpen) DrawOptions();
        else if (_builder != BuilderScreen.None) DrawBuilder();
        else if (_title == TitleScreen.ChooseWorld)
        {
            DrawCentered(_chooseForHost ? "HOST A WORLD" : "SINGLE PLAYER", 70, Color.White, 3);
            var saved = GameData.WorldSavedAt;
            Button(new Rectangle(cx - 90, 126, 180, 24), "Saved World", () => StartWorld(_chooseForHost, true), saved != null);
            DrawCentered(saved is { } at ? $"Saved {at:MMM d}, {at:h:mm tt}" : "No saved world yet.", 154, new Color(40, 60, 90), 1);
            Button(new Rectangle(cx - 90, 170, 180, 24), "New World", () => StartWorld(_chooseForHost, false));
            Button(new Rectangle(cx - 90, 214, 180, 24), "Back  (Esc)", () => _title = TitleScreen.Main);
            if (_menuStatus.Length > 0) DrawCentered(_menuStatus, 280, new Color(150, 30, 30), 1);
        }
        else
        {
            DrawCentered("DRIFTLANDERS", 70, Color.White, 3);
            bool busy = _joinOpen || AskingToUpdate;   // a box is up over the buttons
            if (_updater.Status.Length > 0) DrawCentered(_updater.Status, 338, new Color(30, 70, 40), 1);
            Button(new Rectangle(cx - 90, 126, 180, 24), "Single player  (F1)", () => ChooseWorld(false), !busy);
            Button(new Rectangle(cx - 90, 160, 180, 24), "Host a world  (F2)", () => ChooseWorld(true), !busy);
            Button(new Rectangle(cx - 90, 194, 180, 24), "Join by IP  (F3)", OpenJoin, !busy);
            Button(new Rectangle(cx - 90, 228, 180, 24), "Creator Canvas  (F4)", () => StartCanvas(), !busy);
            Button(new Rectangle(cx - 90, 262, 180, 24), "Dungeon Builder  (F5)", OpenBuilder, !busy);
            Button(new Rectangle(cx - 90, 296, 180, 24), "Exit to Desktop", Exit, !busy);
            Button(new Rectangle(WorldRenderer.ViewW - 84, 8, 76, 20), "Options", OpenOptions, !busy);
            string who = PlayerName.Length > 0 ? $"Playing as {PlayerName}" : "No display name set";
            _font.Draw(_sb, who, new Vector2(WorldRenderer.ViewW - _font.Measure(who) - 8, 32), new Color(40, 60, 90));
            if (_menuStatus.Length > 0 && !_joinOpen) DrawCentered(_menuStatus, 326, new Color(150, 30, 30), 1);
            if (_updater.Offered is { } offer) Button(new Rectangle(WorldRenderer.ViewW - 134, 46, 126, 20), $"Update to {offer}", () => _updateAsk = UpdateAsk.First, !busy);
            if (AskingToUpdate)
            {
                _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, WorldRenderer.ViewH), Dim);
                DrawUpdateAsk();
            }
            if (_joinOpen)
            {
                // Over the title screen, whose buttons wait while it's up.
                _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, WorldRenderer.ViewH), Dim);
                DrawJoin(new Rectangle(cx - 150, 105, 300, 150));
            }
        }
        _sb.End();
    }

    /// <summary>The in-game menu (or Options) over a dimmed world.</summary>
    void DrawGameMenus()
    {
        if (!_menuOpen && !_optionsOpen) return;
        _sb.Begin(samplerState: SamplerState.PointClamp);
        _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, WorldRenderer.ViewH), Dim);
        if (_optionsOpen) DrawOptions();
        else if (_helpOpen) DrawHelp();
        else
        {
            int cx = WorldRenderer.ViewW / 2;
            bool host = _session?.IsHost == true;
            var panel = new Rectangle(cx - 110, 56, 220, 216);
            Panel(panel, _session?.IsOffline == true ? "PAUSED" : "MENU");
            Button(new Rectangle(cx - 90, 90, 180, 24), "Options", OpenOptions);
            Button(new Rectangle(cx - 90, 120, 180, 24), "Help", () => _helpOpen = true);
            Button(new Rectangle(cx - 90, 150, 180, 24), host ? "Save and Exit to Title" : "Exit to Title", SaveAndExit);
            Button(new Rectangle(cx - 90, 180, 180, 24), "Return to Game  (Esc)", CloseMenus);
            // Hosting a shared world: how opening the port went, and the address to give out.
            var forward = _session?.Forward;
            string note = _menuNote.Length > 0 ? _menuNote : forward != null ? forward.Note : host ? "" : "The host saves the world.";
            if (forward?.PublicAddress is { } publicIp)
                Button(new Rectangle(cx - 90, 244, 180, 18), _copied ? "Copied" : "Copy my IP", () => { Clipboard.SetText(publicIp); _copied = true; });
            int y = 214;
            foreach (var line in note.Split('\n'))
            {
                _font.Draw(_sb, line, new Vector2(cx - _font.Measure(line) / 2, y), _menuNote == "World saved." ? new Color(170, 240, 160) : new Color(255, 225, 150));
                y += 10;
            }
        }
        _sb.End();
    }

    /// <summary>The Join by IP box: the host's address in a text field you can type or paste into.</summary>
    void DrawJoin(Rectangle panel)
    {
        Panel(panel, "JOIN BY IP");
        _font.Draw(_sb, "Host's IP address", new Vector2(panel.X + 16, panel.Y + 42), Color.White * 0.8f);
        var box = new Rectangle(panel.X + 16, panel.Y + 54, 196, 20);
        _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
        _sb.Draw(_art.Pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), new Color(255, 230, 150));
        string caret = (int)(_elapsed * 2) % 2 == 0 ? "_" : "";
        _font.Draw(_sb, _address + caret, new Vector2(box.X + 5, box.Y + 6), Color.White);
        Button(new Rectangle(box.Right + 8, box.Y, 64, 20), "Paste", PasteAddress);
        _font.Draw(_sb, "Ctrl+V pastes, Ctrl+C copies.", new Vector2(panel.X + 16, panel.Y + 82), Color.White * 0.5f);
        if (_menuStatus.Length > 0)
            _font.Draw(_sb, _menuStatus, new Vector2(panel.X + 16, panel.Y + 96), new Color(255, 140, 140));
        Button(new Rectangle(panel.X + 16, panel.Bottom - 32, 128, 22), "Join  (Enter)", () => { StartJoin(); if (_session != null) _joinOpen = false; });
        Button(new Rectangle(panel.Right - 16 - 128, panel.Bottom - 32, 128, 22), "Back  (Esc)", () => _joinOpen = false);
    }

    /// <summary>The default controls, as the Help panel lists them: a heading (no key), or a key and what it does.</summary>
    static readonly (string Key, string Does)[][] HelpColumns =
    {
        new[]
        {
            ("MOVING", ""),
            ("W A S D / Arrows", "Walk"),
            ("Space", "Jump"),
            ("Shift", "Sprint"),
            ("Ctrl", "Crouch"),
            ("Ctrl twice", "Stay crouched"),
            ("", ""),
            ("USING THINGS", ""),
            ("Left click", "Use the held item"),
            ("Right click", "Place or pick up"),
            ("Right click + drag", "Place an area or a pillar"),
            ("E", "Interact"),
            ("Alt (hold)", "Use the off hand"),
            ("R", "Turn a piece"),
            ("Shift (hold)", "Pick a hidden block"),
        },
        new[]
        {
            ("ITEMS AND PANELS", ""),
            ("1 to 0 / Wheel", "Toolbar slot"),
            ("I", "Inventory"),
            ("Tab", "Next inventory tab"),
            ("C", "Character"),
            ("T", "Talents"),
            ("L", "Quests"),
            ("Shift + Craft", "Craft 5"),
            ("", ""),
            ("OTHER", ""),
            ("Enter", "Chat"),
            ("Z", "Zoom"),
            ("F11", "Borderless full screen"),
            ("F3", "Debug readout"),
            ("Esc", "Menu"),
        },
    };

    /// <summary>Help (Miller, 0.5.1): the default controls, in two columns.</summary>
    void DrawHelp()
    {
        int cx = WorldRenderer.ViewW / 2;
        var panel = new Rectangle(cx - 280, 34, 560, 292);
        Panel(panel, "HELP");
        for (int col = 0; col < HelpColumns.Length; col++)
        {
            int x = panel.X + 24 + col * 272, y = panel.Y + 44;
            foreach (var (key, does) in HelpColumns[col])
            {
                if (does.Length == 0) _font.Draw(_sb, key, new Vector2(x, y), new Color(255, 230, 150));
                else
                {
                    _font.Draw(_sb, key, new Vector2(x, y), Color.White);
                    _font.Draw(_sb, does, new Vector2(x + 116, y), Color.White * 0.7f);
                }
                y += 14;
            }
        }
        Button(new Rectangle(cx - 60, panel.Bottom - 32, 120, 22), "Back  (Esc)", () => _helpOpen = false);
    }

    void DrawOptions()
    {
        int cx = WorldRenderer.ViewW / 2;
        var panel = new Rectangle(cx - 150, 70, 300, 240);
        Panel(panel, "OPTIONS");
        _font.Draw(_sb, "Display name", new Vector2(panel.X + 16, panel.Y + 42), Color.White * 0.8f);
        var box = new Rectangle(panel.X + 16, panel.Y + 54, 196, 20);
        _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
        _sb.Draw(_art.Pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), new Color(255, 230, 150));
        string caret = (int)(_elapsed * 2) % 2 == 0 ? "_" : "";
        _font.Draw(_sb, _nameEdit + caret, new Vector2(box.X + 5, box.Y + 6), Color.White);
        Button(new Rectangle(box.Right + 8, box.Y, 64, 20), "Save", SaveName);
        _font.Draw(_sb, "Other players see this name over your head.", new Vector2(panel.X + 16, panel.Y + 82), Color.White * 0.5f);
        if (_optionsStatus.Length > 0)
            _font.Draw(_sb, _optionsStatus, new Vector2(panel.X + 16, panel.Y + 96), _optionsStatus.StartsWith("Could not") ? new Color(255, 140, 140) : new Color(170, 240, 160));
        _font.Draw(_sb, "Volume", new Vector2(panel.X + 16, panel.Y + 116), Color.White * 0.8f);
        for (int i = 0; i < VolumeKeys.Length; i++) VolumeRow(VolumeKeys[i], new Point(panel.X + 16, panel.Y + 130 + i * 22));
        Button(new Rectangle(cx - 60, panel.Bottom - 32, 120, 22), "Back  (Esc)", () => _optionsOpen = false);
    }

    static readonly (string Key, string Label, float Default)[] VolumeKeys =
    {
        ("volume_master", "Master", 0.8f), ("volume_effects", "Effects", 1f), ("volume_music", "Music", 0.7f),
    };

    static float VolumeOf(int i) => GameData.GetVolume(VolumeKeys[i].Key, VolumeKeys[i].Default);

    /// <summary>Puts the volumes from Options into effect.</summary>
    static void ApplyVolumes()
    {
        float master = VolumeOf(0);
        Sfx.Volume = master * VolumeOf(1);
        Music.Volume = master * VolumeOf(2);
    }

    void SetVolume(string key, float value)
    {
        value = MathF.Round(Math.Clamp(value, 0f, 1f) * 10f) / 10f;
        _optionsStatus = GameData.SetVolume(key, value) ?? "";
        ApplyVolumes();
        Sfx.Play("ui_click", 0.8f, 0f);
    }

    /// <summary>One volume: its name, - and + buttons, and a bar you can click anywhere along.</summary>
    void VolumeRow((string Key, string Label, float Default) v, Point at)
    {
        float value = GameData.GetVolume(v.Key, v.Default);
        _font.Draw(_sb, v.Label, new Vector2(at.X, at.Y + 6), Color.White);
        var minus = new Rectangle(at.X + 64, at.Y, 20, 18);
        var bar = new Rectangle(minus.Right + 6, at.Y + 4, 120, 10);
        var plus = new Rectangle(bar.Right + 6, at.Y, 20, 18);
        Button(minus, "-", () => SetVolume(v.Key, value - 0.1f));
        Button(plus, "+", () => SetVolume(v.Key, value + 0.1f));
        bool hover = bar.Contains(_mouseView);
        _sb.Draw(_art.Pixel, bar, new Color(8, 10, 18));
        _sb.Draw(_art.Pixel, new Rectangle(bar.X, bar.Y, (int)MathF.Round(bar.Width * value), bar.Height), hover ? new Color(255, 236, 170) : new Color(255, 214, 120));
        _font.Draw(_sb, $"{(int)MathF.Round(value * 100)}%", new Vector2(plus.Right + 8, at.Y + 6), Color.White * 0.8f);
        if (hover && _clicked)
        {
            _clicked = false;
            float to = MathF.Ceiling((_mouseView.X - bar.X) / (float)bar.Width * 10f) / 10f;
            _pending = () => SetVolume(v.Key, to);
        }
    }
}
