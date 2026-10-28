using System;
using System.Collections.Generic;
using Server.Items;
using Server.Mobiles;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     Influence (GTUO.md 8.8; Captain, 2026-10-27): what each of Britain's people thinks of each player, moved by fixed
///     rules and never by the model, which is only told it.
///     <para>
///         <b>Debt.</b> A lasting grudge (People.cs) is made of blows (20 each), fights (15) and murders seen (40), at most
///         100. Gold handed to the holder pays it at PayoffGold for the whole (1000 gp: 10 a point); paid, the grudge is
///         forgiven. Partly paid, it riles on sight only while PartPaidRilesFrom (30) or more is owed; unpaid, as ever.
///     </para>
///     <para>
///         <b>Accidents.</b> A blow is likely an accident when the same player struck someone or something else within
///         AccidentSeconds of it. An apology to someone whose grudge is a single such blow forgives it.
///     </para>
///     <para>
///         <b>Regard</b>, -100 to 100 per player: blows, fights and murders seen lower it, kindness and gifts raise it,
///         and the model's mood after each line nudges it (LordMoodFactor times for the throne's holder). An unpaid
///         grudge caps it. Toward the holder of the throne of Britain, each person's stake in the tax counts against it.
///     </para>
///     <para>
///         <b>The lord's word.</b> A command to stand down from a throne's holder, to one riled, fighting or running,
///         is obeyed or not by a roll on regard and rage (LordObeyBonus in the lord's favour), with a fixed line.
///     </para>
///     Costs no model call: every rule is code, and the model hears the result as a line of the situation.
/// </summary>
public static partial class Walkers
{
    private const int StruckDebt = 20;
    private const int FoughtDebt = 15;
    private const int MurderDebt = 40;
    private const int MaxDebt = 100;

    private const int RegardStruck = -30;
    private const int RegardFought = -15;
    private const int RegardMurder = -50;
    private const int RegardKindness = 10;
    private const int RegardGiftMax = 40;

    // Each player's harmful acts lately (victim, when), and their blows on the pool's people still open to being
    // judged an accident by a later blow elsewhere.
    private static readonly Dictionary<uint, List<(Mobile Victim, long Tick)>> _recentHarm = [];
    private static readonly Dictionary<uint, List<(string Person, Mobile Npc, long Tick)>> _openBlows = [];

    // A blow raises the attack event twice (DoHarmful, then the damage): counted once (playtest, 2026-10-27: one blow
    // left a debt of 40). By player and person, when last counted.
    private static readonly Dictionary<(uint, string), long> _lastBlow = [];
    private const long SameBlowMs = 400;

    private static long AccidentMs => (long)(D.AccidentSeconds * 1000);

    private static int GoldPerPoint => Math.Max(1, D.PayoffGold / MaxDebt);

    // ------------------------------------------------------------------ debts

    /// <summary>What is owed on a grudge, in points: its deeds, less what was paid.</summary>
    private static int Debt(LastingGrudge g)
    {
        var whole = g.Struck + g.Fought + g.Murders == 0
            ? g.Deed switch { DeedMurder => MurderDebt, DeedStruck => StruckDebt, _ => FoughtDebt }
            : StruckDebt * g.Struck + FoughtDebt * g.Fought + MurderDebt * g.Murders;

        return Math.Max(0, Math.Min(MaxDebt, whole) - g.Paid);
    }

    /// <summary>Whether a grudge still riles its holder on sight: unpaid, or paid short by PartPaidRilesFrom or more.</summary>
    private static bool Riles(LastingGrudge g) => !D.InfluenceEnabled || g.Paid == 0 || Debt(g) >= D.PartPaidRilesFrom;

