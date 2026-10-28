using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.RegularExpressions;
using Server.Commands;
using Server.Items;
using Server.Json;
using Server.Logging;
using Server.Mobiles;
using Server.Mordhuo;

namespace Server.Gtuo;

/// <summary>
///     Taking the throne (ROK.md, the Captain's, after Reign of Kings). A player who stays a minute in Lord
///     British's throne room, or in Lord Blackthorn's, takes that throne, unless its holder is there to hold
///     it. The room's Viceroy asks the new holder what tax to impose and proclaims it to the realm; the holder
///     may change it any time by telling the Viceroy. Lord British's throne taxes all trade with NPC vendors
///     (MORDHUO's VendorTax hook), Lord Blackthorn's takes a cut of what muggers steal (TakeMuggerCut, for GTUO's
///     muggers when they come, GTUO.md 8.7). Each tax goes straight to the holder's bank. Above 90% the
///     Viceroy refuses: that guarantees revolt (players see to the revolt).
/// </summary>
public static class Thrones
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Thrones));

    private static readonly Regex Number = new(@"\b(\d{1,4})\b", RegexOptions.CultureInvariant);
    private static readonly Regex NoTax = new(@"\b(no tax|zero|nothing|none)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex AskRate = new(@"\b(tax|rate|cut|toll|tithe)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static ThroneConfig _config = new();
    private static readonly Dictionary<string, ThroneState> _states = [];
    private static readonly Dictionary<string, Dictionary<Mobile, long>> _present = [];
    private static readonly Dictionary<Mobile, long> _lastReply = [];

    private static string ConfigPath => Path.Combine(GtuoSettings.ConfigDirectory, "thrones.json");
    private static string StatePath => Path.Combine(Core.BaseDirectory, "GTUO", "thrones.json");

    public static void Initialize()
    {
        Load();
        VendorTax.Rate = TradeRate;
        VendorTax.Collected = (trader, vendor, tax) => Talkers.Safe(() => Pay("trade", tax), "trade tax");
        EventSink.Speech += e => Talkers.Safe(() => OnSpeech(e), "viceroy");
        CommandSystem.Register("GtuoThrones", AccessLevel.GameMaster, OnThronesCommand);

        // After every system has started: the Viceroys, made or found.
        Timer.StartTimer(TimeSpan.Zero, () => Talkers.Safe(PlaceViceroys, "viceroys"));
        Timer.StartTimer(TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1), () => Talkers.Safe(Tick, "thrones"));
    }

    private static void Load()
    {
        _config = File.Exists(ConfigPath) ? JsonConfig.Deserialize<ThroneConfig>(ConfigPath) ?? new() : new();
        _states.Clear();

        if (File.Exists(StatePath))
        {
            foreach (var s in JsonSerializer.Deserialize<List<ThroneState>>(File.ReadAllText(StatePath), VoiceLink.Options) ?? [])
            {
                _states[s.Id] = s;
            }
        }

        // "mondain" was Lord Blackthorn's throne under the wrong name (Captain, 2026-10-18): its holder,
        // rate, takings and Viceroy carry over.
        if (_states.Remove("mondain", out var old) && !_states.ContainsKey("blackthorn"))
        {
            old.Id = "blackthorn";
            old.Dirty = true;
            _states["blackthorn"] = old;
        }

        foreach (var t in _config.Thrones)
        {
            if (!_states.ContainsKey(t.Id))
            {
                _states[t.Id] = new ThroneState { Id = t.Id };
            }

            _present[t.Id] = [];
        }

        logger.Information("GTUO: {Count} thrones", _config.Thrones.Count);
    }

    private static void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(new List<ThroneState>(_states.Values), VoiceLink.Options));
    }

    // ------------------------------------------------------------------ who rules, as townsfolk know it

    private static readonly Regex LordBritish = new(@"\bLord British\b", RegexOptions.CultureInvariant);
    // Lord Blackthorn by name; and Mondain, whom the gossip written before the Captain set it right still
    // names (he died long before Britannia's day). "Blackthorn's castle" is a place, and stays.
    private static readonly Regex BlackthornName = new(@"\b(Lord )?Blackthorn\b(?!'s castle)", RegexOptions.CultureInvariant);
    private static readonly Regex MondainName = new(@"\bMondain\b(?!'s (old )?sanctum)", RegexOptions.CultureInvariant);

    /// <summary>
    ///     Lord British and Lord Blackthorn are gone (Captain): whoever holds their thrones is who townsfolk
    ///     mean. "The realm now" for a prompt: who holds each throne, and at what rate.
    /// </summary>
    public static string Realm()
    {
        var lines = new List<string> { "Lord British and Lord Blackthorn are long gone from Britannia." };

        foreach (var t in _config.Thrones)
        {
            var s = _states[t.Id];
            var holder = Holder(t);
            var rate = s.AwaitingRate ? "has not yet set" : $"has set {s.RatePercent}% as";

            lines.Add(
                t.Effect switch
                {
                    // "Has set 0% as the tax" read to the small model like a tax; none is said as none (2026-10-28).
                    "trade" when holder != null && !s.AwaitingRate && s.RatePercent == 0 =>
                        $"{Styled(holder)} holds the throne of Britain in Castle British and takes no tax at all on trade with merchants (0%).",
                    "trade" when holder != null =>
                        $"{Styled(holder)} holds the throne of Britain in Castle British and {rate} the tax on all trade with merchants.",
                    "trade" => "The throne of Britain in Castle British stands empty: whoever holds it a while may rule and tax the realm.",
                    _ when holder != null =>
                        $"{Styled(holder)} holds Lord Blackthorn's throne in his castle north of Britain and {rate} the cut taken from every mugger's haul.",
                    _ => "Lord Blackthorn's throne in his castle north of Britain stands empty."
                }
            );
        }

        return string.Join(" ", lines);
    }

    /// <summary>A card's, scene's or rumour's Lord British and Lord Blackthorn, as the holders of their thrones.</summary>
    public static string Rename(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return text;
        }

        var british = ThroneFor("trade") is { } bt ? Holder(bt) : null;
        var blackthorn = ThroneFor("muggers") is { } mt ? Holder(mt) : null;
        var dark = blackthorn != null ? Styled(blackthorn) : "the empty throne in Blackthorn's castle";
        text = LordBritish.Replace(text, british != null ? Styled(british) : "the throne");
        text = BlackthornName.Replace(text, dark);
        return MondainName.Replace(text, dark);
    }

    /// <summary>A person's rumours about the throne's lord and the sanctum's master, while someone holds them.</summary>
    public static string RulerGossip(Persona p)
    {
        var lines = new List<string>();

        if (!string.IsNullOrEmpty(p.RulerGossip) && ThroneFor("trade") is { } bt && Holder(bt) != null)
        {
            lines.Add(Rename(p.RulerGossip));
        }

        if (!string.IsNullOrEmpty(p.SanctumGossip) && ThroneFor("muggers") is { } mt && Holder(mt) != null)
        {
            lines.Add(Rename(p.SanctumGossip));
        }

        return lines.Count > 0 ? " What you've heard of those who rule: " + string.Join(" ", lines) : "";
    }

    private static string Styled(Mobile m) => $"{(m.Female ? "Lady" : "Lord")} {m.Name}";

    // ------------------------------------------------------------------ the taxes

    private static double TradeRate()
    {
        var t = ThroneFor("trade");
        return t != null && Holder(t) != null ? _states[t.Id].RatePercent / 100.0 : 0;
    }

    /// <summary>
    ///     A mugger's haul (GTUO.md 8.7): the cut Lord Blackthorn's throne takes, already paid into its holder's bank;
    ///     the mugger keeps the rest. Zero while the throne is empty.
    /// </summary>
    public static int TakeMuggerCut(int haul)
    {
        var t = ThroneFor("muggers");

        if (t == null || haul <= 0 || Holder(t) == null)
        {
            return 0;
        }

        var cut = haul * _states[t.Id].RatePercent / 100;
        Pay("muggers", cut);
        return cut;
    }

    private static void Pay(string effect, int amount)
    {
        var t = ThroneFor(effect);
        var holder = t == null ? null : Holder(t);

        if (holder == null || amount <= 0)
        {
            return;
        }

        var s = _states[t.Id];
        s.Collected += amount;
        s.Owed += amount;

        // Straight to the bank; what a full box can't take waits and is paid as soon as it can.
        if (Banker.Deposit(holder, s.Owed))
        {
            s.Owed = 0;
        }

        s.Dirty = true;
    }

    // ------------------------------------------------------------------ taking a throne

    private static void Tick()
    {
        var now = Core.TickCount;

        foreach (var t in _config.Thrones)
        {
            var s = _states[t.Id];
            var present = _present[t.Id];
            var map = Map.Parse(t.Map);
            var holder = Holder(t);
            var seen = new HashSet<Mobile>();

            if (map == null)
            {
                continue;
            }

            foreach (var room in t.Rooms)
            {
                var centre = new Point2D((room.X1 + room.X2) / 2, (room.Y1 + room.Y2) / 2);
                var range = Math.Max(room.X2 - room.X1, room.Y2 - room.Y1) / 2 + 1;

                foreach (var m in map.GetMobilesInRange(new Point3D(centre, t.ZMin), range))
                {
                    if (m is PlayerMobile { Alive: true, Deleted: false } && In(t, m))
                    {
                        seen.Add(m);
                    }
                }
            }

            foreach (var m in seen)
            {
                if (!present.ContainsKey(m))
                {
                    present[m] = now;

                    if (m != holder)
                    {
                        m.SendMessage(
                            holder != null && seen.Contains(holder)
                                ? $"{holder.Name} holds {t.Name}, and is here to keep it."
                                : $"Remain here {_config.ClaimSeconds} seconds and {t.Name} is yours."
                        );
                    }
                }
            }

            var gone = new List<Mobile>();

            foreach (var m in present.Keys)
            {
                if (!seen.Contains(m))
                {
                    gone.Add(m);
                }
            }

            foreach (var m in gone)
            {
                present.Remove(m);
            }

            // A holder in the room keeps the throne; otherwise whoever has stayed longest, a minute or more.
            if (holder == null || !seen.Contains(holder))
            {
                Mobile claimant = null;
                long since = 0;

                foreach (var (m, entered) in present)
                {
                    if (m != holder && now - entered >= _config.ClaimSeconds * 1000L && (claimant == null || entered - since < 0))
                    {
                        claimant = m;
                        since = entered;
                    }
                }

                if (claimant != null)
                {
                    Take(t, claimant);
                }
            }

            if (s.Owed > 0 && holder != null && Banker.Deposit(holder, s.Owed))
            {
                s.Owed = 0;
                s.Dirty = true;
            }

            if (s.Dirty)
            {
                s.Dirty = false;
                Save();
            }
        }
    }

    private static void Take(ThroneDef t, Mobile m)
    {
        var s = _states[t.Id];
        var before = Holder(t);
        s.Holder = m.Serial.Value;
        s.HolderName = m.Name;
        s.Since = Core.Now;
        s.Owed = 0;
        s.AwaitingRate = true;
        s.Dirty = true;

        World.Broadcast(_config.AnnounceHue, false, $"{m.Name} has taken {t.Name}!");
        logger.Information("GTUO: {Name} took {Throne} (from {Before})", m.Name, t.Id, before?.Name ?? "no one");
        Walkers.Chronicle("throne", $"{m.Name} took {t.Name}{(before != null ? $" from {before.Name}" : "")}.", m, 2, 0, null, true);

        if (Viceroy(t) is { } v)
        {
            v.Direction = v.GetDirectionTo(m);
            v.Say($"What tax rate would you like to impose, {Lord(m)}?");
        }
    }

    // ------------------------------------------------------------------ the Viceroys

    private static void OnSpeech(SpeechEventArgs e)
    {
        if (e.Mobile is not PlayerMobile pm || !pm.Alive || string.IsNullOrWhiteSpace(e.Speech))
        {
            return;
        }

        foreach (var t in _config.Thrones)
        {
            if (Viceroy(t) is not { } v || !pm.InRange(v, 6) || !In(t, pm))
            {
                continue;
            }

            var s = _states[t.Id];
            var text = e.Speech;
            var number = Number.Match(text);
            var asks = number.Success || NoTax.IsMatch(text) || AskRate.IsMatch(text) || s.AwaitingRate && pm == Holder(t);

            if (!asks)
            {
                return;
            }

            v.Direction = v.GetDirectionTo(pm);

            if (pm != Holder(t))
            {
                if (!_lastReply.TryGetValue(pm, out var last) || Core.TickCount - last > 10000)
                {
                    _lastReply[pm] = Core.TickCount;
                    v.Say(
                        Holder(t) is { } h
                            ? $"Only {h.Name}, who holds {t.Name}, may set the {What(t)}."
                            : $"{t.Name} is empty. Hold this place a minute, and you may set the {What(t)}."
                    );
                }

                return;
            }

            int rate;

            if (number.Success && int.TryParse(number.Groups[1].Value, out var n))
            {
                rate = n;
            }
            else if (NoTax.IsMatch(text))
            {
                rate = 0;
            }
            else
            {
                v.Say($"The {What(t)} stands at {s.RatePercent}%, {Lord(pm)}. What would you have it be?");
                return;
            }

            if (rate > _config.MaxRatePercent)
            {
                v.Say($"Beyond {_config.MaxRatePercent}%, {Lord(pm)}, revolt is guaranteed. I cannot proclaim it.");
                return;
            }

            v.Say($"It shall be so, {Lord(pm)}: {rate}%.");
            Proclaim(t, pm, rate);
            return;
        }
    }

    // A rate set: kept, the tax's last change noted for the town (Influence.cs), proclaimed realm-wide.
    private static void Proclaim(ThroneDef t, Mobile pm, int rate)
    {
        var s = _states[t.Id];

        if (t.Effect == "trade" && rate != s.RatePercent)
        {
            LastTaxChange = (Styled(pm), s.RatePercent, rate, Core.Now);
            Walkers.Chronicle("tax", $"{Styled(pm)} set the tax on all trade at {rate}%, from {s.RatePercent}%.", pm, 2, 0, null, true,
                subject: $"{rate}%");
        }
        else if (t.Effect == "muggers" && rate != s.RatePercent)
        {
            // Lord Blackthorn's throne: the muggers' cut is news too (the Captain set it twice, 2026-10-28, and the
            // Chronicle had neither).
            Walkers.Chronicle("cut", $"{Styled(pm)} set the cut of every mugger's haul at {rate}%, from {s.RatePercent}%.", pm, 2, 0, null,
                true, subject: $"{rate}%");
        }

        s.RatePercent = rate;
        s.AwaitingRate = false;
        s.Dirty = true;
        World.Broadcast(_config.AnnounceHue, false, Proclamation(t, pm, rate));
        logger.Information("GTUO: {Name} set {Throne} to {Rate}%", pm.Name, t.Id, rate);
    }

    /// <summary>
    ///     Tests (Stage.dll, tuning/playtest.py): seat a player on a throne at once, as if they had held the room a
    ///     minute, and optionally set its rate as the Viceroy would. False if there is no such throne.
    /// </summary>
    public static bool Seat(Mobile m, string id, int rate = -1)
    {
        var t = _config.Thrones.Find(x => string.Equals(x.Id, id, StringComparison.OrdinalIgnoreCase));

        if (t == null || m == null)
        {
            return false;
        }

        if (Holder(t) != m)
        {
            Take(t, m);
        }

        if (rate >= 0)
        {
            Proclaim(t, m, Math.Min(rate, _config.MaxRatePercent));
        }

        return true;
    }

    private static string Proclamation(ThroneDef t, Mobile m, int rate) =>
        t.Effect == "muggers"
            ? $"{m.Name}, in {t.Name}, takes {rate}% of every mugger's haul."
            : $"{m.Name}, upon {t.Name}, decrees a tax of {rate}% on all trade with merchants.";

    private static string What(ThroneDef t) => t.Effect == "muggers" ? "cut of the muggers' takings" : "tax";

    private static string Lord(Mobile m) => m.Female ? "my Lady" : "my Lord";

    private static void PlaceViceroys()
    {
        foreach (var t in _config.Thrones)
        {
            var s = _states[t.Id];

            if (Viceroy(t) != null || t.Viceroy == null)
            {
                continue;
            }

            var map = Map.Parse(t.Map);
            var spot = new Point3D(t.Viceroy.X, t.Viceroy.Y, t.Viceroy.Z);

            if (map == null)
            {
                continue;
            }

            var v = new Actor();

            foreach (var item in v.Items.ToArray())
            {
                if (item.Layer != Layer.Backpack)
                {
                    item.Delete();
                }
            }

            v.Female = t.Viceroy.Female;
            v.Body = v.Female ? 0x191 : 0x190;
            v.Name = t.Viceroy.Name;
            v.Title = "the Viceroy";
            v.Blessed = true;
            v.CantWalk = true;
            v.SpeechHue = t.Viceroy.Hue;
            Utility.AssignRandomHair(v);
            v.FacialHairItemID = 0;
            v.EquipItem(new Robe(t.Viceroy.Hue));
            v.EquipItem(new Sandals());
            v.MoveToWorld(spot, map);

            s.Viceroy = v.Serial.Value;
            s.Dirty = true;
            logger.Information("GTUO: {Name} placed in {Throne} at {Spot}", v.Name, t.Name, spot);
        }
    }

    // ------------------------------------------------------------------ lookups

    private static bool In(ThroneDef t, Mobile m)
    {
        if (m.Map?.Name != t.Map || m.Z < t.ZMin || m.Z > t.ZMax)
        {
            return false;
        }

        foreach (var r in t.Rooms)
        {
            if (m.X >= r.X1 && m.X <= r.X2 && m.Y >= r.Y1 && m.Y <= r.Y2)
            {
                return true;
            }
        }

        return false;
    }

    private static ThroneDef ThroneFor(string effect)
    {
        foreach (var t in _config.Thrones)
        {
            if (t.Effect == effect)
            {
                return t;
            }
        }

        return null;
    }

    /// <summary>The last change of the trade tax this run (Influence.cs tells the town): who, from, to, when.</summary>
    public static (string Lord, int From, int To, DateTime When)? LastTaxChange { get; private set; }

    /// <summary>Who holds the throne of Britain (the trade tax), and the rate set; null and 0 while empty or unset.</summary>
    public static Mobile TradeRuler(out int ratePercent)
    {
        foreach (var t in _config.Thrones)
        {
            if (t.Effect == "trade" && Holder(t) is { } h)
            {
                var s = _states[t.Id];
                ratePercent = s.AwaitingRate ? 0 : s.RatePercent;
                return h;
            }
        }

        ratePercent = 0;
        return null;
    }

    /// <summary>Holds either throne: the lord's word carries weight (Influence.cs).</summary>
    public static bool IsRuler(Mobile m)
    {
        foreach (var t in _config.Thrones)
        {
            if (Holder(t) == m)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>For a talk request's situation: the speaker holds a throne, which every townsperson knows on sight.</summary>
    public static string RulerLine(Mobile speaker)
    {
        foreach (var t in _config.Thrones)
        {
            if (Holder(t) == speaker)
            {
                // Said plainly: told only that "Test is Lord Test", the model went on speaking of the lord in the third
                // person to his face, and called his claim to the throne a lie (playtest, 2026-10-27).
                var self = speaker.Female ? "herself" : "himself";
                var them = speaker.Female ? "her" : "him";
                var lord = speaker.Female ? "lady" : "lord";

                return t.Effect == "trade"
                    ? $"The one before you is {Styled(speaker)} {self}, your ruler, who holds the throne of Britain and sets the " +
                      $"tax. You know {them} on sight. Speak to {them} as to your {lord}, whatever you think of {them}."
                    : $"The one before you is {Styled(speaker)} {self}, who holds Lord Blackthorn's throne. You know {them} on sight.";
            }
        }

        return null;
    }

    /// <summary>A line the Viceroy answers (OnSpeech's test): townsfolk leave it to the Viceroy.</summary>
    public static bool ViceroyTakes(PlayerMobile pm, string text)
    {
        foreach (var t in _config.Thrones)
        {
            if (Viceroy(t) is { } v && pm.InRange(v, 6) && In(t, pm))
            {
                return Number.IsMatch(text) || NoTax.IsMatch(text) || AskRate.IsMatch(text) ||
                       _states[t.Id].AwaitingRate && pm == Holder(t);
            }
        }

        return false;
    }

    private static Mobile Holder(ThroneDef t) =>
        _states[t.Id].Holder is var serial && serial != 0 && World.FindMobile((Serial)serial) is { Deleted: false } m ? m : null;

    private static Mobile Viceroy(ThroneDef t) =>
        _states[t.Id].Viceroy is var serial && serial != 0 && World.FindMobile((Serial)serial) is { Deleted: false } m ? m : null;

    // ------------------------------------------------------------------ staff

    [Usage("GtuoThrones [vacate <id>]")]
    [Description("GTUO: who holds each throne, at what rate, and what it has collected; or empties one.")]
    private static void OnThronesCommand(CommandEventArgs e)
    {
        if (e.Length == 2 && e.GetString(0).Equals("vacate", StringComparison.OrdinalIgnoreCase) &&
            _states.TryGetValue(e.GetString(1), out var vacated))
        {
            vacated.Holder = 0;
            vacated.HolderName = null;
            vacated.AwaitingRate = false;
            vacated.Dirty = true;
            Save();
        }

        foreach (var t in _config.Thrones)
        {
            var s = _states[t.Id];
            var holder = Holder(t);
            e.Mobile.SendMessage(
                $"{t.Name} ({t.Id}): {(holder != null ? $"{holder.Name}, {s.RatePercent}%" : "empty")}, " +
                $"{s.Collected} gold collected{(s.Owed > 0 ? $", {s.Owed} owed" : "")}; Viceroy {(Viceroy(t) != null ? "in place" : "missing")}."
            );
        }
    }
}

public sealed class ThroneConfig
{
    public int ClaimSeconds { get; set; } = 60;
    public int MaxRatePercent { get; set; } = 90;
    public int AnnounceHue { get; set; } = 1161;
    public List<ThroneDef> Thrones { get; set; } = [];
}

public sealed class ThroneDef
{
    public string Id { get; set; }
    public string Name { get; set; }

    /// <summary>"trade": NPC vendor trade (Lord British's); "muggers": muggers' hauls (Lord Blackthorn's).</summary>
    public string Effect { get; set; }

    public string Map { get; set; } = "Felucca";
    public List<ThroneRoom> Rooms { get; set; } = [];
    public int ZMin { get; set; }
    public int ZMax { get; set; } = 127;
    public ViceroyDef Viceroy { get; set; }
}

public sealed class ThroneRoom
{
    public int X1 { get; set; }
    public int Y1 { get; set; }
    public int X2 { get; set; }
    public int Y2 { get; set; }
}

public sealed class ViceroyDef
{
    public string Name { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public bool Female { get; set; }
    public int Hue { get; set; }
}

public sealed class ThroneState
{
    public string Id { get; set; }
    public uint Holder { get; set; }
    public string HolderName { get; set; }
    public DateTime Since { get; set; }
    public int RatePercent { get; set; }
    public bool AwaitingRate { get; set; }
    public long Collected { get; set; }
    public int Owed { get; set; }
    public uint Viceroy { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public bool Dirty { get; set; }
}
