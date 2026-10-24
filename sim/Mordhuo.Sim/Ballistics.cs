using System;

namespace Mordhuo.Sim;

/// <summary>A projectile in flight: position and height in tiles, velocities per tick, gravity per tick².</summary>
public struct Projectile
{
    public double X;
    public double Y;

    /// <summary>Height above GroundZ, in tiles.</summary>
    public double H;

    public double VX;
    public double VY;
    public double VZ;
    public double G;

    /// <summary>The world Z its height counts from (the shooter's).</summary>
    public int GroundZ;

    /// <summary>Its height as a world Z.</summary>
    public readonly double Z => GroundZ + H * Ballistics.ZPerTile;
}

public enum SolidKind : byte
{
    Static,
    Tree,
    Land
}

/// <summary>Something solid on a tile, from Bottom to Top in world Z (land reaches down without end).</summary>
public struct Solid
{
    public double Bottom;
    public double Top;
    public SolidKind Kind;
}

/// <summary>The host's world, for Ballistics.</summary>
public interface IFlightWorld
{
    /// <summary>
    ///     The tile's solids: its land (unless void), and whatever is impassable, a surface, a roof, a window
    ///     or stops shots (UO's line of sight). At most into.Length; gives the count.
    /// </summary>
    int Solids(int x, int y, Span<Solid> into);
}

public enum Contact : byte
{
    None,

    /// <summary>It came down on a surface (or ran into rising ground): it lies there.</summary>
    Ground,

    /// <summary>A wall, roof edge, tree or the like, not cleared: it stops against it.</summary>
    Obstacle
}

/// <summary>What a move met first: how far along the move (0 to 1), and the world Z there (for the ground, the surface's).</summary>
public struct Meeting
{
    public Contact Contact;
    public double T;
    public double Z;
    public SolidKind Kind;
}

/// <summary>
///     Arrows, bolts, spell missiles and thrown items against the world's heights (MORDHUO.md 4.29). A
///     projectile's height counts from the shooter's ground; what it meets is judged at its real height
///     where it meets it: a wall or roof edge whose top it is below stops it, a surface it comes down on
///     catches it, and a body is struck only between its feet and the top of its head. The server and the
///     offline checks run this same code on their own worlds.
/// </summary>
public static class Ballistics
{
    /// <summary>UO Z units per tile of height: a person (about 180 cm, 1.46 tiles of 123 cm) is 16 Z.</summary>
    public const double ZPerTile = 11.0;

    public const int MaxSolids = 32;

    /// <summary>
    ///     The elevation (its tangent) that carries a shot leaving at height h0 through height ha at
    ///     horizontal distance d, at speed v under gravity g (tiles and seconds): the low arc. Out of reach,
    ///     the elevation that gets it highest there.
    /// </summary>
    public static double Slope(double d, double h0, double ha, double v, double g)
    {
        // Height at d: h0 + d u - a (1 + u^2) = ha, u = tan(angle), a = g d^2 / (2 v^2).
        var a = g * d * d / (2 * v * v);
        var disc = d * d - 4 * a * (a + ha - h0);
        return a < 1e-9 ? (ha - h0) / d : disc >= 0 ? (d - Math.Sqrt(disc)) / (2 * a) : d / (2 * a);
    }

    /// <summary>One tick: moves by the velocity, takes gravity off, and gives what the world put in the way.</summary>
    public static Meeting Step(ref Projectile p, IFlightWorld world)
    {
        var ox = p.X;
        var oy = p.Y;
        var oz = p.Z;
        p.X += p.VX;
        p.Y += p.VY;
        p.H += p.VZ;
        p.VZ -= p.G;
        return Meet(world, ox, oy, oz, p.X, p.Y, p.Z);
    }

