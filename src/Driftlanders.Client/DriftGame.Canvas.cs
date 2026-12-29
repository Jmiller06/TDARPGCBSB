using System;
using System.Collections.Generic;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;

/// <summary>
/// Creator Canvas mode (Miller, 0.4.2): a flat patch of ground one screen across to design pre-built structures on,
/// with no player to walk about, every placeable in hand, a layer selector that hides everything above the level
/// picked, and buttons to save the canvas, export it as a structure, import one, start afresh and go back to the menu.
/// </summary>
public sealed partial class DriftGame
{
    /// <summary>The count of world changes of the session that what is drawn was built for, and the fade that covers a change (0.5.1).</summary>
    int _worldSeen;
    float _worldFade;

    /// <summary>Is the game showing a Creator Canvas?</summary>
    bool OnCanvas => _session?.World is { IsCanvas: true };

    /// <summary>The highest level shown on the canvas; everything above it is hidden and can't be picked.</summary>
    int _layer = TopLayer;
    /// <summary>The layer selector's range: the canvas's Aetherroot up to the top of the sky that can be built in.</summary>
    const int BottomLayer = -IslandWorld.CanvasDepth, TopLayer = IslandWorld.MaxLevel - 1;

    enum CanvasPanel { None, Export, Import, Reset, Exit, Marker }
    CanvasPanel _canvasPanel;
    string _exportName = "", _canvasNote = "";
    double _canvasNoteAt = -100;
    List<(string Name, string Path)> _importList = new();
    int _importScroll;

    /// <summary>The canvas buttons along the top of the screen.</summary>
    const int CanvasBarH = 24;

    /// <summary>Opens a Creator Canvas, with what was saved on it last time.</summary>
    void StartCanvas(Blueprint? start = null, bool fresh = false)
    {
        if (!fresh && start == null) start = GameData.LoadCanvas();
        if (_session != null) { Music.Stop(); Sfx.StopLoops(); _session.Dispose(); _session = null; }
        Begin(GameSession.Canvas(_options, start, PlayerName), null);
        _cameraPlaced = false;
        _zoom = _options.Zoom;   // 1 unless a scripted run asks for another
        _canvasPanel = CanvasPanel.None;
        _title = TitleScreen.Main;
        Window.Title = "Driftlanders - Creator Canvas";
    }

    void CanvasSay(string note) { _canvasNote = note; _canvasNoteAt = _elapsed; Console.WriteLine($"[drift] canvas: {note}"); }

    void SaveCanvas()
    {
        if (_editArea != null) { SaveArea(); return; }   // a dungeon area's canvas saves into its project (0.5.1)
        if (_session?.CanvasBlueprint() is not { } bp) return;
        CanvasSay(GameData.SaveCanvas(bp) ?? $"Canvas saved ({bp.Edits.Count} pieces).");
    }

    void OpenExport()
    {
        _canvasPanel = CanvasPanel.Export;
        _optionsStatus = "";
    }

    void ExportCanvas()
    {
        if (_session?.CanvasBlueprint(Blueprint.CleanName(_exportName)) is not { } bp) return;
        if (bp.IsEmpty) { _optionsStatus = "Nothing is built on the canvas yet."; return; }
        var (path, error) = GameData.ExportStructure(bp);
        if (error != null) { _optionsStatus = error; return; }
        _canvasPanel = CanvasPanel.None;
        CanvasSay($"Exported {bp.Name} to the structures folder. In a world, /structure {bp.Name} builds it.");
        Console.WriteLine($"[drift] exported {path}");
    }

    void OpenImport()
    {
        _importList = GameData.ListStructures();
        _importScroll = 0;
        _canvasPanel = CanvasPanel.Import;
    }

    void ImportStructure(string path)
    {
        if (GameData.ReadBlueprint(path) is not { } bp) { CanvasSay("That file could not be read."); _canvasPanel = CanvasPanel.None; return; }
        StartCanvas(bp);
        _exportName = bp.Name;
        CanvasSay($"Imported {bp.Name}. The canvas is not saved until you press Save.");
    }

