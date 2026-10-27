using System;

namespace Mordhuo.Sim;

/// <summary>
///     One fixed tick of movement, shared by client prediction and the server. Modelled on Unreal's
///     CharacterMovementComponent (the engine Mordhau runs on): input swings velocity toward its
///     direction through TurnFriction (the skid on turns), accelerates up to the speed cap, and with
///     no input friction plus constant braking bring it to a stop (the skid to a halt).
/// </summary>
public static class MovementSim
{
    public static StepResult Step(
        ref MovementState s, in MovementInput input, in TickParams p, IStepProvider provider,
        ReadOnlySpan<BodyCircle> bodies = default
    )
    {
        // A ridden mount steers by its heading (Ride); the input it gets is the heading's.
        var steer = input;
        var riding = input.Mounted && p.MountTurnStillMs > 0;
        var crashed = false;

        // In the air since an earlier tick: nothing steers, nothing slows it, and it passes over bodies.
        var airborne = s.Airborne;

        if (riding)
        {
            crashed = s.CrashTicks > 0;

            if (!airborne)
            {
                Ride(ref s, ref steer, p);
            }
        }
        else
        {
            s.HasHeading = false;
            s.CrashTicks = 0;
        }

        // A jump asked of a mount standing still rears it instead (Captain, 2026-10-27): the crash's rear, stopped
        // and turning only, with no stamina spent on a jump.
        var reared = false;

        if (riding && !airborne && !crashed && input.Jump && p.MountCrashTicks > 0 && s.JumpCooldown == 0 &&
            Fixed.Length(s.VX, s.VY) < p.MinFacingSpeed)
        {
            s.CrashTicks = p.MountCrashTicks;
            crashed = true;
            reared = true;
        }

        var jumpStarted = !airborne && !reared && StartJump(ref s, input, p, crashed);

        if (crashed)
        {
            s.VX = 0;
            s.VY = 0;
        }
        else if (!airborne)
        {
            UpdateVelocity(ref s, steer, p);
        }

        var speed = Fixed.Length(s.VX, s.VY);
        var intendedX = s.VX;
        var intendedY = s.VY;

        if (!airborne)
        {
            CollideBodies(ref s, bodies, p);
        }
        var meetX = s.VX;
        var meetY = s.VY;
        var result = Integrate(ref s, provider);
        result.IntendedVX = intendedX;
        result.IntendedVY = intendedY;

        if (riding)
        {
            if (crashed)
            {
                s.CrashTicks--;
            }
            else if (result.Blocked && p.MountCrashTicks > 0 && speed >= CrashSpeed(steer, p) &&
                     (!p.MountCrashOnImpact || HeadOn(meetX, meetY, s.VX, s.VY, p)))
            {
                // Into a wall at a gallop: stopped dead, it rears; it can only turn until it settles.
                s.CrashTicks = p.MountCrashTicks;
                s.VX = 0;
                s.VY = 0;
                result.MountCrashStarted = true;
            }

            HeadingFacing(ref s, p);
        }
        else
        {
            UpdateFacing(ref s, steer, p);
        }

        if (s.JumpTicks > 0 && --s.JumpTicks == 0)
        {
            s.JumpCooldown = p.JumpCooldownTicks;
        }

        result.JumpStarted = jumpStarted;
        result.MountCrashStarted |= reared;
        return result;
    }

    // A ridden mount turns toward where it's steered (at rest with nothing asked, toward the aim) no
    // faster than its turn rate, and moves along its heading: no strafing or backpedalling on a horse.
    // The aim is the rider's cursor: the horse neither knows nor cares what the rider is doing with it.
    // Stopped by a crash, it may still turn but not move.
    private static void Ride(ref MovementState s, ref MovementInput steer, in TickParams p)
    {
        var speed = Fixed.Length(s.VX, s.VY);

        if (!s.HasHeading)
        {
            s.Heading = speed >= p.MinFacingSpeed ? Fixed.Angle(s.VX, s.VY) : Direction8.CenterAngle(s.Facing);
            s.HasHeading = true;
        }

        var steered = steer.HasDirection;
        int target;

        if (steered)
        {
            target = Fixed.Angle(steer.DirX, steer.DirY);
        }
        else if (steer.HasAim && speed < p.MinFacingSpeed)
        {
            target = Fixed.Angle(steer.AimX, steer.AimY);
        }
        else
        {
            target = s.Heading;
        }

        var max = MountTurnPerTick(speed, steer, p);
        var delta = Fixed.AngleDelta(target, s.Heading);
        s.Heading = (s.Heading + (int)Math.Clamp(delta, -max, max)) & (Fixed.FullTurn - 1);

        steer.FaceAim = false;

        if (s.CrashTicks > 0)
        {
            steer.DirX = 0;
            steer.DirY = 0;
            steer.Run = false;
            return;
        }

        if (steered)
        {
            // Binary angles run clockwise from North (0, -1).
            var radians = s.Heading * (2 * Math.PI / Fixed.FullTurn);
            steer.DirX = (short)Math.Round(Math.Sin(radians) * Fixed.DirUnit);
            steer.DirY = (short)Math.Round(-Math.Cos(radians) * Fixed.DirUnit);
        }
    }

