using System;
using System.Collections.Generic;
using System.Linq;
using Driftlanders.Core.Canvas;
using Driftlanders.Core.Items;
using Driftlanders.Core.Quests;
using Driftlanders.Core.Net;
using Driftlanders.Core.Save;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>
/// The host's side of a world: every player's state and items, and the rules
/// for what they may do. It knows nothing about sockets or drawing. Whoever
/// runs it (the game, a test) feeds it players, inputs and requests, calls
/// <see cref="Step"/> thirty times a second, and listens to the events to
/// know what to send to whom.
///
/// Single player is the same thing with nobody else in it.
/// </summary>
public sealed class HostSim
{
    /// <summary>The host's own player id. Joining players get 2 and up.</summary>
    public const int HostId = 1;

    public IslandWorld World { get; }
    public DayNightClock Clock { get; }

    /// <summary>
    /// Which of the host's worlds this is (0.5.1, see <see cref="HostRealm"/>): 0 for the sandbox world, another
    /// number for each dungeon area being played. It goes out with snapshots so a player between worlds can tell
    /// late news of the one they left from news of the one they are in.
    /// </summary>
    public int WorldId { get; init; }

    /// <summary>A dungeon area: its world is sealed, so nothing in it is dug, taken or built.</summary>
    public bool Sealed => World.IsDungeon;

    /// <summary>Is anyone in this world?</summary>
    public bool HasPlayers => _states.Count > 0;
    public int Tick { get; private set; }

    /// <summary>
    /// Seconds since the session started, set by whoever runs the host before
    /// each batch of requests and ticks. Use cooldowns are measured on it.
    /// </summary>
    public double Now { get; set; }

    /// <summary>Test aid: extra items every arriving player starts with.</summary>
    public List<(ItemId Item, int Count)> ExtraStartItems { get; } = new();

    readonly SortedDictionary<int, PlayerState> _states = new();
    readonly Dictionary<int, PlayerState> _prevStates = new();
    readonly Dictionary<int, HostInputQueue> _queues = new();
    readonly Dictionary<int, Inventory> _inventories = new();
    readonly Dictionary<int, double> _lastUse = new();
    /// <summary>Chance rolls on the host (Craftiness doubles, 0.4.1).</summary>
    readonly Random _rng = new();
    readonly Dictionary<int, string> _names = new();
    readonly Dictionary<int, ItemId> _held = new();
    readonly Dictionary<string, PlayerSave> _away = new(StringComparer.OrdinalIgnoreCase);
    readonly HashSet<int> _greeted = new();
    readonly List<EditOp> _pendingEdits = new();
    readonly HashSet<(int, int)> _settled = new();
    readonly Dictionary<int, float> _buriedFor = new();
    int _joinCount;
    int _hostInputSeq;
    int _dropsSeen;
    float _asleepFor;

    /// <summary>Everyone in the world now, by player id, as of the latest tick.</summary>
    public IReadOnlyDictionary<int, PlayerState> States => _states;
    /// <summary>Where everyone was one tick ago, for smooth drawing between ticks.</summary>
    public IReadOnlyDictionary<int, PlayerState> PrevStates => _prevStates;
    /// <summary>Display names by player id ("" if they set none).</summary>
    public IReadOnlyDictionary<int, string> Names => _names;
    /// <summary>The item in each player's hand.</summary>
    public IReadOnlyDictionary<int, ItemId> Held => _held;
    /// <summary>Players who aren't here now, by name: their spot and items wait for them.</summary>
    public IReadOnlyDictionary<string, PlayerSave> Away => _away;

    /// <summary>A player's items changed (their id): send them their inventory.</summary>
    public event Action<int>? InventoryChanged;
    /// <summary>Someone's name changed, or someone left: tell everyone who is who.</summary>
    public event Action? NamesChanged;
    /// <summary>Someone holds a different item.</summary>
    public event Action? HeldChanged;
    /// <summary>The list of dropped items changed.</summary>
    public event Action? DropsChanged;
    /// <summary>This tick's changes to the world (already applied here), to show and to send on.</summary>
    public event Action<IReadOnlyList<EditOp>>? EditsApplied;

    public HostSim(IslandWorld world, DayNightClock clock)
    {
        World = world;
        Clock = clock;
        _dropsSeen = world.Drops.Version;
        Herald.Summon(world);   // the Herald of Serenity floats over the altar (0.4.3)
    }

    public Inventory? InventoryOf(int id) => _inventories.GetValueOrDefault(id);

    /// <summary>The last input of this player the host has simulated, for their prediction to line up with.</summary>
    public int LastInputSeq(int id) => id == HostId ? _hostInputSeq : _queues.TryGetValue(id, out var q) ? q.LastProcessedSeq : 0;

    // ---------------------------------------------------------------- players

    /// <summary>Puts a new player by the spawn point with the starting items.</summary>
    public void AddPlayer(int id)
    {
        var (sq, sr) = World.ArrivalTile;
        // Spread arrivals in a small ring around the spawn point.
        float angle = _joinCount++ * 2.4f;
        float ring = _joinCount == 1 ? 0 : 20f;
        var (cx, cy) = Hex.Center(sq, sr);
        var spawn = PlayerState.SpawnAt(cx + MathF.Cos(angle) * ring, cy + MathF.Sin(angle) * ring);
        _states[id] = spawn;
        _prevStates[id] = spawn;
        if (id != HostId) _queues[id] = new HostInputQueue();
        var inv = Inventory.Starter();
        foreach (var (give, n) in ExtraStartItems) inv.Add(give, n);
        if (World.IsCanvas)
        {
            // On a Creator Canvas (0.4.2) the builder has no body: they wait up out of sight over the middle of it,
            // where nothing built gets in their way, with the whole kit and nothing else.
            inv = new Inventory();
            CanvasKit.Fill(inv);
            spawn = PlayerState.SpawnAt(cx, cy);
            spawn.Z = CanvasPerch;
            spawn.OnGround = false;
            _states[id] = _prevStates[id] = spawn;
        }
        _inventories[id] = inv;
    }

