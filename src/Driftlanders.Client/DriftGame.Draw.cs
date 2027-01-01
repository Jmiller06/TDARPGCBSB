using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;
/// <summary>Drawing a frame: the world into the 640x360 scene, the light layer for night, the HUD, then scaled to the window.</summary>
public sealed partial class DriftGame
{
    bool _screenshotPending;
    double _fps = 60;

    protected override void Draw(GameTime gameTime)
    {
        Perf.StartDraw();
        double fdt = gameTime.ElapsedGameTime.TotalSeconds;
        if (fdt > 0) _fps += (1.0 / fdt - _fps) * 0.05;
        GraphicsDevice.SetRenderTarget(_scene);
        _bigWorld = false;
        if (_session?.World is { } world)
        {
            DrawWorld(world, gameTime.TotalGameTime.TotalSeconds, gameTime.ElapsedGameTime.TotalSeconds);
            DrawDeathScreen();
            DrawGameMenus();
            if (_options.DollSheet && _renderer != null)
            {
                // Test aid: every move of the player doll, holding a hatchet.
                GraphicsDevice.Clear(new Color(70, 120, 60));
                _sb.Begin(samplerState: SamplerState.PointClamp);
                _renderer.DrawDollSheet(_sb, Vector2.Zero, Driftlanders.Core.Items.ItemId.DriftersHatchet, Outfits.Pieces(_session?.MyInventory.Worn), Driftlanders.Core.Items.ItemId.Torch);
                _sb.End();
            }
        }
        else DrawMenu();
        _clicked = false;

        long perfP = Perf.Begin();
        GraphicsDevice.SetRenderTarget(null);
        GraphicsDevice.Clear(Color.Black);
        Present(ViewRect());
        Perf.End("frame: scaled to the window", perfP);

        if (_screenshotPending)
        {
            _screenshotPending = false;
            SaveScreenshot(_options.Screenshot!);
            Perf.Report();
            Exit();
        }
        Perf.EndDraw(GraphicsDevice.Metrics);
        base.Draw(gameTime);
    }

    /// <summary>The world's renderer, once a world is being drawn.</summary>
    WorldRenderer View => _renderer!;

    void DrawWorld(IslandWorld world, double time, double dt)
    {
        if (_options.Still) time = 0;   // test aid: nothing drifts or flickers
        long perfT = Perf.Begin();
        var session = _session!;
        var worldTarget = AimCamera(world, session, dt, out var players);
        ShowSelection(world, session, dt);
        ShowPlacing(world, session);

        float brightness = session.Clock.SkyBrightness;
        float darkness = 1f - brightness;
        _renderer!.Mobs = session.MobVisuals(dt);
        _renderer.WantGlow = darkness > 0.05f;
        Perf.End("frame: aim, ghosts, notes", perfT); perfT = Perf.Begin();
        DrawWorldFaded(worldTarget, players, brightness, time, (float)dt);
        Perf.End("frame: sky and world", perfT); perfT = Perf.Begin();
        DrawLight(worldTarget, brightness, time);
        Perf.End("frame: light", perfT); perfT = Perf.Begin();
        DrawHud(session);
        Perf.End("frame: HUD", perfT);
    }

