using System;
using System.Collections.Generic;
using System.IO;
using Driftlanders.Core.Items;
using Driftlanders.Core.World;

namespace Driftlanders.Core.Sim;

/// <summary>Every kind of creature. Values go over the network: only append.</summary>
public enum MobKind : byte { Spork = 1, DoomDropper = 2, Grablin = 3, Herald = 4, StoneHermit = 5 }

/// <summary>What a creature is doing right now. Values go over the network: only append.</summary>
public enum MobAct : byte
{
    Idle = 0, Wander = 1, Root = 2, Flee = 3,
    /// <summary>Lunging at whoever just hit it from the front; it runs as soon as this is over.</summary>
    Strike = 4,
    /// <summary>Doom Dropper: coming down out of the sky on someone.</summary>
    Fall = 5,
    /// <summary>Doom Dropper: dazed after landing on nobody.</summary>
    Stunned = 6,
    /// <summary>Doom Dropper: in the air of a hop.</summary>
    Hop = 7,
    /// <summary>Doom Dropper: sent sliding by a blow that could not hurt it.</summary>
    Knocked = 8,
    /// <summary>Doom Dropper: gone over an edge, dropping out of the world.</summary>
    Plunge = 9,
    /// <summary>Spork: trotting after someone who holds a Grub Root (0.2.4).</summary>
    Follow = 10,
    /// <summary>Spork: standing over a Grub Root it rooted up; it eats it when the time runs out, if it is still there.</summary>
    Eye = 11,
    /// <summary>Spork in mating mode: going to another that is too.</summary>
    Court = 12,
    /// <summary>Night Grablin (0.3.2): going for an item lying on the ground.</summary>
    Seek = 13,
    /// <summary>Night Grablin: squealing with delight over the item it just snatched up.</summary>
    Grab = 14,
    /// <summary>Night Grablin: running round in circles with its prize.</summary>
    Joy = 15,
    /// <summary>Night Grablin: creeping round a player to get at their back.</summary>
    Stalk = 16,
    /// <summary>Night Grablin: darting in to strike.</summary>
    Lunge = 17,
    /// <summary>Night Grablin: backing off after a strike, before it comes round again.</summary>
    Retreat = 18,
    /// <summary>Night Grablin: scurrying out of torch light.</summary>
    Shun = 19,
    /// <summary>Night Grablin: vanishing in a puff of dust at dawn.</summary>
    Poof = 20,
    /// <summary>Spork boar (0.3.3): charging back at whoever hit it.</summary>
    Charge = 21,
    /// <summary>Stone Hermit (0.4.4): just struck, its legs, eyes and claws coming out from under the stone.</summary>
    Rise = 22,
    /// <summary>Stone Hermit: a short sideways burst, face to its foe.</summary>
    Scuttle = 23,
    /// <summary>Stone Hermit: snapping its claws at whoever just struck its face.</summary>
    Snap = 24,
}

/// <summary>A creature hurt a player this tick: the host takes the health off and shoves them.</summary>
public readonly record struct MobHit(int Player, int Damage, float DirX, float DirY, float Knockback);

/// <summary>What one tick gives a creature to go by: the world, the time step, the players and what they hold, and the clock.</summary>
public readonly record struct MobTick(IslandWorld World, float Dt, IReadOnlyDictionary<int, PlayerState> Players,
    IReadOnlyDictionary<int, ItemId>? Held, double NowDays, bool Daylight = true);

/// <summary>What became of a creature in the arc of a swing.</summary>
public enum BlowResult : byte
{
    /// <summary>Out of its reach after all (still up in the air, say): it doesn't count as hit.</summary>
    Untouched,
    Hit,
    /// <summary>Hit, and that was the end of it: it leaves the world.</summary>
    Killed,
}

/// <summary>
/// One swing of a weapon as it reaches one creature. The creature reads the first part and adds what it does
/// back to the swinger to the second.
/// </summary>
public struct Blow
{
    public IslandWorld World;
    public int Damage;
    /// <summary>What is swung. Only a pickaxe hurts a Doom Dropper; anything else just sends it sliding.</summary>
    public ToolKind Tool;
    /// <summary>Which way the swing points (unit vector).</summary>
    public float DirX, DirY;
    /// <summary>Who swings (a player id; 0 when nobody in particular).</summary>
    public int Player;
    /// <summary>From the swinger to this creature, and how far that is.</summary>
    public float Dx, Dy, Dist;

    /// <summary>Health the creatures that struck back cost the swinger, in all.</summary>
    public int Counter;
    /// <summary>Which way those blows shove the swinger (summed; the herd makes it a unit vector).</summary>
    public float KnockX, KnockY;
    /// <summary>How far they shove, where a creature shoves harder than a Spork does (the hardest counts).</summary>
    public float KnockDistance;

