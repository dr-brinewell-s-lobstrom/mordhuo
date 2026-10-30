using System;
using System.Collections.Generic;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     A fight in the street (Captain, 2026-10-18): townsfolk near make room for it, whatever their
///     reaction to trouble of their own: most run off a way and go on with their day, some stand back at a
///     safe distance, face it, call out, and talk it over with whoever stands beside them. A fight is any
///     player trading blows with anyone (another player, a monster, a townsperson), found from ModernUO's
///     own aggressor lists; a practice dummy is no fight.
/// </summary>
public static partial class Walkers
{
    private static readonly List<Fight> _fights = [];
    private static readonly List<Mobile> _fallen = [];

    private sealed class Fight
    {
        public readonly HashSet<Mobile> Fighters = [];
        public Point3D Center;
        public long LastBlow;
        public long NextShout;
        public bool Remembered;

        // Townsfolk among the fighters, the player who went for them, and whether one was killed; who struck
        // first; the walkers near who have chosen what to do (run, watch, pile in).
        public readonly HashSet<Mobile> Townsfolk = [];
        public Mobile Assailant;
        public Mobile Instigator;
        public bool Murder;
        public readonly HashSet<Walker> Decided = [];

        // Who struck the first blow, as the quarrels have it (Influence.cs), or null if nobody saw.
        public Mobile Starter;

        // "Tobin and Bot Aaa are fighting in the street. Tobin struck first.": what the onlookers remember and talk
        // about. In their talk who started it is said, or said to be unseen: asked to talk of who started it with
        // nothing to go on, onlookers made it up ("Hailey struck first, poor soul", of a woman Test had struck as she
        // watched; droplet, 2026-10-28).
        public string Scene() => Starter is { Name.Length: > 0 } s ? $"{Fighting()} {s.Name} struck first." : Fighting();

        public string ChatScene() => Starter is { Name.Length: > 0 } ? Scene() : $"{Fighting()} You didn't see who struck first.";

        private string Fighting()
        {
            var names = new List<string>();

            foreach (var m in Fighters)
            {
                if (names.Count < 3 && !string.IsNullOrEmpty(m.Name))
                {
                    names.Add(m.Player || m is BaseVendor || IsWalker(m) ? m.Name : Article(m.Name));
                }
            }

            var who = names.Count switch
            {
                0 => "Two strangers",
                1 => names[0] + " and someone",
                _ => string.Join(", ", names.GetRange(0, names.Count - 1)) + " and " + names[^1]
            };

            return $"{who} are fighting in the street.";
        }

        private static string Article(string name) =>
            name.StartsWith("a ", StringComparison.OrdinalIgnoreCase) || name.StartsWith("an ", StringComparison.OrdinalIgnoreCase)
                ? name
                : "a " + name;
    }

    // Once a second, with the Director: the fights going on, then the townsfolk near each.
    private static void Fights(long now)
    {
        PruneVerdicts(now);

        if (!D.FightsEnabled)
        {
            _fights.Clear();
            return;
        }

        foreach (var p in _players)
        {
            foreach (var info in p.Aggressors)
            {
                Blow(p, info.Attacker, info, now);
            }

            foreach (var info in p.Aggressed)
            {
                Blow(p, info.Defender, info, now);
            }
        }

        for (var i = _fights.Count - 1; i >= 0; i--)
        {
            var f = _fights[i];

            // Every townsperson killed in it, each once, by its death's verdict (Deaths.cs): a murder sets those near
            // to choose again, with the odds for a killing; self-defence (playtest, 2026-10-27: a merchant who drew a
            // dagger on the lord, killed, set the town on him), a gray's death or another's blow doesn't. Until
            // 2026-10-28 the fight judged for itself, and only its first murder: later ones left no witness.
            if (f.Townsfolk.Count > 0)
            {
                _fallen.Clear();

                foreach (var m in f.Townsfolk)
                {
                    if (m.Deleted || !m.Alive)
                    {
                        _fallen.Add(m);
                    }
                }

                foreach (var m in _fallen)
                {
                    f.Townsfolk.Remove(m);
                    var v = Verdict(m);

                    if (v.FightSaw)
                    {
                        continue;
                    }

                    v.FightSaw = true;

                    if (v.Murderer == null)
                    {
                        Trace.Note(m, v.Killer ?? f.Assailant, "fight", $"killed by {v.Killer?.Name ?? "no one known"}: {v.Why}, no murder");
                        continue;
                    }

                    Trace.Note(m, v.Murderer, "fight", $"murdered by {v.Murderer.Name} in the street ({v.Witnesses.Count} saw it): the onlookers choose again");
                    CrowdEvent("murder", m, v.Murderer);
                    f.LastBlow = now;

                    if (!f.Murder)
                    {
                        f.Murder = true;

                        foreach (var w in f.Decided)
                        {
                            if (w.Fight == f && w.Watching)
                            {
                                w.Fight = null;
                            }
                        }

                        f.Decided.Clear();
                    }
                }
            }

            // The dead leave the fight (death cleanses, as with grudges): a fight kept open its 8 s after the last
            // blow was decided afresh by its onlookers once its player stood up again, and they went for him
            // (the crowd tuning's wanted-level runs, 2026-10-24: two on Bruno before he had done anything).
            f.Fighters.RemoveWhere(m => m.Deleted || m.Map != Map.Felucca || !m.Alive);

            if (f.Assailant is { Alive: false })
            {
                f.Assailant = null;
            }

            if (f.Instigator is { Alive: false })
            {
                f.Instigator = null;
            }

            if (f.Fighters.Count == 0 || now - f.LastBlow > D.FightOverSeconds * 1000L)
            {
                _fights.RemoveAt(i);
                continue;
            }

            int x = 0, y = 0, z = 0;

            foreach (var m in f.Fighters)
            {
                x += m.X;
                y += m.Y;
                z += m.Z;
            }

            f.Center = new Point3D(x / f.Fighters.Count, y / f.Fighters.Count, z / f.Fighters.Count);
            Onlookers(f, now);
        }
    }