    /// <summary>Puts the camera on whoever is followed and picks the picture the world is drawn into this frame (a bigger one when zoomed out).</summary>
    RenderTarget2D AimCamera(IslandWorld world, GameSession session, double dt, out IReadOnlyList<PlayerVisual> players)
    {
        // Put into another world (a dungeon area, or back out of one, 0.5.1): everything drawn is built anew for it, behind a short fade.
        if (_worldSeen != session.WorldChanges)
        {
            if (_renderer != null) _worldFade = 1f;
            _worldSeen = session.WorldChanges;
            _renderer = null;
            _cameraPlaced = false;
            _placeTarget = null;
        }
        if (_renderer == null)
        {
            _renderer = new WorldRenderer(world, _art, _font);
            var (sx, sy) = world.SpawnTile;
            _renderer.Camera = Iso.HexCenter(sx, sy);
        }
        players = session.Visuals(out var focus);
        if (world.IsCanvas)
        {
            // The canvas has no one on it to draw or follow: the camera stays on its middle.
            players = Array.Empty<PlayerVisual>();
            focus = null;
            _renderer.Camera = CanvasCamera(world);
        }
        _renderer.MaxShownLevel = world.IsCanvas && _layer < TopLayer ? _layer : int.MaxValue;
        if (focus is { } f)
        {
            var target = Iso.ToScreen(f.X, f.Y) + new Vector2(0, -8 - session.FocusZ * Art.LevelPx - _options.CameraUp);
            if (!_cameraPlaced) { _renderer.Camera = target; _cameraPlaced = true; }
            else _renderer.Camera = Vector2.Lerp(_renderer.Camera, target, 1f - MathF.Exp(-8f * (float)dt));
        }
        _renderer.Zoom = _zoom;
        // Zoomed out, the world gets a bigger picture of its own, so the art keeps a pixel per pixel.
        int big = WorldRenderer.RenderScaleFor(_zoom);
        _renderer.RenderScale = big;
        _bigWorld = big > 1;
        if (_bigWorld && (_worldBig == null || _worldBig.Width != WorldRenderer.ViewW * big))
        {
            _worldBig?.Dispose();
            _worldBig = new RenderTarget2D(GraphicsDevice, WorldRenderer.ViewW * big, WorldRenderer.ViewH * big, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        var worldTarget = _bigWorld ? _worldBig! : _scene;
        GraphicsDevice.SetRenderTarget(worldTarget);
        return worldTarget;
    }

    /// <summary>Tells the renderer what is selected this frame: the face, block, tree, stairs or floor piece to mark, and who is looking.</summary>
    void ShowSelection(IslandWorld world, GameSession session, double dt)
    {
        View.ShakeUntil = session.TreeShakeUntil;
        View.GroundHitUntil = session.GroundHitUntil;
        View.Now = session.Now;
        // With the mouse on a door, the door is the selection: no face or tree is marked as well.
        View.Target = _doorUnderMouse || _floorHover != null || _floorStart != null || _wallStairsAim != null || _swap != null ? null : AimTarget(session, world);   // (nor with a floor in hand: its own preview shows where it goes)
        // A face under the mouse: its border in green, the block it belongs to in yellow.
        if (_stairsTarget is { } aimedStairs)
        {
            // The stairs the hatchet is on, lit up themselves, in place of the wall's or the tile's highlight.
            View.Target = null;
            View.StairsTarget = (aimedStairs, new Color(255, 235, 120));
        }
        else View.StairsTarget = null;
        if (_floorTake is { } take)
        {
            // The one floor piece the hatchet is on, in place of the whole tile's highlight.
            View.Target = null;
            View.FloorPieceTarget = (take.Q, take.R, take.Level, take.Piece, new Color(255, 235, 90));
        }
        else View.FloorPieceTarget = null;
        View.TargetBlock = _placeTarget != null && View.Target is { } shown && shown.Pick == _placeTarget;
        // A tree picked with the axe: the tree itself is outlined, not the ground under it.
        View.TreeTarget = null;
        if (_treeTarget is { } tr && _placeTarget is { } onTree && onTree.Q == tr.Q && onTree.R == tr.R)
        {
            View.TreeTarget = (tr.Q, tr.R, new Color(70, 255, 70));
            View.Target = null;
        }
        else if (_placeTarget == null && _ui != null && ItemCatalog.ToolOf(_inHand) == ToolKind.Axe
            && View.Target is { Pick: { IsWall: false, Side: < 0 } fp } && world.TreeAt(fp.Q, fp.R) != null)
        {
            // No mouse pick: the tree the axe would hit in front of you, marked the same way.
            View.TreeTarget = (fp.Q, fp.R, new Color(70, 255, 70));
            View.Target = null;
        }
        View.EdgeSense = session.MyState is { Mode: PlayerMode.Walking, Crouched: true };   // danger rims only while you crouch (Miller, 0.4.4)
        View.Viewer = !world.IsCanvas && session.MyState is { Mode: PlayerMode.Walking } me ? (me.X, me.Y, me.Z) : null;
        // Shading is measured from your feet, up on a hill as much as down a mine (on the canvas, from its ground).
        float shadeTarget = world.IsCanvas ? 0f : session.FocusZ;
        View.ShadeRef += (shadeTarget - View.ShadeRef) * (1f - MathF.Exp(-5f * (float)dt));
    }

    /// <summary>The see-through preview of what the item in hand would place, and the line of help that goes with it.</summary>
    void ShowPlacing(IslandWorld world, GameSession session)
    {
        if (_inHand is { } held && held != ItemId.None && ItemCatalog.Get(held).Places is var gk && gk != BlockKind.None)
            View.GhostKind = gk.IsStairs() ? BlockKindExtensions.Stairs(gk, _stairDir) : gk.IsFurniture() ? BlockKindExtensions.Furniture(gk, _cotTurn)
                : gk.IsTorch() && _pointTarget is { } onFace && ItemUse.TorchSpot(world, onFace) is { } spot ? spot.Kind : gk;
        View.GhostFill = _inHand is { } fillItem && fillItem != ItemId.None ? ItemCatalog.Get(fillItem).Fills : TileKind.Sky;
        ShowHeldPiece(world, session);
        View.GhostWall = null;
        View.GhostWall2 = null;
        View.GhostWallStairs = null;
        View.GhostDoor = null;
        View.GhostFloor = null;
        View.GhostFloorMaterial = BuildMaterial.OfFloor(_floorItem);
        View.GhostFloorShape = ItemUse.ShapeOf(_floorItem);
        View.Puffs = session.KilnPuffs;
        View.Shimmers = session.Shimmers;
        View.DoorTarget = _doorTarget is { } aimDoor ? (aimDoor, new Color(255, 230, 120)) : null;
        View.Marker = null;
        _wallNote = "";
        if (_inHand is { } wallItem && ItemUse.WallKindOf(wallItem) is { } wallKind && session.MyInventory.Has(wallItem) && session.MyState is { Mode: PlayerMode.Walking } ws)
        {
            string wallName = ItemCatalog.Get(wallItem).Name;
            View.GhostWallKind = wallKind;
            Color good = Color.White, bad = new(255, 110, 110);
            if (_swap is { } swap)
            {
                // Over a standing section of another kind: what it would be swapped for (Miller, 0.2.3).
                string? problem = ItemUse.WallSwapProblem(world, ws, session.MyInventory, swap.Q, swap.R, swap.Level, swap.Dir, swap.Length, wallKind);
                int n = ItemUse.WallSwapCount(world, swap.Q, swap.R, swap.Level, swap.Dir, swap.Length, wallKind);
                if (_swap2 is { } more)
                {
                    // An east-west row that starts and ends between hexes is two runs (0.3.1).
                    int extra = ItemUse.WallSwapCount(world, more.Q, more.R, more.Level, more.Dir, more.Length, wallKind);
                    string? other = ItemUse.WallSwapProblem(world, ws, session.MyInventory, more.Q, more.R, more.Level, more.Dir, more.Length, wallKind);
                    // Either part may have nothing to replace on its own; together they need one item a section.
                    bool Counts(string? why, int count) => why != null && count > 0 && !why.StartsWith("Needs");
                    problem = Counts(problem, n) ? problem : Counts(other, extra) ? other
                        : n + extra == 0 ? "Nothing to replace there."
                        : session.MyInventory.Count(ItemUse.WallItem(wallKind)) < n + extra ? $"Needs {n + extra} {wallName}s." : null;
                    n += extra;
                    View.GhostWall2 = (more.Q, more.R, more.Level, more.Dir, more.Length, problem == null ? good : bad);
                }
                View.GhostWall = (swap.Q, swap.R, swap.Level, swap.Dir, swap.Length, problem == null ? good : bad);
                _wallNote = problem ?? (_swapStart != null ? $"Let go to replace: uses {n} {wallName}{(n == 1 ? "" : "s")}. Left click cancels."
                    : $"Right click to replace with {wallName}, or drag along the row.");
            }
            else             if (_wallStart is { } from)
            {
                View.Marker = (from.Q, from.R, from.Level, Color.White);
                _wallNote = "Right click a second tile in line with the first. Left click cancels.";
                if (_wallRun == null) View.GhostWall = (from.Q, from.R, from.Level, _wallDir, 1, good);
                if (_wallRun is { } run)
                {
                    string? problem = ItemUse.WallProblem(world, ws, session.MyInventory, from.Q, from.R, from.Level, run.Dir, run.Length, wallKind);
                    int cost = ItemUse.WallCost(world, from.Q, from.R, from.Level, run.Dir, run.Length);
                    View.GhostWall = (from.Q, from.R, from.Level, run.Dir, run.Length, problem == null ? good : bad);
                    _wallNote = problem ?? $"Right click to build: uses {cost} {wallName}{(cost == 1 ? "" : "s")}. Left click cancels.";
                }
            }
            else
            {
                _wallNote = $"{wallName}: right click the tile it starts in.";
                if (_pointTarget is { } hp)
                {
                    // One section of it, the way the last wall ran, or the first way there is room for one from here (Miller, 0.5.2).
                    var cell = ItemUse.WallCell(world, hp);
                    int? way = _placeTarget == null ? null : FirstWay(d => ItemUse.WallProblem(world, ws, session.MyInventory, cell.Q, cell.R, cell.Level, d, 1, wallKind) == null);
                    View.Marker = (cell.Q, cell.R, cell.Level, way != null ? new Color(140, 255, 140) : bad);
                    View.GhostWall = (cell.Q, cell.R, cell.Level, way ?? _wallDir, 1, way != null ? good : bad);
                }
            }
        }

        if (_inHand is { } doorItem && ItemUse.DoorKindOf(doorItem) is { } doorKind && session.MyInventory.Has(doorItem) && session.MyState is { Mode: PlayerMode.Walking } ds)
        {
            string doorName = ItemCatalog.Get(doorItem).Name;
            View.GhostDoorKind = doorKind;
            Color good = Color.White, bad = new(255, 110, 110);
            if (_wallStart is { } from)
            {
                View.Marker = (from.Q, from.R, from.Level, Color.White);
                _wallNote = "Right click the next tile in line. Left click cancels.";
                if (_wallRun == null) View.GhostDoor = (from.Q, from.R, from.Level, _wallDir, good);
                if (_wallRun is { } run)
                {
                    string? problem = ItemUse.DoorProblem(world, ds, session.MyInventory, from.Q, from.R, from.Level, run.Dir, doorKind);
                    View.GhostDoor = (from.Q, from.R, from.Level, run.Dir, problem == null ? good : bad);
                    _wallNote = problem ?? (doorKind == DoorKind.OakFenceGate ? "Right click to hang the gate. Left click cancels." : "Right click to hang the door. Left click cancels.");
                }
            }
            else
            {
                _wallNote = $"{doorName}: right click the tile one side of it stands in.";
                if (_pointTarget is { } hp)
                {
                    var cell = ItemUse.WallCell(world, hp);
                    int? way = _placeTarget == null ? null : FirstWay(d => ItemUse.DoorProblem(world, ds, session.MyInventory, cell.Q, cell.R, cell.Level, d, doorKind) == null);
                    View.Marker = (cell.Q, cell.R, cell.Level, way != null ? new Color(140, 255, 140) : bad);
                    View.GhostDoor = (cell.Q, cell.R, cell.Level, way ?? _wallDir, way != null ? good : bad);
                }
            }
        }
        else if (_inHand is { } floorItem && ItemUse.IsFloorItem(floorItem) && session.MyInventory.Has(floorItem) && session.MyState is { Mode: PlayerMode.Walking } fst)
        {
            Color good = Color.White, bad = new(255, 110, 110);
            string floorName = ItemCatalog.Get(floorItem).Name;
            _wallNote = $"{floorName}: right click a piece, Shift + right click the whole tile, or drag out an area.";
            if (_floorStart is { } from && _floorEnd is { } to)
            {
                string? problem = ItemUse.FloorProblem(world, fst, session.MyInventory, from.Q, from.R, from.Level, to.Q, to.R, floorItem);
                var tiles = new Dictionary<(int Q, int R), byte>();
                foreach (var (q, r, mask) in ItemUse.FloorArea(from.Q, from.R, to.Q, to.R, ItemUse.ShapeOf(floorItem)))
                    if (ItemUse.FloorRoom(world, q, r, from.Level)) tiles[(q, r)] = mask;   // over open air too, when it has something to start from
                if (tiles.Count > 0) View.GhostFloor = (from.Level, tiles, problem == null ? good : bad);
                int cost = ItemUse.FloorCost(world, from.Q, from.R, to.Q, to.R, from.Level, ItemUse.ShapeOf(floorItem));
                _wallNote = problem ?? $"Let go to lay it: uses {cost} {floorName}. Left click cancels.";
            }
            else if ((_floorHover ?? FloorAtMouse(world)) is { } at)
            {
                string? problem = ItemUse.FloorPieceProblem(world, fst, session.MyInventory, at.Q, at.R, at.Level, at.Piece, floorItem);
                byte mask = ItemUse.FloorPieceMask(world, at.Q, at.R, at.Level, at.Piece);
                if (mask == 0) mask = WorldEdits.WholeFloor;   // (Shift over a tile that is all boarded)
                View.GhostFloor = (at.Level, new Dictionary<(int Q, int R), byte> { [(at.Q, at.R)] = mask }, problem == null ? good : bad);
                if (problem != null && problem != "Floor is already there.") _wallNote = problem;
            }
        }
        else if (_drag != null)
            _wallNote = _dragProblem ?? $"Let go to place {_dragCells.Count} {ItemCatalog.Get(_inHand).Name}. Left click cancels.";
        else if (_inHand is { } stairItem && stairItem != ItemId.None && ItemCatalog.Get(stairItem).Places.IsStairs() && session.MyInventory.Has(stairItem))
            _wallNote = $"{ItemCatalog.Get(stairItem).Name}: R turns it. Right click to put it down.";
        else if (_inHand is { } fi && fi != ItemId.None && ItemCatalog.Get(fi).Places.IsFurniture() && session.MyInventory.Has(fi) && _cotTarget == null)
            _wallNote = ItemCatalog.Get(fi).Places.FurnitureTurns() > 1 ? $"{ItemCatalog.Get(fi).Name}: R turns it. Right click to put it down on a floor." : $"{ItemCatalog.Get(fi).Name}: right click to put it down on a floor.";
        else if (ItemUse.WallStairsWood(_inHand) != null && session.MyInventory.Has(_inHand))
        {
            _wallNote = _placeTarget is { IsWall: true, WallDir: >= Hex.East } ? "Wall stairs don't fit an east-west wall yet."
                : $"{ItemCatalog.Get(_inHand).Name}: point at a wall. R turns them. Right click to build.";
            if (_wallStairsAim is { } aim && session.MyState is { } wst)
            {
                string? problem = ItemUse.WallStairsProblem(world, wst, session.MyInventory, aim.Q, aim.R, aim.Dir, aim.Level, aim.Wood);
                View.GhostWallStairs = (aim, problem == null ? Color.White : new Color(255, 110, 110));
                if (problem != null) _wallNote = problem;
            }
            else if (_pointTarget is { } off)
            {
                // No wall there to build them into: they still show, in red (Miller, 0.5.2).
                var cell = off.IsWall ? (off.Q, off.R, off.Level) : ItemUse.BlockCell(world, off);
                View.GhostWallStairs = (new WallStair(cell.Item1, cell.Item2, 0, cell.Item3, (_wallStairTurn & 1) == 0, _wallStairTurn >= 2, ItemUse.WallStairsWood(_inHand) ?? Wood.Oak), new Color(255, 110, 110));
            }
        }
        if (session.MyState is { Mode: PlayerMode.Sleeping })
        {
            var (asleep, all) = session.SleepCount();
            bool toDusk = ItemUse.WakeTime(session.Clock.TimeOfDay) == SimConfig.DuskTime;
            _wallNote = (ItemUse.EnoughAsleep(asleep, all) ? toDusk ? "Sleeping until dusk..." : "Sleeping until dawn..."
                : $"Asleep: {asleep} of {all} players. Half must sleep to pass the {(toDusk ? "day" : "night")}. Move to get up.") + " Spawn point set to this cot.";
        }
        else if (_npcNear != null && _wallNote.Length == 0)
            _wallNote = $"E: talk to {Driftlanders.Core.Quests.QuestText.The(_npcNear.Name)}.";
        else if (_cotTarget != null && _wallNote.Length == 0)
            _wallNote = _cotProblem ?? (world.Edits.BlockAt(_cotTarget.Value.Q, _cotTarget.Value.R, _cotTarget.Value.Level) is var fk && fk.StationOf() != CraftStation.None
                ? $"E: craft at the {BlockCatalog.Get(fk).Name}." : ItemUse.WakeTime(session.Clock.TimeOfDay) == SimConfig.DuskTime ? "E: sleep on the cot until dusk and make it your spawn point." : "E: sleep on the cot until dawn and make it your spawn point.");
        else if (_doorTarget is { } nd && _wallNote.Length == 0)
            _wallNote = (nd.IsOpen ? "E: shut the " : "E: open the ") + (nd.IsGate ? "gate." : "door.");
    }

    /// <summary>
    /// Day and night: builds the light map (the sky's own light plus every torch, ember and glow) and multiplies the world by it.
    /// </summary>
    void DrawLight(RenderTarget2D worldTarget, float brightness, double time)
    {
        float darkness = 1f - brightness;
        // Day and night: build a light map (ambient colour plus each lantern),
        // then multiply the scene by it. Nights are meant to be truly dark.
        // Each lantern and torch is one small picture, pool and shadows together, painted only when
        // the light moves or the world round it changes (WorldRenderer.LightTexture).
        _lightPics.Clear();
        if (darkness > 0.05f)
        {
            int carried = 0;
            foreach (var l in View.Lights)
                _lightPics.Add(View.LightTexture(_sb, l, l.Carried ? carried++ : 0, Multiply));
        }
        if (_options.Log && View.Bakes != _bakesSeen) { Console.Error.WriteLine($"light: painted {View.Bakes - _bakesSeen}, lines of sight worked {View.Worked - _workedSeen}, lights {View.Lights.Count}"); _bakesSeen = View.Bakes; _workedSeen = View.Worked; }
        GraphicsDevice.SetRenderTarget(_light);
        GraphicsDevice.Clear(Color.Lerp(new Color(18, 20, 38), Color.White, brightness));
        _sb.Begin(blendState: BlendState.Additive, samplerState: SamplerState.LinearClamp);
        for (int i = 0; i < _lightPics.Count; i++)
        {
            if (_lightPics[i] == null) continue;   // not painted yet: its turn comes in a frame or two
            var l = View.Lights[i];
            // A slow, slight shimmer, paced by the light itself: where it is on screen must not come
            // into it, or every light flickers as the camera moves. Drawn at exact positions and
            // sizes, not whole pixels, so the pools glide instead of jumping a pixel at a time.
            float size = 2f * _zoom * (1f + 0.015f * MathF.Sin((float)time * 3f + l.Seed));
            _sb.Draw(_lightPics[i], l.View, null, Color.White * darkness, 0f, WorldRenderer.LightSpot, size, SpriteEffects.None, 0f);
        }
        _sb.End();
        _sb.Begin(blendState: BlendState.Additive);
        // Incendium showing in the rock glows on its own: a small orange pool, no flicker.
        var ember = new Color(255, 150, 60) * (darkness * 0.8f);
        foreach (var g in View.Glows)
        {
            float r = 20f * _zoom;
            _sb.Draw(_art.Light, g, null, ember, 0f, new Vector2(_art.Light.Width / 2f, _art.Light.Height / 2f), r * 2f / _art.Light.Width, SpriteEffects.None, 0f);
        }
        _sb.End();
        // Cosmium always looks fully lit (Miller, 0.4.3): where it shows, the light map is lifted to full; it lights nothing else.
        if (darkness > 0.05f && View.GlowReady && View.GlowMask is { } glow)
        {
            _sb.Begin(blendState: Brightest, samplerState: SamplerState.PointClamp);
            _sb.Draw(glow, _light.Bounds, Color.White);
            _sb.End();
        }

        GraphicsDevice.SetRenderTarget(worldTarget);
        _sb.Begin(blendState: Multiply, samplerState: _bigWorld ? SamplerState.LinearClamp : SamplerState.PointClamp);
        _sb.Draw(_light, worldTarget.Bounds, Color.White);
        _sb.End();

        if (_bigWorld)
        {
            // The HUD and menus go on the view-sized picture, clear where the world shows through.
            GraphicsDevice.SetRenderTarget(_scene);
            GraphicsDevice.Clear(Color.Transparent);
        }
    }

    int _bakesSeen, _workedSeen;
    RenderTarget2D? _surfacePic;
    /// <summary>How much of the surface shows: 1 above ground, 0 underground, in between while it fades.</summary>
    float _surface = -1f;
    /// <summary>How long the surface takes to fade out or in when you go underground or come up, in seconds.</summary>
    const float FadeTime = 0.45f;

    /// <summary>
    /// The sky and the world. Going underground or coming up, the surface does not snap away or
    /// back (Miller, 2026-12-10: "an opacity fade", not two scenes changing over, and nothing may
    /// hold up movement): while it fades, the underground view and the surface view are both drawn
    /// live each frame and the surface is laid over the underground at its current opacity.
    /// </summary>
    void DrawWorldFaded(RenderTarget2D world, System.Collections.Generic.IReadOnlyList<PlayerVisual> players, float brightness, double time, float dt)
    {
        float darkness = 1f - brightness;
        bool under = _renderer!.WillBeUnderground();
        float want = under ? 0f : 1f;
        _surface = _surface < 0f ? want : want > _surface ? MathF.Min(want, _surface + dt / FadeTime) : MathF.Max(want, _surface - dt / FadeTime);
        if (_options.HoldFade is { } held) _surface = held;
        if (_surface <= 0f || _surface >= 1f)
        {
            // Underground there is no sky to see: only darkness round the space you are in.
            if (under) GraphicsDevice.Clear(Color.Black);
            else _renderer.DrawSky(_sb, brightness, time);
            _renderer.DrawWorld(_sb, players, darkness);
            return;
        }
        if (_surfacePic == null || _surfacePic.Width != world.Width || _surfacePic.Height != world.Height)
        {
            _surfacePic?.Dispose();
            // Kept when the renderer leaves it for a picture of its own and comes back (the players' ghost pass): without that
            // the surface was wiped mid-draw, faded as plain black and then popped in whole (Miller, 0.4).
            _surfacePic = new RenderTarget2D(GraphicsDevice, world.Width, world.Height, false, SurfaceFormat.Color, DepthFormat.None, 0, RenderTargetUsage.PreserveContents);
        }
        void Surface(UndergroundView.Forced how)
        {
            _renderer.ForceView = how;
            GraphicsDevice.SetRenderTarget(_surfacePic);
            _renderer.DrawSky(_sb, brightness, time);
            _renderer.DrawWorld(_sb, players, darkness);
        }
        void Below(UndergroundView.Forced how)
        {
            _renderer.ForceView = how;
            GraphicsDevice.SetRenderTarget(world);
            GraphicsDevice.Clear(Color.Black);
            _renderer.DrawWorld(_sb, players, darkness);
        }
        // The view that is really the case is drawn last, so the lights, picking and the rest go by it.
        if (under) { Surface(UndergroundView.Forced.Surface); Below(UndergroundView.Forced.None); }
        else { Below(UndergroundView.Forced.Underground); Surface(UndergroundView.Forced.None); }
        _renderer.ForceView = UndergroundView.Forced.None;
        GraphicsDevice.SetRenderTarget(world);
        float k = _surface * _surface * (3f - 2f * _surface);
        _sb.Begin(blendState: BlendState.NonPremultiplied, samplerState: SamplerState.PointClamp);
        _sb.Draw(_surfacePic, Vector2.Zero, new Color(1f, 1f, 1f, k));
        _sb.End();
    }

    /// <summary>
    /// The face to outline. With the mouse over one in reach: that face, green
    /// if the selected item would do something there, red if a block or acorn
    /// can't go there, pale otherwise (the see-through piece itself is ShowHeldPiece's). Without one: what the selected tool would hit in
    /// front of the player.
    /// </summary>
    (Pick Pick, Color Color)? AimTarget(GameSession session, IslandWorld world)
    {
        if (_ui == null || session.MyState is not { Mode: PlayerMode.Walking } s) return null;
        var item = _inHand;
        if (_drag != null) return null;   // a drag shows what it fills, not the face the mouse has got to
        if ((ItemUse.WallKindOf(item) != null || ItemUse.DoorKindOf(item) != null) && session.MyInventory.Has(item)) return null;   // walls and doors show their own marker and ghost
        // Buried: a digging tool goes for the ground around your feet, wherever you point.
        if (ItemCatalog.ToolOf(item) is ToolKind.Shovel or ToolKind.Pickaxe && GravelFall.BuriedCell(world, s) is { } feet)
            return (new Pick(feet.Q, feet.R, feet.Level), ItemUse.CanDig(world, item, feet.Q, feet.R, feet.Level) ? new Color(140, 255, 140) : new Color(255, 110, 110));
        if (_placeTarget is { } pt)
        {
            bool has = session.MyInventory.Has(item);
            var brightGreen = new Color(70, 255, 70);
            if (WouldActHere(item, pt)) return (pt, brightGreen);
            // Something to place that can't go here shows red; otherwise the face is simply marked.
            bool puts = item != ItemId.None && !ItemUse.IsFloorItem(item) && ItemCatalog.Get(item).IsPlaceable;   // (a floor is laid corner to corner: its own preview says where it can go)
            return (pt, puts && has ? new Color(255, 110, 110) : brightGreen);
        }
        if (_pointTarget != null) return null;   // the mouse is on something out of reach, and the preview says so: nothing at your feet is marked as well
        switch (ItemCatalog.Find(item))
        {
            case DiggingToolItem:
                return ItemUse.FacingDigCell(world, item, s) is { } cell ? (new Pick(cell.Q, cell.R, cell.Level), new Color(255, 240, 200)) : null;
            case AxeItem:
                if (ItemUse.ChopTarget(world, s) is { } t)
                    return (new Pick(t.Q, t.R, world.NaturalHeight(t.Q, t.R) - 1), new Color(255, 240, 200));
                return null;
            case AcornItem when session.MyInventory.Has(item):
                var (x, y) = ItemUse.PlantTile(s);
                int nat = world.NaturalHeight(x, y);
                if (nat == IslandWorld.NoGround) return null;
                return (new Pick(x, y, nat - 1), world.CanPlantAt(x, y) ? new Color(140, 255, 140) : new Color(255, 110, 110));
            default:
                return null;
        }
    }

    /// <summary>Experience bar (Miller, 0.3.2): across the top middle, under the status line. The level on the left, XP into it on the right.</summary>
    void DrawXpBar(in PlayerState s)
    {
        var (level, into, need) = Progression.Progress(s.Xp);
        const int w = 160, h = 5, y = 16;
        int x = (WorldRenderer.ViewW - w) / 2;
        string lv = $"LV {level}", xp = $"{into}/{need} XP";
        _sb.Draw(_art.Pixel, new Rectangle(x - _font.Measure(lv) - 8, y - 3, w + _font.Measure(lv) + _font.Measure(xp) + 16, h + 6), new Color(0, 0, 0, 110));
        _sb.Draw(_art.Pixel, new Rectangle(x - 1, y - 1, w + 2, h + 2), new Color(12, 12, 20));
        _sb.Draw(_art.Pixel, new Rectangle(x, y, w, h), new Color(40, 44, 60));
        int fill = need > 0 ? (int)MathF.Round(w * Math.Clamp(into / (float)need, 0f, 1f)) : 0;
        if (fill > 0)
        {
            _sb.Draw(_art.Pixel, new Rectangle(x, y, fill, h), new Color(120, 220, 90));
            _sb.Draw(_art.Pixel, new Rectangle(x, y, fill, 1), new Color(190, 255, 160));
        }
        _font.Draw(_sb, lv, new Vector2(x - _font.Measure(lv) - 4, y - 1), new Color(255, 236, 140));
        _font.Draw(_sb, xp, new Vector2(x + w + 4, y - 1), Color.White * 0.85f);
    }

    void DrawHud(GameSession session)
    {
        _sb.Begin(samplerState: SamplerState.PointClamp);
        string role = session.IsOffline ? "Single player" : session.IsHost ? "Hosting" : "Joined";
        int n = session.PlayerCount;
        string hp = session.MyState is { } st ? $"HP {Math.Max(0, st.Health)}/{st.MaxHealth}" : "";
        string players = session.IsOffline ? "" : $" | {n} player{(n == 1 ? "" : "s")}";
        // On the Altar of Serenity nobody can be hurt (0.4.3): said under the XP bar.
        bool safe = session.World is { } sw && session.MyState is { } ss && Driftlanders.Core.Canvas.Landmarks.Shelters(sw, ss);
        string status = $"{role}{players} | {hp} | {session.Clock.ClockText}{(session.Clock.IsNight ? " night" : "")}";
        // Sleep's fade (0.2.4) goes over the world, under the words.
        if (_sleepFade > 0.001f)
        {
            float k = _sleepFade * _sleepFade * (3f - 2f * _sleepFade);
            _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, WorldRenderer.ViewH), new Color(4, 6, 16) * k);
        }
        // Walking into another area (0.5.1): the new one comes up out of black.
        if (_worldFade > 0.001f)
        {
            _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, WorldRenderer.ViewH), Color.Black * MathF.Min(1f, _worldFade * 1.4f));
            _worldFade = MathF.Max(0f, _worldFade - 1f / 30f);
        }
        if (session.World is { IsDungeon: true })
        {
            string where = session.Testing != null ? $"TEST PLAY: {session.AreaName}   Esc: back to the builder" : session.AreaName ?? "";
            _font.Draw(_sb, where, new Vector2((WorldRenderer.ViewW - _font.Measure(where)) / 2, 27), new Color(255, 230, 150));
        }
        bool canvas = session.World is { IsCanvas: true };
        if (canvas) DrawCanvasHud(session);
        else
        {
            _sb.Draw(_art.Pixel, new Rectangle(0, 0, WorldRenderer.ViewW, 13), new Color(0, 0, 0, 110));
            _font.Draw(_sb, status, new Vector2(4, 3), Color.White);
            if (session.MyState is { } xs) DrawXpBar(xs);
            if (safe)
            {
                const string Safe = "SANCTUARY";
                _font.Draw(_sb, Safe, new Vector2((WorldRenderer.ViewW - _font.Measure(Safe)) / 2, 27), new Color(232, 204, 120));
            }
        }
        _chat.Draw(_sb, _art.Pixel, _font, session.ChatLines, _elapsed, _mouseView);
        _dialogue.Draw(_sb, _art.Pixel, _font, _art.Portrait, _elapsed);

        if (_debug && _renderer != null)
        {
            var sb = new StringBuilder();
            var world = session.World!;
            sb.AppendLine($"seed {world.Seed}  tick {session.Tick}  fps {_fps:0}");
            if (session.MyState is { } m)
            {
                var (tx, ty) = Hex.FromPixel(m.X, m.Y);
                var island = world.IslandAtTile(tx, ty);
                sb.AppendLine($"hex {tx},{ty}  island {(island is { } i ? $"{i.Size} {i.Biome.DisplayName()} r={i.Radius:0.0}" : "-")}  difficulty {world.DifficultyAtTile(tx, ty):0.0}");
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
        // (The controls that were listed along the top are in the pause menu's Help now: Miller, 0.5.1.)
        if (_wallNote.Length == 0 && session.World is { } hw && session.MyState is { } hs)
        {
            if (GravelFall.BuriedCell(hw, hs) != null) _wallNote = "Buried! Dig yourself out with a spade.";
            else if (_ghostUnderMouse && _placeTarget != null) _wallNote = "Hold Shift to pick the hidden block in front.";
        }
        if (_wallNote.Length > 0 && _ui is not { Open: true } && !_dialogue.Open)
        {
            int nw = _font.Measure(_wallNote);
            _sb.Draw(_art.Pixel, new Rectangle((WorldRenderer.ViewW - nw) / 2 - 4, 294, nw + 8, 11), new Color(0, 0, 0, 120));
            _font.Draw(_sb, _wallNote, new Vector2((WorldRenderer.ViewW - nw) / 2, 296), Color.White);
        }
        _ui?.Draw(_sb, session.MyInventory);
        if (canvas) DrawCanvasPanels();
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

    /// <summary>
    /// The finished frame into a rectangle of whatever is being drawn to: the world's bigger picture
    /// first when it is zoomed out, then the view (all of it, or just the HUD over that world).
    /// The bigger picture is smoothed when it does not land on whole pixels, which keeps thin
    /// lines from dropping out.
    /// </summary>
    void Present(Rectangle dest)
    {
        if (_bigWorld && _worldBig != null)
        {
            bool whole = dest.Width >= _worldBig.Width && dest.Width % _worldBig.Width == 0;
            _sb.Begin(samplerState: whole ? SamplerState.PointClamp : SamplerState.LinearClamp, blendState: BlendState.Opaque);
            _sb.Draw(_worldBig, dest, Color.White);
            _sb.End();
        }
        _sb.Begin(samplerState: SamplerState.PointClamp);
        _sb.Draw(_scene, dest, Color.White);
        _sb.End();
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
        GraphicsDevice.Clear(Color.Black);
        Present(new Rectangle(0, 0, big.Width, big.Height));
        GraphicsDevice.SetRenderTarget(null);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir != null) Directory.CreateDirectory(dir);
        using var fs = File.Create(path);
        big.SaveAsPng(fs, big.Width, big.Height);
        Console.WriteLine($"[drift] screenshot saved to {path}");
    }
}
