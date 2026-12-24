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
    readonly record struct PlayInput(bool UsePressed, bool UseHeld, bool ClickPressed, bool ClickHeld, bool RightPressed, bool RightHeld, bool Fake = false);

    PlayInput ReadPlayInput(KeyboardState keys, MouseState mouse, bool overUi)
    {
        bool clickHeld = IsActive && mouse.LeftButton == ButtonState.Pressed && !overUi;
        bool clickPressed = clickHeld && _prevMouse.LeftButton == ButtonState.Released;
        bool fake = false;
        // Test aid: click at the (fake) mouse every so often.
        if (_options.ClickEvery > 0 && _elapsed - _lastFakeClick >= _options.ClickEvery && _elapsed > 1.5)
        { _lastFakeClick = _elapsed; clickPressed = clickHeld = fake = true; _fakeClicks++; }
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
        bool placing = item != ItemId.None && (ItemCatalog.Get(item).Places != BlockKind.None || ItemCatalog.Get(item).Fills != TileKind.Sky);
        bool overUi = ui.MouseOverUi(m) || CanvasOverUi(m);
        if (_options.Bot is not ("build" or "dig"))
            _placeTarget = (_options.Bot == null && IsActive || _options.FakeMouse != null) && !overUi ? HoveredFace(m) : null;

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

        var raw = ReadPlayInput(keys, mouse, overUi);
        // Anything placeable goes down with a RIGHT click (Miller, 0.4.1): with one in hand the right button does what the
        // left did (place, start and finish a wall, drag out a floor) and the left calls a wall or floor off, and swings
        // the main hand's weapon if one is equipped (below). A test aid's click still places.
        var input = placing
            ? raw with
            {
                ClickPressed = raw.RightPressed || raw.Fake && raw.ClickPressed,
                ClickHeld = raw.RightHeld && !overUi || raw.Fake && raw.ClickHeld,
                RightPressed = raw.ClickPressed && !raw.Fake,
                RightHeld = raw.ClickHeld && !raw.Fake,
            }
            : raw;
        bool wallStairs = ItemUse.WallStairsWood(item) != null && session.MyInventory.Has(item);
        if (_renderer != null) _renderer.PickWalls = ItemCatalog.ToolOf(item) is ToolKind.Axe or ToolKind.Pickaxe || wallStairs;   // (a pickaxe only ever picks Stone Walls: see HoveredFace)
        if (_renderer != null) _renderer.GroundRoundBlocks = ItemCatalog.Exists(item) && ItemCatalog.Get(item).Places.IsPlatform();
        bool walling = ItemUse.WallKindOf(item) != null && session.MyInventory.Has(item);
        bool dooring = ItemUse.DoorKindOf(item) != null && session.MyInventory.Has(item);
        UpdateWallPlacing(session, walling || dooring, input, m, dooring);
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
        bool flooring = ItemUse.IsFloorItem(item) && session.MyInventory.Has(item);
        _floorItem = flooring ? item : ItemId.OakFloor;
        UpdateFloorPlacing(session, flooring, input, m);

        // E interacts whatever is held, and never places or uses the held item; that is the left click's job
        // (Miller, 0.2.3). Doors: E works the one under the mouse, or failing that the nearest in reach.
        // A click with a hatchet out takes the door under the mouse down, as the hatchet's own use.
        bool doorUsed = false;
        // E on furniture (Miller, 0.2.4): the piece under the mouse, or failing that the nearest in reach when no door
        // is nearer to hand. On a Simple Cot you lie down; at a Workbench the crafting panel opens.
        bool slept = false;
        // E near the Herald of Serenity (0.4.3): it speaks, and E does nothing else this time.
        _heraldNear = session.World is { } hw && session.MyState is { Mode: PlayerMode.Walking } hst && HeraldNear(hw, hst);
        if (_heraldNear && (input.UsePressed || _options.TalkAt > 0 && _elapsed >= _options.TalkAt))
        {
            _options.TalkAt = 0;
            _dialogue.Start(Dialogue.Herald);
            for (int i = 0; i < _options.TalkSkip; i++) _dialogue.Advance();   // test aid: on into the talk
            slept = true;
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
            _doorUnderMouse = underMouse != null && !walling && !dooring && !flooring;
            if (_doorUnderMouse) { _placeTarget = null; _treeTarget = null; _ghostUnderMouse = false; }
            bool axeOut = ItemCatalog.ToolOf(item) == ToolKind.Axe && session.MyInventory.Has(item);
            if (input.UsePressed && !slept && _doorTarget is { } ed) session.UseDoor(ed, take: false);
            else if (axeOut && input.ClickPressed && underMouse is { } cd) { session.UseDoor(cd, take: true); doorUsed = true; }
            if (_doorUnderMouse && (input.ClickHeld || input.ClickPressed)) doorUsed = true;   // a click on a door never goes on to what's behind it
            if (_options.DoorAt > 0 && _elapsed >= _options.DoorAt && (_doorTarget ?? NearestDoor(dw, dst, 999f)) is { } bd) { _options.DoorAt = 0; session.UseDoor(bd, take: false); }
        }

        // Right click with torches in hand takes the torch under the mouse back.
        // A rock comes up with a right click whatever you hold.
        if (raw.RightPressed && _placeTarget is { } torch && session.World is { } tw && session.MyState is { } ts
            && (item == ItemId.Torch || ItemUse.Picked(tw, torch) == BlockKind.Rock)
            && ItemUse.CanPickUpTorch(tw, ts, torch))
        {
            session.TakeAt(torch);
            input = input with { ClickPressed = false, ClickHeld = false };   // (taking it, not placing over it)
        }

        // Use the selected item: left click on the world (not on the UI).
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
        bool act = walling || dooring || flooring || wallStairs || doorUsed || overFloor || overStairs ? false : placing ? input.ClickPressed || _botWantsUse || (pillaring && input.ClickHeld && _placeTarget is { } pillarAt && WouldActHere(item, pillarAt))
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
            else if (_placeTarget == null && !placing) session.UseItem(item);
        }
        // A left click with something placeable in hand (Miller, 0.4.1): the main hand's weapon swings, at a creature
        // under the mouse or toward the mouse; with no weapon there, nothing happens.
        if (placing && raw.ClickHeld && !raw.Fake && mainWeapon != ItemId.None && !doorUsed && session.MyState is { Mode: PlayerMode.Walking } swinger)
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

    /// <summary>Walls take two picks: the tile one starts in, then a tile in line with it. Right click calls it off.</summary>
    void UpdateWallPlacing(GameSession session, bool walling, PlayInput input, Point mouseView, bool door = false)
    {
        _wallRun = null;
        if (!walling || session.World == null || session.MyState is not { Mode: PlayerMode.Walking }) { _wallStart = null; _swapStart = null; _swap = null; _swap2 = null; return; }
        bool press = input.ClickPressed;
        if (input.RightHeld) _wallStart = null;
        if (!door && UpdateWallSwap(session, input, mouseView)) return;
        (int Q, int R, int Level)? hover = _placeTarget is { } hp ? ItemUse.WallCell(session.World, hp) : null;
        if (_wallStart is not { } ws) { if (press && hover != null) _wallStart = hover; return; }
        // With the mouse over open air there is no face to point at: the tile under it at the wall's own height will do,
        // so a wall can be run out past the edge of what holds it up.
        if (hover == null && _renderer != null && !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null))
        {
            var (aq, ar) = _renderer.HexAtLevel(mouseView.ToVector2(), ws.Level);
            hover = (aq, ar, ws.Level);
        }
        if (hover is not { } h) return;
        _wallRun = SnapLine(ws.Q, ws.R, h.Q, h.R, lines: 8);   // doors hang due east or west too since 0.3.1 (Miller)
        // Due east or west a section is half the way to the next hex in line (Miller, 0.3.1): the mouse itself says how many halves.
        // The tile under the mouse near the middle of an edge is one of the pair beside it, so the point itself is looked at too.
        if (_renderer != null && (_options.Bot == null && IsActive || _options.FakeMouse != null))
        {
            var (mx, my) = _renderer.WorldAtLevel(mouseView.ToVector2(), ws.Level);
            if (SnapLineTo(ws.Q, ws.R, mx, my) is { Dir: >= Hex.East } ew) _wallRun = ew;
            else if (_wallRun is { Dir: >= Hex.East } hexEw && SnapLineTo(ws.Q, ws.R, mx, my, only: hexEw.Dir) is { } along) _wallRun = along;
        }
        if (door && _wallRun is { } one) _wallRun = (one.Dir, 1);   // a door is one section long
        if (press && _wallRun is not { } run) _wallStart = null;   // the same tile again: never mind
        else if (door)
        {
            if (press && ItemUse.DoorProblem(session.World, session.MyState.Value, session.MyInventory, ws.Q, ws.R, ws.Level, _wallRun!.Value.Dir, HeldDoorKind) == null)
            {
                session.PlaceDoor(ws.Q, ws.R, ws.Level, _wallRun.Value.Dir, HeldDoorKind);
                _wallStart = null;
                _wallRun = null;
            }
        }
        else if (press && ItemUse.WallProblem(session.World, session.MyState.Value, session.MyInventory, ws.Q, ws.R, ws.Level, _wallRun!.Value.Dir, _wallRun.Value.Length, HeldWallKind) == null)
        {
            session.PlaceWall(ws.Q, ws.R, ws.Level, _wallRun.Value.Dir, _wallRun.Value.Length, HeldWallKind);
            _wallStart = null;
            _wallRun = null;
        }
    }

    /// <summary>
    /// Oak Floor (Miller, 0.2.3): a click boards the one piece of a tile under the mouse; press, hold and drag
    /// to another tile and the whole area between the two goes down on release. Right click calls a drag off.
    /// </summary>
    void UpdateFloorPlacing(GameSession session, bool flooring, PlayInput input, Point mouseView)
    {
        _floorEnd = null;
        _floorHover = null;
        if (!flooring || session.World == null || _renderer == null || session.MyState is not { Mode: PlayerMode.Walking }) { _floorStart = null; return; }
        bool mouseOn = !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null);
        if (input.RightHeld) _floorStart = null;
        if (_floorStart is not { } fs)
        {
            // The piece under the mouse, on the surface it points at.
            if (!mouseOn) return;
            if (_placeTarget is { } hp)
            {
                int level = ItemUse.BlockCell(session.World, hp).Level;
                _floorHover = (_renderer.FloorPieceAtLevel(mouseView.ToVector2(), level, ItemUse.ShapeOf(_floorItem)) is var at ? (at.Q, at.R, level, at.Piece) : default);
            }
            // Out over a void (Miller, 0.2.3): where the mouse points at no surface a floor could lie on, it is the piece
            // at the height of your feet, if that is next to something a floor can start from.
            // The same goes for a surface two or more levels down from your feet: that is a drop to bridge, not a floor to board.
            int feet = (int)MathF.Round(session.MyState.Value.Z);
            if (_floorHover is not { } on || on.Level <= feet - 2 || !ItemUse.FloorStart(session.World, on.Q, on.R, on.Level))
            {
                var air = _renderer.FloorPieceAtLevel(mouseView.ToVector2(), feet, ItemUse.ShapeOf(_floorItem));
                if (!ItemUse.FloorHeld(session.World, air.Q, air.R, feet) && ItemUse.FloorReach(session.World, air.Q, air.R, feet))
                    _floorHover = (air.Q, air.R, feet, air.Piece);
            }
            if (_floorHover is not { } hov) return;
            // Shift: the whole tile, every piece of it still bare, at one floor a piece (Miller, 0.4.1).
            var held = Keyboard.GetState();
            if (held.IsKeyDown(Keys.LeftShift) || held.IsKeyDown(Keys.RightShift) || _options.Sprint) _floorHover = hov with { Piece = ItemUse.WholeTile };
            if (input.ClickPressed) _floorStart = _floorHover;
            return;
        }
        // Held: the far corner is the tile under the mouse at the first one's height.
        var end = mouseOn ? _renderer.HexAtLevel(mouseView.ToVector2(), fs.Level) : (fs.Q, fs.R);
        bool dragged = end.Q != fs.Q || end.R != fs.R;
        if (input.ClickHeld) { if (dragged) _floorEnd = end; else _floorHover = fs; return; }
        // Let go: the area if it was dragged out to another tile, else the one piece that was clicked.
        _floorStart = null;
        var me = session.MyState.Value;
        if (!dragged)
        {
            if (ItemUse.FloorPieceProblem(session.World, me, session.MyInventory, fs.Q, fs.R, fs.Level, fs.Piece, _floorItem) == null)
                session.PlaceFloor(fs.Q, fs.R, fs.Level, fs.Q, fs.R, fs.Piece, _floorItem);
        }
        else if (ItemUse.FloorProblem(session.World, me, session.MyInventory, fs.Q, fs.R, fs.Level, end.Q, end.R, _floorItem) == null)
            session.PlaceFloor(fs.Q, fs.R, fs.Level, end.Q, end.R, item: _floorItem);
    }

    /// <summary>Laying a floor: the piece the button went down on (while it is held), the tile dragged out to, and the piece under the mouse.</summary>
    (int Q, int R, int Level, int Piece)? _floorStart;
    (int Q, int R)? _floorEnd;
    (int Q, int R, int Level, int Piece)? _floorHover;

    /// <summary>The world direction from the player to the mouse; zero when the mouse is right on them.</summary>
    Vector2 AimFromMouse(GameSession session, Point mouseView)
    {
        if (_renderer == null || session.MyState is not { } s) return Vector2.Zero;
        // Aim from about waist height, where the swing is drawn.
        var body = _renderer.WorldToView(Iso.ToScreen(s.X, s.Y) - new Vector2(0, s.Z * Art.LevelPx + 9));
        var screen = mouseView.ToVector2() - body;
        if (screen.LengthSquared() < 9f) return Vector2.Zero;
        var world = Iso.ScreenDirToWorld(screen);
        return world.LengthSquared() > 0.0001f ? Vector2.Normalize(world) : Vector2.Zero;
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
    bool _heraldNear;

    /// <summary>How near (world pixels across, levels up or down) the Herald has to be for E to talk to it.</summary>
    const float TalkReach = 44f, TalkLevels = 2.5f;

    static bool HeraldNear(IslandWorld world, in PlayerState s)
    {
        foreach (var m in world.Mobs.All)
            if (m is Herald h && (h.X - s.X) * (h.X - s.X) + (h.Y - s.Y) * (h.Y - s.Y) <= TalkReach * TalkReach && MathF.Abs(h.Z - s.Z) <= TalkLevels) return true;
        return false;
    }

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
    /// <summary>
    /// Swapping walls for another kind (Miller, 0.2.3: walls for windows and back): with a wall item in hand, a click
    /// on the face of a standing section of another kind replaces it; press, drag along the row and let go to replace
    /// every such section between. The top edge of a wall still starts a new wall up there. Returns whether the
    /// mouse is busy with a swap, so the ordinary two-pick placing leaves it alone.
    /// </summary>
    bool UpdateWallSwap(GameSession session, PlayInput input, Point mouseView)
    {
        _swap = null;
        _swap2 = null;
        if (_renderer == null || session.World is not { } world || session.MyState is not { Mode: PlayerMode.Walking } st || _wallStart != null) { _swapStart = null; return false; }
        bool mouseOn = !_ui!.MouseOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null);
        var kind = HeldWallKind;
        Pick? Section(Func<Pick, bool> ok)
        {
            if (!mouseOn) return null;
            // The wall has to be the front-most thing under the mouse, like any selection.
            if (FrontPick(world, st, mouseView, ok, true, false, false) is { } front) return front.Pick is { IsWall: true } ? front.Pick : null;
            bool was = _renderer.PickWalls;
            _renderer.PickWalls = true;
            var found = _renderer.PickFace(mouseView.ToVector2(), Nearby(st), ok);
            _renderer.PickWalls = was;
            return found;
        }
        if (_swapStart is { } ss)
        {
            if (input.RightHeld) { _swapStart = null; return true; }
            // The far end: a section of the same row under the mouse. Off the row, the last one pointed at stays.
            if (ss.Dir >= Hex.East)
            {
                // Due east-west (0.3.1) a row is east and west halves by turns: count halves from the start's centre, eastward.
                int Hop(Pick p) => (p.Q - ss.Q) / 2;
                int Index(int dir, int hop) => dir == Hex.East ? 2 * hop : 2 * hop - 1;
                bool InHalfRow(Pick p) => p.IsWall && p.WallDir >= Hex.East && p.Level == ss.Level && (p.Q - ss.Q) % 2 == 0 && p.R - ss.R == -Hop(p)
                    && Math.Abs(Index(p.WallDir, Hop(p)) - Index(ss.Dir, 0)) < ItemUse.MaxWallLength;
                int start = Index(ss.Dir, 0);
                if (Section(InHalfRow) is { } end) _swapReach = Index(end.WallDir, Hop(end)) - start;
                (_swap, _swap2) = HalfRuns(ss.Q, ss.R, ss.Level, Math.Min(start, start + _swapReach), Math.Max(start, start + _swapReach));
            }
            else
            {
                var (dq, dr) = Hex.Lines[ss.Dir];
                int Along(Pick p) => dq != 0 ? (p.Q - ss.Q) / dq : (p.R - ss.R) / dr;
                bool InRow(Pick p) => p.IsWall && p.WallDir == ss.Dir && p.Level == ss.Level && p.Q - ss.Q == Along(p) * dq && p.R - ss.R == Along(p) * dr
                    && Math.Abs(Along(p)) < ItemUse.MaxWallLength;
                if (Section(InRow) is { } end) _swapReach = Along(end);
                int lo = Math.Min(0, _swapReach), hi = Math.Max(0, _swapReach);
                _swap = (ss.Q + dq * lo, ss.R + dr * lo, ss.Level, ss.Dir, hi - lo + 1);
                _swap2 = null;
            }
            if (input.ClickHeld) return true;
            foreach (var part in new[] { _swap, _swap2 })
                if (part is { } run && ItemUse.WallSwapProblem(world, st, session.MyInventory, run.Q, run.R, run.Level, run.Dir, run.Length, kind) == null)
                    session.SwapWalls(run.Q, run.R, run.Level, run.Dir, run.Length, kind);
            _swapStart = null;
            _swap = null;
            _swap2 = null;
            return true;
        }
        // Pointing at a wall's top edge is for building on top of it, not for swapping it.
        if (_placeTarget is { IsTop: true, IsWall: false } t && !world.IsSolid(t.Q, t.R, t.Level) && world.Edits.BlockAt(t.Q, t.R, t.Level) == BlockKind.None
            && world.Edits.WallTouches(t.Q, t.R, t.Level)) return false;
        if (Section(p => p.IsWall && ItemUse.InReach(world, st, p) && ItemUse.WallSwappable(world, p.Q, p.R, p.Level, p.WallDir, kind)) is not { } sec) return false;
        _swap = (sec.Q, sec.R, sec.Level, sec.WallDir, 1);
        _swap2 = null;
        if (input.ClickPressed) { _swapStart = (sec.Q, sec.R, sec.WallDir, sec.Level); _swapReach = 0; }
        return true;
    }

    /// <summary>What the hatchet was aimed at when the button went down, and whether this press has done its one thing.</summary>
    Pick? _axeAim;
    bool _axeSpent;

    /// <summary>The Oak Wall Stairs a hatchet is pointing at.</summary>
    WallStair? _stairsTarget;

    /// <summary>The floor piece a hatchet would take up.</summary>
    (int Q, int R, int Level, int Piece)? _floorTake;

    /// <summary>Swapping walls: the section the button went down on, how many sections along the row the mouse has gone, and the run it would swap.</summary>
    (int Q, int R, int Dir, int Level)? _swapStart;
    int _swapReach;
    (int Q, int R, int Level, int Dir, int Length)? _swap;
    /// <summary>Due east-west a dragged row can start and end between hexes: then it takes a second run (0.3.1).</summary>
    (int Q, int R, int Level, int Dir, int Length)? _swap2;

    /// <summary>
    /// The halves lo to hi of an east-west row, counted eastward from the centre of (q, r) (half 2k runs east from the centre
    /// k hops east, half 2k - 1 west from it), as runs out from a hex's centre: one, or two when the row starts and ends between hexes.
    /// </summary>
    public static ((int Q, int R, int Level, int Dir, int Length)? A, (int Q, int R, int Level, int Dir, int Length)? B) HalfRuns(int q, int r, int level, int lo, int hi)
    {
        int n = hi - lo + 1;
        (int, int, int, int, int) At(int hop, int dir, int length) => (q + 2 * hop, r - hop, level, dir, length);
        int Floor2(int x) => (int)Math.Floor(x / 2.0);
        if (lo % 2 == 0) return (At(Floor2(lo), Hex.East, n), null);
        if (hi % 2 != 0) return (At(Floor2(hi + 1), Hex.West, n), null);
        return (At(Floor2(hi), Hex.West, n - 1), At(Floor2(hi), Hex.East, 1));
    }
    /// <summary>Building a wall: the cell picked first, and where the mouse would run it to.</summary>
    (int Q, int R, int Level)? _wallStart;
    (int Dir, int Length)? _wallRun;
    string _wallNote = "";

    /// <summary>
    /// The straight run from hex a that best matches pointing at hex b: the nearest in angle of the wall lines
    /// (the six hex directions, and due east and west, 0.3), and how many steps along it. Null for the same hex.
    /// </summary>
    internal static (int Dir, int Length)? SnapLine(int aq, int ar, int bq, int br, int lines = 8)
    {
        if (aq == bq && ar == br) return null;
        var (bx, by) = Hex.Center(bq, br);
        return SnapLineTo(aq, ar, bx, by, lines);
    }

    /// <summary>The same, toward a world point; with <paramref name="only"/>, along that line whatever the angle.</summary>
    internal static (int Dir, int Length)? SnapLineTo(int aq, int ar, float bx, float by, int lines = 8, int only = -1)
    {
        var (ax, ay) = Hex.Center(aq, ar);
        float vx = bx - ax, vy = by - ay, vlen = MathF.Sqrt(vx * vx + vy * vy);
        if (vlen < 0.5f) return null;
        int best = 0;
        float bestCos = float.MinValue, steps = 0;
        for (int i = 0; i < lines; i++)
        {
            if (only >= 0 && i != only) continue;
            var (nx, ny) = Hex.Center(Hex.Lines[i].Dq, Hex.Lines[i].Dr);
            float dot = vx * nx + vy * ny, nn = nx * nx + ny * ny;
            float cos = dot / (vlen * MathF.Sqrt(nn));
            if (cos > bestCos + 0.0001f) { bestCos = cos; best = i; steps = dot / nn; }
        }
        // Due east or west a section is a half step (0.3.1): two to the hex two columns over.
        if (best >= Hex.East) steps *= 2;
        return (best, Math.Clamp((int)MathF.Round(steps), 1, s_wallCap));
    }

    /// <summary>Is a platform's space under the mouse in front of what the mouse would pick otherwise? Nearer the camera, or higher in the same row.</summary>
    static bool SpaceInFront(Pick space, Pick other)
    {
        if (space.Q == other.Q && space.R == other.R) return true;
        int hs = Iso.HalfRowOf(space.Q, space.R), ho = Iso.HalfRowOf(other.Q, other.R);
        return hs > ho || hs == ho && space.Level >= other.Level;
    }

    /// <summary>Shift (or the --sprint test aid) held with a torch kind in hand: aim at the back face.</summary>
    bool TorchFlip(ItemId item)
    {
        if (_options.Bot != null && _options.FakeMouse == null || !ItemCatalog.Exists(item) || !(ItemCatalog.Get(item).Places.IsTorch() || ItemCatalog.Get(item).Places.IsLadder())) return false;
        var keys = Keyboard.GetState();
        return keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift) || _options.Sprint;
    }

    /// <summary>The face under the mouse, among those within reach.</summary>
    Pick? HoveredFace(Point mouseView)
    {
        if (_renderer == null || _session?.World is not { } world || _session.MyState is not { Mode: PlayerMode.Walking } s) return null;
        // Ground between you and the camera is see-through and the mouse goes past it; Shift picks it instead.
        var keys = Keyboard.GetState();
        bool shift = keys.IsKeyDown(Keys.LeftShift) || keys.IsKeyDown(Keys.RightShift) || _options.Sprint;
        // Underground you can only pick what you could see from where you stand: nothing through solid rock.
        bool sightOnly = _renderer.Underground;
        const float Eye = UndergroundView.EyeHeight;
        // A pickaxe takes Stone Walls back and nothing else that stands as a wall: the rest it looks straight past.
        bool pickaxe = ItemCatalog.ToolOf(_inHand) == ToolKind.Pickaxe;
        bool Ok(Pick p) => ItemUse.InReach(world, s, p) && (!world.IsCanvas || p.Level <= _layer) && !(pickaxe && p.IsWall && !world.Edits.WallKindAt(p.Q, p.R, p.WallDir, p.Level).IsStone()) && (!sightOnly || p.IsWall
            || (world.GroundAt(p.Q, p.R, p.Level) ? _renderer.InSight(p.Q, p.R, p.Level) : world.CanSeeCell(s.X, s.Y, s.Z + Eye, p.Q, p.R, p.Level)));
        _treeTarget = null;
        bool axe = ItemCatalog.ToolOf(_inHand) == ToolKind.Axe;
        _ghostUnderMouse = !shift && _renderer.PickFace(mouseView.ToVector2(), Nearby(s), Ok, true) is { IsWall: false } g
            && _renderer.IsGhost(g.Q, g.R, g.Level);
        // What is selected is the front-most thing drawn under the mouse (Miller, 0.2.3). Before a frame has been drawn,
        // or over open sky, the faces are worked out from the layout alone, as before.
        _frontKnown = false;
        _frontDoor = null;
        _frontStairs = null;
        // Underground (0.4) Shift picks among every block in sight, the ones cut away between you and the camera too:
        // the front-most under the mouse. It then shows at half strength (WorldRenderer.DrawTile).
        if (sightOnly && shift) return _renderer.PickFace(mouseView.ToVector2(), Nearby(s), Ok, true);
        if (FrontPick(world, s, mouseView, Ok, _renderer.PickWalls, axe, shift) is { } front)
        {
            _frontKnown = true;
            _frontDoor = front.Door;
            _frontStairs = front.Stairs;
            if (front.Tree is { } aimedTree) { _treeTarget = aimedTree; _ghostUnderMouse = false; }
            return front.Pick;
        }
        if (sightOnly) return null;   // nothing drawn there: what is out of sight takes Shift
        var pick = _renderer.PickFace(mouseView.ToVector2(), Nearby(s), Ok, shift);
        // With an axe out, a tree under the mouse is what's selected (unless a block or wall the axe takes is).
        bool onBlock = pick is { } pk && (pk.IsWall || world.Edits.BlockAt(pk.Q, pk.R, pk.Level) != BlockKind.None);
        if (axe && !onBlock && _renderer.PickTree(mouseView.ToVector2(), Nearby(s)) is { } tree)
        {
            var under = new Pick(tree.Q, tree.R, world.NaturalHeight(tree.Q, tree.R) - 1);
            if (Ok(under)) { _treeTarget = tree; _ghostUnderMouse = false; return under; }
        }
        return pick;
    }

    /// <summary>Was the last selection found from what was drawn (so a door or stairs in front is known too)?</summary>
    bool _frontKnown;
    Door? _frontDoor;
    WallStair? _frontStairs;

    /// <summary>
    /// The selection from what was actually drawn under the mouse, front-most first: the first thing the held item
    /// can select is it, and a thing in front that it cannot select hides what is behind it, unless that thing is
    /// drawn see-through (then the mouse goes on through it; Shift selects see-through ground). Null when nothing
    /// pickable is drawn there at all, or no frame has been drawn yet.
    /// </summary>
    (Pick? Pick, (int Q, int R)? Tree, Door? Door, WallStair? Stairs)? FrontPick(IslandWorld world, PlayerState s, Point mouseView, Func<Pick, bool> ok, bool pickWalls, bool axe, bool shift)
    {
        // A log, beam or pillar standing between you and the camera does not stop the mouse: what is behind it is
        // selected (Miller, 0.2.4). The block itself is selected with Shift, or when nothing behind it can be.
        _wentThrough = false;
        var found = FrontPickFrom(world, s, mouseView, ok, pickWalls, axe, shift, through: !shift);
        if (_wentThrough && found is not ({ Pick: not null } or { Tree: not null } or { Door: not null } or { Stairs: not null }))
            found = FrontPickFrom(world, s, mouseView, ok, pickWalls, axe, shift, through: false);
        return found;
    }

    bool _wentThrough;

    /// <summary>Is the item in hand the tool that takes back the block built in this cell (a hatchet for wood, a pickaxe for stone)?</summary>
    bool HeldToolTakes(IslandWorld world, int q, int r, int level) =>
        _inHand != ItemId.None && ItemCatalog.Get(_inHand) is ToolItem tool && ItemUse.TakesPlaced(world, new Pick(q, r, level), tool.TakesBack);

    (Pick? Pick, (int Q, int R)? Tree, Door? Door, WallStair? Stairs)? FrontPickFrom(IslandWorld world, PlayerState s, Point mouseView, Func<Pick, bool> ok, bool pickWalls, bool axe, bool shift, bool through)
    {
        if (_renderer == null || !_renderer.HasDrawn) return null;
        var things = _renderer.ThingsAt(mouseView.ToVector2());
        bool any = false;
        foreach (var (tag, faint) in things)
        {
            switch (tag.Kind)
            {
                case Seen.Tree:
                {
                    if (!axe) continue;   // only a hatchet has business with a tree; anything else points past it
                    any = true;
                    var under = new Pick(tag.Q, tag.R, world.NaturalHeight(tag.Q, tag.R) - 1);
                    if (ok(under)) return (under, (tag.Q, tag.R), null, null);
                    if (faint) continue;
                    return (null, null, null, null);
                }
                case Seen.Door:
                {
                    any = true;
                    if (_renderer.DoorOf(tag) is { } door && ItemUse.CanReachDoor(s, door, world.PlaceRange)) return (null, null, door, null);
                    if (faint) continue;
                    return (null, null, null, null);
                }
                case Seen.Stairs:
                {
                    any = true;
                    var onWall = new Pick(tag.Q, tag.R, tag.Level, (sbyte)(Pick.WallSide + tag.Side));
                    if (_renderer.StairsOf(tag) is { } flight && ItemUse.InReach(world, s, onWall))
                    {
                        if (axe) return (onWall, null, null, flight);
                        if (pickWalls && ok(onWall)) return (onWall, null, null, null);
                    }
                    if (faint) continue;
                    return (null, null, null, null);
                }
            }
            // (Not with the tool that takes that block back in hand: a hatchet over a beam means the beam, whatever
            // lies loose on the ground behind it. Miller, 0.4.4: a stack of beams among tall grass could not be chopped.)
            if (through && tag.Kind == Seen.Block && _renderer.StandsBeforeViewer(tag) && !HeldToolTakes(world, tag.Q, tag.R, tag.Level)) { _wentThrough = true; continue; }
            any = true;
            if (faint && !shift && tag.Kind is Seen.GroundTop or Seen.GroundSide) continue;   // see-through ground: Shift picks it
            bool Fits(Pick p) => tag.Kind switch
            {
                Seen.GroundTop or Seen.GroundSide or Seen.Block => !p.IsWall && p.Q == tag.Q && p.R == tag.R && p.Level == tag.Level,
                Seen.Boards => !p.IsWall && p.IsTop && ItemUse.BlockCell(world, p) == (tag.Q, tag.R, tag.Level),
                Seen.Wall => p.IsWall ? p.Q == tag.Q && p.R == tag.R && p.WallDir == tag.Side && p.Level == tag.Level
                    : p.IsTop && p.Level == tag.Level && (p.Q == tag.Q && p.R == tag.R || tag.Side < Hex.East && p.Q == tag.Q + Hex.Lines[tag.Side].Dq && p.R == tag.R + Hex.Lines[tag.Side].Dr),
                _ => false,
            };
            bool was = _renderer.PickWalls;
            _renderer.PickWalls = pickWalls;
            var pick = _renderer.PickFace(mouseView.ToVector2(), Nearby(s), p => Fits(p) && ok(p), true);
            _renderer.PickWalls = was;
            if (pick != null) return (pick, null, null, null);
            // The picture reaches a little past the face's outline here and there: the thing is still the thing.
            Pick? plain = tag.Kind switch
            {
                Seen.GroundTop => new Pick(tag.Q, tag.R, tag.Level),
                Seen.GroundSide => new Pick(tag.Q, tag.R, tag.Level, (sbyte)tag.Side),
                Seen.Block => world.Edits.BlockAt(tag.Q, tag.R, tag.Level) == BlockKind.None && world.Edits.FloorAt(tag.Q, tag.R, tag.Level) ? new Pick(tag.Q, tag.R, tag.Level, Pick.Floor) : new Pick(tag.Q, tag.R, tag.Level),
                Seen.Boards => world.Edits.FloorAt(tag.Q, tag.R, tag.Level) ? new Pick(tag.Q, tag.R, tag.Level, Pick.Floor) : new Pick(tag.Q, tag.R, tag.Level - 1),
                Seen.Wall when pickWalls => Pick.Wall(tag.Q, tag.R, tag.Level, tag.Side),
                _ => null,
            };
            if (plain is { } pp && ok(pp)) return (pp, null, null, null);
            if (faint) continue;
            return (null, null, null, null);   // something you can't select is in front: nothing behind it is selected
        }
        return any ? (null, null, null, null) : null;
    }

    /// <summary>The tree under the mouse while an axe is held; the selection is then the ground it stands on.</summary>
    (int Q, int R)? _treeTarget;

    /// <summary>The mouse is over a see-through block that Shift would pick.</summary>
    bool _ghostUnderMouse;

    /// <summary>Hexes within PlaceRange steps of the player (sky ones too: blocks can hang out there).</summary>
    System.Collections.Generic.IEnumerable<(int Q, int R)> Nearby(PlayerState s)
    {
        // On a Creator Canvas: the whole canvas, and a little of the sky round it.
        if (_session?.World is { IsCanvas: true } canvasWorld) return canvasWorld.CanvasHexes(4);
        return NearbyHexes(s);
    }

    static System.Collections.Generic.IEnumerable<(int Q, int R)> NearbyHexes(PlayerState s)
    {
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        int n = SimConfig.PlaceRange;
        for (int r = pr - n; r <= pr + n; r++)
            for (int q = pq - n; q <= pq + n; q++)
                if (Hex.Distance(q, r, pq, pr) <= n) yield return (q, r);
    }

    bool WouldActHere(ItemId item, Pick p) =>
        _session?.World is { } w && _session.MyState is { } s && _session.MyInventory.Has(item)
        && (!w.IsCanvas || !ItemCatalog.Get(item).IsPlaceable || ItemUse.BlockCell(w, p).Level <= _layer)   // nothing put where the layer selector hides it
        && ItemUse.WouldActAt(w, item, s, p, _session.AllPlayers());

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
        // Two keys at once walk along a hex axis (Miller, 0.3): straight at the north-east, south-east,
        // south-west or north-west neighbour, 30 degrees off level in the world, not 45.
        if (v.X != 0 && v.Y != 0) v = Iso.HexDiagonal(v.X, v.Y);
        var stick = pad.ThumbSticks.Left;
        if (stick.LengthSquared() > 0.04f) v += new Vector2(stick.X, -stick.Y);
        return v.LengthSquared() > 1f ? Vector2.Normalize(v) : v;
    }
}