    // A deed added to a grudge (Grudge): its count, an accident judged, and regard lowered.
    private static void Count(LastingGrudge g, Walker w, PlayerMobile pm, string deed)
    {
        switch (deed)
        {
            case DeedStruck:
                {
                    var key = (pm.Serial.Value, w.Person.Id);
                    var now = Core.TickCount;

                    if (_lastBlow.TryGetValue(key, out var last) && now - last < SameBlowMs)
                    {
                        return;
                    }

                    _lastBlow[key] = now;

                    if (_lastBlow.Count > 4000)
                    {
                        _lastBlow.Clear();
                    }

                    g.Struck++;

                    if (StruckElsewhere(pm, w.Npc))
                    {
                        g.Accidental++;
                    }
                    else
                    {
                        if (!_openBlows.TryGetValue(pm.Serial.Value, out var open))
                        {
                            _openBlows[pm.Serial.Value] = open = [];
                        }

                        open.Add((w.Person.Id, w.Npc, Core.TickCount));
                    }

                    AdjustRegard(w.Person.Id, pm, RegardStruck);
                    break;
                }
            case DeedMurder:
                {
                    g.Murders++;
                    AdjustRegard(w.Person.Id, pm, RegardMurder);
                    break;
                }
            default:
                {
                    // Once: a fight they chose to join again and again is no new wrong of the player's (Gorman's debt
                    // rose with every pile-in; playtest, 2026-10-27).
                    if (g.Fought == 0)
                    {
                        g.Fought++;
                        AdjustRegard(w.Person.Id, pm, RegardFought);
                    }

                    break;
                }
        }
    }

    private static void Forgive(string id, LastingGrudge g)
    {
        if (!_personStates.TryGetValue(id, out var s) || s.Grudges == null)
        {
            return;
        }

        s.Grudges.Remove(g);

        if (_grudgeHolders.TryGetValue(g.Serial, out var holders) && holders.Remove(id) && holders.Count == 0)
        {
            _grudgeHolders.Remove(g.Serial);
        }

        _peopleDirty = true;
    }

    // ------------------------------------------------------------------ who started it

    // Between two mobiles, who struck first, and when either last did (QuarrelMs keeps it). UO makes one attacked
    // turn on the attacker at once (Mobile.AggressiveAction sets the Combatant, which DoHarmful's it), which reads
    // as an attack of their own: a townsperson who swung first at a player then held it against them as "attacked
    // by", a grudge, a debt (playtest 2026-10-27).
    private static readonly Dictionary<(Serial, Serial), (Serial Starter, long Last)> _quarrels = [];
    private const long QuarrelMs = 120000;

    /// <summary>
    ///     Every harmful act (Talkers' aggression event): noted, and true when it is self-defence, the other having
    ///     started their quarrel.
    /// </summary>
    public static bool Defending(Mobile aggressor, Mobile aggressed)
    {
        if (aggressor == null || aggressed == null || aggressor == aggressed)
        {
            return false;
        }

        var now = Core.TickCount;
        var key = aggressor.Serial < aggressed.Serial ? (aggressor.Serial, aggressed.Serial) : (aggressed.Serial, aggressor.Serial);

        if (!_quarrels.TryGetValue(key, out var q) || now - q.Last > QuarrelMs)
        {
            q = (aggressor.Serial, now);
        }

        _quarrels[key] = (q.Starter, now);

        if (_quarrels.Count > 4000)
        {
            PruneQuarrels(now);
        }

        return q.Starter == aggressed.Serial;
    }

    /// <summary>Whether <paramref name="starter" /> started the quarrel with <paramref name="other" />, and it is still running.</summary>
    public static bool Started(Mobile starter, Mobile other)
    {
        if (starter == null || other == null)
        {
            return false;
        }

        var key = starter.Serial < other.Serial ? (starter.Serial, other.Serial) : (other.Serial, starter.Serial);
        return _quarrels.TryGetValue(key, out var q) && Core.TickCount - q.Last <= QuarrelMs && q.Starter == starter.Serial;
    }

    // A player's death ends their quarrels, as it does grudges and regard: a townsperson who swung at them before
    // they died, killed by them after, is no self-defence, and an onlooker isn't told it "struck first" (playtest,
    // 2026-10-28: Brazil, who had fought Bruno before his death, killed by him after it).
    private static void ForgetQuarrels(Serial player)
    {
        var old = new List<(Serial, Serial)>();

        foreach (var key in _quarrels.Keys)
        {
            if (key.Item1 == player || key.Item2 == player)
            {
                old.Add(key);
            }
        }

        foreach (var key in old)
        {
            _quarrels.Remove(key);
        }
    }

