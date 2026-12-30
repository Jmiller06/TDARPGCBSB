using System;
using System.Collections.Generic;
using System.IO;

namespace Driftlanders.Core.World;

public enum EditKind : byte
{
    /// <summary>A tree was chopped down.</summary>
    RemoveTree = 1,
    /// <summary>An acorn was planted; Day is when.</summary>
    PlantSapling = 2,
    /// <summary>A sapling grew into a tree.</summary>
    GrowTree = 3,
    /// <summary>Someone hit a tree (effect only, not stored). Peer is who.</summary>
    ChopHit = 4,
    /// <summary>A block was placed in hex (Q, R) at Level. Data is the BlockKind.</summary>
    PlaceBlock = 5,
    /// <summary>The block in hex (Q, R) at Level was taken. Data, if not 0, is the BlockKind taken where the cell holds more than one (a platform from under a torch, a torch off a beam).</summary>
    RemoveBlock = 6,
    /// <summary>The cell of ground in hex (Q, R) at Level was dug out.</summary>
    DigGround = 7,
    /// <summary>A cell of ground was put in hex (Q, R) at Level. Data is the TileKind.</summary>
    FillGround = 8,
    /// <summary>Someone hit the ground cell in hex (Q, R) at Level with a tool (effect only, not stored). Peer is who.</summary>
    DigHit = 9,
    /// <summary>A wall section from hex (Q, R) to its neighbour in direction Data &amp; 3 (0 to 2), at Level. Data &gt;&gt; 2 is its <see cref="WallKind"/> (0 an Oak Wall).</summary>
    PlaceWall = 10,
    /// <summary>That wall section was taken down.</summary>
    RemoveWall = 11,
    /// <summary>Someone swung a weapon at the air or at a creature (effect only, not stored). Peer is who, Data the item, Q the direction in degrees.</summary>
    Swing = 12,
    /// <summary>An Oak Door was hung on the wall section from hex (Q, R) toward direction Data &amp; 3 (0 to 2), standing Level to Level + 2. Data bit 2: hinged at the neighbour's end, not this one's.</summary>
    PlaceDoor = 13,
    /// <summary>That door (Data = direction) was taken down.</summary>
    RemoveDoor = 14,
    /// <summary>That door (Data &amp; 3 = direction) swung: Data &gt;&gt; 3 is 1 for shut, 0 or 2 for open to one side or the other.</summary>
    SetDoor = 15,
    /// <summary>Tall grass will sprout in cell (Q, R, Level), on Lush Grass, once it is day Day (0.2.3). Host bookkeeping, kept in saves.</summary>
    SproutGrass = 16,
    /// <summary>Oak Floor boards laid in cell (Q, R, Level): Data has a bit for each of the tile's six pieces newly covered (0.2.3).</summary>
    PlaceFloor = 17,   // Data bit 6 (StoneFloorBit): the new pieces are Stone Floor, not Oak (0.2.4)
    /// <summary>The boards of cell (Q, R, Level) were taken up.</summary>
    RemoveFloor = 18,
    /// <summary>Oak Wall Stairs built into the wall section from (Q, R) toward Data &amp; 3 at Level: Data &amp; 4 = climbing toward that neighbour, Data &amp; 8 = on the left of that climb (0.2.3).</summary>
    PlaceWallStairs = 19,
    /// <summary>The wall stairs on that section (Data &amp; 3 = direction) were taken off.</summary>
    RemoveWallStairs = 20,
    /// <summary>Enough players slept: the night was skipped to dawn and the sleepers woke (effect only, not stored; 0.2.4).</summary>
    Dawn = 21,
    /// <summary>The fuel in the Stone Kiln in cell (Q, R, Level) is now Peer, packed by <see cref="KilnFuel.Pack"/> (0.2.4). Kept in saves.</summary>
    KilnFuel = 22,
    /// <summary>Something was crafted in the kiln in cell (Q, R, Level): a puff of smoke (effect only, not stored; 0.2.4).</summary>
    KilnPuff = 23,
    /// <summary>The Grub Root sprout in cell (Q, R, Level) will be a full Grub Root once it is day Day (0.2.4). Host bookkeeping, kept in saves.</summary>
    GrubSprout = 24,
    /// <summary>How many plants the Grub Root sprout or root in cell (Q, R, Level) is (Data, 1 to 7; 0.3.3: tilled soil holds up to seven). Kept in saves.</summary>
    CropCount = 25,
    /// <summary>
    /// A tool struck something nothing can break, in cell (Q, R, Level): it shimmers blue (effect only, not stored; Miller,
    /// 0.4.2). Peer is who, Data the tool.
    /// </summary>
    Shimmer = 26,
}

