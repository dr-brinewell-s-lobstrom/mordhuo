using System;
using System.Collections.Generic;
using Server.Commands;
using Server.Items;
using Server.Logging;
using Server.Mobiles;
using Server.Mordhuo.Combat;

namespace Server.Gtuo;

/// <summary>
///     Tempers (Captain, 2026-10-18): every townsperson has a temper, from twitchy to stoic (how much rage it
///     takes before they swing), nerve (riled, do they fight or run) and focus (how long a grudge lasts, how
///     readily a bigger threat takes over). Rage rises when they're hit, insulted, jostled in a crush or see
///     a neighbour attacked, and drains away; grudges are threat on someone, from blows and nearness, fading
///     with time. Every half second the riled ones pick the biggest threat near and fight it (ModernUO's own
///     AI does the fighting) or run from it, and give up a chase once it's out of sight past their focus.
///     A blow from someone unseen is blamed on whoever's near and already riled: brawls spread. Brawls between
///     townsfolk aren't to the death: low on health, one yields. Shopkeepers and muggers keep their own ways.
///     Nothing happens inside an attack event: events only add rage and threat; the half-second tick acts.
/// </summary>
public static class Tempers
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Tempers));

    private static readonly Dictionary<Mobile, State> _states = [];
    private static readonly List<Mobile> _calm = [];
    private static readonly List<State> _tick = [];
    private static long _lastTick;

    private static DirectorSettings D => Walkers.Config.Director;

    private const double RageTwitchy = 2.5;
    private const double RageStoic = 10;

    private enum Mode
    {
        Calm,
        Fighting,
        Fleeing
    }

    private sealed class Grudge
    {
        public double Threat;
        public long Unseen;

        // Why, in words: the cause of the largest single share of this threat (2026-10-28: the logs said whom they
        // fought and how riled, never why).
        public string Why;
        public double WhyWeight;
    }

    private sealed class State
    {
        public Mobile Npc;
        public double Temper, Nerve, Focus;
        public double Rage;

        // What their rage is made of, cause by cause, scaled down as it drains: told when they swing or run.
        public readonly Dictionary<string, double> RageBy = [];
        public readonly Dictionary<Mobile, Grudge> Grudges = [];
        public Mobile Target;
        public Mode Mode;
        public long NextThink;
        public long NextLine;

        // Beaten and yielded: out of any fight, and nobody's target, until then.
        public long YieldedUntil;

        // When they yielded (blows within YieldGraceSeconds of it are taken without a fight), and the last cry.
        public long YieldedAt;
        public long NextYieldCry;

        // Struck again after yielding: mercy refused, they fight for their life and don't yield again.
        public bool Cornered;

        // Fighting with nobody to fight since then (0: someone in sight): a moment's grace before standing down.
        public long LostSince;

        // Held back from joining a fight by MaxFighting until then.
        public long HeldUntil;

        // The rage they swing at, by temper: twitchy 2.5 to stoic 10. RageFactor scales what riles them, not this.
        public double Threshold(DirectorSettings d) => RageTwitchy + (RageStoic - RageTwitchy) * Temper;
    }

    public static void Initialize()
    {
        Timer.StartTimer(TimeSpan.FromMilliseconds(250), TimeSpan.FromMilliseconds(250), () =>
        {
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            Talkers.Safe(Tick, "tempers");
            Stats.TempersTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        });
        CommandSystem.Register("GtuoTemper", AccessLevel.GameMaster, OnTemperCommand);
    }

    // ------------------------------------------------------------------ who has a temper

    /// <summary>A townsperson GTUO gives a temper: walkers and fixed talkers; never shopkeepers or muggers.</summary>
    public static bool Applies(Mobile m) => Has(m);

    private static bool Has(Mobile m) =>
        D.TempersEnabled && m is BaseCreature { Deleted: false, Alive: true } && m is not BaseVendor &&
        Talkers.IsTalker(m) && !Muggers.IsMugger(m);

    private static readonly string[] Twitchy =
    [
        "hot", "quick", "brash", "gruff", "short", "fierce", "bold", "loud", "proud", "blunt", "rough", "angry",
        "surly", "bitter", "impatient", "temper", "fiery", "prickly", "cocky", "scrappy", "restless", "sharp"
    ];

    private static readonly string[] Stoic =
    [
        "calm", "patient", "gentle", "quiet", "kind", "mild", "serene", "placid", "steady", "meek", "shy", "timid",
        "soft", "dreamy", "peaceful", "easygoing", "thoughtful", "polite", "warm"
    ];

    // Fixed for the person: from their reaction to trouble and the words of their temperament, with a little
    // chance from who they are, so the same person is the same each time out.
    private static State Make(Mobile npc)
    {
        var persona = Talkers.PersonaOf(npc);
        var rnd = new System.Random(StableHash(persona?.Id ?? npc.Serial.Value.ToString()));
        var reaction = persona?.Reaction ?? "hold";
        var text = (persona?.Card ?? "").ToLowerInvariant();

        var temper = 0.25 + rnd.NextDouble() * 0.6;

        foreach (var w in Twitchy)
        {
            temper -= text.Contains(w) ? 0.15 : 0;
        }

        foreach (var w in Stoic)
        {
            temper += text.Contains(w) ? 0.12 : 0;
        }

        var nerve = reaction.ToLowerInvariant() switch
        {
            "meek" => 0.05 + rnd.NextDouble() * 0.4,
            "hold" => 0.5 + rnd.NextDouble() * 0.5,
            _ => 0.3 + rnd.NextDouble() * 0.5
        };

        return new State
        {
            Npc = npc,
            Temper = Math.Clamp(temper, 0, 1),
            Nerve = nerve,
            Focus = 0.15 + rnd.NextDouble() * 0.8
        };
    }

    private static int StableHash(string s)
    {
        unchecked
        {
            var h = 23;

            foreach (var c in s)
            {
                h = h * 31 + c;
            }

            return h;
        }
    }

    private static State Of(Mobile npc)
    {
        if (!_states.TryGetValue(npc, out var s))
        {
            _states[npc] = s = Make(npc);
        }

        return s;
    }

    // ------------------------------------------------------------------ what riles them (events: numbers only)

    /// <summary>A blow (or any hostile act) on a townsperson. Called from the attack event: it only adds up.</summary>
    public static void Hit(Mobile npc, Mobile attacker, bool selfDefence = false)
    {
        if (!Has(npc) || attacker == null || attacker == npc || attacker.Deleted || attacker is Server.Mordhuo.TrainingDummy)
        {
            return;
        }

        var s = Of(npc);

        // Struck back by one they attacked: angrier, nothing more (no grudge, no wanted level, no onlookers stirred).
        if (selfDefence)
        {
            var back = $"struck back by {attacker.Name}, whom it went for";
            Rile(s, D.HitRage, back);
            Add(s, attacker, D.HitThreat, "struck back when it went for them");
            return;
        }

        // Yielded: within the grace a blow is taken, the yield cried again; after it, self-defense against the
        // one who struck.
        if (Yielded(npc))
        {
            var now = Core.TickCount;

            if (now - s.YieldedAt < D.YieldGraceSeconds * 1000L)
            {
                if (now - s.NextYieldCry >= 0)
                {
                    s.NextYieldCry = now + D.YieldCryMs;
                    Talkers.Shout(npc, Persona.Pick(Walkers.Config.Defaults.TemperYield));
                }

                // Beating someone who has given up still counts against a player.
                if (attacker.Player)
                {
                    Walkers.HeatBlow(attacker, npc);
                    Walkers.Grudge(npc, attacker, Walkers.DeedStruck);
                }

                Trace.Note(npc, attacker, "temper", $"struck by {attacker.Name} while yielding: takes it", journal: false);
                return;
            }

            s.YieldedUntil = now;
            s.Cornered = true;
            var mercy = $"struck by {attacker.Name} after it had yielded";
            Rile(s, D.HitRage, mercy);
            Add(s, attacker, D.HitThreat * 2, "struck it after it had yielded");
            RaiseTo(s, s.Threshold(D) * 1.5, mercy);
            Walkers.CrowdEvent("defend", npc, attacker);
            Trace.Note(npc, attacker, "temper", $"struck by {attacker.Name} after yielding: defends itself");
            Fight(s, attacker, now);

            if (attacker.Player)
            {
                Walkers.HeatBlow(attacker, npc);
                Walkers.Grudge(npc, attacker, Walkers.DeedStruck);
            }

            return;
        }

        // A brawler's swing that caught the townsperson beside its real target (MORDHUO's strikes sweep an
        // arc and land on the first body in it): the brawler's fight, not a grudge on the brawler. It riles
        // them against that target instead, so one clipped in a mob joins the mob (the self-test's ten had
        // turned on each other within ten seconds).
        if (_states.TryGetValue(attacker, out var brawler) && brawler.Mode == Mode.Fighting &&
            brawler.Target is { Deleted: false } aim && aim != npc)
        {
            var stray = $"caught a stray blow from {attacker.Name}, who was fighting {aim.Name}";
            Rile(s, D.HitRage * 0.5, stray);

            // Recruited against the target only while their wanted level has room (Heat.cs).
            if (!Walkers.HeatCapReached(aim))
            {
                Add(s, aim, D.HitThreat * 0.5, stray);
            }

            Walkers.CrowdEvent("stray", npc, aim);
            return;
        }

        Rile(s, D.HitRage, $"struck by {attacker.Name}");

        // Struck by someone they can't see (a potion through the door, a blow from behind in a melee): whoever
        // near is already in it gets the blame.
        var why = "struck it";

        if (!npc.InRange(attacker, D.TemperSeeTiles) || !npc.InLOS(attacker))
        {
            var unseen = attacker;
            attacker = Blame(npc) ?? attacker;
            why = attacker == unseen ? "struck it from out of sight" : $"blamed for a blow it didn't see ({unseen.Name}'s)";
        }

        Add(s, attacker, D.HitThreat, why);

        // Struck by a player: held for life (People.cs).
        if (attacker.Player)
        {
            Walkers.HeatBlow(attacker, npc);
            Walkers.CrowdEvent("hit", npc, attacker);
            Walkers.Grudge(npc, attacker, Walkers.DeedStruck);
        }

        // Those who saw it take against the attacker: some pile in, some will run.
        foreach (var m in npc.Map.GetMobilesInRange(npc.Location, D.WitnessTiles))
        {
            // A player's fight: the walkers near choose their part by Fights.cs's odds, not by this.
            if (m == npc || m == attacker || !Has(m) || !m.InLOS(attacker) || attacker.Player && Walkers.IsWalker(m))
            {
                continue;
            }

            // Townsfolk at each other stir the onlookers far less than a player does: each one struck had roused
            // its witnesses against the striker, whose blows roused more, and a scuffle became a riot (Captain,
            // 2026-10-18: of 1,074 fights started, 840 were townsfolk on townsfolk).
            var w = Of(m);
            var heat = (1 - w.Temper) * (attacker.Player ? 1 : D.BrawlWitnessFactor);
            var seen = $"saw {attacker.Name} strike {npc.Name}";
            Rile(w, D.WitnessRage * heat, seen);
            Add(w, attacker, D.WitnessThreat * heat, seen);
        }
    }

    /// <summary>How a townsperson took what a player said (the model's mood line).</summary>
    public static void Mood(Mobile npc, Mobile player, string mood)
    {
        if (!Has(npc) || player == null || string.IsNullOrEmpty(mood))
        {
            return;
        }

        var s = Of(npc);
        var add = mood switch
        {
            "annoyed" => D.MoodAnnoyed,
            "angry" => D.MoodAngry,
            "furious" => D.MoodFurious,
            "afraid" => D.MoodAfraid,
            _ => 0
        };

        var before = s.Rage;

        if (mood == "calm")
        {
            s.Rage = Math.Max(0, s.Rage - D.MoodCalm);

            if (s.Grudges.TryGetValue(player, out var g))
            {
                g.Threat = Math.Max(0, g.Threat - D.MoodCalm);
            }

            if (before > 0)
            {
                Trace.Note(npc, player, "temper", $"calmed by {player.Name}: rage {before:0.0} to {s.Rage:0.0} of {s.Threshold(D):0.0}", journal: false);
            }

            return;
        }

        Rile(s, add, $"{mood} at {player.Name}'s words");
        Add(s, player, add, $"{mood} at its words");
        Trace.Note(
            npc, player, "temper",
            $"{mood} at {player.Name}: rage {before:0.0} to {s.Rage:0.0} of {s.Threshold(D):0.0} to act (x{D.RageFactor} RageFactor), nerve {s.Nerve:0.00}",
            journal: false
        );

        // Frightened: no fight in them this time, whatever their nerve.
        if (mood == "afraid" && s.Rage >= s.Threshold(D))
        {
            Talkers.Flee(npc, player);
        }
    }

    /// <summary>Eased aside in a crush: a twitchy one minds.</summary>
    public static void Jostle(Mobile npc, Mobile by)
    {
        if (!Has(npc) || by == null)
        {
            return;
        }

        var s = Of(npc);
        var heat = (1 - s.Temper) * (1 - s.Temper);
        Rile(s, D.JostleRage * heat, $"jostled by {by.Name}");

        // A grudge for the jostle only in calm times: someone riled at another isn't turned by a bump.
        foreach (var g in s.Grudges.Values)
        {
            if (g.Threat > D.JostleThreat)
            {
                return;
            }
        }

        Add(s, by, D.JostleThreat * heat, "jostled it in the crowd");
    }

    // Rage added, by the town's RageFactor, and never past three times their threshold (so it drains in time); its
    // cause kept with it.
    private static void Rile(State s, double rage, string why)
    {
        var before = s.Rage;
        s.Rage = Math.Min(s.Threshold(D) * 3, s.Rage + rage * D.RageFactor);
        Cause(s, why, s.Rage - before);
    }

    // Rage raised to at least this (piling in, a grudge recognised), the rise put down to its cause.
    private static void RaiseTo(State s, double rage, string why)
    {
        var before = s.Rage;
        s.Rage = Math.Max(s.Rage, rage);
        Cause(s, why, s.Rage - before);
    }

    private static void Cause(State s, string why, double amount)
    {
        if (amount <= 0 || string.IsNullOrEmpty(why))
        {
            return;
        }

        s.RageBy[why] = (s.RageBy.TryGetValue(why, out var v) ? v : 0) + amount;

        // A handful of causes is the story; the least of the rest is let go.
        if (s.RageBy.Count > 6)
        {
            string least = null;

            foreach (var (k, a) in s.RageBy)
            {
                if (least == null || a < s.RageBy[least])
                {
                    least = k;
                }
            }

            s.RageBy.Remove(least!);
        }
    }

    // "struck by Test 3.0, saw Test strike Hailey 1.2": the biggest causes of what rage is left.
    private static string RageText(State s)
    {
        if (s.RageBy.Count == 0)
        {
            return "no cause kept";
        }

        var list = new List<KeyValuePair<string, double>>(s.RageBy);
        list.Sort((a, b) => b.Value.CompareTo(a.Value));
        var parts = new List<string>();

        for (var i = 0; i < list.Count && i < 3; i++)
        {
            parts.Add($"{list[i].Key} {list[i].Value:0.0}");
        }

        return string.Join(", ", parts);
    }

    // Why they are against this one: the grudge's cause, or none kept.
    private static string WhyAgainst(State s, Mobile m) =>
        m != null && s.Grudges.TryGetValue(m, out var g) && !string.IsNullOrEmpty(g.Why) ? $"against {m.Name}: {g.Why}" : $"against {m?.Name ?? "no one"}: no cause kept";

    /// <summary>Whom a riled townsperson is fighting, or null.</summary>
    public static Mobile TargetOf(Mobile npc) => _states.TryGetValue(npc, out var s) && s.Mode == Mode.Fighting ? s.Target : null;

    /// <summary>Why a riled townsperson is fighting whom it fights (for other notes: "attacked by"), or null.</summary>
    public static string FightingWhy(Mobile npc) =>
        _states.TryGetValue(npc, out var s) && s.Mode == Mode.Fighting && s.Target != null
            ? $"it is fighting {s.Target.Name}: {WhyAgainst(s, s.Target)}"
            : null;

    /// <summary>How many townsfolk are fighting anyone now.</summary>
    public static int FightingCount()
    {
        var n = 0;

        foreach (var s in _states.Values)
        {
            n += s.Mode == Mode.Fighting ? 1 : 0;
        }

        return n;
    }

    /// <summary>How many townsfolk are fighting <paramref name="target" /> now: piling on (Fights.cs).</summary>
    public static int FightingAgainst(Mobile target)
    {
        var n = 0;

        foreach (var s in _states.Values)
        {
            n += s.Mode == Mode.Fighting && s.Target == target ? 1 : 0;
        }

        return n;
    }

    /// <summary>How bold, 0 to 1 (about 0.45 on average): nerve mostly, and a hot temper.</summary>
    public static double Boldness(Mobile npc)
    {
        if (!Has(npc))
        {
            return 0;
        }

        var s = _states.TryGetValue(npc, out var st) ? st : Make(npc);
        return 0.6 * s.Nerve + 0.4 * (1 - s.Temper);
    }

    /// <summary>Piling into a fight (Fights.cs) on <paramref name="target" />: riled at once, nerve or not.</summary>
    public static bool Enlist(Mobile npc, Mobile target, string why = "join")
    {
        if (!Has(npc) || target == null || target.Deleted || !target.Alive)
        {
            return false;
        }

        // One who thinks well of a player doesn't join against them (Influence.cs: paid off and forgiven, Julius came
        // back with the mob two minutes later; playtest, 2026-10-27).
        if (target.Player && Walkers.Friendly(npc, target))
        {
            Trace.Note(npc, target, "influence", $"won't join against {target.Name}: thinks well of them ({why})", journal: false);
            return false;
        }

        var s = Of(npc);

        if (!MayJoin(s, target, Core.TickCount))
        {
            return false;
        }

        var already = s.Mode == Mode.Fighting && s.Target == target;
        var cause = why switch
        {
            "roll" => "set on by the crowd: it piled into the fight",
            "pile" => "set on by the crowd: it joined those already on them",
            "crime" => "seen at a crime",
            "monster" => "a monster in the street",
            "stage" or "test" => "set on it by the stage",
            _ => $"set on it ({why})"
        };
        Add(s, target, D.HitThreat * 2, cause);
        RaiseTo(s, s.Threshold(D) * 1.5, $"{cause} ({target.Name})");
        Fight(s, target, Core.TickCount);
        Walkers.CrowdEvent("join", npc, target, why);

        // Their own part is theirs to remember (Leo, in the mob that killed Bruno, "saw nothing but Hank's fist").
        if (target.Player && !already)
        {
            Talkers.Remember(npc, $"You fought {target.Name} in the street.", true);
        }

        // Taking up a fight against a player: held for life (People.cs).
        if (target.Player)
        {
            Walkers.Grudge(npc, target, Walkers.DeedFought);
        }

        return true;
    }

    /// <summary>
    ///     Seen again, someone they hold a lasting grudge against (People.cs): riled at once, as one piling in is,
    ///     and their own temper decides within half a second: the bold fight, the meek run (SCENARIOS.md R4).
    /// </summary>
    public static void Recognize(Mobile npc, Mobile culprit, string why)
    {
        if (!Has(npc) || culprit == null || culprit.Deleted || !culprit.Alive || Yielded(npc))
        {
            return;
        }

        var s = Of(npc);

        if (s.Mode == Mode.Fighting && s.Target == culprit || s.Mode == Mode.Fleeing)
        {
            return;
        }

        var known = $"known again ({why})";
        Add(s, culprit, D.HitThreat * 2, known);
        RaiseTo(s, s.Threshold(D) * 1.5, $"knew {culprit.Name} again ({why})");
        Walkers.CrowdEvent("know", npc, culprit, s.Nerve >= D.FightNerve ? "fight" : "run");
        Trace.Note(
            npc, culprit, "grudge",
            $"knows {culprit.Name} again ({why}): rage {s.Rage:0.0} of {s.Threshold(D):0.0}, nerve {s.Nerve:0.00}" +
            (s.Nerve >= D.FightNerve ? ", will fight" : ", will run")
        );
    }

    /// <summary>
    ///     A crime seen (a mugging, Muggers.cs): those near who see the criminal cry out, and the
    ///     justice-minded (MuggingJoin of them, the bold more) go after him: as far as a chase goes (PursueTiles,
    ///     their focus), and a pursuer off every player's screen long enough goes home as any walker does.
    /// </summary>
    public static void Crime(Mobile criminal)
    {
        if (criminal == null || criminal.Deleted || criminal.Map == null || !D.TempersEnabled)
        {
            return;
        }

        var cries = 0;

        foreach (var m in criminal.Map.GetMobilesInRange(criminal.Location, D.WitnessTiles))
        {
            if (m == criminal || !Has(m) || !m.InLOS(criminal))
            {
                continue;
            }

            var p = Math.Clamp(D.MuggingJoin * Boldness(m) / D.FightBoldMean, 0, 1);

            if (Utility.RandomDouble() < p && Enlist(m, criminal, "crime"))
            {
                Trace.Note(m, criminal, "crime", $"goes after {criminal.Name}, a witness to the crime (chance {p:0.00})");
            }
            else if (cries < 2 && Utility.RandomDouble() < 0.4)
            {
                cries++;
                Talkers.Shout(m, Persona.Pick(Walkers.Config.Defaults.TemperThief));
            }
        }
    }

    /// <summary>For the crowd's record (CrowdLog.cs): who is fighting whom, who runs, who is riled now.</summary>
    public static void Census(List<(Mobile Npc, Mobile Target)> fighting, List<Mobile> fleeing, List<Mobile> riled)
    {
        foreach (var s in _states.Values)
        {
            if (s.Npc.Deleted || !s.Npc.Alive)
            {
                continue;
            }

            if (s.Mode == Mode.Fighting)
            {
                fighting.Add((s.Npc, s.Target));
            }
            else if (s.Mode == Mode.Fleeing || Talkers.Fleeing(s.Npc))
            {
                fleeing.Add(s.Npc);
            }

            if (s.Rage >= s.Threshold(D))
            {
                riled.Add(s.Npc);
            }
        }
    }

    private static bool Yielded(Mobile m) => _states.TryGetValue(m, out var s) && Core.TickCount - s.YieldedUntil < 0;

    /// <summary>Fighting now (the AI has them): walkers don't step them meanwhile.</summary>
    public static bool Engaged(Mobile npc) => _states.TryGetValue(npc, out var s) && s.Mode == Mode.Fighting;

    private static void Add(State s, Mobile m, double threat, string why)
    {
        if (threat <= 0)
        {
            return;
        }

        if (!s.Grudges.TryGetValue(m, out var g))
        {
            s.Grudges[m] = g = new Grudge();
        }

        g.Threat += threat;
        g.Unseen = 0;

        if (threat >= g.WhyWeight || string.IsNullOrEmpty(g.Why))
        {
            g.Why = why;
            g.WhyWeight = threat;
        }
    }

    private static Mobile Blame(Mobile npc)
    {
        Mobile best = null;
        var bestD = double.MaxValue;

        foreach (var m in npc.Map.GetMobilesInRange(npc.Location, D.ConfusionTiles))
        {
            if (m == npc || !m.Alive || m.Hidden)
            {
                continue;
            }

            var riled = m.Combatant != null || _states.TryGetValue(m, out var o) && o.Rage > 0.5;

            if (!riled)
            {
                continue;
            }

            // Sight last: it's the dear test, and in a mob of hundreds most fail the cheap ones.
            var d = npc.GetDistanceToSqrt(m);

            if (d < bestD && npc.InLOS(m))
            {
                best = m;
                bestD = d;
            }
        }

        return best;
    }

    // ------------------------------------------------------------------ deciding (every half second)

    private static void Tick()
    {
        var now = Core.TickCount;
        var dt = _lastTick == 0 ? 0.25 : Math.Min(1.0, (now - _lastTick) / 1000.0);
        _lastTick = now;

        if (!D.TempersEnabled)
        {
            foreach (var s in _states.Values)
            {
                StandDown(s, null);
            }

            _states.Clear();
            return;
        }

        // A snapshot: deciding can raise attack events (an AI woken swings), which add tempers as it goes.
        _tick.Clear();
        _tick.AddRange(_states.Values);

        foreach (var s in _tick)
        {
            var npc = s.Npc;

            if (npc.Deleted || !npc.Alive || !Talkers.IsTalker(npc))
            {
                _calm.Add(npc);
                continue;
            }

            Decay(s, dt);

            if (now - s.NextThink >= 0)
            {
                s.NextThink = now + 500;
                Think(s, now);
            }

            // A yielded state is kept to its end: it holds the yield (Kern's was dropped at once, 2026-10-27).
            if (s.Mode == Mode.Calm && s.Rage < 0.05 && s.Grudges.Count == 0 && now - s.YieldedUntil >= 0)
            {
                _calm.Add(npc);
            }
        }

        foreach (var npc in _calm)
        {
            _states.Remove(npc);
        }

        _calm.Clear();
    }

    private static void Decay(State s, double dt)
    {
        var before = s.Rage;
        s.Rage = Math.Max(0, s.Rage - D.RageDecayPerSecond * dt * (s.Mode == Mode.Fighting ? 0.5 : 1));

        // Its causes drain with it, in proportion.
        if (s.RageBy.Count > 0 && before > 0 && s.Rage < before)
        {
            if (s.Rage < 0.05)
            {
                s.RageBy.Clear();
            }
            else
            {
                var k = s.Rage / before;

                foreach (var key in new List<string>(s.RageBy.Keys))
                {
                    s.RageBy[key] *= k;
                }
            }
        }

        // A grudge fades over a few seconds to half a minute, by focus; quicker when its holder is out of sight.
        var forget = D.ForgetMinSeconds + (D.ForgetMaxSeconds - D.ForgetMinSeconds) * s.Focus;
        List<Mobile> drop = null;

        foreach (var (m, g) in s.Grudges)
        {
            var seen = !m.Deleted && m.Alive && m.Map == s.Npc.Map && s.Npc.InRange(m, D.PursueTiles) && s.Npc.InLOS(m);
            g.Unseen = seen ? 0 : g.Unseen + (long)(dt * 1000);
            g.Threat *= Math.Exp(-dt / (seen ? forget : forget / 3));

            if (g.Threat < 0.3 || m.Deleted || !m.Alive || m.Map != s.Npc.Map || g.Unseen > (D.GrudgeUnseenSeconds + D.GrudgeUnseenFocusSeconds * s.Focus) * 1000)
            {
                (drop ??= []).Add(m);
            }
        }

        if (drop != null)
        {
            foreach (var m in drop)
            {
                s.Grudges.Remove(m);
            }
        }
    }

    private static void Think(State s, long now)
    {
        var npc = s.Npc;

        // Beaten in a brawl with another townsperson (or near it, by anyone): they yield, and run a little.
        if (s.Mode == Mode.Fighting && !s.Cornered && npc.HitsMax > 0 && npc.Hits < npc.HitsMax * D.YieldHits)
        {
            Yield(s);
            return;
        }

        var best = Pick(s);
        var threshold = s.Threshold(D);

        if (best != null)
        {
            s.LostSince = 0;
        }

        switch (s.Mode)
        {
            case Mode.Calm when best != null && s.Rage >= threshold && !Yielded(npc):
                {
                    if (!MayJoin(s, best, now))
                    {
                        break;
                    }

                    if (s.Nerve >= D.FightNerve || s.Rage >= threshold * 2.5)
                    {
                        Walkers.CrowdEvent("rile", npc, best, "fight");
                        Fight(s, best, now);
                    }
                    else
                    {
                        Walkers.CrowdEvent("rile", npc, best, "run");
                        s.Mode = Mode.Fleeing;
                        Trace.Note(
                            npc, best, "temper",
                            $"riled at {best.Name} (rage {s.Rage:0.0} of {threshold:0.0}) but runs: nerve {s.Nerve:0.00} under {D.FightNerve:0.00}; " +
                            $"{WhyAgainst(s, best)}; riled by {RageText(s)}"
                        );
                        Talkers.Flee(npc, best);
                    }

                    break;
                }
            case Mode.Fighting when s.Rage < threshold * 0.5 ||
                                    best == null && s.LostSince != 0 && now - s.LostSince > D.FightLostSeconds * 1000L:
                {
                    Trace.Note(
                        npc, s.Target, "temper",
                        $"stands down from {s.Target?.Name ?? "the fight"}: " +
                        (s.Rage < threshold * 0.5 ? $"rage down to {s.Rage:0.0} of {threshold:0.0}" : $"nobody in sight for {D.FightLostSeconds} s")
                    );
                    Walkers.CrowdEvent("down", npc, s.Target, s.Rage < threshold * 0.5 ? "rage" : "lost");
                    StandDown(s, Persona.Pick(Walkers.Config.Defaults.TemperCalm));
                    break;
                }
            case Mode.Fighting when best == null:
                {
                    if (s.LostSince == 0)
                    {
                        s.LostSince = now;
                    }

                    break;
                }
            case Mode.Fighting when best != s.Target:
                {
                    Trace.Note(npc, best, "temper", $"turns from {s.Target?.Name ?? "no one"} to {best.Name}, the bigger threat: {WhyAgainst(s, best)}", journal: false);
                    Fight(s, best, now);
                    break;
                }
            case Mode.Fighting:
                {
                    // The AI lets its combatant go when it loses them: given back while the grudge lasts.
                    if (npc is BaseCreature bc)
                    {
                        if (bc.Combatant != s.Target)
                        {
                            bc.Combatant = s.Target;
                            bc.Warmode = true;
                        }

                        // Townsfolk AI (AnimalAI, FightMode.None) never takes up a fight itself: from
                        // wandering it only fights when told to, and it drops back to wandering.
                        if (bc.AIObject is { } ai && ai.Action != ActionType.Combat)
                        {
                            ai.Action = ActionType.Combat;
                        }
                    }

                    break;
                }
            case Mode.Fleeing when !Talkers.Fleeing(npc) && s.Rage < threshold:
                {
                    s.Mode = Mode.Calm;
                    break;
                }
        }
    }

    // The biggest threat near: grudge, nearer counts more, and the one they're on now a little more by focus.
    private static Mobile Pick(State s)
    {
        Mobile best = null;
        var bestScore = 0.0;

        foreach (var (m, g) in s.Grudges)
        {
            // The one they're on stays a choice through a moment out of sight (round a corner, behind the crush).
            if (g.Unseen > (m == s.Target ? 2500 : 0) || !s.Npc.InRange(m, D.PursueTiles + (m == s.Target ? 6 : 0)) ||
                m.Hidden || MordhuoCombat.IsDown(m) && m != s.Target || Yielded(m))
            {
                continue;
            }

            var score = g.Threat / (1 + s.Npc.GetDistanceToSqrt(m) / 5);

            if (m == s.Target)
            {
                score *= 1 + s.Focus;
            }

            if (score > bestScore)
            {
                best = m;
                bestScore = score;
            }
        }

        return best;
    }

    // Townsfolk fighting now, counted at most once a millisecond (a wave of enlistments shares one count, and Fight
    // adds to it as each goes in).
    private static long _fightingCountedAt = long.MinValue;
    private static int _fightingCount;

    private static int FightingNow()
    {
        var now = Core.TickCount;

        if (now != _fightingCountedAt)
        {
            _fightingCount = 0;

            foreach (var st in _states.Values)
            {
                if (st.Mode == Mode.Fighting)
                {
                    _fightingCount++;
                }
            }

            _fightingCountedAt = now;
        }

        return _fightingCount;
    }

    // MaxFighting: may this one go into a fight against target now? One already fighting, or struck by target itself
    // (self-defence), always may; one joining waits for room, held back FightHoldMs before it asks again.
    private static bool MayJoin(State s, Mobile target, long now)
    {
        if (D.MaxFighting <= 0 || s.Mode == Mode.Fighting)
        {
            return true;
        }

        foreach (var a in s.Npc.Aggressors)
        {
            if (a.Attacker == target)
            {
                return true;
            }
        }

        if (now - s.HeldUntil < 0)
        {
            return false;
        }

        if (FightingNow() < D.MaxFighting)
        {
            return true;
        }

        s.HeldUntil = now + D.FightHoldMs;
        Trace.Note(s.Npc, target, "temper", $"would fight {target.Name} but holds back: {D.MaxFighting} already fighting in town", journal: false);
        return false;
    }

    private static void Fight(State s, Mobile target, long now)
    {
        if (s.Npc is not BaseCreature bc)
        {
            return;
        }

        var first = s.Mode != Mode.Fighting;

        if (first && _fightingCountedAt == Core.TickCount)
        {
            _fightingCount++;
        }

        s.Mode = Mode.Fighting;
        s.LostSince = 0;
        var newTarget = s.Target != target;
        s.Target = target;
        Talkers.BreakOff(bc, $"fights {target.Name}");
        bc.CantWalk = false;
        bc.Combatant = target;
        bc.Warmode = true;

        // The AI keeps a target out of sight only if it's hostile with it (aggressor lists), and one piling in
        // has never touched them: it dropped the fight at every corner and was told again every half second,
        // warmode flickering (Captain, 2026-10-18). The aggression marked, not a crime; and a fight's reach.
        if (newTarget)
        {
            target.AggressiveAction(bc, false);
        }

        if (bc.RangePerception < D.FightPerceptionTiles)
        {
            bc.RangePerception = D.FightPerceptionTiles;
        }

        // Riled, they fight like it: drawing what they carry (Walkers.Arm), its own damage then, or a
        // brawler's fists; a brawler's skill either way. A match for anyone one at a time only.
        if (first)
        {
            var weapon = Walkers.Draw(bc);

            if (weapon != null)
            {
                bc.DamageMin = -1;
                bc.DamageMax = -1;
            }
            else if (bc.DamageMax < D.BrawlDamageMax)
            {
                bc.SetDamage(D.BrawlDamageMin, D.BrawlDamageMax);
            }

            foreach (var skill in (ReadOnlySpan<SkillName>)[weapon?.Skill ?? SkillName.Wrestling, SkillName.Tactics, SkillName.Anatomy])
            {
                if (bc.Skills[skill].Base < D.BrawlSkill)
                {
                    bc.Skills[skill].Base = D.BrawlSkill;
                }
            }
        }

        bc.AIObject?.Activate();

        // Its target alone isn't enough: AnimalAI with FightMode.None wanders on unless told to fight
        // (the Captain's first rampages: 130 marked him and walked about).
        if (bc.AIObject is { } ai)
        {
            ai.Action = ActionType.Combat;
        }

        if (first)
        {
            Trace.Note(
                bc, target, "temper",
                $"fights {target.Name} (rage {s.Rage:0.0} of {s.Threshold(D):0.0}, nerve {s.Nerve:0.00}, " +
                $"{(bc.Weapon is Item wpn and not Fists ? wpn.GetType().Name : "fists")}): {WhyAgainst(s, target)}; riled by {RageText(s)}"
            );
        }

        if (first && now - s.NextLine >= 0)
        {
            s.NextLine = now + 8000;
            Talkers.Shout(bc, Persona.Pick(Walkers.Config.Defaults.TemperRiled));
        }
    }

    // ------------------------------------------------------------------ influence (Influence.cs)

    /// <summary>Rage against its threshold (1: riled enough to swing), 0 for one with no temper running.</summary>
    public static double RageShare(Mobile npc) =>
        _states.TryGetValue(npc, out var s) ? s.Rage / Math.Max(0.1, s.Threshold(D)) : 0;

    /// <summary>Riled, fighting or running: something for a lord's word to act on.</summary>
    public static bool Stirred(Mobile npc) =>
        _states.TryGetValue(npc, out var s) && (s.Mode != Mode.Calm || s.Rage >= s.Threshold(D));

    /// <summary>The lord's word obeyed: rage halves, its quarrel with the lord is dropped, and it stands down.</summary>
    public static void Obey(Mobile npc, Mobile lord)
    {
        if (!_states.TryGetValue(npc, out var s))
        {
            return;
        }

        s.Rage *= 0.5;
        s.Grudges.Remove(lord);

        if (s.Mode == Mode.Fighting)
        {
            StandDown(s, null);
        }
    }

    /// <summary>The lord's word refused: it riles them a little more.</summary>
    public static void Defy(Mobile npc) => Rile(Of(npc), 1, "defied the lord's word");

    /// <summary>An accident forgiven: its quarrel with the player dropped, and it stands down from them.</summary>
    public static void Forgive(Mobile npc, Mobile player)
    {
        if (!_states.TryGetValue(npc, out var s))
        {
            return;
        }

        s.Grudges.Remove(player);
        s.Rage = Math.Max(0, s.Rage - D.HitRage * D.RageFactor);

        if (s.Mode == Mode.Fighting && s.Target == player)
        {
            StandDown(s, null);
        }
    }

    private static void StandDown(State s, string line)
    {
        if (s.Npc is BaseCreature bc && s.Mode == Mode.Fighting)
        {
            bc.Combatant = null;
            bc.Warmode = false;
            Walkers.Sheathe(bc);

            if (!string.IsNullOrEmpty(line))
            {
                Talkers.Shout(bc, line);
            }
        }

        s.Mode = Mode.Calm;
        s.Target = null;
    }

    private static void Yield(State s)
    {
        var by = s.Target;
        Walkers.CrowdEvent("yield", s.Npc, by);
        StandDown(s, Persona.Pick(Walkers.Config.Defaults.TemperYield));
        s.Rage = 0;
        s.RageBy.Clear();
        s.Grudges.Clear();
        s.YieldedUntil = Core.TickCount + D.YieldSeconds * 1000L;
        s.YieldedAt = Core.TickCount;
        s.NextYieldCry = Core.TickCount + D.YieldCryMs;

        foreach (var other in _states.Values)
        {
            other.Grudges.Remove(s.Npc);
        }
        Trace.Note(s.Npc, by, "temper", $"yields to {by?.Name ?? "no one"} (below {D.YieldHits:0.00} of its health); sits out {D.YieldSeconds} s");

        // The winner's had enough of them; the loser keeps clear a while.
        if (by != null && _states.TryGetValue(by, out var winner))
        {
            winner.Grudges.Remove(s.Npc);
            winner.Rage *= 0.5;
        }

        if (by != null)
        {
            Talkers.Flee(s.Npc, by);
        }
    }

    // ------------------------------------------------------------------ staff

    [Usage("GtuoTemper")]
    [Description("GTUO: target a townsperson; shows their temper, nerve, focus, rage and grudges.")]
    private static void OnTemperCommand(CommandEventArgs e)
    {
        e.Mobile.SendMessage($"GTUO tempers: {_states.Count} riled now.");
        e.Mobile.BeginTarget(
            18, false, Server.Targeting.TargetFlags.None, (from, o) =>
            {
                if (o is not Mobile m || !Has(m))
                {
                    from.SendMessage("Not a townsperson with a temper.");
                    return;
                }

                var s = _states.TryGetValue(m, out var st) ? st : Make(m);
                var grudges = new List<string>();

                foreach (var (who, g) in s.Grudges)
                {
                    grudges.Add($"{who.Name} {g.Threat:0.0}");
                }

                from.SendMessage(
                    $"{m.Name}: temper {s.Temper:0.00} (rage to fight {s.Threshold(D):0.0}), nerve {s.Nerve:0.00}, focus " +
                    $"{s.Focus:0.00}; rage {s.Rage:0.0}, {s.Mode}{(s.Target != null ? " " + s.Target.Name : "")}; grudges: " +
                    (grudges.Count > 0 ? string.Join(", ", grudges) : "none")
                );
                from.SendMessage($"Held for life: {Walkers.LastingGrudgesText(m) ?? "none"}");
            }
        );
    }
}
