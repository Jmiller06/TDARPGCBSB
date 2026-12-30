using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Dungeons;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// The Dungeon Builder, first cut (Miller's plan, 0.5.1). It grows out of the Creator Canvas: a dungeon is a project
/// (a folder) of areas, each built on a canvas of its own size and surroundings. Besides blocks an area holds markers
/// (arrival points and exits, for now), and Test Play drops you into the area as a player would find it.
///
/// Title screen: Dungeon Builder lists the projects; a project lists its areas. Opening an area puts it on the canvas.
/// </summary>
public sealed partial class DriftGame
{
    enum BuilderScreen { None, Projects, Areas, NewArea }
    BuilderScreen _builder;

    /// <summary>The dungeon project open in the builder, and the area of it on the canvas (null: none is).</summary>
    DungeonDef? _dungeon;
    AreaDef? _editArea;

    /// <summary>The one text box being typed in, in the builder's screens and panels, and what it is for.</summary>
    enum BuilderText { None, DungeonName, AreaName, Rename, MarkerName }
    BuilderText _bTextFor;
    string _bText = "";
    AreaDef? _renaming;
    string _builderNote = "";

    List<string> _projects = new();
    int _projectScroll, _areaScroll;
    int _newCols = AreaDef.DefaultCols, _newRows = AreaDef.DefaultRows;
    Surroundings _newAround;
    AreaDef? _confirmDelete;
    /// <summary>The area whose size and surroundings the New Area panel is changing (null: it is making a new one).</summary>
    AreaDef? _reshaping;

    /// <summary>The marker a click on the canvas puts down next, the marker whose settings are open, and where each marker was drawn last.</summary>
    MarkerKind? _markerTool;
    int _markerSel = -1;
    readonly List<(Rectangle Box, int Index)> _markerBoxes = new();

    /// <summary>How far the canvas's camera has been moved from its middle (areas can be bigger than the screen).</summary>
    Vector2 _canvasPan;

    /// <summary>Test Play: the area to go back to on the canvas when it ends (null: back to the area list).</summary>
    string? _testFrom;

    bool BuildingArea => _editArea != null && OnCanvas;

    // ---------------------------------------------------------------- projects and areas

    void OpenBuilder()
    {
        _projects = GameData.ListDungeons();
        _projectScroll = 0;
        _builder = BuilderScreen.Projects;
        _builderNote = "";
        _bTextFor = BuilderText.DungeonName;
        _bText = "";
        _menuStatus = "";
    }

    void CloseBuilder()
    {
        _builder = BuilderScreen.None;
        _bTextFor = BuilderText.None;
        _dungeon = null;
    }

    void NewDungeon()
    {
        string name = Blueprint.CleanName(_bText);
        if (name.Length == 0) { _builderNote = "Type a name for the dungeon first."; return; }
        if (_projects.Exists(p => string.Equals(p, name, StringComparison.OrdinalIgnoreCase))) { _builderNote = $"There is a dungeon called {name} already."; return; }
        var d = new DungeonDef { Name = name };
        if (GameData.SaveDungeon(d) is { } error) { _builderNote = error; return; }
        OpenProject(d);
    }

    void OpenProject(string name)
    {
        if (GameData.LoadDungeon(name) is { } d) OpenProject(d);
        else _builderNote = $"{name} could not be read.";
    }

    void OpenProject(DungeonDef d)
    {
        _dungeon = d;
        _builder = BuilderScreen.Areas;
        _areaScroll = 0;
        _builderNote = "";
        _bTextFor = BuilderText.None;
        _renaming = null;
        _confirmDelete = null;
    }

    void SaveProject(string done = "")
    {
        if (_dungeon == null) return;
        _builderNote = GameData.SaveDungeon(_dungeon) ?? done;
    }

    void OpenNewArea()
    {
        if (_dungeon == null) return;
        _builder = BuilderScreen.NewArea;
        _bTextFor = BuilderText.AreaName;
        _bText = _dungeon.FreeAreaName();
        _newCols = AreaDef.DefaultCols; _newRows = AreaDef.DefaultRows; _newAround = Surroundings.Sky;
        _builderNote = "";
        _reshaping = null;
    }

    /// <summary>Opens the size and surroundings of an area that exists, to change them (Miller, 0.5.1).</summary>
    void OpenReshape(AreaDef area)
    {
        if (_dungeon == null) return;
        _builder = BuilderScreen.NewArea;
        _bTextFor = BuilderText.None;
        _reshaping = area;
        (_newCols, _newRows) = area.Size;
        _newAround = area.Surroundings;
        _builderNote = "";
    }

    void ApplyReshape()
    {
        if (_dungeon == null || _reshaping is not { } area) return;
        var (edits, markers) = area.Reshape(_newCols, _newRows, _newAround);
        _reshaping = null;
        _builder = BuilderScreen.Areas;
        SaveProject(edits + markers == 0 ? $"{area.Name} changed." : $"{area.Name} changed. Off the smaller floor: {edits} built piece{(edits == 1 ? "" : "s")} and {markers} marker{(markers == 1 ? "" : "s")} removed.");
    }