/// <summary>
/// What a Stone Kiln holds (Miller, 0.2.4): pieces of Charcoal and Incendium put in and not yet lit, the crafts left
/// in the piece burning now (it can't be taken out), and which fuel it lights next.
/// </summary>
public readonly record struct KilnFuel(byte Charcoal, byte Incendium, byte Left, bool UseIncendium)
{
    /// <summary>Crafts one piece lasts.</summary>
    public const int CharcoalCrafts = 5, IncendiumCrafts = 10;
    /// <summary>The most pieces of one fuel a kiln holds.</summary>
    public const int MaxPieces = 99;

    /// <summary>Crafts the kiln can still do on what it holds.</summary>
    public int CraftsLeft => Left + Charcoal * CharcoalCrafts + Incendium * IncendiumCrafts;

    /// <summary>Does it glow: something burning, or fuel in it?</summary>
    public bool Fueled => CraftsLeft > 0;

    public int Pack() => Charcoal | Incendium << 8 | Left << 16 | (UseIncendium ? 1 : 0) << 24;

    public static KilnFuel Unpack(int v) => new((byte)v, (byte)(v >> 8), (byte)(v >> 16), (v >> 24 & 1) != 0);

    /// <summary>Burns one craft's worth: lights a new piece if none is burning (the chosen fuel first, else the other). False if there is nothing to burn.</summary>
    public bool Burn(out KilnFuel after)
    {
        after = this;
        byte left = Left, charcoal = Charcoal, incendium = Incendium;
        if (left == 0)
        {
            bool incendiumNext = UseIncendium ? incendium > 0 : charcoal == 0 && incendium > 0;
            if (incendiumNext) { incendium--; left = IncendiumCrafts; }
            else if (charcoal > 0) { charcoal--; left = CharcoalCrafts; }
            else return false;
        }
        after = new KilnFuel(charcoal, incendium, (byte)(left - 1), UseIncendium);
        return true;
    }
}

/// <summary>One change to the world, as the host sends it.</summary>
/// <remarks>Level is a block's height: it fills Level to Level + 1, so it stands on ground of height Level.</remarks>
public readonly record struct EditOp(EditKind Kind, int Q, int R, double Day = 0, int Peer = 0, byte Data = 0, int Level = 0)
{
    public static byte[] EncodeList(IReadOnlyList<EditOp> ops)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write(ops.Count);
        foreach (var op in ops) { w.Write((byte)op.Kind); w.Write(op.Q); w.Write(op.R); w.Write(op.Day); w.Write(op.Peer); w.Write(op.Data); w.Write(op.Level); }
        w.Flush();
        return ms.ToArray();
    }

    public static List<EditOp>? DecodeList(byte[] data)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(data));
            int n = r.ReadInt32();
            if (n < 0 || n > 1_000_000) return null;
            var list = new List<EditOp>(n);
            for (int i = 0; i < n; i++)
                list.Add(new EditOp((EditKind)r.ReadByte(), r.ReadInt32(), r.ReadInt32(), r.ReadDouble(), r.ReadInt32(), r.ReadByte(), r.ReadInt32()));
            return list;
        }
        catch (EndOfStreamException) { return null; }
    }
}

/// <summary>
/// Everything players have changed in the seeded world. The world is still
/// generated from the seed; these edits are laid on top. The host is the only
/// one that makes edits; it sends them to everyone as EditOps, and sends the
/// whole set (ToOps) to players who join later.
/// </summary>
/// <summary>What a wall section is made of. Values are saved and sent over the network: only append.</summary>
public enum WallKind : byte
{
    OakWall = 0,
    /// <summary>A low rail fence (0.2.3): stops you like a wall, but light and sight pass through.</summary>
    OakFence = 1,
    /// <summary>A four-pane window frame of sticks, with nothing in it (Miller, 0.2.3): stops you like a wall, light and sight pass through.</summary>
    WoodWindowFrame = 2,
    /// <summary>A brick wall (Miller, 0.2.4): like an Oak Wall, of stone; a pickaxe takes it down.</summary>
    StoneWall = 3,
    /// <summary>A marble brick wall (Miller, 0.3.3): a Stone Wall of marble.</summary>
    MarbleWall = 4,
    /// <summary>Maple and Pine (Miller, 0.4.4): an Oak Wall and an Oak Fence of each.</summary>
    MapleWall = 5, MapleFence = 6, PineWall = 7, PineFence = 8,
    /// <summary>Oathstone (Miller, 0.5.1): a wall of each finish. Nothing takes them down.</summary>
    OathPolishedWall = 9, OathBrickWall = 10, OathHexWall = 11, OathCobbleWall = 12,
    /// <summary>A basalt brick wall (Miller, 0.5.1): a Stone Wall of basalt.</summary>
    BasaltWall = 13,
}