    /// <summary>
    ///     What a straight move between two points (tiles, world Z) meets first. Each tile it passes
    ///     through (its own, the next, and the corner it may cut between them) is judged from where the
    ///     move enters it to where it leaves: whatever there rises above its height on entering and starts
    ///     below where it goes stops it; what is below it is the floor it may come down on.
    /// </summary>
    public static Meeting Meet(IFlightWorld world, double ox, double oy, double oz, double x, double y, double z)
    {
        var cx = (int)Math.Floor(ox);
        var cy = (int)Math.Floor(oy);
        var tileX = (int)Math.Floor(x);
        var tileY = (int)Math.Floor(y);
        var t0 = 0.0;
        Span<Solid> solids = stackalloc Solid[MaxSolids];

        for (var i = 0; i < 3; i++)
        {
            var stepX = Math.Sign(tileX - cx);
            var stepY = Math.Sign(tileY - cy);
            var tx = stepX != 0 ? Crossing(ox, x, cx, cx + stepX) : double.MaxValue;
            var ty = stepY != 0 ? Crossing(oy, y, cy, cy + stepY) : double.MaxValue;
            var t1 = Math.Min(1, Math.Min(tx, ty));
            var meeting = InTile(world, solids, cx, cy, t0, t1, oz, z);

            if (meeting.Contact != Contact.None || t1 >= 1)
            {
                return meeting;
            }

            cx += tx <= ty ? stepX : 0;
            cy += ty <= tx ? stepY : 0;
            t0 = t1;
        }

        return default;
    }

    // The stretch of a move from t0 to t1 inside one tile.
    private static Meeting InTile(IFlightWorld world, Span<Solid> solids, int x, int y, double t0, double t1, double oz, double z)
    {
        var zIn = oz + (z - oz) * t0;
        var zOut = oz + (z - oz) * t1;
        var count = world.Solids(x, y, solids);
        var floor = double.NegativeInfinity;
        var high = Math.Max(zIn, zOut);

        for (var i = 0; i < count; i++)
        {
            var s = solids[i];

            if (s.Top <= zIn)
            {
                floor = Math.Max(floor, s.Top);
            }
            else if (s.Bottom < high)
            {
                // Ground rising above it (a hillside) takes it as the ground does.
                return new Meeting
                {
                    Contact = s.Kind == SolidKind.Land ? Contact.Ground : Contact.Obstacle, T = t0, Z = zIn, Kind = s.Kind
                };
            }
        }

        if (zOut > floor)
        {
            return default;
        }

        var t = t0 + (t1 - t0) * (zIn - floor) / Math.Max(1e-9, zIn - zOut);
        return new Meeting { Contact = Contact.Ground, T = Math.Clamp(t, t0, t1), Z = floor };
    }

    /// <summary>The highest top at or below a height on a tile: where something there would come to rest.</summary>
    public static double FloorBelow(IFlightWorld world, int x, int y, double z)
    {
        Span<Solid> solids = stackalloc Solid[MaxSolids];
        var count = world.Solids(x, y, solids);
        var floor = double.NegativeInfinity;

        for (var i = 0; i < count; i++)
        {
            if (solids[i].Top <= z + 1e-6)
            {
                floor = Math.Max(floor, solids[i].Top);
            }
        }

        return floor;
    }

    /// <summary>
    ///     Whether a shot reaches `distance` tiles out from (fromX, fromY) along the ground before the world
    ///     stops it (bodies aside), within maxTicks: an archer's check that its arc is clear to the target.
    /// </summary>
    public static bool Reaches(Projectile p, IFlightWorld world, double fromX, double fromY, double distance, int maxTicks)
    {
        for (var i = 0; i < maxTicks; i++)
        {
            var ox = p.X;
            var oy = p.Y;
            var meeting = Step(ref p, world);
            var x = ox + (p.X - ox) * meeting.T;
            var y = oy + (p.Y - oy) * meeting.T;

            if (meeting.Contact == Contact.None)
            {
                x = p.X;
                y = p.Y;
            }

            if ((x - fromX) * (x - fromX) + (y - fromY) * (y - fromY) >= distance * distance)
            {
                return true;
            }

            if (meeting.Contact != Contact.None)
            {
                return false;
            }
        }

        return false;
    }

