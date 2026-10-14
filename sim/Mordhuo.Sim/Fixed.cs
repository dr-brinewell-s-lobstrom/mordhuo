using System;

namespace Mordhuo.Sim;

/// <summary>
///     Fixed-point helpers. Positions are longs in 1/2^20 tile; everything the simulation decides
///     is integer arithmetic, so client prediction and server agree bit for bit.
/// </summary>
public static class Fixed
{
    public const int Shift = 20;
    public const long One = 1L << Shift;
    public const long Half = One >> 1;

    /// <summary>Unit length of an input direction vector.</summary>
    public const int DirUnit = 4096;

    /// <summary>Binary angle: a full turn is 65536.</summary>
    public const int FullTurn = 65536;

    /// <summary>
    ///     Simulation steps a second: 30 by default, 60 allowed. Chosen by the server at startup and
    ///     sent to the client in Welcome; both must use the same rate, and every per-tick quantity
    ///     (TickParams, timings converted from ms) must be derived after it is set.
    /// </summary>
    public static int TicksPerSecond { get; private set; } = 30;

    public static void SetTicksPerSecond(int ticksPerSecond)
    {
        if (ticksPerSecond is not (30 or 60))
        {
            throw new ArgumentOutOfRangeException(nameof(ticksPerSecond), ticksPerSecond, "30 or 60 ticks a second");
        }

        TicksPerSecond = ticksPerSecond;
    }

    public static int Tile(long pos) => (int)(pos >> Shift);

    public static long TileCenter(int tile) => ((long)tile << Shift) + Half;

    /// <summary>Exact integer square root (floor). Double sqrt is correctly rounded; the loops fix the last unit.</summary>
    public static long ISqrt(long n)
    {
        if (n <= 0)
        {
            return 0;
        }

        var r = (long)Math.Sqrt(n);

        while (r * r > n)
        {
            r--;
        }

        while ((r + 1) * (r + 1) <= n)
        {
            r++;
        }

        return r;
    }

    public static long Length(long x, long y) => ISqrt(x * x + y * y);

    /// <summary>
    ///     Binary angle of a tile-space vector, measured clockwise from North (0, -1): North 0,
    ///     East 16384, South 32768, West 49152. Integer approximation, max error about 0.25°.
    /// </summary>
    public static int Angle(long x, long y)
    {
        long u = x;  // East component
        long w = -y; // North component

        if (u == 0 && w == 0)
        {
            return 0;
        }

        long au = Math.Abs(u);
        long aw = Math.Abs(w);
        int b = au <= aw ? AtanUnit((au << 16) / aw) : 16384 - AtanUnit((aw << 16) / au);

        int a;

        if (u >= 0 && w >= 0)
        {
            a = b;
        }
        else if (u >= 0)
        {
            a = 32768 - b;
        }
        else if (w < 0)
        {
            a = 32768 + b;
        }
        else
        {
            a = FullTurn - b;
        }

        return a & (FullTurn - 1);
    }

    /// <summary>atan(r) for r in [0, 1] (Q16), in binary-angle units [0, 8192].</summary>
    private static int AtanUnit(long r)
    {
        // atan(r) ~ (pi/4) r + 0.273 r (1 - r); 0.273 rad = 2848 binary units (Q16 below).
        long linear = (r * 8192) >> 16;
        long bulge = ((r * (65536 - r)) >> 16) * 2848 >> 16;
        return (int)(linear + bulge);
    }

    /// <summary>Signed difference a - b, wrapped to [-32768, 32767].</summary>
    public static int AngleDelta(int a, int b) => (short)(a - b);
}
