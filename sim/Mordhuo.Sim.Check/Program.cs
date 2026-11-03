using System;
using Mordhuo.Sim;

// Runs the movement model through fixed scenarios and prints the feel in tiles and seconds,
// plus checks the invariants client prediction depends on (determinism, wall clamping).

// --hz 60 runs every scenario at that tick rate (default 30); loop lengths below are in 30 Hz ticks.
if (args.Length >= 2 && args[0] == "--hz")
{
    Fixed.SetTicksPerSecond(int.Parse(args[1]));
}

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
Check("an overlap is eased apart at a nudge, not sprung", OverlapNudge());
Check("two bodies standing on one point come apart", SamePointSeparates());
Check("moving, facing ignores the aim", FacingMovingIgnoresAim());
Check("face-aim holds facing while backpedalling", FacingAimWhileBackpedal());
Report("jump on foot / mounted", JumpReport());
Check("a jump from a run passes over a body standing in the way", JumpOverBody());
Check("in the air nothing steers or slows: the take-off's velocity is kept to the landing", JumpKeepsMomentum());
Check("no second jump until the landing's cooldown ends", JumpCooldown());
Check("a wall still stops a jump at the tile edge", JumpWall());
Report("mounted walk / run", $"{MountedTop(false):F2} / {MountedTop(true):F2} tiles/s");
Check("mounted: walk 5 and run 10 tiles/s (UO: 200 and 100 ms a tile)", MountedSpeeds());
Check("mounted: a jump stays in the air MountJumpTicks", MountedJump());
Check("mounted: a jump asked standing still rears instead", MountedStandingJumpRears());
Check("turn cap: 180 degrees at 250/s takes 0.72 s", Math.Abs(TurnCapTicks(250) / (double)Fixed.TicksPerSecond - 0.72) < 0.02);
Report("mounted walk to gallop (5 to 9.9 tiles/s)", MountedSprintReport());
Check("mounted: walk to gallop takes about 2 s", Math.Abs(MountedSprintSeconds() - 2.0) < 0.15);
Check("mounted: swinging doesn't slow the horse", MountedSwingSpeed());
Report("mounted: a full turn standing / at full gallop", $"{MountedCircleSeconds(false):F2} / {MountedCircleSeconds(true):F2} s");
Check("mounted: a full turn takes 2 s standing and 5 s at full gallop",
    Math.Abs(MountedCircleSeconds(false) - 2.0) < 0.1 && Math.Abs(MountedCircleSeconds(true) - 5.0) < 0.15);
Check("mounted: a wall at a gallop stops it dead for MountCrashMs; it still turns", MountedCrash());
Check("mounted: a wall at a walk is no crash", !MountedWalkCrash());
Check("mounted: a wall met at 60° at a gallop glances: no crash, it slides on along the wall", MountedGlance(60, true));
Check("mounted: a wall met at 15° glances too, scraping along (MountCrashAngleDegrees 10)", MountedGlance(15, false));
Check("mounted: a wall met 5° off head-on at full gallop is a crash", !MountedGlance(5, false));
Check("mounted: a wall head-on short of full gallop is no crash", !MountedShortCrash());
Check("mounted: standing, the horse turns to the cursor through a rider's attack", MountedStandingSwing());
Check("mounted: a couched lance turns the horse 4x slower", Math.Abs(MountedCouchedCircleSeconds() - 8.0) < 0.2);

Check("shot: the solved arc passes through the aim point (12 tiles, 2 tiles up)", ShotThroughAim());
Check("shot: flush against a roofed wall it strikes the wall and falls at its foot", ShotFlushFalls());
Check("shot: a body on a roof edge behind a parapet is hit from 3.5 tiles out, not 2.5", ShotRoofEdge());
Check("shot: an arrow coming down on a roof lies on the roof", ShotLandsOnRoof());
Check("shot: a body on the ground under an arrow passing at roof height isn't struck", ShotOverHead());
Check("missile: a straight missile from too close dissipates on the wall", MissileMeetsWall());
Check("NPC archer: no clear arc to the roof edge from 2.5 tiles out, a clear one from 3.5", ArcClearFromBack());
Check("NPC archer: a lead of 0.8 aims 80% of the way to where a walking target will be", LeadShare());
Check("player shot: chest height over the tile aimed at, down 4 tiles beyond it (10 tiles)", PlayerArc(10, out _));
Check("player shot: close in (2 tiles) a straight line, no gravity", PlayerArc(2, out var g2) && g2 == 0);

