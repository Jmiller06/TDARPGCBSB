using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>
/// The preview under the mouse (Miller, 0.5.2: with a placeable selected, moving the mouse in the world always shows it).
/// Where it can go it shows in its usual colours; anywhere else, out of reach and over open sky too, in red.
/// </summary>
public sealed partial class DriftGame
{
    /// <summary>With something placeable in hand: the face it is previewed on. The selection, or what the mouse is over when nothing there can be selected.</summary>
    Pick? _pointTarget;
    Point _pointMouse;

    /// <summary>Whatever is drawn under the mouse, in reach or not, as a face to put something on; over open sky, the hex there at the height of your feet.</summary>
    Pick? PointedAt(GameSession session, Point mouseView)
    {
        if (_renderer == null || session.World is not { } world || session.MyState is not { Mode: PlayerMode.Walking } s) return null;
        if (_renderer.HasDrawn)
            foreach (var (tag, faint) in _renderer.ThingsAt(mouseView.ToVector2()))
            {
                if (faint) continue;
                switch (tag.Kind)
                {
                    case Seen.GroundTop: case Seen.Block: return new Pick(tag.Q, tag.R, tag.Level);
                    case Seen.GroundSide: return new Pick(tag.Q, tag.R, tag.Level, (sbyte)tag.Side);
                    // These stand in a cell: the piece shows in that cell.
                    case Seen.Boards: case Seen.Wall: case Seen.Door: case Seen.Stairs: return new Pick(tag.Q, tag.R, tag.Level - 1);
                }
            }
        int feet = (int)MathF.Round(s.Z);
        var (q, r) = _renderer.HexAtLevel(mouseView.ToVector2(), feet);
        return new Pick(q, r, feet - 1);
    }

    /// <summary>Hands the renderer the block, ground or seed in hand and where to show it. Walls, doors, floors and wall stairs have previews of their own.</summary>
    void ShowHeldPiece(IslandWorld world, GameSession session)
    {
        View.GhostAt = null;
        View.GhostSeed = null;
        View.GhostCells = null;
        if (_pointTarget is not { } at || ItemCatalog.Find(_inHand) is not { IsPlaceable: true } held || !session.MyInventory.Has(_inHand)
            || session.MyState is not { Mode: PlayerMode.Walking }) return;
        if (_drag is { } drag)
        {
            var white = Color.White;
            var red = new Color(255, 110, 110);
            var kind = held.Places.IsPlatform() ? held.Places.AsPlatform(drag.High) : held.Places;
            View.GhostCells = (_dragCells.Count > 0 ? _dragCells : new() { (drag.Q, drag.R, drag.Level) }, kind, _dragProblem == null ? white : red);
            return;
        }
        bool seed = held is SeedItem;
        if (!seed && held.Places == BlockKind.None && held.Fills == TileKind.Sky) return;
        if (seed) View.GhostSeed = _art.Icons.GetValueOrDefault(_inHand);
        View.GhostAt = (at, _placeTarget != null && WouldActHere(_inHand, at));
    }

    /// <summary>The way the last wall ran if it will do, else the first of the eight wall lines that does; null if none.</summary>
    int? FirstWay(Func<int, bool> fits)
    {
        for (int i = 0; i < Hex.Lines.Length; i++)
            if (fits((_wallDir + i) % Hex.Lines.Length)) return (_wallDir + i) % Hex.Lines.Length;
        return null;
    }

    /// <summary>With a floor in hand and nowhere under the mouse to lay it: the piece the mouse is over all the same.</summary>
    (int Q, int R, int Level, int Piece)? FloorAtMouse(IslandWorld world)
    {
        if (_renderer == null || _floorStart != null || _pointTarget is not { } at) return null;
        int level = ItemUse.BlockCell(world, at).Level;
        var (q, r, piece) = _renderer.FloorPieceAtLevel(_pointMouse.ToVector2(), level, ItemUse.ShapeOf(_floorItem));
        return (q, r, level, piece);
    }
}
