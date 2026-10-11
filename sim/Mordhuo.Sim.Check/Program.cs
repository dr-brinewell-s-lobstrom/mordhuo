using System;
using Mordhuo.Sim;

// Runs the movement model through fixed scenarios and prints the feel in tiles and seconds,
// plus checks the invariants client prediction depends on (determinism, wall clamping).

var p = new TickParams(new MovementParams());
var open = new OpenField();
var failures = 0;

Report("walk from rest to 95% speed", Accelerate(false, 0.95));
Report("run from rest to 95% speed", Accelerate(true, 0.95));
Report("stop from walk (skid)", Stop(false));
Report("stop from run (skid)", Stop(true));
Report("90° turn at run (sideways drift)", Turn(true, 4096, 0, 0, 4096));
Report("reverse at run (time to turn round)", Reverse(true));
Check("same inputs give identical state", Deterministic());
Check("wall stops movement at the tile edge", WallClamp());
Check("diagonal into a wall slides along it", WallSlide());
Check("facing follows velocity with hysteresis", Facing());
Report("backpedal (walk, facing the aim)", TopSpeed(-1, 0, true, true));
Report("strafe (run asked, facing the aim)", TopSpeed(0, 1, true, true));
Report("forward (run, facing the aim)", TopSpeed(1, 0, true, true));
Check("at rest, facing turns to the aim", FacingAtRest());
Report("attacking (run asked)", AttackingSpeed());
Check("a body can't be walked through", BodyBlocks());
Check("walking into a body glides around it", BodyGlide());
Check("moving, facing ignores the aim", FacingMovingIgnoresAim());
Check("face-aim holds facing while backpedalling", FacingAimWhileBackpedal());

Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;

static double Tiles(long fixedValue) => fixedValue / (double)Fixed.One;

static double TilesPerSecond(long perTick) => perTick * (double)Fixed.TicksPerSecond / Fixed.One;

string Accelerate(bool run, double fraction)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, run);
    var target = (run ? p.RunSpeed : p.WalkSpeed) * fraction;
    var start = s.X;

    for (var tick = 1; tick <= 300; tick++)
    {
        MovementSim.Step(ref s, input, p, open);

        if (s.VX >= target)
        {
            return $"{tick / 30.0:F2} s, {Tiles(s.X - start):F2} tiles covered";
        }
    }

    return "never";
}

string Stop(bool run)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var go = MovementInput.FromVector(1, 0, run);

    for (var i = 0; i < 90; i++)
    {
        MovementSim.Step(ref s, go, p, open);
    }

    var from = TilesPerSecond(s.VX);
    var start = s.X;
    var ticks = 0;

    while (s.VX != 0 && ticks < 300)
    {
        MovementSim.Step(ref s, default, p, open);
        ticks++;
    }

    return $"from {from:F2} tiles/s: {ticks / 30.0:F2} s, slides {Tiles(s.X - start):F2} tiles";
}

string Turn(bool run, short ax, short ay, short bx, short by)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var a = new MovementInput { DirX = ax, DirY = ay, Run = run };
    var b = new MovementInput { DirX = bx, DirY = by, Run = run };

    for (var i = 0; i < 90; i++)
    {
        MovementSim.Step(ref s, a, p, open);
    }

    var startX = s.X;
    var ticks = 0;

    // Count until the old-direction component has nearly died away.
    while (Math.Abs(s.VX) > p.WalkSpeed / 10 && ticks < 300)
    {
        MovementSim.Step(ref s, b, p, open);
        ticks++;
    }

    return $"{ticks / 30.0:F2} s, drifts {Tiles(s.X - startX):F2} tiles in the old direction";
}

string Reverse(bool run)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var fwd = MovementInput.FromVector(1, 0, run);
    var back = MovementInput.FromVector(-1, 0, run);

    for (var i = 0; i < 90; i++)
    {
        MovementSim.Step(ref s, fwd, p, open);
    }

    var startX = s.X;
    var ticks = 0;

    while (s.VX > 0 && ticks < 300)
    {
        MovementSim.Step(ref s, back, p, open);
        ticks++;
    }

    return $"{ticks / 30.0:F2} s to stop going forward, overshoots {Tiles(s.X - startX):F2} tiles";
}

bool Deterministic()
{
    var a = MovementState.AtTile(100, 100, 0, 0);
    var b = a;
    var rng = new Random(1234);

    for (var i = 0; i < 2000; i++)
    {
        var input = MovementInput.FromVector(rng.Next(-100, 101), rng.Next(-100, 101), rng.Next(2) == 0);
        MovementSim.Step(ref a, input, p, open);
        MovementSim.Step(ref b, input, p, open);
    }

    return a.X == b.X && a.Y == b.Y && a.VX == b.VX && a.VY == b.VY && a.Facing == b.Facing;
}

