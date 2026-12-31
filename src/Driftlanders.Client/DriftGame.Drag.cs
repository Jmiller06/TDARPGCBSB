using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// Click and drag placing (Miller, 0.5.2): press the right button, drag and let go. Platforms and ground fill the area
/// between the two tiles, as floors do; core blocks stand in a pillar as tall as the mouse is dragged. A click without
/// a drag puts one down when the button comes up. A left click calls it off.
/// </summary>
public sealed partial class DriftGame
{
    /// <param name="From">The face that was clicked: a plain click goes there.</param>
    /// <param name="High">A platform in the top quarter of its space.</param>
    /// <param name="GrabX">Where the button went down, as a point of the world at the drag's level.</param>
    readonly record struct Drag(ItemId Item, Pick From, int Q, int R, int Level, bool High, float GrabX, float GrabY);

    Drag? _drag;
    /// <summary>What the drag would put down now, and why it can't if so.</summary>
    List<(int Q, int R, int Level)> _dragCells = new();
    string? _dragProblem;
    /// <summary>What the cells were last worked out for: a big area is not worked out again every frame.</summary>
    (Drag, int, int, int, int, float, float, float) _dragFor;

    /// <summary>Follows a drag. True while this item is one that is dragged, so that a press alone puts nothing down.</summary>
    bool UpdateDragPlacing(GameSession session, ItemId item, PlayInput input, Point mouseView, bool pillaring)
    {
        // (Ctrl in the air puts blocks under your feet while the button is held: that is no drag.)
        if (pillaring || _renderer == null || session.World is not { } world || session.MyState is not { Mode: PlayerMode.Walking } me
            || ItemCatalog.Find(item) is not { Drags: not DragShape.None } def || !session.MyInventory.Has(item)) { _drag = null; return false; }
        if (input.RightHeld || _drag is { } was && was.Item != item) { _drag = null; return true; }
        if (_drag is not { } drag)
        {
            if (!input.ClickPressed || _placeTarget is not { } from || !WouldActHere(item, from)) return true;
            var (q, r, level) = def.Fills != TileKind.Sky ? from.PlaceCell : ItemUse.BlockCell(world, from);
            bool high = false;
            if (def.Places.IsPlatform() && ItemUse.PlatformCell(world, from) is { } deck) (q, r, level, high) = deck;
            var (gx, gy) = _renderer.WorldAtLevel(mouseView.ToVector2(), level);
            _drag = drag = new Drag(item, from, q, r, level, high, gx, gy);
        }

        // The far end: the tile under the mouse at the first one's height, or for a pillar a level for each block's height dragged.
        var (bq, br, top) = (drag.Q, drag.R, drag.Level);
        bool mouseOn = !_ui!.MouseOverUi(mouseView) && !CanvasOverUi(mouseView) && (_options.Bot == null && IsActive || _options.FakeMouse != null);
        var (mx, my) = _renderer.WorldAtLevel(mouseView.ToVector2(), drag.Level);
        if (mouseOn && def.Drags == DragShape.Area)
        {
            // Clicked on the side of something, the mouse is not over the tile it goes in: then it counts from that tile's middle.
            if (Hex.FromPixel(drag.GrabX, drag.GrabY) != (drag.Q, drag.R))
            {
                var (cx, cy) = Hex.Center(drag.Q, drag.R);
                (mx, my) = (cx + mx - drag.GrabX, cy + my - drag.GrabY);
            }
            (bq, br) = Hex.FromPixel(mx, my);
        }
        else if (mouseOn)
        {
            float up = Iso.ToScreen(0, drag.GrabY - my).Y;
            top = Math.Clamp(drag.Level + (int)MathF.Round(up / Art.LevelPx), IslandWorld.MinLevel, world.IsCanvas ? Math.Clamp(_layer, drag.Level, IslandWorld.MaxLevel - 1) : IslandWorld.MaxLevel - 1);
        }
        bool dragged = (bq, br, top) != (drag.Q, drag.R, drag.Level);
        _dragProblem = ItemUse.DragProblem(world, me, session.MyInventory, item, 1, drag.Q, drag.R, drag.Level, bq, br);
        if (!dragged || _dragProblem != null) { _dragCells = new() { (drag.Q, drag.R, drag.Level) }; _dragFor = default; }
        else if ((drag, bq, br, top, world.Edits.Version, me.X, me.Y, me.Z) is var now && _dragFor != now)
        {
            _dragFor = now;
            _dragCells = ItemUse.DragCells(world, me, item, drag.High, drag.Q, drag.R, drag.Level, bq, br, top, session.AllPlayers());
        }
        _dragProblem ??= dragged ? ItemUse.DragProblem(world, me, session.MyInventory, item, _dragCells.Count, drag.Q, drag.R, drag.Level, bq, br)
            : WouldActHere(item, drag.From) ? null : "It doesn't fit there.";
        if (input.ClickHeld) return true;

        _drag = null;
        if (_dragProblem != null) return true;
        if (dragged) session.PlaceDrag(item, drag.High, drag.Q, drag.R, drag.Level, bq, br, top);
        else session.UseItemAt(item, drag.From);
        return true;
    }
}