Check("deck carry: a boat's step moves a rider by whole tiles, keeping their place in the tile and momentum", CarryStep());
Check("deck carry: a quarter turn lands where BaseBoat.Rotate puts the tile, turning momentum and facing", CarryTurn());
Check("deck carry: four quarter turns bring a rider back exactly", CarryFullCircle());

Report("boat: rest to full speed / full speed to rest", $"{BoatSeconds(true):F2} / {BoatSeconds(false):F2} s");
Check("boat: steered with run, it reaches 2 tiles/s and no more", Math.Abs(BoatTop(true) - 2.0) < 0.01);
Check("boat: steered without run, half: 1 tile/s", Math.Abs(BoatTop(false) - 1.0) < 0.01);
Check("boat: a full circle takes its circle time (4 s)", Math.Abs(BoatCircleSeconds() - 4.0) < 0.05);
Check("boat: the drawn facing holds past 45 degrees by the margin, then turns a quarter", BoatQuarter());

Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
return failures == 0 ? 0 : 1;

static double Tiles(long fixedValue) => fixedValue / (double)Fixed.One;

static int T(int ticksAt30) => ticksAt30 * Fixed.TicksPerSecond / 30;

static double TilesPerSecond(long perTick) => perTick * (double)Fixed.TicksPerSecond / Fixed.One;

string Accelerate(bool run, double fraction)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, run);
    var target = (run ? p.RunSpeed : p.WalkSpeed) * fraction;
    var start = s.X;

    for (var tick = 1; tick <= T(300); tick++)
    {
        MovementSim.Step(ref s, input, p, open);

        if (s.VX >= target)
        {
            return $"{tick / (double)Fixed.TicksPerSecond:F2} s, {Tiles(s.X - start):F2} tiles covered";
        }
    }

    return "never";
}

string Stop(bool run)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var go = MovementInput.FromVector(1, 0, run);

    for (var i = 0; i < T(90); i++)
    {
        MovementSim.Step(ref s, go, p, open);
    }

    var from = TilesPerSecond(s.VX);
    var start = s.X;
    var ticks = 0;

    while (s.VX != 0 && ticks < T(300))
    {
        MovementSim.Step(ref s, default, p, open);
        ticks++;
    }

    return $"from {from:F2} tiles/s: {ticks / (double)Fixed.TicksPerSecond:F2} s, slides {Tiles(s.X - start):F2} tiles";
}

string Turn(bool run, short ax, short ay, short bx, short by)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var a = new MovementInput { DirX = ax, DirY = ay, Run = run };
    var b = new MovementInput { DirX = bx, DirY = by, Run = run };

    for (var i = 0; i < T(90); i++)
    {
        MovementSim.Step(ref s, a, p, open);
    }

    var startX = s.X;
    var ticks = 0;

    // Count until the old-direction component has nearly died away.
    while (Math.Abs(s.VX) > p.WalkSpeed / 10 && ticks < T(300))
    {
        MovementSim.Step(ref s, b, p, open);
        ticks++;
    }

    return $"{ticks / (double)Fixed.TicksPerSecond:F2} s, drifts {Tiles(s.X - startX):F2} tiles in the old direction";
}

string Reverse(bool run)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var fwd = MovementInput.FromVector(1, 0, run);
    var back = MovementInput.FromVector(-1, 0, run);

    for (var i = 0; i < T(90); i++)
    {
        MovementSim.Step(ref s, fwd, p, open);
    }

    var startX = s.X;
    var ticks = 0;

    while (s.VX > 0 && ticks < T(300))
    {
        MovementSim.Step(ref s, back, p, open);
        ticks++;
    }

    return $"{ticks / (double)Fixed.TicksPerSecond:F2} s to stop going forward, overshoots {Tiles(s.X - startX):F2} tiles";
}

static BoatParams BoatTestParams() => BoatParams.ForTicks(2.0, 1.0, 2.0, 4000);

double BoatTop(bool run)
{
    var s = new BoatState();
    var input = MovementInput.FromVector(0, -1, run);
    var p = BoatTestParams();

    for (var i = 0; i < Fixed.TicksPerSecond * 10; i++)
    {
        BoatSim.Steer(ref s, input, p);
    }

    return s.Speed * (double)Fixed.TicksPerSecond / Fixed.One;
}