    private static void PruneQuarrels(long now)
    {
        var old = new List<(Serial, Serial)>();

        foreach (var (key, q) in _quarrels)
        {
            if (now - q.Last > QuarrelMs)
            {
                old.Add(key);
            }
        }

        foreach (var key in old)
        {
            _quarrels.Remove(key);
        }
    }

    // ------------------------------------------------------------------ accidents

    /// <summary>Every harmful act (Talkers' aggression event): a player's blow elsewhere makes their open blows accidents.</summary>
    public static void NoteHarm(Mobile aggressor, Mobile victim)
    {
        if (aggressor is not PlayerMobile pm || victim == null || victim == aggressor)
        {
            return;
        }

        var now = Core.TickCount;

        if (!_recentHarm.TryGetValue(pm.Serial.Value, out var harm))
        {
            _recentHarm[pm.Serial.Value] = harm = [];
        }

        harm.RemoveAll(h => now - h.Tick > AccidentMs);
        harm.Add((victim, now));

        if (!_openBlows.TryGetValue(pm.Serial.Value, out var open))
        {
            return;
        }

        for (var i = open.Count - 1; i >= 0; i--)
        {
            var b = open[i];

            if (now - b.Tick > AccidentMs)
            {
                open.RemoveAt(i);
            }
            else if (b.Npc != victim)
            {
                open.RemoveAt(i);

                if (_personStates.TryGetValue(b.Person, out var s) && s.Grudges?.Find(x => x.Serial == pm.Serial.Value) is { } g &&
                    g.Accidental < g.Struck)
                {
                    g.Accidental++;
                    _peopleDirty = true;
                }
            }
        }

        if (open.Count == 0)
        {
            _openBlows.Remove(pm.Serial.Value);
        }
    }