    void CreateArea()
    {
        if (_reshaping != null) { ApplyReshape(); return; }
        if (_dungeon == null) return;
        string name = Blueprint.CleanName(_bText);
        if (name.Length == 0) { _builderNote = "Type a name for the area first."; return; }
        if (_dungeon.Area(name) != null) { _builderNote = $"There is an area called {name} already."; return; }
        var area = AreaDef.New(name, _newCols, _newRows, _newAround);
        _dungeon.Areas.Add(area);
        if (_dungeon.StartArea.Length == 0) _dungeon.StartArea = name;
        SaveProject();
        _builder = BuilderScreen.Areas;
        _bTextFor = BuilderText.None;
        OpenArea(area);
    }

    void CopyArea(AreaDef area)
    {
        if (_dungeon == null) return;
        _dungeon.Areas.Insert(_dungeon.Areas.IndexOf(area) + 1, area.Clone(_dungeon.FreeAreaName(area.Name)));
        SaveProject("Copied.");
    }

    void DeleteArea(AreaDef area)
    {
        if (_dungeon == null) return;
        if (_confirmDelete != area) { _confirmDelete = area; _builderNote = $"Delete {area.Name} for good? Press its Del again."; return; }
        _confirmDelete = null;
        _dungeon.Areas.Remove(area);
        if (string.Equals(_dungeon.StartArea, area.Name, StringComparison.OrdinalIgnoreCase)) _dungeon.StartArea = _dungeon.Areas.FirstOrDefault()?.Name ?? "";
        SaveProject($"Deleted {area.Name}.");
    }

    void StartRename(AreaDef area)
    {
        _renaming = area;
        _bTextFor = BuilderText.Rename;
        _bText = area.Name;
        _builderNote = "Type the new name and press Enter.";
    }

    void FinishRename()
    {
        if (_dungeon == null || _renaming == null) return;
        if (!_dungeon.RenameArea(_renaming, _bText)) { _builderNote = "That name is empty or taken."; return; }
        _renaming = null;
        _bTextFor = BuilderText.None;
        SaveProject("Renamed.");
    }

    /// <summary>Puts an area of the open project on the canvas.</summary>
    void OpenArea(AreaDef area)
    {
        if (_session != null) { Music.Stop(); Sfx.StopLoops(); _session.Dispose(); _session = null; }
        Begin(GameSession.Canvas(_options, null, PlayerName, area), null);
        _editArea = area;
        _builder = BuilderScreen.None;
        _bTextFor = BuilderText.None;
        _cameraPlaced = false;
        _zoom = 1f;
        _layer = TopLayer;
        _canvasPan = Vector2.Zero;
        _canvasPanel = CanvasPanel.None;
        _markerTool = null;
        _markerSel = -1;
        _title = TitleScreen.Main;
        Window.Title = $"Driftlanders - Dungeon Builder - {_dungeon?.Name} - {area.Name}";
    }

    /// <summary>Writes what is on the canvas into the area and the project to disk.</summary>
    void SaveArea()
    {
        if (_editArea == null || _dungeon == null || _session?.World is not { IsCanvas: true } world) return;
        _editArea.CaptureEdits(world);
        _editArea.Dark = _session.Clock.IsNight;
        CanvasSay(GameData.SaveDungeon(_dungeon) ?? $"{_editArea.Name} saved ({_editArea.Edits.Count} pieces, {_editArea.Markers.Count} markers).");
    }

    /// <summary>From the canvas back to the project's list of areas, saving first.</summary>
    void BackToAreas()
    {
        SaveArea();
        var d = _dungeon;
        EndSession("");
        if (d != null) OpenProject(d);
    }

    // ---------------------------------------------------------------- Test Play

    /// <summary>Drops a test character into the dungeon at an area: from the canvas (saved first) or from the area list.</summary>
    void StartTestPlay(AreaDef area)
    {
        if (_dungeon == null) return;
        var d = _dungeon;
        _testFrom = BuildingArea ? area.Name : null;
        if (BuildingArea) SaveArea();
        if (_session != null) { Music.Stop(); Sfx.StopLoops(); _session.Dispose(); _session = null; }
        _editArea = null;
        _builder = BuilderScreen.None;
        Begin(GameSession.TestPlay(_options, d, area.Name, PlayerName), null);
        _dungeon = d;
        _zoom = 1f;
        Window.Title = $"Driftlanders - Test Play - {d.Name}";
    }

    /// <summary>Test Play is over (Escape, or the player walked out of the dungeon): back to editing, the area as it was saved.</summary>
    void EndTestPlay(string note = "")
    {
        var d = _dungeon;
        string? back = _testFrom;
        EndSession("");
        _dungeon = d;
        if (d == null) return;
        if (back != null && d.Area(back) is { } area) { OpenArea(area); if (note.Length > 0) CanvasSay(note); }
        else { OpenProject(d); _builderNote = note; }
    }

    // ---------------------------------------------------------------- keys and typing

