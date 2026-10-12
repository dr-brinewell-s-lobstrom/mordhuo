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
        var dodgeStarted = UpdateDodge(ref s, input, p);

        if (!dodgeStarted && s.DodgeTicks == 0 || p.DodgeTicks == 0)
        {
            UpdateVelocity(ref s, input, p);
        }
        else
        {
            DodgeVelocity(ref s, p);
        }

        CollideBodies(ref s, bodies, p);
        var result = Integrate(ref s, provider);
        UpdateFacing(ref s, input, p);
        result.DodgeStarted = dodgeStarted;
        return result;
    }

    // A dodge starts on request when none is running or cooling down, along the input direction.
    private static bool UpdateDodge(ref MovementState s, in MovementInput input, in TickParams p)
    {
        if (!input.Dodge || input.Mounted || !input.HasDirection || s.DodgeTicks > 0 || s.DodgeCooldown > 0 ||
            p.DodgeTicks == 0)
        {
            // The cooldown counts the ticks after the dodge during which none may start.
            if (s.DodgeCooldown > 0)
            {
                s.DodgeCooldown--;
            }

            return false;
        }

        s.DodgeTicks = p.DodgeTicks;
        s.DodgeDirX = input.DirX;
        s.DodgeDirY = input.DirY;
        return true;
    }

    // During a dodge the input doesn't steer: speed bursts out and falls evenly to a stop, then the
    // cooldown runs. Walls and bodies still stop it.
    private static void DodgeVelocity(ref MovementState s, in TickParams p)
    {
        var elapsed = p.DodgeTicks - s.DodgeTicks;
        var speed = Math.Max(0, p.DodgeStartSpeed - p.DodgeDecel * elapsed);
        s.VX = s.DodgeDirX * speed / Fixed.DirUnit;
        s.VY = s.DodgeDirY * speed / Fixed.DirUnit;

        if (--s.DodgeTicks == 0)
        {
            s.DodgeCooldown = p.DodgeCooldownTicks;
        }
    }

    private static void UpdateVelocity(ref MovementState s, in MovementInput input, in TickParams p)
    {
        var speed = Fixed.Length(s.VX, s.VY);

        if (!input.HasDirection)
        {
            if (speed > 0)
            {
                var braked = speed - (speed * p.Friction >> 16) - p.BrakingDecel;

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

        var nx = s.X + s.VX;
        var ny = s.Y + s.VY;
        var moved = false;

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
                    // Dead centre: leave the way we came, or due east if standing still.
                    dx = -s.VX;
                    dy = -s.VY;
                    d = Fixed.Length(dx, dy);

                    if (d == 0)
                    {
                        dx = 1;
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

        // Ended up inside a body that moved into us: get out no faster than full run speed a tick.
        var vx = nx - s.X;
        var vy = ny - s.Y;
        var len = Fixed.Length(vx, vy);

        if (len > p.RunSpeed)
        {
            vx = vx * p.RunSpeed / len;
            vy = vy * p.RunSpeed / len;
        }

        s.VX = vx;
        s.VY = vy;
    }

    // Facing the aim, moving off it costs speed: no sprint outside the cone, and up to the
    // backpedal loss moving straight away from it (none when strafing at 90°).
    private static long MaxSpeed(in MovementInput input, in TickParams p)
    {
        var max = Mount(input.Attacking ? p.SwingSpeed : input.Run ? p.RunSpeed : p.WalkSpeed, input, p);

        if (!input.FaceAim)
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
    // (strafe, backpedal), it follows the aim.
    private static void UpdateFacing(ref MovementState s, in MovementInput input, in TickParams p)
    {
        int angle;

        if (input.HasAim && (input.FaceAim || Fixed.Length(s.VX, s.VY) < p.MinFacingSpeed))
        {
            angle = Fixed.Angle(input.AimX, input.AimY);
        }
        else if (Fixed.Length(s.VX, s.VY) >= p.MinFacingSpeed)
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
