using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     The Chronicle (Ruling 37, GTUO.md 9.3): a newspaper nobody reads whole. What happens in town worth telling is
///     entered as it happens, written from the event, never from what the model said: murders, deaths, a summoned
///     horror, a beast set on someone, a cow set on another, thrones taken, taxes set. Those who saw it know it already
///     (their memories). Players read it at once, in the paper and from the criers; townsfolk take it in edition by
///     edition, ChronicleEditionsPerDay (8) a UO day (ChronicleDayMinutes, two hours: every 15 minutes), so word goes
///     round the town over an hour or two, not all at once (Captain, 2026-10-28: "avoiding the appearance that
///     everyone knows everything instantly like telepathy"). At each edition each townsperson
///     out takes in each entry once, at a chance by their curiosity (1 to 5) and the entry's weight, and what they take
///     in is put to the model as hearsay ("You heard yesterday that..."), so they can doubt it; a murder heard of lowers
///     what they think of the murderer a little. Townsfolk stopped for a chat pass on one piece of news now and then.
///     Entries stay until ChronicleMaxEntries newer ones push them out, first in, first out; the editor folds events
///     into stories (Editor.cs). A deed nobody saw isn't entered; a
///     witness paid off by the deed's doer is struck from it, and an entry with no witness left isn't spread (Captain,
///     2026-10-27: "over time the chronicle would flag people as known daemon summoners whose antics are well
///     documented").
/// </summary>
public static partial class Walkers
{
    private static string ChroniclePath => Path.Combine(Core.BaseDirectory, "GTUO", "chronicle.json");

    private static List<ChronicleEntry> _chronicle;
    private static readonly HashSet<string> _chronicleIds = [];
    private static bool _chronicleDirty;
    private static long _nextChronicleRead;
    private static long _nextChronicleSave;
    private static int _chronicleSeq;

    // When each player last died: news of what they did before isn't held against who they are now (death cleanses).
    private static readonly Dictionary<uint, DateTime> _diedAt = [];

    private static List<ChronicleEntry> Entries()
    {
        if (_chronicle != null)
        {
            return _chronicle;
        }

        _chronicle = [];

        try
        {
            if (File.Exists(ChroniclePath))
            {
                _chronicle = JsonSerializer.Deserialize<List<ChronicleEntry>>(File.ReadAllText(ChroniclePath), VoiceLink.Options) ?? [];
            }
        }
        catch (Exception ex)
        {
            logger.Error(ex, "GTUO: the chronicle could not be read; starting a new one");
        }

        foreach (var e in _chronicle)
        {
            _chronicleIds.Add(e.Id);

            if (e.Last == default)
            {
                e.Last = e.When;
            }

            e.Members ??= [];
        }

        return _chronicle;
    }

    /// <summary>
    ///     Something worth telling, entered as it happens. <paramref name="about" />: the player it is about, if any;
    ///     <paramref name="regard" />: what hearing of it does to a reader's view of them. A proclamation needs no
    ///     witness; anything else nobody saw isn't entered. <paramref name="subject" />: whom or what it names (the
    ///     victim, the beast), and <paramref name="detail" /> the editor's word for a story's means ("his cows"): an event
    ///     that fits a story already running is folded into it (Editor.cs). Who saw it: those near who see the spot, or,
    ///     for a death, its verdict's witnesses (Deaths.cs).
    /// </summary>
    internal static void Chronicle(string kind, string text, Mobile about, int weight, int regard, IEntity at, bool proclaimed = false,
        string subject = null, string detail = null, Mobile by = null) =>
        Chronicle(kind, text, about, weight, regard, at, proclaimed, subject, detail, by, null);