    /// <summary>Away from the swinger; straight down the swing when they stand on top of the creature.</summary>
    public readonly (float X, float Y) Away => Dist > 0.5f ? (Dx / Dist, Dy / Dist) : (DirX, DirY);
}

/// <summary>
/// A creature in the world (0.3: a class for each kind, where 0.2 had one struct with every kind's fields).
/// Position is its feet, in world pixels; Z in levels. What every creature has is here; what only one kind
/// has (a Spork's mating mode, a Doom Dropper's target) is in that kind's class, with its rules.
///
/// Only the host runs <see cref="Step"/> and <see cref="TakeBlow"/>. Everyone else gets the list from the host
/// a few times a second and just draws it. A creature is one live object that changes from tick to tick: to
/// keep how one was, take a <see cref="Copy"/>.
/// </summary>
public abstract class Mob
{
    public int Id;
    public abstract MobKind Kind { get; }
    public float X, Y, Z;
    /// <summary>Which way it looks and walks. Unit vector.</summary>
    public float FaceX, FaceY;
    public int Health;
    public MobAct Act;
    /// <summary>Seconds left of what it is doing.</summary>
    public float ActTime;
    /// <summary>Seconds since it was last hit (large if never), for the flash.</summary>
    public float Hurt;
    /// <summary>How far it is up in the air, in world pixels above the ground at Z (a Doom Dropper falling or hopping).</summary>
    public float Air;

    /// <summary>The health one of these starts with.</summary>
    public abstract int FullHealth { get; }

    /// <summary>What killing it is worth (0.3.2).</summary>
    public virtual int Experience => Progression.XpFor(Kind);

    /// <summary>Kept however far everyone goes (one the players have had a hand in). Others are forgotten when nobody is near.</summary>
    public virtual bool Kept => false;

    /// <summary>How this one stands now, as a separate object that the game goes on without.</summary>
    public Mob Copy() => (Mob)MemberwiseClone();

    /// <summary>Host: one tick of its life. False when it is gone from the world.</summary>
    internal abstract bool Step(Mobs herd, in MobTick t);

    /// <summary>Host: a swing reaches it.</summary>
    internal abstract BlowResult TakeBlow(Mobs herd, ref Blow blow);

    /// <summary>The two spare bits of the act byte the host sends, for what else a kind has to show (see <see cref="Mobs.Encode"/>).</summary>
    protected internal virtual int WireFlags => 0;

    /// <summary>Client: takes what the host's flags say.</summary>
    protected internal virtual void ReadWireFlags(int flags) { }

    /// <summary>The spare 16 bits the host sends: how high up it is, for most kinds (see <see cref="Mobs.Encode"/>).</summary>
    protected internal virtual ushort WireAux => (ushort)Math.Clamp((int)MathF.Round(Air), 0, ushort.MaxValue);

    /// <summary>Client: takes what the host sent in <see cref="WireAux"/>.</summary>
    protected internal virtual void ReadWireAux(ushort value) => Air = value;
}

/// <summary>
/// Makes creatures (0.3). Every place a creature comes into being goes through here: spawning, a baby being
/// born, a saved world loading, the host's list arriving. To add a kind of creature: append it to
/// <see cref="MobKind"/>, write its class, and add its line here.
/// </summary>
public static class MobFactory
{
    static readonly Dictionary<MobKind, Func<Mob>> Makers = new()
    {
        [MobKind.Spork] = () => new Spork(),
        [MobKind.DoomDropper] = () => new DoomDropper(),
        [MobKind.Grablin] = () => new Grablin(),
        [MobKind.Herald] = () => new Herald(),
        [MobKind.StoneHermit] = () => new StoneHermit(),
    };

    /// <summary>Is this a kind of creature this version knows?</summary>
    public static bool Knows(MobKind kind) => Makers.ContainsKey(kind);

    /// <summary>A new creature of that kind, at full health and at ease, or null for a kind this version doesn't know.</summary>
    public static Mob? Create(MobKind kind)
    {
        if (!Makers.TryGetValue(kind, out var make)) return null;
        var m = make();
        m.Health = m.FullHealth;
        m.Act = MobAct.Idle;
        m.Hurt = 99f;
        m.FaceY = 1f;
        return m;
    }

    /// <summary>A new creature of a kind known at compile time.</summary>
    public static T Create<T>() where T : Mob, new()
    {
        var m = new T();
        m.Health = m.FullHealth;
        m.Act = MobAct.Idle;
        m.Hurt = 99f;
        m.FaceY = 1f;
        return m;
    }
}