double BoatSeconds(bool up)
{
    var s = new BoatState();
    var p = BoatTestParams();
    var ticks = 0;

    if (up)
    {
        var input = MovementInput.FromVector(0, -1, true);

        while (s.Speed < p.TopSpeed && ticks < 10000)
        {
            BoatSim.Steer(ref s, input, p);
            ticks++;
        }
    }
    else
    {
        s.Speed = p.TopSpeed;

        while (s.Speed > 0 && ticks < 10000)
        {
            BoatSim.Steer(ref s, default, p);
            ticks++;
        }
    }

    return ticks / (double)Fixed.TicksPerSecond;
}

double BoatCircleSeconds()
{
    var p = BoatTestParams();
    var s = new BoatState();
    var turned = 0L;
    var ticks = 0;

    // Steered always a quarter ahead of the heading, so it turns at its full rate.
    while (turned < Fixed.FullTurn && ticks < 100000)
    {
        var aim = (s.Heading + Fixed.FullTurn / 4) * (2 * Math.PI / Fixed.FullTurn);
        var input = MovementInput.FromVector((long)(Math.Sin(aim) * 4096), (long)(-Math.Cos(aim) * 4096), true);
        var before = s.Heading;
        BoatSim.Steer(ref s, input, p);
        turned += Fixed.AngleDelta(s.Heading, before);
        ticks++;
    }

    return ticks / (double)Fixed.TicksPerSecond;
}

bool BoatQuarter()
{
    const int margin = Fixed.FullTurn / 36;   // 10 degrees
    var east = Fixed.FullTurn / 4;
    var at50 = east + Fixed.FullTurn * 50 / 360;
    var at60 = east + Fixed.FullTurn * 60 / 360;
    return BoatSim.QuarterFacing(at50, 2, margin) == 2 && BoatSim.QuarterFacing(at60, 2, margin) == 4 &&
           BoatSim.QuarterFacing(Fixed.FullTurn - Fixed.FullTurn * 60 / 360, 0, margin) == 6 &&
           BoatSim.HoldInQuarter(at60, 2) == east + Fixed.FullTurn / 8;
}

bool CarryStep()
{
    var s = MovementState.AtTile(100, 200, 0, 2);
    s.X += Fixed.One / 4;
    s.Y -= Fixed.One / 8;
    s.VX = 1234;
    s.VY = -567;
    var before = s;
    DeckCarry.Apply(ref s, 3, -1, 0, 0, 0, 0);
    return s.TileX == 103 && s.TileY == 199 && s.X - before.X == 3 * Fixed.One && s.Y - before.Y == -Fixed.One &&
           s.VX == 1234 && s.VY == -567 && s.Facing == 2;
}

bool CarryTurn()
{
    // A rider two tiles east of the boat's centre, a quarter tile further east within their tile, moving east.
    var s = MovementState.AtTile(52, 40, 0, 2);
    s.X += Fixed.One / 4;
    s.VX = 1000;
    s.HasHeading = true;
    s.Heading = Fixed.FullTurn / 4;
    DeckCarry.Apply(ref s, 0, 0, 0, 1, 50, 40);

    // BaseBoat.Rotate turns (2, 0) to (0, 2): south of the centre; east within the tile turns to south, moving south.
    return s.TileX == 50 && s.TileY == 42 && s.X == Fixed.TileCenter(50) && s.Y == Fixed.TileCenter(42) + Fixed.One / 4 &&
           s.VX == 0 && s.VY == 1000 && s.Facing == 4 && s.Heading == Fixed.FullTurn / 2;
}

bool CarryFullCircle()
{
    var s = MovementState.AtTile(57, 33, 5, 1);
    s.X += 12345;
    s.Y -= 54321;
    s.VX = -77;
    s.VY = 88;
    var before = s;

    for (var i = 0; i < 4; i++)
    {
        DeckCarry.Apply(ref s, 0, 0, 0, 1, 50, 40);
    }

    return s.X == before.X && s.Y == before.Y && s.VX == before.VX && s.VY == before.VY && s.Facing == before.Facing;
}

bool Deterministic()
{
    var a = MovementState.AtTile(100, 100, 0, 0);
    var b = a;
    var rng = new Random(1234);

    for (var i = 0; i < T(2000); i++)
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

    for (var i = 0; i < T(120); i++)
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

    for (var i = 0; i < T(120); i++)
    {
        MovementSim.Step(ref s, diag, p, wall);
    }

    return s.TileX == 101 && s.TileY > 102;
}

