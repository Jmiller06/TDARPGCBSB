using System;
using System.Collections.Generic;

namespace Driftlanders.Core.World;

/// <summary>What a door is. Values are saved and sent over the network: only append.</summary>
public enum DoorKind : byte
{
    OakDoor = 0,
    /// <summary>One level high, in two halves hinged at either end that part in the middle (Miller, 0.2.3).</summary>
    OakFenceGate = 1,
    /// <summary>Maple and Pine (Miller, 0.4.4). Odd numbers are gates; the wood is the number halved.</summary>
    MapleDoor = 2, MapleFenceGate = 3, PineDoor = 4, PineFenceGate = 5,
}

public static class DoorKindExtensions
{
    public const DoorKind Last = DoorKind.PineFenceGate;
    public static bool IsGate(this DoorKind kind) => ((int)kind & 1) != 0;
    public static Wood Wood(this DoorKind kind) => (Wood)Math.Min((int)kind >> 1, 2);
}

/// <summary>
/// An Oak Door (Miller, 0.2.3): hung on one wall section, hex centre to neighbour centre, two
/// levels tall. It turns on a hinge at one end, a quarter turn to either side.
/// </summary>
/// <param name="Q">The section's home hex (see <see cref="WorldEdits.WallHome"/>).</param>
/// <param name="Dir">Its home line: toward the neighbour, 0 to 2, or <see cref="Hex.East"/> or <see cref="Hex.West"/> (0.3.1), on a half section.</param>
/// <param name="Level">Its foot: it stands Level to Level + 2.</param>
/// <param name="HingeFar">Hinged at the neighbour's end, not the home hex's.</param>
/// <param name="Swing">0 shut; +1 or -1 open a quarter turn to one side or the other (see <see cref="Panel"/>).</param>
public readonly record struct Door(int Q, int R, byte Dir, int Level, bool HingeFar, sbyte Swing, DoorKind Kind = DoorKind.OakDoor)
{
    /// <summary>Levels an Oak Door stands.</summary>
    public const int Height = 2;

    /// <summary>Levels this one stands: a gate is one high.</summary>
    public int Tall => Kind.IsGate() ? 1 : Height;

    public bool IsGate => Kind.IsGate();


    /// <summary>
    /// Its leaves, each a line from its hinge to its free edge, turned <paramref name="swing"/> of a
    /// quarter turn: a door's one leaf, or a gate's two halves, hinged at either end and meeting in
    /// the middle. Both turn toward the same side.
    /// </summary>
    public IEnumerable<(float HX, float HY, float FX, float FY)> Leaves(float swing)
    {
        if (!IsGate) { yield return Panel(swing); yield break; }
        // From the hinge end, as Panel and SideOf measure, so +1 is the same side for a gate as for a door.
        var (a, b) = HingeFar ? (Ends.B, Ends.A) : Ends;
        float mx = (a.X + b.X) / 2, my = (a.Y + b.Y) / 2;
        yield return Turn(a, mx, my, swing);
        // The far half points the other way along the line, so it turns the other way to swing to the same side.
        yield return Turn(b, mx, my, -swing);
    }

    /// <summary>The leaves as they stand now.</summary>
    public IEnumerable<(float HX, float HY, float FX, float FY)> LeavesNow => Leaves(Swing);

    static (float, float, float, float) Turn((float X, float Y) h, float fx, float fy, float swing)
    {
        float vx = fx - h.X, vy = fy - h.Y;
        float t = swing * MathF.PI / 2, c = MathF.Cos(t), s = MathF.Sin(t);
        return (h.X, h.Y, h.X + vx * c - vy * s, h.Y + vx * s + vy * c);
    }

    public bool IsOpen => Swing != 0;

    /// <summary>The ends of the section, home end first, in world pixels.</summary>
    public ((float X, float Y) A, (float X, float Y) B) Ends
    {
        get
        {
            var a = Hex.Center(Q, R);
            var b = Hex.LineEnd(Q, R, Dir);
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
    public bool Fills(int level) => level >= Level && level < Level + Tall;

    // The line goes in the low two bits as a wall's does, 3 for due east or west (0.3.1); west sets bit 3,
    // or bit 5 when bits 3 and 4 hold the swing.
    bool West => Dir == Hex.West;
    public byte PlaceData => (byte)(LineData | (HingeFar ? 4 : 0) | (int)Kind << 5);
    public byte SwingData => (byte)((WorldEdits.WallData(Dir) & 3) | ((Swing + 1) << 3) | (West ? 0x20 : 0));
    public byte LineData => (byte)((WorldEdits.WallData(Dir) & 3) | (West ? 8 : 0));

    /// <summary>The home line a door edit's Data names.</summary>
    public static int DirOf(EditOp op) =>
        (op.Data & 3) != 3 ? op.Data & 3 : (op.Data & (op.Kind == EditKind.SetDoor ? 0x20 : 8)) != 0 ? Hex.West : Hex.East;
}

public sealed partial class WorldEdits
{
    readonly List<Door> _doors = new();

    /// <summary>Every door in the world. There are few, so callers just look through them.</summary>
    public IReadOnlyList<Door> Doors => _doors;

    /// <summary>The door on the section from (q, r) along line dir (0 to 7, see <see cref="Hex.Lines"/>) that fills this level, if any.</summary>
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
            if (d.Dir < Hex.East && d.Q + Hex.Lines[d.Dir].Dq == q && d.R + Hex.Lines[d.Dir].Dr == r) return true;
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
        int dir = Door.DirOf(op);
        int i = FindDoor(op.Q, op.R, dir, op.Level);
        switch (op.Kind)
        {
            case EditKind.PlaceDoor:
                if (i >= 0) return false;
                // Never two doors in the same place.
                var kind = (DoorKind)Math.Min((op.Data >> 5) & 7, (int)DoorKindExtensions.Last);   // (three bits since 0.4.4: the wood)
                var adding = new Door(op.Q, op.R, (byte)dir, op.Level, (op.Data & 4) != 0, 0, kind);
                foreach (var other in _doors)
                    if (other.Q == op.Q && other.R == op.R && other.Dir == dir && other.Level < op.Level + adding.Tall && op.Level < other.Level + other.Tall) return false;
                _doors.Add(adding);
                return true;
            case EditKind.RemoveDoor:
                if (i < 0) return false;
                _doors.RemoveAt(i);
                return true;
            case EditKind.SetDoor:
            {
                if (i < 0) return false;
                int swing = Math.Clamp(((op.Data >> 3) & 3) - 1, -1, 1);   // two bits: bit 5 is the west mark, not part of the swing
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