public static class WallKindExtensions
{
    /// <summary>Do light and sight pass through it? Through a fence's rails and an empty window frame, yes.</summary>
    public static bool LetsLightThrough(this WallKind kind) => kind.IsFence() || kind == WallKind.WoodWindowFrame;

    /// <summary>A low rail fence, of any wood.</summary>
    public static bool IsFence(this WallKind kind) => kind is WallKind.OakFence or WallKind.MapleFence or WallKind.PineFence;

    /// <summary>A plank wall, of any wood.</summary>
    public static bool IsPlankWall(this WallKind kind) => kind is WallKind.OakWall or WallKind.MapleWall or WallKind.PineWall;

    /// <summary>The wood a wall or fence is of (oak for anything else).</summary>
    public static Wood Wood(this WallKind kind) => kind is WallKind.MapleWall or WallKind.MapleFence ? World.Wood.Maple : kind is WallKind.PineWall or WallKind.PineFence ? World.Wood.Pine : World.Wood.Oak;

    /// <summary>Stone or marble: a pickaxe takes it down.</summary>
    public static bool IsStone(this WallKind kind) => kind is WallKind.StoneWall or WallKind.MarbleWall or WallKind.BasaltWall;

    /// <summary>What a wall section is made of: that settles which tool takes it down.</summary>
    public static BuildMaterial Material(this WallKind kind) =>
        kind == WallKind.StoneWall ? BuildMaterial.Stone : kind == WallKind.MarbleWall ? BuildMaterial.Marble : kind == WallKind.BasaltWall ? BuildMaterial.Basalt
        : kind.Oath() is > 0 and var finish ? BuildMaterial.Oathstones[finish - 1] : BuildMaterial.Of(kind.Wood());

    /// <summary>For an Oathstone wall: its finish, 1 to 4 (see <see cref="BuildMaterial.Oath"/>). Else 0.</summary>
    public static int Oath(this WallKind kind) => kind is >= WallKind.OathPolishedWall and <= WallKind.OathCobbleWall ? kind - WallKind.OathPolishedWall + 1 : 0;

    /// <summary>The last wall kind there is: anything higher off the wire is clamped to it.</summary>
    public const WallKind Last = WallKind.BasaltWall;
}

public sealed partial class WorldEdits
{
    readonly HashSet<(int, int)> _removed = new();
    readonly Dictionary<(int Q, int R, int Level), KilnFuel> _kilns = new();

    /// <summary>The fuel in the Stone Kiln in cell (q, r, level): empty if none was ever put in (0.2.4).</summary>
    public KilnFuel KilnAt(int q, int r, int level) => _kilns.TryGetValue((q, r, level), out var f) ? f : default;
    readonly Dictionary<(int, int), double> _saplings = new();
    readonly HashSet<(int, int)> _grown = new();
    /// <summary>The kind of each sapling and planted tree that is not an oak (0.4.4).</summary>
    readonly Dictionary<(int, int), TreeKind> _treeKinds = new();
    readonly Dictionary<(int, int), List<KeyValuePair<int, BlockKind>>> _blocks = new();   // sorted by level

    /// <summary>
    /// Wall sections, each running from a hex's centre to a neighbour's centre
    /// at one level. Kept under the end that has the neighbour to its east,
    /// north-east or north-west (directions 0 to 2), so each section has one home.
    /// </summary>
    readonly Dictionary<(int, int), List<(byte Dir, int Level)>> _walls = new();

    /// <summary>
    /// The same section named from its home end: lines 3 to 5 are 0 to 2 seen from the other hex. Home lines are 0, 1, 2,
    /// Hex.East and Hex.West: since 0.3.1 an east or west section is a half, from a hex's centre to the edge between the
    /// two hexes of the next column, and belongs to the hex whose centre it starts from.
    /// </summary>
    public static (int X, int Y, int Dir) WallHome(int q, int r, int dir) =>
        dir < 3 || dir >= Hex.East ? (q, r, dir) : (q + Hex.Lines[dir].Dq, r + Hex.Lines[dir].Dr, dir - 3);