bool Facing()
{
    var s = MovementState.AtTile(100, 100, 0, 0);

    // Due East is direction 2.
    for (var i = 0; i < T(60); i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(1, 0, false), p, open);
    }

    if (s.Facing != 2)
    {
        return false;
    }

    // 25° toward South-East from East is past the 22.5° boundary but inside the hysteresis: stays East.
    for (var i = 0; i < T(60); i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(906, 423, false), p, open);
    }

    if (s.Facing != 2)
    {
        return false;
    }

    // 40° is beyond it: turns to Down (SE, direction 3).
    for (var i = 0; i < T(60); i++)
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

    for (var i = 0; i < T(150); i++)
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

    for (var i = 0; i < T(150); i++)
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

    for (var i = 0; i < T(120); i++)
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

    for (var i = 0; i < T(150); i++)
    {
        MovementSim.Step(ref s, go, p, open, other);

        if (Fixed.Length(s.X - other[0].X, s.Y - other[0].Y) < p.BodyDistance - 2)
        {
            return false;
        }
    }

    return s.X > other[0].X;
}

bool OverlapNudge()
{
    // Someone got up under another: a third of a body apart, standing still.
    var s = MovementState.AtTile(100, 100, 0, 2);
    BodyCircle[] other = [new BodyCircle { X = s.X + p.BodyDistance / 3, Y = s.Y }];
    var idle = MovementInput.FromVector(0, 0, false);

    for (var i = 0; i < T(30); i++)
    {
        var x = s.X;
        var y = s.Y;
        MovementSim.Step(ref s, idle, p, open, other);

        if (Fixed.Length(s.X - x, s.Y - y) > p.WalkSpeed / 2 + 2)
        {
            return false;
        }
    }

    return Fixed.Length(s.X - other[0].X, s.Y - other[0].Y) >= p.BodyDistance - 2;
}

bool SamePointSeparates()
{
    // Both sims step with the other as their body, as on the server; same tile, same facing.
    var a = MovementState.AtTile(100, 100, 0, 2);
    var b = MovementState.AtTile(100, 100, 0, 2);
    var idle = MovementInput.FromVector(0, 0, false);

    for (var i = 0; i < T(30); i++)
    {
        BodyCircle[] forA = [new BodyCircle { X = b.X, Y = b.Y, First = false }];
        BodyCircle[] forB = [new BodyCircle { X = a.X, Y = a.Y, First = true }];
        MovementSim.Step(ref a, idle, p, open, forA);
        MovementSim.Step(ref b, idle, p, open, forB);
    }

    return Fixed.Length(a.X - b.X, a.Y - b.Y) >= p.BodyDistance - 2;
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

    for (var i = 0; i < T(30); i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return s.Facing == 2;
}

bool FacingAimWhileBackpedal()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(-1, 0, false).WithAim(1, 0, true);

    for (var i = 0; i < T(30); i++)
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

// Running east at a body two tiles ahead, a jump asked for when it is a tile away. Returns how far east
// the mover got and whether it ever stood inside the body.
long JumpAtBody(bool jump, out bool overlapped)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var start = s.X;
    BodyCircle[] other = [new BodyCircle { X = Fixed.TileCenter(102), Y = Fixed.TileCenter(100) }];
    overlapped = false;

    for (var i = 0; i < T(60); i++)
    {
        var input = MovementInput.FromVector(1, 0, true);
        input.Jump = jump && other[0].X - s.X <= Fixed.One && !s.Airborne;
        MovementSim.Step(ref s, input, p, open, other);
        overlapped |= Fixed.Length(s.X - other[0].X, s.Y - other[0].Y) < p.BodyDistance / 2;
    }

    return s.X - start;
}

string JumpReport() =>
    $"{p.JumpTicks / (double)Fixed.TicksPerSecond:F3} s / {p.MountJumpTicks / (double)Fixed.TicksPerSecond:F3} s in the air, " +
    $"cooldown {p.JumpCooldownTicks / (double)Fixed.TicksPerSecond:F2} s";

bool JumpOverBody()
{
    var blocked = JumpAtBody(false, out _);
    var jumped = JumpAtBody(true, out var overlapped);
    return overlapped && Tiles(jumped) > Tiles(blocked) + 1.0;
}

