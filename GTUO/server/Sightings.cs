using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     What townsfolk see that they keep, and what they do about monsters at a player's heel (Captain, 2026-10-27).
///     <para>
///         <b>The dead.</b> Each of the pool's people keeps the names of the last CorpsesRemembered (10) dead they saw
///         fall, townsfolk and players, apart from their memories, so a riot's blows don't push them out ("I think NPCs
///         should remember the names of the last 10 corpses they saw"). The model is told them.
///     </para>
///     <para>
///         <b>Followers.</b> A player's tamed or summoned creature, on a scale of menace (Menace: a cow near 0, a dragon
///         or daemon 1). A summoned horror in town is a hostile act; a tamed beast is innocent until it harms someone.
///         Who knows whose it is (saw it called up, saw it at heel, heard it cried) holds what it does against its
///         master; the rest see only a monster. The reactions are deterministic; the model judges the notable moments,
///         in character (Judge). Captain, 2026-10-27: "a scale of follower fear vs delight with triggers along the
///         scale for running or attacking, and remembering when some guy summons a damn monster in the middle of town,
///         or remembering that looney mage who likes to summon cows and have them fight each other".
///     </para>
/// </summary>
public static partial class Walkers
{
    // ------------------------------------------------------------------ the dead

    /// <summary>
    ///     A death in sight of the pool's people: each who sees the body keeps the name. A townsperson is deleted by the
    ///     time the town looks, so its corpse is where it fell.
    /// </summary>
    private static void DeadSeen(string name, Mobile body, List<Walker> seen = null)
    {
        IEntity at = body is { Deleted: false } ? body : body?.Corpse is { Deleted: false } corpse ? corpse : null;

        if (string.IsNullOrEmpty(name) || at?.Map == null || at.Map == Map.Internal || D.CorpsesRemembered <= 0)
        {
            return;
        }

        var p = at.Location;

        // A townsperson's death brings its witnesses from its verdict (Deaths.cs), found by this same rule.
        foreach (var w in seen ?? _walkers)
        {
            if (seen == null && (w.Person == null || w.Npc == body || !w.Npc.Alive || w.Npc.Map != at.Map ||
                    !w.Npc.InRange(p, D.WitnessTiles) || !w.Npc.InLOS(new Point3D(p.X, p.Y, p.Z + 8))))
            {
                continue;
            }

            var s = StateOf(w.Person.Id);
            s.Corpses ??= [];
            s.Corpses.RemoveAll(c => string.Equals(c.Name, name, StringComparison.OrdinalIgnoreCase));
            s.Corpses.Add(new SeenDead { Name = name, When = Core.Now });

            if (s.Corpses.Count > D.CorpsesRemembered)
            {
                s.Corpses.RemoveRange(0, s.Corpses.Count - D.CorpsesRemembered);
            }

            _peopleDirty = true;
        }
    }

    /// <summary>
    ///     For a talk request's situation: the dead they have seen, newest first. A player among them who is alive again has
    ///     been raised, and the townsperson knows it (Captain, 2026-10-30: "player death and resurrection is a normal part
    ///     of life", remembered "to the degree that memory normally supports"): told so, and, if it is the one speaking to
    ///     them, told that it is no wonder. Without it a townsperson who saw Bruno fall told him to his face that he was dead
    ///     (tuning/OBSERVE.md 3.3).
    /// </summary>
    public static string DeadLine(Mobile npc, Mobile speaker = null)
    {
        if (!_byNpc.TryGetValue(npc, out var w) || w.Person == null || !_personStates.TryGetValue(w.Person.Id, out var s) ||
            s.Corpses is not { Count: > 0 })
        {
            return null;
        }

        var names = new List<string>();
        string raisedSpeaker = null;

        for (var i = s.Corpses.Count - 1; i >= 0; i--)
        {
            var c = s.Corpses[i];
            var raised = RaisedPlayer(c.Name);
            names.Add($"{c.Name} ({Talkers.Ago(c.When)}{(raised != null ? ", and since raised from the dead" : "")})");

            if (raised != null && raised == speaker)
            {
                raisedSpeaker = Talkers.Ago(c.When);
            }
        }

        var line = $"The dead you have seen fall lately: {string.Join(", ", names)}.";

        return raisedSpeaker == null
            ? line
            : $"{line} {speaker.Name}, whom you saw fall {raisedSpeaker}, stands before you alive: raised, as the dead are in " +
              "Britannia by healers and shrines. You remember the death and how it came, and it is no wonder to you that " +
              $"{speaker.Name} lives again.";
    }