    // A blow struck lately between a player and another: a fight, new or going on (one near is the same fight).
    private static void Blow(Mobile p, Mobile other, AggressorInfo info, long now)
    {
        if (other == null || other == p || other.Deleted || !other.Alive || other.Map != p.Map ||
            other is Server.Mordhuo.TrainingDummy || !other.InRange(p, 14) ||
            Core.Now - info.LastCombatTime > TimeSpan.FromSeconds(D.FightBlowSeconds))
        {
            return;
        }

        Fight fight = null;

        foreach (var f in _fights)
        {
            if (f.Fighters.Contains(p) || f.Fighters.Contains(other) || Utility.InRange(f.Center, p.Location, 6))
            {
                fight = f;
                break;
            }
        }

        if (fight == null)
        {
            fight = new Fight { Center = p.Location };
            _fights.Add(fight);
            logger.Information("GTUO: a fight: {A} and {B} at {At}", p.Name, other.Name, p.Location);
            CrowdEvent("fightstart", other, p);

            if (!other.Player)
            {
                Trace.Note(other, p, "fight", $"in a fight with {p.Name} at {p.Location}", journal: false);
            }
        }

        fight.Fighters.Add(p);
        fight.Fighters.Add(other);
        fight.LastBlow = now;
        fight.Instigator ??= info.Attacker;
        fight.Starter ??= Started(p, other) ? p : Started(other, p) ? other : null;

        if (Talkers.IsTalker(other) && !other.Player)
        {
            fight.Townsfolk.Add(other);
            fight.Assailant = p;
        }
    }

    // A townsperson killed outright, before any fight was seen (Fights() finds fights once a second from the
    // aggressor lists, and passes over the dead): one blow from a strong arm went unanswered as a murder (found by
    // the crowd tuning, 2026-10-23: a seasoned broadsword's 31 on a townsperson's 31). The killing becomes a fight
    // of its own, so the next pass sees the death and the onlookers choose with the odds for a killing.
    private static void KilledOutright(Mobile victim, Mobile killer, long now)
    {
        if (!D.FightsEnabled || killer is not PlayerMobile { Deleted: false } || killer.Map != Map.Felucca)
        {
            return;
        }

        Fight fight = null;

        foreach (var f in _fights)
        {
            if (f.Townsfolk.Contains(victim))
            {
                return;                                               // a fight already: it sees the death itself
            }

            if (fight == null && (f.Fighters.Contains(killer) || Utility.InRange(f.Center, killer.Location, 6)))
            {
                fight = f;
            }
        }

        if (fight == null)
        {
            fight = new Fight { Center = killer.Location };
            _fights.Add(fight);
            logger.Information("GTUO: a fight: {A} killed {B} outright at {At}", killer.Name, victim.Name, killer.Location);
            CrowdEvent("fightstart", victim, killer, "outright");
        }

        fight.Fighters.Add(killer);
        fight.Townsfolk.Add(victim);
        fight.Assailant = killer;
        fight.Instigator ??= killer;
        fight.Starter ??= Started(victim, killer) ? victim : killer;
        fight.LastBlow = now;
    }