bool JumpKeepsMomentum()
{
    var s = MovementState.AtTile(100, 100, 0, 2);

    // Up to a run, then a jump with the stick let go and pulled back: neither may change the speed.
    for (var i = 0; i < T(45); i++)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(1, 0, true), p, open);
    }

    var ask = MovementInput.FromVector(1, 0, true);
    ask.Jump = true;
    MovementSim.Step(ref s, ask, p, open);
    var takeoff = s.VX;

    while (s.Airborne)
    {
        MovementSim.Step(ref s, MovementInput.FromVector(-1, 0, false), p, open);

        if (s.Airborne && s.VX != takeoff)
        {
            return false;
        }
    }

    // Back on the ground, the pull back brakes it at once.
    MovementSim.Step(ref s, MovementInput.FromVector(-1, 0, false), p, open);
    return takeoff > 0 && s.VX < takeoff;
}

bool JumpCooldown()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var ask = default(MovementInput);
    ask.Jump = true;
    var starts = 0;

    // Asking every tick: one jump, then nothing until it has landed and the cooldown has run out.
    for (var i = 0; i < p.JumpTicks + p.JumpCooldownTicks; i++)
    {
        if (MovementSim.Step(ref s, ask, p, open).JumpStarted)
        {
            starts++;
        }
    }

    var again = MovementSim.Step(ref s, ask, p, open).JumpStarted;
    return starts == 1 && again;
}

bool JumpWall()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var wall = new WallAtX(101);

    for (var i = 0; i < T(30); i++)
    {
        var input = MovementInput.FromVector(1, 0, true);
        input.Jump = i == 10;
        MovementSim.Step(ref s, input, p, wall);
    }

    return s.TileX == 100 && s.X == ((long)101 << Fixed.Shift) - 1;
}

double MountedTop(bool run)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, run);
    input.Mounted = true;

    for (var i = 0; i < T(150); i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return TilesPerSecond(Fixed.Length(s.VX, s.VY));
}

bool MountedSpeeds() => Math.Abs(MountedTop(false) - 5.0) < 0.05 && Math.Abs(MountedTop(true) - 10.0) < 0.05;

// From a steady mounted walk, gallop: seconds to 99 % of gallop speed, and the speed each half second.
double MountedSprintSeconds() => MountedSprint(out _);

string MountedSprintReport()
{
    var seconds = MountedSprint(out var samples);
    return $"{seconds:F2} s; every 0.5 s: {samples}";
}

double MountedSprint(out string samples)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var walk = MovementInput.FromVector(1, 0, false);
    walk.Mounted = true;

    for (var i = 0; i < T(60); i++)
    {
        MovementSim.Step(ref s, walk, p, open);
    }

    var gallop = MovementInput.FromVector(1, 0, true);
    gallop.Mounted = true;
    var target = p.RunSpeed * p.MountModifier / 1000 * 99 / 100;
    var list = new System.Collections.Generic.List<string>();
    var reached = -1.0;

    for (var tick = 1; tick <= 150; tick++)
    {
        MovementSim.Step(ref s, gallop, p, open);

        if (tick % T(15) == 0)
        {
            list.Add($"{TilesPerSecond(s.VX):F1}");
        }

        if (reached < 0 && s.VX >= target)
        {
            reached = tick / (double)Fixed.TicksPerSecond;
        }
    }

    samples = string.Join(" ", list);
    return reached;
}

bool MountedSwingSpeed()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, true).WithAim(0, 1, true);
    input.Mounted = true;
    input.Attacking = true;

    for (var i = 0; i < T(150); i++)
    {
        MovementSim.Step(ref s, input, p, open);
    }

    return Math.Abs(TilesPerSecond(Fixed.Length(s.VX, s.VY)) - 10.0) < 0.05;
}

// Ticks for an aim turned at the cap to come round from east to west.
int TurnCapTicks(double degreesPerSecond)
{
    short x = Fixed.DirUnit, y = 0;

    for (var tick = 1; tick <= T(300); tick++)
    {
        AimTurn.Step(x, y, -Fixed.DirUnit, 1, degreesPerSecond, out x, out y);

        if (x == -Fixed.DirUnit && y == 1)
        {
            return tick;
        }
    }

    return -1;
}