    // A player of that name online and alive: one seen to fall who has been raised since.
    private static PlayerMobile RaisedPlayer(string name)
    {
        foreach (var m in _players)
        {
            if (m is PlayerMobile { Alive: true, Deleted: false } pm && string.Equals(pm.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return pm;
            }
        }

        return null;
    }

    // "cows", "wolves", "daemons": a beast's kind, for a story's headline.
    private static string Plural(string kind) =>
        kind.EndsWith("f", StringComparison.Ordinal) ? kind[..^1] + "ves"
        : kind.EndsWith("s", StringComparison.Ordinal) || kind.EndsWith("x", StringComparison.Ordinal) ? kind + "es"
        : kind.EndsWith("y", StringComparison.Ordinal) && kind.Length > 1 && !"aeiou".Contains(kind[^2]) ? kind[..^1] + "ies"
        : kind + "s";

    // ------------------------------------------------------------------ deaths for the Chronicle

    // A townsperson's death, by its verdict (Deaths.cs): a player's murder, else a killing in the street; seen by the
    // verdict's witnesses, the same who hold a murder against its murderer.
    private static void ChronicleDeath(Mobile victim, DeathVerdict verdict)
    {
        if (verdict.Body is not { } at)
        {
            return;
        }

        var place = PlaceNear(at.Location, 8) is { } near ? " " + near : "";

        if (verdict.Murderer is { } pm)
        {
            Chronicle("murder", $"{pm.Name} murdered {victim.Name}{place}.", pm, 2, -D.ChronicleMurderRegard, at, false, victim.Name, null, pm,
                verdict.Witnesses);
        }
        else
        {
            var killer = verdict.Killer;
            var by = killer == null ? "" : $" by {(MasterOf(killer) is { } m ? $"{m.Name}'s {Bare(KindOf(killer))}" : killer.Name)}";
            Chronicle("killed", $"{victim.Name} was killed{by} in the street{place}.", null, 1, 0, at, false, victim.Name, null, killer,
                verdict.Witnesses);
        }
    }

    // A player struck down in town: the ruler's fall is significant.
    private static void ChroniclePlayerDeath(PlayerMobile pm)
    {
        var place = PlaceNear(pm.Location, 8) is { } near ? " " + near : "";
        var by = pm.LastKiller is { Deleted: false } k && k != pm ? $" by {(MasterOf(k) is { } m ? $"{m.Name}'s {Bare(KindOf(k))}" : k.Name)}" : "";
        var ruler = Thrones.IsRuler(pm);
        Chronicle("death", ruler
                ? $"{(pm.Female ? "Lady" : "Lord")} {pm.Name}, ruler of Britain, was struck down{by} in the street{place}."
                : $"{pm.Name} was struck down{by} in the street{place}.",
            // Named bare in a story, ruler or not: "Lord Bruno" and "Bruno" were two men to the editor ("A battle near the
            // bank: Bruno and Lord Bruno struck down", 2026-10-28). The single event's line keeps the title.
            pm, ruler ? 2 : 1, 0, pm, subject: pm.Name,
            by: pm.LastKiller is { Deleted: false } lk && lk != pm ? lk : null);
    }

    // ------------------------------------------------------------------ ghosts

    // When each townsperson may next take note of each ghost (a memory, perhaps a remark): by (npc, ghost).
    private static readonly Dictionary<(Serial, Serial), long> _ghostNoted = [];

    private static readonly string[] GhostStrangerRemarks =
        ["Another lost soul.", "Someone fetch a healer for that one.", "Poor wretch.", "A ghost. Mind it, it won't harm you."];

    /// <summary>
    ///     A player's ghost the townsperson can see as a player would (Mobile.CanSee: the living see only one manifest,
    ///     in war mode). Captain, 2026-10-27: "NPCs should be able to see any ghosts that a player can see, and react
    ///     well - not a total panic every time of course ... they understand what they are and who they are if they're
    ///     already known, if not known, they'll remember seeing a ghost by that name if asked later".
    /// </summary>
    public static bool SeesGhost(Mobile npc, Mobile ghost) =>
        ghost is PlayerMobile { Alive: false, Deleted: false } && npc.Alive && npc.Map == ghost.Map && npc.CanSee(ghost) &&
        npc.InRange(ghost, D.TemperSeeTiles) && npc.InLOS(ghost);

    // Once a second (Heat's tick): ghosts in sight of the town are noted, once in GhostNoteMinutes by each who sees them.
    private static void GhostSightings(long now)
    {
        if (D.GhostNoteMinutes <= 0)
        {
            return;
        }

        foreach (var ns in Network.NetState.Instances)
        {
            if (ns.Mobile is not PlayerMobile { Alive: false, Deleted: false } ghost || ghost.Map != Map.Felucca || ghost.Hidden ||
                !Routes.Bounds.Contains(ghost.Location))
            {
                continue;
            }

            foreach (var w in _walkers)
            {
                if (!SeesGhost(w.Npc, ghost))
                {
                    continue;
                }

                var key = (w.Npc.Serial, ghost.Serial);

                if (_ghostNoted.TryGetValue(key, out var next) && now - next < 0)
                {
                    continue;
                }

                _ghostNoted[key] = now + D.GhostNoteMinutes * 60000L;

                if (_ghostNoted.Count > 4000)
                {
                    _ghostNoted.Clear();
                }

                Talkers.Remember(w.Npc, $"{ghost.Name}'s ghost drifted past you, pale and moaning.", false, true);

                if (Utility.RandomDouble() < D.GhostRemarkChance)
                {
                    Talkers.Shout(w.Npc, GhostRemark(w, ghost));
                }
            }
        }
    }

    private static string GhostRemark(Walker w, PlayerMobile ghost)
    {
        if (Thrones.IsRuler(ghost))
        {
            return $"The ghost of {(ghost.Female ? "Lady" : "Lord")} {ghost.Name}!";
        }

        var s = w.Person != null && _personStates.TryGetValue(w.Person.Id, out var st) ? st : null;

        if (s?.Grudges?.Exists(g => g.Serial == ghost.Serial.Value) == true)
        {
            return $"Hah. Serves you right, {ghost.Name}.";
        }

        var known = s?.Regard?.ContainsKey(ghost.Serial.Value) == true ||
                    s?.Memories?.Exists(m => m.Text?.Contains(ghost.Name, StringComparison.OrdinalIgnoreCase) == true) == true;

        return known
            ? $"Is that {ghost.Name}'s ghost?"
            : GhostStrangerRemarks[Utility.Random(GhostStrangerRemarks.Length)];
    }

    /// <summary>For a talk request's situation, when the one before them is a ghost.</summary>
    public static string GhostLine(Mobile pm) =>
        pm is PlayerMobile { Alive: false }
            ? $"{pm.Name} is dead: the one before you is a ghost. Ghosts are a common enough sight in Britannia; the living " +
              "can't make out their words, only a moaning, and a healer can raise them. It is no cause for panic."
            : null;

    // ------------------------------------------------------------------ followers

    // What the town makes of each follower it has seen, by the follower's serial.
    private sealed class FollowerSeen
    {
        public long FirstSeen;
        public readonly HashSet<Serial> Known = [];         // townsfolk who know whose it is
        public readonly Dictionary<Serial, long> Next = []; // when each may next react to it
        public readonly HashSet<Serial> Noted = [];         // townsfolk who keep a memory of it
        public long GuiltyUntil;
        public Serial Victim;
        public bool Reported;                               // the summoning raised its master's wanted level
        public long NextJudged;
        public long NextHarmJudged;
    }

    private static readonly Dictionary<Serial, FollowerSeen> _followers = [];
    private static readonly List<Serial> _followersGone = [];

    private static readonly string[] HorrorCries = ["A monster!", "Monster in the street!", "Run for your lives!", "What foul thing is that?"];
    private static readonly string[] AdmireRemarks = ["What a beast!", "Would you look at that.", "Keep it on a short leash, friend.", "Magnificent... from over here."];
    private static readonly string[] PrankCries = ["Get that thing off me!", "Madman!", "Call off your beast, you loon!", "Shoo! Shoo!"];

    /// <summary>The player a follower answers to, tamed or summoned; null for anything else.</summary>
    public static PlayerMobile MasterOf(Mobile m) =>
        m is BaseCreature { Deleted: false } bc && (bc.Controlled || bc.Summoned) ? (bc.ControlMaster ?? bc.SummonMaster) as PlayerMobile : null;

    /// <summary>
    ///     How dangerous a follower looks, 0 (a cow) to 1 (a dragon, a daemon): its hit points against FollowerMenaceHits,
    ///     an animal's body counting FollowerAnimalMenace of a monster's.
    /// </summary>
    public static double Menace(Mobile m)
    {
        if (m is not BaseCreature bc)
        {
            return 0;
        }

        if (D.FollowerMenaceOf?.TryGetValue(bc.GetType().Name, out var set) == true)
        {
            return Math.Clamp(set, 0, 1);
        }

        var size = Math.Clamp(bc.HitsMax / (double)Math.Max(1, D.FollowerMenaceHits), 0, 1);
        var kind = bc.Body.IsMonster ? 1.0 : bc.Body.IsAnimal ? D.FollowerAnimalMenace : 0.6;
        return Math.Clamp(size * kind, 0, 1);
    }

    // A summoned horror: in town, a hostile act by being there (Captain: "summoning a daemon in town is an inherently
    // hostile act, but dragons are innocent until guilty").
    private static bool Horror(BaseCreature f) => f.Summoned && Menace(f) >= D.FollowerHostileMenace;

    // The kind, not a name its master gave it: "a daemon", "an air elemental", "a cow".
    internal static string KindOf(Mobile m)
    {
        var t = m.GetType().Name;

        if (t.StartsWith("Summoned", StringComparison.Ordinal) && t.Length > 8)
        {
            t = t[8..];
        }

        var words = Regex.Replace(t, "(?<=[a-z])(?=[A-Z])", " ").ToLowerInvariant();
        return ("aeiou".Contains(words[0]) ? "an " : "a ") + words;
    }

    private static string Bare(string kind) => kind.StartsWith("an ", StringComparison.Ordinal) ? kind[3..] : kind[2..];

    private static string Cap(string s) => string.IsNullOrEmpty(s) ? s : char.ToUpperInvariant(s[0]) + s[1..];

    private static string His(Mobile m) => m.Female ? "her" : "his";

    // Once a second (Heat's tick): the followers of players in town, in the sight of townsfolk.
    private static void CompanionSightings(long now)
    {
        if (!D.CompanionsEnabled || !D.TempersEnabled)
        {
            return;
        }

        foreach (var p in _players)
        {
            if (p is not PlayerMobile { AllFollowers: { Count: > 0 } followers } master)
            {
                continue;
            }

            foreach (var m in followers)
            {
                // A ridden mount is on the internal map: it isn't in the street.
                if (m is not BaseCreature { Deleted: false, Alive: true, Hidden: false } f || f.Map != master.Map ||
                    !Routes.Bounds.Contains(f.Location))
                {
                    continue;
                }

                if (!_followers.TryGetValue(f.Serial, out var seen))
                {
                    _followers[f.Serial] = seen = new FollowerSeen { FirstSeen = now };
                }

                FollowerSeenBy(master, f, seen, now);
            }
        }

        _followersGone.Clear();

        foreach (var serial in _followers.Keys)
        {
            if (MasterOf(World.FindMobile(serial)) == null)
            {
                _followersGone.Add(serial);
            }
        }

        foreach (var serial in _followersGone)
        {
            _followers.Remove(serial);
        }
    }

    // What each townsperson in sight does about one follower: deterministic, on a scale of fear against delight. A
    // horror, or a beast that has harmed someone, is fought (the bold) or fled (by its fear); an innocent one is kept
    // clear of by those it frightens and admired by the rest; a cow at heel is beneath notice until it does something.
    private static void FollowerSeenBy(PlayerMobile master, BaseCreature f, FollowerSeen seen, long now)
    {
        var menace = Menace(f);
        var guilty = now - seen.GuiltyUntil < 0;
        var horror = Horror(f);
        var hostile = guilty || horror;
        var fresh = now - seen.FirstSeen < D.FollowerSummonSeenMs;

        if (!hostile && menace < D.FollowerNoticeMenace)
        {
            return;
        }

        foreach (var w in _walkers)
        {
            if (!w.Npc.Alive || !w.Npc.InRange(f, D.TemperSeeTiles) || !w.Npc.InLOS(f) || Tempers.Engaged(w.Npc) ||
                Talkers.Fleeing(w.Npc) || seen.Next.TryGetValue(w.Npc.Serial, out var next) && now - next < 0)
            {
                continue;
            }

            seen.Next[w.Npc.Serial] = now + Math.Max(1, D.GrudgeRecognizeSeconds) * 1000L;

            // Whose it is: seen called up beside its master, or a tamed beast at its master's heel; else only if told
            // (a cry of "that's Bruno's daemon!", and later the Chronicle). A daemon standing in the street is just a
            // monster to the rest.
            var seesMaster = w.Npc.InRange(master, D.TemperSeeTiles) && w.Npc.InLOS(master);

            if (seesMaster && (f.Summoned ? fresh : f.InRange(master, 4)))
            {
                seen.Known.Add(w.Npc.Serial);
            }

            var knows = seen.Known.Contains(w.Npc.Serial);
            FollowerNoted(w, master, f, seen, menace, knows, horror, now);

            var bold = Tempers.Boldness(w.Npc) / Math.Max(0.01, D.FightBoldMean);
            var fear = Math.Clamp(menace / Math.Max(0.2, bold), 0, 1);

            if (hostile)
            {
                if (Utility.RandomDouble() < 0.3)
                {
                    if (knows && Utility.RandomBool())
                    {
                        Talkers.Shout(w.Npc, $"That's {master.Name}'s {Bare(KindOf(f))}!");
                        Told(seen, w.Npc);
                    }
                    else
                    {
                        Talkers.Shout(w.Npc, menace < D.FollowerNoticeMenace
                            ? PrankCries[Utility.Random(PrankCries.Length)]
                            : HorrorCries[Utility.Random(HorrorCries.Length)]);
                    }
                }

                var cap = f.Summoned ? D.CompanionSummonedCap : D.CompanionTamedCap;
                var odds = (f.Summoned ? D.CompanionSummonedAttack : D.CompanionTamedAttack) * bold * (1 - 0.5 * fear) +
                           (guilty && menace < D.FollowerNoticeMenace ? D.FollowerSwatOdds : 0);

                if (Tempers.FightingAgainst(f) < cap && Utility.RandomDouble() < Math.Clamp(odds, 0, 0.95) &&
                    Tempers.Enlist(w.Npc, f, "monster"))
                {
                    Trace.Note(w.Npc, master, "follower",
                        $"goes for {master.Name}'s {Bare(KindOf(f))} (menace {menace:0.00}, {(knows ? "knows whose" : "a monster to them")})");
                }
                else if (Utility.RandomDouble() < fear)
                {
                    Talkers.Flee(w.Npc, f);
                }
            }
            else if (fear > D.FollowerWaryFear && Utility.RandomDouble() < fear - D.FollowerWaryFear)
            {
                Talkers.Flee(w.Npc, f);
                Trace.Note(w.Npc, master, "follower", $"keeps clear of {master.Name}'s {Bare(KindOf(f))} (fear {fear:0.00})", journal: false);
            }
            else if (Utility.RandomDouble() < D.FollowerRemarkChance)
            {
                Talkers.Shout(w.Npc, AdmireRemarks[Utility.Random(AdmireRemarks.Length)]);
            }
        }
    }

    // A cry naming the master: who hears it knows whose the beast is.
    private static void Told(FollowerSeen seen, Mobile crier)
    {
        foreach (var w in _walkers)
        {
            if (w.Npc.Alive && w.Npc.Map == crier.Map && w.Npc.InRange(crier, D.FollowerToldTiles))
            {
                seen.Known.Add(w.Npc.Serial);
            }
        }
    }

    // A follower kept in memory, once by each who sees it: a summoning (a hostile act, held against its master by who
    // knows: regard, and once the wanted level), a tamed beast paraded, or a monster nobody owns to them.
    private static void FollowerNoted(Walker w, PlayerMobile master, BaseCreature f, FollowerSeen seen, double menace, bool knows,
        bool horror, long now)
    {
        if (!seen.Noted.Add(w.Npc.Serial))
        {
            return;
        }

        var kind = KindOf(f);
        var place = PlaceNear(f.Location, 8) is { } near ? " " + near : "";

        if (!knows)
        {
            Talkers.Remember(w.Npc, $"You saw {kind} in the street{place}, and no one with it.", horror, true);
            return;
        }

        if (!f.Summoned)
        {
            Talkers.Remember(w.Npc, $"{master.Name} walked {kind} through the street{place}, tamed and at {His(master)} heel.", false, true);

            if (menace >= D.FollowerJudgeMenace)
            {
                Judge(master, seen, $"{master.Name} walks by with {kind}, tamed and at {His(master)} heel", now);
            }

            return;
        }

        Talkers.Remember(w.Npc, $"{master.Name} summoned {kind} by sorcery in the middle of the street{place}.", horror, true);

        if (!horror)
        {
            return;
        }

        if (w.Person != null)
        {
            AdjustRegard(w.Person.Id, master, -D.FollowerSummonRegard);
        }

        if (!seen.Reported)
        {
            seen.Reported = true;
            Raise(master, D.HeatPunch, "summoned");
            Chronicle("horror", $"{master.Name} summoned {kind} by sorcery in the middle of the street{place}.", master, 2,
                -D.ChronicleHorrorRegard, f, subject: kind);
        }

        Judge(master, seen, $"{master.Name} has just summoned {kind} by sorcery in the middle of the street, near you", now);
    }

    /// <summary>
    ///     A follower's blow (Talkers.OnAggression): when it started it, it is about its master's business, and who sees
    ///     both knows it ("if I direct a dragon to attack NPCs witnesses should understand that's happening"). A
    ///     dangerous beast's attack on a townsperson is its master's blow (wanted level, a grudge); a cow's a loon's
    ///     prank (a memory, a little regard).
    /// </summary>
    public static void FollowerHarm(Mobile aggressor, Mobile victim, bool defending)
    {
        if (!D.CompanionsEnabled || defending || victim == null || MasterOf(aggressor) is not { } master || victim == master ||
            aggressor.Map != Map.Felucca || !Routes.Bounds.Contains(aggressor.Location))
        {
            return;
        }

        var now = Core.TickCount;

        if (!_followers.TryGetValue(aggressor.Serial, out var seen))
        {
            _followers[aggressor.Serial] = seen = new FollowerSeen { FirstSeen = now };
        }

        var going = now - seen.GuiltyUntil < 0 && seen.Victim == victim.Serial;
        seen.GuiltyUntil = now + D.FollowerGuiltySeconds * 1000L;

        // The same fight going on: one deed, not one a blow.
        if (going)
        {
            return;
        }

        seen.Victim = victim.Serial;
        var menace = Menace(aggressor);
        var kind = Bare(KindOf(aggressor));
        var place = PlaceNear(aggressor.Location, 8) is { } near ? " " + near : "";
        var townsfolk = _byNpc.ContainsKey(victim);
        var victimMaster = MasterOf(victim);
        var whom = victimMaster == master ? $"{His(master)} own {Bare(KindOf(victim))}"
            : victimMaster != null ? $"{victimMaster.Name}'s {Bare(KindOf(victim))}"
            : victim is BaseCreature && !townsfolk ? KindOf(victim)
            : victim.Name;
        var dangerous = menace >= D.FollowerNoticeMenace;

        foreach (var w in _walkers)
        {
            if (!w.Npc.Alive || !w.Npc.InRange(aggressor, D.WitnessTiles) || !w.Npc.InLOS(aggressor))
            {
                continue;
            }

            if (w.Npc.InRange(master, D.TemperSeeTiles) && w.Npc.InLOS(master))
            {
                seen.Known.Add(w.Npc.Serial);
            }

            var knows = seen.Known.Contains(w.Npc.Serial);

            Talkers.Remember(w.Npc, w.Npc == victim
                    ? knows ? $"{master.Name} set {His(master)} {kind} on you{place}." : $"A {kind} attacked you{place}."
                    : knows ? $"{master.Name} set {His(master)} {kind} on {whom}{place}." : $"A {kind} attacked {whom}{place}.",
                dangerous && townsfolk, true);

            if (knows && townsfolk && w.Person != null)
            {
                AdjustRegard(w.Person.Id, master, -(int)Math.Round(D.FollowerHarmRegard * (0.2 + menace)));
            }
        }

        if (townsfolk && dangerous && victim is { Criminal: false })
        {
            Raise(master, D.HeatAssault, "beast");
            Grudge(victim, master, DeedStruck);
        }

        // The paper has it: a beast set on someone, or a loon's cow on another.
        Chronicle(dangerous ? "beast" : "prank", $"{master.Name} set {His(master)} {kind} on {whom}{place}.", master, 1,
            dangerous ? -D.ChronicleBeastRegard : -1, aggressor, subject: whom, detail: $"{His(master)} {Plural(kind)}");

        Judge(master, seen, $"{master.Name}'s {kind} has just attacked {whom}, at {master.Name}'s command", now, true);
    }

    // The last blow of each player's followers, by (master, victim): its master's echo of it follows at once.
    private static readonly Dictionary<(Serial, Serial), long> _petBlows = [];

    /// <summary>Whether a player's aggression is the echo of a follower's blow on the same victim just now.</summary>
    public static bool PetEcho(Mobile aggressor, Mobile victim)
    {
        if (victim == null)
        {
            return false;
        }

        if (MasterOf(aggressor) is { } master)
        {
            if (_petBlows.Count > 2000)
            {
                _petBlows.Clear();
            }

            _petBlows[(master.Serial, victim.Serial)] = Core.TickCount;
            return false;
        }

        return aggressor is PlayerMobile && _petBlows.TryGetValue((aggressor.Serial, victim.Serial), out var at) &&
               Core.TickCount - at < 1500;
    }

    /// <summary>
    ///     Who answers for a death: a follower's master, when it started the fight or is a summoned horror (brought into
    ///     town to do harm); else the killer. A daemon killed seven townsfolk in the market and none of it was counted
    ///     against its master (the beasts playtest, 2026-10-27).
    /// </summary>
    public static Mobile Responsible(Mobile killer, Mobile victim) =>
        MasterOf(killer) is { } master && (Started(killer, victim) || Horror((BaseCreature)killer)) ? master : killer;

    // The model's part: the nearest free townsperson who knows whose beast it is says what they make of it, to its
    // master, in character and with all they remember (Captain: "if we can have the LLM judge these occurrences,
    // framed within their personality and memories, we create a more believable world"). Their mood moves regard, and
    // what they say may be kept as a memory. One in FollowerJudgeSeconds for a follower.
    private static void Judge(PlayerMobile master, FollowerSeen seen, string deed, long now, bool harm = false)
    {
        // A harm isn't kept waiting by the judgment of a parade or summoning just before it.
        if (now - (harm ? seen.NextHarmJudged : seen.NextJudged) < 0)
        {
            return;
        }

        Walker best = null;
        var bestDistance = double.MaxValue;

        foreach (var w in _walkers)
        {
            if (!seen.Known.Contains(w.Npc.Serial) || !w.Npc.Alive || Tempers.Engaged(w.Npc) || Talkers.Busy(w.Npc) ||
                !w.Npc.InRange(master, D.FollowerJudgeTiles) || !w.Npc.InLOS(master))
            {
                continue;
            }

            var d = w.Npc.GetDistanceToSqrt(master);

            if (d < bestDistance)
            {
                best = w;
                bestDistance = d;
            }
        }

        if (best == null)
        {
            return;
        }

        if (harm)
        {
            seen.NextHarmJudged = now + D.FollowerHarmJudgeSeconds * 1000L;
        }

        seen.NextJudged = now + D.FollowerJudgeSeconds * 1000L;
        Talkers.Witness(best.Npc, master, deed);
    }

    /// <summary>For a talk request's situation: a follower of the speaker's in sight, as this townsperson sees it.</summary>
    public static string CompanionLine(Mobile npc, Mobile pm)
    {
        if (pm is not PlayerMobile { AllFollowers: { Count: > 0 } followers } master)
        {
            return null;
        }

        var now = Core.TickCount;

        foreach (var m in followers)
        {
            if (m is not BaseCreature { Deleted: false, Alive: true } f || f.Map != npc.Map || !npc.InRange(f, D.TemperSeeTiles) ||
                !npc.InLOS(f))
            {
                continue;
            }

            _followers.TryGetValue(f.Serial, out var seen);
            var menace = Menace(f);
            var guilty = seen != null && now - seen.GuiltyUntil < 0;

            if (menace < D.FollowerNoticeMenace && !guilty)
            {
                continue;
            }

            var knows = seen?.Known.Contains(npc.Serial) == true || !f.Summoned && f.InRange(master, 4);
            var kind = KindOf(f);
            var what = !knows ? $"{Cap(kind)} prowls nearby; you don't know where it came from or whose it is."
                : f.Summoned ? $"{master.Name} called up {kind} by sorcery; it is bound to {master.Name}'s will." +
                               (Horror(f) ? " To summon such a thing in town is a hostile act." : "")
                : $"{master.Name} has {kind} with {(master.Female ? "her" : "him")}, tamed and at heel.";
            var feel = menace >= 0.6 ? "It frightens you." : menace >= D.FollowerHostileMenace ? "It makes you wary."
                : menace >= D.FollowerNoticeMenace ? "It seems tame enough." : "It is no real danger to anyone.";
            var did = guilty && World.FindMobile(seen.Victim) is { } v
                ? $" It attacked {(v == npc ? "you" : v.Name)} just now{(knows ? $", at {master.Name}'s command" : "")}."
                : "";

            return $"{what} {feel}{did}";
        }

        return null;
    }
}

/// <summary>A death seen (Sightings.cs): whose, and when.</summary>
public sealed class SeenDead
{
    public string Name { get; set; }
    public DateTime When { get; set; }
}
