using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.Commands;
using Server.Items;
using Server.Logging;
using Server.Mobiles;
using Server.Mordhuo.Combat;
using Server.Targeting;

namespace Server.Gtuo;

/// <summary>
///     G1 (GTUO.md 11): townsfolk who talk. A persona is attached to an ordinary NPC (no type of GTUO's own
///     is ever saved, so a world runs without GTUO.dll). Spoken to, it faces the speaker and answers: from
///     the router when the line is a common one (7.1a), otherwise from the voice broker, with fillers while
///     it thinks (7.3), clauses paced for reading, and one validated action (7.4). With nobody to talk to,
///     it calls out to passers-by (7.1b). Everything here is deterministic; the model only writes lines.
/// </summary>
public static partial class Talkers
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Talkers));

    private static readonly Dictionary<Mobile, Talker> _talkers = [];

    // Persistent townsfolk not in the world now: killed, or missing from the save loaded. Kept in
    // attachments.json all the same, so a restart from a save older than the death brings the persona and
    // memories back with the mobile (2026-10-18: Mirabel, killed in a rampage, came back from the 11:20 save
    // at an 11:37 restart, but her attachment was already gone, and she was a voiceless Actor).
    private static readonly Dictionary<uint, Attachment> _dormant = [];
    private static readonly Dictionary<int, Talker> _pending = [];
    private static readonly Dictionary<int, (Talker Who, string Player, string Answer)> _recalls = [];
    private static readonly List<Mobile> _gone = [];
    private static readonly Dictionary<Mobile, long> _lastSpoke = [];
    private static int _nextRequest;

    // A vendor's own trade words go to the vendor, not the persona.
    private static readonly Regex VendorWords = new(@"\b(buy|sell|vendor|bank|balance|hire|train)\b", RegexOptions.IgnoreCase);

    private static readonly HashSet<string> Actions =
        ["none", "end", "follow", "flee", "call_guards", "shove_and_leave", "lead_to", "give_quest", "advance_quest"];

    // Not under Saves/: every world save moves that folder into Backups/, which took the file with it.
    private static string AttachmentsPath => Path.Combine(Core.BaseDirectory, "GTUO", "attachments.json");

    private static GtuoSettings S => GtuoSettings.Current;

    public static void Initialize()
    {
        GtuoSettings.Load();
        CommandSystem.Register("GtuoAttach", AccessLevel.GameMaster, OnAttachCommand);
        CommandSystem.Register("GtuoDetach", AccessLevel.GameMaster, OnDetachCommand);
        CommandSystem.Register("GtuoTalker", AccessLevel.GameMaster, OnTalkerCommand);
        CommandSystem.Register("GtuoReload", AccessLevel.GameMaster, OnReloadCommand);
        CommandSystem.Register("GtuoStatus", AccessLevel.GameMaster, OnStatusCommand);
        EventSink.Speech += e => Safe(() => OnSpeech(e), "speech");
        EventSink.AggressiveAction += e => Safe(() => OnAggression(e), "attack");
        Server.Mordhuo.Combat.MordhuoMagic.BeneficialCast = (caster, target, spell) => Safe(() => OnBeneficial(caster, target, spell), "spell");
        Server.Mordhuo.MordhuoGifts.GoldGiven = (from, npc, gold) =>
        {
            var taken = false;
            Safe(() => taken = Walkers.GoldGiven(from, npc, gold), "gift");
            return taken;
        };
        LoadAttachments();
        VoiceLink.Start(S.BrokerHost, S.BrokerPort);
        Timer.StartTimer(TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(100), Tick);
    }

    /// <summary>GTUO must never take the shard down (§3a): a fault in its handlers is logged and dropped.</summary>
    internal static void Safe(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            logger.Error(ex, "GTUO: {What} failed", what);
        }
    }

    // ------------------------------------------------------------------ hearing

    private static void OnSpeech(SpeechEventArgs e)
    {
        if (e.Mobile is PlayerMobile)
        {
            _lastSpoke[e.Mobile] = Core.TickCount;
        }

        if (e.Mobile is not PlayerMobile pm || e.Blocked || pm.Map == null || string.IsNullOrWhiteSpace(e.Speech))
        {
            return;
        }

        // A ghost speaking: the living hear only a moan, if they can see it at all (Sightings.cs).
        if (!pm.Alive)
        {
            GhostSpeaks(pm);
            return;
        }

        // A performer's lines aren't talk to the townsfolk while they're hushed around them (Hush); nor is a line
        // the Viceroy takes (a rate set or asked for: Kern answered "0%" too, 2026-10-27).
        if (Hush.Ignores(pm) || Thrones.ViceroyTakes(pm, e.Speech) || Walkers.CrierTakes(pm, e.Speech))
        {
            return;
        }

        var text = e.Speech.Trim();

        if (text.Length > S.MaxPlayerLineLength)
        {
            text = text[..S.MaxPlayerLineLength];
        }

        // Who hears it. A line naming anyone on screen (townsperson or player, not the speaker) is for that
        // one: a townsperson named and near answers, everyone else carries on, the one already talking with
        // the player included (Captain, 2026-10-18). Naming no one: the one already in conversation with
        // the player (a little further off is fine, LeaveRangeTiles), else the nearest.
        var addressed = false;

        foreach (var m in pm.Map.GetMobilesInRange(pm.Location, S.NameHeardTiles))
        {
            if (m != pm && m.Alive && !m.Hidden && Names(m.Name, text))
            {
                addressed = true;
                break;
            }
        }

        // The ruler's command to stand down carries like a shout, where other talk carries a few tiles.
        if (CommandHearer(pm, text, addressed) is { } commanded)
        {
            Hear(commanded, pm, text, $"a command, {(int)pm.GetDistanceToSqrt(commanded.Npc)} tiles");
            return;
        }

        Talker named = null, partner = null, nearest = null;
        double namedDistance = double.MaxValue, nearestDistance = double.MaxValue;

        foreach (var m in pm.Map.GetMobilesInRange(pm.Location, Math.Max(S.TalkRangeTiles, S.LeaveRangeTiles)))
        {
            if (!_talkers.TryGetValue(m, out var t) || !m.Alive || MordhuoCombat.IsDown(m) || !pm.InLOS(m))
            {
                continue;
            }

            var d = pm.GetDistanceToSqrt(m);
            var inTalkRange = pm.InRange(m, S.TalkRangeTiles);

            if (t.Partner == pm)
            {
                partner = t;
            }

            if (Names(m.Name, text) && d < namedDistance)
            {
                named = t;
                namedDistance = d;
            }

            if (inTalkRange && d < nearestDistance)
            {
                nearest = t;
                nearestDistance = d;
            }
        }

        // Spoken to someone else by name: not for any townsperson here.
        if (addressed && named == null)
        {
            logger.Debug("GTUO: {Name} spoke to someone not near enough to hear: \"{Text}\"", pm.Name, text);
            return;
        }

        var best = named ?? partner ?? nearest;

        if (best == null || best.Npc is BaseVendor && VendorWords.IsMatch(text))
        {
            logger.Debug("GTUO: nobody takes up {Name}'s \"{Text}\"", pm.Name, text);
            return;
        }

        // Turned to someone else by name: the last one is done with.
        if (partner != null && partner != best && partner.RequestId == 0)
        {
            EndConversation(partner, $"{pm.Name} turned to {best.Npc.Name}");
        }

        var why = best == named ? "named" : best == partner ? "already talking" : "nearest";
        Hear(best, pm, text, $"{why}, {(int)pm.GetDistanceToSqrt(best.Npc)} tiles");
    }

    // The nearest townsperson who can see the ghost hears it moan, as a deed put to them, and answers in character.
    private static void GhostSpeaks(PlayerMobile ghost)
    {
        Talker best = null;
        var bestDistance = double.MaxValue;

        // A moan carries further than talk (2 tiles was out of reach of a townsperson a step off), and whoever is
        // already talking with the ghost keeps hearing it.
        foreach (var m in ghost.Map.GetMobilesInRange(ghost.Location, Math.Max(S.TalkRangeTiles, GhostHeardTiles)))
        {
            if (!_talkers.TryGetValue(m, out var t) || MordhuoCombat.IsDown(m) || !Walkers.SeesGhost(m, ghost))
            {
                continue;
            }

            var d = t.Partner == ghost ? -1 : ghost.GetDistanceToSqrt(m);

            if (d < bestDistance)
            {
                best = t;
                bestDistance = d;
            }
        }

        if (best != null)
        {
            Hear(best, ghost, $"(the ghost of {ghost.Name} moans at you, wordless)", "a ghost");
        }
    }

    private const int GhostHeardTiles = 4;

    // Honorifics, and names that are everyday words too ("will you...", "may I..."): never taken as an address.
    private static readonly HashSet<string> NotNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "old", "young", "lord", "lady", "sir", "viceroy", "master", "mistress", "will", "may", "hope", "rose",
        "mark", "bill", "faith", "grace", "joy", "art", "page", "frank", "sky", "summer", "june", "april", "august",
        "dawn", "eve", "fern", "iris", "ivy", "lily", "ruby", "pearl", "sunny", "rich", "chase", "hunter", "mason",
        "carter", "cook", "baker", "guy", "jack", "ray", "sage", "autumn", "star", "honey", "crystal", "amber", "ash",
        "glen", "dale", "rock", "stone", "wolf", "bear", "fox", "hawk", "robin", "wren", "jay", "lark", "max", "earl",
        "duke", "king", "prince", "major", "miles", "pat", "sue", "kit", "dot", "gene", "sandy", "rusty", "rocky",
        "colt", "buck", "chip", "cliff", "drew", "gale", "holly", "heath", "misty", "penny", "rain", "reed", "river",
        "rowan", "sterling", "storm", "true", "val", "wade", "ward", "west", "winter", "noel", "angel", "bliss",
        "cherry", "clay", "destiny", "harmony", "hazel", "patience", "prudence", "raven", "temperance", "verity",
        "victory", "can", "bud", "sonny", "tim", "lou", "nick", "don"
    };

    // The line names them: a word of their name (bar honorifics and everyday words), as a whole word.
    internal static bool Names(string name, string text)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }

        foreach (var word in name.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (word.Length < 3)
            {
                continue;
            }

            var w = Regex.Escape(word);

            // A name that is also a word ("will", "robin", "holly") counts only when plainly said to them: first,
            // before a comma or a cry ("Will, what news?"), or last, after a comma ("What news, Will?"). It never
            // counted, so a townsperson called Will could not be spoken to by name at all (the stage's takes, 2026-10-28).
            if (NotNames.Contains(word)
                    ? Regex.IsMatch(text, $@"^\W*{w}\s*[,!:;]|,\s*{w}\W*$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                    : Regex.IsMatch(text, $@"(?<![\w']){w}(?![\w])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            {
                return true;
            }
        }

        return false;
    }

    // A beneficial spell on a townsperson (Captain, 2026-10-24: "a spell cast on an NPC should be reacted to like
    // other interesting events: while they already react to damage, buffs yield no response"): remembered, and
    // answered as something done to them, the way a line said to them is, mood and all (a kindness can calm).
    private static void OnBeneficial(Mobile caster, Mobile target, Server.Spells.Spell spell)
    {
        if (caster is not PlayerMobile { Alive: true } pm || !_talkers.TryGetValue(target, out var t) || Hush.Ignores(pm))
        {
            return;
        }

        var name = spell?.Name ?? "a spell";
        AddMemory(t, $"{pm.Name} cast {name} on you.");
        Walkers.Kindness(target, pm);
        Hear(t, pm, $"({pm.Name} casts {name} on you)", "spell");
    }

    // A throne's holder commanding a stand-down (CommandPattern: the fixed English list, not the model) is heard as far
    // as a shout (Captain, 2026-10-30): by the townsperson named in it, else the nearest riled, fighting or running, within
    // NameHeardTiles and in sight. A named one past LeaveRangeTiles used to be dropped unheard, so a command across a
    // fight was lost (tuning/OBSERVE.md 3.3). Null when it isn't such a command, or nobody stirred is there to hear it.
    private static Talker CommandHearer(PlayerMobile pm, string text, bool addressed)
    {
        if (S.Command?.IsMatch(text) != true || !Thrones.IsRuler(pm))
        {
            return null;
        }

        Talker best = null;
        var bestDistance = double.MaxValue;

        foreach (var m in pm.Map.GetMobilesInRange(pm.Location, S.NameHeardTiles))
        {
            if (!_talkers.TryGetValue(m, out var t) || !m.Alive || !Tempers.Stirred(m) || addressed && !Names(m.Name, text) ||
                !pm.InLOS(m))
            {
                continue;
            }

            var d = pm.GetDistanceToSqrt(m);

            if (d < bestDistance)
            {
                best = t;
                bestDistance = d;
            }
        }

        return best;
    }

    // A deed put to a townsperson as a line, in parentheses (OnBeneficial): answered, not recalled.
    private static bool IsDeed(string line) => line is { Length: > 2 } && line[0] == '(' && line[^1] == ')';

    private static void Hear(Talker t, PlayerMobile pm, string text, string why)
    {
        var now = Core.TickCount;
        Trace.Note(t.Npc, pm, "heard", $"hears {pm.Name} ({why}): \"{text}\"");

        // A player cutting into a chat between townsfolk: this one turns to them, the other hangs about a
        // little and goes on (Ruling 38). A chat line still being written is let go.
        if (t.Chat != null)
        {
            Trace.Note(t.Npc, pm, "heard", $"breaks off a chat with {t.Chat.Other(t).Npc.Name} for {pm.Name}");
            EndChat(t.Chat, t);

            if (t.RequestId != 0)
            {
                _pending.Remove(t.RequestId);
                t.RequestId = 0;
            }

            t.Clauses.Clear();
        }

        // Busy with someone else.
        if (t.Partner != null && t.Partner != pm)
        {
            if (now - t.LastBusy >= 5000)
            {
                t.LastBusy = now;
                Say(t, Persona.Pick(t.Persona.Busy) ?? "I'm speaking with someone.");
            }

            Trace.Note(t.Npc, pm, "heard", $"lets it go: busy with {t.Partner.Name}");
            return;
        }

        // Still answering, or spoken to again too soon: the line is let go.
        if (t.RequestId != 0 || t.Clauses.Count > 0 || t.Partner == pm && now - t.LastTurn < S.TurnCooldownMs)
        {
            Trace.Note(
                t.Npc, pm, "heard",
                t.RequestId != 0 ? "lets it go: still thinking of an answer"
                : t.Clauses.Count > 0 ? "lets it go: still speaking"
                : $"lets it go: under {S.TurnCooldownMs} ms since the last turn"
            );
            return;
        }

        Engage(t, pm);
        t.LastTurn = now;
        t.LastHeard = now;

        // An apology for a stray blow, and a lord's command to stand down, are answered by rule (Influence.cs).
        if (!IsDeed(text) && S.Apology?.IsMatch(text) == true && Walkers.ForgiveAccident(t.Npc, pm))
        {
            var line = Persona.Pick(Walkers.Config.Defaults.Forgive);
            Say(t, line);
            Remember(t, text, "action: none\nsay: " + line + "\nmood: calm");
            AddMemory(t, $"{pm.Name} said sorry for a stray blow, and you forgave it.");
            Tempers.Forgive(t.Npc, pm);
            return;
        }

        if (!IsDeed(text) && S.Command?.IsMatch(text) == true && Walkers.LordsWord(t.Npc, pm))
        {
            return;
        }

        // In danger, the scripted pleasantries don't apply: every line goes to the model with the situation,
        // or, with no broker, gets a cry for help.
        var danger = InDanger(t);
        var intent = danger ? null : MatchIntent(WithoutAddress(t, text));

        if (danger && !VoiceLink.Connected)
        {
            var cry = Persona.Pick(t.Persona.Attacked) ?? Persona.Pick(t.Persona.Fallback) ?? "Help!";
            Say(t, cry);
            Remember(t, text, "action: none\nsay: " + cry + "\nmood: calm");
            Trace.Note(t.Npc, pm, "answer", $"cries out (in danger, no broker): \"{cry}\"");
            return;
        }

        if (intent != null && t.Persona.Router.TryGetValue(intent, out var lines) && lines.Length > 0)
        {
            var line = Persona.Pick(lines);
            Say(t, line);
            Remember(t, text, "action: none\nsay: " + line + "\nmood: calm");
            Trace.Note(t.Npc, pm, "answer", $"answers by router ({intent}): \"{line}\"");

            if (intent == "farewell")
            {
                Walkers.StopEscort(t.Npc, null, $"{pm.Name} said farewell");
                StopFixedFollow(t);
                EndConversation(t, "farewell");
            }

            return;
        }

        if (!VoiceLink.Connected)
        {
            var line = Persona.Pick(t.Persona.Fallback) ?? "Hm.";
            Say(t, line);
            Remember(t, text, "action: none\nsay: " + line + "\nmood: calm");
            Trace.Note(t.Npc, pm, "answer", $"answers from its fallback lines (no broker): \"{line}\"");
            return;
        }

        Trace.Note(
            t.Npc, pm, "answer",
            $"asks the model{(danger ? " (in danger: the router skipped)" : intent != null ? $" (intent {intent} has no router line)" : "")}",
            journal: false
        );

        var id = ++_nextRequest;
        t.RequestId = id;
        t.ChatRequest = false;
        t.RequestStarted = now;
        t.FirstClause = false;
        t.Fillers = 0;
        t.Spoken = 0;
        t.Tainted = false;
        t.Kept.Clear();
        t.PlayerLine = text;
        _pending[id] = t;

        var history = new string[t.History.Count][];

        for (var i = 0; i < history.Length; i++)
        {
            history[i] = [t.History[i].Player, t.History[i].Npc];
        }

        VoiceLink.Send(
            new TalkRequest
            {
                Id = id,
                Conv = t.Npc.Serial.Value.ToString(),
                Name = t.Persona.Name,
                // Lord British and Mondain mean whoever holds their rooms now (Thrones).
                Card = Thrones.Rename(string.IsNullOrEmpty(t.Persona.Rules) ? t.Persona.Card : $"{t.Persona.Card} {t.Persona.Rules}")
                       + Thrones.RulerGossip(t.Persona),
                Scene = Thrones.Rename(t.Persona.Scene),
                Realm = Thrones.Realm(),
                History = history,
                Player = text,
                Sees = Situation(t, pm),
                Kind = "talk",
                Speaker = pm.Name,
                Actions = ActionsFor(t)
            }
        );
    }

    // ------------------------------------------------------------------ memory (7.5)

    // Something the townsperson will remember: written by a recall request after an exchange, or
    // recorded by the code itself (an attack, important: the last to be forgotten). Kept to
    // MaxMemories, saved with the attachment.
    private static void AddMemory(Talker t, string text, bool important = false, bool recalled = false, bool distinct = false)
    {
        text = text?.Trim();

        // Never internals or out-of-character talk; and from a recall, not small talk nor her own words.
        if (string.IsNullOrEmpty(text) || S.Unspeakable(text) ||
            recalled && (S.TrivialMemory?.IsMatch(text) == true ||
                         text.StartsWith(t.Persona.Name, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        if (text.Length > S.MaxMemoryLength)
        {
            text = text[..S.MaxMemoryLength];
        }

        // Much the same as something already kept: that one is replaced, so a slot isn't spent twice.
        var words = Words(text);

        for (var i = t.Memories.Count - 1; i >= 0; i--)
        {
            var old = Words(t.Memories[i].Text);
            var shared = 0;

            foreach (var w in words)
            {
                if (old.Contains(w))
                {
                    shared++;
                }
            }

            if (shared >= (distinct ? 1.0 : 0.6) * Math.Max(1, Math.Max(words.Count, old.Count)))
            {
                important |= t.Memories[i].Important;
                t.Memories.RemoveAt(i);
            }
        }

        t.Memories.Add(new Memory { When = Core.Now, Text = text, Important = important });

        // Full: the oldest ordinary memory goes; an attack only when nothing else is left to forget.
        while (t.Memories.Count > S.MaxMemories)
        {
            var drop = t.Memories.FindIndex(m => !m.Important);
            t.Memories.RemoveAt(drop >= 0 ? drop : 0);
        }

        Trace.Note(t.Npc, t.Partner, "memory", $"remembers{(important ? " (important)" : "")}: {text}");
        SaveAttachments();
    }

    // A memory whose words come from the townsperson's answer far more than from what the player said.
    private static bool MostlyTheirOwnWords(string memory, string player, string answer)
    {
        var words = Words(memory);
        var fromPlayer = 0;
        var fromAnswer = 0;
        var playerWords = Words(player ?? "");
        var answerWords = Words(answer ?? "");

        foreach (var w in words)
        {
            fromPlayer += playerWords.Contains(w) && !answerWords.Contains(w) ? 1 : 0;
            fromAnswer += answerWords.Contains(w) && !playerWords.Contains(w) ? 1 : 0;
        }

        return fromAnswer >= 3 && fromAnswer >= 2 * Math.Max(1, fromPlayer);
    }

    private static HashSet<string> Words(string text)
    {
        var words = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match m in Regex.Matches(text, "[A-Za-z']{3,}"))
        {
            words.Add(m.Value);
        }

        return words;
    }

    internal static string Ago(DateTime when)
    {
        var span = Core.Now - when;

        return span.TotalMinutes < 2 ? "just now"
            : span.TotalMinutes < 15 ? "a few minutes ago"
            : span.TotalHours < 1 ? "within the hour"
            : span.TotalHours < 6 ? "earlier today"
            : span.TotalDays < 2 ? "yesterday"
            : "some days ago";
    }

    // What the townsperson can see right now, as plain sentences for the prompt's last layer (7.1 step 4):
    // who they're talking to, whether anyone has attacked them, their wounds, the speaker's weapon, name
    // colour and horse. True things only, read off the world, so the model answers the moment it's in.
    private static string Situation(Talker t, PlayerMobile pm)
    {
        var npc = t.Npc;
        var lines = new List<string> { $"You are speaking with {pm.Name}." };

        // Everyone knows their ruler on sight (Captain, 2026-10-27): Neva threatened to report Test to "Lord Test".
        if (Thrones.RulerLine(pm) is { } ruler)
        {
            lines.Add(ruler);
        }

        // What they think of the speaker, and the tax (Influence.cs); a monster at the speaker's heel, and the dead
        // they have seen (Sightings.cs).
        lines.AddRange(Walkers.InfluenceLines(npc, pm));

        if (Walkers.CompanionLine(npc, pm) is { } companion)
        {
            lines.Add(companion);
        }

        if (Walkers.DeadLine(npc, pm) is { } dead)
        {
            lines.Add(dead);
        }

        if (Walkers.GhostLine(pm) is { } ghost)
        {
            lines.Add(ghost);
        }

        // The news they have heard (Chronicle.cs), as hearsay.
        lines.AddRange(Walkers.NewsLines(npc, pm));

        if (Walkers.GrudgeLine(npc, pm, Ago) is { } grudge)
        {
            lines.Add(grudge);
        }
        var attackedRecently = t.LastAttacker != null && Core.Now - t.LastAggression < TimeSpan.FromSeconds(S.DangerSeconds);

        if (attackedRecently)
        {
            var ago = (int)(Core.Now - t.LastAggression).TotalSeconds;
            var when = ago < 10 ? "just now" : $"{ago} seconds ago";
            lines.Add(t.LastAttacker == pm ? $"{pm.Name} attacked you {when}!" : $"{t.LastAttacker.Name} attacked you {when}!");
        }

        if (t.FleeFrom != null)
        {
            lines.Add("You are running for your life.");
        }
        else if (npc.Combatant is Mobile foe)
        {
            lines.Add(foe == pm ? $"You are fighting {pm.Name}." : $"You are fighting {foe.Name}.");
        }

        var health = npc.HitsMax > 0 ? npc.Hits / (double)npc.HitsMax : 1.0;

        if (health < 0.25)
        {
            lines.Add("You are badly wounded and fear you will die.");
        }
        else if (health < 0.6)
        {
            lines.Add("You are hurt and bleeding.");
        }

        if (pm.Warmode && pm.Weapon is Item weapon and not Fists)
        {
            lines.Add($"{pm.Name} holds a {weapon.Name ?? weapon.ItemData.Name} ready to strike.");
        }

        if (pm.Murderer)
        {
            lines.Add($"{pm.Name} is a known murderer.");
        }
        else if (pm.Criminal)
        {
            lines.Add($"{pm.Name} is a known criminal.");
        }

        if (pm.Mounted)
        {
            lines.Add($"{pm.Name} is on horseback.");
        }

        // What she remembers, as facts of the moment: placed here, a small model uses them (named the
        // culprit 5 of 5 times), where a separate list was 2 of 5 (7.5).
        foreach (var memory in t.Memories)
        {
            var ago = Ago(memory.When);
            lines.Add($"{char.ToUpperInvariant(ago[0])}{ago[1..]}, {memory.Text}");
        }

        return string.Join(" ", lines);
    }

    private static bool InDanger(Talker t) =>
        t.Npc.Combatant != null ||
        t.LastAttacker != null && Core.Now - t.LastAggression < TimeSpan.FromSeconds(S.DangerSeconds) ||
        t.Npc.HitsMax > 0 && t.Npc.Hits < t.Npc.HitsMax * 0.6;

    // Attacked: every hostile act on a townsperson arrives here (EventSink.AggressiveAction), whoever
    // struck first. (Reading Mobile.Aggressors missed a trample: a fleeing NPC had been made the
    // trampler's combatant, so ModernUO counted his blow as retaliation and listed no new aggressor.)
    // Attack events raised while one is being handled (the attacked answering, or answered) are let go:
    // GTUO never feeds a chain of them.
    private static int _aggressionDepth;

    private static void OnAggression(AggressiveActionEventArgs e)
    {
        // Every blow, on anyone or anything: a player's stray is judged by what else they struck, and who started a
        // quarrel decides what is self-defence (Influence.cs).
        // A follower's blow makes its master harmful to the victim too (UO's flagging, BaseCreature.DoHarmful): that echo
        // is the follower's deed, judged as such (Sightings.cs), not a blow of the master's own.
        if (Walkers.PetEcho(e.Aggressor, e.Aggressed))
        {
            return;
        }

        Walkers.NoteHarm(e.Aggressor, e.Aggressed);
        var defending = Walkers.Defending(e.Aggressor, e.Aggressed);
        Walkers.FollowerHarm(e.Aggressor, e.Aggressed, defending);

        if (_aggressionDepth > 0)
        {
            return;
        }

        _aggressionDepth++;

        try
        {
            HandleAggression(e, defending);
        }
        finally
        {
            _aggressionDepth--;
        }
    }

    private static void HandleAggression(AggressiveActionEventArgs e, bool defending)
    {
        var attacker = e.Aggressor;

        // A practice arena's swinging dummy clipping a passer-by is no attack worth a cry.
        if (attacker == null || attacker == e.Aggressed || attacker is Server.Mordhuo.TrainingDummy ||
            !_talkers.TryGetValue(e.Aggressed, out var t) || t.Npc.Deleted)
        {
            return;
        }

        // A player answering a townsperson who started it: no attack to cry about or remember, no grudge or crime; it
        // still angers them.
        if (defending && attacker.Player)
        {
            if (Tempers.Applies(t.Npc))
            {
                Tempers.Hit(t.Npc, attacker, true);
            }

            return;
        }

        var first = t.LastAttacker != attacker || Core.Now - t.LastAggression > TimeSpan.FromSeconds(S.DangerSeconds);
        t.LastAggression = Core.Now;
        t.LastAttacker = attacker;
        t.Npc.CantWalk = t.WasCantWalk;

        var now = Core.TickCount;

        // The gap holds across attackers too: in a riot they change with every blow.
        if (!t.Cried || now - t.LastCry >= S.AttackedCryGapMs)
        {
            t.Cried = true;
            t.LastCry = now;
            Cry(t, Persona.Pick(t.Persona.Attacked));
        }

        if (first)
        {
            // Why the attacker swung, when it is a townsperson with a fight of its own: at this one, or a stray
            // meant for another (2026-10-28: "Christoph attacked by Hailey" said nothing of Hailey's fight with Test).
            var why = Tempers.FightingWhy(attacker) is { } w
                ? $"; {attacker.Name} {(Tempers.TargetOf(attacker) == t.Npc ? "means it" : "meant it for another")}: {w}"
                : "";
            Trace.Note(
                t.Npc, attacker, "attacked",
                $"attacked by {attacker.Name} (reaction {t.Persona.Reaction ?? "none"}; " +
                $"{(Tempers.Applies(t.Npc) ? "its temper decides, fight or run"
                    : string.Equals(t.Persona.Reaction, "meek", StringComparison.OrdinalIgnoreCase) ? "runs" : "its AI answers")}{why})"
            );
            // A follower's attack is remembered by what is known of whose it is (Sightings.cs).
            if (Walkers.MasterOf(attacker) == null)
            {
                AddMemory(t, $"{attacker.Name} attacked you.", true);
            }
        }

        // A meek persona runs from the attacker instead of fighting (8.2): from the next tick, never inside
        // this event. Starting to run clears the AI's combatant; the AI sets it again, which ModernUO counts
        // as an attack back, and two townsfolk so caught (a swing that clipped a bystander) answered each
        // other until the stack overflowed and the shard died (2026-10-18).
        // With tempers (Tempers.cs) the half-second tick decides, fight or run, from the rage this adds.
        if (Tempers.Applies(t.Npc))
        {
            Tempers.Hit(t.Npc, attacker);
        }
        else if (string.Equals(t.Persona.Reaction, "meek", StringComparison.OrdinalIgnoreCase))
        {
            t.FleeAsked = attacker;
        }
    }

    // ------------------------------------------------------------------ a fixed townsperson walking along

    // Mirabel and her like stand in their own place: asked along, they walk with the player a while (no
    // routes: a step at a time toward them), then go back to that place (Captain, 2026-10-18).
    private static bool FollowFixed(Talker t, Mobile player)
    {
        // A shopkeeper never leaves the shop: the inn, the smithy, the bank must always have someone behind
        // the counter (Captain, 2026-10-18). Killed, its spawner brings another in 5-10 minutes.
        if (player == null || t.Npc.Deleted || !t.Npc.Alive || t.Npc is BaseVendor)
        {
            return false;
        }

        if (t.FollowWho == null && !t.ReturningHome)
        {
            t.FollowHome = t.Npc.Location;
        }

        t.FollowWho = player;
        t.ReturningHome = false;
        t.FollowUntil = Core.TickCount + S.FixedFollowSeconds * 1000L;
        t.NextFollowStep = Core.TickCount;
        Trace.Note(t.Npc, player, "escort", $"walks along with {player.Name} (a fixed townsperson: back to its place after)");
        return true;
    }

    private static void StopFixedFollow(Talker t, string why = null)
    {
        if (t.FollowWho == null)
        {
            return;
        }

        Trace.Note(t.Npc, t.FollowWho, "escort", $"stops walking with {t.FollowWho.Name}{(why != null ? ": " + why : "")}; back to its place");
        t.FollowWho = null;
        t.ReturningHome = true;
        t.HomeTries = 0;
    }

    private static void StepFixedFollow(Talker t, long now)
    {
        if (now - t.NextFollowStep < 0 || t.FleeFrom != null || t.FleeAsked != null)
        {
            return;
        }

        t.NextFollowStep = now + S.FixedFollowStepMs;
        var npc = t.Npc;

        if (t.FollowWho is { } player)
        {
            if (player.Deleted || !player.Alive || player.Map != npc.Map || !npc.InRange(player, 15) ||
                now - t.FollowUntil >= 0 || InDanger(t))
            {
                StopFixedFollow(
                    t,
                    InDanger(t) ? "in danger"
                    : now - t.FollowUntil >= 0 ? $"{S.FixedFollowSeconds} s are up"
                    : $"lost {player.Name}"
                );
                return;
            }

            if (!npc.InRange(player, 2))
            {
                StepToward(npc, player.Location);
            }
            else
            {
                npc.Direction = npc.GetDirectionTo(player);
            }

            return;
        }

        // Back to its place: a step at a time; lost on the way and out of every player's sight, it's simply
        // there again.
        if (npc.Location == t.FollowHome || npc.InRange(t.FollowHome, 0))
        {
            t.ReturningHome = false;
            return;
        }

        if (!StepToward(npc, t.FollowHome) && ++t.HomeTries > 20 && !PlayerNear(npc, 18))
        {
            npc.MoveToWorld(t.FollowHome, npc.Map);
            t.ReturningHome = false;
        }
    }

    private static bool StepToward(Mobile npc, Point3D goal)
    {
        if (npc.Frozen || npc.Paralyzed)
        {
            return false;
        }

        var cantWalk = npc.CantWalk;
        npc.CantWalk = false;

        try
        {
            var d = npc.GetDirectionTo(goal) & Direction.Mask;

            foreach (var turn in (ReadOnlySpan<int>)[0, 1, -1, 2, -2])
            {
                var dir = (Direction)(((int)d + turn + 8) % 8);

                if ((npc.Direction & Direction.Mask) != dir)
                {
                    npc.Direction = dir;
                }

                if (npc.Move(dir))
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            npc.CantWalk = cantWalk;
        }
    }

    // Running from a threat, driven here, not by the AI: the AI is paused and the threat is never made
    // its combatant, so a fleeing townsperson can't turn and swing at it. A tile at a time, away.
    private static void StartFlee(Talker t, Mobile threat)
    {
        if (threat == null || t.Npc is not BaseCreature bc)
        {
            return;
        }

        if (t.FleeFrom == null)
        {
            bc.AIObject?.Deactivate();
            Trace.Note(t.Npc, threat, "flee", $"runs from {threat.Name} (for up to {S.FleeSeconds} s, or 16 tiles)");
        }

        bc.Combatant = null;
        bc.Warmode = false;
        t.Npc.CantWalk = t.WasCantWalk;
        t.FleeFrom = threat;
        t.FleeUntil = Core.TickCount + S.FleeSeconds * 1000L;
    }

    private static void StepFlee(Talker t, long now)
    {
        var npc = t.Npc;
        var threat = t.FleeFrom;

        if (now - t.FleeUntil >= 0 || threat.Deleted || threat.Map != npc.Map || !threat.InRange(npc, 16))
        {
            Trace.Note(t.Npc, threat, "flee", $"stops running from {threat.Name}: {(now - t.FleeUntil >= 0 ? "time's up" : "far enough")}");
            t.FleeFrom = null;
            (npc as BaseCreature)?.AIObject?.Activate();
            return;
        }

        if (now - t.NextFleeStep < 0 || MordhuoCombat.IsDown(npc) || npc.Frozen || npc.Paralyzed)
        {
            return;
        }

        t.NextFleeStep = now + S.FleeStepMs;
        var away = (int)(threat.GetDirectionTo(npc) & Direction.Mask);

        foreach (var turn in new[] { 0, 1, -1, 2, -2 })
        {
            if (npc.Move((Direction)((away + turn + 8) % 8) | Direction.Running))
            {
                return;
            }
        }
    }

    // Players address a townsperson by name ("mirabel hello", "Garrick, where are you going?"): the
    // name is dropped before the router looks at the line.
    private static string WithoutAddress(Talker t, string text)
    {
        foreach (var name in new[] { t.Persona.Name, t.Persona.Name?.Split(' ')[^1] })
        {
            if (!string.IsNullOrEmpty(name) && text.StartsWith(name, StringComparison.OrdinalIgnoreCase) &&
                (text.Length == name.Length || !char.IsLetter(text[name.Length])))
            {
                return text[name.Length..].TrimStart(' ', ',', '!', '.', ':');
            }
        }

        return text;
    }

    private static string MatchIntent(string text)
    {
        foreach (var (name, pattern) in S.IntentPatterns)
        {
            if (pattern.IsMatch(text))
            {
                return name;
            }
        }

        return null;
    }

    // Stops, turns to face the speaker (7.1).
    private static void Engage(Talker t, PlayerMobile pm)
    {
        if (t.Partner != pm)
        {
            Trace.Note(t.Npc, pm, "talk", $"stops to talk with {pm.Name} ({t.Persona.Scene})", journal: false);
            t.Partner = pm;
            t.History.Clear();
            t.WasCantWalk = t.Npc.CantWalk;
        }

        t.Npc.CantWalk = true;
        t.Npc.Direction = t.Npc.GetDirectionTo(pm);
    }

    private static void EndConversation(Talker t, string why)
    {
        if (t.Partner == null)
        {
            return;
        }

        Trace.Note(t.Npc, t.Partner, "talk", $"done talking with {t.Partner.Name}: {why}", journal: false);
        t.Partner = null;
        t.History.Clear();
        t.Npc.CantWalk = t.WasCantWalk;
        t.NextCallout = Core.TickCount + CalloutDelayMs();
    }

    private static void Remember(Talker t, string player, string npc)
    {
        t.History.Add((player, npc));

        while (t.History.Count > S.MaxHistoryTurns)
        {
            t.History.RemoveAt(0);
        }
    }

    private static void Say(Talker t, string text)
    {
        if (string.IsNullOrEmpty(text) || Hush.Silenced(t.Npc))
        {
            return;
        }

        if (t.Partner != null)
        {
            t.Npc.Direction = t.Npc.GetDirectionTo(t.Partner);
        }

        // Scripted or written by the model: Lord British and Mondain are whoever holds their rooms.
        var said = Thrones.Rename(text);
        t.Npc.Say(said);

        if (Walkers.Config.Director.SpeechLog)
        {
            Trace.Note(t.Npc, t.Partner, "says", $"says: \"{said}\"");
        }
    }

    // ------------------------------------------------------------------ the broker's answers

    internal static void OnBrokerMessage(BrokerMessage m)
    {
        if (m.T == "recalled")
        {
            if (_recalls.Remove(m.Id, out var r) && !r.Who.Npc.Deleted && !string.IsNullOrWhiteSpace(m.Text))
            {
                // A memory made of the townsperson's own answer, credited to the player ("Test said he would
                // walk beside me", when Benson had said it): not what the player said, so not kept.
                if (MostlyTheirOwnWords(m.Text, r.Player, r.Answer))
                {
                    Trace.Note(r.Who.Npc, r.Who.Partner, "memory", $"would remember \"{m.Text}\": their own words, not kept");
                }
                else
                {
                    AddMemory(r.Who, m.Text, recalled: true);
                }
            }

            return;
        }

        if (!_pending.TryGetValue(m.Id, out var t) || t.Npc.Deleted)
        {
            return;
        }

        switch (m.T)
        {
            case "clause":
                {
                    t.FirstClause = true;

                    if (string.IsNullOrWhiteSpace(m.Text))
                    {
                        return;
                    }

                    // Out of character, or naming the game's internals (7.7): this clause and the rest of the
                    // answer are dropped. What was already said stands; with nothing said, a persona line.
                    if (!t.Tainted && S.Unspeakable(m.Text))
                    {
                        t.Tainted = true;
                        logger.Warning("GTUO: {Npc} said what it mustn't, dropped from here: {Text}", t.Npc.Name, m.Text);
                        Trace.Note(t.Npc, t.Partner, "answer", $"said what it mustn't, dropped from here (no action taken): \"{m.Text}\"", journal: false);
                    }

                    if (!t.Tainted)
                    {
                        if (t.Clauses.Count == 0 && Core.TickCount - t.NextClauseAt > 0)
                        {
                            t.NextClauseAt = Core.TickCount;
                        }

                        t.Clauses.Enqueue(m.Text.Trim());
                        t.Kept.Add(m.Text.Trim());
                    }

                    return;
                }
            case "done":
                {
                    _pending.Remove(m.Id);
                    t.RequestId = 0;
                    var wasChat = t.ChatRequest;
                    t.ChatRequest = false;

                    // What is actually said: the clauses kept, not the model's whole text.
                    var speech = string.Join(" ", t.Kept);

                    string actionNote = null;

                    if (speech.Length == 0)
                    {
                        t.Clauses.Clear();
                        speech = Persona.Pick(t.Persona.Fallback) ?? "Hm.";
                        Say(t, speech);
                        t.PendingAction = "none";
                        actionNote = $"nothing sayable came back; a fallback line, the model's {m.Action ?? "none"} not taken";
                    }
                    else
                    {
                        // An answer that went wrong keeps its words so far but takes no action.
                        t.PendingAction = t.Tainted ? "none" : ValidAction(t, m.Action);

                        if (t.PendingAction != (m.Action?.Trim() ?? "none"))
                        {
                            actionNote = t.Tainted
                                ? $"the model's {m.Action} not taken: the answer went out of character"
                                : $"the model's {m.Action} not allowed for this persona: taken as none";
                        }
                    }

                    // Riled (or calmed) by what was said to them (Tempers.cs): by the player, or in a chat, the other.
                    // Only a mood toward the speaker: anger at others the speaker told of (Shela, furious at Test's
                    // attackers, swung at Test; local, 2026-10-30) neither riles them at the speaker nor sours regard.
                    var mood = t.Tainted ? "calm" : m.Mood ?? "calm";
                    var atOthers = mood != "calm" && m.MoodAt == "others";
                    // In the history as the model writes it (talk.gbnf): toward the speaker by name, or others.
                    var speakerName = (t.Chat != null ? t.Chat.Other(t).Npc : t.Partner)?.Name ?? "speaker";
                    var moodLine = mood != "calm" && m.MoodAt is { Length: > 0 } at
                        ? $"{mood}, toward {(at == "others" ? "others" : speakerName)}"
                        : mood;

                    if (!atOthers && t.Chat != null)
                    {
                        Tempers.Mood(t.Npc, t.Chat.Other(t).Npc, mood);
                    }
                    else if (!atOthers && t.Partner != null)
                    {
                        Tempers.Mood(t.Npc, t.Partner, mood);
                        Walkers.MoodRegard(t.Npc, t.Partner, mood);
                    }

                    // A line in a chat between townsfolk: no action, no memory; handed to the other once spoken.
                    if (t.Chat != null)
                    {
                        t.PendingAction = "none";
                        t.ChatHandoff = speech;
                        t.History.Add((t.PlayerLine, $"action: none\nsay: {speech}\nmood: {moodLine}"));
                        var other = t.Chat.Other(t).Npc;
                        Trace.Note(
                            t.Npc, other, "chat",
                            $"to {other.Name} (chat): {speech}{(mood != "calm" ? $" (mood {moodLine})" : "")} ({Core.TickCount - t.RequestStarted} ms)"
                        );
                        return;
                    }

                    // A chat line answered after its chat had ended (one walked off, trouble came near): said, and that
                    // is all. It had been taken for a player's conversation with "no one" and kept in the talker's
                    // history, which the next player to speak to them then inherited (droplet, 2026-10-28: Connor
                    // answering Nevin's line about bread after their chat was over).
                    if (wasChat)
                    {
                        t.PendingAction = "none";
                        Trace.Note(t.Npc, null, "chat", $"(the chat over) {speech} ({Core.TickCount - t.RequestStarted} ms)");
                        return;
                    }

                    Remember(t, t.PlayerLine, $"action: {t.PendingAction}\nsay: {speech}\nmood: {moodLine}");

                    // What she keeps from it, decided by its own small request after she has spoken (7.5); not for a
                    // deed done to her, "(Bruno casts Bless on you)", which the code remembered as it was (the model
                    // had made it "Bruno said he cast a spell of Bless upon me").
                    if (!t.Tainted && t.Partner != null && !IsDeed(t.PlayerLine))
                    {
                        var recall = ++_nextRequest;
                        _recalls[recall] = (t, t.PlayerLine, speech);
                        VoiceLink.Send(
                            new RecallRequest
                            {
                                Id = recall,
                                Name = t.Persona.Name,
                                Card = Thrones.Rename(t.Persona.Card),
                                Speaker = t.Partner.Name,
                                Player = t.PlayerLine,
                                Answer = speech
                            }
                        );
                    }

                    Trace.Note(
                        t.Npc, t.Partner, "answer",
                        $"answers {t.Partner?.Name ?? "no one"} \"{t.PlayerLine}\" by model: [{t.PendingAction}] mood {moodLine}: {speech} " +
                        $"({Core.TickCount - t.RequestStarted} ms){(actionNote != null ? "; " + actionNote : "")}"
                    );

                    if (t.Clauses.Count == 0)
                    {
                        ApplyAction(t);
                    }

                    return;
                }
            case "error":
                {
                    GiveUp(t);
                    return;
                }
        }
    }

    internal static void OnBrokerLost()
    {
        logger.Information("GTUO: voice broker disconnected");

        foreach (var t in new List<Talker>(_pending.Values))
        {
            GiveUp(t);
        }
    }

    private static void GiveUp(Talker t)
    {
        _pending.Remove(t.RequestId);
        t.RequestId = 0;
        t.Clauses.Clear();

        // A chat that lost its line just ends: neither has anything more to say.
        if (t.Chat != null)
        {
            EndChat(t.Chat, null);
            return;
        }

        var line = Persona.Pick(t.Persona.GiveUp) ?? "Forgive me, I've lost my thought.";
        Say(t, line);
        Remember(t, t.PlayerLine, "action: none\nsay: " + line + "\nmood: calm");
        Trace.Note(
            t.Npc, t.Partner, "answer",
            $"gives up on \"{t.PlayerLine}\" after {Core.TickCount - t.RequestStarted} ms (no answer, or the broker failed): \"{line}\""
        );
    }

    // The action line, held to what this persona may do (7.4); anything else is spoken as none.
    private static string ValidAction(Talker t, string action)
    {
        action = action?.Trim() ?? "none";
        var verb = action.Split(' ', 2)[0];

        if (!Actions.Contains(verb) || Array.IndexOf(ActionsFor(t), verb) < 0)
        {
            return "none";
        }

        return action;
    }

    /// <summary>
    ///     What this townsperson can actually do, offered to the model as the only choices: a shopkeeper never
    ///     leaves the shop; only a walker of the Director's knows the routes to lead by; quests only for a
    ///     persona that has one; the shove only where the card allows it.
    /// </summary>
    private static string[] ActionsFor(Talker t)
    {
        var list = new List<string> { "none", "end", "flee", "call_guards" };

        if (t.Npc is not BaseVendor)
        {
            list.Add("follow");

            if (Walkers.IsWalker(t.Npc))
            {
                list.Add("lead_to");
            }
        }

        if (t.Persona.Rules?.Contains("give_quest", StringComparison.Ordinal) == true)
        {
            list.Add("give_quest");
            list.Add("advance_quest");
        }

        if (t.Persona.AllowShove)
        {
            list.Add("shove_and_leave");
        }

        return [..list];
    }

    // G1 acts on what needs no world beyond the conversation; following, leading and quests come with the
    // place graph and the scene runtime (G2, G3), and are logged meanwhile.
    private static void ApplyAction(Talker t)
    {
        var action = t.PendingAction;
        t.PendingAction = null;

        if (action == null || action == "none")
        {
            return;
        }

        switch (action.Split(' ', 2)[0])
        {
            case "flee":
                {
                    // Runs from whoever it was talking to, as an attacked meek persona does (StartFlee).
                    var threat = t.Partner;
                    EndConversation(t, "action flee");
                    StartFlee(t, threat);
                    break;
                }
            case "end":
            case "call_guards":
                {
                    Walkers.StopEscort(t.Npc, null, $"action {action}");
                    StopFixedFollow(t, $"action {action}");
                    EndConversation(t, $"action {action}");
                    break;
                }
            case "lead_to":
            case "follow":
                {
                    // A walker of the Director's takes them there, or walks along with them. One standing in
                    // its own place (Mirabel) walks along with them, then back to its place. A lead with no
                    // way there walks along with them instead: "Come along then" never leaves anyone standing.
                    var partner = t.Partner;

                    if (partner == null)
                    {
                        Trace.Note(t.Npc, null, "act", $"would {action}, but nobody is with it now");
                        break;
                    }

                    if (action.StartsWith("follow"))
                    {
                        if (!Walkers.Follow(t.Npc, partner) && !FollowFixed(t, partner))
                        {
                            Trace.Note(t.Npc, partner, "act", $"would follow {partner.Name}, but can't leave its place (a shopkeeper, or not a walker)");
                        }

                        break;
                    }

                    var tag = action.Split(' ', 2) is [_, var placeTag] ? placeTag : null;

                    if (Walkers.Lead(t.Npc, partner, tag, out var why))
                    {
                        break;
                    }

                    // Already leading them somewhere: a lead that can't start keeps the one under way, rather than
                    // turning the guide into a follower (Odelia, 2026-10-19: "lead the way" mid-lead had her
                    // following the Captain about).
                    if (Walkers.IsLeading(t.Npc, partner, out var leadingTo))
                    {
                        Trace.Note(t.Npc, partner, "act", $"lead_to {tag} failed ({why}): keeps leading {partner.Name} to {leadingTo}");
                    }
                    else if (Walkers.Follow(t.Npc, partner) || FollowFixed(t, partner))
                    {
                        Trace.Note(t.Npc, partner, "act", $"lead_to {tag} failed ({why}): walks along with {partner.Name} instead");
                    }
                    else
                    {
                        Trace.Note(t.Npc, partner, "act", $"lead_to {tag} failed ({why}), and it can't walk along either");
                    }

                    break;
                }
            case "shove_and_leave":
                {
                    if (t.Partner != null)
                    {
                        Trace.Note(t.Npc, t.Partner, "act", $"shoves {t.Partner.Name} down and leaves");
                        MordhuoCombat.KnockDown(t.Partner, t.Npc);
                    }

                    EndConversation(t, "action shove_and_leave");
                    break;
                }
            default:
                {
                    Trace.Note(t.Npc, t.Partner, "act", $"would {action} (not acted on until G2/G3)");
                    break;
                }
        }
    }

    // ------------------------------------------------------------------ the clock

    private static void Tick()
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();

        try
        {
            Run();
        }
        catch (Exception ex)
        {
            // GTUO must never take the shard down (§3a): logged, and the next tick goes on.
            logger.Error(ex, "GTUO: talker tick failed");
        }

        Stats.TalkersTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private static void Run()
    {
        var now = Core.TickCount;

        foreach (var (npc, t) in _talkers)
        {
            if (npc.Deleted)
            {
                _gone.Add(npc);
                continue;
            }

            if (t.FollowWho != null || t.ReturningHome)
            {
                StepFixedFollow(t, now);
            }

            if (t.FleeAsked is { } threat)
            {
                t.FleeAsked = null;

                if (!threat.Deleted)
                {
                    StartFlee(t, threat);
                }
            }

            if (t.FleeFrom != null)
            {
                StepFlee(t, now);
            }

            // A chat line spoken and read: the other answers it, or the chat is done.
            if (t.ChatHandoff != null && t.Clauses.Count == 0 && t.RequestId == 0 && now - t.NextClauseAt >= 0)
            {
                HandOn(t);
            }

            // Thinking: fillers, then giving up (7.3). Not in a chat between townsfolk: they just pause.
            if (t.RequestId != 0 && !t.FirstClause && t.Chat == null)
            {
                var waited = now - t.RequestStarted;

                if (waited >= S.GiveUpAfterMs)
                {
                    GiveUp(t);
                }
                else if (waited >= S.SecondFillerAfterMs && t.Fillers < 2 || waited >= S.FillerAfterMs && t.Fillers < 1)
                {
                    t.Fillers++;
                    var filler = Persona.Pick(t.Persona.Fillers);
                    Say(t, filler);
                    Trace.Note(t.Npc, t.Partner, "answer", $"filler {t.Fillers} at {waited} ms: \"{filler}\"", journal: false);
                }
            }

            // Speaking, a clause at a time, paced for reading.
            if (t.Clauses.Count > 0 && now - t.NextClauseAt >= 0)
            {
                var clause = t.Clauses.Dequeue();
                Say(t, clause);
                t.Spoken++;
                var words = clause.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
                t.NextClauseAt = now + Math.Max(S.ClauseGapMinMs, words * S.ClauseMsPerWord);

                if (t.Clauses.Count == 0 && t.RequestId == 0)
                {
                    ApplyAction(t);
                }
            }

            // The conversation ends when the partner walks off, dies (a ghost still seen stays) or falls silent.
            if (t.Partner != null && t.RequestId == 0 && t.Clauses.Count == 0 &&
                (t.Partner.Deleted || !t.Partner.Alive && !Walkers.SeesGhost(npc, t.Partner) || t.Partner.Map != npc.Map ||
                 !t.Partner.InRange(npc, S.LeaveRangeTiles) || now - t.LastHeard > S.SilenceEndsSeconds * 1000L))
            {
                EndConversation(
                    t,
                    t.Partner.Deleted || !t.Partner.Alive && !Walkers.SeesGhost(npc, t.Partner) || t.Partner.Map != npc.Map ? "they're gone"
                    : !t.Partner.InRange(npc, S.LeaveRangeTiles) ? $"they walked off (past {S.LeaveRangeTiles} tiles)"
                    : $"{S.SilenceEndsSeconds} s of silence"
                );
            }

            // Nobody to talk to: a callout to passers-by (7.1b). Not while in danger.
            if (t.Partner == null && t.Persona.Callouts.Length > 0 && now - t.NextCallout >= 0 && !InDanger(t))
            {
                t.NextCallout = now + CalloutDelayMs();

                if (PlayerNear(npc, S.CalloutRangeTiles) && !Hush.Silenced(npc))
                {
                    t.Npc.Say(Thrones.Rename(Persona.Pick(t.Persona.Callouts)));
                }
            }
        }

        Revivals(now);

        if (_gone.Count > 0)
        {
            // A walker's going changes nothing saved.
            var saved = false;

            foreach (var npc in _gone)
            {
                if (!_talkers[npc].Transient)
                {
                    saved = true;
                    var t = _talkers[npc];
                    _dormant[npc.Serial.Value] = new Attachment
                    {
                        Serial = npc.Serial.Value, Persona = t.Persona.Id, Memories = [..t.Memories], Look = t.Look,
                        Formerly = t.Formerly,

                        // Killed, a corpse is left; deleted by staff, none, and it stays gone.
                        DiedAt = npc.Corpse != null ? DateTime.UtcNow : null
                    };

                    if (npc.Corpse != null)
                    {
                        logger.Information("GTUO: {Name} was killed; back in {Minutes} minutes", npc.Name, S.RespawnMinutes);
                    }
                }

                Detach(npc, false);
            }

            _gone.Clear();

            if (saved)
            {
                SaveAttachments();
            }
        }
    }

    private static long CalloutDelayMs() => Utility.RandomMinMax(S.CalloutMinSeconds, S.CalloutMaxSeconds) * 1000L;

    private static bool PlayerNear(Mobile npc, int range)
    {
        foreach (var m in npc.Map.GetMobilesInRange(npc.Location, range))
        {
            if (m is PlayerMobile { Alive: true })
            {
                return true;
            }
        }

        return false;
    }

    // ------------------------------------------------------------------ attaching

    public static bool Attach(Mobile npc, string personaId)
    {
        if (npc == null || npc.Player || !GtuoSettings.Personas.TryGetValue(personaId, out var persona))
        {
            return false;
        }

        Detach(npc, false);
        _dormant.Remove(npc.Serial.Value);
        _talkers[npc] = new Talker { Npc = npc, Persona = persona, NextCallout = Core.TickCount + CalloutDelayMs() };
        return true;
    }

    /// <summary>
    ///     A Director's walker (Walkers.cs): talks with a persona of its own, made for it, and is never
    ///     saved: it lives only as long as the walker.
    /// </summary>
    public static void AttachTransient(Mobile npc, Persona persona, List<Memory> memories = null)
    {
        Detach(npc, false);
        var t = new Talker { Npc = npc, Persona = persona, Transient = true, NextCallout = Core.TickCount + CalloutDelayMs() };

        if (memories != null)
        {
            t.Memories.AddRange(memories);
        }

        _talkers[npc] = t;
    }

    /// <summary>What a talker remembers now (a copy): a person of the Director's keeps it for next time.</summary>
    public static List<Memory> MemoriesOf(Mobile npc) => _talkers.TryGetValue(npc, out var t) ? [..t.Memories] : null;

    /// <summary>
    ///     A sight put to a townsperson to judge in character (Sightings.cs): as a deed of <paramref name="doer" />'s, it
    ///     is answered to them, with the mood and memory a talk would leave.
    /// </summary>
    public static void Witness(Mobile npc, PlayerMobile doer, string deed)
    {
        if (_talkers.TryGetValue(npc, out var t) && !MordhuoCombat.IsDown(npc) && !Hush.Ignores(doer))
        {
            Hear(t, doer, $"({deed})", "a sight");
        }
    }

    /// <summary>Memories naming someone dropped (a self-test's, which are no one's to keep).</summary>
    public static void Forget(Mobile npc, string name)
    {
        if (_talkers.TryGetValue(npc, out var t) && !string.IsNullOrEmpty(name))
        {
            t.Memories.RemoveAll(m => m.Text?.Contains(name, StringComparison.OrdinalIgnoreCase) == true);
        }
    }

    public static void Release(Mobile npc) => Detach(npc, false);

    public static bool IsTalker(Mobile npc) => _talkers.ContainsKey(npc);

    /// <summary>Talking, about to answer, chatting or hanging about after one, running, or in danger: a walker stays.</summary>
    public static bool Busy(Mobile npc) =>
        _talkers.TryGetValue(npc, out var t) &&
        (t.Partner != null || t.RequestId != 0 || t.Clauses.Count > 0 || t.Chat != null ||
         Core.TickCount - t.LingerUntil < 0 || t.FleeFrom != null || InDanger(t));

    // ------------------------------------------------------------------ townsfolk talking to each other (Ruling 38)

    private static readonly List<Chat> _chats = [];

    public static int ChatCount => _chats.Count;

    /// <summary>
    ///     Two townsfolk stop for a word: <paramref name="lines" /> lines between them, each written by the
    ///     model as one answering the other. False if either can't talk now.
    /// </summary>
    public static bool StartChat(Mobile a, Mobile b, int lines) => StartChat(a, b, lines, null);

    /// <summary>
    ///     A chat about something they're both watching (<paramref name="scene" />, a sentence: "Tobin and Bot
    ///     Aaa are fighting in the street."), standing back from it; null, an ordinary word in passing.
    /// </summary>
    public static bool StartChat(Mobile a, Mobile b, int lines, string scene)
    {
        if (!VoiceLink.Connected || !_talkers.TryGetValue(a, out var ta) || !_talkers.TryGetValue(b, out var tb) ||
            !Free(ta) || !Free(tb))
        {
            return false;
        }

        var chat = new Chat { A = ta, B = tb, LinesLeft = lines, Scene = scene };
        _chats.Add(chat);

        foreach (var t in (ReadOnlySpan<Talker>)[ta, tb])
        {
            t.Chat = chat;
            t.ChatHandoff = null;
            t.LingerUntil = Core.TickCount;
            t.History.Clear();
            t.Npc.Direction = t.Npc.GetDirectionTo(chat.Other(t).Npc);
        }

        SendChat(
            ta,
            scene == null
                ? $"(You meet {tb.Persona.Name}, {tb.Persona.Title}, in the street and stop for a word.)"
                : $"({scene} You have stepped back out of the way beside {tb.Persona.Name}, {tb.Persona.Title}, to watch.)"
        );
        return true;
    }

    private static bool Free(Talker t) =>
        t.Partner == null && t.Chat == null && t.RequestId == 0 && t.Clauses.Count == 0 && t.FleeFrom == null && !InDanger(t);

    private static void SendChat(Talker t, string heard)
    {
        var other = t.Chat.Other(t);
        var id = ++_nextRequest;
        t.RequestId = id;
        t.ChatRequest = true;
        t.RequestStarted = Core.TickCount;
        t.FirstClause = false;
        t.Fillers = 0;
        t.Spoken = 0;
        t.Tainted = false;
        t.Kept.Clear();
        t.PlayerLine = heard;
        _pending[id] = t;

        var history = new string[t.History.Count][];

        for (var i = 0; i < history.Length; i++)
        {
            history[i] = [t.History[i].Player, t.History[i].Npc];
        }

        VoiceLink.Send(
            new TalkRequest
            {
                Id = id,
                Conv = t.Npc.Serial.Value.ToString(),
                Name = t.Persona.Name,
                Card = Thrones.Rename(string.IsNullOrEmpty(t.Persona.Rules) ? t.Persona.Card : $"{t.Persona.Card} {t.Persona.Rules}")
                       + Thrones.RulerGossip(t.Persona),
                Scene = Thrones.Rename(t.Persona.Scene),
                Realm = Thrones.Realm(),
                History = history,
                Player = heard,
                Sees = t.Chat.Scene == null
                    ? $"You have stopped in the street for a word with {other.Persona.Name}, {other.Persona.Title}, a " +
                      "townsperson of Britain you know by sight. Talk as neighbours do in passing: a line or two at a " +
                      "time, about your day, your trade or what you have heard; you may pass on some gossip. Choose " +
                      "the action none." + Walkers.NewsForChat(t.Npc) +
                      (Walkers.TaxFeeling(t.Npc) is { } tax ? " " + tax : "")
                    : $"You are standing back in the street beside {other.Persona.Name}, {other.Persona.Title}, a " +
                      $"townsperson of Britain you know by sight, watching a fight: {t.Chat.Scene} Talk about it as " +
                      "onlookers do, a line or two at a time: who started it (only as you saw it), who will win, whether the guards will " +
                      "come, keeping well out of the way. Choose the action none.",
                Kind = "chat",
                Speaker = other.Persona.Name,
                Actions = ["none"]
            }
        );
    }

    // A chat line has been said: the other answers it, or that was the last line and both go on their way.
    private static void HandOn(Talker t)
    {
        var line = t.ChatHandoff;
        t.ChatHandoff = null;

        if (t.Chat is not { } chat)
        {
            return;
        }

        var other = chat.Other(t);

        if (--chat.LinesLeft <= 0 || other.Npc.Deleted || !other.Npc.Alive || !t.Npc.InRange(other.Npc, 3) ||
            InDanger(t) || InDanger(other) || !VoiceLink.Connected)
        {
            EndChat(chat, null);
            return;
        }

        SendChat(other, line);
    }

    /// <summary>A chat over. Cut short by a player talking to <paramref name="turned" />: the other hangs about a while.</summary>
    private static void EndChat(Chat chat, Talker turned)
    {
        _chats.Remove(chat);

        foreach (var t in (ReadOnlySpan<Talker>)[chat.A, chat.B])
        {
            t.Chat = null;
            t.ChatHandoff = null;
            t.History.Clear();
        }

        if (turned != null)
        {
            var other = chat.Other(turned);
            other.LingerUntil = Core.TickCount + Utility.RandomMinMax(S.ChatLingerMinSeconds, S.ChatLingerMaxSeconds) * 1000L;
        }
    }

    /// <summary>
    ///     A player plainly busy with someone else: in conversation with another townsperson, or talking
    ///     (to anyone) in the last few seconds. Walkers don't stop for them (Captain, 2026-10-17).
    /// </summary>
    public static bool Occupied(Mobile player, Mobile npc, int recentMs)
    {
        if (_lastSpoke.TryGetValue(player, out var at) && Core.TickCount - at < recentMs)
        {
            return true;
        }

        foreach (var t in _talkers.Values)
        {
            if (t.Partner == player && t.Npc != npc)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Who a townsperson is, or null.</summary>
    public static Persona PersonaOf(Mobile npc) => _talkers.TryGetValue(npc, out var t) ? t.Persona : null;

    /// <summary>Running from <paramref name="threat" />, from the next tick (never inside an attack event).</summary>
    public static void Flee(Mobile npc, Mobile threat)
    {
        if (_talkers.TryGetValue(npc, out var t) && t.FleeFrom == null)
        {
            t.FleeAsked = threat;
        }
    }

    /// <summary>Broken off whatever they were saying, to a player or another townsperson: something's happening.</summary>
    public static void BreakOff(Mobile npc, string why = "something came up")
    {
        if (!_talkers.TryGetValue(npc, out var t))
        {
            return;
        }

        if (t.Chat is { } chat)
        {
            EndChat(chat, null);
        }

        EndConversation(t, why);
        t.LingerUntil = Core.TickCount;
    }

    /// <summary>A line said to whoever is before them (Influence.cs: thanks, forgiveness, a lord obeyed): not a cry.</summary>
    public static void Reply(Mobile npc, string line)
    {
        if (_talkers.TryGetValue(npc, out var t) && !string.IsNullOrEmpty(line))
        {
            Say(t, line);
        }
    }

    /// <summary>Something the townsperson will remember (Influence.cs: a pardon paid, a gift, an apology taken).</summary>
    /// <summary>
    ///     A memory given (not from talk). <paramref name="distinct" />: written from a template, so one that differs only
    ///     in a name or two is a different event, not the same one again ("set his cow on Kiernan" had taken the place of
    ///     "set his dragon on Cadeo", 2026-10-27); only the same words again replace it.
    /// </summary>
    public static void Remember(Mobile npc, string memory, bool important = false, bool distinct = false)
    {
        if (_talkers.TryGetValue(npc, out var t))
        {
            AddMemory(t, memory, important, distinct: distinct);
        }
    }

    /// <summary>A line called out, as the townsperson's own (a shout at a fight).</summary>
    public static void Shout(Mobile npc, string line)
    {
        if (_talkers.TryGetValue(npc, out var t))
        {
            Cry(t, line);
        }
    }

    // Cries and shouts lately heard (CryCrowd*), oldest first.
    private static readonly List<(Map Map, Point3D At, long Tick)> _cries = [];

    /// <summary>A line called out, unless CryCrowdMax were already heard near it within CryCrowdMs.</summary>
    private static void Cry(Talker t, string text)
    {
        if (string.IsNullOrEmpty(text) || Hush.Silenced(t.Npc))
        {
            return;
        }

        if (S.CryCrowdMax > 0)
        {
            var now = Core.TickCount;
            var old = 0;

            while (old < _cries.Count && now - _cries[old].Tick >= S.CryCrowdMs)
            {
                old++;
            }

            _cries.RemoveRange(0, old);

            var near = 0;

            foreach (var (map, at, _) in _cries)
            {
                if (map == t.Npc.Map && t.Npc.InRange(at, S.CryCrowdTiles) && ++near >= S.CryCrowdMax)
                {
                    return;
                }
            }

            _cries.Add((t.Npc.Map, t.Npc.Location, now));
        }

        Say(t, text);
    }

    /// <summary>Something they saw, kept as a memory they may bring up later.</summary>
    public static void Witness(Mobile npc, string text)
    {
        if (_talkers.TryGetValue(npc, out var t))
        {
            AddMemory(t, text);
        }
    }

    /// <summary>Attacked lately, hurt or fighting.</summary>
    public static bool Endangered(Mobile npc) => _talkers.TryGetValue(npc, out var t) && InDanger(t);

    /// <summary>Running from someone right now (its steps are GTUO's flight, not the walker's).</summary>
    public static bool Fleeing(Mobile npc) => _talkers.TryGetValue(npc, out var t) && t.FleeFrom != null;

    private static void Detach(Mobile npc, bool save)
    {
        if (!_talkers.Remove(npc, out var t))
        {
            return;
        }

        if (t.RequestId != 0)
        {
            _pending.Remove(t.RequestId);
        }

        // Gone mid-chat: the other is free to go on.
        if (t.Chat != null)
        {
            EndChat(t.Chat, null);
        }

        if (!npc.Deleted)
        {
            EndConversation(t, "persona released");
        }

        if (save)
        {
            SaveAttachments();
        }
    }

    private static void SaveAttachments()
    {
        var list = new List<Attachment>();

        foreach (var (npc, t) in _talkers)
        {
            if (t.Transient)
            {
                continue;
            }

            list.Add(new Attachment
            {
                Serial = npc.Serial.Value, Persona = t.Persona.Id, Memories = [..t.Memories], Look = t.Look ?? Look.Of(npc),
                Formerly = t.Formerly
            });
        }

        foreach (var a in _dormant.Values)
        {
            list.Add(a);
        }

        Directory.CreateDirectory(Path.GetDirectoryName(AttachmentsPath)!);
        File.WriteAllText(AttachmentsPath, JsonSerializer.Serialize(list, VoiceLink.Options));
    }

    private static void LoadAttachments()
    {
        if (!File.Exists(AttachmentsPath))
        {
            return;
        }

        var list = JsonSerializer.Deserialize<List<Attachment>>(File.ReadAllText(AttachmentsPath), VoiceLink.Options) ?? [];
        var count = 0;

        foreach (var a in list)
        {
            var npc = World.FindMobile((Serial)a.Serial) is { Deleted: false } now ? now : null;

            foreach (var former in a.Formerly ?? [])
            {
                npc ??= World.FindMobile((Serial)former) is { Deleted: false } before ? before : null;
            }

            if (npc != null && Attach(npc, a.Persona))
            {
                var t = _talkers[npc];
                t.Memories.AddRange(a.Memories ?? []);
                t.Look = a.Look ?? Look.Of(npc);
                t.Formerly = a.Formerly;
                count++;
            }
            else
            {
                _dormant[a.Serial] = a;
            }
        }

        logger.Information("GTUO: {Count} talkers attached ({Dormant} not in the world)", count, _dormant.Count);
    }

    private sealed class Attachment
    {
        public uint Serial { get; set; }
        public string Persona { get; set; }
        public List<Memory> Memories { get; set; }

        // How they look and where they live (Revival.cs); when they were killed (null: not killed, or not
        // to come back); the serials of the bodies they had before.
        public Look Look { get; set; }
        public DateTime? DiedAt { get; set; }
        public List<uint> Formerly { get; set; }
    }

    private sealed class Chat
    {
        public Talker A;
        public Talker B;
        public int LinesLeft;

        // What they're watching together (a fight), or null: a word in passing.
        public string Scene;

        public Talker Other(Talker t) => t == A ? B : A;
    }

    public sealed class Memory
    {
        public DateTime When { get; set; }
        public string Text { get; set; }
        public bool Important { get; set; }
    }

    // ------------------------------------------------------------------ staff commands

    [Usage("GtuoAttach <persona>")]
    [Description("GTUO: gives a targeted NPC a persona from Configuration/GTUO/personas, so it talks.")]
    private static void OnAttachCommand(CommandEventArgs e)
    {
        var id = e.GetString(0);

        if (!GtuoSettings.Personas.ContainsKey(id))
        {
            e.Mobile.SendMessage($"No persona '{id}'. Known: {string.Join(", ", GtuoSettings.Personas.Keys)}");
            return;
        }

        e.Mobile.SendMessage($"Target the NPC to become {id}.");
        e.Mobile.BeginTarget(
            12, false, TargetFlags.None, (from, targeted) =>
            {
                if (targeted is Mobile npc && Attach(npc, id))
                {
                    SaveAttachments();
                    from.SendMessage($"{npc.Name} now talks as {id}.");
                }
                else
                {
                    from.SendMessage("That can't take a persona.");
                }
            }
        );
    }

    [Usage("GtuoDetach")]
    [Description("GTUO: takes the persona off a targeted NPC.")]
    private static void OnDetachCommand(CommandEventArgs e)
    {
        e.Mobile.BeginTarget(
            12, false, TargetFlags.None, (from, targeted) =>
            {
                if (targeted is Mobile npc && _talkers.ContainsKey(npc))
                {
                    Detach(npc, true);
                    from.SendMessage($"{npc.Name} is an ordinary NPC again.");
                }
            }
        );
    }

    [Usage("GtuoTalker <persona>")]
    [Description("GTUO: places a townsperson with the persona where you stand.")]
    private static void OnTalkerCommand(CommandEventArgs e)
    {
        var id = e.GetString(0);

        if (!GtuoSettings.Personas.TryGetValue(id, out var persona))
        {
            e.Mobile.SendMessage($"No persona '{id}'. Known: {string.Join(", ", GtuoSettings.Personas.Keys)}");
            return;
        }

        var npc = new Actor();
        npc.Female = persona.Female;
        npc.Body = persona.Female ? 0x191 : 0x190;
        npc.Name = persona.Name;
        npc.Title = persona.Title;
        npc.MoveToWorld(e.Mobile.Location, e.Mobile.Map);
        npc.Home = e.Mobile.Location;
        npc.RangeHome = 3;
        Attach(npc, id);
        SaveAttachments();
        e.Mobile.SendMessage($"{persona.Name} is here.");
    }

    [Usage("GtuoReload")]
    [Description("GTUO: reloads gtuo.json and the personas.")]
    private static void OnReloadCommand(CommandEventArgs e)
    {
        GtuoSettings.Load();
        Routes.Load();

        foreach (var t in _talkers.Values)
        {
            if (GtuoSettings.Personas.TryGetValue(t.Persona.Id, out var p))
            {
                t.Persona = p;
            }
        }

        e.Mobile.SendMessage($"GTUO: {GtuoSettings.Personas.Count} personas reloaded.");
    }

    [Usage("GtuoStatus")]
    [Description("GTUO: the voice broker and the talkers.")]
    private static void OnStatusCommand(CommandEventArgs e)
    {
        e.Mobile.SendMessage($"GTUO: broker {(VoiceLink.Connected ? "connected" : "not connected")}, {_talkers.Count} talkers, {_pending.Count} answers pending.");
    }

    // ------------------------------------------------------------------ state

    private sealed class Talker
    {
        public Mobile Npc;
        public Persona Persona;
        public bool Transient;
        public Mobile Partner;

        // Talking with another townsperson (Ruling 38): the chat, the line to hand on once it's spoken, and
        // after a player cut in, until when the other hangs about.
        public Chat Chat;
        public string ChatHandoff;
        public long LingerUntil = Core.TickCount;
        public bool WasCantWalk;
        public readonly List<(string Player, string Npc)> History = [];
        public long LastTurn;
        public long LastHeard;
        public long LastBusy;
        public long NextCallout;

        // What this townsperson remembers (7.5), across conversations and partners.
        public readonly List<Memory> Memories = [];

        // The latest attack seen on this townsperson, and the last cry for help.
        public DateTime LastAggression;
        public Mobile LastAttacker;
        public long LastCry;
        public bool Cried;

        // Attacked and meek: to start running next tick (OnAggression), never inside the attack event.
        public Mobile FleeAsked;

        // A fixed townsperson (not the Director's) walking along with a player, until when; then back to
        // where it stood.
        public Mobile FollowWho;
        public long FollowUntil;
        public long NextFollowStep;
        public Point3D FollowHome;
        public bool ReturningHome;
        public int HomeTries;

        // Running from someone (StartFlee): until when, and the next step.
        public Mobile FleeFrom;
        public long FleeUntil;
        public long NextFleeStep;

        // The answer being written.
        public int RequestId;
        public bool ChatRequest;
        public long RequestStarted;
        public string PlayerLine;
        public bool FirstClause;
        public int Fillers;
        public int Spoken;
        public bool Tainted;
        public string PendingAction;
        public readonly Queue<string> Clauses = new();
        public readonly List<string> Kept = [];
        public long NextClauseAt;

        // A persistent townsperson's look and home, kept fresh while alive, and the bodies it had before (Revival.cs).
        public Look Look;
        public List<uint> Formerly;
    }
}
