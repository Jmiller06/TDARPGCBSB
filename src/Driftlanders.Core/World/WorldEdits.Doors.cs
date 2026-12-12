using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>
/// An Oak Door (Miller, 0.2.3): hung on one wall section, hex centre to neighbour centre, two
/// levels tall. It turns on a hinge at one end, a quarter turn to either side.
/// </summary>
/// <param name="Q">The section's home hex (see <see cref="WorldEdits.WallHome"/>).</param>
/// <param name="Dir">Toward the neighbour, 0 to 2.</param>
/// <param name="Level">Its foot: it stands Level to Level + 2.</param>
/// <param name="HingeFar">Hinged at the neighbour's end, not the home hex's.</param>
/// <param name="Swing">0 shut; +1 or -1 open a quarter turn to one side or the other (see <see cref="Panel"/>).</param>
public readonly record struct Door(int Q, int R, byte Dir, int Level, bool HingeFar, sbyte Swing)
{
    /// <summary>Levels a door stands.</summary>
    public const int Height = 2;

    public bool IsOpen => Swing != 0;

    /// <summary>The ends of the section, home end first, in world pixels.</summary>
    public ((float X, float Y) A, (float X, float Y) B) Ends
    {
        get
        {
            var a = Hex.Center(Q, R);
            var b = Hex.Center(Q + Hex.Neighbors[Dir].Dq, R + Hex.Neighbors[Dir].Dr);
            return (a, b);
        }
    }

    /// <summary>Where it turns.</summary>
    public (float X, float Y) Hinge => HingeFar ? Ends.B : Ends.A;

    /// <summary>
    /// The door's leaf as a line from its hinge to its free edge, in world pixels, turned
    /// <paramref name="swing"/> of a quarter turn (-1 to 1; 0 is shut, in the section's line).
    /// Turning +1 brings it to the side <see cref="SideOf"/> calls positive.
    /// </summary>
    public (float HX, float HY, float FX, float FY) Panel(float swing)
    {
        var (a, b) = Ends;
        var (h, f) = HingeFar ? (b, a) : (a, b);
        float vx = f.X - h.X, vy = f.Y - h.Y;
        float t = swing * MathF.PI / 2, c = MathF.Cos(t), s = MathF.Sin(t);
        return (h.X, h.Y, h.X + vx * c - vy * s, h.Y + vx * s + vy * c);
    }

    /// <summary>The leaf as it stands now.</summary>
    public (float HX, float HY, float FX, float FY) Leaf => Panel(Swing);

    /// <summary>Which side of the shut door's line a point is on: +1 or -1 (the side it opens to with Swing of the same sign).</summary>
    public int SideOf(float px, float py)
    {
        var (hx, hy, fx, fy) = Panel(0);
        // Turning the leaf a quarter turn by +1 moves its free edge to (-vy, vx) from the hinge.
        float vx = fx - hx, vy = fy - hy;
        float along = -vy * (px - hx) + vx * (py - hy);
        return along >= 0 ? 1 : -1;
    }

    /// <summary>Does it fill this level?</summary>
    public bool Fills(int level) => level >= Level && level < Level + Height;

    public byte PlaceData => (byte)(Dir | (HingeFar ? 4 : 0));
    public byte SwingData => (byte)(Dir | ((Swing + 1) << 3));
}

public sealed partial class WorldEdits
{
    readonly List<Door> _doors = new();

    /// <summary>Every door in the world. There are few, so callers just look through them.</summary>
    public IReadOnlyList<Door> Doors => _doors;

    /// <summary>The door on the section from (q, r) toward neighbour dir (0 to 5) that fills this level, if any.</summary>
    public Door? DoorAt(int q, int r, int dir, int level)
    {
        var (hx, hy, hd) = WallHome(q, r, dir);
        foreach (var d in _doors)
            if (d.Q == hx && d.R == hy && d.Dir == hd && d.Fills(level)) return d;
        return null;
    }

    /// <summary>Is a door hung in hex (q, r), at one end of its section, filling this level?</summary>
    public bool DoorEndAt(int q, int r, int level)
    {
        foreach (var d in _doors)
        {
            if (!d.Fills(level)) continue;
            if (d.Q == q && d.R == r) return true;
            if (d.Q + Hex.Neighbors[d.Dir].Dq == q && d.R + Hex.Neighbors[d.Dir].Dr == r) return true;
        }
        return false;
    }

    int FindDoor(int q, int r, int dir, int level)
    {
        for (int i = 0; i < _doors.Count; i++)
            if (_doors[i].Q == q && _doors[i].R == r && _doors[i].Dir == dir && _doors[i].Level == level) return i;
        return -1;
    }

    bool ApplyDoor(EditOp op)
    {
        int dir = op.Data & 3;
        if (dir > 2) return false;
        int i = FindDoor(op.Q, op.R, dir, op.Level);
        switch (op.Kind)
        {
            case EditKind.PlaceDoor:
                if (i >= 0) return false;
                // Never two doors in the same place.
                for (int lv = op.Level - Door.Height + 1; lv < op.Level + Door.Height; lv++)
                    if (FindDoor(op.Q, op.R, dir, lv) >= 0) return false;
                _doors.Add(new Door(op.Q, op.R, (byte)dir, op.Level, (op.Data & 4) != 0, 0));
                return true;
            case EditKind.RemoveDoor:
                if (i < 0) return false;
                _doors.RemoveAt(i);
                return true;
            case EditKind.SetDoor:
            {
                if (i < 0) return false;
                int swing = Math.Clamp((op.Data >> 3) - 1, -1, 1);
                if (_doors[i].Swing == swing) return false;
                _doors[i] = _doors[i] with { Swing = (sbyte)swing };
                return true;
            }
        }
        return false;
    }

    void DoorOps(List<EditOp> ops)
    {
        foreach (var d in _doors)
        {
            ops.Add(new EditOp(EditKind.PlaceDoor, d.Q, d.R, Data: d.PlaceData, Level: d.Level));
            if (d.IsOpen) ops.Add(new EditOp(EditKind.SetDoor, d.Q, d.R, Data: d.SwingData, Level: d.Level));
        }
    }
}