    // Binary angle a tick: a full circle in MountTurnStillMs up to the mount's walk, then the time for
    // a circle grows evenly to MountTurnGallopMs at full gallop.
    private static long MountTurnPerTick(long speed, in MovementInput input, in TickParams p)
    {
        var walk = Mount(p.WalkSpeed, input, p);
        var run = Mount(p.RunSpeed, input, p);
        var u = speed <= walk || run <= walk ? 0 : Math.Min(1000, (speed - walk) * 1000 / (run - walk));
        var circleMs = p.MountTurnStillMs + (p.MountTurnGallopMs - p.MountTurnStillMs) * u / 1000;

        if (input.Couched)
        {
            circleMs = circleMs * p.MountCouchTurnFactor / 1000;
        }
        return Math.Max(1, (long)Fixed.FullTurn * 1000 / (circleMs * Fixed.TicksPerSecond));
    }

    // Whether a wall was met near enough head-on for a crash, less than MountCrashAngleDegrees off
    // perpendicular: what it took off the velocity (Integrate zeroes the blocked axes) against the
    // velocity it met, the cosine of the angle to the wall's normal.
    // At a slant the rest carries the mount on along the wall.
    private static bool HeadOn(long meetX, long meetY, long leftX, long leftY, in TickParams p)
    {
        var met = Fixed.Length(meetX, meetY);
        var taken = Fixed.Length(meetX - leftX, meetY - leftY);
        return met > 0 && taken * 65536 > met * p.MountCrashCos;
    }

    private static long CrashSpeed(in MovementInput input, in TickParams p)
    {
        var walk = Mount(p.WalkSpeed, input, p);
        var run = Mount(p.RunSpeed, input, p);
        return walk + (run - walk) * p.MountCrashShare / 1000;
    }

    // The mount's sprite faces its heading, with the usual margin at the octant boundaries.
    private static void HeadingFacing(ref MovementState s, in TickParams p)
    {
        var delta = Fixed.AngleDelta(s.Heading, Direction8.CenterAngle(s.Facing));

        if (Math.Abs(delta) > 4096 + p.FacingHysteresis)
        {
            s.Facing = Direction8.FromAngle(s.Heading);
        }
    }

    // A jump takes off on request from the ground, once the last one's cooldown has run, standing or
    // moving, on foot or mounted (not a mount stopped by a crash). The take-off tick still steers and
    // meets bodies; the ticks after it are in the air (Step).
    private static bool StartJump(ref MovementState s, in MovementInput input, in TickParams p, bool crashed)
    {
        var length = input.Mounted ? p.MountJumpTicks : p.JumpTicks;

        if (!input.Jump || crashed || s.JumpCooldown > 0 || length == 0)
        {
            // The cooldown counts the ticks after landing during which no jump may start.
            if (s.JumpCooldown > 0)
            {
                s.JumpCooldown--;
            }

            return false;
        }

        s.JumpTicks = length;
        s.JumpLength = length;
        return true;
    }

