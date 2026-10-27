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
    ///     Jump (Space, on foot or mounted; Captain, 2026-10-27, in place of the dodge): the time in the
    ///     air on foot and mounted, then the wait before the next. In the air the body keeps the momentum
    ///     it took off with, unsteered, and meets no other body, so it passes over whoever stands in the
    ///     way; walls still stop it, and blows, arrows and spells reach it as on the ground. How high it is
    ///     drawn is the client's: half the height of the body's sprite, or of the mount's. A higher jump
    ///     takes longer, as under one gravity: a person 57 px, a horse 72 (sqrt(72/57) = 1.12).
    /// </summary>
    public int JumpMs { get; set; } = 500;

    public int MountJumpMs { get; set; } = 560;

    public int JumpCooldownMs { get; set; } = 150;

    /// <summary>
    ///     Stamina a jump costs: 12, checked against Mordhau by the Captain (2026-10-27; BP_MordhauCharacter's
    ///     JumpStaminaCost reads 10). Sent to clients so they predict only jumps they can pay.
    /// </summary>
    public int JumpStaminaCost { get; set; } = 12;

    /// <summary>
    ///     Mounted speed and acceleration, per mille of on foot. UO: a mount halves the time per tile
    ///     (walk 200 ms, run 100 ms), so 2000; acceleration scales too, so top speed comes as quickly.
    /// </summary>
    public int MountSpeedModifier { get; set; } = 2000;

    /// <summary>
    ///     How long a mount takes from its walk to its gallop, in ms, on an ease-in-out curve: slow to
    ///     get going, quickest in the middle, settling gently onto full speed (Captain, 2026-10-13: about
    ///     two seconds, smoothly). 0 keeps the on-foot ramp (RunAccel), mount-scaled.
    /// </summary>
    public int MountSprintMs { get; set; } = 2000;

    /// <summary>
    ///     A ridden mount turns, a full circle, in MountTurnStillMs at a walk or standing, easing to
    ///     MountTurnGallopMs at full gallop over the walk-to-gallop span (Captain, 2026-10-13: 2 s and
    ///     5 s). It turns toward where it's steered, or at rest toward the cursor, and moves along its
    ///     heading. 0 turns the heading off (the mount turns as a body on foot).
    /// </summary>
    public int MountTurnStillMs { get; set; } = 2000;

    public int MountTurnGallopMs { get; set; } = 5000;

    /// <summary>
    ///     Running into something solid at MountCrashShare (per mille of the walk-to-gallop span) or
    ///     faster stops a mount dead for MountCrashMs: it rears and neighs, and can only turn (at its
    ///     standing rate). 0 turns crashes off.
    /// </summary>
    public int MountCrashMs { get; set; } = 1500;

    /// <summary>
    ///     How fast a mount must be going for a crash, per mille of the walk-to-gallop span: 980 is all
    ///     but full gallop (9.9 of 10 tiles/s; Captain, 2026-10-23: no rear "unless the horse is at
    ///     absolute max gallop speed").
    /// </summary>
    public int MountCrashShare { get; set; } = 980;

    /// <summary>
    ///     1: only a wall met less than MountCrashAngleDegrees off perpendicular is a crash; at more the
    ///     mount glances off and slides along it (volto, 2026-10-23). The angle is the velocity's to the
    ///     wall's normal, from what the wall took off the velocity. 0: any contact at speed.
    /// </summary>
    public int MountCrashOnImpact { get; set; } = 1;

    /// <summary>How far off head-on a wall may be met and still be a crash, in degrees (Captain: "10 or so").</summary>
    public int MountCrashAngleDegrees { get; set; } = 10;

    /// <summary>A couched lance makes the mount turn this many times slower, per mille (4000: 8 s a circle standing, 20 s at gallop).</summary>
    public int MountCouchTurnFactor { get; set; } = 4000;

    /// <summary>
    ///     A ridden mount with no input, above its walk speed, skids with this braking instead of
    ///     BrakingDecel and Friction, so a gallop carries the rider on a little while the swing is aimed
    ///     (Captain, 2026-10-18: 1.5 tiles; 16000 and 2000 stop a full gallop in 1.54 tiles, 0.37 s, against
    ///     1.20 tiles, 0.32 s on foot's braking). Below the walk, the usual braking. 0: on foot's throughout.
    /// </summary>
    public int MountBrakingDecel { get; set; } = 16000;

    public int MountFriction { get; set; } = 2000;

    public int[] ToArray() =>
    [
        WalkSpeed, RunSpeed, WalkAccel, RunAccel, BrakingDecel, Friction, TurnFriction,
        FacingHysteresisDegrees, MinFacingSpeed, BackpedalModifier, SprintConeDegrees, SwingMoveModifier,
        BodyRadius,

        // The retired dodge's four places, sent as 0 so a client from before the jump dodges no more.
        0, 0, 0, 0,
        MountSpeedModifier, MountSprintMs,
        MountTurnStillMs, MountTurnGallopMs, MountCrashMs, MountCrashShare, MountCouchTurnFactor,
        MountBrakingDecel, MountFriction, MountCrashOnImpact, MountCrashAngleDegrees,
        JumpMs, MountJumpMs, JumpCooldownMs, JumpStaminaCost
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

            // v[13..16] held the retired dodge.
            MountSpeedModifier = v.Length > 17 ? v[17] : 2000,

            // A server from before the curve ramps a mount as on foot.
            MountSprintMs = v.Length > 18 ? v[18] : 0,

            // A server from before the mount's heading: no turn limit, no crashes.
            MountTurnStillMs = v.Length > 19 ? v[19] : 0,
            MountTurnGallopMs = v.Length > 20 ? v[20] : 0,
            MountCrashMs = v.Length > 21 ? v[21] : 0,
            MountCrashShare = v.Length > 22 ? v[22] : 900,
            MountCouchTurnFactor = v.Length > 23 ? v[23] : 1000,

            // A server from before the gallop's skid brakes a mount as on foot.
            MountBrakingDecel = v.Length > 24 ? v[24] : 0,
            MountFriction = v.Length > 25 ? v[25] : 0,

            // A server from before glancing blows off walls crashes on the whole speed.
            MountCrashOnImpact = v.Length > 26 ? v[26] : 0,

            // A server from before the angle judged the speed into the wall against MountCrashShare,
            // which at 900 and a full gallop is about 18 degrees.
            MountCrashAngleDegrees = v.Length > 27 ? v[27] : 18,

            // A server from before the jump has none.
            JumpMs = v.Length > 28 ? v[28] : 0,
            MountJumpMs = v.Length > 29 ? v[29] : 0,
            JumpCooldownMs = v.Length > 30 ? v[30] : 0,
            JumpStaminaCost = v.Length > 31 ? v[31] : 12
        };

    public const int ArrayLength = 32;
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
    public readonly int JumpTicks; // in the air, on foot (0: no jumping)
    public readonly int MountJumpTicks;
    public readonly int JumpCooldownTicks;
    public readonly long MountModifier; // per mille

    // The mounted walk-to-gallop curve: the acceleration at its steepest, per tick², and the share of it
    // (per mille) at either end, so the horse never stalls at the start or creeps at the top.
    public readonly long MountSprintPeak;
    public const int MountSprintFloor = 200;

    // A ridden mount's turning: a full circle in this many ms standing or walking, and at full gallop.
    public readonly int MountTurnStillMs;
    public readonly int MountTurnGallopMs;
    public readonly int MountCrashTicks;
    public readonly int MountCrashShare; // per mille of the walk-to-gallop span
    public readonly bool MountCrashOnImpact; // only near head-on (MountCrashCos) is a crash
    public readonly long MountCrashCos;      // cosine of MountCrashAngleDegrees, Q16
    public readonly int MountCouchTurnFactor; // per mille

    // A ridden mount's braking above its walk with no input (0: on foot's).
    public readonly long MountBrakingDecel;
    public readonly long MountFriction; // Q16 fraction removed per tick

    public TickParams(MovementParams p)
    {
        MountBrakingDecel = Math.Max(0, p.MountBrakingDecel) * Fixed.One / (1000L * Fixed.TicksPerSecond * Fixed.TicksPerSecond);
        MountFriction = Math.Max(0, p.MountFriction) * 65536L / (1000L * Fixed.TicksPerSecond);
        MountModifier = p.MountSpeedModifier;
        MountTurnStillMs = Math.Max(0, p.MountTurnStillMs);
        MountTurnGallopMs = Math.Max(MountTurnStillMs, p.MountTurnGallopMs);
        MountCrashTicks = (int)Math.Max(0, ((long)p.MountCrashMs * Fixed.TicksPerSecond + 500) / 1000);
        MountCrashShare = p.MountCrashShare;
        MountCrashOnImpact = p.MountCrashOnImpact != 0;
        MountCrashCos = (long)Math.Round(Math.Cos(Math.Clamp(p.MountCrashAngleDegrees, 0, 90) * Math.PI / 180) * 65536);
        MountCouchTurnFactor = Math.Max(1000, p.MountCouchTurnFactor);
        long t = Fixed.TicksPerSecond;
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

        // A tick of air is a byte on the wire (Snapshot): at most 255.
        JumpTicks = (int)Math.Clamp((p.JumpMs * t + 500) / 1000, 0, 255);
        MountJumpTicks = (int)Math.Clamp((p.MountJumpMs * t + 500) / 1000, 0, 255);
        JumpCooldownTicks = (int)Math.Clamp((p.JumpCooldownMs * t + 500) / 1000, 0, 255);

        // Acceleration at a share u of the way from walk to gallop is the peak times
        // max(floor, 4u(1-u)). Covering the whole span at that rate takes span/peak times the integral
        // of 1/max(floor, 4u(1-u)) over 0..1, so the peak is solved for MountSprintMs.
        var span = (RunSpeed - WalkSpeed) * MountModifier / 1000;
        var sprintTicks = p.MountSprintMs * t / 1000.0;
        MountSprintPeak = span > 0 && sprintTicks > 0
            ? Math.Max(1, (long)Math.Round(span * SprintCurveIntegral() / sprintTicks))
            : 0;
    }

    // Midpoint rule; the curve is fixed, so this is a constant (about 1.97).
    private static double SprintCurveIntegral()
    {
        const int n = 1000;
        var sum = 0.0;

        for (var i = 0; i < n; i++)
        {
            var u = (i + 0.5) / n;
            sum += 1.0 / Math.Max(MountSprintFloor / 1000.0, 4 * u * (1 - u));
        }

        return sum / n;
    }
}
