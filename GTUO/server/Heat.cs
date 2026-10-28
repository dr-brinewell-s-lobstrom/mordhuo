using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     The wanted level (tuning/PLAN.md 6.2; Captain, 2026-10-24: "punch fix sounds good, make it so"): a number per
///     player, held in memory, that says how big the town's answer may grow. Blows on townsfolk raise it (a fist 1,
///     a weapon or a flurry 2), a murder 3, each further murder one more; a gray name sets a floor of 1, a red of 3.
///     Out of every townsperson's sight it falls a step each HeatFallSeconds; death sets it to 0. It caps piling on,
///     joining and the stray blows that recruit, at HeatCap1..HeatCap5 fighting the player (0: no cap): with r2's dials
///     a punch drew nearly as many as a murder, piling on knowing nothing of the crime (tuning/RESULTS.md).
///     Grudges held for life (People.cs) aren't capped: those are personal.
/// </summary>
public static partial class Walkers
{
    private sealed class HeatState
    {
        public double Level;
        public long LastSeen;
        public int Murders;
        public readonly Queue<long> Blows = new();
    }

    private static readonly Dictionary<Mobile, HeatState> _heat = [];
    private static readonly List<Mobile> _heatGone = [];
    private static readonly HashSet<Mobile> _deadPlayers = [];
    private static readonly string[] MonsterCries = ["A monster!", "Monster in the street!", "Run for your lives!", "To arms!"];
    private static HashSet<int> _scaryBodies;
    private static string _scaryBodiesFrom;

    /// <summary>
    ///     Under Incognito (Captain, 2026-10-24): a borrowed name and face. Grudge-holders don't know them, and what
    ///     they do so disguised isn't held against who they are (the wanted level still sees the deed).
    /// </summary>
    public static bool Disguised(Mobile m) => m is PlayerMobile && m.NameMod != null && !m.IsBodyMod;