    void ResetCanvas()
    {
        StartCanvas(fresh: true);
        _exportName = "";
        _layer = TopLayer;
        CanvasSay("A fresh canvas. The saved one stays saved until you press Save.");
    }

    void ExitCanvas() => EndSession("");

    /// <summary>Keys on the canvas that the play code doesn't take: the layer, Escape, typing a name. True if they were used up.</summary>
    bool UpdateCanvasKeys(KeyboardState keys, double dt)
    {
        if (UpdateAreaKeys(keys, dt)) return true;
        bool ctrl = keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl);
        if (_canvasPanel == CanvasPanel.Export)
        {
            if (Pressed(keys, Keys.Escape)) _canvasPanel = CanvasPanel.None;
            else if (Pressed(keys, Keys.Enter)) ExportCanvas();
            else if (ctrl && Pressed(keys, Keys.V)) _exportName = Blueprint.CleanName(_exportName + Clipboard.GetText());
            return true;
        }
        if (_canvasPanel != CanvasPanel.None)
        {
            if (Pressed(keys, Keys.Escape)) _canvasPanel = CanvasPanel.None;
            return true;
        }
        if (ctrl && Pressed(keys, Keys.S)) { SaveCanvas(); return true; }
        // Delete (Miller, 0.4.2): what is selected goes, even if nothing could break it.
        if (Pressed(keys, Keys.Delete) && _placeTarget is { } erase && _session is { } es) { es.CanvasErase(erase); return true; }
        if (Pressed(keys, Keys.PageUp)) LayerUp();
        if (Pressed(keys, Keys.PageDown)) LayerDown();
        return false;
    }

    void LayerUp() => _layer = Math.Min(TopLayer, _layer + 1);
    void LayerDown() => _layer = Math.Max(BottomLayer, _layer - 1);

    /// <summary>Is the mouse on the canvas's own buttons or panels (so a click there is not a click on the world)?</summary>
    bool CanvasOverUi(Point m) => OnCanvas && (_canvasPanel != CanvasPanel.None || m.Y < CanvasBarH);

    /// <summary>Typing into the Export panel's name box.</summary>
    bool CanvasTextInput(TextInputEventArgs e)
    {
        if (!OnCanvas || _canvasPanel != CanvasPanel.Export) return false;
        var mods = Keyboard.GetState();
        if (mods.IsKeyDown(Keys.LeftControl) || mods.IsKeyDown(Keys.RightControl)) return true;
        if (e.Key == Keys.Back) { if (_exportName.Length > 0) _exportName = _exportName[..^1]; }
        else if (Blueprint.CleanName(e.Character.ToString()).Length > 0 || e.Character == ' ') { if (_exportName.Length < 40) _exportName += e.Character; }
        _optionsStatus = "";
        return true;
    }

    // ---------------------------------------------------------------- drawing

    /// <summary>Where the camera looks on the canvas: its middle, a little down so the buttons along the top don't cover it.</summary>
    Vector2 CanvasCamera(IslandWorld world)
    {
        var (q, r) = world.CanvasOrigin;
        return Iso.HexCenter(q, r) + new Vector2(0, -8) + (_editArea != null ? _canvasPan : Vector2.Zero);
    }

    void DrawCanvasHud(GameSession session)
    {
        if (_editArea != null) { DrawAreaHud(session); return; }
        int w = WorldRenderer.ViewW;
        _sb.Draw(_art.Pixel, new Rectangle(0, 0, w, CanvasBarH), new Color(10, 14, 24, 215));
        _sb.Draw(_art.Pixel, new Rectangle(0, CanvasBarH, w, 1), PanelLine);
        _font.Draw(_sb, "CREATOR CANVAS", new Vector2(6, 9), new Color(255, 230, 150));
        bool free = _canvasPanel == CanvasPanel.None;
        int x = 6 + _font.Measure("CREATOR CANVAS") + 10;
        void Bar(string text, int width, Action act) { Button(new Rectangle(x, 3, width, 18), text, act, free); x += width + 4; }
        Bar("Save", 40, SaveCanvas);
        Bar("Export", 52, OpenExport);
        Bar("Import", 52, OpenImport);
        Bar("Reset", 44, () => _canvasPanel = CanvasPanel.Reset);
        Bar("Exit to Menu", 84, () => _canvasPanel = CanvasPanel.Exit);
        Bar(session.Clock.IsNight ? "Day" : "Night", 44, () => session.ToggleCanvasDayNight());

        // The layer selector: the level shown, with arrows to go up and down a level.
        int lx = w - 118;
        _font.Draw(_sb, "Layer Y", new Vector2(lx, 9), Color.White * 0.85f);
        string level = _layer >= TopLayer ? "all" : _layer.ToString();
        var box = new Rectangle(lx + 42, 3, 34, 18);
        _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
        _font.Draw(_sb, level, new Vector2(box.X + (box.Width - _font.Measure(level)) / 2, box.Y + 6), _layer >= TopLayer ? Color.White * 0.7f : new Color(255, 230, 150));
        ArrowButton(new Rectangle(box.Right + 3, 3, 16, 18), true, LayerUp, free && _layer < TopLayer);
        ArrowButton(new Rectangle(box.Right + 22, 3, 16, 18), false, LayerDown, free && _layer > BottomLayer);

        string help = "Right click: place  Middle click: copy  Click a tool: take  Del: remove  I: all  R: turn  PgUp/PgDn: layer  Ctrl+S: save";
        _font.Draw(_sb, help, new Vector2((w - _font.Measure(help)) / 2, CanvasBarH + 4), Color.White * 0.55f);
        if (_elapsed - _canvasNoteAt < 6 && _canvasNote.Length > 0)
        {
            int nw = _font.Measure(_canvasNote);
            _sb.Draw(_art.Pixel, new Rectangle((w - nw) / 2 - 4, CanvasBarH + 15, nw + 8, 11), new Color(0, 0, 0, 150));
            _font.Draw(_sb, _canvasNote, new Vector2((w - nw) / 2, CanvasBarH + 17), new Color(170, 240, 160));
        }
    }

    /// <summary>A button with a small triangle on it pointing up or down.</summary>
    void ArrowButton(Rectangle r, bool up, Action onClick, bool enabled)
    {
        Button(r, "", onClick, enabled);
        var c = enabled ? Color.White : Color.White * 0.35f;
        int cx = r.X + r.Width / 2, cy = r.Y + r.Height / 2;
        for (int i = 0; i < 4; i++)
        {
            int y = up ? cy - 2 + i : cy + 1 - i;
            _sb.Draw(_art.Pixel, new Rectangle(cx - i - 1, y, 2 * i + 2, 1), c);
        }
    }

    /// <summary>The canvas's panels (Export, Import, and the two questions), over the dimmed canvas.</summary>
    void DrawCanvasPanels()
    {
        if (_canvasPanel == CanvasPanel.None) return;
        int cx = WorldRenderer.ViewW / 2;
        _sb.Draw(_art.Pixel, new Rectangle(0, CanvasBarH + 1, WorldRenderer.ViewW, WorldRenderer.ViewH), Dim);
        switch (_canvasPanel)
        {
            case CanvasPanel.Marker:
                DrawMarkerPanel();
                break;
            case CanvasPanel.Export:
            {
                var panel = new Rectangle(cx - 160, 70, 320, 170);
                Panel(panel, "EXPORT STRUCTURE");
                _font.Draw(_sb, "Name", new Vector2(panel.X + 16, panel.Y + 42), Color.White * 0.8f);
                var box = new Rectangle(panel.X + 16, panel.Y + 54, 216, 20);
                _sb.Draw(_art.Pixel, box, new Color(8, 10, 18));
                _sb.Draw(_art.Pixel, new Rectangle(box.X, box.Bottom - 1, box.Width, 1), new Color(255, 230, 150));
                string caret = (int)(_elapsed * 2) % 2 == 0 ? "_" : "";
                _font.Draw(_sb, _exportName + caret, new Vector2(box.X + 5, box.Y + 6), Color.White);
                var bp = _session?.CanvasBlueprint();
                var mats = bp?.Materials() ?? new();
                int total = 0;
                foreach (var (_, n) in mats) total += n;
                _font.Draw(_sb, bp == null || bp.IsEmpty ? "Nothing built yet." : $"{bp.Edits.Count} pieces, {total} items to build it from scratch.", new Vector2(panel.X + 16, panel.Y + 82), Color.White * 0.6f);
                _font.Draw(_sb, "Saved as a file in the structures folder:", new Vector2(panel.X + 16, panel.Y + 96), Color.White * 0.5f);
                string folder = GameData.StructuresDir;
                if (_font.Measure(folder) > panel.Width - 32) folder = "..." + folder[^Math.Min(folder.Length, 44)..];
                _font.Draw(_sb, folder, new Vector2(panel.X + 16, panel.Y + 106), Color.White * 0.5f);
                if (_optionsStatus.Length > 0) _font.Draw(_sb, _optionsStatus, new Vector2(panel.X + 16, panel.Y + 120), new Color(255, 140, 140));
                Button(new Rectangle(box.Right + 8, box.Y, 64, 20), "Export", ExportCanvas, Blueprint.CleanName(_exportName).Length > 0);
                Button(new Rectangle(cx - 60, panel.Bottom - 30, 120, 22), "Back  (Esc)", () => _canvasPanel = CanvasPanel.None);
                break;
            }
            case CanvasPanel.Import:
            {
                var panel = new Rectangle(cx - 160, 50, 320, 250);
                Panel(panel, "IMPORT STRUCTURE");
                if (_importList.Count == 0)
                {
                    _font.Draw(_sb, "No exported structures yet. Exported ones, and", new Vector2(panel.X + 16, panel.Y + 46), Color.White * 0.7f);
                    _font.Draw(_sb, "files friends send you, go in the structures folder.", new Vector2(panel.X + 16, panel.Y + 58), Color.White * 0.7f);
                }
                else _font.Draw(_sb, "Replaces what is on the canvas now.", new Vector2(panel.X + 16, panel.Y + 40), Color.White * 0.6f);
                const int rows = 7;
                _importScroll = Math.Clamp(_importScroll, 0, Math.Max(0, _importList.Count - rows));
                for (int i = 0; i < rows && _importScroll + i < _importList.Count; i++)
                {
                    var (name, path) = _importList[_importScroll + i];
                    Button(new Rectangle(panel.X + 16, panel.Y + 54 + i * 22, panel.Width - 32 - (_importList.Count > rows ? 22 : 0), 19), name, () => ImportStructure(path));
                }
                if (_importList.Count > rows)
                {
                    Button(new Rectangle(panel.Right - 34, panel.Y + 54, 18, 19), "^", () => _importScroll--, _importScroll > 0);
                    Button(new Rectangle(panel.Right - 34, panel.Y + 54 + (rows - 1) * 22, 18, 19), "v", () => _importScroll++, _importScroll + rows < _importList.Count);
                }
                Button(new Rectangle(cx - 60, panel.Bottom - 30, 120, 22), "Back  (Esc)", () => _canvasPanel = CanvasPanel.None);
                break;
            }
            case CanvasPanel.Reset:
            case CanvasPanel.Exit:
            {
                bool reset = _canvasPanel == CanvasPanel.Reset;
                var panel = new Rectangle(cx - 140, 100, 280, 120);
                Panel(panel, reset ? "RESET CANVAS?" : "EXIT TO MENU?");
                string line = reset ? "Clears everything built. The saved canvas is kept." : "Anything not saved with Save is lost.";
                if (!reset && _editArea != null) line = "Changes since the last Save are lost.";
                _font.Draw(_sb, line, new Vector2(cx - _font.Measure(line) / 2, panel.Y + 44), Color.White * 0.8f);
                if (reset) Button(new Rectangle(cx - 124, panel.Bottom - 34, 120, 22), "Reset", ResetCanvas);
                else
                {
                    Button(new Rectangle(cx - 124, panel.Y + 62, 248, 20), "Save and Exit", () => { SaveCanvas(); ExitCanvas(); });
                    Button(new Rectangle(cx - 124, panel.Bottom - 34, 120, 22), "Exit", ExitCanvas);
                }
                Button(new Rectangle(cx + 4, panel.Bottom - 34, 120, 22), "Back  (Esc)", () => _canvasPanel = CanvasPanel.None);
                break;
            }
        }
    }
}