    /// <summary>The level the bodiless builder of a Creator Canvas waits at: above anything that can be built.</summary>
    public const float CanvasPerch = IslandWorld.MaxLevel + 4;

    /// <summary>
    /// One tick on a Creator Canvas (0.4.2): nobody moves, the clock stands still, no creatures come and nothing grows;
    /// what is taken down goes nowhere (the kit is filled back up instead). Loose gravel, torches, floors and wall stairs
    /// still settle as anywhere else.
    /// </summary>
    /// <summary>
    /// Creator Canvas (Miller, 0.4.2): Delete takes away what is picked, whatever it is, even what nothing breaks: wall
    /// stairs or the wall, else the floor slices laid there, else the block, platform or torch, else the ground itself.
    /// Nothing drops. Only on a canvas.
    /// </summary>
    public bool CanvasErase(int id, Pick p)
    {
        if (!World.IsCanvas || !_states.ContainsKey(id)) return false;
        var w = World;
        if (p.IsWall)
        {
            if (w.Edits.WallStairAt(p.Q, p.R, p.WallDir, p.Level) is { } flight) return ItemUse.TakeWallStairs(w, flight, _pendingEdits).Outcome != UseOutcome.Nothing;
            return w.Edits.HasWall(p.Q, p.R, p.WallDir, p.Level) && ItemUse.TakeWall(w, p, _pendingEdits).Outcome != UseOutcome.Nothing;
        }
        if (!p.IsHung && ItemUse.Picked(w, p) == BlockKind.None && ItemUse.FloorPicked(w, p) is { } boards)
            return ItemUse.TakeFloor(w, boards.Q, boards.R, boards.Level, _pendingEdits).Outcome != UseOutcome.Nothing;
        var kind = ItemUse.Picked(w, p);
        if (kind != BlockKind.None)
        {
            // Which of the things in the cell, where it holds more than one (a platform under a torch, a torch on a beam).
            bool several = p.IsHung || ItemUse.PicksFloor(w, p);
            ApplyEdit(new EditOp(EditKind.RemoveBlock, p.Q, p.R, Data: several ? (byte)kind : (byte)0, Level: p.Level));
            w.Edits.DigHits.Remove((p.Q, p.R, p.Level));
            return true;
        }
        if (w.GroundAt(p.Q, p.R, p.Level))
        {
            ApplyEdit(new EditOp(EditKind.DigGround, p.Q, p.R, Level: p.Level));
            return true;
        }
        return false;
    }

    void StepCanvas()
    {
        Tick++;
        if (World.Drops.All.Count > 0)
        {
            foreach (var d in World.Drops.All.ToList()) World.Drops.Take(d.Id);
            DropsChanged?.Invoke();
        }
        foreach (var (id, inv) in _inventories)
            if (CanvasKit.Fill(inv)) InventoryChanged?.Invoke(id);
        _settled.Clear();
        for (int i = 0; i < _pendingEdits.Count; i++)
        {
            var op = _pendingEdits[i];
            if (op.Kind is not (EditKind.DigGround or EditKind.FillGround or EditKind.RemoveBlock) || !_settled.Add((op.Q, op.R))) continue;
            GravelFall.Settle(World, op.Q, op.R, _pendingEdits);
            ItemUse.BreakLooseTorches(World, op.Q, op.R, _pendingEdits);
        }
        ItemUse.SettleFloors(World, _pendingEdits);
        ItemUse.SettleWallStairs(World, _pendingEdits);
        if (_pendingEdits.Count > 0)
        {
            EditsApplied?.Invoke(_pendingEdits);
            _pendingEdits.Clear();
        }
    }

    /// <summary>Reads the designer's quests folder again (the front end knows where it is) and says what it found.</summary>
    public Func<string>? ReloadQuests;

    /// <summary>Finds an exported structure by name (the front end knows where the files are). Null: none by that name.</summary>
    public Func<string, Blueprint?>? StructureByName;

    /// <summary>
    /// Builds a structure just in front of a player: its middle hex far enough off in the way they face that none of it
    /// lands on them, on the ground there. Returns what to tell them.
    /// </summary>
    string PlaceStructure(int id, in PlayerState s, string name)
    {
        if (name.Length == 0) return "Which one? /structure NAME (the name it was exported under).";
        if (StructureByName?.Invoke(name) is not { IsEmpty: false } bp) return $"No structure called {name}. Export one from the Creator Canvas first.";
        var (pq, pr) = Hex.FromPixel(s.X, s.Y);
        float fx = s.FaceX, fy = s.FaceY;
        if (fx == 0 && fy == 0) fy = 1;
        float away = (bp.Radius + 2) * Hex.Width;
        var (q, r) = Hex.FromPixel(s.X + fx * away, s.Y + fy * away);
        int top = World.NaturalHeight(q, r);
        if (top == IslandWorld.NoGround) top = (int)MathF.Round(s.Z);
        ApplyEdits(bp.Placed(q, r, top));
        return $"Built {bp.Name} in front of you.";
    }

    /// <summary>Host: puts edits into the world as if players had made them (a structure laid in), and sends them out.</summary>
    public void ApplyEdits(IEnumerable<EditOp> edits)
    {
        foreach (var op in edits) { World.Edits.Apply(op); _pendingEdits.Add(op); }
    }