    // How a home line goes in a wall edit's Data: 0 to 2 in the low two bits; 3 there is due east or west, with
    // HalfBit set (0.3.1) and WestBit for west. 3 without HalfBit is a whole 0.3.0 section from a 0.3.0 save: it
    // comes in as the two halves it covers. The wall's kind sits in bits 2 to 5.
    const int HalfBit = 0x40, WestBit = 0x80;

    /// <summary>A home line as it goes in an edit's Data.</summary>
    public static int WallData(int homeDir) => homeDir == Hex.East ? 3 | HalfBit : homeDir == Hex.West ? 3 | HalfBit | WestBit : homeDir;

    /// <summary>The home line an edit's Data names.</summary>
    public static int WallDirOf(int data) => (data & 3) != 3 ? data & 3 : (data & WestBit) != 0 ? Hex.West : Hex.East;

    /// <summary>The kind of wall an edit's Data names.</summary>
    public static WallKind WallKindOf(int data) => (WallKind)((data >> 2) & 0xF);

    /// <summary>A whole east section as 0.3.0 saved it, two columns long.</summary>
    static bool OldEastSection(int data) => (data & 3) == 3 && (data & HalfBit) == 0;

    /// <summary>How many east-west sections stand (0.3): code that looks for walls near a point looks further only when there are some.</summary>
    public int EastWallCount { get; private set; }

    /// <summary>
    /// The hexes whose home sections might pass near a point in hex (q, r): the hex and its neighbours, and
    /// while any east-west section stands, the hexes within three steps.
    /// </summary>
    public IEnumerable<(int Q, int R)> WallHomesNear(int q, int r)
    {
        yield return (q, r);
        foreach (var (dq, dr) in Hex.Neighbors) yield return (q + dq, r + dr);
        if (EastWallCount == 0) yield break;
        for (int dq = -3; dq <= 3; dq++)
            for (int dr = -3; dr <= 3; dr++)
                if (Hex.Distance(0, 0, dq, dr) is 2 or 3) yield return (q + dq, r + dr);
    }

    /// <summary>Is there a wall section from (q, r) toward neighbour <paramref name="dir"/> (0 to 5) at this level?</summary>
    public bool HasWall(int q, int r, int dir, int level)
    {
        var (hx, hy, hd) = WallHome(q, r, dir);
        return _walls.TryGetValue((hx, hy), out var l) && l.Contains(((byte)hd, level));
    }

    /// <summary>Does any wall section at this level start or end in this hex? Its top is then something to stand and build on.</summary>
    public bool WallTouches(int q, int r, int level)
    {
        if (WallCount == 0) return false;
        for (int d = 0; d < 8; d++) if (HasWall(q, r, d, level)) return true;
        // An east-west half runs on along the edge between two hexes: it touches both (0.3).
        if (EastWallCount > 0)
        {
            if (HasWall(q - 1, r + 1, Hex.East, level) || HasWall(q - 1, r, Hex.East, level)) return true;
            if (HasWall(q + 1, r, Hex.West, level) || HasWall(q + 1, r - 1, Hex.West, level)) return true;
        }
        return false;
    }

    /// <summary>Wall sections whose home end is this hex: home line (0 to 2, Hex.East or Hex.West) and level.</summary>
    public IReadOnlyList<(byte Dir, int Level)> WallsFrom(int q, int r) =>
        _walls.TryGetValue((q, r), out var l) ? l : Array.Empty<(byte, int)>();

    /// <summary>Every hex that is the home end of some wall section (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> WallHexes => _walls.Keys;

    public int WallCount { get; private set; }

    /// <summary>Sections that are not Oak Walls, by home end, direction and level.</summary>
    readonly Dictionary<(int, int, int, int), WallKind> _wallKinds = new();

    /// <summary>What the section from (q, r) toward neighbour dir (0 to 5) at this level is made of (OakWall if none stands there).</summary>
    public WallKind WallKindAt(int q, int r, int dir, int level)
    {
        var (hx, hy, hd) = WallHome(q, r, dir);
        return _wallKinds.TryGetValue((hx, hy, hd, level), out var k) ? k : WallKind.OakWall;
    }

    /// <summary>
    /// How the ground differs from what the seed grew, cell by cell: per hex
    /// column, level to what is there now (Sky for a cell dug out).
    /// </summary>
    readonly Dictionary<(int, int), SortedList<int, TileKind>> _cells = new();

    /// <summary>The changed cells of a column of ground by level, or null if it's as the seed grew it.</summary>
    public SortedList<int, TileKind>? Cells(int q, int r) => _cells.TryGetValue((q, r), out var c) ? c : null;