// Seconds for a ridden mount's heading to come round a full circle, steered always 90 degrees to its
// right: standing (aim only, no direction) or at a steady full gallop (held at speed each tick).
double MountedCircleSeconds(bool gallop)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, true);
    input.Mounted = true;

    // Gallop up to speed (or, standing, one tick to take up a heading).
    for (var i = 0; i < (gallop ? 150 : 1); i++)
    {
        MovementSim.Step(ref s, gallop ? input : default(MovementInput) with { Mounted = true }, p, open);
    }

    var turned = 0L;
    var last = s.Heading;
    var run = p.RunSpeed * p.MountModifier / 1000;

    for (var tick = 1; tick <= 600; tick++)
    {
        var right = (s.Heading + Fixed.FullTurn / 4) * (2 * Math.PI / Fixed.FullTurn);
        var x = (long)(Math.Sin(right) * 4096);
        var y = (long)(-Math.Cos(right) * 4096);
        var step = gallop ? MovementInput.FromVector(x, y, true) : default(MovementInput).WithAim(x, y, false);
        step.Mounted = true;

        if (gallop)
        {
            // Hold the speed so the rate measured is the gallop's.
            var heading = s.Heading * (2 * Math.PI / Fixed.FullTurn);
            s.VX = (long)(Math.Sin(heading) * run);
            s.VY = (long)(-Math.Cos(heading) * run);
        }

        MovementSim.Step(ref s, step, p, open);
        turned += Fixed.AngleDelta(s.Heading, last);
        last = s.Heading;

        if (turned >= Fixed.FullTurn)
        {
            return tick / (double)Fixed.TicksPerSecond;
        }
    }

    return -1;
}

bool MountedCrash()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, true);
    input.Mounted = true;
    var wall = new WallAtX(130);
    var started = 0;

    for (var i = 0; i < T(300) && started == 0; i++)
    {
        if (MovementSim.Step(ref s, input, p, wall).MountCrashStarted)
        {
            started = i;
        }
    }

    if (started == 0 || s.CrashTicks != p.MountCrashTicks)
    {
        return false;
    }

    // Stopped: steering away doesn't move it until the crash is over, but the heading turns.
    var away = MovementInput.FromVector(-1, 0, true);
    away.Mounted = true;
    var x = s.X;
    var heading = s.Heading;

    for (var i = 0; i < p.MountCrashTicks; i++)
    {
        MovementSim.Step(ref s, away, p, wall);
    }

    var stood = s.X == x && s.Heading != heading;
    MovementSim.Step(ref s, away, p, wall);
    return stood && s.CrashTicks == 0 && s.X < x;
}

double MountedCouchedCircleSeconds()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    MovementSim.Step(ref s, default(MovementInput) with { Mounted = true }, p, open);
    var turned = 0L;
    var last = s.Heading;

    for (var tick = 1; tick <= 900; tick++)
    {
        var right = (s.Heading + Fixed.FullTurn / 4) * (2 * Math.PI / Fixed.FullTurn);
        var step = default(MovementInput).WithAim((long)(Math.Sin(right) * 4096), (long)(-Math.Cos(right) * 4096), false)
            with { Mounted = true, Couched = true };
        MovementSim.Step(ref s, step, p, open);
        turned += Fixed.AngleDelta(s.Heading, last);
        last = s.Heading;

        if (turned >= Fixed.FullTurn)
        {
            return tick / (double)Fixed.TicksPerSecond;
        }
    }

    return -1;
}

bool MountedStandingSwing()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var idle = default(MovementInput) with { Mounted = true };
    MovementSim.Step(ref s, idle, p, open);
    var heading = s.Heading;
    var swing = default(MovementInput).WithAim(0, 4096, false) with { Mounted = true, Attacking = true };

    for (var i = 0; i < T(60); i++)
    {
        MovementSim.Step(ref s, swing, p, open);
    }

    // East to south, a quarter turn at the standing rate (2 s a circle), and it stays there.
    return s.Heading == Fixed.FullTurn / 2 && heading == Fixed.FullTurn / 4;
}

bool MountedWalkCrash()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, false);
    input.Mounted = true;
    var wall = new WallAtX(110);

    for (var i = 0; i < T(300); i++)
    {
        if (MovementSim.Step(ref s, input, p, wall).MountCrashStarted)
        {
            return true;
        }
    }

    return false;
}

