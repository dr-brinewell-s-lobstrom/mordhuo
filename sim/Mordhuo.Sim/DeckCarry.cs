using System;

namespace Mordhuo.Sim;

/// <summary>
///     A body carried by a moving deck (a boat): it goes with the deck by whole tiles, or turns with it a quarter at
///     a time about the deck's centre, keeping its place within its tile and its own momentum, so riding is no
///     teleport. The server and the client's prediction apply the same carry (Protocol.Carried), so the two stay
///     exact.
/// </summary>
public static class DeckCarry
{
    /// <summary>
    ///     Turns the body clockwise by quarterTurns about the tile (pivotX, pivotY), the way a boat turns its deck
    ///     (BaseBoat.Rotate: (x, y) to (-y, x) a quarter), then moves it by (dx, dy, dz) tiles.
    /// </summary>
    public static void Apply(ref MovementState s, int dx, int dy, int dz, int quarterTurns, int pivotX, int pivotY)
    {
        var tx = s.TileX;
        var ty = s.TileY;
        var fx = s.X - Fixed.TileCenter(tx);
        var fy = s.Y - Fixed.TileCenter(ty);
        var turns = quarterTurns & 3;

        for (var i = 0; i < turns; i++)
        {
            var rx = tx - pivotX;
            var ry = ty - pivotY;
            tx = pivotX - ry;
            ty = pivotY + rx;
            (fx, fy) = (-fy, fx);
            (s.VX, s.VY) = (-s.VY, s.VX);
        }

        // A fraction on the tile's west or north edge turns onto the east or south one, which is the next tile's.
        fx = Math.Clamp(fx, -Fixed.Half, Fixed.Half - 1);
        fy = Math.Clamp(fy, -Fixed.Half, Fixed.Half - 1);

        s.X = Fixed.TileCenter(tx + dx) + fx;
        s.Y = Fixed.TileCenter(ty + dy) + fy;
        s.Z += dz;

        if (turns != 0)
        {
            s.Facing = (s.Facing + 2 * turns) & 7;
            s.Heading = (s.Heading + turns * (Fixed.FullTurn / 4)) & (Fixed.FullTurn - 1);
        }
    }
}