bool WallClamp()
{
    var wall = new WallAtX(102);
    var s = MovementState.AtTile(100, 100, 0, 2);
    var go = MovementInput.FromVector(1, 0, true);

    for (var i = 0; i < 120; i++)
    {
        MovementSim.Step(ref s, go, p, wall);
    }

    return s.TileX == 101 && s.VX == 0 && s.X == ((long)102 << Fixed.Shift) - 1;
}

bool WallSlide()
{
    var wall = new WallAtX(102);
    var s = MovementState.AtTile(100, 100, 0, 3);
    var diag = MovementInput.FromVector(1, 1, false);

    for (var i = 0; i < 120; i++)
    {
        MovementSim.Step(ref s, diag, p, wall);
    }

    return s.TileX == 101 && s.TileY > 102;
}

bool Facing()
{
    var s = MovementState.AtTile(100, 100, 0, 0);

    // Due East is direction 2.
    for (var i = 0; i < 60; i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(1, 0, false), p, open);
    }

    if (s.Facing != 2)
    {
        return false;
    }

    // 25° toward South-East from East is past the 22.5° boundary but inside the hysteresis: stays East.
    for (var i = 0; i < 60; i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(906, 423, false), p, open);
    }

    if (s.Facing != 2)
    {
        return false;
    }

    // 40° is beyond it: turns to Down (SE, direction 3).
    for (var i = 0; i < 60; i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(766, 643, false), p, open);
    }

    return s.Facing == 3;
}

// Steady speed moving along (dx, dy) with the aim due East.
string TopSpeed(int dx, int dy, bool run, bool faceAim)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(dx, dy, run).WithAim(1, 0, faceAim);

    for (var i = 0; i < 150; i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return $"{TilesPerSecond(Fixed.Length(s.VX, s.VY)):F2} tiles/s, facing {s.Facing}";
}

string AttackingSpeed()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, true);
    input.Attacking = true;

    for (var i = 0; i < 150; i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return $"{TilesPerSecond(Fixed.Length(s.VX, s.VY)):F2} tiles/s";
}

bool BodyBlocks()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    BodyCircle[] other = [new BodyCircle { X = Fixed.TileCenter(102), Y = Fixed.TileCenter(100) }];
    var go = MovementInput.FromVector(1, 0, false);
    var closest = long.MaxValue;

    for (var i = 0; i < 120; i++)
    {
        MovementSim.Step(ref s, go, p, open, other);
        closest = Math.Min(closest, Fixed.Length(s.X - other[0].X, s.Y - other[0].Y));
    }

    return closest >= p.BodyDistance - 2;
}

bool BodyGlide()
{
    // Slightly off-centre: the mover should end up past the body, never inside it.
    var s = MovementState.AtTile(100, 100, 0, 2);
    s.Y += Fixed.One / 10;
    BodyCircle[] other = [new BodyCircle { X = Fixed.TileCenter(102), Y = Fixed.TileCenter(100) }];
    var go = MovementInput.FromVector(1, 0, false);

    for (var i = 0; i < 150; i++)
    {
        MovementSim.Step(ref s, go, p, open, other);

        if (Fixed.Length(s.X - other[0].X, s.Y - other[0].Y) < p.BodyDistance - 2)
        {
            return false;
        }
    }

    return s.X > other[0].X;
}

bool FacingAtRest()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    MovementSim.Step(ref s, default(MovementInput).WithAim(0, 1, false), p, open);
    return s.Facing == 4;
}

bool FacingMovingIgnoresAim()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, false).WithAim(0, -1, false);

    for (var i = 0; i < 30; i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return s.Facing == 2;
}

bool FacingAimWhileBackpedal()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(-1, 0, false).WithAim(1, 0, true);

    for (var i = 0; i < 30; i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return s.Facing == 2 && s.VX < 0;
}

void Report(string name, string value) => Console.WriteLine($"{name,-42} {value}");

void Check(string name, bool ok)
{
    Console.WriteLine($"{name,-42} {(ok ? "ok" : "FAILED")}");

    if (!ok)
    {
        failures++;
    }
}

internal sealed class OpenField : IStepProvider
{
    public bool CanStep(int x, int y, int z, int dir, out int newZ)
    {
        newZ = z;
        return true;
    }
}

/// <summary>Every tile with x >= WallX is impassable.</summary>
internal sealed class WallAtX : IStepProvider
{
    private readonly int _wallX;

    public WallAtX(int wallX) => _wallX = wallX;

    public bool CanStep(int x, int y, int z, int dir, out int newZ)
    {
        newZ = z;
        return x + Direction8.Dx(dir) < _wallX;
    }
}