    /// <summary>Goes up when the ground itself changes (dug or filled), so height caches know to refresh.</summary>
    public int TerrainVersion { get; private set; }

    /// <summary>Host only: tool hits so far on each cell of ground. Cleared when that cell changes.</summary>
    public readonly Dictionary<(int, int, int), int> DigHits = new();

    /// <summary>Host only: chop hits so far on each tree. Not sent; a tree just needs N hits from anyone.</summary>
    public readonly Dictionary<(int, int), int> ChopHits = new();

    /// <summary>Goes up on every change, so caches know to refresh.</summary>
    public int Version { get; private set; }

    public bool IsRemoved(int q, int r) => _removed.Contains((q, r));
    public bool IsGrown(int q, int r) => _grown.Contains((q, r));
    public bool HasSapling(int q, int r) => _saplings.ContainsKey((q, r));
    /// <summary>The kind of the sapling or planted tree on a hex (an oak, if there is neither).</summary>
    public TreeKind TreeKindAt(int q, int r) => _treeKinds.GetValueOrDefault((q, r));
    public IReadOnlyDictionary<(int, int), double> Saplings => _saplings;

    /// <summary>How many blocks are in a hex column, at any height.</summary>
    public int BlockCount(int q, int r) => BlocksIn(q, r).Count;

    /// <summary>
    /// What the seed left lying on a hex's surface (a rock, an ore node), and at
    /// which level, if anything. The world sets this; such a thing counts as a
    /// block in that cell until it's taken (a RemoveBlock there), and never comes back.
    /// </summary>
    public Func<int, int, (int Level, BlockKind Kind)?>? Natural;

    /// <summary>Cells where tall grass will sprout, and the day it is due.</summary>
    readonly Dictionary<(int, int, int), double> _sprouts = new();
    public IReadOnlyDictionary<(int, int, int), double> Sprouts => _sprouts;
    /// <summary>Host: forgets a sprout that can't grow (the cell is taken, or no longer on Lush Grass).</summary>
    public void DropSprout(int q, int r, int level) => _sprouts.Remove((q, r, level));

    /// <summary>Hexes whose natural rock or node has been taken, with the level it lay at.</summary>
    readonly Dictionary<(int, int), int> _taken = new();
    /// <summary>Columns holding both a natural thing and placed blocks: the two together, by level.</summary>
    readonly Dictionary<(int, int), List<KeyValuePair<int, BlockKind>>> _merged = new();
    readonly Dictionary<(int, int), KeyValuePair<int, BlockKind>[]> _alone = new();

    /// <summary>Every hex whose natural thing is gone from its place, and the level it lay at (something may have been put there since).</summary>
    public IReadOnlyDictionary<(int Q, int R), int> Taken => _taken;

    /// <summary>Hexes where a node grew back after it was taken (0.4.4), until that one is broken too.</summary>
    public readonly HashSet<(int Q, int R)> Regrown = new();

    (int Level, BlockKind Kind)? NaturalAt(int q, int r)
    {
        if (Natural == null || _taken.ContainsKey((q, r)) || Natural(q, r) is not { } n) return null;
        // A Grub Root grows only in dirt nobody has dug or put back: worlds from before there were Grub Roots
        // get none hanging over their old diggings. (Dug from under a live one, it is knocked out first: ItemUse.Dig.)
        if (n.Kind == BlockKind.GrubRoot && _cells.TryGetValue((q, r), out var col) && col.ContainsKey(n.Level - 1)) return null;
        return n;
    }

    /// <summary>Grub Root sprouts, and the day each is full grown.</summary>
    readonly Dictionary<(int, int, int), double> _grubs = new();
    public IReadOnlyDictionary<(int, int, int), double> GrubSprouts => _grubs;

    /// <summary>Cells of tilled soil holding more than one plant (0.3.3), and how many. A cell not listed holds one.</summary>
    readonly Dictionary<(int, int, int), int> _crops = new();
    /// <summary>The most plants one cell of tilled soil holds (Miller, 0.3.3).</summary>
    public const int MaxCrops = 7;

    /// <summary>How many plants the Grub Root sprout or root in this cell is: 1 to 7.</summary>
    public int CropsAt(int q, int r, int level) => _crops.TryGetValue((q, r, level), out int n) ? n : 1;

    /// <summary>The block at (q, r, level), or None.</summary>
    public BlockKind BlockAt(int q, int r, int level)
    {
        // A cell can hold a platform (its floor) and one other thing standing on it: the other thing is "the block".
        var found = BlockKind.None;
        if (_blocks.TryGetValue((q, r), out var l))
            foreach (var (lv, k) in l)
                if (lv == level && k.TorchFace() < 0) { if (!k.IsPlatform()) return k; found = k; }   // torches hung on the block are not "the block"
        if (found != BlockKind.None) return found;
        return NaturalAt(q, r) is { } n && n.Level == level ? n.Kind : BlockKind.None;
    }

