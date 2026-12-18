namespace Driftlanders.Core.Sim;

public enum PlayerMode : byte
{
    Walking = 0,
    Falling = 1,
    /// <summary>Lying asleep on a cot (0.2.4). Moving or jumping gets you up, standing on it.</summary>
    Sleeping = 2,
    /// <summary>
    /// Out of health (0.2.4): lying face down where they fell until they choose where to respawn.
    /// FallTime counts the seconds since, for the swoon and the death screen.
    /// </summary>
    Dead = 3,
}

/// <summary>
/// Everything the simulation knows about one player. A plain struct so it can
/// be copied for client-side prediction and replay.
/// Position is the player's feet, in world pixels.
/// </summary>
public struct PlayerState
{
    public float X, Y;
    public int Health;
    public PlayerMode Mode;
    public float FallTime;
    /// <summary>Last position with solid ground all around; where a fall respawns you.</summary>
    public float SafeX, SafeY;
    /// <summary>Last facing direction, for sprites. Unit vector or zero.</summary>
    public float FaceX, FaceY;
    /// <summary>Height of the feet in levels (one level = one block), and vertical speed in levels per second.</summary>
    public float Z, VZ;
    /// <summary>Standing on something (can jump).</summary>
    public bool OnGround;
    /// <summary>Crouched down: shorter and slower. Stays so while there is no room to stand up.</summary>
    public bool Crouched;
    /// <summary>Sprinting: set on the ground while Shift is held and you move; kept through a jump.</summary>
    public bool Sprinting;
    /// <summary>The cot this player last slept on, where they may respawn (0.2.4). Kept through a respawn.</summary>
    public bool HasSpawn;
    public int SpawnQ, SpawnR, SpawnLevel;
    /// <summary>All the experience this player has earned (0.3.2). Their level comes from it: see <see cref="Progression"/>.</summary>
    public int Xp;
    /// <summary>The ranks bought in the talent tree with the points levels give (0.4.1).</summary>
    public TalentRanks Talents;

    /// <summary>Their class: the Drifter, the starting class, until classes can be chosen (0.4.1).</summary>
    public readonly PlayerClass Class => PlayerClass.Drifter;
    /// <summary>The level their experience makes.</summary>
    public readonly int Level => Progression.LevelOf(Xp);
    /// <summary>Their most health: the base, plus one for each level above the first.</summary>
    public readonly int MaxHealth => Progression.MaxHealthAt(Level) + Talents.Health;

    /// <summary>How tall the player is right now, in levels.</summary>
    public readonly float Height => Crouched ? SimConfig.CrouchHeight : SimConfig.BodyHeight;

    public static PlayerState SpawnAt(float x, float y) => new()
    {
        X = x, Y = y,
        SafeX = x, SafeY = y,
        Health = SimConfig.MaxHealth,
        Mode = PlayerMode.Walking,
        FaceX = 0, FaceY = 1,
        Z = 0, VZ = 0, OnGround = true,
    };
}

/// <summary>One tick of player intent. Seq lets the host acknowledge inputs for prediction.</summary>
public readonly record struct InputFrame(int Seq, float MoveX, float MoveY, bool Jump = false, bool Sprint = false, bool Crouch = false);
