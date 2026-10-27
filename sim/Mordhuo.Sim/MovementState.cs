namespace Mordhuo.Sim;

/// <summary>Authoritative movement state of one mobile. Positions in 1/2^20 tile.</summary>
public struct MovementState
{
    public long X;
    public long Y;
    public int Z;

    /// <summary>Velocity in 1/2^20 tile per tick.</summary>
    public long VX;
    public long VY;

    /// <summary>UO direction 0-7 the sprite faces.</summary>
    public int Facing;

    /// <summary>Ticks of a jump still in the air (0: on the ground), then ticks before another may start.</summary>
    public int JumpTicks;

    public int JumpCooldown;

    /// <summary>The air time of the jump under way, in ticks (on foot and mounted differ): how far through it is.</summary>
    public int JumpLength;

    /// <summary>In the air: no steering, no friction, and no other body is met.</summary>
    public bool Airborne => JumpTicks > 0;

    /// <summary>A ridden mount's heading (binary angle, Fixed.FullTurn), valid while HasHeading.</summary>
    public int Heading;

    public bool HasHeading;

    /// <summary>Ticks a mount still stands stopped after running into something at a gallop.</summary>
    public int CrashTicks;

    public int TileX => Fixed.Tile(X);

    public int TileY => Fixed.Tile(Y);

    public static MovementState AtTile(int x, int y, int z, int facing) =>
        new()
        {
            X = Fixed.TileCenter(x),
            Y = Fixed.TileCenter(y),
            Z = z,
            Facing = facing & 7
        };
}

/// <summary>One tick of player input.</summary>
public struct MovementInput
{
    /// <summary>Direction in tile space, length Fixed.DirUnit, or (0, 0) for no input.</summary>
    public short DirX;
    public short DirY;
    public bool Run;

    /// <summary>Where the player points (the cursor), tile space, length Fixed.DirUnit, or (0, 0) for none.</summary>
    public short AimX;
    public short AimY;

    /// <summary>
    ///     Facing follows the aim even while moving (strafe and backpedal), and movement away from it
    ///     is slowed. Without it, facing follows velocity while moving and the aim only at rest.
    /// </summary>
    public bool FaceAim;

    /// <summary>How far the cursor is from the player, in 1/256 tile (0: unknown). Throws land there.</summary>
    public ushort AimDistance;

    /// <summary>The aim is a body under the cursor (shots go for centre mass), not a ground point (shots land there).</summary>
    public bool AimBody;

    /// <summary>
    ///     The world Z of the aim point (a body's feet, or the surface under the cursor), when the client
    ///     sent one (HasAimZ); shots and throws are solved toward that height.
    /// </summary>
    public sbyte AimZ;

    public bool HasAimZ;

    /// <summary>Crouch key held. Movement ignores it; it travels with the input so observers see it.</summary>
    public bool Crouch;

    /// <summary>An attack is winding up or releasing: speed is capped at a share of walk speed, no sprint.</summary>
    public bool Attacking;

    /// <summary>Take off this tick (ignored in the air, in the cooldown, or a mount stopped by a crash).</summary>
    public bool Jump;

    /// <summary>
    ///     Riding: speeds and acceleration scale by the mount modifier, and a jump is the mount's. Not sent: each
    ///     host sets it from the mobile's own mount (the server never takes the client's word).
    /// </summary>
    public bool Mounted;

    /// <summary>
    ///     The rider holds a couched lance: the mount turns MountCouchTurnFactor times slower. Not sent:
    ///     the server sets it from the rider's combat state, the client from the couch action's flag.
    /// </summary>
    public bool Couched;

    public bool HasDirection => DirX != 0 || DirY != 0;

    public bool HasAim => AimX != 0 || AimY != 0;

    /// <summary>Builds an input from any tile-space vector, normalised with integer maths.</summary>
    public static MovementInput FromVector(long x, long y, bool run)
    {
        var input = new MovementInput { Run = run };
        Normalize(x, y, out input.DirX, out input.DirY);
        return input;
    }

    /// <summary>The same input pointing at a tile-space aim vector; (0, 0) clears the aim.</summary>
    public MovementInput WithAim(long x, long y, bool faceAim)
    {
        var input = this;
        Normalize(x, y, out input.AimX, out input.AimY);
        input.FaceAim = faceAim && input.HasAim;
        return input;
    }

    private static void Normalize(long x, long y, out short nx, out short ny)
    {
        var len = Fixed.Length(x, y);

        if (len == 0)
        {
            nx = 0;
            ny = 0;
            return;
        }

        nx = (short)(x * Fixed.DirUnit / len);
        ny = (short)(y * Fixed.DirUnit / len);
    }
}

/// <summary>Another mobile's body, a circle on the ground at a position in 1/2^20 tile.</summary>
public struct BodyCircle
{
    public long X;
    public long Y;

    /// <summary>
    ///     Its serial is lower than the mover's. Only breaks the tie of two bodies on the very same
    ///     point, standing still: the mover leaves east of a body with a lower serial and west of one
    ///     with a higher, so the two go opposite ways.
    /// </summary>
    public bool First;
}

/// <summary>Answers whether a one-tile step is allowed, using the host's own walk rules.</summary>
public interface IStepProvider
{
    /// <summary>Can the mobile step from (x, y, z) one tile in UO direction dir? Gives the Z it lands at.</summary>
    bool CanStep(int x, int y, int z, int dir, out int newZ);
}

/// <summary>What a tick did, beyond the new state.</summary>
public struct StepResult
{
    /// <summary>UO direction of the tile step taken this tick, or -1 if the tile did not change.</summary>
    public int StepDir;

    public bool Blocked;

    /// <summary>A jump took off this tick (the host charges its stamina and tells observers).</summary>
    public bool JumpStarted;

    /// <summary>A mount ran into something at a gallop this tick (the host rears it and makes it neigh).</summary>
    public bool MountCrashStarted;

    /// <summary>
    ///     This tick's velocity before other bodies bent it (CollideBodies): what the mobile was moving
    ///     at when it met them, for the host's trample, which the bend would otherwise hide.
    /// </summary>
    public long IntendedVX;

    public long IntendedVY;
}
