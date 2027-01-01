using Driftlanders.Core.Quests;
using System;
using System.IO;
using System.Linq;
using System.Text;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Driftlanders.Client;
/// <summary>
/// While playing: reading the keyboard, mouse and gamepad each frame and
/// turning them into what the player does (move, use an item, build a wall,
/// take a torch back). Test aids that stand in for the mouse are folded in
/// by ReadPlayInput, so the rules below don't know about them.
/// </summary>
public sealed partial class DriftGame
{
    /// <summary>This frame's buttons, as the play code sees them (real ones or a scripted run's).</summary>
    /// <param name="Fake">The click came from a test aid (--click), not the mouse.</param>
    public readonly record struct PlayInput(bool UsePressed, bool UseHeld, bool ClickPressed, bool ClickHeld, bool RightPressed, bool RightHeld, bool Fake = false)
    {
        /// <summary>
        /// The buttons as the item in hand takes them. Everything placeable goes down with a RIGHT click (Miller, 0.4.1; walls,
        /// doors, floors, wall stairs and seeds too since 0.5.2): with one in hand the right button is the "Click" and the
        /// left is the "Right" that calls a wall or floor off. A test aid's click still places.
        /// </summary>
        public PlayInput For(ItemId item, bool overUi = false) => !PutDown(item) ? this : this with
        {
            ClickPressed = RightPressed || Fake && ClickPressed,
            ClickHeld = RightHeld && !overUi || Fake && ClickHeld,
            RightPressed = ClickPressed && !Fake,
            RightHeld = ClickHeld && !Fake,
        };
    }

    /// <summary>Is this an item that is put down in the world (so: right click, and a preview under the mouse)?</summary>
    static bool PutDown(ItemId item) => ItemCatalog.Find(item) is { IsPlaceable: true };

    /// <summary>A left click has just called a wall or floor off: it swings nothing until it is let go.</summary>
    bool _calledOff;

    PlayInput ReadPlayInput(KeyboardState keys, MouseState mouse, bool overUi)
    {
        bool clickHeld = IsActive && mouse.LeftButton == ButtonState.Pressed && !overUi;
        bool clickPressed = clickHeld && _prevMouse.LeftButton == ButtonState.Released;
        bool fake = false;
        // Test aid: click at the (fake) mouse every so often.
        if (_options.ClickEvery > 0 && _elapsed - _lastFakeClick >= _options.ClickEvery && _elapsed > 1.5)
        { _lastFakeClick = _elapsed; clickPressed = clickHeld = fake = true; _fakeClicks++; }
        if (_options.HoldClick && _fakeClicks > 0) clickHeld = fake = true;   // and never let go: a drag to the next --mouse point
        bool rightHeld = IsActive && mouse.RightButton == ButtonState.Pressed;
        bool rightPressed = rightHeld && !overUi && _prevMouse.RightButton == ButtonState.Released;
        // Test aid: one right click at a set time.
        if (_options.TakeAt > 0 && _elapsed >= _options.TakeAt) { _options.TakeAt = 0; rightPressed = true; }
        return new PlayInput(Pressed(keys, Keys.E), keys.IsKeyDown(Keys.E), clickPressed, clickHeld, rightPressed, rightHeld, fake);
    }

    /// <summary>Where the mouse is in the 640x360 view (or where a scripted run says it is).</summary>
    Point MousePoint(MouseState mouse) => _options.FakeMouse is { } fm
        ? new Point(fm[Math.Min(_fakeClicks, fm.Count - 1)].X, fm[Math.Min(_fakeClicks, fm.Count - 1)].Y)
        : WindowToView(mouse.Position);

    readonly CrouchToggle _crouchToggle = new();
    /// <summary>The longest wall one placement makes in the world played now (long on a Creator Canvas).</summary>
    static int s_wallCap = ItemUse.MaxWallLength;
    double _playClock;

    /// <summary>One frame of play, with no menu up.</summary>
    void UpdatePlay(double dt, KeyboardState keys, MouseState mouse, GamePadState pad)
    {
        var session = _session!;
        var ui = _ui!;
        if (Pressed(keys, Keys.F3)) _debug = !_debug;
        // Z steps through three zoom levels: normal, close (twice the size), far (half).
        if (Pressed(keys, Keys.Z)) _zoom = _zoom < 1f ? 1f : _zoom < 2f ? 2f : 0.5f;
        var m = MousePoint(mouse);
        ui.Update(session.MyInventory, k => Pressed(keys, k), IsActive ? mouse : _prevMouse, _prevMouse, m);

        _botJump = false;
        _botAim = Vector2.Zero;
        bool canvas = OnCanvas;
        s_wallCap = session.World is { } capWorld ? ItemUse.MaxWallLengthIn(capWorld) : ItemUse.MaxWallLength;
        var move = canvas ? Vector2.Zero : _options.Bot == "fight" ? FightBotMove(ui) : _options.Bot is "chop" or "build" ? ChopBotMove(ui)
            : _options.Bot == "dig" ? DigBotMove(ui) : Iso.ScreenDirToWorld(ReadScreenMove(keys, pad));
        bool jump = !canvas && (keys.IsKeyDown(Keys.Space) || pad.IsButtonDown(Buttons.A) || _botJump);
        // Shift sprints, Ctrl crouches (Miller, 0.2.2). Shift also picks see-through ground, which matters only standing still.
        bool sprint = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift) || pad.IsButtonDown(Buttons.LeftStick) || _options.Sprint;
        // A double tap of Ctrl (or B) locks the crouch on until the next double tap (Miller, 0.3.3).
        bool crouch = _crouchToggle.Update(keys.IsKeyDown(Keys.LeftControl) || keys.IsKeyDown(Keys.RightControl) || pad.IsButtonDown(Buttons.B),
            _playClock += dt) || _options.Crouch;
        if (canvas) { crouch = false; sprint = false; }
        session.Update(dt, move, jump, fastTime: keys.IsKeyDown(Keys.F6), sprint, crouch);
        UpdateSleepFade(session, (float)dt);