    private static void Chronicle(string kind, string text, Mobile about, int weight, int regard, IEntity at, bool proclaimed,
        string subject, string detail, Mobile by, List<Walker> seen)
    {
        if (!D.ChronicleEnabled || string.IsNullOrEmpty(text))
        {
            return;
        }

        var witnesses = new List<string>();
        Point3D? where = null;

        if (at?.Map != null && at.Map != Map.Internal)
        {
            var p = at.Location;
            where = p;

            foreach (var w in seen ?? _walkers)
            {
                if (seen != null || w.Person != null && w.Npc.Alive && w.Npc.Map == at.Map && w.Npc.InRange(p, D.WitnessTiles) &&
                    w.Npc.InLOS(new Point3D(p.X, p.Y, p.Z + 8)))
                {
                    witnesses.Add(w.Person.Id);
                }
            }
        }

        if (!proclaimed && witnesses.Count == 0)
        {
            logger.Information("GTUO: chronicle: not entered, nobody saw it: {Text}", text);
            return;
        }

        var member = new ChronicleMember
        {
            Name = subject, When = Core.Now, X = where?.X ?? 0, Y = where?.Y ?? 0, By = ByName(by),
            ByPlayer = by is PlayerMobile || MasterOf(by) != null
        };

        if (StoryFor(kind, about, where) is { } story)
        {
            Fold(story, member, witnesses, weight, regard);
            return;
        }

        var e = new ChronicleEntry
        {
            Id = $"{Core.Now:yyyyMMddHHmmss}-{++_chronicleSeq}", When = Core.Now, Last = Core.Now, Kind = kind, Text = text,
            Player = about is PlayerMobile ? about.Serial.Value : 0, Weight = weight, Regard = regard, Public = proclaimed,
            Witnesses = witnesses, Members = [member], Culprit = about?.Name, Detail = detail
        };

        foreach (var id in witnesses)
        {
            (StateOf(id).Looked ??= [])[e.Id] = DateTime.MaxValue;
        }

        Entries().Add(e);
        _chronicleIds.Add(e.Id);
        _chronicleDirty = true;
        logger.Information("GTUO: chronicle ({Kind}, weight {Weight}): {Text} ({Witnesses} saw it)", kind, weight, text, e.Witnesses.Count);
    }

    // A killer as the Chronicle names them: a beast by its master ("Bruno's dragon").
    private static string ByName(Mobile by) =>
        by == null || by.Deleted ? null : MasterOf(by) is { } m ? $"{m.Name}'s {Bare(KindOf(by))}" : by.Name;

    /// <summary>A witness paid off by the doer (Influence): struck from what the doer did, so they don't spread it.</summary>
    internal static void ChronicleSilence(string personId, PlayerMobile payer)
    {
        foreach (var e in Entries())
        {
            if (e.Player == payer.Serial.Value && !e.Public && e.Witnesses.Remove(personId))
            {
                _chronicleDirty = true;

                if (e.Witnesses.Count == 0)
                {
                    e.Hushed = true;
                    logger.Information("GTUO: chronicle: hushed, its last witness paid: {Text}", e.Text);
                }
            }
        }
    }