    /// <summary>The builder's screens over the title screen: Escape goes back a step, Enter confirms what is typed. True while one is up.</summary>
    bool UpdateBuilderKeys(KeyboardState keys)
    {
        if (_builder == BuilderScreen.None) return false;
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        if (ctrl && Pressed(keys, Keys.V) && _bTextFor != BuilderText.None) _bText = Blueprint.CleanName(_bText + Clipboard.GetText());
        if (Pressed(keys, Keys.Escape))
        {
            if (_bTextFor == BuilderText.Rename) { _renaming = null; _bTextFor = BuilderText.None; _builderNote = ""; }
            else if (_builder == BuilderScreen.NewArea) { _builder = BuilderScreen.Areas; _bTextFor = BuilderText.None; _builderNote = ""; _reshaping = null; }
            else if (_builder == BuilderScreen.Areas) OpenBuilder();
            else CloseBuilder();
        }
        else if (Pressed(keys, Keys.Enter))
        {
            if (_bTextFor == BuilderText.Rename) FinishRename();
            else if (_builder == BuilderScreen.NewArea) CreateArea();
            else if (_builder == BuilderScreen.Projects) NewDungeon();
        }
        return true;
    }

    /// <summary>Typing into the builder's text box, on the title screens or in a marker's settings.</summary>
    bool BuilderTextInput(TextInputEventArgs e)
    {
        bool title = _session == null && _builder != BuilderScreen.None && _bTextFor != BuilderText.None;
        bool marker = BuildingArea && _canvasPanel == CanvasPanel.Marker;
        if (!title && !marker) return false;
        var mods = Keyboard.GetState();
        if (mods.IsKeyDown(Keys.LeftControl) || mods.IsKeyDown(Keys.RightControl)) return true;
        if (e.Key == Keys.Back) { if (_bText.Length > 0) _bText = _bText[..^1]; }
        else if ((Blueprint.CleanName(e.Character.ToString()).Length > 0 || e.Character == ' ') && _bText.Length < 40) _bText += e.Character;
        if (marker) RenameMarker();
        return true;
    }

    /// <summary>Keys on an area's canvas that the plain canvas doesn't know: the marker settings, the marker tool, moving the camera. True if used up.</summary>
    bool UpdateAreaKeys(KeyboardState keys, double dt)
    {
        if (!BuildingArea) return false;
        if (_canvasPanel == CanvasPanel.Marker)
        {
            if (Pressed(keys, Keys.Escape) || Pressed(keys, Keys.Enter)) CloseMarker();
            else if (Pressed(keys, Keys.Delete)) DeleteMarker();
            return true;
        }
        if (_canvasPanel != CanvasPanel.None) return false;
        if (_markerTool != null && Pressed(keys, Keys.Escape)) { _markerTool = null; CanvasSay(""); return true; }
        // W A S D and the arrows move the camera over an area bigger than the screen.
        var pan = Vector2.Zero;
        if (keys.IsKeyDown(Keys.A) || keys.IsKeyDown(Keys.Left)) pan.X -= 1;
        if (keys.IsKeyDown(Keys.D) || keys.IsKeyDown(Keys.Right)) pan.X += 1;
        if (keys.IsKeyDown(Keys.W) || keys.IsKeyDown(Keys.Up)) pan.Y -= 1;
        if (keys.IsKeyDown(Keys.S) || keys.IsKeyDown(Keys.Down)) pan.Y += 1;
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        if (pan != Vector2.Zero && !ctrl && _ui is not { SearchFocused: true } && _session?.World is { } world)
        {
            _canvasPan += pan * (float)(260 * dt / Math.Max(0.5f, _zoom));
            var reach = Iso.ToScreen(world.HalfWidth, world.South);
            _canvasPan.X = Math.Clamp(_canvasPan.X, -reach.X, reach.X);
            _canvasPan.Y = Math.Clamp(_canvasPan.Y, -Iso.ToScreen(0, world.North).Y, reach.Y);
        }
        return false;
    }

    /// <summary>
    /// A left click on an area's canvas that is for a marker and not for the world: on a marker drawn there (its settings
    /// open), or, with the marker tool out, on the face under the mouse (a marker goes there). True if the click was taken.
    /// </summary>
    bool AreaClick(Point m)
    {
        if (!BuildingArea || _editArea is not { } area || _canvasPanel != CanvasPanel.None || CanvasOverUi(m) || _ui?.MouseOverUi(m) == true) return false;
        foreach (var (box, index) in _markerBoxes)
            if (box.Contains(m) && _markerTool == null) { OpenMarker(index); return true; }
        if (_markerTool is not { } kind) return false;
        if (_placeTarget is not { } pick || _session?.World is not { } world) { CanvasSay("Point at the floor, or the top of a block, to put the marker there."); return true; }
        var (oq, or) = world.CanvasOrigin;
        var (q, r, level) = pick.PlaceCell;
        area.Markers.RemoveAll(x => x.Q == q - oq && x.R == r - or && x.Level == level);   // one marker to a spot
        area.Markers.Add(new Marker(kind, area.FreeMarkerName(kind), q - oq, r - or, level));
        _markerTool = null;
        CanvasSay(kind == MarkerKind.Exit ? "Exit placed. Choose where it leads." : "Arrival point placed.");
        if (kind == MarkerKind.Exit) OpenMarker(area.Markers.Count - 1);
        return true;
    }

    void PickMarkerTool(MarkerKind kind)
    {
        _markerTool = _markerTool == kind ? null : kind;
        if (_markerTool != null) CanvasSay($"Click where the {(kind == MarkerKind.Exit ? "exit" : "arrival point")} goes. Esc cancels.");
    }