    /// <summary>Is this very kind of thing in cell (q, r, level)? For the torches hung on a block, which share its cell.</summary>
    public bool Has(int q, int r, int level, BlockKind kind)
    {
        if (_blocks.TryGetValue((q, r), out var l))
            foreach (var (lv, k) in l) if (lv == level && k == kind) return true;
        return false;
    }

    /// <summary>Is there a platform across the bottom of cell (q, r, level)? It may share the cell with a block, a torch or a rock standing on it.</summary>
    public bool FloorAt(int q, int r, int level) => PlatformAt(q, r, level) != BlockKind.None;

    /// <summary>The platform (oak or stone) across the bottom of cell (q, r, level), or None.</summary>
    public BlockKind PlatformAt(int q, int r, int level)
    {
        if (_blocks.TryGetValue((q, r), out var l))
            foreach (var (lv, k) in l) if (lv == level && k.IsPlatform()) return k;
        return BlockKind.None;
    }

    /// <summary>How thick a platform is, in levels (Miller, 0.4.1).</summary>
    public const float PlatformThick = 0.25f;

    /// <summary>
    /// How far up from the bottom of cell (q, r, level) what stands in it stands: a quarter on a low platform
    /// (0.4.1), else nothing.
    /// </summary>
    public float RiseAt(int q, int r, int level) => PlatformAt(q, r, level).IsLowPlatform() ? PlatformThick : 0f;

    /// <summary>Blocks in a hex column by level, lowest first; a platform comes before what stands on it in the same cell. Empty if none.</summary>
    public IReadOnlyList<KeyValuePair<int, BlockKind>> BlocksIn(int q, int r)
    {
        _blocks.TryGetValue((q, r), out var placed);
        if (NaturalAt(q, r) is not { } n) return placed ?? (IReadOnlyList<KeyValuePair<int, BlockKind>>)Array.Empty<KeyValuePair<int, BlockKind>>();
        if (placed == null)
        {
            if (_alone.Count > 50_000) _alone.Clear();
            if (!_alone.TryGetValue((q, r), out var one)) _alone[(q, r)] = one = new[] { new KeyValuePair<int, BlockKind>(n.Level, n.Kind) };
            return one;
        }
        if (_merged.TryGetValue((q, r), out var both)) return both;
        both = new List<KeyValuePair<int, BlockKind>>(placed);
        if (both.FindIndex(e => e.Key == n.Level) < 0)
        {
            int at = 0;
            while (at < both.Count && both[at].Key < n.Level) at++;
            both.Insert(at, new KeyValuePair<int, BlockKind>(n.Level, n.Kind));
        }
        return _merged[(q, r)] = both;
    }

    /// <summary>Whether any block sits in levels [from, to) of a column.</summary>
    public bool AnyBlockIn(int q, int r, int from, int to)
    {
        if (!_blocks.TryGetValue((q, r), out var l)) return false;
        foreach (var (lv, _) in l) if (lv >= from && lv < to) return true;
        return false;
    }

    /// <summary>Every column that has blocks (for drawing ones out over the sky).</summary>
    public IEnumerable<(int X, int Y)> BlockColumns => _blocks.Keys;

    /// <summary>Called with each edit just before it changes anything (the client uses it to hear what an edit takes away).</summary>
    public Action<EditOp>? BeforeApply;

