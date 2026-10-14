using System;

namespace Mordhuo.Sim;

/// <summary>
///     The turn cap: how fast an attack's aim may swing round while it winds up (Mordhau TurnCaps,
///     degrees a second per weapon and attack). Server and client both turn the aim with this, one
///     step per tick, so the facing a client predicts is the one the server holds.
/// </summary>
public static class AimTurn
{
    /// <summary>
    ///     Turns the aim (ax, ay) toward (tx, ty) by at most degreesPerSecond for one tick; vectors of
    ///     length Fixed.DirUnit. A cap of 0 or less, or no current aim, goes straight to the target.
    /// </summary>
    public static void Step(short ax, short ay, short tx, short ty, double degreesPerSecond, out short rx, out short ry)
    {
        if (degreesPerSecond <= 0 || ax == 0 && ay == 0 || tx == 0 && ty == 0)
        {
            rx = tx;
            ry = ty;
            return;
        }

        var from = Math.Atan2(ay, ax);
        var delta = Math.IEEERemainder(Math.Atan2(ty, tx) - from, 2 * Math.PI);
        var max = degreesPerSecond * Math.PI / 180.0 / Fixed.TicksPerSecond;

        if (Math.Abs(delta) <= max)
        {
            rx = tx;
            ry = ty;
            return;
        }

        var angle = from + Math.Sign(delta) * max;
        rx = (short)Math.Round(Math.Cos(angle) * Fixed.DirUnit);
        ry = (short)Math.Round(Math.Sin(angle) * Fixed.DirUnit);
    }
}