    /// <summary>
    /// Takes a player out of this world with everything that is theirs, to be put into another of the host's worlds
    /// (0.5.1). Nothing of them waits here, and nothing is saved here for them. Null if they aren't in this world.
    /// </summary>
    public Traveller? TakeOut(int id)
    {
        if (!_states.TryGetValue(id, out var state) || !_inventories.TryGetValue(id, out var inv)) return null;
        var t = new Traveller(id, state, inv, _names.GetValueOrDefault(id, ""), _held.GetValueOrDefault(id), _offOut.Contains(id),
            _queues.GetValueOrDefault(id), _greeted.Contains(id), _lastUse.GetValueOrDefault(id, -10));
        _states.Remove(id);
        _prevStates.Remove(id);
        _queues.Remove(id);
        _inventories.Remove(id);
        _lastUse.Remove(id);
        _names.Remove(id);
        _held.Remove(id);
        _offOut.Remove(id);
        _greeted.Remove(id);
        _buriedFor.Remove(id);
        return t;
    }

    /// <summary>Puts a player taken out of another world into this one, standing where <paramref name="at"/> says.</summary>
    public void PutIn(Traveller t, PlayerState at)
    {
        _states[t.Id] = at;
        _prevStates[t.Id] = at;
        if (t.Id != HostId) _queues[t.Id] = t.Queue ?? new HostInputQueue();
        _inventories[t.Id] = t.Inventory;
        _lastUse[t.Id] = t.LastUse;
        _names[t.Id] = t.Name;
        _held[t.Id] = t.Held;
        if (t.OffOut) _offOut.Add(t.Id); else _offOut.Remove(t.Id);
        if (t.Greeted) _greeted.Add(t.Id);
    }

    /// <summary>A player left. If they had a name, their place and items wait for them and go into the save.</summary>
    public void RemovePlayer(int id)
    {
        if (_names.GetValueOrDefault(id, "") is { Length: > 0 } name && _states.TryGetValue(id, out var left) && _inventories.TryGetValue(id, out var items))
            _away[name] = WorldSave.PlayerOf(name, false, Revived(left), items);
        _states.Remove(id);
        _prevStates.Remove(id);
        _queues.Remove(id);
        _inventories.Remove(id);
        _lastUse.Remove(id);
        _names.Remove(id);
        _held.Remove(id);
        _offOut.Remove(id);
        _greeted.Remove(id);
        _buriedFor.Remove(id);
        NamesChanged?.Invoke();
    }

    /// <summary>Moves a player somewhere outright (respawn-style, no smoothing).</summary>
    public void SetState(int id, PlayerState state)
    {
        _states[id] = state;
        _prevStates[id] = state;
    }

    /// <summary>
    /// After loading a save: the host gets their place and items back, and
    /// everyone else in the save waits to be matched by name when they join.
    /// </summary>
    public void RestorePlayers(WorldSave save)
    {
        foreach (var p in save.Players)
        {
            if (p.IsHost) PutBack(HostId, p);
            else if (p.Name.Length > 0) _away[p.Name] = p;
        }
    }

    void PutBack(int id, PlayerSave p)
    {
        SetState(id, p.State);
        _inventories[id].CopyFrom(p.Inventory);
        _inventories[id].EnsureStarterTools();   // saves from before a tool existed
    }

    /// <summary>The host's own display name.</summary>
    public void SetHostName(string name)
    {
        _names[HostId] = name;
        NamesChanged?.Invoke();
    }

    /// <summary>
    /// A player says who they are. The first time, they get back what a player
    /// of that name left behind. Returns true when that happened.
    /// </summary>
    public bool Hello(int id, string rawName)
    {
        if (!_states.ContainsKey(id)) return false;
        string name = PlayerNames.Clean(rawName);
        _names[id] = name;
        bool back = false;
        if (_greeted.Add(id) && name.Length > 0 && _away.Remove(name, out var saved))
        {
            PutBack(id, saved);
            InventoryChanged?.Invoke(id);
            back = true;
        }
        NamesChanged?.Invoke();
        return back;
    }

    /// <summary>A player holds a different item. Unknown items count as an empty hand.</summary>
    public void SetHeld(int id, ItemId item, bool offOut = false)
    {
        item = ItemCatalog.Exists(item) ? item : ItemId.None;
        if (id == HostId && _held.GetValueOrDefault(id) == item && _offOut.Contains(id) == offOut) return;
        _held[id] = item;
        if (offOut) _offOut.Add(id); else _offOut.Remove(id);
        HeldChanged?.Invoke();
    }

    readonly HashSet<int> _offOut = new();
    /// <summary>Players holding left Alt (0.4.1): the item in their off hand is out, to be used and seen.</summary>
    public IReadOnlyCollection<int> OffOut => _offOut;

    /// <summary>An input from a joined player, to be simulated on a coming tick.</summary>
    public void EnqueueInput(int id, InputFrame input)
    {
        if (_queues.TryGetValue(id, out var queue)) queue.Enqueue(input);
    }

    // ---------------------------------------------------------------- requests

    /// <summary>Time between uses: quicker for putting blocks down, and for faster tools (Fero: 20% faster).</summary>
    public static double CooldownFor(ItemId item, TalentRanks talents = default)
    {
        if (!ItemCatalog.Exists(item)) return SimConfig.UseCooldown;
        var def = ItemCatalog.Get(item);
        if (def.Places != BlockKind.None || def.Fills != TileKind.Sky) return SimConfig.UseCooldown * 0.6;
        return (def.Cooldown ?? SimConfig.UseCooldown / def.Speed) / talents.UseSpeed(item);   // Handiness, Hatchet Specialist (0.4.1)
    }