    private static void UpdateVelocity(ref MovementState s, in MovementInput input, in TickParams p)
    {
        var speed = Fixed.Length(s.VX, s.VY);

        if (!input.HasDirection)
        {
            if (speed > 0)
            {
                // A ridden mount skids down from a gallop; from its walk it stops as one on foot does.
                var skid = input.Mounted && p.MountBrakingDecel > 0 && speed > Mount(p.WalkSpeed, input, p);
                var friction = skid ? p.MountFriction : p.Friction;
                var decel = skid ? p.MountBrakingDecel : p.BrakingDecel;
                var braked = speed - (speed * friction >> 16) - decel;

                if (braked <= 0)
                {
                    s.VX = 0;
                    s.VY = 0;
                }
                else
                {
                    Scale(ref s, speed, braked);
                }
            }

            return;
        }

        long dx = input.DirX;
        long dy = input.DirY;

        if (speed > 0)
        {
            var tx = dx * speed / Fixed.DirUnit;
            var ty = dy * speed / Fixed.DirUnit;
            s.VX -= (s.VX - tx) * p.TurnFriction >> 16;
            s.VY -= (s.VY - ty) * p.TurnFriction >> 16;
            speed = Fixed.Length(s.VX, s.VY);
        }

        var max = MaxSpeed(input, p);

        if (speed < max)
        {
            var walk = Mount(p.WalkSpeed, input, p);
            var accel = Mount(speed < walk ? p.WalkAccel : p.RunAccel, input, p);

            if (input.Mounted && speed >= walk && p.MountSprintPeak > 0)
            {
                accel = MountSprintAccel(speed, walk, Mount(p.RunSpeed, input, p), p);
            }
            s.VX += dx * accel / Fixed.DirUnit;
            s.VY += dy * accel / Fixed.DirUnit;

            var accelerated = Fixed.Length(s.VX, s.VY);

            if (accelerated > max)
            {
                Scale(ref s, accelerated, max);
            }
        }
        else if (speed > max)
        {
            // Over the cap (run released): brake down to it rather than snapping.
            Scale(ref s, speed, Math.Max(max, speed - p.BrakingDecel));
        }
    }

    // Other bodies are solid circles: this tick's motion is bent so it ends outside every one of
    // them, which turns a head-on push into a glide around the curve. Only this mobile moves; the
    // other is never pushed. Walls are checked afterwards and still win.
    private static void CollideBodies(ref MovementState s, ReadOnlySpan<BodyCircle> bodies, in TickParams p)
    {
        if (bodies.IsEmpty || p.BodyDistance <= 0)
        {
            return;
        }

        var speed = Fixed.Length(s.VX, s.VY);
        var nx = s.X + s.VX;
        var ny = s.Y + s.VY;
        var moved = false;
        var startedInside = false;

        foreach (var b in bodies)
        {
            if (Fixed.Length(s.X - b.X, s.Y - b.Y) < p.BodyDistance - 2)
            {
                startedInside = true;
                break;
            }
        }

        // Two passes settle the case of brushing between two bodies at once.
        for (var pass = 0; pass < 2; pass++)
        {
            foreach (var b in bodies)
            {
                var dx = nx - b.X;
                var dy = ny - b.Y;
                var d = Fixed.Length(dx, dy);

                if (d >= p.BodyDistance)
                {
                    continue;
                }

                if (d == 0)
                {
                    // Dead centre: leave the way we came, or standing still, east or west by serial
                    // order. Not one fixed way for everyone: two bodies on the same point would both
                    // take it, and stay stacked.
                    dx = -s.VX;
                    dy = -s.VY;
                    d = Fixed.Length(dx, dy);

                    if (d == 0)
                    {
                        dx = b.First ? 1 : -1;
                        d = 1;
                    }
                }

                nx = b.X + dx * p.BodyDistance / d;
                ny = b.Y + dy * p.BodyDistance / d;
                moved = true;
            }
        }

        if (!moved)
        {
            return;
        }

        // Already overlapping at the start of the tick (someone got up under another, or a body was
        // put down on top of one): eased apart, a nudge at up to half a walk, not sprung out at a run;
        // a mover's own pace still carries it. Otherwise no faster than full run speed a tick.
        var vx = nx - s.X;
        var vy = ny - s.Y;
        var len = Fixed.Length(vx, vy);
        var cap = startedInside ? Math.Max(p.WalkSpeed / 2, speed) : p.RunSpeed;

        if (len > cap)
        {
            vx = vx * cap / len;
            vy = vy * cap / len;
        }

        s.VX = vx;
        s.VY = vy;
    }

    // A mount from its walk to its gallop: an ease-in-out in speed (TickParams.MountSprintPeak).
    private static long MountSprintAccel(long speed, long walk, long run, in TickParams p)
    {
        var u = run > walk ? Math.Clamp((speed - walk) * 1000 / (run - walk), 0, 1000) : 1000;
        var share = Math.Max(TickParams.MountSprintFloor, 4 * u * (1000 - u) / 1000);
        return Math.Max(1, p.MountSprintPeak * share / 1000);
    }

    // Facing the aim, moving off it costs speed: no sprint outside the cone, and up to the
    // backpedal loss moving straight away from it (none when strafing at 90°). A mount carries its
    // rider at full pace whatever the rider is doing: swinging neither slows it nor holds it to the
    // cone (Captain, 2026-10-13); a hit checks it instead (MordhuoCombat.OnDamaged, server side).
    private static long MaxSpeed(in MovementInput input, in TickParams p)
    {
        var riding = input.Mounted && input.Attacking;
        var max = Mount(input.Attacking && !riding ? p.SwingSpeed : input.Run ? p.RunSpeed : p.WalkSpeed, input, p);

        if (!input.FaceAim || riding)
        {
            return max;
        }

        var cos = ((long)input.DirX * input.AimX + (long)input.DirY * input.AimY) / Fixed.DirUnit;

        if (cos < p.SprintCos)
        {
            max = Mount(p.WalkSpeed, input, p);
        }

        if (cos < 0)
        {
            max -= max * -cos * p.BackpedalLoss / (1000L * Fixed.DirUnit);
        }

        return max;
    }

