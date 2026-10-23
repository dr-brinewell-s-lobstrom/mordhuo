using System;
using System.Collections.Generic;
using Server.Logging;
using Server.Mobiles;
using Server.Mordhuo;

namespace Server.Gtuo;

/// <summary>
///     Riders through a crowd (Captain, 2026-10-17): a mounted player walking into a townsperson eases them
///     aside, a step to the side (or ahead) as UO walks, and one eased into another eases that one too, so a
///     door crowded with townsfolk never blocks a horse. MORDHUO bodies are solid circles in the shared
///     movement sim, so a rider is held up at the townsperson's edge and never steps into their tile; MORDHUO
///     reports the press (MordhuoMovement.PressedAgainst) and the townsperson steps aside, which the next
///     snapshot shows and the rider rides on. Only GTUO's own townsfolk (walkers and talkers) give way.
/// </summary>
public static class Crowd
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Crowd));

    // A rider's: sideways first (out of the way), then a diagonal ahead, then straight ahead.
    private static readonly int[] TurnsLeft = [-2, 2, -1, 1, 0];
    private static readonly int[] TurnsRight = [2, -2, 1, -1, 0];

    // On foot, billiard balls: straight on along the line between them first, then glancing off.
    private static readonly int[] AheadLeft = [0, -1, 1, -2, 2];
    private static readonly int[] AheadRight = [0, 1, -1, 2, -2];

    // The press is reported every tick the rider leans on them; one step aside per moment is enough.
    private static readonly Dictionary<Mobile, long> _lastPush = [];
    private static long _nextSweep;

    // On foot, each player's contact: whom they lean on, since when, and the last tick of it. A press
    // more than ContactBreakMs after the last is a new contact, and waits PushContactMs again.
    private static readonly Dictionary<Mobile, (Mobile Npc, long Since, long Last)> _contact = [];
    private const int ContactBreakMs = 100;

    // Who a push has already met, so a chain neither loops nor tries anyone twice.
    private static readonly HashSet<Mobile> _chain = [];

    private static DirectorSettings D => Walkers.Config.Director;

    public static void Initialize()
    {
        MordhuoMovement.PressedAgainst = (m, other, ux, uy) =>
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            Talkers.Safe(() => Pressed(m, other, ux, uy), "easing aside");
            Stats.PushTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        };
    }

    // A rider eases them aside; on foot, in peace mode, a player nudges them on ahead (Captain, 2026-10-19:
    // "walking or running into NPCs in peace mode should nudge them gently (move them at walk speed) ...
    // billiard ball style ... infinite chain nudging as needed so that i can push through dense crowds. on
    // initial contact, do a 50ms delay before the nudge activates").
    private static void Pressed(Mobile m, Mobile npc, double ux, double uy)
    {
        if (m is not PlayerMobile pm || !GivesWay(npc))
        {
            return;
        }

        var onFoot = !pm.Mounted;

        if (onFoot ? !D.PushOnFoot || pm.Warmode : !D.PushMounted)
        {
            return;
        }

        var now = Core.TickCount;

        if (now - _nextSweep >= 0)
        {
            _nextSweep = now + 60000;
            _lastPush.Clear();
            _contact.Clear();
        }

        if (onFoot)
        {
            var c = _contact.TryGetValue(pm, out var was) && was.Npc == npc && now - was.Last <= ContactBreakMs
                ? (npc, was.Since, now)
                : (npc, now, now);
            _contact[pm] = c;

            if (now - c.Item2 < D.PushContactMs)
            {
                return;
            }
        }

        if (_lastPush.TryGetValue(npc, out var last) && now - last < (onFoot ? D.PushGapOnFootMs : D.PushGapMs))
        {
            return;
        }

        _lastPush[npc] = now;
        Stats.Pushes++;
        _chain.Clear();
        _chain.Add(npc);

        if (Push(npc, ToDirection(ux, uy), pm, 0, onFoot) && onFoot)
        {
            // Shouldering through costs a little (Captain, 2026-10-19: in place of the contact delay).
            if (pm.Stam > 0 && D.PushStaminaCost > 0)
            {
                pm.Stam = Math.Max(0, pm.Stam - D.PushStaminaCost);
            }

            Walkers.Remark(npc, D.PushRemarkChance, Walkers.Config.Defaults.Pushed);
        }
    }

    // UO's eight directions: North 0 (up the screen, y falling), clockwise to Up (north-west) 7.
    private static Direction ToDirection(double ux, double uy)
    {
        var octant = (int)Math.Round(Math.Atan2(ux, -uy) / (Math.PI / 4));
        return (Direction)((octant + 8) % 8);
    }

    /// <summary>
    ///     A walker in another's way eases it aside, as riders do (Captain, 2026-10-18: "they have places to be
    ///     too"), the chain included. Never a shopkeeper, nor anyone talking with someone. True if it moved.
    /// </summary>
    public static bool Nudge(Mobile npc, Direction d, Mobile by)
    {
        if (!GivesWay(npc) || npc is BaseVendor || Talkers.Busy(npc))
        {
            return false;
        }

        var now = Core.TickCount;

        if (_lastPush.TryGetValue(npc, out var last) && now - last < D.PushGapMs)
        {
            return false;
        }

        _lastPush[npc] = now;
        Stats.Nudges++;
        _chain.Clear();
        _chain.Add(npc);
        return Push(npc, d, by, 0, false);
    }

    private static bool GivesWay(Mobile m) =>
        m is BaseCreature { Deleted: false, Alive: true } && (Walkers.IsWalker(m) || Talkers.IsTalker(m));

    // Ahead: a player on foot's billiard nudge, along the line first, and the chain as deep as the crowd.
    private static bool Push(Mobile npc, Direction d, Mobile rider, int depth, bool ahead)
    {
        var turns = ahead ? Utility.RandomBool() ? AheadLeft : AheadRight : Utility.RandomBool() ? TurnsLeft : TurnsRight;

        foreach (var turn in turns)
        {
            var c = (Direction)(((int)d + turn + 8) % 8);
            var x = npc.X;
            var y = npc.Y;
            Movement.Movement.Offset(c, ref x, ref y);

            if (x == rider.X && y == rider.Y)
            {
                continue;
            }

            // Someone already there: a townsperson is eased on in turn (the chain); anyone else, not that way.
            var other = StandingAt(npc, x, y);

            if (other != null && (other.Player || depth >= (ahead ? D.PushChainOnFoot : D.PushChainDepth) || !GivesWay(other) ||
                                  !_chain.Add(other) || !Push(other, c, rider, depth + 1, ahead)))
            {
                continue;
            }

            if (Shift(npc, c))
            {
                Walkers.OnPushed(npc, c);
                Tempers.Jostle(npc, rider);
                return true;
            }
        }

        return false;
    }

    private static Mobile StandingAt(Mobile npc, int x, int y)
    {
        foreach (var m in npc.Map.GetMobilesInRange(new Point3D(x, y, npc.Z), 0))
        {
            if (m != npc && m.X == x && m.Y == y && m.Z + 15 > npc.Z && npc.Z + 15 > m.Z)
            {
                return m;
            }
        }

        return null;
    }

    // A step aside, as they'd walk it. A talker in conversation can't walk (Talkers holds it with
    // CantWalk); for the step, it may.
    private static bool Shift(Mobile npc, Direction c)
    {
        if (npc.Frozen || npc.Paralyzed)
        {
            return false;
        }

        var cantWalk = npc.CantWalk;
        npc.CantWalk = false;

        try
        {
            if ((npc.Direction & Direction.Mask) != c)
            {
                npc.Direction = c;
            }

            return npc.Move(c);
        }
        finally
        {
            npc.CantWalk = cantWalk;
        }
    }
}
