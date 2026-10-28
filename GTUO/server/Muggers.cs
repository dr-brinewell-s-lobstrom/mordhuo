using System;
using System.Collections.Generic;
using Server.Items;
using Server.Logging;
using Server.Mobiles;
using Server.Mordhuo.Combat;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     The mugger (GTUO.md 8.7; Rulings 14, 24, 29). Every so often a cutpurse comes out of the crowd for a
///     player in Britain: made just out of view, he walks up to them like anyone else, knocks them down
///     (MORDHUO's knockdown), takes about a tenth of the gold they carry and an item or two at random,
///     anything loose in their pack but a spellbook (never what they wear or hold, nor a bag or what's in one), and runs for the far side of
///     town. The deed makes him a criminal (gray). Kill him and what he took is in his pack; lose him and,
///     once nobody sees him, it's gone with him. Mondain's throne takes its cut of the gold (Thrones).
///     Never lethal. A stock Actor, never saved by GTUO (Walkers' leftover sweep knows his title).
/// </summary>
public static class Muggers
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Muggers));

    private static readonly List<Mugger> _muggers = [];
    private static readonly Dictionary<Mobile, long> _nextFor = [];

    /// <summary>One of the muggers out now.</summary>
    public static bool IsMugger(Mobile npc) => _muggers.Exists(m => m.Npc == npc);

    private static DirectorSettings D => Walkers.Config.Director;

    public static void Initialize()
    {
        Timer.StartTimer(
            TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100), () =>
            {
                var start = System.Diagnostics.Stopwatch.GetTimestamp();
                Talkers.Safe(Tick, "muggers");
                Stats.MuggersTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            }
        );
    }

    private static long _nextPick;

    private static void Tick()
    {
        var now = Core.TickCount;

        if (now - _nextPick >= 0)
        {
            _nextPick = now + 1000;
            Pick(now);
        }

        for (var i = _muggers.Count - 1; i >= 0; i--)
        {
            var m = _muggers[i];

            if (m.Npc.Deleted || !m.Npc.Alive)
            {
                _muggers.RemoveAt(i);
                continue;
            }

            if (now - m.NextStep >= 0)
            {
                Act(m, now);
            }
        }
    }

    // ------------------------------------------------------------------ choosing a mark

    private static void Pick(long now)
    {
        if (!D.MuggersEnabled || Routes.Graph == null || _muggers.Count >= D.MaxMuggers)
        {
            return;
        }

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is not PlayerMobile { Alive: true, Deleted: false, Hidden: false } pm || pm.Map != Map.Felucca ||
                !Routes.Bounds.Contains(pm.Location) || Walkers.IsAbsent(pm))
            {
                continue;
            }

            if (!_nextFor.TryGetValue(pm, out var next))
            {
                _nextFor[pm] = now + Utility.RandomMinMax(D.MuggingEveryMinSeconds, D.MuggingEveryMaxSeconds) * 1000L;
                continue;
            }

            if (now - next < 0 || Targeted(pm))
            {
                continue;
            }

            _nextFor[pm] = now + Utility.RandomMinMax(D.MuggingEveryMinSeconds, D.MuggingEveryMaxSeconds) * 1000L;
            Spawn(pm, now);
            return;
        }
    }

    private static bool Targeted(Mobile pm)
    {
        foreach (var m in _muggers)
        {
            if (m.Mark == pm && m.Phase == MugPhase.Approach)
            {
                return true;
            }
        }

        return false;
    }

    private static void Spawn(PlayerMobile mark, long now)
    {
        // Out of sight, on the network, a fair walk from the mark.
        RouteNode start = null;

        foreach (var n in Routes.Graph.NearestFew(mark.Location, 400))
        {
            var d = Math.Max(Math.Abs(n.X - mark.X), Math.Abs(n.Y - mark.Y));

            if (d >= D.SpawnMinTiles && d <= D.SpawnMaxTiles && Map.Felucca.CanSpawnMobile(n.X, n.Y, n.Z) &&
                Utility.RandomDouble() < 0.3)
            {
                start = n;
                break;
            }
        }

        if (start == null)
        {
            return;
        }

        var npc = Walkers.MakeCutpurse();

        if (npc == null)
        {
            return;
        }

        npc.MoveToWorld(start.Location, Map.Felucca);
        _muggers.Add(new Mugger { Npc = npc, Mark = mark, Phase = MugPhase.Approach, Since = now, NextStep = now + 500 });
        Trace.Note(npc, mark, "mugger", $"comes out of the crowd after {mark.Name}");
    }

    // ------------------------------------------------------------------ the deed

    private static void Act(Mugger m, long now)
    {
        var npc = m.Npc;

        // The crowd's steps are GTUO's: the AI stays asleep.
        if (npc is BaseCreature { AIObject: { } ai } && ai.AITimer.Running)
        {
            ai.Deactivate();
        }

        // Knocked down: he waits it out like anyone.
        if (MordhuoCombat.IsDown(npc))
        {
            m.NextStep = now + 300;
            return;
        }

        switch (m.Phase)
        {
            case MugPhase.Approach:
                {
                    m.NextStep = now + D.StepMinMs;
                    var mark = m.Mark;

                    if (mark.Deleted || !mark.Alive || mark.Map != npc.Map || !npc.InRange(mark, 40) ||
                        now - m.Since > D.MuggerApproachSeconds * 1000L)
                    {
                        Leave(m, "gave up on");
                        return;
                    }

                    if (npc.InRange(mark, 1) && !MordhuoCombat.IsDown(mark))
                    {
                        Rob(m, now);
                        return;
                    }

                    StepToward(m, mark.Location, running: false);
                    return;
                }
            case MugPhase.Escape:
                {
                    m.NextStep = now + D.MuggerRunStepMs;
                    var seen = Seen(npc);

                    // Out of every player's sight a while: gone, and what he took with him.
                    if (!seen && now - m.Since > 8000)
                    {
                        Leave(m, m.EmptyHanded ? "got away empty-handed from" : "escaped with the loot of");
                        return;
                    }

                    if (m.Away == Point3D.Zero || npc.InRange(m.Away, 2))
                    {
                        m.Away = FarFrom(m.Mark.Location, npc.Location);
                    }

                    StepToward(m, m.Away, running: true);
                    return;
                }
        }
    }

    private static void Rob(Mugger m, long now)
    {
        var npc = m.Npc;
        var mark = m.Mark;
        npc.Direction = npc.GetDirectionTo(mark);

        // Down they go (MORDHUO 4.21), then a tenth of their gold and an item or two, at random.
        MordhuoCombat.KnockDown(mark, npc);

        var pack = npc.Backpack;
        var taken = new List<string>();
        var gold = 0;

        if (mark.Backpack is { } theirs)
        {
            // Only the gold lying loose in the pack: a purse put away in a bag is safe (Stealable).
            var loose = new List<Gold>();

            foreach (var item in theirs.Items)
            {
                if (item is Gold g && !g.Deleted)
                {
                    loose.Add(g);
                }
            }

            var carried = 0;

            foreach (var g in loose)
            {
                carried += g.Amount;
            }

            gold = carried > 0 ? Math.Max(1, carried * D.MuggerGoldPercent / 100) : 0;

            if (gold > 0 && TakeGold(loose, gold))
            {
                var cut = Thrones.TakeMuggerCut(gold);

                if (gold - cut > 0)
                {
                    pack?.DropItem(new Gold(gold - cut));
                }

                taken.Add($"{gold} gold");
            }
            else
            {
                gold = 0;
            }
        }

        var candidates = Stealable(mark);
        var count = Math.Min(candidates.Count, Utility.RandomMinMax(D.MuggerItemsMin, D.MuggerItemsMax));

        var fenced = 0;

        for (var i = 0; i < count; i++)
        {
            var at = Utility.Random(candidates.Count);
            var item = candidates[at];
            candidates.RemoveAt(at);
            taken.Add(Describe(item));
            fenced += Fence.Value(item);
            pack?.DropItem(item);
        }

        // Lord Blackthorn's cut of the goods too, on what a fence pays for them; the goods stay in the
        // cutpurse's pack, for whoever catches him.
        var goodsCut = fenced > 0 ? Thrones.TakeMuggerCut(fenced) : 0;

        npc.Criminal = true;
        if (!Hush.Silenced(npc))
        {
            npc.Say(Utility.RandomList("Thank ye kindly!", "I'll be taking that!", "Much obliged!", "Mine now!"));
        }

        // Seen: some near go after him (Tempers.cs).
        Tempers.Crime(npc);

        mark.SendMessage(
            0x22,
            taken.Count > 0
                ? $"{npc.Name} knocks you down and makes off with {string.Join(" and ", taken)}!"
                : $"{npc.Name} knocks you down, but finds nothing worth taking!"
        );

        Trace.Note(
            npc, mark, "mugger",
            $"mugged {mark.Name}: {(taken.Count > 0 ? string.Join(", ", taken) : "nothing")} " +
            $"(goods worth {fenced} to a fence; Blackthorn's cut {goodsCut})"
        );
        m.EmptyHanded = taken.Count == 0;
        m.Phase = MugPhase.Escape;
        m.Since = now;
        m.Away = FarFrom(mark.Location, npc.Location);
        m.NextStep = now + 600;
    }

    // What lies loose in their pack, but a spellbook (Ruling 24). Never what they wear or hold, and never a bag or
    // what's in one (Captain, 2026-10-24: "adjust muggers to be unable to steal things that are equipped, that's
    // getting really annoying"; "never steal bags/containers, only individual items, so that if a player goes to
    // the trouble of bagging up the stuff not actively being worn, they're mugger immune"; it reverses Ruling 29).
    // Never what can't be moved or is blessed.
    private static List<Item> Stealable(Mobile mark)
    {
        var list = new List<Item>();

        if (mark.Backpack is { } pack)
        {
            foreach (var item in pack.Items)
            {
                if (CanTake(item))
                {
                    list.Add(item);
                }
            }
        }

        return list;
    }

    // The gold lifted from the loose piles, as much as is wanted.
    private static bool TakeGold(List<Gold> piles, int amount)
    {
        var left = amount;

        foreach (var g in piles)
        {
            if (left <= 0)
            {
                break;
            }

            var take = Math.Min(left, g.Amount);
            g.Consume(take);
            left -= take;
        }

        return left < amount;
    }

    private static bool CanTake(Item item) =>
        item is not Spellbook and not Container and not Gold && item.Movable && item.LootType != LootType.Blessed &&
        item.LootType != LootType.Newbied && !item.Deleted;

    private static string Describe(Item item)
    {
        var name = item.Name;

        if (string.IsNullOrEmpty(name))
        {
            name = item.GetType().Name;
            name = System.Text.RegularExpressions.Regex.Replace(name, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
        }

        return item.Parent is Mobile ? $"your {name}" : $"your {name}";
    }

    // ------------------------------------------------------------------ moving

    private static void StepToward(Mugger m, Point3D goal, bool running)
    {
        var npc = m.Npc;

        // A path when the straight way is blocked: ModernUO's A*, followed step by step.
        if (m.Path is { } path && m.PathAt < path.Length)
        {
            if (Step(npc, path[m.PathAt], running))
            {
                m.PathAt++;
                return;
            }

            m.Path = null;
        }

        var d = npc.GetDirectionTo(goal) & Direction.Mask;

        foreach (var turn in (ReadOnlySpan<int>)[0, 1, -1])
        {
            if (Step(npc, (Direction)(((int)d + turn + 8) % 8), running))
            {
                return;
            }
        }

        var found = new MovementPath(npc, goal);

        if (found.Success)
        {
            m.Path = found.Directions;
            m.PathAt = 0;
        }
        else
        {
            // Too far for A*: toward the nearest node in that direction.
            var node = Routes.Graph.Nearest(new Point3D((npc.X + goal.X) / 2, (npc.Y + goal.Y) / 2, npc.Z));
            var toNode = node != null ? new MovementPath(npc, node.Location) : null;

            if (toNode?.Success == true)
            {
                m.Path = toNode.Directions;
                m.PathAt = 0;
            }
        }
    }

    private static bool Step(Mobile npc, Direction d, bool running)
    {
        if (npc.Frozen || npc.Paralyzed)
        {
            return false;
        }

        if ((npc.Direction & Direction.Mask) != d)
        {
            npc.Direction = d;
        }

        return npc.Move(running ? d | Direction.Running : d) ||
               Routes.DoorAt(npc.Map, npc.X + Offset(d).X, npc.Y + Offset(d).Y, npc.Z) && PassDoor(npc, d);
    }

    private static (int X, int Y) Offset(Direction d)
    {
        var x = 0;
        var y = 0;
        Movement.Movement.Offset(d, ref x, ref y);
        return (x, y);
    }

    private static bool PassDoor(Mobile npc, Direction d)
    {
        var (x, y) = Offset(d);
        npc.Location = new Point3D(npc.X + x, npc.Y + y, npc.Z);
        return true;
    }

    // A place on the network well away from the mark, to run for.
    private static Point3D FarFrom(Point3D mark, Point3D from)
    {
        Place best = null;
        var bestScore = double.MinValue;

        foreach (var p in Routes.Places)
        {
            var away = Math.Sqrt((p.X - mark.X) * (p.X - mark.X) + (p.Y - mark.Y) * (p.Y - mark.Y));
            var near = Math.Sqrt((p.X - from.X) * (p.X - from.X) + (p.Y - from.Y) * (p.Y - from.Y));

            if (away < D.MuggerEscapeTiles || near > 70)
            {
                continue;
            }

            var score = away - near * 0.5 + Utility.RandomDouble() * 10;

            if (score > bestScore)
            {
                best = p;
                bestScore = score;
            }
        }

        return best?.Location ?? new Point3D(from.X + Math.Sign(from.X - mark.X) * 30, from.Y + Math.Sign(from.Y - mark.Y) * 30, from.Z);
    }

    private static bool Seen(Mobile npc)
    {
        foreach (var m in npc.Map.GetMobilesInRange(npc.Location, D.ViewTiles))
        {
            if (m is PlayerMobile { Alive: true })
            {
                return true;
            }
        }

        return false;
    }

    private static void Leave(Mugger m, string what)
    {
        _muggers.Remove(m);
        Trace.Note(m.Npc, m.Mark, "mugger", $"{what} {m.Mark?.Name}");
        m.Npc.Delete();
    }

    private enum MugPhase
    {
        Approach,
        Escape
    }

    private sealed class Mugger
    {
        public Mobile Npc;
        public Mobile Mark;
        public MugPhase Phase;
        public bool EmptyHanded;
        public long Since;
        public long NextStep;
        public Point3D Away;
        public Direction[] Path;
        public int PathAt;
    }
}
