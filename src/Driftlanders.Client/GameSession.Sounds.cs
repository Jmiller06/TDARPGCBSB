using System;
using System.Collections.Generic;
using Driftlanders.Core.Items;
using Driftlanders.Core.Sim;
using Driftlanders.Core.World;
using Microsoft.Xna.Framework;

namespace Driftlanders.Client;

/// <summary>When to play which sound: edits (hits, digging, placing), footsteps and falls, and the Sporks.</summary>
public sealed partial class GameSession
{
    /// <summary>What a tool hit sounds like.</summary>
    enum Material : byte { None, Wood, Dirt, Gravel, Stone }

    // How loud each thing is (Sfx.Volume scales them all).
    const float StepVolume = 0.22f, SprintStepVolume = 0.5f, LandVolume = 0.65f, ChopVolume = 0.7f, DigVolume = 0.6f,
        TinkVolume = 0.5f, WhistleVolume = 0.6f, SlashVolume = 0.35f, MeatVolume = 0.7f, SquealVolume = 0.45f,
        AngryVolume = 0.65f, PlaceVolume = 0.6f, CraftVolume = 0.55f, HurtVolume = 0.7f, PickupVolume = 0.45f,
        EatVolume = 0.6f, BreakVolume = 0.55f, TreeFallVolume = 0.75f, GravelFallVolume = 0.65f, PlantVolume = 0.55f,
        TorchVolume = 0.55f, RespawnVolume = 0.5f, DeathVolume = 0.7f, GruntVolume = 0.35f, RootVolume = 0.3f,
        WindVolume = 0.22f, FireVolume = 0.4f, BirdVolume = 0.3f, CricketVolume = 0.25f;
    /// <summary>An edit list longer than this arrives in one go (a late join): played silently.</summary>
    const int QuietEditCount = 32;
    const float LullabyVolume = 0.7f;
    /// <summary>In the air at least this long and the landing thumps.</summary>
    const double LandAfterAir = 0.22;
    /// <summary>A fleeing Spork squeals about this often.</summary>
    const double FleeSquealEvery = 1.1;

    bool _quietEdits, _gotEdits;
    float _soundDt;
    double _craftedAt = -10;
    /// <summary>When the last tool hit on a cell was heard: the cell coming out just after it crumbles.</summary>
    readonly Dictionary<(int, int, int), double> _hitAt = new();
    /// <summary>Columns that just lost a cell of gravel: gravel filled in there this moment fell.</summary>
    readonly Dictionary<(int, int), double> _gravelLeft = new();
    /// <summary>What the last edit to take a cell away took: the host's final hit is heard after the cell is gone.</summary>
    readonly Dictionary<(int, int, int), Material> _goneMaterial = new();
    readonly Dictionary<(int, int, int), BlockKind> _goneBlock = new();

    static Material MaterialOf(TileKind kind) => kind switch
    {
        TileKind.Sky => Material.None,
        TileKind.Gravel => Material.Gravel,
        _ when kind.IsSoil() => Material.Dirt,
        _ => Material.Stone,
    };

    static Material MaterialOf(BlockKind kind) => BlockCatalog.Find(kind)?.Sound switch
    {
        Core.World.HitSound.Wood => Material.Wood,
        Core.World.HitSound.Stone => Material.Stone,
        _ => Material.None,
    };