    private static bool StruckElsewhere(PlayerMobile pm, Mobile npc)
    {
        if (!_recentHarm.TryGetValue(pm.Serial.Value, out var harm))
        {
            return false;
        }

        var now = Core.TickCount;

        foreach (var (victim, tick) in harm)
        {
            if (victim != npc && now - tick <= AccidentMs)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    ///     An apology heard: forgiven if all this townsperson holds against the player is one blow that was likely an
    ///     accident. True when forgiven (the caller speaks for them).
    /// </summary>
    public static bool ForgiveAccident(Mobile npc, PlayerMobile pm)
    {
        if (!D.InfluenceEnabled || !_byNpc.TryGetValue(npc, out var w) || w.Person == null ||
            !_personStates.TryGetValue(w.Person.Id, out var s) || s.Grudges?.Find(x => x.Serial == pm.Serial.Value) is not { } g)
        {
            return false;
        }

        if (g.Struck != 1 || g.Accidental < 1 || g.Fought + g.Murders > 0)
        {
            Trace.Note(npc, pm, "influence", $"won't take {pm.Name}'s apology: {Holds(g)}", journal: false);
            return false;
        }

        Forgive(w.Person.Id, g);

        // The blow is as if it never was.
        AdjustRegard(w.Person.Id, pm, -RegardStruck);
        Trace.Note(npc, pm, "influence", $"forgives {pm.Name}'s stray blow on an apology");
        return true;
    }

    private static string Holds(LastingGrudge g) =>
        $"{g.Struck} blows ({g.Accidental} likely accidents), {g.Fought} fights, {g.Murders} murders seen; owed {Debt(g)}";

    // ------------------------------------------------------------------ gold

    /// <summary>
    ///     Gold handed to one of the pool's people (MORDHUO's BaseCreature gift hook): it goes into their pack, pays what
    ///     they hold against the giver first, and the rest is a gift. False for anyone else (the stock answer stands).
    /// </summary>
    public static bool GoldGiven(Mobile from, Mobile npc, Gold gold)
    {
        if (!D.InfluenceEnabled || from is not PlayerMobile pm || gold == null || gold.Amount <= 0 ||
            !_byNpc.TryGetValue(npc, out var w) || w.Person == null || !npc.Alive || Disguised(pm))
        {
            return false;
        }

        var amount = gold.Amount;

        if (npc.Backpack == null)
        {
            npc.AddItem(new Backpack { Movable = false });
        }

        npc.Backpack!.DropItem(gold);
        var s = StateOf(w.Person.Id);
        var g = s.Grudges?.Find(x => x.Serial == pm.Serial.Value);
        var spare = amount;

        if (g != null)
        {
            var owed = Debt(g) * GoldPerPoint;
            var paid = Math.Min(spare, owed);
            g.Paid += paid / GoldPerPoint;
            spare -= paid;

            if (Debt(g) <= 0)
            {
                // Paid in full: forgiven, and nothing held against them any more (Captain: "1000gp to forgive all crimes").
                Forgive(w.Person.Id, g);
                ChronicleSilence(w.Person.Id, pm);
                RaiseRegardTo(w.Person.Id, pm, 0);
                Tempers.Forgive(npc, pm);
                Talkers.Reply(npc, Persona.Pick(Config.Defaults.Pardoned));
                Talkers.Remember(npc, $"{pm.Name} paid you {amount} gold for what was between you, and you forgave it.", true);
                Trace.Note(npc, pm, "influence", $"takes {amount} gp from {pm.Name}: the grudge is paid, forgiven");
            }
            else
            {
                Talkers.Reply(npc, Persona.Pick(Config.Defaults.PartPaid));
                Talkers.Remember(npc, $"{pm.Name} paid you {amount} gold toward what was between you; not enough yet.", true);
                Trace.Note(npc, pm, "influence", $"takes {amount} gp from {pm.Name}: owed {Debt(g)} still ({(Riles(g) ? "still riled on sight" : "no longer riled on sight")})");
            }
        }

        if (spare > 0)
        {
            var wealth = Math.Max(1, w.Type?.Wealth ?? 50);
            var rise = (int)Math.Min(RegardGiftMax, Math.Round(10.0 * spare / wealth));
            AdjustRegard(w.Person.Id, pm, rise);

            if (g == null)
            {
                Talkers.Reply(npc, Persona.Pick(Config.Defaults.Thanks));
                Talkers.Remember(npc, $"{pm.Name} gave you {spare} gold.");
            }

            Trace.Note(npc, pm, "influence", $"a gift of {spare} gp from {pm.Name}: regard +{rise}");
        }

        _peopleDirty = true;
        return true;
    }

    // ------------------------------------------------------------------ regard

    private static void AdjustRegard(string id, PlayerMobile pm, int delta)
    {
        if (!D.InfluenceEnabled || delta == 0 || Disguised(pm))
        {
            return;
        }

        _regarded.Add(pm.Serial.Value);

        var s = StateOf(id);
        s.Regard ??= [];
        s.Regard.TryGetValue(pm.Serial.Value, out var r);
        r = Math.Clamp(r + delta, -100, Cap(s, pm));

        if (r == 0)
        {
            s.Regard.Remove(pm.Serial.Value);
        }
        else
        {
            s.Regard[pm.Serial.Value] = r;
        }

        _peopleDirty = true;
    }

    private static void RaiseRegardTo(string id, PlayerMobile pm, int floor)
    {
        var s = StateOf(id);

        if (s.Regard != null && s.Regard.TryGetValue(pm.Serial.Value, out var r) && r < floor)
        {
            AdjustRegard(id, pm, floor - r);
        }
    }

    // An unpaid grudge holds regard down: a murder seen to -40, a fight to -20, a blow to -10.
    private static int Cap(PersonState s, Mobile pm)
    {
        if (s.Grudges?.Find(x => x.Serial == pm.Serial.Value) is not { } g || Debt(g) <= 0)
        {
            return 100;
        }

        return g.Murders > 0 || g.Deed == DeedMurder ? -40 : g.Fought > 0 || g.Deed == DeedFought ? -20 : -10;
    }

    /// <summary>What this townsperson thinks of the player now, tax grievance included; 0 for those outside the pool.</summary>
    public static int RegardOf(Mobile npc, Mobile pm)
    {
        if (!D.InfluenceEnabled || pm == null || Disguised(pm) || !_byNpc.TryGetValue(npc, out var w) || w.Person == null)
        {
            return 0;
        }

        var s = StateOf(w.Person.Id);
        var r = s.Regard != null && s.Regard.TryGetValue(pm.Serial.Value, out var v) ? v : 0;

        if (Thrones.TradeRuler(out var rate) == pm)
        {
            r -= (int)Math.Round((w.Type?.TaxStake ?? 0.5) * rate * D.TaxRegardFactor);
        }

        return Math.Clamp(r, -100, Cap(s, pm));
    }

    /// <summary>Thinks well enough of the player (FriendlyRegard) not to join a fight against them (Tempers.Enlist).</summary>
    public static bool Friendly(Mobile npc, Mobile pm) => D.InfluenceEnabled && RegardOf(npc, pm) >= D.FriendlyRegard;

    /// <summary>The model's mood after a player's line (Talkers): calm warms them, anger cools them; a lord counts double.</summary>
    public static void MoodRegard(Mobile npc, Mobile player, string mood)
    {
        if (player is not PlayerMobile pm || !_byNpc.TryGetValue(npc, out var w) || w.Person == null)
        {
            return;
        }

        var delta = mood switch
        {
            "calm" => 1,
            "annoyed" => -1,
            "angry" => -3,
            "furious" => -4,
            _ => 0
        };

        // Talk alone moves regard no further than MoodRegardLimit either way: the mood is the townsperson's state as
        // much as their view of the speaker (Leo, hurt in a riot, came to dislike the player talking to him in four lines; playtest
        // 2026-10-27). Deeds go further.
        var now = RegardOf(npc, pm);

        if (delta < 0 && now <= -D.MoodRegardLimit || delta > 0 && now >= D.MoodRegardLimit)
        {
            return;
        }

        AdjustRegard(w.Person.Id, pm, (int)Math.Round(delta * (Thrones.IsRuler(pm) ? D.LordMoodFactor : 1)));
    }

    /// <summary>A spell of help cast on them (Talkers.OnBeneficial).</summary>
    public static void Kindness(Mobile npc, Mobile player)
    {
        if (player is PlayerMobile pm && _byNpc.TryGetValue(npc, out var w) && w.Person != null)
        {
            AdjustRegard(w.Person.Id, pm, RegardKindness);
        }
    }

    // ------------------------------------------------------------------ the lord's word

    /// <summary>
    ///     A throne's holder tells a riled, fighting or fleeing townsperson to stand down. True when it was such a
    ///     command to such a one (the line answered here, obeyed or not); false to let the line go on as talk.
    /// </summary>
    public static bool LordsWord(Mobile npc, PlayerMobile lord)
    {
        if (!D.InfluenceEnabled || !Thrones.IsRuler(lord) || !Tempers.Stirred(npc))
        {
            return false;
        }

        var regard = RegardOf(npc, lord);
        var rage = Math.Min(1.5, Tempers.RageShare(npc));
        var chance = Math.Clamp(0.5 + regard / 200.0 - D.ObeyRageWeight * rage + D.LordObeyBonus, 0.05, 0.95);
        var roll = Utility.RandomDouble();

        if (roll < chance)
        {
            Tempers.Obey(npc, lord);
            Talkers.Reply(npc, Persona.Pick(Config.Defaults.Obey));
            Talkers.Remember(npc, $"{lord.Name}, your lord, told you to stand down, and you did.");
            Trace.Note(npc, lord, "influence", $"obeys {lord.Name}'s word (chance {chance:0.00}: regard {regard}, rage {rage:0.0})");
        }
        else
        {
            Tempers.Defy(npc);
            Talkers.Reply(npc, Persona.Pick(Config.Defaults.Defy));
            Trace.Note(npc, lord, "influence", $"defies {lord.Name}'s word (chance {chance:0.00}: regard {regard}, rage {rage:0.0})");
        }

        return true;
    }

    // ------------------------------------------------------------------ what the model is told

    /// <summary>
    ///     How the trade tax sits with this townsperson, by their stake in it (TaxStake x rate), as a feeling and not
    ///     only a number: told in every talk and every chat. The realm line alone ("has set 0% as the tax") left the
    ///     small model to guess, and two neighbours agreed at 0% that "Test's tax bites hard" (local, 2026-10-28).
    ///     <paramref name="speaker" />: when it is the ruler, the tax is theirs to their face.
    /// </summary>
    public static string TaxFeeling(Mobile npc, Mobile speaker = null)
    {
        if (!D.InfluenceEnabled || !_byNpc.TryGetValue(npc, out var w) || w.Person == null)
        {
            return null;
        }

        var ruler = Thrones.TradeRuler(out var rate);

        if (ruler == null || rate <= 0)
        {
            return ruler == null
                ? "Nobody taxes trade now: the throne of Britain stands empty. The tax is nothing you could complain of."
                : "There is no tax on trade at all now: 0%, none. You have nothing to complain of in the tax, and you are glad of it.";
        }

        var whose = speaker != null && speaker == ruler && !Disguised(speaker) ? $"the {rate}% tax {speaker.Name} has set" : $"the {rate}% tax on trade";
        var burden = (w.Type?.TaxStake ?? 0.5) * rate;

        var feeling = burden switch
        {
            >= 30 => "is ruining your living, and you resent it bitterly",
            >= 15 => "weighs on your living, and you grumble about it",
            >= 5 => "is a nuisance to you, no more",
            _ => "hardly touches your living; you give it little thought"
        };

        return $"{char.ToUpperInvariant(whose[0])}{whose[1..]} {feeling}.";
    }

    /// <summary>For a talk request's situation (Talkers.Situation): what they think of the speaker, and the tax.</summary>
    public static IEnumerable<string> InfluenceLines(Mobile npc, Mobile pm)
    {
        if (!D.InfluenceEnabled)
        {
            yield break;
        }

        if (Thrones.LastTaxChange is { } c && Core.Now - c.When < TimeSpan.FromDays(1))
        {
            yield return $"{c.Lord} {(c.To < c.From ? "lowered" : "raised")} the tax on all trade from {c.From}% to {c.To}% " +
                         $"{Talkers.Ago(c.When)}.";
        }

        if (TaxFeeling(npc, pm) is { } tax)
        {
            yield return tax;
        }

        if (!_byNpc.TryGetValue(npc, out var w) || w.Person == null || pm == null || Disguised(pm))
        {
            yield break;
        }

        var s = StateOf(w.Person.Id);

        if (s.Grudges?.Find(x => x.Serial == pm.Serial.Value) is { Paid: > 0 } g)
        {
            yield return Debt(g) > 0
                ? $"{pm.Name} has paid you something toward what lies between you, though not enough to forgive it."
                : $"{pm.Name} paid you for what lay between you, and you have forgiven it.";
        }

        var r = RegardOf(npc, pm);

        var feeling = r switch
        {
            >= 50 => $"You think highly of {pm.Name}.",
            >= 15 => $"You think well of {pm.Name}.",
            <= -50 => $"You despise {pm.Name}.",
            <= -15 => $"You think ill of {pm.Name}.",
            _ => null
        };

        if (feeling != null)
        {
            yield return feeling;
        }
    }

    /// <summary>
    ///     GTUO/selftest-influence.txt (a player's name, or empty for the first player online), with that player near the
    ///     crowd: on the walker nearest them, a stray blow is forgiven on an apology, a deliberate one isn't; a debt of
    ///     100 (a blow, two murders seen) half paid by 500 gp still riles, and 500 more forgives it; a 50 gp gift raises
    ///     regard. PASSED or FAILED in the server log; the walker's grudge, regard and gold are put back.
    /// </summary>
    public static void SelfTestInfluence(string name)
    {
        PlayerMobile pm = null;

        foreach (var ns in Network.NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false, Alive: true } p && p.AccessLevel == AccessLevel.Player &&
                (string.IsNullOrWhiteSpace(name) || string.Equals(p.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)))
            {
                pm = p;
                break;
            }
        }

        Walker w = null;
        Mobile other = null;

        foreach (var x in _walkers)
        {
            if (pm == null || x.Person == null || !x.Npc.Alive || !x.Npc.InRange(pm, 16))
            {
                continue;
            }

            if (w == null || x.Npc.GetDistanceToSqrt(pm) < w.Npc.GetDistanceToSqrt(pm))
            {
                other = w?.Npc ?? other;
                w = x;
            }
            else
            {
                other ??= x.Npc;
            }
        }

        if (pm == null || w == null || other == null)
        {
            logger.Information("GTUO: selftest influence: FAILED: no player, or fewer than two of the pool's walkers near them");
            return;
        }

        var id = w.Person.Id;
        var s = StateOf(id);
        var serial = pm.Serial.Value;
        var results = new List<string>();
        var ok = true;

        void Clear()
        {
            if (s.Grudges?.Find(x => x.Serial == serial) is { } old)
            {
                Forgive(id, old);
            }

            s.Regard?.Remove(serial);
            _recentHarm.Remove(serial);
            _openBlows.Remove(serial);
            _lastBlow.Remove((serial, id));
        }

        void Check(string what, bool passed)
        {
            ok &= passed;
            results.Add($"{what} {(passed ? "ok" : "WRONG")}");
        }

        Clear();

        // A stray: the player struck someone else a moment before.
        NoteHarm(pm, other);
        Grudge(w.Npc, pm, DeedStruck);
        Check("stray forgiven on apology", ForgiveAccident(w.Npc, pm) && s.Grudges?.Find(x => x.Serial == serial) == null);
        Check($"and regard back to 0 ({RegardOf(w.Npc, pm)})", RegardOf(w.Npc, pm) == 0);

        // Deliberate: the only one struck.
        Clear();
        Grudge(w.Npc, pm, DeedStruck);
        Check("deliberate blow not forgiven", !ForgiveAccident(w.Npc, pm));

        // A blow and two murders seen: 100 owed.
        Grudge(w.Npc, pm, DeedMurder);
        Grudge(w.Npc, pm, DeedMurder);
        var g = s.Grudges?.Find(x => x.Serial == serial);
        Check($"debt 100 (was {(g == null ? -1 : Debt(g))})", g != null && Debt(g) == 100);

        var before = w.Npc.Backpack?.GetAmount(typeof(Gold)) ?? 0;
        GoldGiven(pm, w.Npc, new Gold(500));
        Check($"500 gp leaves 50 owed, still riles (owed {(g == null ? -1 : Debt(g))})", g != null && Debt(g) == 50 && Riles(g));
        GoldGiven(pm, w.Npc, new Gold(500));
        Check("another 500 gp forgives", s.Grudges?.Find(x => x.Serial == serial) == null);
        Check($"and regard at least 0 ({RegardOf(w.Npc, pm)})", RegardOf(w.Npc, pm) >= 0);

        var regardBefore = RegardOf(w.Npc, pm);
        GoldGiven(pm, w.Npc, new Gold(50));
        var regardAfter = RegardOf(w.Npc, pm);
        Check($"50 gp gift raises regard ({regardBefore} to {regardAfter})", regardAfter > regardBefore);

        var got = (w.Npc.Backpack?.GetAmount(typeof(Gold)) ?? 0) - before;
        Check($"the gold is in their pack ({got} gp)", got == 1050);
        w.Npc.Backpack?.ConsumeTotal(typeof(Gold), got);
        Clear();

        // The memories the test wrote are no one's (Leo spoke of "the man who just paid me fifty gold").
        Talkers.Forget(w.Npc, pm.Name);

        logger.Information(
            "GTUO: selftest influence: {Result}: {Name} ({Id}) and {Player}: {Details}",
            ok ? "PASSED" : "FAILED", w.Npc.Name, id, pm.Name, string.Join("; ", results)
        );
    }