    private static void Onlookers(Fight f, long now)
    {
        var watchers = new List<Walker>();

        foreach (var w in _walkers)
        {
            var npc = w.Npc;

            if (w.Fight == f)
            {
                if (w.Watching)
                {
                    watchers.Add(w);
                }

                continue;
            }

            // Already making way for another; in a shop (they stay in); fighting themselves (Talkers has them);
            // leading or following a player.
            if (w.Fight != null || w.Lingering || w.Escort != null || f.Fighters.Contains(npc) || Talkers.Fleeing(npc) ||
                !npc.Alive || !Utility.InRange(npc.Location, f.Center, D.FightScatterTiles))
            {
                continue;
            }

            if (!f.Decided.Add(w))
            {
                // Decided once already and gone back to their day while it lasts (a runner's 12 s up, say): coming back
                // within reach of it, they keep clear again, as watchers, without choosing afresh. A runner walked back
                // into a fight's blades 20 s after running from it (tuning/bystanders.py, 2026-10-30).
                if (D.FightClearTiles > 0 && !Tempers.Engaged(npc) && NearestFighter(npc, f) is { } near &&
                    npc.GetDistanceToSqrt(near) < D.FightClearTiles)
                {
                    w.Fight = f;
                    w.Watching = true;
                    w.ReactStarted = now;
                    w.ReactUntil = 0;
                    w.Corner = null;
                    w.NextStep = now;
                    Trace.Note(npc, near, "fight", $"keeps clear of the fight again ({f.Scene()})", journal: false);
                }

                continue;
            }

            // Run, watch or pile in, by what kind of fight it is (Captain, 2026-10-18), each witness's own
            // nerve and temper tilting the odds: the bold pile in more, the timid run more.
            var (join, watch) = f.Murder ? (D.FightMurderJoin, D.FightMurderWatch)
                : f.Townsfolk.Count > 0 ? (D.FightAssaultJoin, D.FightAssaultWatch)
                : (D.FightPvpJoin, D.FightPvpWatch);
            var bold = Tempers.Boldness(npc);
            var (regard, sway) = JoinSway(npc, JoinTarget(f));
            var pJoin = Math.Clamp(join * D.RageFactor * bold / D.FightBoldMean * sway, 0, 1);
            var pRun = Math.Clamp((1 - join - watch) * (1 - bold) / (1 - D.FightBoldMean), 0, 1 - pJoin);
            var roll = Utility.RandomDouble();

            var odds = $"join {pJoin:0.00}, run {pRun:0.00}, watch {1 - pJoin - pRun:0.00} (bold {bold:0.00}" +
                       (sway != 1 ? $", regard {regard}: x{sway:0.00}" : "") + $"), rolled {roll:0.00}";

            var joined = roll < pJoin && JoinTarget(f) is { } aim && !HeatCapReached(aim) ? aim : null;
            CrowdEvent("decide", npc, f.Assailant ?? f.Instigator, joined != null ? "join" : roll >= pJoin + pRun ? "watch" : "run", pJoin, roll);

            if (joined is { } target && Tempers.Enlist(npc, target, "roll"))
            {
                Trace.Note(npc, target, "fight", $"piles in on {target.Name} ({f.Scene()}; {odds})", journal: false);
                Talkers.BreakOff(npc, $"piles into a fight on {target.Name}");
                continue;
            }

            w.Fight = f;
            w.Watching = roll >= pJoin + pRun;
            Trace.Note(npc, f.Assailant ?? f.Instigator, "fight", $"{(w.Watching ? "stands back to watch" : "runs from")} the fight ({f.Scene()}; {odds})", journal: false);
            w.ReactStarted = now;
            w.ReactUntil = 0;
            w.FightTalked = false;
            w.Watcher = null;
            w.Corner = null;
            w.NextStep = now + Utility.Random(300);
            Talkers.BreakOff(npc, "a fight near");

            if (now - f.NextShout >= 0 && Utility.RandomDouble() < D.FightShoutChance)
            {
                f.NextShout = now + D.FightShoutGapMs;
                Talkers.Shout(npc, Persona.Pick(w.Watching ? Config.Defaults.FightWatch : Config.Defaults.FightRun));
            }
        }

        PileOn(f);

        if (!f.Remembered && watchers.Count > 0)
        {
            f.Remembered = true;

            foreach (var w in watchers)
            {
                Talkers.Witness(w.Npc, $"You saw a fight in the street: {f.Scene()}");
            }
        }

        // Onlookers standing side by side talk it over (each line a model request: a few at once at most).
        for (var i = 0; i < watchers.Count; i++)
        {
            var a = watchers[i];

            if (a.FightTalked || !Settled(a, f) || Talkers.Busy(a.Npc))
            {
                continue;
            }

            for (var j = i + 1; j < watchers.Count; j++)
            {
                var b = watchers[j];

                if (b.FightTalked || !Settled(b, f) || Talkers.Busy(b.Npc) || !a.Npc.InRange(b.Npc, D.FightTalkTiles))
                {
                    continue;
                }

                if (Talkers.ChatCount >= D.MaxChats + D.FightMaxChats)
                {
                    return;
                }

                a.FightTalked = b.FightTalked = true;
                Talkers.StartChat(a.Npc, b.Npc, Utility.RandomMinMax(D.ChatMinLines, D.ChatMaxLines), f.ChatScene());
                break;
            }

            // Nobody to talk to: now and then a call to the fighters.
            if (!a.FightTalked && now - f.NextShout >= 0 && Utility.RandomDouble() < D.FightShoutChance / 4)
            {
                f.NextShout = now + D.FightShoutGapMs;
                Talkers.Shout(a.Npc, Persona.Pick(Config.Defaults.FightWatch));
            }
        }
    }