        // Test aid: with --logs, hold the logs (or the --select item) once there are some.
        var hold = Enum.TryParse<ItemId>(_options.Select, true, out var sel) ? sel : ItemId.OakLog;
        if (_options.StartLogs > 0 && _options.Bot == null && session.MyInventory.Has(hold) && ui.Toolbar.SelectedItem != hold)
        { ui.Toolbar.Assign(2, hold); ui.Toolbar.Selected = 2; }

        // Selected face: the top or side of the ground or a block under the mouse, if it's in
        // reach (3 hexes, 3 levels). Shown for every item; a click acts on it (blocks go
        // against it). Without one (mouse off the world, gamepad), tools act on what you face.
        var item = ui.Toolbar.SelectedItem;
        var inv = session.MyInventory;
        // Left Alt (Miller, 0.4.1): the off hand's item is used instead of the toolbar's, and shows in that hand.
        var offItem = inv.Worn[EquipSlot.OffHand];
        bool offOut = (keys.IsKeyDown(Keys.LeftAlt) || _options.OffHand) && offItem != ItemId.None && inv.Has(offItem);
        session.SetHeld(inv.Has(item) ? item : ItemId.None, offOut);
        // The main hand's weapon is the one swung when the toolbar's item is no weapon (0.4.1); with nothing picked there, it is the item in hand.
        var mainItem = inv.Worn[EquipSlot.MainHand];
        var mainWeapon = mainItem != ItemId.None && inv.Has(mainItem) && ItemCatalog.Get(mainItem).Damage > 0 ? mainItem : ItemId.None;
        if (offOut) item = offItem;
        else if (!inv.Has(item) && mainWeapon != ItemId.None) item = mainWeapon;
        _inHand = item;
        bool placing = PutDown(item);
        bool overUi = ui.MouseOverUi(m) || CanvasOverUi(m);
        if (_options.Bot is not ("build" or "dig"))
            _placeTarget = (_options.Bot == null && IsActive || _options.FakeMouse != null) && !overUi ? HoveredFace(m) : null;

        // In the builders the middle button copies what is under the mouse to the slot left of the bar, and selects it (Miller, 0.5.1).
        bool middle = IsActive && !overUi && mouse.MiddleButton == ButtonState.Pressed && _prevMouse.MiddleButton == ButtonState.Released;
        if (_options.CopyAt > 0 && _elapsed >= _options.CopyAt) { _options.CopyAt = 0; middle = true; }
        if (canvas && middle && _placeTarget is { } copyFrom && session.World is { } copyWorld && ItemUse.ItemOf(copyWorld, copyFrom) is var copied && copied != ItemId.None)
        {
            ui.CopyToBar(copied);
            item = _inHand = copied;
            placing = PutDown(item);
        }

        // (Only what fills a cell goes under your feet.)
        bool fillsCell = item != ItemId.None && (ItemCatalog.Get(item).Places != BlockKind.None || ItemCatalog.Get(item).Fills != TileKind.Sky);
        bool pillaring = AimForHeldItem(session, item, fillsCell, crouch, overUi, m);

        var raw = ReadPlayInput(keys, mouse, overUi);
        // With something placeable in hand the right button places and the left calls a wall or floor off, or swings the
        // main hand's weapon if one is equipped (below).
        var input = raw.For(item, overUi);
        if (!raw.ClickHeld) _calledOff = false;
        else if (placing && !raw.Fake && (_wallStart != null || _swapStart != null || _floorStart != null || _drag != null)) _calledOff = true;

        // Right click with torches in hand takes the torch under the mouse back.
        // A rock comes up with a right click whatever you hold (unless a wall is half way out: that click ends it).
        if (raw.RightPressed && _wallStart == null && _placeTarget is { } torch && !(_frontKnown && _frontDoor != null) && session.World is { } tw && session.MyState is { } ts
            && (item == ItemId.Torch || ItemUse.Picked(tw, torch) == BlockKind.Rock)
            && ItemUse.CanPickUpTorch(tw, ts, torch))
        {
            session.TakeAt(torch);
            input = input with { ClickPressed = false, ClickHeld = false };   // (taking it, not placing over it)
        }