    // Every ChronicleReadSeconds: old entries go, and each townsperson out takes in what has come due.
    private static void ChronicleTick(long now)
    {
        if (!D.ChronicleEnabled)
        {
            return;
        }

        if (now - _nextChronicleSave >= 0)
        {
            _nextChronicleSave = now + 60000;

            if (_chronicleDirty)
            {
                SaveChronicle();
            }
        }

        EnsureCriers(now);
        CrierShouts(now);

        if (now - _nextChronicleRead < 0)
        {
            return;
        }

        _nextChronicleRead = now + Math.Max(5, D.ChronicleReadSeconds) * 1000L;
        var entries = Entries();
        var at = Core.Now;

        // First in, first out: an entry stays until ChronicleMaxEntries newer ones push it out (Captain, 2026-10-27:
        // "the news should be fifo and remain in the chronicle until the slots force it out"); a story by its last event.
        var over = entries.Count - Math.Max(10, D.ChronicleMaxEntries);

        if (over > 0)
        {
            foreach (var e in entries.OrderBy(x => x.Last).Take(over).ToList())
            {
                entries.Remove(e);
            }

            _chronicleIds.Clear();
            _chronicleIds.UnionWith(entries.Select(e => e.Id));
            _chronicleDirty = true;
        }

        if (entries.Count == 0)
        {
            return;
        }

        // An edition: a UO day's share (ChronicleEditionsPerDay of ChronicleDayMinutes), 15 minutes as shipped.
        var perDay = Math.Max(1, D.ChronicleEditionsPerDay);
        var edition = TimeSpan.FromMinutes(Math.Max(1, D.ChronicleDayMinutes) / (double)perDay);

        foreach (var w in _walkers)
        {
            if (w.Person == null || !w.Npc.Alive)
            {
                continue;
            }

            var s = StateOf(w.Person.Id);
            s.News?.RemoveAll(id => !_chronicleIds.Contains(id));

            if (s.Looked != null)
            {
                foreach (var id in s.Looked.Keys.Where(id => !_chronicleIds.Contains(id)).ToList())
                {
                    s.Looked.Remove(id);
                }
            }

            var curiosity = w.Person.Curiosity is >= 1 and <= 5 ? w.Person.Curiosity : 3;

            foreach (var e in entries)
            {
                if (e.Hushed || s.News?.Contains(e.Id) == true)
                {
                    continue;
                }

                // A chance at each edition since the entry was written and they last looked (Captain, 2026-10-27:
                // "NPCs whom haven't spawned in an hour or a day would accumulate a variety of gossip from other NPCs
                // during that time off"): one back after a day has had its eight editions' chances. The first comes
                // at the first edition after it. A witness never looks (MaxValue).
                var from = s.Looked != null && s.Looked.TryGetValue(e.Id, out var last) ? last : e.When;
                var editions = from == DateTime.MaxValue ? 0 : (int)((at - from).Ticks / edition.Ticks);

                if (editions < 1)
                {
                    continue;
                }

                (s.Looked ??= [])[e.Id] = from + TimeSpan.FromTicks(edition.Ticks * editions);
                _peopleDirty = true;

                var chance = Math.Clamp(
                    (D.ChronicleReadBase + D.ChronicleReadPerCuriosity * curiosity) * (e.Weight >= 2 ? D.ChronicleSignificantRead : 1), 0, 0.95);

                // Fresh news is read and repeated; old news less each UO day (ChronicleFreshness), so a cow set on
                // someone a week ago isn't known to the whole town by the time anyone comes back.
                var first = (int)Math.Round((from - e.When).Ticks / (double)edition.Ticks);
                var missed = 1.0;

                for (var k = Math.Max(0, first); k < first + Math.Min(editions, 60 * perDay); k++)
                {
                    missed *= 1 - chance * Math.Pow(D.ChronicleFreshness, k / perDay);
                }

                if (Utility.RandomDouble() < 1 - missed)
                {
                    Hears(w, s, e, editions > perDay ? $"the talk of {editions / perDay} days" : "the news");
                }
            }
        }
    }

    // News taken in: kept, and what it says of a player (from after their last death) weighs on what this one thinks.
    private static void Hears(Walker w, PersonState s, ChronicleEntry e, string from)
    {
        (s.News ??= []).Add(e.Id);
        _peopleDirty = true;
        Trace.Note(w.Npc, null, "news", $"hears from {from}: {e.Text}");

        if (e.Regard != 0 && e.Player != 0 && World.FindMobile((Serial)e.Player) is PlayerMobile pm &&
            (!_diedAt.TryGetValue(e.Player, out var died) || e.When > died))
        {
            AdjustRegard(w.Person.Id, pm, e.Regard);
        }
    }

    /// <summary>Two townsfolk stopped for a chat (StartChats): now and then one passes on a piece of news the other lacks.</summary>
    private static void WordOfMouth(Walker a, Walker b)
    {
        if (!D.ChronicleEnabled || a.Person == null || b.Person == null)
        {
            return;
        }

        foreach (var (from, to) in new[] { (a, b), (b, a) })
        {
            if (Utility.RandomDouble() >= D.ChronicleWordOfMouth || !_personStates.TryGetValue(from.Person.Id, out var fs) ||
                fs.News is not { Count: > 0 })
            {
                continue;
            }

            var ts = StateOf(to.Person.Id);
            var pick = fs.News.Where(id => ts.News?.Contains(id) != true && !Witnessed(ts, id)).ToList();

            if (pick.Count == 0)
            {
                continue;
            }

            var e = _chronicle.Find(x => x.Id == pick[Utility.Random(pick.Count)]);

            if (e != null && !e.Hushed)
            {
                Hears(to, ts, e, from.Npc.Name);
            }
        }
    }