// Galloping at a wall the given degrees off head-on: true if it reached the wall and never crashed, and
// (keepsPace) is still going faster than a mounted walk along it.
bool MountedGlance(double degrees, bool keepsPace)
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var r = degrees * Math.PI / 180;
    var input = MovementInput.FromVector((long)(Math.Cos(r) * 4096), (long)(Math.Sin(r) * 4096), true);
    input.Mounted = true;
    var wall = new WallAtX(130);
    var touched = false;

    for (var i = 0; i < T(600); i++)
    {
        var result = MovementSim.Step(ref s, input, p, wall);

        if (result.MountCrashStarted)
        {
            return false;
        }

        touched |= result.Blocked;
    }

    return touched && (!keepsPace || Fixed.Length(s.VX, s.VY) > p.WalkSpeed * p.MountModifier / 1000);
}

// Head-on into a wall 8 tiles off, from a standstill: still short of full gallop when it gets there.
bool MountedShortCrash()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var input = MovementInput.FromVector(1, 0, true);
    input.Mounted = true;
    var wall = new WallAtX(108);

    for (var i = 0; i < T(300); i++)
    {
        if (MovementSim.Step(ref s, input, p, wall).MountCrashStarted)
        {
            return true;
        }
    }

    return false;
}

bool MountedJump()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var ask = MovementInput.FromVector(1, 0, false);
    ask.Mounted = true;

    for (var i = 0; i < T(10); i++)
    {
        MovementSim.Step(ref s, ask, p, open);
    }

    ask.Jump = true;
    var started = MovementSim.Step(ref s, ask, p, open).JumpStarted;
    return started && s.JumpLength == p.MountJumpTicks && p.MountJumpTicks > p.JumpTicks;
}

bool MountedStandingJumpRears()
{
    var s = MovementState.AtTile(100, 100, 0, 2);
    var ask = MovementInput.FromVector(1, 0, false);
    ask.Jump = true;
    ask.Mounted = true;
    var r = MovementSim.Step(ref s, ask, p, open);
    return r.MountCrashStarted && !r.JumpStarted && !s.Airborne && s.CrashTicks > 0 && s.VX == 0;
}

// Aimed shots (Ballistics, MORDHUO.md 4.29) against Britain's west bank's south face as the map has it:
// street z0 for y >= 10, the wall z0-20 with a parapet z20-25 on row y = 9, the roof z20 behind
// (y <= 8). Bow values from combat.json: 15 tiles/s from 165 cm, centre mass 110 cm, 60 Hz.
static double ShotG() => 981.0 / 123 / 3600;

static Projectile Shot(double y, double targetY, double rise, double speed = 15)
{
    var g = 981.0 / 123;
    var u = Ballistics.Slope(Math.Max(0.3, y - targetY - 0.4), 165 / 123.0, rise + 110 / 123.0, speed, g);
    var cos = 1 / Math.Sqrt(1 + u * u);
    return new Projectile { X = 5.5, Y = y - 0.4, H = 165 / 123.0, VY = -speed * cos / 60, VZ = speed * u * cos / 60, G = ShotG() };
}

// Flies a shot until the world stops it or it passes a body at (5.5, by) standing on bz; true if it hits.
static bool Fly(ref Projectile p, IFlightWorld world, double by, int bz, out Meeting end)
{
    for (var i = 0; i < 150; i++)
    {
        var ox = p.X;
        var oy = p.Y;
        var oz = p.Z;
        end = Ballistics.Step(ref p, world);
        var until = end.Contact == Contact.None ? 1 : end.T;

        if (Ballistics.MeetsBody(ox, oy, p.X - ox, p.Y - oy, oz, p.Z - oz, 5.5, by, 40 / 123.0 + 0.15, bz, bz + 16.1, out var t) &&
            t <= until)
        {
            return true;
        }

        if (end.Contact != Contact.None)
        {
            return false;
        }
    }

    end = default;
    return false;
}

static bool ShotThroughAim()
{
    var p = Shot(20.5, 8.5, 2);
    var open = new BankFace { Open = true };

    for (var i = 0; i < 150 && p.Y > 8.5; i++)
    {
        Ballistics.Step(ref p, open);
    }

    return Math.Abs(p.H - (2 + 110 / 123.0)) < 0.05;
}

static bool ShotFlushFalls()
{
    var bank = new BankFace();

    // Flush (40 cm body radius): it leaves from the body's centre, the wall being within its 0.4 tiles.
    var p = Shot(10 + 40 / 123.0, 8.5, 20 / 11.0);
    p.Y += 0.4;
    Fly(ref p, bank, 8.5, 20, out var met);

    if (met.Contact != Contact.Obstacle)
    {
        return false;
    }

    var fall = new Projectile { X = p.X, Y = 10.01, H = (met.Z - p.GroundZ) / Ballistics.ZPerTile, VY = -p.VY * 0.05, G = p.G };

    for (var i = 0; i < 300; i++)
    {
        var landed = Ballistics.Step(ref fall, bank);

        if (landed.Contact != Contact.None)
        {
            return landed.Contact == Contact.Ground && landed.Z == 0 && fall.Y >= 10 && fall.Y < 10.5;
        }
    }

    return false;
}