    /// <summary>
    ///     Polymorphed into a monster (Captain: "if it's a scary monster, NPCs treat it like a monster invasion.
    ///     otherwise if it's a friendly category polymorph, they're chill about it. but they still remember grudges").
    /// </summary>
    public static bool Monstrous(Mobile m)
    {
        if (m is not PlayerMobile || !m.IsBodyMod)
        {
            return false;
        }

        if (_scaryBodies == null || _scaryBodiesFrom != D.HeatMonsterBodies)
        {
            _scaryBodiesFrom = D.HeatMonsterBodies;
            _scaryBodies = [];

            foreach (var part in (D.HeatMonsterBodies ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var hex = part.StartsWith("0x", StringComparison.OrdinalIgnoreCase);

                if (int.TryParse(hex ? part[2..] : part, hex ? System.Globalization.NumberStyles.HexNumber : System.Globalization.NumberStyles.Integer, null, out var body))
                {
                    _scaryBodies.Add(body);
                }
            }
        }

        return _scaryBodies.Contains(m.BodyMod);
    }

    private static HeatState HeatOf(Mobile pm)
    {
        if (!_heat.TryGetValue(pm, out var h))
        {
            _heat[pm] = h = new HeatState { LastSeen = Core.TickCount };
        }

        return h;
    }

    private static void Raise(Mobile pm, double level, string why)
    {
        var h = HeatOf(pm);
        var before = h.Level;
        h.Level = Math.Min(5, Math.Max(h.Level, level));
        h.LastSeen = Core.TickCount;

        if ((int)h.Level > (int)before)
        {
            CrowdEvent("heat", pm, null, $"{why} {(int)h.Level}");
        }
    }

    /// <summary>A player's blow on a townsperson (Tempers.Hit): a fist 1; a weapon, or a third blow in 10 s, 2.</summary>
    public static void HeatBlow(Mobile attacker, Mobile npc)
    {
        if (!D.HeatEnabled || attacker is not PlayerMobile pm || npc == null || npc.Criminal || Muggers.IsMugger(npc))
        {
            return;
        }

        var h = HeatOf(pm);
        var now = Core.TickCount;
        h.Blows.Enqueue(now);

        while (h.Blows.Count > 0 && now - h.Blows.Peek() > 10000)
        {
            h.Blows.Dequeue();
        }

        var armed = pm.Weapon is Item w && w is not Fists;
        Raise(pm, armed || h.Blows.Count >= 3 ? D.HeatAssault : D.HeatPunch, armed ? "armed" : h.Blows.Count >= 3 ? "flurry" : "blow");
    }

    // A townsperson killed by a player (the Director's death check): a murder, and each further one counts more.
    // A murder by the death's verdict (Deaths.cs). Until 2026-10-28 it judged for itself and took a self-defence kill
    // for a murder: eight townsfolk who set on Test and died of it would have made him red.
    private static void HeatMurder(DeathVerdict verdict)
    {
        if (!D.HeatEnabled || verdict.Murderer is not { } pm)
        {
            return;
        }

        var h = HeatOf(pm);
        h.Murders++;
        Raise(pm, D.HeatMurder + (h.Murders - 1) * D.HeatMurderMore, "murder");

        // A townsperson murdered makes the murderer red (Captain, 2026-10-24: "do gray(1)/red(3+) from attacking/
        // killing NPCs"; striking one makes them gray already, UO's own). UO counted only player victims who report.
        if (D.HeatMurderRed && pm.Kills < D.HeatRedKills)
        {
            pm.Kills = D.HeatRedKills;
        }
    }

    /// <summary>The player's wanted level now, 0 to 5 (a gray or red name its floor).</summary>
    public static int HeatLevel(Mobile pm)
    {
        if (!D.HeatEnabled || pm is not PlayerMobile)
        {
            return 0;
        }

        var level = _heat.TryGetValue(pm, out var h) ? (int)h.Level : 0;
        var floor = pm.Kills >= 5 ? 3 : pm.Criminal ? 1 : 0;
        return Math.Max(Math.Max(level, floor), Monstrous(pm) ? D.HeatMonsterLevel : 0);
    }

    /// <summary>
    ///     Whether as many are fighting <paramref name="target" /> as their level allows: no more pile in, join or are
    ///     recruited by a stray blow. Only players have a level; townsfolk at each other keep their own ways.
    /// </summary>
    public static bool HeatCapReached(Mobile target)
    {
        if (!D.HeatEnabled || target is not PlayerMobile)
        {
            return false;
        }

        // At level 0 the player has done nothing the town saw: whoever goes for them (a grudge-holder on sight, a
        // townsperson they angered) does so alone, and nobody else joins against them (Captain, 2026-10-24: "HE is
        // the criminal, technically, because I'm blue/0 and he's KOS'ing me"). HeatCap0: how many may (0: none).
        if (HeatLevel(target) == 0)
        {
            return Tempers.FightingAgainst(target) >= Math.Max(0, D.HeatCap0);
        }

        var cap = HeatLevel(target) switch
        {
            <= 1 => D.HeatCap1,
            2 => D.HeatCap2,
            3 => D.HeatCap3,
            4 => D.HeatCap4,
            _ => D.HeatCap5
        };

        return cap > 0 && Tempers.FightingAgainst(target) >= cap;
    }

    // Once a second: a player some townsperson can see stays hot; out of every sight a while, a step down; dead, 0.
    private static void HeatTick(long now)
    {
        DeathClears();
        MonsterSightings(now);
        CompanionSightings(now);
        GhostSightings(now);

        if (_heat.Count == 0)
        {
            return;
        }

        foreach (var (pm, h) in _heat)
        {
            if (pm.Deleted || !pm.Alive)
            {
                _heatGone.Add(pm);
                continue;
            }

            var seen = false;

            foreach (var w in _walkers)
            {
                if (w.Npc.Alive && w.Npc.Map == pm.Map && w.Npc.InRange(pm, 18) && w.Npc.InLOS(pm))
                {
                    seen = true;
                    break;
                }
            }

            if (seen)
            {
                h.LastSeen = now;
            }
            else if (now - h.LastSeen > Math.Max(1, D.HeatFallSeconds) * 1000L)
            {
                h.Level = Math.Max(0, Math.Ceiling(h.Level) - 1);
                h.LastSeen = now;
                CrowdEvent("heat", pm, null, $"fall {(int)h.Level}");

                if (h.Level <= 0)
                {
                    _heatGone.Add(pm);
                }
            }
        }

        foreach (var pm in _heatGone)
        {
            _heat.Remove(pm);
        }

        _heatGone.Clear();
    }

    // A death as it happens (MORDHUO's event, Influence.PlayerDied): the wanted level and gray and red gone at once.
    // The once-a-second poll below finds a death only if the player is still dead when it looks: a killing and a
    // raising in one instant (the stage's takes, 2026-10-28) left a murder on the level of a man since dead.
    private static void HeatDied(PlayerMobile pm)
    {
        _heat.Remove(pm);

        if (D.HeatDeathClears && (pm.Criminal || pm.Kills > 0 || pm.ShortTermMurders > 0))
        {
            CrowdEvent("heat", pm, null, $"death clears (kills {pm.Kills}{(pm.Criminal ? ", gray" : "")})");
            pm.Criminal = false;
            pm.Kills = 0;
            pm.ShortTermMurders = 0;
        }
    }

    // Death clears gray and red (Captain, 2026-10-24; Ruling 19): once, as the player dies.
    private static void DeathClears()
    {
        foreach (var ns in Network.NetState.Instances)
        {
            if (ns.Mobile is not PlayerMobile { Deleted: false } pm)
            {
                continue;
            }

            if (pm.Alive)
            {
                _deadPlayers.Remove(pm);
                continue;
            }

            if (!_deadPlayers.Add(pm))
            {
                continue;
            }

            // Death cleanses what the town thought of them too (Influence.cs), online deaths only, as here.
            ForgetRegard(pm.Serial.Value);

            if (!D.HeatDeathClears || !pm.Criminal && pm.Kills == 0 && pm.ShortTermMurders == 0)
            {
                continue;
            }

            CrowdEvent("heat", pm, null, $"death clears (kills {pm.Kills}{(pm.Criminal ? ", gray" : "")})");
            pm.Criminal = false;
            pm.Kills = 0;
            pm.ShortTermMurders = 0;
        }
    }

    // A player in a monster's shape: each townsperson who sees them takes it as an invasion, the bold to fight, the
    // meek to run, crying out; as many as the shape's level allows, the rest running all the same.
    private static void MonsterSightings(long now)
    {
        if (!D.HeatEnabled || !D.TempersEnabled)
        {
            return;
        }

        foreach (var pm in _players)
        {
            if (!pm.Alive || pm.Hidden || !Monstrous(pm))
            {
                continue;
            }

            foreach (var w in _walkers)
            {
                if (now - w.NextRecognize < 0 || !w.Npc.Alive || !w.Npc.InRange(pm, D.TemperSeeTiles) || !w.Npc.InLOS(pm) ||
                    Tempers.Engaged(w.Npc) || Talkers.Fleeing(w.Npc))
                {
                    continue;
                }

                w.NextRecognize = now + Math.Max(1, D.GrudgeRecognizeSeconds) * 1000L;

                if (Utility.RandomDouble() < 0.25)
                {
                    Talkers.Shout(w.Npc, MonsterCries[Utility.Random(MonsterCries.Length)]);
                }

                if (HeatCapReached(pm))
                {
                    Talkers.Flee(w.Npc, pm);
                    continue;
                }

                Tempers.Recognize(w.Npc, pm, "a monster in the street");
            }
        }
    }
}
