using System.Collections.Generic;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     One verdict on each townsperson's death (2026-10-28, from that morning's session on the droplet): who killed
///     them, whether it was murder, and who saw them fall, decided once and used by everything that answers a death:
///     the crowd's odds (Fights), the wanted level (Heat), the witnesses' grudges, the dead they remember (Sightings)
///     and the Chronicle. Each had judged on its own, and they disagreed: a gray's death set the street on its killer
///     as a murder while the paper called it a killing; Ain was killed by Test to the fight and by Jal to the paper; a
///     fight looked only at its first murder, so Allard and Missy, murdered in the same brawl, left nobody holding it
///     against Test while the paper printed both; a self-defence kill raised the wanted level as a murder; and the
///     paper's witnesses and the grudge-holders were picked by two different rules.
///     <para>
///         The killer is the last blow's (ModernUO's <c>LastKiller</c>), or the master of a beast whose kill is
///         theirs (<c>Responsible</c>). Murder is a player's killing of a townsperson who was not gray, not a mugger
///         and had not started the quarrel with them (self-defence). The witnesses are the pool's people who see the
///         body, within WitnessTiles: the paper's witnesses, those who remember the dead by name, and, for a murder,
///         those who hold it against the murderer, all the same people.
///     </para>
/// </summary>
public static partial class Walkers
{
    private static readonly Dictionary<Mobile, DeathVerdict> _verdicts = [];
    private static long _nextVerdictPrune;

    private sealed class DeathVerdict
    {
        public Mobile Killer;
        public PlayerMobile Murderer;
        public string Why;
        public IEntity Body;
        public readonly List<Walker> Witnesses = [];
        public bool FightSaw;
        public long At;
    }

    // The verdict on a death, made the first time anything asks; a murder's witnesses hold it against the murderer then.
    private static DeathVerdict Verdict(Mobile victim)
    {
        if (_verdicts.TryGetValue(victim, out var v))
        {
            return v;
        }

        var killer = Responsible(victim.LastKiller, victim);

        v = new DeathVerdict
        {
            Killer = killer is { Deleted: false } ? killer : null,
            Body = victim is { Deleted: false } ? victim : victim.Corpse is { Deleted: false } corpse ? corpse : null,
            At = Core.TickCount
        };

        if (killer is not PlayerMobile pm)
        {
            v.Why = killer == null ? "no one's blow" : "not by a player";
        }
        else if (Started(victim, pm))
        {
            v.Why = "self-defence";
        }
        else if (Muggers.IsMugger(victim))
        {
            v.Why = "a mugger";
        }
        else if (victim.Criminal)
        {
            v.Why = "a gray";
        }
        else
        {
            v.Murderer = pm;
            v.Why = "murder";
        }

        if (v.Body?.Map is { } map && map != Map.Internal)
        {
            var p = v.Body.Location;
            var eye = new Point3D(p.X, p.Y, p.Z + 8);

            foreach (var w in _walkers)
            {
                if (w.Person != null && w.Npc != victim && w.Npc.Alive && w.Npc.Map == map && w.Npc.InRange(p, D.WitnessTiles) &&
                    w.Npc.InLOS(eye))
                {
                    v.Witnesses.Add(w);
                }
            }
        }

        _verdicts[victim] = v;

        if (v.Murderer != null)
        {
            foreach (var w in v.Witnesses)
            {
                Grudge(w.Npc, v.Murderer, DeedMurder);
            }
        }

        return v;
    }

    // Verdicts are wanted for the second or so after a death (the walkers' tick, then the fights'): kept a minute.
    private static void PruneVerdicts(long now)
    {
        if (now - _nextVerdictPrune < 0 || _verdicts.Count == 0)
        {
            return;
        }

        _nextVerdictPrune = now + 10000;
        List<Mobile> old = null;

        foreach (var (m, v) in _verdicts)
        {
            if (now - v.At > 60000)
            {
                (old ??= []).Add(m);
            }
        }

        if (old != null)
        {
            foreach (var m in old)
            {
                _verdicts.Remove(m);
            }
        }
    }
}