    void OpenMarker(int index)
    {
        if (_editArea == null || index < 0 || index >= _editArea.Markers.Count) return;
        _markerSel = index;
        _bText = _editArea.Markers[index].Name;
        _canvasPanel = CanvasPanel.Marker;
    }

    void CloseMarker()
    {
        // A marker left with no name gets one, so exits can always name where they lead.
        if (_editArea != null && _markerSel >= 0 && _markerSel < _editArea.Markers.Count && _editArea.Markers[_markerSel] is { Name.Length: 0 } m)
            _editArea.Markers[_markerSel] = m with { Name = _editArea.FreeMarkerName(m.Kind) };
        _canvasPanel = CanvasPanel.None;
        _markerSel = -1;
    }

    void DeleteMarker()
    {
        if (_editArea != null && _markerSel >= 0 && _markerSel < _editArea.Markers.Count) _editArea.Markers.RemoveAt(_markerSel);
        _canvasPanel = CanvasPanel.None;
        _markerSel = -1;
        CanvasSay("Marker removed.");
    }

    /// <summary>The name typed for the open marker; exits anywhere in the dungeon that led to an arrival point follow its new name.</summary>
    void RenameMarker()
    {
        if (_editArea is not { } area || _dungeon == null || _markerSel < 0 || _markerSel >= area.Markers.Count) return;
        var m = area.Markers[_markerSel];
        string to = _bText.Trim();
        if (m.Kind == MarkerKind.Arrival && m.Name.Length > 0)
            foreach (var a in _dungeon.Areas)
                for (int i = 0; i < a.Markers.Count; i++)
                    if (a.Markers[i].Kind == MarkerKind.Exit && string.Equals(a.Markers[i].TargetArea, area.Name, StringComparison.OrdinalIgnoreCase)
                        && string.Equals(a.Markers[i].TargetArrival, m.Name, StringComparison.OrdinalIgnoreCase))
                        a.Markers[i] = a.Markers[i] with { TargetArrival = to };
        area.Markers[_markerSel] = area.Markers[_markerSel] with { Name = to };
    }

    /// <summary>Steps the open exit's target area (out of the dungeon, then each area), or its arrival point there.</summary>
    void CycleTarget(bool area, int step)
    {
        if (_editArea is not { } here || _dungeon is not { } d || _markerSel < 0 || _markerSel >= here.Markers.Count) return;
        var m = here.Markers[_markerSel];
        if (area)
        {
            var names = new List<string> { "" };
            names.AddRange(d.Areas.Select(a => a.Name));
            int at = Math.Max(0, names.FindIndex(n => string.Equals(n, m.TargetArea, StringComparison.OrdinalIgnoreCase)));
            here.Markers[_markerSel] = m with { TargetArea = names[(at + step + names.Count) % names.Count], TargetArrival = "" };
        }
        else if (d.Area(m.TargetArea) is { } to)
        {
            var names = new List<string> { "" };
            names.AddRange(to.Arrivals.Select(a => a.Name));
            int at = Math.Max(0, names.FindIndex(n => string.Equals(n, m.TargetArrival, StringComparison.OrdinalIgnoreCase)));
            here.Markers[_markerSel] = m with { TargetArrival = names[(at + step + names.Count) % names.Count] };
        }
    }

    // ---------------------------------------------------------------- drawing: title screens