static bool ShotRoofEdge()
{
    var bank = new BankFace();
    var near = Shot(12.5, 8.5, 20 / 11.0);
    var far = Shot(13.5, 8.5, 20 / 11.0);
    return !Fly(ref near, bank, 8.5, 20, out var nearEnd) && nearEnd.Contact == Contact.Obstacle && Fly(ref far, bank, 8.5, 20, out _);
}

static bool ShotLandsOnRoof()
{
    // Aimed at the roof's surface 4 tiles in (no body), from 8 tiles out: centre mass over it, then down onto the roof.
    var p = Shot(14.5, 5.5, 20 / 11.0);
    Fly(ref p, new BankFace(), -100, 0, out var end);
    return end.Contact == Contact.Ground && end.Z == 20 && p.Y < 9;
}

static bool ShotOverHead()
{
    // Someone on the street a tile out from the wall, under a shot from 8 tiles out at the roof edge.
    var p = Shot(17.5, 8.5, 20 / 11.0);
    return !Fly(ref p, new BankFace(), 10.5, 0, out _);
}

static bool MissileMeetsWall()
{
    // Magic Arrow (11 tiles/s), level-flying from 110 cm, aimed at chest height on the roof edge from 3.5 tiles out.
    var climb = 20 / 11.0 / (13.5 - 8.5 - 0.4);
    var p = new Projectile { X = 5.5, Y = 13.1, H = 110 / 123.0, VY = -11.0 / 60, VZ = 11.0 * climb / 60 };
    return !Fly(ref p, new BankFace(), 8.5, 20, out var end) && end.Contact == Contact.Obstacle;
}

static bool ArcClearFromBack()
{
    var bank = new BankFace();
    var near = Shot(12.5, 8.5, 20 / 11.0);
    var far = Shot(13.5, 8.5, 20 / 11.0);
    var reach = 40 / 123.0;
    return !Ballistics.Reaches(near, bank, 5.5, 12.5, 4 - reach, 150) && Ballistics.Reaches(far, bank, 5.5, 13.5, 5 - reach, 150);
}

static bool LeadShare()
{
    // A target 10 tiles east walking south at 2.5 tiles/s, a shot at 15 tiles/s: about 2/3 s in flight.
    Ballistics.Lead(0, 0, 10, 0, 0, 2.5, 15, 0.8, out var ax, out var ay);
    var t = Math.Sqrt(ax * ax + ay * ay) / 15;
    return ax == 10 && Math.Abs(ay - 2.5 * t * 0.8) < 1e-3 && ay > 1.3 && ay < 1.4;
}

// Ballistics.ArcThrough as MordhuoThrow.PlanShot uses it for a player's shot at a tile d tiles out: through 110 cm
// over it, down to its surface 4 tiles further; checked on the continuous arc, from the 0.4-tile start.
static bool PlayerArc(double d, out double gravity)
{
    double h0 = 165 / 123.0, chest = 110 / 123.0, at = d - 0.4;
    Ballistics.ArcThrough(h0, at, chest, at + 4, 0, 15, out var slope, out var g);
    gravity = g;
    var c = g / (2 * Math.Pow(15 / Math.Sqrt(1 + slope * slope), 2));
    double Height(double x) => h0 + slope * x - c * x * x;
    return Math.Abs(Height(at) - chest) < 1e-6 && (g == 0 || Math.Abs(Height(at + 4)) < 1e-6);
}

internal sealed class BankFace : IFlightWorld
{
    // No bank: open ground at z0.
    public bool Open;

    public int Solids(int x, int y, Span<Solid> into)
    {
        into[0] = new Solid { Bottom = double.NegativeInfinity, Top = 0, Kind = SolidKind.Land };

        if (Open || y >= 10)
        {
            return 1;
        }

        into[1] = new Solid { Bottom = 19, Top = 20 };

        if (y < 9)
        {
            return 2;
        }

        into[2] = new Solid { Bottom = 0, Top = 20 };
        into[3] = new Solid { Bottom = 20, Top = 25 };
        return 4;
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