    /// <summary>Just before an edit lands: remember what it takes away.</summary>
    void BeforeEdit(EditOp op)
    {
        if (_world == null) return;
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.DigGround)
        {
            var m = MaterialOf(_world.CellKind(op.Q, op.R, op.Level));
            _goneMaterial[key] = m;
            if (m == Material.Gravel) _gravelLeft[(op.Q, op.R)] = _now;
        }
        else if (op.Kind == EditKind.RemoveBlock)
        {
            var block = op.Data != 0 ? (BlockKind)op.Data : _world.Edits.BlockAt(op.Q, op.R, op.Level);
            _goneBlock[key] = block;
            _goneMaterial[key] = MaterialOf(block);
        }
        if (_goneMaterial.Count > 256) { _goneMaterial.Clear(); _goneBlock.Clear(); _hitAt.Clear(); _gravelLeft.Clear(); }
    }

    Material MaterialAt(int q, int r, int level)
    {
        if (_world == null) return Material.None;
        var block = _world.Edits.BlockAt(q, r, level);
        if (block != BlockKind.None) return MaterialOf(block);
        var m = MaterialOf(_world.CellKind(q, r, level));
        return m != Material.None ? m : _goneMaterial.GetValueOrDefault((q, r, level));
    }

    static Vector2 HexSpot(int q, int r) { var (x, y) = Hex.Center(q, r); return new Vector2(x, y); }

    void HitSound(Material m, Vector2 at, ItemId tool)
    {
        if (m == Material.None)
            m = ItemCatalog.ToolOf(tool) switch { ToolKind.Axe => Material.Wood, ToolKind.Shovel or ToolKind.Hoe => Material.Dirt, ToolKind.Pickaxe => Material.Stone, _ => Material.None };
        switch (m)
        {
            case Material.Wood: Sfx.Play("chop", at, ChopVolume); break;
            case Material.Dirt: Sfx.Play("dig_dirt", at, DigVolume); break;
            case Material.Gravel: Sfx.Play("dig_gravel", at, DigVolume); break;
            case Material.Stone: Sfx.Play("tink", at, TinkVolume, 0.08f); break;
        }
    }

    void EditSound(EditOp op)
    {
        if (_quietEdits || _world == null) return;
        var at = HexSpot(op.Q, op.R);
        switch (op.Kind)
        {
            case EditKind.ChopHit:
                Sfx.Play("chop", at, ChopVolume);
                break;
            case EditKind.Shimmer:
                // A clear ring, higher than stone's tink: it will never give (0.4.2).
                Sfx.Play("tink", at, TinkVolume, 0.02f);
                break;
            case EditKind.DigHit:
                HitSound(MaterialAt(op.Q, op.R, op.Level), at, (ItemId)op.Data);
                _hitAt[(op.Q, op.R, op.Level)] = _now;
                break;
            case EditKind.DigGround:
                // Dug out by a tool (not gravel sliding down): it crumbles loose.
                if (_hitAt.Remove((op.Q, op.R, op.Level), out var hit) && _now - hit < 0.2) Sfx.Play("block_break", at, BreakVolume, 0.08f);
                break;
            case EditKind.RemoveTree:
                Sfx.Play("tree_fall", at, TreeFallVolume, 0.04f);
                break;
            case EditKind.PlantSapling:
                Sfx.Play("plant_sapling", at, PlantVolume);
                break;
            case EditKind.RemoveBlock:
            {
                // Blocks that come away in one hit make the hit's sound here; those that take several had a DigHit each.
                var gone = _goneBlock.GetValueOrDefault((op.Q, op.R, op.Level));
                if (MaterialOf(gone) == Material.Wood) Sfx.Play("chop", at, ChopVolume);
                else if (gone == BlockKind.Rock) Sfx.Play("tink", at, TinkVolume * 0.7f, 0.1f);
                else if (gone.IsNode() && !gone.HidesHermit()) Sfx.Play("block_break", at, BreakVolume, 0.08f);
                break;
            }
            case EditKind.RemoveWall:
                Sfx.Play("chop", at, ChopVolume);
                break;
            case EditKind.PlaceBlock:
                if (MaterialOf((BlockKind)op.Data) == Material.Wood) Sfx.Play("place_wood", at, PlaceVolume);
                else if (((BlockKind)op.Data).IsTorch()) Sfx.Play("torch_place", at, TorchVolume);
                break;
            case EditKind.PlaceWall:
                Sfx.Play("place_wood", at, PlaceVolume);
                break;
            case EditKind.FillGround:
                if ((TileKind)op.Data == TileKind.Gravel && _gravelLeft.TryGetValue((op.Q, op.R), out var left) && left == _now)
                    Sfx.Play("gravel_fall", at, GravelFallVolume, 0.06f);
                else if (MaterialOf((TileKind)op.Data) is var fill and (Material.Dirt or Material.Gravel))
                    Sfx.Play(fill == Material.Gravel ? "dig_gravel" : "dig_dirt", at, DigVolume * 0.6f);
                break;
            case EditKind.Swing:
                if (PosOf(op.Peer) is { } who) Sfx.Play("slash", who, SlashVolume, 0.1f);
                break;
            case EditKind.Dawn:
                // The night was slept away: a soft lullaby as the screen comes back up (Miller, 0.2.4). Everyone hears it.
                Sfx.Play("lullaby", LullabyVolume, 0f);
                break;
        }
    }

    /// <summary>Where a player is now, as best this machine knows.</summary>
    Vector2? PosOf(int id)
    {
        if (_host != null) return _host.States.TryGetValue(id, out var s) ? new Vector2(s.X, s.Y) : null;
        if (id == _myId && _prediction != null) return new Vector2(_prediction.State.X, _prediction.State.Y);
        return _remoteHistory.TryGetValue(id, out var h) && h.Count > 0 ? new Vector2(h[^1].State.X, h[^1].State.Y) : null;
    }

    // ------------------------------------------------------------ feet

    readonly Dictionary<int, (int Half, bool Air, double AirSince, PlayerMode Mode)> _feet = new();

    /// <summary>Footsteps on each footfall of the walk cycle, a thump on landing, a whistle falling into the sky.</summary>
    void MoveSounds(int id, in PlayerVisual v)
    {
        var s = v.State;
        bool air = !s.OnGround && s.Mode == PlayerMode.Walking;
        int half = v.Walk < 0f ? -1 : (int)(v.Walk * 2f);
        if (!_feet.TryGetValue(id, out var was))
        {
            _feet[id] = (half, air, _now, s.Mode);
            return;
        }
        var at = v.WorldPos;
        // The walk cycle has two footfalls, at its start and halfway.
        if (half >= 0 && was.Half >= 0 && half != was.Half && !s.Crouched)
            Sfx.Play("step", at, s.Sprinting ? SprintStepVolume : StepVolume, 0.1f);
        double airSince = air && !was.Air ? _now : was.AirSince;
        if (was.Air && !air && s.Mode == PlayerMode.Walking && _now - was.AirSince >= LandAfterAir)
            Sfx.Play("land", at, LandVolume, 0.08f);
        if (s.Mode == PlayerMode.Falling && was.Mode != PlayerMode.Falling)
            Sfx.Play("fall_whistle", id == _myId ? null : at, WhistleVolume, 0.03f);
        else if (s.Mode == PlayerMode.Walking && was.Mode is PlayerMode.Falling or PlayerMode.Dead)
            Sfx.Play("respawn", at, RespawnVolume, 0f);
        // Dying (0.2.4): a thump and a low sting; your own is louder and not placed.
        if (s.Mode == PlayerMode.Dead && was.Mode != PlayerMode.Dead)
            Sfx.Play("you_died", id == _myId ? null : at, id == _myId ? DeathVolume : DeathVolume * 0.6f, 0f);
        _feet[id] = (half, air, airSince, s.Mode);
    }

    // ------------------------------------------------------------ Sporks

    readonly Dictionary<int, (int Health, MobAct Act, double NextSqueal, double NextGrunt)> _mobHeard = new();

    void MobSounds(in Mob m, Vector2 at)
    {
        if (m.Kind == MobKind.DoomDropper) { DoomSounds(m, at); return; }
        if (m.Kind == MobKind.Grablin) { GrablinSounds(m, at); return; }
        if (m.Kind == MobKind.StoneHermit) { HermitSounds(m, at); return; }
        if (m.Kind == MobKind.Herald) return;   // the Herald is silent (0.4.3)
        if (!_mobHeard.TryGetValue(m.Id, out var was))
        {
            _mobHeard[m.Id] = (m.Health, m.Act, 0, _now + 2 + Random.Shared.NextDouble() * 8);
            return;
        }
        double next = was.NextSqueal;
        // The angry squeal on a counter, and on a boar turning to charge (0.3.3).
        bool striking = m.Act is MobAct.Strike or MobAct.Charge && was.Act != m.Act;
        if (m.Health < was.Health)
        {
            Sfx.Play("hit_meat", at, MeatVolume);
            if (!striking) Sfx.Play("spork_squeal", at, SquealVolume, 0.1f);
            next = _now + FleeSquealEvery;
        }
        if (striking)
        {
            Sfx.Play("spork_angry", at, AngryVolume, 0.06f);
            next = _now + FleeSquealEvery;
        }
        if (m.Act == MobAct.Flee && _now >= next)
        {
            Sfx.Play("spork_squeal", at, SquealVolume * 0.8f, 0.12f);
            next = _now + FleeSquealEvery * (0.8 + Random.Shared.NextDouble() * 0.5);
        }
        double grunt = was.NextGrunt;
        if (m.Act == MobAct.Root && was.Act != MobAct.Root) Sfx.Play("spork_rooting", at, RootVolume, 0.1f);
        else if (m.Act is MobAct.Idle or MobAct.Wander && _now >= grunt)
        {
            Sfx.Play("spork_grunt", at, GruntVolume, 0.12f);
            grunt = _now + 5 + Random.Shared.NextDouble() * 9;
        }
        _mobHeard[m.Id] = (m.Health, m.Act, next, grunt);
    }

    readonly Dictionary<int, (int Health, MobAct Act, float Hurt)> _doomHeard = new();
    const float DoomScreamVolume = 0.8f, DoomLandVolume = 1f, DoomHopVolume = 0.55f, DoomHitVolume = 0.8f;

    /// <summary>A Doom Dropper: the long scream as it starts down (a whistle before 0.3.3), the slam of each landing, and stone under a tool.</summary>
    void DoomSounds(in Mob m, Vector2 at)
    {
        if (!_doomHeard.TryGetValue(m.Id, out var was))
        {
            // The whistle is the warning: it is heard as loud as if it were beside you, wherever up there it is.
            if (m.Act == MobAct.Fall && m.Air > DoomDropper.FallHeight * 0.8f) Sfx.Play("doom_scream", at, DoomScreamVolume, 0f);
            _doomHeard[m.Id] = (m.Health, m.Act, m.Hurt);
            return;
        }
        if (was.Act == MobAct.Fall && m.Act != MobAct.Fall) Sfx.Play("doom_land", at, DoomLandVolume, 0.04f);
        else if (was.Act == MobAct.Hop && m.Act != MobAct.Hop && m.Act != MobAct.Plunge) Sfx.Play("doom_land", at, DoomHopVolume, 0.1f);
        if (m.Act == MobAct.Plunge && was.Act != MobAct.Plunge) Sfx.Play("fall_whistle", at, 0.5f, 0.03f);
        if (m.Health < was.Health) { Sfx.Play("tink", at, DoomHitVolume); Sfx.Play("doom_crack", at, DoomHitVolume, 0.1f); }
        else if (m.Hurt < was.Hurt && m.Act == MobAct.Knocked) Sfx.Play("tink", at, DoomHitVolume * 0.8f, 0.15f);
        _doomHeard[m.Id] = (m.Health, m.Act, m.Hurt);
    }

    readonly Dictionary<int, (int Health, MobAct Act, float Hurt)> _hermitHeard = new();
    const float HermitClackVolume = 0.7f, HermitScuttleVolume = 0.35f, HermitHitVolume = 0.8f;

    /// <summary>A Stone Hermit (0.4.4): stone cracking as it gets up, claws clacking as it charges and snaps, a patter of legs with each burst.</summary>
    void HermitSounds(in Mob m, Vector2 at)
    {
        bool first = !_hermitHeard.TryGetValue(m.Id, out var was);
        if (first || m.Act != was.Act)
            switch (m.Act)
            {
                case MobAct.Rise: Sfx.Play("doom_crack", at, HermitHitVolume, 0.1f); break;
                case MobAct.Charge or MobAct.Snap: Sfx.Play("hermit_clack", at, HermitClackVolume, 0.08f); break;
                case MobAct.Scuttle: Sfx.Play("hermit_scuttle", at, HermitScuttleVolume, 0.12f); break;
            }
        if (!first && m.Health < was.Health) { Sfx.Play("tink", at, TinkVolume, 0.08f); Sfx.Play("doom_crack", at, HermitHitVolume * 0.6f, 0.15f); }
        else if (!first && m.Hurt < was.Hurt) Sfx.Play("tink", at, TinkVolume * 0.7f, 0.15f);   // glanced off
        _hermitHeard[m.Id] = (m.Health, m.Act, m.Hurt);
    }

    readonly Dictionary<int, (int Health, MobAct Act, double NextCall)> _grablinHeard = new();
    const float CackleVolume = 0.45f, EvilCackleVolume = 0.6f, DelightVolume = 0.6f, GrablinPainVolume = 0.6f, PoofVolume = 0.7f;

    /// <summary>
    /// A Night Grablin (0.3.2): high cackles now and then as it prowls, more sinister ones once it has a player in
    /// its sights, a squeal of delight as it snatches something, giggles as it runs round with it, shrieks of pain
    /// as it bolts, and a puff at dawn.
    /// </summary>
    void GrablinSounds(in Mob m, Vector2 at)
    {
        if (!_grablinHeard.TryGetValue(m.Id, out var was))
        {
            _grablinHeard[m.Id] = (m.Health, m.Act, _now + 1 + Random.Shared.NextDouble() * 5);
            return;
        }
        double next = was.NextCall;
        bool hunting = m.Act is MobAct.Stalk or MobAct.Lunge or MobAct.Retreat;
        if (m.Health < was.Health)
        {
            Sfx.Play("hit_meat", at, MeatVolume * 0.8f);
            Sfx.Play("grablin_pain", at, GrablinPainVolume, 0.08f);
            next = _now + 0.8;
        }
        else if (m.Act == MobAct.Grab && was.Act != MobAct.Grab) { Sfx.Play("grablin_delight", at, DelightVolume, 0.06f); next = _now + 1.5; }
        else if (m.Act == MobAct.Poof && was.Act != MobAct.Poof) Sfx.Play("grablin_poof", at, PoofVolume, 0.1f);
        else if (hunting && !(was.Act is MobAct.Stalk or MobAct.Lunge or MobAct.Retreat)) { Sfx.Play("grablin_cackle_evil", at, EvilCackleVolume, 0.05f); next = _now + 3 + Random.Shared.NextDouble() * 3; }
        else if (_now >= next)
        {
            switch (m.Act)
            {
                case MobAct.Flee: Sfx.Play("grablin_pain", at, GrablinPainVolume * 0.8f, 0.1f); next = _now + 0.7 + Random.Shared.NextDouble() * 0.5; break;
                case MobAct.Joy: Sfx.Play("grablin_cackle", at, CackleVolume * 1.2f, 0.1f); next = _now + 2 + Random.Shared.NextDouble() * 2; break;
                case MobAct.Stalk or MobAct.Lunge or MobAct.Retreat: Sfx.Play("grablin_cackle_evil", at, EvilCackleVolume, 0.06f); next = _now + 3 + Random.Shared.NextDouble() * 3; break;
                case MobAct.Poof or MobAct.Grab: break;
                default: Sfx.Play("grablin_cackle", at, CackleVolume, 0.1f); next = _now + 6 + Random.Shared.NextDouble() * 8; break;
            }
        }
        _grablinHeard[m.Id] = (m.Health, m.Act, next);
    }

    /// <summary>A Spork left the list: one that was hurt and close by was killed (the far-off ones are just forgotten).</summary>
    void MobGone(int id, Vector2 at)
    {
        // A Grablin that was hurt and close by, and not off in a puff, was killed.
        if (_grablinHeard.Remove(id, out var grablin))
        {
            if (grablin.Act != MobAct.Poof && grablin.Health < Grablin.MaxHealth && Sfx.Listener is { } by && Vector2.Distance(by, at) < Sfx.HearRange)
            {
                Sfx.Play("hit_meat", at, MeatVolume * 0.8f);
                Sfx.Play("grablin_pain", at, GrablinPainVolume, 0.15f);
            }
            return;
        }
        // A Stone Hermit close by and gone was broken open (one far off was just forgotten).
        if (_hermitHeard.Remove(id))
        {
            if (Sfx.Listener is { } close && Vector2.Distance(close, at) < Sfx.HearRange) Sfx.Play("doom_break", at, 0.7f, 0.08f);
            return;
        }
        // A Doom Dropper that was on the ground near you and is gone was broken up.
        if (_doomHeard.Remove(id, out var doom))
        {
            if (doom.Act is not (MobAct.Plunge or MobAct.Fall) && Sfx.Listener is { } near && Vector2.Distance(near, at) < Sfx.HearRange) Sfx.Play("doom_break", at, 0.9f, 0.05f);
            return;
        }
        if (_mobHeard.Remove(id, out var was) && was.Health < Spork.MaxHealth && Sfx.Listener is { } ear && Vector2.Distance(ear, at) < Sfx.HearRange)
        {
            Sfx.Play("hit_meat", at, MeatVolume);
            Sfx.Play("spork_squeal", at, SquealVolume, 0.15f);
        }
    }

    // ------------------------------------------------------------ around you

    int _lastItems = -1;
    int _lastLevel;
    const float LevelUpVolume = 0.7f;
    int _lastSpam;
    double _nextBird, _nextCricket, _nextFireScan;
    float _fireLevel;
    float _lastTimeOfDay = -1f;

    /// <summary>Every frame: noon music, pickups and eating, the wind, nearby torch fire, birds by day and crickets by night.</summary>
    void WorldSounds()
    {
        if (_world == null) return;
        float dt = _soundDt;

        // "Adrift" plays at noon every day (Miller, 0.2.2).
        float tod = Clock.TimeOfDay;
        if (_lastTimeOfDay >= 0f && _lastTimeOfDay < 0.5f && tod >= 0.5f && tod - _lastTimeOfDay < 0.25f) Music.Play("Adrift");
        _lastTimeOfDay = tod;

        // Something new in the bag that wasn't crafted: picked up. Raw Spam gone: eaten.
        int items = 0;
        foreach (var row in MyInventory.Rows) items += row.Count;
        int spam = MyInventory.Count(ItemId.RawSpam);
        if (_lastItems >= 0 && _now > 1.0)
        {
            if (spam < _lastSpam) Sfx.Play("eat", EatVolume, 0.05f);
            else if (items > _lastItems && _now - _craftedAt > 1.0) Sfx.Play("pickup", PickupVolume, 0.08f);
        }
        _lastItems = items;
        _lastSpam = spam;

        // Gone up a level (0.3.2): a chime and a line in the chat.
        if (MyState is { } who)
        {
            int level = who.Level;
            if (_lastLevel > 0 && level > _lastLevel)
            {
                Sfx.Play("level_up", LevelUpVolume, 0f);
                AddChat(0, $"Level up! You are level {level}. Max health {who.MaxHealth}.");
            }
            _lastLevel = level;
        }

        if (MyState is not { } me) { Sfx.Loop("ambient_wind", 0f, dt); Sfx.Loop("torch_crackle", 0f, dt); return; }
        var (q, r) = Hex.FromPixel(me.X, me.Y);
        int surface = _world.NaturalHeight(q, r);
        bool under = surface != IslandWorld.NoGround && me.Z < surface - 1.5f;

        // Wind: always there in the open, stronger the higher you stand, muffled underground.
        float wind = under ? WindVolume * 0.3f : WindVolume * (1f + Math.Clamp(me.Z, 0f, 10f) * 0.08f);
        Sfx.Loop("ambient_wind", Math.Min(wind, 0.5f), dt);

        // Fire: the nearest torch within six hexes, louder the closer (looked for a few times a second).
        if (_now >= _nextFireScan)
        {
            _nextFireScan = _now + 0.3;
            float best = float.MaxValue;
            const int R = 6;
            for (int dq = -R; dq <= R; dq++)
                for (int dr = Math.Max(-R, -dq - R); dr <= Math.Min(R, -dq + R); dr++)
                    foreach (var (level, kind) in _world.Edits.BlocksIn(q + dq, r + dr))
                    {
                        if (!kind.IsTorch() || MathF.Abs(level - me.Z) > 4f) continue;
                        var (tx, ty) = Hex.Center(q + dq, r + dr);
                        best = MathF.Min(best, Vector2.Distance(new Vector2(tx, ty), new Vector2(me.X, me.Y)));
                    }
            const float FireReach = 120f;
            _fireLevel = best < FireReach ? FireVolume * (1f - best / FireReach) : 0f;
        }
        Sfx.Loop("torch_crackle", _fireLevel, dt);

        // Birds by day and crickets by night, now and then, on the surface only.
        float light = Clock.SkyBrightness;
        if (!under && light > 0.7f && _now >= _nextBird)
        {
            if (_nextBird > 0) Sfx.Play("ambient_day_birds", BirdVolume, 0.1f);
            _nextBird = _now + 8 + Random.Shared.NextDouble() * 12;
        }
        if (!under && light < 0.2f && _now >= _nextCricket)
        {
            if (_nextCricket > 0) Sfx.Play("ambient_night_crickets", CricketVolume, 0.05f);
            _nextCricket = _now + 4 + Random.Shared.NextDouble() * 6;
        }
    }
}