    // Piling on (Captain, 2026-10-18): each second, every watcher and every walker within view of the fight
    // may join, the more likely the more townsfolk are already fighting its target: one swinging makes the
    // next braver, and a crowd can end up all on one player unless they get away.
    private static void PileOn(Fight f)
    {
        if (JoinTarget(f) is not { } target)
        {
            return;
        }

        var already = Tempers.FightingAgainst(target);

        // As many on them as their wanted level allows (Heat.cs): nobody more piles on.
        if (already == 0 || HeatCapReached(target))
        {
            return;
        }

        var p = Math.Min(D.PileOnMax, D.PileOnPerAttacker * D.RageFactor * already);

        foreach (var w in _walkers)
        {
            var npc = w.Npc;

            // Watching this fight, or about their day within sight of it; not running from it, not in a shop.
            var watching = w.Fight == f && w.Watching;

            if (!watching && (w.Fight != null || w.Lingering || w.Escort != null) || f.Fighters.Contains(npc) ||
                Tempers.Engaged(npc) || !npc.Alive || !Utility.InRange(npc.Location, f.Center, D.ViewTiles) ||
                !npc.InLOS(target))
            {
                continue;
            }

            var (regard, sway) = JoinSway(npc, target);

            if (Utility.RandomDouble() < p * Tempers.Boldness(npc) / D.FightBoldMean * sway && Tempers.Enlist(npc, target, "pile"))
            {
                f.Decided.Add(w);
                w.Fight = null;
                w.Watching = false;
                Trace.Note(npc, target, "fight", $"piles on {target.Name} ({Tempers.FightingAgainst(target)} fighting them now" +
                                                 (sway != 1 ? $"; regard {regard}: x{sway:0.00}" : "") + ")", journal: false);
                Talkers.BreakOff(npc, $"piles on {target.Name}");
            }
        }
    }

    // Sent home (Retire), not killed: out of every fight before the body goes, so the fight doesn't find it deleted and
    // judge it a death ("killed by no one known": 298 such on the droplet on 2026-10-28, every one seen walking later).
    private static void LeaveFights(Mobile npc)
    {
        foreach (var f in _fights)
        {
            f.Townsfolk.Remove(npc);
            f.Fighters.Remove(npc);
        }
    }

    // What a townsperson thinks of the one a fight would set them on, and how much more (or less) readily that makes
    // them join it (RegardJoinFactor): a player only; townsfolk and beasts hold no regard.
    private static (int Regard, double Sway) JoinSway(Mobile npc, Mobile target)
    {
        if (target is not PlayerMobile pm || D.RegardJoinFactor == 0)
        {
            return (0, 1);
        }

        var regard = RegardOf(npc, pm);
        return (regard, Math.Max(0, 1 - regard / 100.0 * D.RegardJoinFactor));
    }

    // Whom one piling in goes for: whoever went for the townsfolk; in a fight between others, whoever started
    // it while they're still in it, else whoever's winning (the most health left).
    private static Mobile JoinTarget(Fight f)
    {
        // A murder keeps its murderer the target, though the dead have left the fight's townsfolk.
        if (f.Assailant is { Deleted: false, Alive: true } a && (f.Townsfolk.Count > 0 || f.Murder))
        {
            return a;
        }

        if (f.Instigator is { Deleted: false, Alive: true } i && f.Fighters.Contains(i))
        {
            return i;
        }

        Mobile best = null;
        var bestHealth = -1.0;

        foreach (var m in f.Fighters)
        {
            var health = m.HitsMax > 0 ? (double)m.Hits / m.HitsMax : 0;

            if (m.Alive && !m.Deleted && health > bestHealth)
            {
                best = m;
                bestHealth = health;
            }
        }

        return best;
    }