    // A witness has the event as a memory, not as news.
    private static bool Witnessed(PersonState s, string id) =>
        _chronicle?.Find(x => x.Id == id)?.Witnesses.Contains(s.Id) == true;

    /// <summary>
    ///     For a talk request's situation: what they have heard, as hearsay. Up to ChronicleTold pieces, what concerns
    ///     the speaker first, then the weightiest and newest.
    /// </summary>
    public static IEnumerable<string> NewsLines(Mobile npc, Mobile pm)
    {
        if (!D.ChronicleEnabled || !_byNpc.TryGetValue(npc, out var w) || w.Person == null ||
            !_personStates.TryGetValue(w.Person.Id, out var s) || s.News is not { Count: > 0 } || _chronicle == null)
        {
            yield break;
        }

        var heard = s.News.Select(id => _chronicle.Find(e => e.Id == id)).Where(e => e != null)
            .OrderByDescending(e => pm != null && e.Player == pm.Serial.Value)
            .ThenByDescending(e => e.Weight)
            .ThenByDescending(e => e.Last)
            .Take(Math.Max(1, D.ChronicleTold));

        foreach (var e in heard)
        {
            yield return $"You heard {NewsAgo(e.Last)} that {Inline(e.Text)} You didn't see it yourself.";
        }
    }

    // A headline inside a sentence: "A riot..." becomes "a riot...", but a name keeps its capital. Every first letter
    // was lowered until 2026-10-28, so the model read "test took the throne" and "lord Bruno", and said "lord Test".
    private static string Inline(string text) =>
        text.StartsWith("A ", StringComparison.Ordinal) || text.StartsWith("An ", StringComparison.Ordinal) ||
        text.StartsWith("The ", StringComparison.Ordinal) || text.StartsWith("That ", StringComparison.Ordinal)
            ? char.ToLowerInvariant(text[0]) + text[1..]
            : text;

    /// <summary>For a chat between townsfolk: a few pieces of news this one might pass on.</summary>
    public static string NewsForChat(Mobile npc)
    {
        var lines = NewsLines(npc, null).Take(2).ToList();
        return lines.Count == 0 ? "" : " " + string.Join(" ", lines);
    }

    // In days and nights of Britannia (two hours each), as townsfolk count them.
    private static string NewsAgo(DateTime when)
    {
        var days = (Core.Now - when).TotalMinutes / Math.Max(1, D.ChronicleDayMinutes);

        return days < 1 ? "today" : days < 2 ? "yesterday" : days < 4 ? "a couple of days ago" : "some days ago";
    }

    private static void SaveChronicle()
    {
        _chronicleDirty = false;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ChroniclePath)!);
            File.WriteAllText(ChroniclePath, JsonSerializer.Serialize(Entries(), VoiceLink.Options));
        }
        catch (Exception ex)
        {
            logger.Error(ex, "GTUO: the chronicle could not be saved");
        }
    }
}

/// <summary>An entry in the Chronicle (Chronicle.cs).</summary>
public sealed class ChronicleEntry
{
    public string Id { get; set; }
    public DateTime When { get; set; }
    public string Kind { get; set; }
    public string Text { get; set; }

    /// <summary>The player it is about, by serial; 0 for none.</summary>
    public uint Player { get; set; }

    /// <summary>1 news, 2 significant (read more, kept twice as long).</summary>
    public int Weight { get; set; }

    /// <summary>What hearing of it does to a reader's regard for the player.</summary>
    public int Regard { get; set; }

    /// <summary>Proclaimed (a tax, a throne taken): spreads without witnesses.</summary>
    public bool Public { get; set; }

    /// <summary>Those who saw it (by person id), less any its doer paid off.</summary>
    public List<string> Witnesses { get; set; }

    /// <summary>No witness left to tell it: not spread.</summary>
    public bool Hushed { get; set; }

    /// <summary>A story's last event (Editor.cs); a single event's time.</summary>
    public DateTime Last { get; set; }

    /// <summary>The events in it: one, or a story's many (Editor.cs).</summary>
    public List<ChronicleMember> Members { get; set; }

    /// <summary>The player's name it is about, for a story's headline; and the editor's word for its means.</summary>
    public string Culprit { get; set; }

    public string Detail { get; set; }
}