    /// <summary>One player uses an item where they face. Validated here, whatever the client claims.</summary>
    public void Use(int id, ItemId item)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (Now - _lastUse.GetValueOrDefault(id, -10) < SimConfig.UseCooldown * 0.8) return; // a little slack for jitter
        _lastUse[id] = Now;
        int before = inv.Version, firstEdit = _pendingEdits.Count;
        ItemUse.Use(World, item, s, inv, Clock.TotalDays, id, _pendingEdits);
        StampHits(firstEdit, item);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player uses an item on the face they picked with the mouse.</summary>
    public void UseAt(int id, ItemId item, Pick pick)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (Now - _lastUse.GetValueOrDefault(id, -10) < CooldownFor(item, s.Talents) * 0.8) return;
        _lastUse[id] = Now;
        int before = inv.Version, firstEdit = _pendingEdits.Count;
        ItemUse.UseAt(World, item, s, inv, pick, Clock.TotalDays, id, _states.Values, _pendingEdits);
        StampHits(firstEdit, item);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>
    /// A player typed a line into the chat. Returns the line for everyone to see, or null when it was a command
    /// (or empty); <paramref name="reply"/> is then what to tell that player alone.
    /// </summary>
    public string? Say(int id, string raw, out string? reply)
    {
        reply = null;
        string line = Chat.Clean(raw);
        if (line.Length == 0 || !_states.TryGetValue(id, out var s)) return null;
        if (line[0] != '/') return line;
        string command = line.Split(' ', 2)[0].ToLowerInvariant();
        switch (command)
        {
            case "/doom":
                // Calls a Doom Dropper down on whoever asks for it (Miller, 0.2.3).
                reply = World.Mobs.DropOn(World, id, s) ? "A Doom Dropper is on its way down to you."
                    : s.Mode != PlayerMode.Walking || !DoomDropper.UnderOpenSky(World, s.X, s.Y, s.Z) ? "Nothing comes: it cannot get at you under cover."
                    : "Nothing comes: there are too many creatures about.";
                break;
            case "/grablin":
                // A Night Grablin creeps up behind whoever asks for it (0.3.2, for trying them out).
                {
                    float bx = s.X - s.FaceX * 70f, by = s.Y - s.FaceY * 70f;
                    int top = World.ColumnTopAtPixel(bx, by);
                    reply = top != IslandWorld.NoGround && World.Mobs.AddGrablin(bx, by, top, id) != 0 ? "Something giggles in the dark behind you..."
                        : "Nothing comes: there is no ground behind you, or too many creatures about.";
                }
                break;
            case "/structure" when Sealed:
                reply = "Nothing can be built in a dungeon.";
                break;
            case "/structure":
                // Lays a structure exported from the Creator Canvas into the world in front of whoever asks (0.4.2).
                reply = PlaceStructure(id, s, line.Split(' ', 2) is { Length: 2 } parts ? parts[1].Trim() : "");
                break;
            case "/quests":
                // For trying quests out (0.5.2): /quests reset starts them all over; /quests reload reads the quests folder again.
                {
                    string what = line.Split(' ', 2) is { Length: 2 } q ? q[1].Trim().ToLowerInvariant() : "";
                    if (what == "reload" && ReloadQuests != null) reply = ReloadQuests();
                    else if (what == "reset" && _inventories.TryGetValue(id, out var qi)) { qi.Quests.Clear(); qi.QuestsChanged(); InventoryChanged?.Invoke(id); reply = "Your quests start over."; }
                    else reply = "/quests reset starts your quests over. /quests reload reads the quests folder again.";
                }
                break;
            case "/help":
                reply = "Commands: /doom calls a Doom Dropper down on you. /grablin sets a Night Grablin on you. /structure NAME builds an exported structure in front of you. /dungeon NAME takes you into a dungeon, /dungeon join PLAYER into the one a friend is in, /leave back out. /quests reset starts your quests over, /quests reload reads the quests folder again.";
                break;
            default:
                reply = $"No such command: {command}. Try /help.";
                break;
        }
        return null;
    }

