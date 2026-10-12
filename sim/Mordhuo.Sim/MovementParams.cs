using System;

namespace Mordhuo.Sim;

/// <summary>
///     Tunable movement values, in human units (milli-tiles, milli-tiles/s, ...). The server owns
///     them (a JSON config) and sends them to each client, so client prediction always runs the
///     server's numbers. Defaults come from Mordhau's BP_MordhauCharacter at 1 tile = 123 cm
///     (MORDHUO.md §8.7); UO's own walk/run speeds are kept.
/// </summary>
public sealed class MovementParams
{
    /// <summary>Walk speed, milli-tiles/s. UO walk: 2.5 tiles/s (Mordhau 308 cm/s).</summary>
    public int WalkSpeed { get; set; } = 2500;

    /// <summary>Run speed, milli-tiles/s. UO run: 5 tiles/s (Mordhau sprint 554 cm/s = 4.5).</summary>
    public int RunSpeed { get; set; } = 5000;

    /// <summary>Acceleration up to walk speed, milli-tiles/s². Mordhau WalkAcceleration 1650 cm/s².</summary>
    public int WalkAccel { get; set; } = 13400;

    /// <summary>Acceleration from walk to run speed. Mordhau reaches sprint in 0.96 s: (5-2.5)/0.96.</summary>
    public int RunAccel { get; set; } = 2600;

    /// <summary>Constant braking with no input, milli-tiles/s². Unreal default 2048 cm/s² (unverified for Mordhau).</summary>
    public int BrakingDecel { get; set; } = 16650;

    /// <summary>Velocity-proportional braking, per mille per second. Mordhau GroundFriction 3.5.</summary>
    public int Friction { get; set; } = 3500;

    /// <summary>
    ///     How fast velocity swings onto a new input direction, per mille per second. Unreal uses
    ///     the ground friction here too; lower values mean longer skids on turns.
    /// </summary>
    public int TurnFriction { get; set; } = 3500;

    /// <summary>Facing keeps its octant until the movement angle leaves it by this many degrees more.</summary>
    public int FacingHysteresisDegrees { get; set; } = 10;

    /// <summary>Below this speed (milli-tiles/s) facing does not follow velocity; it turns to the aim instead.</summary>
    public int MinFacingSpeed { get; set; } = 200;

    /// <summary>Speed cap moving straight away from the aim, per mille. Mordhau BackpedalModifier 0.8.</summary>
    public int BackpedalModifier { get; set; } = 800;

    /// <summary>
    ///     While facing the aim, running only works within this many degrees of it: no sprinting
    ///     sideways or backwards, as in Mordhau.
    /// </summary>
    public int SprintConeDegrees { get; set; } = 60;

    /// <summary>Speed cap while an attack winds up or releases, per mille of walk speed. A guess; tune in play.</summary>
    public int SwingMoveModifier { get; set; } = 600;

    /// <summary>
    ///     Body radius, milli-tiles. Two bodies keep twice this apart and slide around each other.
    ///     Above 354 a body can never enter the tile of a mobile standing at its centre (the corner
    ///     is 707 away), so tile-moved NPCs are never overlapped.
    /// </summary>
    public int BodyRadius { get; set; } = 360;

    /// <summary>
    ///     Dodge (Space with a direction key): how far, in milli-tiles, over how long, then the wait
    ///     before the next. Mordhau DodgeDuration 0.375 s, DodgeCooldown 0.15 s; 1 tile (Captain).
    ///     It bursts out at twice its average speed and slows evenly to a stop.
    /// </summary>
    public int DodgeDistance { get; set; } = 1000;

    public int DodgeMs { get; set; } = 375;

    public int DodgeCooldownMs { get; set; } = 150;

    /// <summary>
    ///     Stamina a dodge costs. Mordhau's is compiled into the game (not in its data); 10, its jump
    ///     cost, stands in until measured. Sent to clients so they predict only dodges they can pay.
    /// </summary>
    public int DodgeStaminaCost { get; set; } = 10;

    /// <summary>
    ///     Mounted speed and acceleration, per mille of on foot. UO: a mount halves the time per tile
    ///     (walk 200 ms, run 100 ms), so 2000; acceleration scales too, so top speed comes as quickly.
    /// </summary>
    public int MountSpeedModifier { get; set; } = 2000;