        bool wallStairs = ItemUse.WallStairsWood(item) != null && session.MyInventory.Has(item);
        if (_renderer != null) _renderer.PickWalls = ItemCatalog.ToolOf(item) is ToolKind.Axe or ToolKind.Pickaxe || wallStairs;   // (a pickaxe only ever picks Stone Walls: see HoveredFace)
        if (_renderer != null) _renderer.GroundRoundBlocks = ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsPlatform();
        bool walling = ItemUse.WallKindOf(item) != null && session.MyInventory.Has(item);
        bool dooring = ItemUse.DoorKindOf(item) != null && session.MyInventory.Has(item);
        UpdateWallPlacing(session, walling || dooring, input, m, dooring);
        TurnHeldPiece(keys, session, item, wallStairs);
        bool flooring = ItemUse.IsFloorItem(item) && session.MyInventory.Has(item);
        _floorItem = flooring ? item : ItemId.OakFloor;
        UpdateFloorPlacing(session, flooring, input, m);
        bool dragging = UpdateDragPlacing(session, item, input, m, pillaring);

        bool doorUsed = UseWithE(session, ui, input, item, m, overUi, building: walling || dooring || flooring);

        // Where the preview of a held placeable goes: what the mouse selects, else whatever it is over, out of reach or not.
        _pointMouse = m;
        _pointTarget = !placing || overUi || !(_options.Bot == null && IsActive || _options.FakeMouse != null) ? null : _placeTarget ?? PointedAt(session, m);