    // Players the town has a view of (regard), and whether each was alive at the last look (WatchDeaths).
    private static readonly HashSet<uint> _regarded = [];
    private static readonly Dictionary<uint, bool> _wasAlive = [];
    private static readonly List<uint> _watch = [];

    /// <summary>
    ///     Once a second: a player in town, or one the town has a view of, who has died since the last look, online or
    ///     not (Bruno died after his player had gone, and kept his regard): what the town thought of them is forgotten,
    ///     and townsfolk who saw it remember it (Leo, who had been in the mob, "saw nothing").
    /// </summary>
    private static void WatchDeaths()
    {
        _watch.Clear();
        _watch.AddRange(_regarded);

        // Every player in town, not _players: the dead are left out of that, so a death showed only when its ghost
        // was seen (9 s late in the ghost playtest).
        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } m && m.Map == Map.Felucca && Routes.Bounds.Contains(m.Location) &&
                !_regarded.Contains(m.Serial.Value))
            {
                _watch.Add(m.Serial.Value);
            }
        }

        foreach (var serial in _watch)
        {
            if (World.FindMobile((Serial)serial) is not PlayerMobile { Deleted: false } pm)
            {
                _regarded.Remove(serial);
                _wasAlive.Remove(serial);
                continue;
            }

            var alive = pm.Alive;

            if (_wasAlive.TryGetValue(serial, out var was) && was && !alive)
            {
                _diedAt[serial] = Core.Now;
                ForgetRegard(serial);
                ForgetQuarrels(pm.Serial);
                DeathSeen(pm);
                DeadSeen(pm.Name, pm);
                ChroniclePlayerDeath(pm);
            }

            _wasAlive[serial] = alive;
        }
    }

    // A player's death as it happens (MORDHUO's event): the same as WatchDeaths finds, which is told so it doesn't
    // find it again. A harness killing and raising in one instant is seen too.
    private static void PlayerDied(PlayerMobile pm)
    {
        var serial = pm.Serial.Value;

        if (_wasAlive.TryGetValue(serial, out var was) && !was)
        {
            return;
        }

        _wasAlive[serial] = false;
        _diedAt[serial] = Core.Now;
        ForgetRegard(serial);
        ForgetQuarrels(pm.Serial);
        HeatDied(pm);
        Cleanse(serial);

        if (pm.Map == Map.Felucca && Routes.Bounds.Contains(pm.Location))
        {
            DeathSeen(pm);
            DeadSeen(pm.Name, pm);
            ChroniclePlayerDeath(pm);
        }
    }

    // Townsfolk near who see a player fall keep it: news for the street.
    private static void DeathSeen(PlayerMobile pm)
    {
        if (pm.Map == null || pm.Map == Map.Internal)
        {
            return;
        }

        foreach (var w in _walkers)
        {
            if (w.Npc.Alive && w.Npc.Map == pm.Map && w.Npc.InRange(pm.Location, D.WitnessTiles) && w.Npc.InLOS(pm))
            {
                // Worded apart from the ghost seen after (Sightings.cs): memories alike enough are merged into one.
                Talkers.Remember(w.Npc, $"{pm.Name} fell dead before your eyes.", true, true);
            }
        }
    }

    /// <summary>Death cleanses (Cleanse): what the town thought of the player goes with their grudges.</summary>
    private static void ForgetRegard(uint serial)
    {
        foreach (var s in _personStates.Values)
        {
            if (s.Regard != null && s.Regard.Remove(serial))
            {
                _peopleDirty = true;
            }
        }

        _recentHarm.Remove(serial);
        _openBlows.Remove(serial);
        _regarded.Remove(serial);
    }
}