    void TextBox(Rectangle box, string text, bool active)
    {
        _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
        _sb.Draw(_art.Pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), active ? new Color(255, 230, 150) : PanelLine);
        string caret = active && (int)(_elapsed * 2) % 2 == 0 ? "_" : "";
        _font.Draw(_sb, text + caret, new Vector2(box.X + 5, box.Y + (box.Height - PixelFont.GlyphH) / 2), Color.White);
    }

    string Fit(string text, int width)
    {
        if (_font.Measure(text) <= width) return text;
        while (text.Length > 1 && _font.Measure(text + "..") > width) text = text[..^1];
        return text + "..";
    }

    /// <summary>The Dungeon Builder's screens over the title screen's sky.</summary>
    void DrawBuilder()
    {
        int cx = WorldRenderer.ViewW / 2;
        if (_builder == BuilderScreen.Projects)
        {
            var panel = new Rectangle(cx - 170, 30, 340, 300);
            Panel(panel, "DUNGEON BUILDER");
            _font.Draw(_sb, "Your dungeons", new Vector2(panel.X + 16, panel.Y + 38), Color.White * 0.8f);
            const int rows = 7;
            _projectScroll = Math.Clamp(_projectScroll, 0, Math.Max(0, _projects.Count - rows));
            if (_projects.Count == 0) _font.Draw(_sb, "None yet. Name one below to start.", new Vector2(panel.X + 16, panel.Y + 56), Color.White * 0.55f);
            for (int i = 0; i < rows && _projectScroll + i < _projects.Count; i++)
            {
                string name = _projects[_projectScroll + i];
                Button(new Rectangle(panel.X + 16, panel.Y + 52 + i * 22, panel.Width - 32 - (_projects.Count > rows ? 22 : 0), 19), name, () => OpenProject(name));
            }
            if (_projects.Count > rows)
            {
                Button(new Rectangle(panel.Right - 34, panel.Y + 52, 18, 19), "^", () => _projectScroll--, _projectScroll > 0);
                Button(new Rectangle(panel.Right - 34, panel.Y + 52 + (rows - 1) * 22, 18, 19), "v", () => _projectScroll++, _projectScroll + rows < _projects.Count);
            }
            _font.Draw(_sb, "New dungeon", new Vector2(panel.X + 16, panel.Y + 214), Color.White * 0.8f);
            var box = new Rectangle(panel.X + 16, panel.Y + 226, 224, 20);
            TextBox(box, _bText, true);
            Button(new Rectangle(box.Right + 8, box.Y, 76, 20), "Create", NewDungeon, Blueprint.CleanName(_bText).Length > 0);
            if (_builderNote.Length > 0) _font.Draw(_sb, Fit(_builderNote, panel.Width - 32), new Vector2(panel.X + 16, panel.Y + 252), new Color(255, 200, 140));
            Button(new Rectangle(cx - 60, panel.Bottom - 30, 120, 22), "Back  (Esc)", CloseBuilder);
        }
        else if (_dungeon is { } d && _builder == BuilderScreen.Areas)
        {
            var panel = new Rectangle(cx - 250, 14, 500, 334);
            Panel(panel, Fit(d.Name.ToUpperInvariant(), 230));
            _font.Draw(_sb, $"Tier {d.Tier}", new Vector2(panel.X + 16, panel.Y + 14), Color.White * 0.7f);
            Button(new Rectangle(panel.X + 52, panel.Y + 9, 16, 16), "-", () => { d.Tier = Math.Max(1, d.Tier - 1); SaveProject(); }, d.Tier > 1);
            Button(new Rectangle(panel.X + 70, panel.Y + 9, 16, 16), "+", () => { d.Tier = Math.Min(9, d.Tier + 1); SaveProject(); });
            _font.Draw(_sb, "Areas", new Vector2(panel.X + 16, panel.Y + 38), Color.White * 0.8f);
            _font.Draw(_sb, "Click an area to build in it, or its size to change it.", new Vector2(panel.X + 60, panel.Y + 38), Color.White * 0.5f);
            const int rows = 8;
            _areaScroll = Math.Clamp(_areaScroll, 0, Math.Max(0, d.Areas.Count - rows));
            if (d.Areas.Count == 0) _font.Draw(_sb, "No areas yet. An area is one room, or a cluster of rooms.", new Vector2(panel.X + 16, panel.Y + 58), Color.White * 0.55f);
            bool free = _bTextFor != BuilderText.Rename;
            for (int i = 0; i < rows && _areaScroll + i < d.Areas.Count; i++)
            {
                var area = d.Areas[_areaScroll + i];
                int y = panel.Y + 52 + i * 22;
                bool start = d.Start == area;
                if (_renaming == area) TextBox(new Rectangle(panel.X + 16, y, 150, 19), _bText, true);
                else Button(new Rectangle(panel.X + 16, y, 150, 19), Fit(area.Name, 142), () => OpenArea(area), free);
                var (cols, rws) = area.Size;
                Button(new Rectangle(panel.X + 169, y, 78, 19), $"{cols}x{rws} {area.Surroundings.ToString().ToLowerInvariant()}", () => OpenReshape(area), free);
                int x = panel.X + 250;
                Button(new Rectangle(x, y, 40, 19), start ? "Start*" : "Start", () => { d.StartArea = area.Name; SaveProject(); }, free && !start); x += 43;
                Button(new Rectangle(x, y, 34, 19), "Test", () => StartTestPlay(area), free); x += 37;
                if (_renaming == area) Button(new Rectangle(x, y, 50, 19), "OK", FinishRename);
                else Button(new Rectangle(x, y, 50, 19), "Rename", () => StartRename(area), free);
                x += 53;
                Button(new Rectangle(x, y, 36, 19), "Copy", () => CopyArea(area), free); x += 39;
                Button(new Rectangle(x, y, 30, 19), "Del", () => DeleteArea(area), free);
            }
            if (d.Areas.Count > rows)
            {
                Button(new Rectangle(panel.Right - 26, panel.Y + 52, 18, 19), "^", () => _areaScroll--, _areaScroll > 0);
                Button(new Rectangle(panel.Right - 26, panel.Y + 52 + (rows - 1) * 22, 18, 19), "v", () => _areaScroll++, _areaScroll + rows < d.Areas.Count);
            }
            // Checks (first cut): what to look at before playing.
            var problems = d.Problems();
            int py = panel.Y + 234;
            _font.Draw(_sb, problems.Count == 0 ? "Checks: all exits lead somewhere." : "Checks", new Vector2(panel.X + 16, py), problems.Count == 0 ? new Color(170, 240, 160) : Color.White * 0.8f);
            for (int i = 0; i < problems.Count && i < 4; i++)
                _font.Draw(_sb, Fit(i == 3 && problems.Count > 4 ? $"...and {problems.Count - 3} more." : problems[i], panel.Width - 32), new Vector2(panel.X + 16, py + 12 + i * 10), new Color(255, 200, 140));
            if (_builderNote.Length > 0) _font.Draw(_sb, Fit(_builderNote, panel.Width - 32), new Vector2(panel.X + 16, panel.Bottom - 46), new Color(170, 240, 160));
            Button(new Rectangle(panel.X + 16, panel.Bottom - 32, 100, 22), "New Area", OpenNewArea, free);
            Button(new Rectangle(panel.X + 122, panel.Bottom - 32, 150, 22), "Test Play from Start", () => StartTestPlay(d.Start!), free && d.Start != null);
            Button(new Rectangle(panel.Right - 136, panel.Bottom - 32, 120, 22), "Back  (Esc)", OpenBuilder);
        }
        else if (_dungeon is { } nd && _builder == BuilderScreen.NewArea)
        {
            var panel = new Rectangle(cx - 160, 60, 320, 240);
            Panel(panel, _reshaping != null ? "CHANGE AREA" : "NEW AREA");
            _font.Draw(_sb, "Name", new Vector2(panel.X + 16, panel.Y + 40), Color.White * 0.8f);
            if (_reshaping != null) _font.Draw(_sb, Fit(_reshaping.Name, panel.Width - 32), new Vector2(panel.X + 16, panel.Y + 58), new Color(255, 230, 150));
            else TextBox(new Rectangle(panel.X + 16, panel.Y + 52, panel.Width - 32, 20), _bText, true);
            void Stepper(string label, int y, int value, int min, int max, Action<int> set)
            {
                _font.Draw(_sb, label, new Vector2(panel.X + 16, y + 6), Color.White * 0.8f);
                Button(new Rectangle(panel.X + 110, y, 22, 19), "-5", () => set(Math.Max(min, value - 5)), value > min);
                Button(new Rectangle(panel.X + 134, y, 18, 19), "-", () => set(Math.Max(min, value - 1)), value > min);
                string v = value.ToString();
                _font.Draw(_sb, v, new Vector2(panel.X + 172 - _font.Measure(v) / 2, y + 6), new Color(255, 230, 150));
                Button(new Rectangle(panel.X + 192, y, 18, 19), "+", () => set(Math.Min(max, value + 1)), value < max);
                Button(new Rectangle(panel.X + 212, y, 22, 19), "+5", () => set(Math.Min(max, value + 5)), value < max);
            }
            Stepper("Tiles across", panel.Y + 82, _newCols, AreaDef.MinCols, AreaDef.MaxCols, v => _newCols = v);
            Stepper("Tiles deep", panel.Y + 106, _newRows, AreaDef.MinRows, AreaDef.MaxRows, v => _newRows = v);
            float screens = _newCols / (float)AreaDef.DefaultCols * (_newRows / (float)AreaDef.DefaultRows);
            _font.Draw(_sb, $"About {screens:0.#} screen{(Math.Abs(screens - 1f) < 0.05f ? "" : "s")}. One screen is {AreaDef.DefaultCols} by {AreaDef.DefaultRows}.", new Vector2(panel.X + 16, panel.Y + 130), Color.White * 0.5f);
            _font.Draw(_sb, "Around it", new Vector2(panel.X + 16, panel.Y + 152), Color.White * 0.8f);
            int bx = panel.X + 110;
            foreach (var around in new[] { Surroundings.Sky, Surroundings.Rock, Surroundings.Void })
            {
                bool on = _newAround == around;
                Button(new Rectangle(bx, panel.Y + 146, 56, 19), on ? $"[{around}]" : around.ToString(), () => _newAround = around, !on);
                bx += 60;
            }
            bool floored = _reshaping is { Bare: false };   // an area made before new ones stopped having a floor
            string what = _newAround == Surroundings.Rock ? "A stone floor with solid rock on every side."
                : _newAround == Surroundings.Sky ? (floored ? "A grass floor floating in the open sky." : "Open sky. No floor: build out from one starter block.")
                : floored ? "A stone floor with black nothing round it." : "Black nothing. No floor: build out from one starter block.";
            _font.Draw(_sb, what, new Vector2(panel.X + 16, panel.Y + 172), Color.White * 0.5f);
            if (_builderNote.Length > 0) _font.Draw(_sb, Fit(_builderNote, panel.Width - 32), new Vector2(panel.X + 16, panel.Y + 186), new Color(255, 200, 140));
            if (_reshaping is { } shaped)
            {
                // What is built stays where it is, measured from the middle. A smaller floor drops what it leaves off its edge: say so first.
                var (lostEdits, lostMarkers) = shaped.OffFloor(_newCols, _newRows);
                string warn = lostEdits + lostMarkers == 0 ? "The floor grows or shrinks evenly round its middle." : $"Lost off the edge: {lostEdits} piece{(lostEdits == 1 ? "" : "s")}, {lostMarkers} marker{(lostMarkers == 1 ? "" : "s")}.";
                _font.Draw(_sb, Fit(warn, panel.Width - 32), new Vector2(panel.X + 16, panel.Y + 188), lostEdits + lostMarkers == 0 ? Color.White * 0.5f : new Color(255, 200, 140));
                bool changed = (_newCols, _newRows) != shaped.Size || _newAround != shaped.Surroundings;
                Button(new Rectangle(cx - 124, panel.Bottom - 34, 120, 22), "Apply  (Enter)", ApplyReshape, changed);
            }
            else Button(new Rectangle(cx - 124, panel.Bottom - 34, 120, 22), "Create  (Enter)", CreateArea, Blueprint.CleanName(_bText).Length > 0);
            Button(new Rectangle(cx + 4, panel.Bottom - 34, 120, 22), "Back  (Esc)", () => { _builder = BuilderScreen.Areas; _bTextFor = BuilderText.None; _builderNote = ""; _reshaping = null; });
        }
    }

    // ---------------------------------------------------------------- drawing: the area's canvas

    /// <summary>The bar along the top of an area's canvas.</summary>
    void DrawAreaHud(GameSession session)
    {
        if (_editArea is not { } area) return;
        int w = WorldRenderer.ViewW;
        if (session.World is { Floorless: true } bare && _renderer != null)
        {
            // No floor shows how big the area is, so a faint line does (at the level a floor's top would be).
            var (bq, br) = bare.CanvasOrigin;
            var mid = Iso.HexCenter(bq, br);
            var nw = _renderer.WorldToView(mid + Iso.ToScreen(-bare.HalfWidth, -bare.North));
            var se = _renderer.WorldToView(mid + Iso.ToScreen(bare.HalfWidth, bare.South));
            var edge = (bare.Surroundings == Surroundings.Void ? Color.White : new Color(20, 40, 80)) * 0.35f;
            int x0 = (int)nw.X, y0 = (int)nw.Y, x1 = (int)se.X, y1 = (int)se.Y;
            _sb.Draw(_art.Pixel, new Rectangle(x0, y0, x1 - x0, 1), edge);
            _sb.Draw(_art.Pixel, new Rectangle(x0, y1, x1 - x0 + 1, 1), edge);
            _sb.Draw(_art.Pixel, new Rectangle(x0, y0, 1, y1 - y0), edge);
            _sb.Draw(_art.Pixel, new Rectangle(x1, y0, 1, y1 - y0), edge);
        }
        _sb.Draw(_art.Pixel, new Rectangle(0, 0, w, CanvasBarH), new Color(10, 14, 24, 215));
        _sb.Draw(_art.Pixel, new Rectangle(0, CanvasBarH, w, 1), PanelLine);
        string title = Fit(area.Name.ToUpperInvariant(), 96);
        _font.Draw(_sb, title, new Vector2(6, 9), new Color(255, 230, 150));
        bool free = _canvasPanel == CanvasPanel.None;
        int x = 6 + _font.Measure(title) + 8;
        void Bar(string text, int width, Action act, bool lit = false)
        {
            var r = new Rectangle(x, 3, width, 18);
            Button(r, text, act, free);
            if (lit) _sb.Draw(_art.Pixel, new Rectangle(r.X, r.Y, r.Width, 2), new Color(255, 230, 150));
            x += width + 3;
        }
        Bar("Save", 36, SaveArea);
        Bar("Areas", 42, BackToAreas);
        Bar("+Arrival", 58, () => PickMarkerTool(MarkerKind.Arrival), _markerTool == MarkerKind.Arrival);
        Bar("+Exit", 42, () => PickMarkerTool(MarkerKind.Exit), _markerTool == MarkerKind.Exit);
        Bar("Test Play", 64, () => StartTestPlay(area));
        Bar(session.Clock.IsNight ? "Day" : "Night", 40, () => session.ToggleCanvasDayNight());
        Bar("Menu", 38, () => _canvasPanel = CanvasPanel.Exit);

        int lx = w - 118;
        _font.Draw(_sb, "Layer Y", new Vector2(lx, 9), Color.White * 0.85f);
        string level = _layer >= TopLayer ? "all" : _layer.ToString();
        var box = new Rectangle(lx + 42, 3, 34, 18);
        _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
        _font.Draw(_sb, level, new Vector2(box.X + (box.Width - _font.Measure(level)) / 2, box.Y + 6), _layer >= TopLayer ? Color.White * 0.7f : new Color(255, 230, 150));
        ArrowButton(new Rectangle(box.Right + 3, 3, 16, 18), true, LayerUp, free && _layer < TopLayer);
        ArrowButton(new Rectangle(box.Right + 22, 3, 16, 18), false, LayerDown, free && _layer > BottomLayer);

        DrawMarkers(area);

        string help = "W A S D: move the view  Right click: place  Middle click: copy  Del: remove  Click a marker: its settings  Ctrl+S: save";
        _font.Draw(_sb, help, new Vector2((w - _font.Measure(help)) / 2, CanvasBarH + 4), Color.White * 0.55f);
        if (_elapsed - _canvasNoteAt < 6 && _canvasNote.Length > 0)
        {
            int nw = _font.Measure(_canvasNote);
            _sb.Draw(_art.Pixel, new Rectangle((w - nw) / 2 - 4, CanvasBarH + 15, nw + 8, 11), new Color(0, 0, 0, 150));
            _font.Draw(_sb, _canvasNote, new Vector2((w - nw) / 2, CanvasBarH + 17), new Color(170, 240, 160));
        }
    }

    /// <summary>The area's markers, over the world: a flag on the tile each stands on, with its name (and, for an exit, where it leads).</summary>
    void DrawMarkers(AreaDef area)
    {
        _markerBoxes.Clear();
        if (_renderer == null || _session?.World is not { } world) return;
        var (oq, or) = world.CanvasOrigin;
        for (int i = 0; i < area.Markers.Count; i++)
        {
            var m = area.Markers[i];
            if (m.Level - 1 > _layer) continue;   // hidden by the layer selector with the floor it stands on
            var at = _renderer.WorldToView(Iso.HexCenter(oq + m.Q, or + m.R) + new Vector2(0, -m.Level * Art.LevelPx));
            if (at.X < -40 || at.X > WorldRenderer.ViewW + 40 || at.Y < CanvasBarH || at.Y > WorldRenderer.ViewH + 20) continue;
            bool exit = m.Kind == MarkerKind.Exit;
            var color = exit ? new Color(255, 150, 60) : new Color(110, 230, 130);
            bool sel = i == _markerSel;
            float z = _renderer.Zoom;
            // The tile it stands on, ringed; a pole; and a flag with its letter.
            int hw = (int)(10 * z), hh = (int)(5 * z);
            _sb.Draw(_art.Pixel, new Rectangle((int)at.X - hw, (int)at.Y - 1, hw * 2, 2), color * 0.9f);
            _sb.Draw(_art.Pixel, new Rectangle((int)at.X - hw / 2, (int)at.Y - hh, hw, 1), color * 0.7f);
            _sb.Draw(_art.Pixel, new Rectangle((int)at.X - hw / 2, (int)at.Y + hh, hw, 1), color * 0.7f);
            _sb.Draw(_art.Pixel, new Rectangle((int)at.X, (int)at.Y - 22, 1, 22), Color.White);
            var flag = new Rectangle((int)at.X + 1, (int)at.Y - 22, 11, 11);
            _sb.Draw(_art.Pixel, flag, sel ? Color.White : color);
            _font.Draw(_sb, exit ? "E" : "A", new Vector2(flag.X + 3, flag.Y + 2), Color.Black);
            string label = exit ? $"{m.Name} > {(m.TargetArea.Length == 0 ? "out" : m.TargetArrival.Length > 0 ? $"{m.TargetArea}: {m.TargetArrival}" : m.TargetArea)}" : m.Name;
            int lw = _font.Measure(label);
            _sb.Draw(_art.Pixel, new Rectangle((int)at.X - lw / 2 - 2, (int)at.Y + 7, lw + 4, 9), new Color(0, 0, 0, 150));
            _font.Draw(_sb, label, new Vector2((int)at.X - lw / 2, (int)at.Y + 8), color);
            _markerBoxes.Add((new Rectangle(flag.X - 4, flag.Y - 2, 19, 26), i));
        }
    }

    /// <summary>A marker's settings: its name, and for an exit the area and arrival point it leads to.</summary>
    void DrawMarkerPanel()
    {
        if (_editArea is not { } area || _dungeon is not { } d || _markerSel < 0 || _markerSel >= area.Markers.Count) { _canvasPanel = CanvasPanel.None; return; }
        var m = area.Markers[_markerSel];
        bool exit = m.Kind == MarkerKind.Exit;
        int cx = WorldRenderer.ViewW / 2;
        var panel = new Rectangle(cx - 150, 80, 300, exit ? 190 : 130);
        Panel(panel, exit ? "EXIT" : "ARRIVAL POINT");
        _font.Draw(_sb, "Name", new Vector2(panel.X + 16, panel.Y + 40), Color.White * 0.8f);
        TextBox(new Rectangle(panel.X + 16, panel.Y + 52, panel.Width - 32, 20), _bText, true);
        if (exit)
        {
            void Chooser(string label, int y, string value, bool areaRow, bool enabled)
            {
                _font.Draw(_sb, label, new Vector2(panel.X + 16, y + 6), Color.White * 0.8f);
                Button(new Rectangle(panel.X + 84, y, 18, 19), "<", () => CycleTarget(areaRow, -1), enabled);
                var mid = new Rectangle(panel.X + 104, y, 160, 19);
                _sb.Draw(_art.Pixel, mid, new Color(8, 10, 18));
                string shown = Fit(value, mid.Width - 8);
                _font.Draw(_sb, shown, new Vector2(mid.X + (mid.Width - _font.Measure(shown)) / 2, y + 6), enabled ? new Color(255, 230, 150) : Color.White * 0.4f);
                Button(new Rectangle(mid.Right + 2, y, 18, 19), ">", () => CycleTarget(areaRow, 1), enabled);
            }
            var to = d.Area(m.TargetArea);
            Chooser("Leads to", panel.Y + 82, m.TargetArea.Length == 0 ? "Out of the dungeon" : to == null ? $"{m.TargetArea} (missing)" : to.Name, true, true);
            Chooser("Arrive at", panel.Y + 106, to == null ? "-" : m.TargetArrival.Length == 0 ? $"First ({to.Arrivals.FirstOrDefault()?.Name ?? "its middle"})" : m.TargetArrival, false, to != null && to.Arrivals.Any());
            _font.Draw(_sb, "Whoever steps on this tile is taken there.", new Vector2(panel.X + 16, panel.Y + 132), Color.White * 0.5f);
        }
        else _font.Draw(_sb, "Exits lead to arrival points by name.", new Vector2(panel.X + 16, panel.Y + 80), Color.White * 0.5f);
        Button(new Rectangle(cx - 124, panel.Bottom - 34, 120, 22), "Done  (Enter)", CloseMarker);
        Button(new Rectangle(cx + 4, panel.Bottom - 34, 120, 22), "Delete  (Del)", DeleteMarker);
    }
}