    public void Apply(EditOp op)
    {
        if (op.Kind is EditKind.PlaceWall or EditKind.RemoveWall && OldEastSection(op.Data))
        {
            // A 0.3.0 east section: the two halves it covers, from each end (0.3.1).
            int kind = op.Data & 0x3C;
            Apply(op with { Data = (byte)(WallData(Hex.East) | kind) });
            Apply(op with { Q = op.Q + 2, R = op.R - 1, Data = (byte)(WallData(Hex.West) | kind) });
            return;
        }
        BeforeApply?.Invoke(op);
        var key = (op.Q, op.R);
        if (op.Kind is EditKind.PlaceBlock or EditKind.RemoveBlock) _merged.Remove(key);
        switch (op.Kind)
        {
            case EditKind.RemoveTree:
                _grown.Remove(key);
                _treeKinds.Remove(key);
                _removed.Add(key);
                ChopHits.Remove(key);
                break;
            case EditKind.PlantSapling:
                _saplings[key] = op.Day;
                if (op.Data != 0) _treeKinds[key] = (TreeKind)op.Data; else _treeKinds.Remove(key);   // (Data: the kind of tree, 0.4.4)
                break;
            case EditKind.GrowTree:
                if (!_saplings.Remove(key)) return;
                _grown.Add(key);
                break;
            case EditKind.PlaceBlock:
            {
                _sprouts.Remove((op.Q, op.R, op.Level));
                if ((BlockKind)op.Data != BlockKind.GrubSprout) _grubs.Remove((op.Q, op.R, op.Level));
                // A sprout ripening into a root keeps its count; anything else put in the cell starts it afresh.
                if ((BlockKind)op.Data is not (BlockKind.GrubSprout or BlockKind.GrubRoot)) _crops.Remove((op.Q, op.R, op.Level));
                // Tall grass put down by regrowth is trampled too (a new tuft just takes its place).
                if (_blocks.TryGetValue(key, out var had) && (BlockKind)op.Data != BlockKind.TallGrass)
                    had.RemoveAll(e => e.Key == op.Level && e.Value == BlockKind.TallGrass);
                // Tall grass is trampled flat by whatever is put in its cell, and never grows back.
                // (On Lush Grass it sprouts again once the cell is clear: see ItemUse.SproutGrass.)
                if (NaturalAt(op.Q, op.R) is { Kind: BlockKind.TallGrass } grass && grass.Level == op.Level)
                {
                    _taken[key] = grass.Level;
                    _alone.Remove(key);
                }
                if (((BlockKind)op.Data).IsNode()) Regrown.Add(key);
                if (!_blocks.TryGetValue(key, out var col)) _blocks[key] = col = new();
                // One platform and one other thing to a cell, the platform first; then any torches hung on that thing, one to a side.
                var entry = new KeyValuePair<int, BlockKind>(op.Level, (BlockKind)op.Data);
                static int Rank(BlockKind k) => k.IsPlatform() ? 0 : k.TorchFace() < 0 ? 1 : 2 + k.TorchFace();
                int rank = Rank(entry.Value);
                int i = 0;
                while (i < col.Count && (col[i].Key < op.Level || (col[i].Key == op.Level && Rank(col[i].Value) < rank))) i++;
                if (i < col.Count && col[i].Key == op.Level && Rank(col[i].Value) == rank) col[i] = entry; else col.Insert(i, entry);
                break;
            }
            case EditKind.RemoveBlock:
            {
                // What stands in the cell goes first; the platform under it only once the cell is otherwise empty.
                // Data names a kind when it is the platform that is taken from under what stands on it.
                if (op.Data == 0) { _grubs.Remove((op.Q, op.R, op.Level)); _crops.Remove((op.Q, op.R, op.Level)); }
                int i = _blocks.TryGetValue(key, out var col) ? col.FindLastIndex(e => e.Key == op.Level && (op.Data == 0 ? e.Value.TorchFace() < 0 : (byte)e.Value == op.Data)) : -1;
                if (i < 0 && op.Data != 0) return;
                if (i < 0)
                {
                    // Not a placed block: the rock or node the seed left here, then. It's gone for good.
                    if (NaturalAt(op.Q, op.R) is not { } n || n.Level != op.Level) return;
                    _taken[key] = op.Level;
                    _alone.Remove(key);
                    break;
                }
                if (col![i].Value == BlockKind.StoneKiln) _kilns.Remove((op.Q, op.R, op.Level));   // its fuel goes with it
                col.RemoveAt(i);
                if (col.Count == 0) _blocks.Remove(key);
                break;
            }
            case EditKind.PlaceWall:
            {
                byte dir = (byte)WallDirOf(op.Data);
                if (!_walls.TryGetValue(key, out var l)) _walls[key] = l = new();
                if (l.Contains((dir, op.Level))) return;
                l.Add((dir, op.Level));
                if (WallKindOf(op.Data) != WallKind.OakWall) _wallKinds[(op.Q, op.R, dir, op.Level)] = WallKindOf(op.Data);
                WallCount++;
                if (dir >= Hex.East) EastWallCount++;
                break;
            }
            case EditKind.RemoveWall:
            {
                byte dir = (byte)WallDirOf(op.Data);
                if (!_walls.TryGetValue(key, out var l) || !l.Remove((dir, op.Level))) return;
                _wallKinds.Remove((op.Q, op.R, dir, op.Level));
                if (l.Count == 0) _walls.Remove(key);
                WallCount--;
                if (dir >= Hex.East) EastWallCount--;
                break;
            }
            case EditKind.SproutGrass:
                _sprouts[(op.Q, op.R, op.Level)] = op.Day;
                break;
            case EditKind.GrubSprout:
                _grubs[(op.Q, op.R, op.Level)] = op.Day;
                break;
            case EditKind.CropCount:
                if (op.Data <= 1) _crops.Remove((op.Q, op.R, op.Level)); else _crops[(op.Q, op.R, op.Level)] = Math.Min((int)op.Data, MaxCrops);
                break;
            case EditKind.KilnFuel:
                if (op.Peer == 0) _kilns.Remove((op.Q, op.R, op.Level)); else _kilns[(op.Q, op.R, op.Level)] = KilnFuel.Unpack(op.Peer);
                break;
            case EditKind.PlaceFloor:
            case EditKind.RemoveFloor:
                if (!ApplyFloor(op)) return;
                break;
            case EditKind.PlaceWallStairs:
            case EditKind.RemoveWallStairs:
                if (!ApplyWallStairs(op)) return;
                break;
            case EditKind.PlaceDoor:
            case EditKind.RemoveDoor:
            case EditKind.SetDoor:
                if (!ApplyDoor(op)) return;
                break;
            case EditKind.DigGround:
            case EditKind.FillGround:
            {
                if (!_cells.TryGetValue(key, out var col)) _cells[key] = col = new();
                col[op.Level] = op.Kind == EditKind.DigGround ? TileKind.Sky : (TileKind)op.Data;
                DigHits.Remove((op.Q, op.R, op.Level));
                _alone.Remove(key); _merged.Remove(key);
                TerrainVersion++;
                break;
            }
            default:
                return; // effects change nothing
        }
        Version++;
    }

