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

/// <summary>While playing: what the mouse is on. The face, tree, door or stairs in front, and whether the item in hand would act there.</summary>
public sealed partial class DriftGame
{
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
        if (_session?.World is { IsCanvas: true } canvasWorld)
        {
            // (Of a big dungeon area, only what is on screen: the mouse is never anywhere else.)
            if (_editArea == null || _renderer == null) return canvasWorld.CanvasHexes(4);
            var renderer = _renderer;
            return canvasWorld.CanvasHexes(4).Where(h =>
            {
                var v = renderer.WorldToView(Iso.HexCenter(h.Q, h.R));
                return v.X > -80 && v.X < WorldRenderer.ViewW + 80 && v.Y > -80 && v.Y < WorldRenderer.ViewH + 260;
            });
        }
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
        _session?.World is { IsDungeon: false } w && _session.MyState is { } s && _session.MyInventory.Has(item)   // nothing is dug or built in a dungeon (0.5.1)
        && (!w.IsCanvas || !ItemCatalog.Get(item).IsPlaceable || ItemUse.BlockCell(w, p).Level <= _layer)   // nothing put where the layer selector hides it
        && ItemUse.WouldActAt(w, item, s, p, _session.AllPlayers());
}
