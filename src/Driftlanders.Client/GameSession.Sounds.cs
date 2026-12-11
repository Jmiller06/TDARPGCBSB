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
        TinkVolume = 0.5f, WhistleVolume = 0.6f, SlashVolume = 0.45f, MeatVolume = 0.7f, SquealVolume = 0.45f,
        AngryVolume = 0.65f, PlaceVolume = 0.6f;
    /// <summary>An edit list longer than this arrives in one go (a late join): played silently.</summary>
    const int QuietEditCount = 32;
    /// <summary>In the air at least this long and the landing thumps.</summary>
    const double LandAfterAir = 0.22;
    /// <summary>A fleeing Spork squeals about this often.</summary>
    const double FleeSquealEvery = 1.1;

    bool _quietEdits, _gotEdits;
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

    static Material MaterialOf(BlockKind kind) => kind switch
    {
        BlockKind.OakLog or BlockKind.OakBeam or BlockKind.OakPlatform => Material.Wood,
        BlockKind.Rock or BlockKind.IncendiumNode => Material.Stone,
        _ => Material.None,
    };

    /// <summary>Just before an edit lands: remember what it takes away.</summary>
    void BeforeEdit(EditOp op)
    {
        if (_world == null) return;
        var key = (op.Q, op.R, op.Level);
        if (op.Kind == EditKind.DigGround) _goneMaterial[key] = MaterialOf(_world.CellKind(op.Q, op.R, op.Level));
        else if (op.Kind == EditKind.RemoveBlock)
        {
            var block = op.Data != 0 ? (BlockKind)op.Data : _world.Edits.BlockAt(op.Q, op.R, op.Level);
            _goneBlock[key] = block;
            _goneMaterial[key] = MaterialOf(block);
        }
        if (_goneMaterial.Count > 256) { _goneMaterial.Clear(); _goneBlock.Clear(); }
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
            m = ItemCatalog.ToolOf(tool) switch { ToolKind.Axe => Material.Wood, ToolKind.Shovel => Material.Dirt, ToolKind.Pickaxe => Material.Stone, _ => Material.None };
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
            case EditKind.DigHit:
                HitSound(MaterialAt(op.Q, op.R, op.Level), at, (ItemId)op.Data);
                break;
            case EditKind.RemoveBlock:
            {
                // Blocks that come away in one hit make the hit's sound here; those that take several had a DigHit each.
                var gone = _goneBlock.GetValueOrDefault((op.Q, op.R, op.Level));
                if (MaterialOf(gone) == Material.Wood) Sfx.Play("chop", at, ChopVolume);
                else if (gone == BlockKind.Rock) Sfx.Play("tink", at, TinkVolume * 0.7f, 0.1f);
                break;
            }
            case EditKind.RemoveWall:
                Sfx.Play("chop", at, ChopVolume);
                break;
            case EditKind.PlaceBlock:
                if (MaterialOf((BlockKind)op.Data) == Material.Wood) Sfx.Play("place_wood", at, PlaceVolume);
                break;
            case EditKind.PlaceWall:
                Sfx.Play("place_wood", at, PlaceVolume);
                break;
            case EditKind.FillGround:
                if (MaterialOf((TileKind)op.Data) is var fill and (Material.Dirt or Material.Gravel))
                    Sfx.Play(fill == Material.Gravel ? "dig_gravel" : "dig_dirt", at, DigVolume * 0.6f);
                break;
            case EditKind.Swing:
                if (PosOf(op.Peer) is { } who) Sfx.Play("slash", who, SlashVolume, 0.1f);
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
        _feet[id] = (half, air, airSince, s.Mode);
    }

    // ------------------------------------------------------------ Sporks

    readonly Dictionary<int, (int Health, MobAct Act, double NextSqueal)> _mobHeard = new();

    void MobSounds(in Mob m, Vector2 at)
    {
        if (!_mobHeard.TryGetValue(m.Id, out var was))
        {
            _mobHeard[m.Id] = (m.Health, m.Act, 0);
            return;
        }
        double next = was.NextSqueal;
        bool striking = m.Act == MobAct.Strike && was.Act != MobAct.Strike;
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
        _mobHeard[m.Id] = (m.Health, m.Act, next);
    }

    /// <summary>A Spork left the list: one that was hurt and close by was killed (the far-off ones are just forgotten).</summary>
    void MobGone(int id, Vector2 at)
    {
        if (_mobHeard.Remove(id, out var was) && was.Health < Mobs.SporkHealth && Sfx.Listener is { } ear && Vector2.Distance(ear, at) < Sfx.HearRange)
        {
            Sfx.Play("hit_meat", at, MeatVolume);
            Sfx.Play("spork_squeal", at, SquealVolume, 0.15f);
        }
    }
}