    /// <summary>
    /// One player swings a weapon. With <paramref name="tryUse"/> the tool is first tried on what they
    /// face (a tree to chop); when that does nothing, or without it, the swing goes through the air
    /// the way it is aimed and hurts the creatures in its arc. The player turns to face the swing.
    /// </summary>
    /// <param name="target">The creature the mouse was on (0.3.3): the swing goes at it, and a baby is only hit this way.</param>
    public void Attack(int id, ItemId item, float dirX, float dirY, bool tryUse, int target = 0)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (s.Mode != PlayerMode.Walking || !ItemCatalog.Exists(item) || !inv.Has(item) || ItemCatalog.Get(item).Damage <= 0) return;
        if (Now - _lastUse.GetValueOrDefault(id, -10) < CooldownFor(item, s.Talents) * 0.8) return;
        _lastUse[id] = Now;
        if (tryUse && !Sealed)
        {
            int before = inv.Version, firstEdit = _pendingEdits.Count;
            ItemUse.Use(World, item, s, inv, Clock.TotalDays, id, _pendingEdits);
            StampHits(firstEdit, item);
            if (inv.Version != before) InventoryChanged?.Invoke(id);
            if (_pendingEdits.Count != firstEdit || inv.Version != before) return;
        }
        // At the creature the mouse was on, wherever it has got to (0.3.3).
        if (target != 0 && World.Mobs.All.FirstOrDefault(m => m.Id == target) is { } aimed && (aimed.X - s.X) * (aimed.X - s.X) + (aimed.Y - s.Y) * (aimed.Y - s.Y) > 0.25f)
        { dirX = aimed.X - s.X; dirY = aimed.Y - s.Y; }
        float len = MathF.Sqrt(dirX * dirX + dirY * dirY);
        if (float.IsNaN(len) || len < 0.01f) { dirX = s.FaceX; dirY = s.FaceY; len = MathF.Sqrt(dirX * dirX + dirY * dirY); }
        if (len < 0.01f) { dirX = 0; dirY = 1; len = 1; }
        dirX /= len; dirY /= len;
        s.FaceX = dirX; s.FaceY = dirY;
        _states[id] = s;
        World.Mobs.Attack(World, s, dirX, dirY, s.Talents.Damage(item, ItemCatalog.Get(item).Damage), out int counter, out float knockX, out float knockY, ItemCatalog.Get(item).Tool, id, target);
        if (!Sealed) ItemUse.Slash(World, s, dirX, dirY, _pendingEdits);   // and cuts what grows or lies in its arc
        // Experience for each creature this swing killed (0.3.2).
        int xp = 0;
        xp += World.Mobs.KillExperience;
        foreach (var kind in World.Mobs.Kills) NoteForQuests(id, ObjectiveKind.Slay, kind.ToString(), 1);
        if (xp > 0) { Progression.Award(ref s, xp); _states[id] = s; }
        if (counter > 0)
        {
            // Creatures that were facing the swing hit back, and the blow shoves the player a little.
            s.Health -= Blocked(id, counter);
            if (s.Health <= 0) PlayerSim.Die(ref s);
            else if (Canvas.Landmarks.Shelters(World, s)) { }   // safe on the altar: no shove either (0.4.3)
            else PlayerSim.Knockback(ref s, World, knockX, knockY, World.Mobs.CounterKnockback);
            _states[id] = s;
        }
        int degrees = (int)MathF.Round(MathF.Atan2(dirY, dirX) * 180f / MathF.PI);
        _pendingEdits.Add(new EditOp(EditKind.Swing, degrees, 0, Peer: id, Data: (byte)item));
    }

    /// <summary>A creature's blow on a player, less what they wear takes off it (0.3.3: a Grablin Fur Cloak takes 1).</summary>
    public int Blocked(int id, int damage) =>
        _states.TryGetValue(id, out var st) && Canvas.Landmarks.Shelters(World, st) ? 0   // nobody is hurt on the altar (0.4.3)
        : Math.Max(0, damage - (_inventories.TryGetValue(id, out var inv) ? inv.Worn.Armor : 0));

    // ---------------------------------------------------------------- quests (0.5.2)

    readonly Dictionary<int, int> _questsSeen = new();

    /// <summary>Whether this world runs quests. Off for tests of other things, which count on a player's items being only what they put there.</summary>
    public bool Quests { get; set; } = QuestsByDefault;
    public static bool QuestsByDefault = true;

    /// <summary>Each tick: the quests of anyone whose items changed are brought up to date with them.</summary>
    void StepQuests()
    {
        if (!Quests || World.IsCanvas) return;
        foreach (var (id, inv) in _inventories)
        {
            if (_questsSeen.TryGetValue(id, out int seen) && seen == inv.Version && _questsSeenWith == QuestCatalog.All) continue;
            QuestsMoved(id, inv, QuestRules.Refresh(inv, out bool changed), changed);
        }
        _questsSeenWith = QuestCatalog.All;
    }
    IReadOnlyList<QuestDef>? _questsSeenWith;

    /// <summary>After the quest rules ran on a player: their experience, and the news to them if anything changed.</summary>
    void QuestsMoved(int id, Inventory inv, int xp, bool changed)
    {
        if (xp > 0 && _states.TryGetValue(id, out var s)) { Progression.Award(ref s, xp); _states[id] = s; }
        if (changed) { inv.QuestsChanged(); InventoryChanged?.Invoke(id); }
        _questsSeen[id] = inv.Version;
    }

    /// <summary>A player speaks with the NPC they stand by. Returns who spoke and what they said, or null with nobody near.</summary>
    public Speech? Talk(int id)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv) || s.Mode != PlayerMode.Walking) return null;
        if (Npcs.Near(World, s) is not { } npc) return null;
        if (!Quests || World.IsCanvas) return new Speech(npc.Id, npc.Idle);
        var before = new QuestLog();
        before.CopyFrom(inv.Quests);
        int version = inv.Version;
        int xp = QuestRules.Talk(inv, npc, out var speech);
        QuestsMoved(id, inv, xp, inv.Version != version || !before.SameAs(inv.Quests));
        return speech;
    }

    /// <summary>A player shows or hides a quest of theirs on the objective tracker.</summary>
    public void TrackQuest(int id, string quest, bool tracked)
    {
        if (!_inventories.TryGetValue(id, out var inv) || inv.Quests.Find(quest) is not { Complete: false } p || p.Tracked == tracked) return;
        inv.Quests.Set(p with { Tracked = tracked });
        QuestsMoved(id, inv, 0, true);
    }

    /// <summary>Something an objective counts happened to a player (a craft, a kill).</summary>
    void NoteForQuests(int id, ObjectiveKind kind, string what, int times)
    {
        if (Quests && _inventories.TryGetValue(id, out var inv) && QuestRules.Note(inv, kind, what, times)) inv.QuestsChanged();   // the next tick takes it from there
    }

    /// <summary>One player puts a talent point in a talent (0.4.1), if the tree's rules allow it.</summary>
    public void LearnTalent(int id, Talent talent)
    {
        if (!TalentTree.Exists((byte)talent) || !_states.TryGetValue(id, out var s)) return;
        if (TalentTree.Learn(ref s, talent)) _states[id] = s;
    }

    /// <summary>One player puts on an item from their inventory, in this slot or (with none) wherever it goes (0.3.3).</summary>
    public void Equip(int id, ItemId item, EquipSlot? slot = null)
    {
        if (!_inventories.TryGetValue(id, out var inv) || !_states.TryGetValue(id, out var s) || s.Mode == PlayerMode.Dead) return;
        if ((slot ?? inv.Worn.SlotFor(item)) is { } at && inv.Equip(at, item)) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player takes off what they wear in a slot, back into their inventory (0.3.3).</summary>
    public void Unequip(int id, EquipSlot slot)
    {
        if (_inventories.TryGetValue(id, out var inv) && inv.Unequip(slot)) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player eats or drinks one of an item. Nothing happens at full health, so none is wasted.</summary>
    public void Consume(int id, ItemId item)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (s.Mode != PlayerMode.Walking || !ItemCatalog.Exists(item)) return;
        var def = ItemCatalog.Get(item);
        if (!def.IsConsumable || def.Heals <= 0 || s.Health >= s.MaxHealth || !inv.Remove(item)) return;
        s.Health = Math.Min(s.MaxHealth, s.Health + def.Heals);
        _states[id] = s;
        InventoryChanged?.Invoke(id);
    }

    /// <summary>A baby Spork was born (its id): for a sound, or a cheer.</summary>
    public event Action<int>? MobBorn;

    /// <summary>
    /// One player holds a Grub Root out to a Spork in reach (Miller, 0.2.4): it eats it and goes into mating mode.
    /// Returns whether it took it.
    /// </summary>
    public bool FeedMob(int id, int mob)
    {
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return false;
        if (s.Mode != PlayerMode.Walking || !inv.Has(ItemId.GrubRoot) || !World.Mobs.Feed(mob, s, Clock.TotalDays)) return false;
        inv.Remove(ItemId.GrubRoot);
        InventoryChanged?.Invoke(id);
        return true;
    }

    /// <summary>One player takes the torch they picked back into their inventory.</summary>
    public void TakeAt(int id, Pick pick)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PickUpTorch(World, s, inv, pick, _pendingEdits);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player runs a wall from a cell along a hex axis.</summary>
    public void PlaceWall(int id, int q, int r, int level, int dir, int length, WallKind kind = WallKind.OakWall)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceWall(World, s, inv, q, r, level, dir, length, _pendingEdits, kind);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player takes up one piece of a tile's Oak Floor with a hatchet.</summary>
    public void TakeFloorPiece(int id, ItemId tool, int q, int r, int level, int piece)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        ItemUse.TakeFloorPiece(World, s, inv, tool, q, r, level, piece, _pendingEdits);
    }

    /// <summary>One player swaps the wall sections of a run for another kind.</summary>
    public void SwapWalls(int id, int q, int r, int level, int dir, int length, WallKind kind)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.SwapWalls(World, s, inv, q, r, level, dir, length, kind, _pendingEdits);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player hangs a door on the section from a cell toward a neighbour.</summary>
    public void PlaceDoor(int id, int q, int r, int level, int dir, DoorKind kind = DoorKind.OakDoor)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceDoor(World, s, inv, q, r, level, dir, _pendingEdits, kind);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player puts Oak Stairs in a cell, climbing toward a neighbour, or a piece of furniture turned that many sixths.</summary>
    public void PlaceStairs(int id, int q, int r, int level, int dir, ItemId item = ItemId.OakStairs)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceStairs(World, s, inv, q, r, level, dir, _states.Values, _pendingEdits, item);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player builds Oak Wall Stairs into a wall section.</summary>
    public void PlaceWallStairs(int id, int q, int r, int dir, int level, bool up, bool left, Wood wood = Wood.Oak)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceWallStairs(World, s, inv, q, r, dir, level, up, left, _pendingEdits, wood);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player lays Oak Floor over the area between two tiles.</summary>
    public void PlaceFloor(int id, int aq, int ar, int level, int bq, int br, int piece = 255, ItemId item = ItemId.OakFloor)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        if (piece <= ItemUse.WholeTile) ItemUse.PlaceFloorPiece(World, s, inv, aq, ar, level, piece, _pendingEdits, item);
        else ItemUse.PlaceFloor(World, s, inv, aq, ar, level, bq, br, _pendingEdits, item);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player puts down what they dragged out: an area of platforms or ground, or a pillar of blocks (0.5.2).</summary>
    public void PlaceDrag(int id, ItemId item, bool high, int aq, int ar, int level, int bq, int br, int toLevel)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        int before = inv.Version;
        ItemUse.PlaceDrag(World, s, inv, item, high, aq, ar, level, bq, br, toLevel, _states.Values, _pendingEdits);
        if (inv.Version != before) InventoryChanged?.Invoke(id);
    }

    /// <summary>One player opens, shuts or (take) takes down a door.</summary>
    public void UseDoor(int id, int q, int r, int level, int dir, bool take)
    {
        if (Sealed && take) return;   // doors open and shut in a dungeon, but stay where they hang
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        ItemUse.UseDoor(World, s, inv, q, r, dir, level, take, _pendingEdits);
    }

    /// <summary>One player lies down to sleep on the cot in cell (q, r, level).</summary>
    public void Sleep(int id, int q, int r, int level)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s)) return;
        if (!ItemUse.Sleep(World, ref s, q, r, level, _states.Where(kv => kv.Key != id).Select(kv => kv.Value))) return;
        _states[id] = s;
        _prevStates[id] = s;
    }

    /// <summary>
    /// A dead player chose where to come back (0.2.4): at the cot they last slept on, or at the origin (the start
    /// island). At a cot that is gone they come back at the origin.
    /// </summary>
    public void Respawn(int id, bool atCot)
    {
        if (!_states.TryGetValue(id, out var s) || s.Mode != PlayerMode.Dead) return;
        // In a dungeon there is one way back: the area's arrival point (checkpoints come later). Your cot is in another world.
        if (Sealed || !atCot || !PlayerSim.RespawnAtCot(ref s, World)) PlayerSim.Respawn(ref s, World);
        _buriedFor.Remove(id);
        SetState(id, s);
    }

    /// <summary>Someone dead is written to a save back on their feet: at their cot if it stands, else at the origin.</summary>
    PlayerState Revived(PlayerState s)
    {
        if (s.Mode != PlayerMode.Dead) return s;
        if (Sealed || !PlayerSim.RespawnAtCot(ref s, World)) PlayerSim.Respawn(ref s, World);
        return s;
    }

    /// <summary>How many players are asleep now.</summary>
    public int SleepingCount => _states.Values.Count(p => p.Mode == PlayerMode.Sleeping);

    /// <summary>
    /// Once at least half of everyone has been asleep for <see cref="SimConfig.SleepFadeSeconds"/> (the screen
    /// fades out meanwhile), the clock jumps on and the sleepers wake (Miller, 0.2.4): by day to the next dusk, by
    /// night to the next dawn (0.5.1).
    /// </summary>
    void SleepThroughNight()
    {
        if (!ItemUse.EnoughAsleep(SleepingCount, _states.Count)) { _asleepFor = 0; return; }
        _asleepFor += SimConfig.TickSeconds;
        if (_asleepFor < SimConfig.SleepFadeSeconds) return;
        _asleepFor = 0;
        // By day to the next dusk, by night to the next dawn (Miller, 0.5.1).
        float wake = ItemUse.WakeTime(Clock.TimeOfDay);
        Clock.Advance(ItemUse.UntilWake(Clock.TimeOfDay) * SimConfig.DayLengthSeconds);
        Clock.TimeOfDay = wake;   // exactly, whatever the float sums came to
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            if (s.Mode != PlayerMode.Sleeping) continue;
            s.Mode = PlayerMode.Walking;
            _states[id] = s;
        }
        _pendingEdits.Add(new EditOp(EditKind.Dawn, 0, 0));
    }

    /// <summary>One player crafts a recipe. Checked against what they really hold.</summary>
    public void Craft(int id, byte recipeId, int times = 1)
    {
        if (RecipeCatalog.Get(recipeId) is not { } recipe || !_inventories.TryGetValue(id, out var inv)) return;
        // Some recipes are only made at a crafting station: a Workbench near you (Miller, 0.2.4).
        _states.TryGetValue(id, out var s);
        if (recipe.Station != CraftStation.None && (!_states.ContainsKey(id) || !World.StationNear(recipe.Station, s.X, s.Y, s.Z))) return;
        times = Math.Max(1, times);
        // At a kiln each craft burns fuel: no more crafts than the fuel allows, and a puff of smoke (Miller, 0.2.4).
        (int Q, int R, int Level)? kiln = null;
        if (recipe.Station == CraftStation.Kiln)
        {
            if (ItemUse.FueledKiln(World, s) is not { } at) return;
            kiln = at;
            times = Math.Min(times, World.Edits.KilnAt(at.Q, at.R, at.Level).CraftsLeft);
        }
        float twice = _states.ContainsKey(id) ? s.Talents.DoubleCraftChance(recipe.Output.Id) : 0f;   // Craftiness (0.4.1)
        int made = Crafting.Craft(inv, recipe, times, twice, _rng);
        if (made <= 0) return;
        if (kiln is { } burn) ItemUse.BurnKiln(World, burn.Q, burn.R, burn.Level, made, _pendingEdits);
        NoteForQuests(id, ObjectiveKind.Craft, recipe.Output.Id.ToString(), made * recipe.Output.Count);
        InventoryChanged?.Invoke(id);
    }

    /// <summary>A player puts fuel in a Stone Kiln, takes unlit fuel out, or switches which fuel it lights (0.2.4).</summary>
    public void UseKiln(int id, int q, int r, int level, KilnAction action)
    {
        if (Sealed) return;   // a dungeon: nothing is dug, taken or built (0.5.1)
        if (!_states.TryGetValue(id, out var s) || !_inventories.TryGetValue(id, out var inv)) return;
        if (ItemUse.UseKiln(World, s, inv, q, r, level, action, _pendingEdits)) InventoryChanged?.Invoke(id);
    }

    /// <summary>Changes the world outright and tells everyone on the next tick (set-up and test scenes).</summary>
    public void ApplyEdit(EditOp op)
    {
        World.Edits.Apply(op);
        _pendingEdits.Add(op);
    }

    /// <summary>Note on this use's hit effects which tool made them, so everyone draws the right swing.</summary>
    void StampHits(int firstEdit, ItemId item)
    {
        for (int i = firstEdit; i < _pendingEdits.Count; i++)
            if (_pendingEdits[i].Kind is EditKind.ChopHit or EditKind.DigHit or EditKind.Shimmer) _pendingEdits[i] = _pendingEdits[i] with { Data = (byte)item };
    }

    // ---------------------------------------------------------------- tick

    /// <summary>
    /// One tick: everyone moves (the host by the input given here, the others
    /// by what they sent), the clock runs on by <paramref name="clockScale"/>
    /// ticks' worth of time, and the world settles.
    /// </summary>
    public void Step(float moveX, float moveY, bool jump, float clockScale = 1f, bool sprint = false, bool crouch = false)
    {
        if (World.IsCanvas) { StepCanvas(); return; }
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            _prevStates[id] = s;
            var input = id == HostId
                ? new InputFrame(++_hostInputSeq, moveX, moveY, jump, sprint, crouch)
                : _queues[id].Next();
            PlayerSim.Step(ref s, input, World, speedFactor: _inventories.TryGetValue(id, out var inv) ? inv.Worn.SpeedFactor : 1f);
            _states[id] = s;
        }
        StepQuests();

        // A cot taken up or broken is no longer anyone's spawn point. (Not in a dungeon: their cot is in another world.)
        foreach (var id in Sealed ? new List<int>() : _states.Keys.ToList())
        {
            var s = _states[id];
            if (!s.HasSpawn || PlayerSim.SpawnCotStands(World, s)) continue;
            s.HasSpawn = false;
            _states[id] = s;
        }

        float timeWas = Clock.TimeOfDay;
        if (Sealed) clockScale = 0f;   // no day or night in a dungeon: its light is what the designer set
        if (clockScale > 0f) Clock.Advance(SimConfig.TickSeconds * clockScale);
        if (_states.Count > 0) SleepThroughNight();
        // Past midnight, waking or sleeping: some of the nodes broken on Rocky islands are back (0.4.4).
        if (Clock.TimeOfDay < timeWas) ItemUse.RegrowNodes(World, _rng, _pendingEdits);
        Tick++;

        // Creatures turn up by day, amble, root and run.
        World.Mobs.Step(World, SimConfig.TickSeconds, _states, Mobs.IsDaylight(Clock), _held, Clock.TotalDays, Clock.IsNight);
        _pendingEdits.AddRange(World.Mobs.Edits);   // a Spork rooted a Grub Root up
        if (World.Mobs.Born != 0) MobBorn?.Invoke(World.Mobs.Born);
        // A Doom Dropper came down on someone: the health comes off, and they are shoved clear of it.
        foreach (var hit in World.Mobs.Hits)
        {
            if (!_states.TryGetValue(hit.Player, out var hs) || hs.Mode != PlayerMode.Walking) continue;
            if (Canvas.Landmarks.Shelters(World, hs)) continue;   // safe on the altar: no blow, no shove (0.4.3)
            hs.Health -= Blocked(hit.Player, hit.Damage);
            if (hs.Health <= 0) PlayerSim.Die(ref hs);
            else PlayerSim.Knockback(ref hs, World, hit.DirX, hit.DirY, hit.Knockback);
            _states[hit.Player] = hs;
        }

        // Dropped items fall, slide to players near them, and get picked up.
        World.Drops.Step(World, SimConfig.TickSeconds, _states, (peer, item, count) =>
        {
            if (!_inventories.TryGetValue(peer, out var inv)) return;
            inv.Add(item, count);
            InventoryChanged?.Invoke(peer);
        });
        if (World.Drops.Version != _dropsSeen) { _dropsSeen = World.Drops.Version; DropsChanged?.Invoke(); }

        if (!Sealed) ItemUse.GrowSaplings(World, Clock.TotalDays, _states.Values, _pendingEdits);

        // Gravel left hanging by this tick's digging comes down, on whoever is under it.
        _settled.Clear();
        for (int i = 0; i < _pendingEdits.Count; i++)
        {
            var op = _pendingEdits[i];
            if (op.Kind is not (EditKind.DigGround or EditKind.FillGround or EditKind.RemoveBlock) || !_settled.Add((op.Q, op.R))) continue;
            foreach (var fall in GravelFall.Settle(World, op.Q, op.R, _pendingEdits))
                foreach (var id in _states.Keys.ToList())
                {
                    var s = _states[id];
                    if (GravelFall.Hit(World, ref s, fall)) _states[id] = s;
                }
            // Torches that stood on, or hung from, what just went come loose.
            ItemUse.BreakLooseTorches(World, op.Q, op.R, _pendingEdits);
        }
        // Anyone buried runs out of air.
        foreach (var id in _states.Keys.ToList())
        {
            var s = _states[id];
            float air = _buriedFor.GetValueOrDefault(id);
            if (GravelFall.Suffocate(World, ref s, ref air, SimConfig.TickSeconds)) _states[id] = s;
            _buriedFor[id] = air;
        }

        if (!Sealed)
        {
            ItemUse.SproutGrass(World, Clock.TotalDays, _states.Values, _pendingEdits);
            if (Tick % SimConfig.GrassSpreadTicks == 0) GrassSpread.Minute(World, _states.Values, Tick / SimConfig.GrassSpreadTicks, _pendingEdits);
            ItemUse.GrowGrubs(World, Clock.TotalDays, _pendingEdits);
        }
        ItemUse.SettleFloors(World, _pendingEdits);
        ItemUse.SettleWallStairs(World, _pendingEdits);

        if (_pendingEdits.Count > 0)
        {
            EditsApplied?.Invoke(_pendingEdits);
            _pendingEdits.Clear();
        }
    }

    /// <summary>The world as of this tick, to send to every joined player.</summary>
    public Snapshot Snapshot() => new()
    {
        World = WorldId,
        Tick = Tick,
        TimeOfDay = Clock.TimeOfDay,
        Players = _states.Select(kv => new PlayerSnapshot(kv.Key, LastInputSeq(kv.Key), kv.Value,
            _inventories.TryGetValue(kv.Key, out var inv) && inv.Worn.Any ? inv.Worn.ToBytes() : null)).ToList(),
    };

    /// <summary>The world as it stands, to write to disk. Players who left are kept in it.</summary>
    /// <param name="elsewhere">Players of this world who are in one of the host's other worlds just now (a dungeon), as they are to be saved here.</param>
    public WorldSave ToSave(IEnumerable<PlayerSave>? elsewhere = null)
    {
        var save = WorldSave.Capture(World, Clock);
        if (elsewhere != null) save.Players.AddRange(elsewhere);
        foreach (var (id, s) in _states)
        {
            string name = _names.GetValueOrDefault(id, "");
            if (id != HostId && name.Length == 0) continue;   // nameless guests can't be matched up later
            save.Players.Add(WorldSave.PlayerOf(name, id == HostId, Revived(s), _inventories[id]));
        }
        foreach (var p in _away.Values)
            if (!save.Players.Exists(q => !q.IsHost && string.Equals(q.Name, p.Name, StringComparison.OrdinalIgnoreCase))) save.Players.Add(p);
        return save;
    }
}

/// <summary>
/// A player on their way from one of the host's worlds to another (0.5.1): who they are, how they stand and everything
/// they carry. See <see cref="HostSim.TakeOut"/> and <see cref="HostSim.PutIn"/>.
/// </summary>
public sealed record Traveller(int Id, PlayerState State, Inventory Inventory, string Name, ItemId Held, bool OffOut,
    HostInputQueue? Queue, bool Greeted, double LastUse);