        // Use the selected item: left click on the world (not on the UI), right click for what is put down.
        // Blocks: one per press, so a held button doesn't build a tower by accident. Tools: keep going while held.
        if (_wallStairsAim is { } build && input.ClickPressed && !doorUsed)
            session.PlaceWallStairs(build.Q, build.R, build.Dir, build.Level, build.Up, build.Left, build.Wood);
        // A hatchet over Oak Wall Stairs points at the stairs themselves, by their drawn shape, not at the wall or the
        // ground seen behind them (Miller, 0.2.3). A click takes them off the wall.
        _stairsTarget = null;
        bool overStairs = false;
        if (ItemCatalog.ToolOf(item) == ToolKind.Axe && session.MyInventory.Has(item) && !doorUsed && !_doorUnderMouse && _renderer != null && !overUi
            && (_options.Bot == null && IsActive || _options.FakeMouse != null)
            && session.World is { } stw && session.MyState is { Mode: PlayerMode.Walking } sst
            && (_frontKnown ? _frontStairs : _renderer.PickWallStairs(m.ToVector2(), f => ItemUse.InReach(stw, sst, new Pick(f.Q, f.R, f.Level, (sbyte)(Pick.WallSide + f.Dir))))) is { } flight)
        {
            overStairs = true;
            _stairsTarget = flight;
            _placeTarget = new Pick(flight.Q, flight.R, flight.Level, (sbyte)(Pick.WallSide + flight.Dir));
            _treeTarget = null;
            _ghostUnderMouse = false;
            if (input.ClickPressed) session.UseItemAt(item, _placeTarget.Value);
        }
        // A hatchet over a floor points at the one piece under the mouse, and a click takes just that piece up (Miller, 0.2.3).
        _floorTake = null;
        bool overFloor = false;
        // A pickaxe does the same for Stone Floor (0.2.4), and digs on as ever through any other.
        if (ItemCatalog.ToolOf(item) is ToolKind.Axe or ToolKind.Pickaxe && session.MyInventory.Has(item) && !doorUsed && _renderer != null && _placeTarget is { } fp
            && session.World is { } fw && session.MyState is { Mode: PlayerMode.Walking } fst
            && !overStairs && ItemUse.FloorPicked(fw, fp) is { } boarded && ItemUse.Picked(fw, fp) == BlockKind.None
            && _renderer.FloorPieceAtLevel(m.ToVector2(), boarded.Level) is var fat
            && !fw.Edits.BoardMaterial(fat.Q, fat.R, boarded.Level, fat.Piece).Unbreakable   // Cosmium (0.4.2): the blow just makes it shimmer
            && (ItemCatalog.ToolOf(item) == ToolKind.Axe || fat.Q == boarded.Q && fat.R == boarded.R && (fw.Edits.BoardsTakenWith(fat.Q, fat.R, boarded.Level, ToolKind.Pickaxe) & 1 << fat.Piece) != 0))
        {
            overFloor = true;
            if (fat.Q == boarded.Q && fat.R == boarded.R && ItemUse.TakeFloorPieceProblem(fw, fst, session.MyInventory, item, fat.Q, fat.R, boarded.Level, fat.Piece) == null)
            {
                _floorTake = (fat.Q, fat.R, boarded.Level, fat.Piece);
                if (input.ClickPressed) session.TakeFloorPiece(item, fat.Q, fat.R, boarded.Level, fat.Piece);
            }
        }
        bool seed = ItemCatalog.Find(item) is SeedItem;   // (held down, seeds go on being planted as the mouse moves)
        bool act = walling || dooring || flooring || wallStairs || doorUsed || overFloor || overStairs ? false : placing ? input.ClickPressed && !dragging || _botWantsUse || (seed && input.ClickHeld) || (pillaring && input.ClickHeld && _placeTarget is { } pillarAt && WouldActHere(item, pillarAt))
                           : input.ClickHeld || _botWantsUse;
        // A hatchet breaks one thing per click (Miller, 0.2.3): held down, it keeps at what it was aimed at when the button
        // went down (a tree takes several blows) and stops when that is gone, so it does not carry on into what was behind it.
        bool axing = ItemCatalog.ToolOf(item) == ToolKind.Axe;
        if (input.ClickPressed) { _axeAim = _placeTarget; _axeSpent = overFloor || overStairs || doorUsed; }
        if (!input.ClickHeld) _axeSpent = false;
        if (axing && input.ClickHeld && !_botWantsUse && (_axeSpent || _placeTarget != _axeAim))
        {
            _axeSpent = true;
            if (_placeTarget != null) act = false;   // (swinging at the air, or at a creature, goes on)
        }
        bool weapon = item != ItemId.None && ItemCatalog.Get(item).Damage > 0;
        // What a swing at a creature, or at the air, is made with: the item in hand if it is a weapon, else the main hand's.
        var swingWith = weapon ? item : mainWeapon;
        bool food = item != ItemId.None && ItemCatalog.Get(item).IsConsumable;
        // A Grub Root in hand (Miller, 0.2.4): a click on a grown Spork in reach feeds it, and it goes into mating mode.
        int feed = 0;
        if (item == ItemId.GrubRoot && session.MyInventory.Has(item) && _renderer != null && !overUi && session.MyState is { Mode: PlayerMode.Walking } feeder
            && (_options.Bot == null && IsActive || _options.FakeMouse != null))
            feed = _renderer.SporkAt(m.ToVector2(), mob => mob.Hungry
                && MathF.Abs(mob.Z - feeder.Z) <= 1.5f && (mob.X - feeder.X) * (mob.X - feeder.X) + (mob.Y - feeder.Y) * (mob.Y - feeder.Y) <= Spork.FeedReach * Spork.FeedReach);
        if (_renderer != null)
        {
            _renderer.FeedTarget = feed;
            // A grown Spork under the mouse still waiting to breed again shows how long (Miller, 0.3.3), near or far.
            _renderer.RestTarget = item == ItemId.GrubRoot && feed == 0 && !overUi && (_options.Bot == null && IsActive || _options.FakeMouse != null)
                ? _renderer.SporkAt(m.ToVector2(), mob => !mob.Baby && mob.RestDays > 0f) : 0;
        }
        // A weapon in hand and a creature under the mouse (Miller, 0.3.3): it is the target, and a click swings at it.
        int aimMob = swingWith != ItemId.None && _renderer != null && !overUi && session.World != null && (_options.Bot == null && IsActive || _options.FakeMouse != null)
            ? _renderer.MobAt(m.ToVector2(), _ => true) : 0;
        if (ItemCatalog.Find(item) is WearableItem)
        {
            // Something to wear in hand (0.3.3): a click puts it on.
            if (input.ClickPressed && !overUi && session.MyInventory.Has(item)) session.Equip(item);
        }
        else if (food)
        {
            // Eating: one per press, like putting a block down.
            if (input.ClickPressed && feed != 0) session.FeedMob(feed);
            else if (input.ClickPressed && session.MyInventory.Has(item)) session.Consume(item);
        }
        else if (act && item != ItemId.None)
        {
            if (aimMob != 0 && input.ClickHeld && !_botWantsUse && session.MyState is { } me
                && session.World!.Mobs.All.FirstOrDefault(x => x.Id == aimMob) is { } aimed)
                session.Attack(swingWith, new Vector2(aimed.X - me.X, aimed.Y - me.Y), tryUse: false, target: aimMob);
            else if (_placeTarget is { } pt && WouldActHere(item, pt))
            {
                // Stairs go down turned the way their preview shows.
                if (ItemCatalog.Get(item).Places.IsStairs() && session.World is { } sw) { var cell = ItemUse.BlockCell(sw, pt); session.PlaceStairs(cell.Q, cell.R, cell.Level, _stairDir, item); }
                else if (ItemCatalog.Get(item).Places.IsFurniture() && session.World is { } cw2) { var cell = ItemUse.BlockCell(cw2, pt); session.PlaceStairs(cell.Q, cell.R, cell.Level, _cotTurn, item); }
                else session.UseItemAt(item, pt);
            }
            else if (swingWith != ItemId.None && (weapon || !placing))
            {
                // Nothing to chop or take under the mouse: the weapon swings through the air. A click
                // swings toward the mouse, a scripted run the way you face. With nothing selected at
                // all, the host still tries the tree you face first, as before.
                session.Attack(swingWith, input.ClickHeld && !_botWantsUse ? AimFromMouse(session, m) : _botAim, tryUse: weapon && _placeTarget == null && _options.Bot != "fight");
            }
            else if (_placeTarget == null && (!placing || seed && _botWantsUse)) session.UseItem(item);
        }
        // A left click with something placeable in hand (Miller, 0.4.1): the main hand's weapon swings, at a creature
        // under the mouse or toward the mouse; with no weapon there, nothing happens.
        if (placing && raw.ClickHeld && !raw.Fake && !_calledOff && mainWeapon != ItemId.None && !doorUsed && session.MyState is { Mode: PlayerMode.Walking } swinger)
        {
            if (aimMob != 0 && session.World!.Mobs.All.FirstOrDefault(x => x.Id == aimMob) is { } aimedAt)
                session.Attack(mainWeapon, new Vector2(aimedAt.X - swinger.X, aimedAt.Y - swinger.Y), tryUse: false, target: aimMob);
            else session.Attack(mainWeapon, AimFromMouse(session, m), tryUse: false);
        }

