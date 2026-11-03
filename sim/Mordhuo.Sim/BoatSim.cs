using System;

namespace Mordhuo.Sim;

/// <summary>
///     A boat under a captain (BOATS.md, New Boats): its exact position, heading and speed. Steered like a horse
///     (Captain): it turns toward where it's steered no faster than its turn rate and moves along its heading, never
///     sideways or backwards. The host moves the multi a whole tile at a time as the position crosses tiles, and
///     turns it a quarter at a time as the heading crosses an octant pair's boundary (QuarterFacing).
/// </summary>
public struct BoatState
{
    /// <summary>The centre of the boat's tile plus where it is within it, in 1/2^20 tile.</summary>
    public long X;

    public long Y;

    /// <summary>Along the heading, in 1/2^20 tile per tick, never negative.</summary>
    public long Speed;

    /// <summary>Binary angle clockwise from North (Fixed.FullTurn), as a horse's.</summary>
    public int Heading;

    public int TileX => Fixed.Tile(X);

    public int TileY => Fixed.Tile(Y);
}

/// <summary>A boat's handling, per tick (BoatParams.ForTicks from the config's per-second values).</summary>
public readonly struct BoatParams
{
    /// <summary>Top speed with the run flag (the cursor far, or Shift); without it, half.</summary>
    public readonly long TopSpeed;

    public readonly long Accel;

    /// <summary>Speed lost a tick with no steering.</summary>
    public readonly long Brake;

    /// <summary>Binary angle a tick.</summary>
    public readonly int TurnPerTick;

    public BoatParams(long topSpeed, long accel, long brake, int turnPerTick)
    {
        TopSpeed = topSpeed;
        Accel = accel;
        Brake = brake;
        TurnPerTick = turnPerTick;
    }

    /// <summary>From tiles per second, tiles per second squared, and the time for a full circle.</summary>
    public static BoatParams ForTicks(double topTilesPerSecond, double accelTilesPerSecond2, double brakeTilesPerSecond2, int circleMs)
    {
        double tps = Fixed.TicksPerSecond;
        return new BoatParams(
            (long)(topTilesPerSecond * Fixed.One / tps),
            Math.Max(1, (long)(accelTilesPerSecond2 * Fixed.One / (tps * tps))),
            Math.Max(1, (long)(brakeTilesPerSecond2 * Fixed.One / (tps * tps))),
            Math.Max(1, (int)((long)Fixed.FullTurn * 1000 / (Math.Max(1, circleMs) * tps)))
        );
    }
}

public static class BoatSim
{
    /// <summary>
    ///     Turns and speeds up or slows down for one tick of the captain's input (the direction steered, Run). Moves
    ///     nothing: the host integrates (Delta) and checks the tiles.
    /// </summary>
    public static void Steer(ref BoatState s, in MovementInput input, in BoatParams p)
    {
        if (!input.HasDirection)
        {
            s.Speed = Math.Max(0, s.Speed - p.Brake);
            return;
        }

        var target = Fixed.Angle(input.DirX, input.DirY);
        var delta = Fixed.AngleDelta(target, s.Heading);
        s.Heading = (s.Heading + Math.Clamp(delta, -p.TurnPerTick, p.TurnPerTick)) & (Fixed.FullTurn - 1);

        var want = input.Run ? p.TopSpeed : p.TopSpeed / 2;

        s.Speed = s.Speed < want ? Math.Min(want, s.Speed + p.Accel) : Math.Max(want, s.Speed - p.Brake);
    }

    /// <summary>This tick's motion along the heading, in 1/2^20 tile.</summary>
    public static void Delta(in BoatState s, out long dx, out long dy)
    {
        // Binary angles run clockwise from North (0, -1).
        var radians = s.Heading * (2 * Math.PI / Fixed.FullTurn);
        dx = (long)Math.Round(Math.Sin(radians) * s.Speed);
        dy = (long)Math.Round(-Math.Cos(radians) * s.Speed);
    }

    /// <summary>
    ///     The UO facing (0 North, 2 East, 4 South, 6 West) the boat's art should show for its heading: the nearest of
    ///     the four, kept until the heading is hysteresis (binary angle) past the boundary halfway between, so a
    ///     heading on the boundary doesn't flick the boat back and forth.
    /// </summary>
    public static int QuarterFacing(int heading, int current, int hysteresis)
    {
        var centre = (current & 6) * (Fixed.FullTurn / 8);
        var off = Fixed.AngleDelta(heading, centre);

        if (Math.Abs(off) <= Fixed.FullTurn / 8 + hysteresis)
        {
            return current & 6;
        }

        var quarter = (heading + Fixed.FullTurn / 8) / (Fixed.FullTurn / 4) & 3;
        return quarter * 2;
    }

    /// <summary>The heading held at the edge of the current facing's quarter (a turn the boat couldn't make).</summary>
    public static int HoldInQuarter(int heading, int facing)
    {
        var centre = (facing & 6) * (Fixed.FullTurn / 8);
        var off = Math.Clamp(Fixed.AngleDelta(heading, centre), -Fixed.FullTurn / 8, Fixed.FullTurn / 8);
        return (centre + off) & (Fixed.FullTurn - 1);
    }
}
