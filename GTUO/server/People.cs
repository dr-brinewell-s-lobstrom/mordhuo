using System;
using System.Collections.Generic;
using Server.Mobiles;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     People who remember (tuning/PLAN.md 6.9; Captain, 2026-10-23: "the dynamism being sought here are players
///     who mess with an NPC and escape, and encounter them later, just as mad as they were before and perhaps
///     seeking retribution").
///     <para>
///         <b>Newcomers.</b> With every one of a type's people dead or out walking, a newcomer is made in their
///         place: a new name, the type's card, an id of their own. One who goes home with nothing to carry (no
///         memory, no grudge) was only passing through and is dropped; one who carries something stays, and walks
///         again another day. The dead are dropped at once: a newcomer entirely, one of the written people down to
///         the fact of their death, their memories and grudges with them.
///     </para>
///     <para>
///         <b>Lasting grudges</b> (Captain: "grudges should be a different class of memory so they persist the NPCs
///         lifetime, no matter how many he accumulates"). Apart from the memories, which never push one out: one
///         per player, by serial, for being struck by them, fighting them, or seeing them kill someone. Kept with
///         the person for life; dropped when the player dies (death cleanses). A holder who sees the player again
///         is riled at once, and their temper does the rest: the bold fight, the meek run.
///     </para>
/// </summary>
public static partial class Walkers
{
    public const string DeedStruck = "struck";
    public const string DeedFought = "fought";
    public const string DeedMurder = "murder";

    // Who holds a lasting grudge on each player (their serial): people's ids.
    private static readonly Dictionary<uint, HashSet<string>> _grudgeHolders = [];
    private static readonly List<uint> _cleansed = [];
    private static int _nextNewcomer, _newcomersMade;

    // The self-test's: the next walker of this person's type is them; and who has known whom since.
    private static Person _forcedPerson;
    private static readonly HashSet<string> _knewAgain = [];
    private static string _forcedTest;

    private static bool IsNewcomer(string id) => id.Contains(".new", StringComparison.Ordinal);

    private static void AddPerson(Person p)
    {
        _people[p.Id] = p;

        if (!_peopleByType.TryGetValue(p.Type, out var list))
        {
            _peopleByType[p.Type] = list = [];
        }

        list.Add(p);
    }

    // After the people and their states are loaded: newcomers back in the pool, the dead pruned, grudges indexed.
    private static void LoadNewcomersAndGrudges()
    {
        _grudgeHolders.Clear();
        _nextNewcomer = 0;
        List<string> drop = null;

        foreach (var s in _personStates.Values)
        {
            if (IsNewcomer(s.Id))
            {
                if (int.TryParse(s.Id[(s.Id.LastIndexOf(".new", StringComparison.Ordinal) + 4)..], out var n) && n >= _nextNewcomer)
                {
                    _nextNewcomer = n + 1;
                }

                if (s.Dead || string.IsNullOrEmpty(s.Type) || string.IsNullOrEmpty(s.Name) || !Noteworthy(s))
                {
                    (drop ??= []).Add(s.Id);
                    continue;
                }

                if (!_people.ContainsKey(s.Id))
                {
                    AddPerson(new Person { Id = s.Id, Type = s.Type, Name = s.Name, Female = s.Female });
                }
            }

            // Their memories died with them (Captain, 2026-10-23); kept from before that ruling, they go now.
            if (s.Dead)
            {
                s.Memories = null;
                s.Grudges = null;
                continue;
            }

            foreach (var g in s.Grudges ?? [])
            {
                Hold(g.Serial, s.Id);
            }

            foreach (var serial in s.Regard?.Keys ?? (IEnumerable<uint>)[])
            {
                _regarded.Add(serial);
            }
        }

        foreach (var id in drop ?? [])
        {
            _personStates.Remove(id);
            _dead.Remove(id);
        }

        // Over the town's size (PeopleMax lowered, or a pool from before the cap): those who carry least go.
        var before = Living;
        MakeRoom(null);

        if (Living < before)
        {
            logger.Information("GTUO: {Count} newcomers made way, the town held at {Max} living people", before - Living, D.PeopleMax);
        }
    }

    private static bool Noteworthy(PersonState s) =>
        s.Memories is { Count: > 0 } || s.Grudges is { Count: > 0 } || s.Regard is { Count: > 0 } || s.Corpses is { Count: > 0 } || s.News is { Count: > 0 };

    // A new person of the type, in place of those dead or out: a name nobody living in the pool has.
    private static Person Newcomer(TownsfolkType type)
    {
        var female = Utility.RandomDouble() < type.FemaleChance;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var p in _people.Values)
        {
            if (!_dead.Contains(p.Id))
            {
                names.Add(p.Name);
            }
        }

        // Nor anyone the Chronicle still names, the dead above all: newcomers called Trent, Beauregard and Mahala were
        // walking about while the paper said they had been killed (local shard, 2026-10-28).
        foreach (var e in Entries())
        {
            foreach (var m in e.Members)
            {
                if (!string.IsNullOrEmpty(m.Name))
                {
                    names.Add(m.Name);
                }

                if (!string.IsNullOrEmpty(m.By))
                {
                    names.Add(m.By);
                }
            }
        }

        string name = null;

        for (var i = 0; i < 8 && (name == null || names.Contains(name)); i++)
        {
            name = NameList.RandomName(female ? "female" : "male");
        }

        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var person = new Person { Id = $"{type.Id}.new{_nextNewcomer++}", Type = type.Id, Name = name, Female = female };
        AddPerson(person);
        var s = StateOf(person.Id);
        s.Type = type.Id;
        s.Name = name;
        s.Female = female;
        _newcomersMade++;
        return person;
    }

    // Back from a walk with nothing to carry, a newcomer was only passing through: forgotten by the town. One with
    // something to carry stays, within the town's size (MakeRoom).
    private static void MaybeForgetNewcomer(Person p)
    {
        if (!IsNewcomer(p.Id))
        {
            return;
        }

        if (!_personStates.TryGetValue(p.Id, out var s) || !Noteworthy(s))
        {
            Forget(p.Id);
            return;
        }

        MakeRoom(p);
    }

    private static int Living => _people.Count - _dead.Count;

    // What a person carries, for who makes way (MakeRoom): a grudge far above all else, then memories (the important
    // twice over), the dead they saw, what they think of players, the news they heard.
    private static int Weight(string id)
    {
        if (!_personStates.TryGetValue(id, out var s))
        {
            return 0;
        }

        var memories = 0;

        foreach (var m in s.Memories ?? [])
        {
            memories += m.Important ? 2 : 1;
        }

        return (s.Grudges?.Count ?? 0) * 1000 + memories * 10 + (s.Corpses?.Count ?? 0) * 5 + (s.Regard?.Count ?? 0) * 3 +
               (s.News?.Count ?? 0);
    }

    /// <summary>
    ///     The town's size held at PeopleMax living people (Captain, 2026-10-30: "the population should be capped at 1000
    ///     so people kept due to seeing a riot should take the place of NPCs who have not"). Every newcomer who hears the
    ///     news carries something and was kept, and the dead stay dead, so the pool only grew: 763 to 1,091 in a night of
    ///     testing. Over the cap, the newcomer at home who carries least makes way for <paramref name="keep" />; if none
    ///     carries less, <paramref name="keep" /> is the one forgotten. The written people never make way: there are
    ///     fewer of them than the cap. Null: trim at load, keeping nobody in particular.
    /// </summary>
    private static void MakeRoom(Person keep)
    {
        if (D.PeopleMax <= 0)
        {
            return;
        }

        var keepWeight = keep != null ? Weight(keep.Id) : int.MaxValue;

        while (Living > D.PeopleMax)
        {
            string least = null;
            var leastWeight = int.MaxValue;
            var leastN = int.MaxValue;

            foreach (var p in _people.Values)
            {
                if (!IsNewcomer(p.Id) || p == keep || _out.Contains(p.Id) || _dead.Contains(p.Id))
                {
                    continue;
                }

                // The least weight, then the oldest newcomer: the one longest in town has had the most chances to matter.
                var weight = Weight(p.Id);
                var n = int.TryParse(p.Id[(p.Id.LastIndexOf(".new", StringComparison.Ordinal) + 4)..], out var v) ? v : 0;

                if (weight < leastWeight || weight == leastWeight && n < leastN)
                {
                    least = p.Id;
                    leastWeight = weight;
                    leastN = n;
                }
            }

            if (least == null || leastWeight > keepWeight)
            {
                if (keep != null)
                {
                    Forget(keep.Id);
                }

                return;
            }

            Forget(least);
        }
    }

    private static void Forget(string id)
    {
        if (_people.Remove(id, out var p) && _peopleByType.TryGetValue(p.Type, out var list))
        {
            list.Remove(p);
        }

        if (_personStates.Remove(id, out var s))
        {
            Unhold(id, s);
        }

        _dead.Remove(id);
        _peopleDirty = true;
    }

    // Killed: dead for good, and what they knew with them.
    private static void Died(Person p)
    {
        _out.Remove(p.Id);

        if (IsNewcomer(p.Id))
        {
            Forget(p.Id);
            return;
        }

        _dead.Add(p.Id);
        var s = StateOf(p.Id);
        Unhold(p.Id, s);
        s.Dead = true;
        s.Died = Core.Now;
        s.Memories = null;
        s.Grudges = null;
        _peopleDirty = true;
    }

    private static void Hold(uint serial, string id)
    {
        if (!_grudgeHolders.TryGetValue(serial, out var holders))
        {
            _grudgeHolders[serial] = holders = [];
        }

        holders.Add(id);
    }

    private static void Unhold(string id, PersonState s)
    {
        foreach (var g in s.Grudges ?? [])
        {
            if (_grudgeHolders.TryGetValue(g.Serial, out var holders) && holders.Remove(id) && holders.Count == 0)
            {
                _grudgeHolders.Remove(g.Serial);
            }
        }
    }

    private static int Rank(string deed) => deed switch
    {
        DeedMurder => 3,
        DeedStruck => 2,
        _ => 1
    };

    /// <summary>
    ///     A lasting grudge (Tempers.Hit, Tempers.Enlist, a murder seen): one per player, the worst deed kept, the
    ///     latest time. Only one of the pool's people holds one, and only against a living player.
    /// </summary>
    public static void Grudge(Mobile npc, Mobile culprit, string deed)
    {
        if (!D.GrudgesLast || culprit is not PlayerMobile { Deleted: false, Alive: true } pm || npc == null ||
            !_byNpc.TryGetValue(npc, out var w) || w.Person == null || Disguised(pm))
        {
            return;
        }

        var s = StateOf(w.Person.Id);
        s.Grudges ??= [];

        // A newcomer's who, should their state have been made afresh (a reload while they were out).
        if (IsNewcomer(w.Person.Id) && string.IsNullOrEmpty(s.Name))
        {
            s.Type = w.Person.Type;
            s.Name = w.Person.Name;
            s.Female = w.Person.Female;
        }
        var g = s.Grudges.Find(x => x.Serial == pm.Serial.Value);

        if (g == null)
        {
            s.Grudges.Add(g = new LastingGrudge { Serial = pm.Serial.Value, Deed = deed });
            Hold(pm.Serial.Value, w.Person.Id);
            CrowdEvent("grudge", npc, pm, deed);
            Trace.Note(npc, pm, "grudge", $"will hold it against {pm.Name} for life: {Deed(deed, pm.Name)}", journal: false);
        }
        else if (Rank(deed) > Rank(g.Deed))
        {
            g.Deed = deed;
        }

        Count(g, w, pm, deed);
        g.Name = pm.Name;
        g.When = Core.Now;
        _peopleDirty = true;
    }

    private static string Deed(string deed, string name) => deed switch
    {
        DeedMurder => $"saw {name} kill someone",
        DeedStruck => $"struck by {name}",
        _ => $"fought {name}"
    };

    /// <summary>For the prompt: the grudge this townsperson holds against <paramref name="pm" />, as a sentence.</summary>
    public static string GrudgeLine(Mobile npc, Mobile pm, Func<DateTime, string> ago)
    {
        if (pm == null || Disguised(pm) || !_byNpc.TryGetValue(npc, out var w) || w.Person == null ||
            !_personStates.TryGetValue(w.Person.Id, out var s) || s.Grudges == null)
        {
            return null;
        }

        var g = s.Grudges.Find(x => x.Serial == pm.Serial.Value);

        if (g == null)
        {
            return null;
        }

        var what = g.Deed switch
        {
            DeedMurder => "whom you saw kill someone",
            DeedStruck => "who struck you",
            _ => "whom you fought"
        };

        return $"You hold a grudge against {pm.Name}, {what} ({ago(g.When)}), and you have not forgiven it.";
    }

    /// <summary>[GtuoTemper: the lasting grudges a townsperson holds, or null.</summary>
    public static string LastingGrudgesText(Mobile npc)
    {
        if (!_byNpc.TryGetValue(npc, out var w) || w.Person == null ||
            !_personStates.TryGetValue(w.Person.Id, out var s) || s.Grudges is not { Count: > 0 })
        {
            return null;
        }

        var list = new List<string>();

        foreach (var g in s.Grudges)
        {
            list.Add($"{g.Name} ({g.Deed}, {g.When:yyyy-MM-dd HH:mm})");
        }

        return string.Join(", ", list);
    }

    // ~~MurderSeen~~ (a murder's witnesses holding it against the murderer) is part of the death's verdict since
    // 2026-10-28 (Deaths.cs): it judged murder and its witnesses by rules of its own, and only for a fight's first.

    // Once a second: a player who has died is forgiven by everyone; a holder who sees their culprit knows them.
    private static void Grudges(long now)
    {
        if (_grudgeHolders.Count == 0)
        {
            return;
        }

        // Online or not: a body killed after its player logged out is as dead (the tuning's runs end that way).
        foreach (var serial in _grudgeHolders.Keys)
        {
            if (World.FindMobile((Serial)serial) is not PlayerMobile { Deleted: false } pm || !pm.Alive)
            {
                _cleansed.Add(serial);
            }
        }

        foreach (var serial in _cleansed)
        {
            Cleanse(serial);
        }

        _cleansed.Clear();

        if (!D.GrudgesLast || !D.TempersEnabled)
        {
            return;
        }

        foreach (var pm in _players)
        {
            if (!pm.Alive || pm.Hidden || Disguised(pm) || !_grudgeHolders.TryGetValue(pm.Serial.Value, out var holders))
            {
                continue;
            }

            foreach (var w in _walkers)
            {
                if (w.Person == null || now - w.NextRecognize < 0 || !holders.Contains(w.Person.Id) || !w.Npc.Alive ||
                    !w.Npc.InRange(pm, D.TemperSeeTiles) || !w.Npc.InLOS(pm))
                {
                    continue;
                }

                w.NextRecognize = now + Math.Max(1, D.GrudgeRecognizeSeconds) * 1000L;
                var g = _personStates[w.Person.Id].Grudges?.Find(x => x.Serial == pm.Serial.Value);

                // Paid down far enough (Influence.cs), it no longer riles them on sight.
                if (g != null && !Riles(g))
                {
                    continue;
                }

                Tempers.Recognize(w.Npc, pm, g != null ? Deed(g.Deed, pm.Name) : "an old grudge");

                if (_forcedTest != null && w.Person.Id == _forcedTest)
                {
                    _knewAgain.Add(w.Person.Id);
                }
            }
        }
    }

    // Death cleanses (Captain, 2026-10-23): every lasting grudge on the player dropped.
    private static void Cleanse(uint serial)
    {
        if (!_grudgeHolders.Remove(serial, out var holders))
        {
            return;
        }

        foreach (var id in holders)
        {
            if (_personStates.TryGetValue(id, out var s) && s.Grudges != null)
            {
                s.Grudges.RemoveAll(g => g.Serial == serial);
            }
        }

        _peopleDirty = true;
        logger.Information("GTUO: player 0x{Serial:X} died: {Count} lasting grudges on them dropped", serial, holders.Count);
    }

    /// <summary>
    ///     GTUO/selftest-grudge.txt, with a load-test player ("Bot ...") in a crowd: the walker nearest them holds a
    ///     grudge for being struck, goes home, comes back as themself 5 tiles off and knows the bot (fights or runs);
    ///     the bot's death (Cleanse) forgives; a blank newcomer is forgotten on going home, one with a grudge kept.
    /// </summary>
    public static void SelfTestGrudge()
    {
        PlayerMobile bot = null;

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false, Alive: true } pm && pm.Name?.StartsWith("Bot ") == true)
            {
                bot = pm;
                break;
            }
        }

        Walker first = null;

        foreach (var w in _walkers)
        {
            if (bot != null && w.Person != null && w.Npc.Alive && w.Npc.InRange(bot, 16) &&
                (first == null || w.Npc.GetDistanceToSqrt(bot) < first.Npc.GetDistanceToSqrt(bot)))
            {
                first = w;
            }
        }

        if (first == null)
        {
            logger.Information("GTUO: selftest grudge: no load-test player with one of the people near");
            return;
        }

        var person = first.Person;
        var serial = bot.Serial.Value;
        Grudge(first.Npc, bot, DeedStruck);
        var held = _grudgeHolders.TryGetValue(serial, out var h) && h.Contains(person.Id);
        Retire(first);
        var kept = _people.ContainsKey(person.Id) && _personStates[person.Id].Grudges?.Exists(g => g.Serial == serial) == true;

        _forcedPerson = person;
        _forcedTest = person.Id;
        _knewAgain.Clear();
        var again = Spawn(bot, Core.TickCount);
        _forcedPerson = null;
        var same = again?.Person == person;

        if (again != null)
        {
            var spot = new Point3D(bot.X + 5, bot.Y, bot.Map.GetAverageZ(bot.X + 5, bot.Y));
            again.Npc.MoveToWorld(spot, bot.Map);
            again.NextRecognize = 0;
        }

        // A newcomer with nothing to carry is forgotten going home; with a grudge, kept.
        var type = Config.Types.Find(t => t.Id == person.Type);
        var blank = type != null ? Newcomer(type) : null;
        var blankForgotten = false;

        if (blank != null)
        {
            MaybeForgetNewcomer(blank);
            blankForgotten = !_people.ContainsKey(blank.Id) && !_personStates.ContainsKey(blank.Id);
        }

        logger.Information(
            "GTUO: selftest grudge: {Name} ({Id}) struck by {Bot}: held {Held}, kept going home {Kept}, back as themself {Same}; " +
            "a blank newcomer forgotten {Blank}",
            person.Name, person.Id, bot.Name, held, kept, same, blankForgotten
        );

        Timer.StartTimer(TimeSpan.FromSeconds(4), () =>
        {
            var knew = _knewAgain.Contains(person.Id);
            _forcedTest = null;
            Cleanse(serial);
            var forgiven = !_grudgeHolders.ContainsKey(serial) &&
                           _personStates.TryGetValue(person.Id, out var s) && s.Grudges?.Exists(g => g.Serial == serial) != true;

            logger.Information(
                "GTUO: selftest grudge {Result}: knew the bot again {Knew} ({What}); forgiven at the bot's death {Forgiven}",
                held && kept && same && knew && forgiven && blankForgotten ? "PASSED" : "FAILED", knew,
                again == null ? "not made" : again.Npc.Deleted ? "gone" : Tempers.Engaged(again.Npc) ? "fighting" : Talkers.Fleeing(again.Npc) ? "running" : "standing",
                forgiven
            );

            if (again != null && !again.Npc.Deleted && _walkers.Contains(again))
            {
                Retire(again);
            }
        });
    }
}

/// <summary>A grudge kept for life (People.cs): against whom (a player's serial, and their name then), for what, when.</summary>
public sealed class LastingGrudge
{
    public uint Serial { get; set; }
    public string Name { get; set; }
    public string Deed { get; set; }
    public DateTime When { get; set; }

    /// <summary>What it is made of (Influence.cs): blows (and of them, those likely an accident), fights, murders seen.</summary>
    public int Struck { get; set; }
    public int Accidental { get; set; }
    public int Fought { get; set; }
    public int Murders { get; set; }

    /// <summary>Debt paid off in gold, in points (Influence.cs: 10 gp a point).</summary>
    public int Paid { get; set; }
}