        // Test aid: craft the first recipe in the book a few times.
        if (_crafted < _options.CraftTimes && _elapsed > _options.CraftAt + _crafted * 0.1)
        {
            _crafted++;
            session.Craft(_options.CraftRecipe >= 0 && RecipeCatalog.Get((byte)_options.CraftRecipe) is { } chosen ? chosen : RecipeCatalog.All[0]);
        }
        ui.Sync(session.MyInventory, session.Now);
        if (_options.SaveAt > 0 && _elapsed >= _options.SaveAt) { _options.SaveAt = 0; SaveGame(); }

        if (session.EndReason is { } reason) EndSession(reason);
    }

    /// <summary>
    /// What the item in hand does to the aim: a block held while crouching in the air goes under your feet, a torch with
    /// Shift goes on the back face, a ladder hangs down the edge nearest the mouse, a platform points at whole spaces.
    /// Returns whether you are pillaring up (the aim is the cell under you).
    /// </summary>
    bool AimForHeldItem(GameSession session, ItemId item, bool placing, bool crouch, bool overUi, Point m)
    {
        // Ctrl held in the air with something to place in hand: the aim goes to what is under you, so a jump and a
        // click (or a held click) puts a block under your feet, to pillar upward (Miller, 0.2.4).
        bool pillaring = false;
        if (placing && crouch && !overUi && _options.Bot == null && session.MyInventory.Has(item) && session.World is { } pw
            && session.MyState is { Mode: PlayerMode.Walking, OnGround: false } ps && ItemUse.UnderFeet(pw, ps) is { } under)
        { _placeTarget = under; pillaring = true; }
        // Shift with a torch (or anything hung like one) in hand puts it on the mirrored back face of the block: the face
        // straight behind the one under the mouse, on the same left, middle or right (Miller, 0.4.1).
        if (!pillaring && TorchFlip(item) && _placeTarget is { IsTop: false, IsWall: false, IsHung: false, IsFloor: false } front)
            _placeTarget = ItemUse.MirrorFace(front);
        // A ladder in hand (0.4.4): on a top, the edge nearest the mouse is the side it hangs down, so that one can be let
        // down a cliff from above, also down a side you can't see from here.
        if (!pillaring && _renderer != null && ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsLadder() && session.World is { } ladW
            && _placeTarget is { IsTop: true, IsFloor: false } onTop && ladW.IsSolid(onTop.Q, onTop.R, onTop.Level))
        {
            sbyte edge = _renderer.EdgeOfTop(m.ToVector2(), onTop);
            if (!ladW.IsSolid(onTop.Q + Hex.Neighbors[edge].Dq, onTop.R + Hex.Neighbors[edge].Dr, onTop.Level)) _placeTarget = onTop with { Side = edge };
        }
        // A platform in hand (Miller, 0.4.1): a platform under the mouse is pointed at as the whole space it lies in, so
        // platforms chain off each other, and on a side the top half puts the new one in the top quarter of the space beside.
        bool platformInHand = ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsPlatform() && session.MyInventory.Has(item);
        if (_renderer != null) _renderer.PlatformAsBlock = platformInHand;
        if (platformInHand && !pillaring && !overUi && _renderer != null && session.World is { } deckW && session.MyState is { Mode: PlayerMode.Walking } deckS
            && (_options.Bot == null && IsActive || _options.FakeMouse != null))
        {
            // The planks you see come first (Miller, 0.4.4): the middle one is the top, each outer one is the side it lies along,
            // and the new platform goes on that way at the same height. Round them, the rest of the space as above.
            bool onPlanks = _placeTarget is { } seen && ItemUse.PicksFloor(deckW, seen);
            if (!onPlanks && _renderer.PickPlatformSpace(m.ToVector2(), Nearby(deckS), p => ItemUse.InReach(deckW, deckS, p)) is { } space
                && (_placeTarget is not { } cur || SpaceInFront(space, cur)))
                _placeTarget = space;
            if (_placeTarget is { IsTop: false, IsWall: false, IsHung: false, Side: >= 0 and < 6 } side)
                _placeTarget = side with { High = onPlanks ? !deckW.Edits.PlatformAt(side.Q, side.R, side.Level).IsLowPlatform() : _renderer.OnTopHalf(m.ToVector2(), side) };
            _renderer.OnPlanks = onPlanks;
        }
        return pillaring;
    }

    /// <summary>R turns the piece in hand: stairs and furniture round their facings, wall stairs through the four ways they fit a wall.</summary>
    void TurnHeldPiece(KeyboardState keys, GameSession session, ItemId item, bool wallStairs)
    {
        // R turns the stairs in hand round to the next way they can climb (Miller, 0.2.3), going round the compass:
        // the six hex directions and, since 0.3, due east and west between them.
        if (_stairDir < 0) _stairDir = int.TryParse(_options.DemoStairsMode, out int turned) ? ((turned % 8) + 8) % 8 : 0;
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsStairs() && Pressed(keys, Keys.R)) _stairDir = NextTurn(StairTurnOrder, _stairDir);
        // And furniture (Miller, 0.2.4): each piece looks the same end for end, so three positions, and since 0.3 a fourth, end on.
        if (_cotTurn < 0) _cotTurn = _options.DemoCotTurn % 4;
        if (ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsFurniture() && ItemCatalog.Get(item).Places.FurnitureTurns() > 1 && Pressed(keys, Keys.R))
            _cotTurn = ItemCatalog.Get(item).Places.FurnitureTurns() switch
            {
                4 => NextTurn(FurnitureTurnOrder, _cotTurn),
                8 => NextTurn(StairTurnOrder, _cotTurn),   // eight facings (0.4.2, the Aetherium Brazier): round the compass like stairs
                var n => (_cotTurn + 1) % n,
            };
        // Wall stairs: R goes through the four ways they fit a wall (climbing either way, on either side). They start on your side.
        if (_wallStairTurn < 0) _wallStairTurn = _options.DemoStairsMode is { } wsm && wsm.StartsWith("wall-") && int.TryParse(wsm[5..], out int wt) ? wt & 3 : 0;
        if (wallStairs && Pressed(keys, Keys.R)) _wallStairTurn = (_wallStairTurn + 1) % 4;
        // Wall stairs only fit the three hex-axis lines so far: an east-west wall crashed the aim (Miller, 0.3.1).
        _wallStairsAim = wallStairs && _placeTarget is { IsWall: true, WallDir: < 3 } onWall && session.MyState is { } builder ? WallStairsFor(onWall, builder) with { Wood = ItemUse.WallStairsWood(item) ?? Wood.Oak } : null;
    }

    /// <summary>
    /// What E does, whatever is held: talk to the Herald, lie on a cot or open a station, or work a door (and a hatchet's
    /// click takes a door down). Returns whether a door took this frame's click, so that it goes no further.
    /// </summary>
    bool UseWithE(GameSession session, InventoryUi ui, PlayInput input, ItemId item, Point m, bool overUi, bool building)
    {
        // E interacts whatever is held, and never places or uses the held item; that is the mouse's job
        // (Miller, 0.2.3). Doors: E works the one under the mouse, or failing that the nearest in reach.
        // A click with a hatchet out takes the door under the mouse down, as the hatchet's own use.
        bool doorUsed = false;
        // E on furniture (Miller, 0.2.4): the piece under the mouse, or failing that the nearest in reach when no door
        // is nearer to hand. On a Simple Cot you lie down; at a Workbench the crafting panel opens.
        bool slept = false;
        // E near the Herald of Serenity (0.4.3): it speaks, and E does nothing else this time.
        // What they say is the host's to work out (0.5.2: it may be about a quest), so it comes back a moment later.
        _npcNear = session.World is { } hw && session.MyState is { Mode: PlayerMode.Walking } hst ? Npcs.Near(hw, hst) : null;
        if (_npcNear != null && (input.UsePressed || _options.TalkAt > 0 && _elapsed >= _options.TalkAt))
        {
            _options.TalkAt = 0;
            session.Talk();
            slept = true;
        }
        if (session.Spoken is { } said)
        {
            session.Spoken = null;
            if (Npcs.Find(said.Npc) is { } speaker && said.Lines.Count > 0)
            {
                _dialogue.Start(new Dialogue(speaker.Name, speaker.Portrait, said.Lines));
                for (int i = 0; i < _options.TalkSkip; i++) _dialogue.Advance();   // test aid: on into the talk
                _options.TalkSkip = 0;
            }
        }
        // The quest star over each NPC, for this player.
        if (_renderer != null)
        {
            _renderer.NpcMarks.Clear();
            foreach (var npc in Npcs.All)
                if (QuestRules.Mark(session.MyInventory.Quests, npc) is { } mark) _renderer.NpcMarks[npc.Kind] = mark;
        }
        _cotTarget = null;
        _cotProblem = null;
        if (session.World is { } cw && session.MyState is { Mode: PlayerMode.Walking } cst)
        {
            var others = session.AllPlayers().Where(p => p.Mode == PlayerMode.Sleeping).ToList();
            (int Q, int R, int Level)? underMouse = _placeTarget is { } cp && Usable(ItemUse.Picked(cw, cp)) ? (cp.Q, cp.R, cp.Level) : null;
            _cotTarget = underMouse ?? (NearestDoor(cw, cst) == null ? NearestFurniture(cw, cst) : null);
            var kind = _cotTarget is { } at ? cw.Edits.BlockAt(at.Q, at.R, at.Level) : BlockKind.None;
            if (kind.IsCot() && _cotTarget is { } bed) _cotProblem = ItemUse.SleepProblem(cw, cst, bed.Q, bed.R, bed.Level, others);
            bool want = input.UsePressed && !slept || _options.SleepAt > 0 && _elapsed >= _options.SleepAt;
            if (want && _cotTarget is { } lie)
            {
                _options.SleepAt = 0;
                if (kind.IsCot() && _cotProblem == null) session.Sleep(lie.Q, lie.R, lie.Level);
                else if (kind.StationOf() != CraftStation.None && !ui.Open) { ui.Open = true; Sfx.Play("inventory_open", 0.5f, 0.05f); }
                slept = true;
            }
        }
        _doorTarget = null;
        _doorUnderMouse = false;
        if (session.World is { } dw && session.MyState is { Mode: PlayerMode.Walking } dst)
        {
            Door? underMouse = _renderer != null && !overUi && (_options.Bot == null && IsActive || _options.FakeMouse != null)
                ? (_frontKnown ? _frontDoor : _renderer.PickDoor(m.ToVector2(), d => ItemUse.CanReachDoor(dst, d, dw.PlaceRange))) : null;
            _doorTarget = underMouse ?? NearestDoor(dw, dst);
            // A door under the mouse is what's selected, not the block or tree behind it (Miller, 0.2.3).
            // (Not while a wall or door is being run out: that needs the tiles.)
            _doorUnderMouse = underMouse != null && !building;
            if (_doorUnderMouse) { _placeTarget = null; _treeTarget = null; _ghostUnderMouse = false; }
            bool axeOut = ItemCatalog.ToolOf(item) == ToolKind.Axe && session.MyInventory.Has(item);
            if (input.UsePressed && !slept && _doorTarget is { } ed) session.UseDoor(ed, take: false);
            else if (axeOut && input.ClickPressed && underMouse is { } cd) { session.UseDoor(cd, take: true); doorUsed = true; }
            if (_doorUnderMouse && (input.ClickHeld || input.ClickPressed)) doorUsed = true;   // a click on a door never goes on to what's behind it
            if (_options.DoorAt > 0 && _elapsed >= _options.DoorAt && (_doorTarget ?? NearestDoor(dw, dst, 999f)) is { } bd) { _options.DoorAt = 0; session.UseDoor(bd, take: false); }
        }
        return doorUsed;
    }

    /// <summary>Test aid: where the fight bot aims its swings.</summary>
    Vector2 _botAim;

    Pick? _placeTarget;

    /// <summary>The item being used this frame (0.4.1): the toolbar's, the off hand's while left Alt is held, or the main hand's weapon with nothing picked.</summary>
    ItemId _inHand;

    /// <summary>What the wall item in hand runs: an Oak Wall or an Oak Fence.</summary>
    WallKind HeldWallKind => ItemUse.WallKindOf(_inHand) is { } k ? k : WallKind.OakWall;

    /// <summary>What the door item in hand hangs: an Oak Door or an Oak Fence Gate.</summary>
    DoorKind HeldDoorKind => ItemUse.DoorKindOf(_inHand) is { } k ? k : DoorKind.OakDoor;

    /// <summary>Which neighbour (0 to 5) Oak Stairs in hand climb toward.</summary>
    int _stairDir = -1;
    /// <summary>How many sixths of a turn the furniture in hand is turned.</summary>
    int _cotTurn = -1;

    /// <summary>The ways stairs climb, in order round the compass: south-east, east, north-east, north, north-west, west, south-west, south.</summary>
    internal static readonly int[] StairTurnOrder = { 0, Hex.East, 1, 2, 3, Hex.West, 4, 5 };
    /// <summary>Furniture's four ways in order round: 0, 60, 90 and 120 degrees from east.</summary>
    internal static readonly int[] FurnitureTurnOrder = { 0, 1, 3, 2 };
    internal static int NextTurn(int[] order, int now) => order[(Math.Max(0, Array.IndexOf(order, now)) + 1) % order.Length];
    /// <summary>The floor in hand: Oak Floor or Stone Floor.</summary>
    ItemId _floorItem = ItemId.OakFloor;
    /// <summary>The furniture E works (a cot to lie down on, a Workbench to craft at), and why it can't, if it can't.</summary>
    (int Q, int R, int Level)? _cotTarget;
    string? _cotProblem;

    /// <summary>How dark the screen is for sleep (0.2.4): 0 awake, 1 black.</summary>
    float _sleepFade;
    double _dawnSeen = -100;

    /// <summary>
    /// Asleep, the screen dims while you wait for others and goes black once enough are asleep (Miller, 0.2.4: "a little
    /// fade out"). When the night is slept away it comes back up slowly, for everyone, as the lullaby plays.
    /// </summary>
    void UpdateSleepFade(GameSession session, float dt)
    {
        if (session.DawnAt != _dawnSeen)
        {
            _dawnSeen = session.DawnAt;
            if (session.Now - session.DawnAt < 1.0) _sleepFade = MathF.Max(_sleepFade, 0.85f);
        }
        var (asleep, all) = session.SleepCount();
        bool me = session.MyState is { Mode: PlayerMode.Sleeping };
        float want = !me ? 0f : ItemUse.EnoughAsleep(asleep, all) ? 1f : DrowsyFade;
        // Down to black a little quicker than the host waits, so the jump in time happens out of sight.
        if (want > _sleepFade) _sleepFade = MathF.Min(want, _sleepFade + dt / (SimConfig.SleepFadeSeconds * 0.8f));
        else if (want < _sleepFade) _sleepFade = MathF.Max(want, _sleepFade - dt / (me ? 0.8f : WakeFadeSeconds));
    }

    /// <summary>How dark it gets lying awake waiting for others; and how long the screen takes to come back up at dawn.</summary>
    const float DrowsyFade = 0.45f, WakeFadeSeconds = 3f;

    /// <summary>The nearest piece of furniture within reach to use.</summary>
    /// <summary>Furniture E does something with: a cot, or a crafting station. Ornaments (braziers, crystals) are only to look at (0.4.3).</summary>
    static bool Usable(BlockKind k) => k.IsCot() || k.StationOf() != CraftStation.None;

    static (int Q, int R, int Level)? NearestFurniture(IslandWorld world, PlayerState s)
    {
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        (int, int, int)? best = null;
        float bestDist = float.MaxValue;
        int feet = (int)MathF.Round(s.Z);
        for (int dq = -SimConfig.SleepReach; dq <= SimConfig.SleepReach; dq++)
            for (int dr = -SimConfig.SleepReach; dr <= SimConfig.SleepReach; dr++)
            {
                int q = pq + dq, r = pr + dr;
                if (Hex.Distance(pq, pr, q, r) > SimConfig.SleepReach) continue;
                for (int level = feet - 1; level <= feet + 1; level++)
                {
                    if (!Usable(world.Edits.BlockAt(q, r, level))) continue;
                    var (cx, cy) = Hex.Center(q, r);
                    float d = (cx - s.X) * (cx - s.X) + (cy - s.Y) * (cy - s.Y);
                    if (d < bestDist) { bestDist = d; best = (q, r, level); }
                }
            }
        return best;
    }
    int _wallStairTurn = -1;
    /// <summary>The wall stairs a click would build: on the wall section under the mouse, turned as R has left them.</summary>
    WallStair? _wallStairsAim;

    /// <summary>Wall stairs on a picked section: on the side you stand on, climbing away from the home hex; each R press changes that.</summary>
    WallStair WallStairsFor(Pick wall, in PlayerState s)
    {
        var (ax, ay) = Hex.Center(wall.Q, wall.R);
        var (bx, by) = Hex.Center(wall.Q + Hex.Neighbors[wall.WallDir].Dq, wall.R + Hex.Neighbors[wall.WallDir].Dr);
        bool mySide = (s.X - ax) * (by - ay) - (s.Y - ay) * (bx - ax) > 0;
        return new WallStair(wall.Q, wall.R, (byte)wall.WallDir, wall.Level, (_wallStairTurn & 1) == 0, mySide ^ (_wallStairTurn >= 2));
    }

    /// <summary>The Herald of Serenity is near enough to talk to (0.4.3).</summary>
    /// <summary>The NPC near enough to talk to, if any.</summary>
    Npc? _npcNear;

    /// <summary>The door E would work now, if any.</summary>
    Door? _doorTarget;

    /// <summary>The mouse is on that door, so it is the selection and no face or tree is.</summary>
    bool _doorUnderMouse;

    /// <summary>The door nearest the player within reach and <paramref name="within"/> world pixels of them (for E with no door under the mouse).</summary>
    static Door? NearestDoor(IslandWorld world, PlayerState s, float within = Hex.Width * 1.5f)
    {
        Door? best = null;
        float bestDist = within;
        foreach (var d in world.Edits.Doors)
        {
            if (!ItemUse.CanReachDoor(s, d, world.PlaceRange) || s.Z >= d.Level + d.Tall || s.Z + 1.6f <= d.Level) continue;
            foreach (var (hx, hy, fx, fy) in d.LeavesNow)
            {
                float dx = fx - hx, dy = fy - hy;
                float t = Math.Clamp(((s.X - hx) * dx + (s.Y - hy) * dy) / (dx * dx + dy * dy), 0f, 1f);
                float ex = s.X - (hx + dx * t), ey = s.Y - (hy + dy * t);
                float dist = MathF.Sqrt(ex * ex + ey * ey);
                if (dist < bestDist) { bestDist = dist; best = d; }
            }
        }
        return best;
    }
    /// <summary>Movement as the player sees it on screen: x right, y down.</summary>
    Vector2 ReadScreenMove(KeyboardState k, GamePadState pad)
    {
        if (_options.Bot != null)
        {
            float t = (float)_elapsed;
            if (_options.Bot == "edge" && t < 6f) return new Vector2(1, 0.5f);
            if (_options.Bot == "north") return t < 1f ? Vector2.Zero : new Vector2(0, -1);   // straight up the screen, to watch what a building in front does (0.5)
            if (_options.Bot == "south") return t < 1f ? Vector2.Zero : new Vector2(0, 1);
            return new Vector2(MathF.Cos(t * 1.5f), MathF.Sin(t * 1.5f));
        }
        var v = Vector2.Zero;
        if (k.IsKeyDown(Keys.A) || k.IsKeyDown(Keys.Left)) v.X -= 1;
        if (k.IsKeyDown(Keys.D) || k.IsKeyDown(Keys.Right)) v.X += 1;
        if (k.IsKeyDown(Keys.W) || k.IsKeyDown(Keys.Up)) v.Y -= 1;
        if (k.IsKeyDown(Keys.S) || k.IsKeyDown(Keys.Down)) v.Y += 1;
        // Two keys at once walk along a hex axis (Miller, 0.3): straight at the north-east, south-east,
        // south-west or north-west neighbour, 30 degrees off level in the world, not 45.
        if (v.X != 0 && v.Y != 0) v = Iso.HexDiagonal(v.X, v.Y);
        var stick = pad.ThumbSticks.Left;
        if (stick.LengthSquared() > 0.04f) v += new Vector2(stick.X, -stick.Y);
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }
}