    private static long Mount(long value, in MovementInput input, in TickParams p) =>
        input.Mounted ? value * p.MountModifier / 1000 : value;

    private static StepResult Integrate(ref MovementState s, IStepProvider provider)
    {
        var result = new StepResult { StepDir = -1 };

        if (s.VX == 0 && s.VY == 0)
        {
            return result;
        }

        var tx0 = s.TileX;
        var ty0 = s.TileY;
        var nx = s.X + s.VX;
        var ny = s.Y + s.VY;

        // Speeds are capped far below one tile per tick, so a tick crosses at most one boundary per axis.
        var dx = Math.Sign(Fixed.Tile(nx) - tx0);
        var dy = Math.Sign(Fixed.Tile(ny) - ty0);

        if (dx == 0 && dy == 0)
        {
            s.X = nx;
            s.Y = ny;
            return result;
        }

        int z;

        if (provider.CanStep(tx0, ty0, s.Z, Direction8.FromDelta(dx, dy), out z))
        {
            s.X = nx;
            s.Y = ny;
            s.Z = z;
            result.StepDir = Direction8.FromDelta(dx, dy);
            return result;
        }

        result.Blocked = true;

        if (dx != 0 && dy != 0)
        {
            // Diagonal refused: slide along an open axis, trying the larger motion first.
            var xFirst = Math.Abs(s.VX) >= Math.Abs(s.VY);

            for (var attempt = 0; attempt < 2; attempt++)
            {
                var alongX = attempt == 0 == xFirst;
                var sdx = alongX ? dx : 0;
                var sdy = alongX ? 0 : dy;
                var dir = Direction8.FromDelta(sdx, sdy);

                if (!provider.CanStep(tx0, ty0, s.Z, dir, out z))
                {
                    continue;
                }

                if (alongX)
                {
                    s.X = nx;
                    s.Y = ClampInside(ty0, dy);
                    s.VY = 0;
                }
                else
                {
                    s.Y = ny;
                    s.X = ClampInside(tx0, dx);
                    s.VX = 0;
                }

                s.Z = z;
                result.StepDir = dir;
                return result;
            }
        }

        // Blocked outright: stop at the tile edge on every axis that would have crossed.
        if (dx != 0)
        {
            s.X = ClampInside(tx0, dx);
            s.VX = 0;
        }
        else
        {
            s.X = nx;
        }

        if (dy != 0)
        {
            s.Y = ClampInside(ty0, dy);
            s.VY = 0;
        }
        else
        {
            s.Y = ny;
        }

        return result;
    }

    // Moving: facing follows velocity, so turns sweep round. At rest, or when the input says so
    // (strafe, backpedal), it follows the aim. Velocity the player isn't steering (no direction held,
    // or one more than 90° from it: a parry's or flinch's knockback) leaves facing alone, so a shove
    // doesn't turn the character round (Captain, 2026-10-14).
    private static void UpdateFacing(ref MovementState s, in MovementInput input, in TickParams p)
    {
        int angle;

        if (input.HasAim && (input.FaceAim || Fixed.Length(s.VX, s.VY) < p.MinFacingSpeed))
        {
            angle = Fixed.Angle(input.AimX, input.AimY);
        }
        else if (Fixed.Length(s.VX, s.VY) >= p.MinFacingSpeed && input.HasDirection &&
                 (long)s.VX * input.DirX + (long)s.VY * input.DirY > 0)
        {
            angle = Fixed.Angle(s.VX, s.VY);
        }
        else
        {
            return;
        }

        var delta = Fixed.AngleDelta(angle, Direction8.CenterAngle(s.Facing));

        if (Math.Abs(delta) > 4096 + p.FacingHysteresis)
        {
            s.Facing = Direction8.FromAngle(angle);
        }
    }

    private static long ClampInside(int tile, int dir) =>
        dir > 0 ? ((long)(tile + 1) << Fixed.Shift) - 1 : (long)tile << Fixed.Shift;

    private static void Scale(ref MovementState s, long from, long to)
    {
        s.VX = s.VX * to / from;
        s.VY = s.VY * to / from;
    }
}