    /// <summary>
    ///     Where to aim at a target at (tx, ty) moving at (vx, vy) tiles a second, for a shot from (sx, sy)
    ///     crossing the ground at `speed` tiles a second: where it will be when the shot arrives, led by
    ///     `share` of its motion (an archer sees the motion, not where the target will turn next).
    /// </summary>
    public static void Lead(
        double sx, double sy, double tx, double ty, double vx, double vy, double speed, double share, out double ax, out double ay
    )
    {
        ax = tx;
        ay = ty;

        for (var i = 0; i < 2; i++)
        {
            var t = Math.Sqrt((ax - sx) * (ax - sx) + (ay - sy) * (ay - sy)) / Math.Max(0.1, speed);
            ax = tx + vx * t * share;
            ay = ty + vy * t * share;
        }
    }

    /// <summary>An archer's aim spread (one standard deviation, degrees) at a skill: atZero at 0, atGm from 100.</summary>
    public static double Spread(double skill, double atZero, double atGm) =>
        atZero + (atGm - atZero) * Math.Clamp(skill / 100, 0, 1);

    /// <summary>
    ///     The arc of a shot leaving at height h0 at `speed` tiles a second that passes height `at` at distance
    ///     xh and comes down to height `ground` at distance l (tiles from where it starts, heights in tiles above
    ///     its launch ground): its slope (tan of the elevation) and the gravity, tiles a second squared, that
    ///     bends it so. Where that would take a curve upward (close in), gravity is 0: a straight line through
    ///     the first point.
    /// </summary>
    public static void ArcThrough(double h0, double xh, double at, double l, double ground, double speed, out double slope, out double gravity)
    {
        xh = Math.Max(0.3, xh);
        gravity = 0;

        // h(x) = h0 + slope x - c x^2 through (xh, at) and (l, ground).
        var c = l > xh ? ((at - h0) * l / xh - (ground - h0)) / (l * (l - xh)) : 0;

        if (c <= 0)
        {
            slope = (at - h0) / xh;
            return;
        }

        slope = (at - h0) / xh + c * xh;
        var vx = speed / Math.Sqrt(1 + slope * slope);
        gravity = 2 * c * vx * vx;
    }

    /// <summary>
    ///     A move from (ox, oy) by (sx, sy), its height going from oz by dz (world Z), against a body standing
    ///     at (cx, cy) from feet to head (world Z): the earliest point of the move (t, 0 to 1) at which it is
    ///     within reach of the body at a height the body fills, if any.
    /// </summary>
    public static bool MeetsBody(
        double ox, double oy, double sx, double sy, double oz, double dz, double cx, double cy, double reach, double feet,
        double head, out double t
    )
    {
        t = 1;
        var rx = ox - cx;
        var ry = oy - cy;
        var a = sx * sx + sy * sy;
        var c = rx * rx + ry * ry - reach * reach;
        double inFrom = 0, inTo = 1;

        if (a < 1e-12)
        {
            if (c > 0)
            {
                return false;
            }
        }
        else
        {
            // Within reach while |r + s t| <= reach: between the roots of a t^2 + b t + c = 0.
            var b = 2 * (rx * sx + ry * sy);
            var disc = b * b - 4 * a * c;

            if (disc < 0)
            {
                return false;
            }

            var root = Math.Sqrt(disc);
            inFrom = Math.Max(0, (-b - root) / (2 * a));
            inTo = Math.Min(1, (-b + root) / (2 * a));
        }

        double zFrom = 0, zTo = 1;

        if (Math.Abs(dz) < 1e-12)
        {
            if (oz < feet || oz > head)
            {
                return false;
            }
        }
        else
        {
            var ta = (feet - oz) / dz;
            var tb = (head - oz) / dz;
            zFrom = Math.Min(ta, tb);
            zTo = Math.Max(ta, tb);
        }

        var from = Math.Max(inFrom, zFrom);

        if (from > Math.Min(inTo, zTo))
        {
            return false;
        }

        t = from;
        return true;
    }

    // How far along a move from o to n (one axis) it crosses out of tile `from` into its neighbour `to`.
    private static double Crossing(double o, double n, int from, int to)
    {
        var boundary = to > from ? from + 1 : from;
        return Math.Clamp((boundary - o) / (n - o), 0, 1);
    }
}