    public int[] ToArray() =>
    [
        WalkSpeed, RunSpeed, WalkAccel, RunAccel, BrakingDecel, Friction, TurnFriction,
        FacingHysteresisDegrees, MinFacingSpeed, BackpedalModifier, SprintConeDegrees, SwingMoveModifier,
        BodyRadius, DodgeDistance, DodgeMs, DodgeCooldownMs, DodgeStaminaCost, MountSpeedModifier
    ];

    public static MovementParams FromArray(int[] v) =>
        new()
        {
            WalkSpeed = v[0],
            RunSpeed = v[1],
            WalkAccel = v[2],
            RunAccel = v[3],
            BrakingDecel = v[4],
            Friction = v[5],
            TurnFriction = v[6],
            FacingHysteresisDegrees = v[7],
            MinFacingSpeed = v[8],
            BackpedalModifier = v[9],
            SprintConeDegrees = v[10],
            SwingMoveModifier = v[11],
            BodyRadius = v[12],

            // Values a peer from before the dodge doesn't send keep their defaults.
            DodgeDistance = v.Length > 13 ? v[13] : 1000,
            DodgeMs = v.Length > 14 ? v[14] : 375,
            DodgeCooldownMs = v.Length > 15 ? v[15] : 150,
            DodgeStaminaCost = v.Length > 16 ? v[16] : 10,
            MountSpeedModifier = v.Length > 17 ? v[17] : 2000
        };

    public const int ArrayLength = 18;
}

/// <summary>MovementParams converted once to per-tick fixed-point values.</summary>
public readonly struct TickParams
{
    public readonly long WalkSpeed;
    public readonly long RunSpeed;
    public readonly long WalkAccel;
    public readonly long RunAccel;
    public readonly long BrakingDecel;
    public readonly long Friction;     // Q16 fraction removed per tick
    public readonly long TurnFriction; // Q16 fraction removed per tick
    public readonly int FacingHysteresis; // binary angle
    public readonly long MinFacingSpeed;
    public readonly long BackpedalLoss; // per mille of the cap lost moving straight away from the aim
    public readonly long SprintCos;     // cosine of the sprint cone, scaled by Fixed.DirUnit
    public readonly long SwingSpeed;
    public readonly long BodyDistance; // centre to centre, two radii
    public readonly int DodgeTicks;
    public readonly int DodgeCooldownTicks;
    public readonly long DodgeStartSpeed; // first tick's speed; it falls by DodgeDecel each tick after
    public readonly long DodgeDecel;
    public readonly long MountModifier; // per mille

    public TickParams(MovementParams p)
    {
        MountModifier = p.MountSpeedModifier;
        const long t = Fixed.TicksPerSecond;
        WalkSpeed = p.WalkSpeed * Fixed.One / (1000 * t);
        RunSpeed = p.RunSpeed * Fixed.One / (1000 * t);
        WalkAccel = p.WalkAccel * Fixed.One / (1000 * t * t);
        RunAccel = p.RunAccel * Fixed.One / (1000 * t * t);
        BrakingDecel = p.BrakingDecel * Fixed.One / (1000 * t * t);
        Friction = p.Friction * 65536L / (1000 * t);
        TurnFriction = p.TurnFriction * 65536L / (1000 * t);
        FacingHysteresis = p.FacingHysteresisDegrees * Fixed.FullTurn / 360;
        MinFacingSpeed = p.MinFacingSpeed * Fixed.One / (1000 * t);
        BackpedalLoss = 1000 - p.BackpedalModifier;
        SprintCos = (long)Math.Round(Math.Cos(p.SprintConeDegrees * Math.PI / 180) * Fixed.DirUnit);
        SwingSpeed = WalkSpeed * p.SwingMoveModifier / 1000;
        BodyDistance = 2L * p.BodyRadius * Fixed.One / 1000;

        // Speeds v, v - d, ..., v - (n-1)d with d = v/n sum to v(n+1)/2: solve v for the distance.
        DodgeTicks = (int)Math.Max(0, (p.DodgeMs * t + 500) / 1000);
        DodgeCooldownTicks = (int)Math.Max(0, (p.DodgeCooldownMs * t + 500) / 1000);
        DodgeStartSpeed = DodgeTicks > 0 ? 2L * p.DodgeDistance * Fixed.One / (1000L * (DodgeTicks + 1)) : 0;
        DodgeDecel = DodgeTicks > 0 ? DodgeStartSpeed / DodgeTicks : 0;
    }
}