    /// <summary>The whole edit set as ops, for a player who just joined.</summary>
    public List<EditOp> ToOps()
    {
        var ops = new List<EditOp>();
        foreach (var (x, y) in _removed) ops.Add(new EditOp(EditKind.RemoveTree, x, y));
        foreach (var ((x, y), day) in _saplings) ops.Add(new EditOp(EditKind.PlantSapling, x, y, day, Data: (byte)TreeKindAt(x, y)));
        foreach (var (x, y) in _grown)
        {
            ops.Add(new EditOp(EditKind.PlantSapling, x, y, Data: (byte)TreeKindAt(x, y)));
            ops.Add(new EditOp(EditKind.GrowTree, x, y));
        }
        foreach (var ((x, y), c) in _cells)
            foreach (var (level, kind) in c)
                ops.Add(kind == TileKind.Sky ? new EditOp(EditKind.DigGround, x, y, Level: level) : new EditOp(EditKind.FillGround, x, y, Data: (byte)kind, Level: level));
        // Before the placed blocks, so a rock put back where a natural one was taken stays.
        foreach (var ((x, y), level) in _taken)
        {
            // Grass trampled by a block still standing there goes again when that block is put back: no need to say so.
            if (Natural?.Invoke(x, y) is { Kind: BlockKind.TallGrass } && _blocks.TryGetValue((x, y), out var on) && on.Exists(e => e.Key == level)) continue;
            ops.Add(new EditOp(EditKind.RemoveBlock, x, y, Level: level));
        }
        foreach (var ((x, y), l) in _walls)
            foreach (var (dir, level) in l)
                ops.Add(new EditOp(EditKind.PlaceWall, x, y, Data: (byte)(WallData(dir) | (byte)(_wallKinds.TryGetValue((x, y, dir, level), out var wk) ? wk : WallKind.OakWall) << 2), Level: level));
        foreach (var ((x, y), col) in _blocks)
            foreach (var (level, b) in col) ops.Add(new EditOp(EditKind.PlaceBlock, x, y, Data: (byte)b, Level: level));
        DoorOps(ops);
        FloorOps(ops);
        WallStairOps(ops);
        foreach (var ((x, y, level), day) in _sprouts) ops.Add(new EditOp(EditKind.SproutGrass, x, y, day, Level: level));
        foreach (var ((x, y, level), day) in _grubs) ops.Add(new EditOp(EditKind.GrubSprout, x, y, day, Level: level));
        foreach (var ((x, y, level), n) in _crops) ops.Add(new EditOp(EditKind.CropCount, x, y, Data: (byte)n, Level: level));
        foreach (var ((x, y, level), fuel) in _kilns) ops.Add(new EditOp(EditKind.KilnFuel, x, y, Peer: fuel.Pack(), Level: level));
        return ops;
    }
}