    private static bool Settled(Walker w, Fight f) => !Utility.InRange(w.Npc.Location, f.Center, D.FightWatchMinTiles - 1);

    // Each step of one making way: running off, or backing to a safe distance and watching; once the fight is
    // over (or they're well clear), on with the errand from where they stand (Paused: Rejoin).
    private static void React(Walker w, long now)
    {
        var npc = w.Npc;
        var f = w.Fight;
        var over = !_fights.Contains(f);

        if (over && w.ReactUntil == 0)
        {
            w.ReactUntil = now + (w.Watching ? Utility.RandomMinMax(D.FightLingerMinSeconds, D.FightLingerMaxSeconds) * 1000L : 0);
        }

        if (over && now - w.ReactUntil >= 0 ||
            !w.Watching && (!Utility.InRange(npc.Location, f.Center, D.FightRunTiles - 1) || now - w.ReactStarted > D.FightRunMaxSeconds * 1000L))
        {
            // An onlooker going back to their business says so, now and then: why the ring breaks up.
            if (w.Watching && over)
            {
                Remark(npc, D.FightOverRemarkChance, Config.Defaults.FightOver);
            }

            w.Fight = null;
            w.Watching = false;
            w.Paused = true;
            w.NextStep = now + w.StepMs;
            return;
        }

        if (now - w.NextStep < 0 || Held(npc))
        {
            return;
        }

        // Clear of every fighter, where the blades are: away from the nearest, at a run inside their reach.
        if (!over && D.FightClearTiles > 0 && NearestFighter(npc, f) is { } near &&
            npc.GetDistanceToSqrt(near) < D.FightClearTiles)
        {
            Talkers.BreakOff(npc, "a fight too close");
            var inReach = npc.GetDistanceToSqrt(near) < D.FightReachTiles;
            w.NextStep = now + (inReach || !w.Watching ? D.FightRunStepMs : w.StepMs);
            StepAway(npc, near.Location, inReach || !w.Watching);
            return;
        }

        if (!w.Watching)
        {
            w.NextStep = now + D.FightRunStepMs;
            StepAway(npc, f.Center, true);
            return;
        }

        // Too close (or the fight came to them): back off, at a run if it's on top of them.
        if (!over && Utility.InRange(npc.Location, f.Center, D.FightWatchMinTiles - 1))
        {
            Talkers.BreakOff(npc, "a fight too close");
            var close = Utility.InRange(npc.Location, f.Center, 2);
            w.NextStep = now + (close ? D.FightRunStepMs : w.StepMs);
            StepAway(npc, f.Center, close);
            return;
        }

        // Standing back, watching: looked at again soon, since a fight moves at a run.
        w.NextStep = now + (D.FightClearTiles > 0 ? 250 : 500);

        if (!Talkers.Busy(npc))
        {
            var face = npc.GetDirectionTo(f.Center);

            if ((npc.Direction & Direction.Mask) != face)
            {
                npc.Direction = face;
            }
        }
    }

    private static Mobile NearestFighter(Mobile npc, Fight f)
    {
        Mobile best = null;
        var bestDistance = double.MaxValue;

        foreach (var m in f.Fighters)
        {
            if (m == npc || m.Deleted || !m.Alive || m.Map != npc.Map)
            {
                continue;
            }

            var d = npc.GetDistanceToSqrt(m);

            if (d < bestDistance)
            {
                best = m;
                bestDistance = d;
            }
        }

        return best;
    }

    private static bool Held(Mobile npc) => Server.Mordhuo.Combat.MordhuoCombat.IsDown(npc) || npc.Frozen || npc.Paralyzed;

    // A step away from where the fight is: straight away, else a little to either side.
    private static void StepAway(Mobile npc, Point3D from, bool run)
    {
        var away = npc.X == from.X && npc.Y == from.Y
            ? Utility.Random(8)
            : (int)(Utility.GetDirection(from, npc.Location) & Direction.Mask);
        var first = Utility.RandomBool() ? 1 : -1;

        foreach (var turn in (ReadOnlySpan<int>)[0, first, -first, 2 * first, -2 * first])
        {
            var d = (Direction)((away + turn + 8) % 8);

            if ((npc.Direction & Direction.Mask) != d)
            {
                npc.Direction = d;
            }

            Stats.Steps++;

            if (npc.Move(run ? d | Direction.Running : d))
            {
                return;
            }

            Stats.Blocked++;
        }
    }
}
