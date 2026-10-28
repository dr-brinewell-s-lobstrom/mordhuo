using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Server.Items;
using Server.Mobiles;
using Server.Mordhuo;

namespace Server.Gtuo;

/// <summary>
///     The town criers and the paper (Captain, 2026-10-27: "an in game newspaper (book?) item, blessed, all players
///     carry and town crier at bank drops them on request, which always has latest chronicle"). A crier stands by each
///     of Britain's banks (CrierPlaces): asked for the news, the paper or the Chronicle, they hand over a copy to one
///     who has none (MORDHUO's ChronicleBook, set from the latest edition each time it is opened); every
///     CrierShoutSeconds, with a player in earshot, they cry a headline. The paper prints the Chronicle as the town
///     reads it: what has become news (a day/night after it happened) or was proclaimed, nothing hushed, newest first.
/// </summary>
public static partial class Walkers
{
    private static readonly Regex CrierWords = new(@"\b(news|newspaper|paper|chronicle|crier|headlines?)\b",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly string[] CrierNames = ["Tobias", "Wenna", "Aldous", "Merryn"];
    private const string CrierTitle = "the town crier";

    private static readonly List<Mobile> _criers = [];
    private static readonly Dictionary<Serial, long> _crierNextShout = [];
    private static readonly Dictionary<Serial, int> _crierHeadline = [];
    private static readonly Dictionary<Serial, long> _crierAsked = [];
    private static long _nextCrierCheck;

    // Once a minute: a crier at each bank, the one already there kept (they are in the world save, like the Viceroys).
    private static void EnsureCriers(long now)
    {
        if (now - _nextCrierCheck < 0)
        {
            return;
        }

        _nextCrierCheck = now + 60000;
        ChronicleBook.Edition ??= Edition;
        _criers.RemoveAll(c => c.Deleted);

        if (!D.CriersEnabled)
        {
            foreach (var c in _criers)
            {
                c.Delete();
            }

            _criers.Clear();
            return;
        }

        var i = 0;

        foreach (var tag in (D.CrierPlaces ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var name = CrierNames[i++ % CrierNames.Length];

            if (!Routes.ByTag.TryGetValue(tag, out var place))
            {
                continue;
            }

            var at = new Point3D(place.X, place.Y, Map.Felucca.GetAverageZ(place.X, place.Y));
            Mobile found = null;

            foreach (var m in Map.Felucca.GetMobilesInRange(at, 4))
            {
                if (m is Actor { Deleted: false } a && a.Title == CrierTitle)
                {
                    found = a;
                    break;
                }
            }

            if (found == null && CrierSpot(at) is { } spot)
            {
                found = MakeCrier(name, spot);
            }

            if (found != null && !_criers.Contains(found))
            {
                _criers.Add(found);
            }
        }
    }

    // A free tile beside the place, not on it (walkers come and go there).
    private static Point3D? CrierSpot(Point3D at)
    {
        for (var r = 1; r <= 3; r++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                    {
                        continue;
                    }

                    var x = at.X + dx;
                    var y = at.Y + dy;
                    var z = Map.Felucca.GetAverageZ(x, y);

                    if (Map.Felucca.CanSpawnMobile(x, y, z))
                    {
                        return new Point3D(x, y, z);
                    }
                }
            }
        }

        return null;
    }

    private static Mobile MakeCrier(string name, Point3D spot)
    {
        var c = new Actor();

        foreach (var item in c.Items.ToArray())
        {
            if (item.Layer != Layer.Backpack)
            {
                item.Delete();
            }
        }

        c.Female = name is "Wenna" or "Merryn";
        c.Body = c.Female ? 0x191 : 0x190;
        c.Name = name;
        c.Title = CrierTitle;
        c.Blessed = true;
        c.CantWalk = true;
        c.SpeechHue = 0x3B2;
        Utility.AssignRandomHair(c);
        c.FacialHairItemID = 0;
        c.EquipItem(new FancyShirt(0x4A1));
        c.EquipItem(new LongPants(0x1BB));
        c.EquipItem(new Boots());
        c.EquipItem(new FeatheredHat(0x4A1));
        c.MoveToWorld(spot, Map.Felucca);
        logger.Information("GTUO: {Name} the town crier placed at {Spot}", name, spot);
        return c;
    }

    /// <summary>
    ///     A player's line near a crier asking for the news (Talkers.OnSpeech): the crier answers, with a copy for one
    ///     who has none, and no townsperson takes the line up.
    /// </summary>
    public static bool CrierTakes(PlayerMobile pm, string text)
    {
        if (!D.CriersEnabled || !CrierWords.IsMatch(text ?? ""))
        {
            return false;
        }

        foreach (var c in _criers)
        {
            if (c.Deleted || c.Map != pm.Map || !c.InRange(pm, D.CrierHearTiles))
            {
                continue;
            }

            // A line naming someone else near ("Neron, what news have you heard?") is theirs, not the crier's.
            if (!Talkers.Names(c.Name, text) && !text.Contains("crier", StringComparison.OrdinalIgnoreCase) && NamesAnother(pm, c, text))
            {
                return false;
            }

            var now = Core.TickCount;

            if (_crierAsked.TryGetValue(pm.Serial, out var next) && now - next < 0)
            {
                return true;
            }

            _crierAsked[pm.Serial] = now + 4000;
            c.Direction = c.GetDirectionTo(pm);

            if (ChronicleBook.Give(pm))
            {
                CrierSay(c, $"Here you are, {pm.Name}: the Britain Chronicle, all the news a crier can carry. It is always today's.");
            }
            else
            {
                CrierSay(c, Headlines(1).FirstOrDefault() is { } h
                    ? $"You've a copy already, and it's always today's. The talk is: {h}"
                    : "You've a copy already, and it's always today's. Little enough has happened.");
            }

            return true;
        }

        return false;
    }

    private static bool NamesAnother(PlayerMobile pm, Mobile crier, string text)
    {
        foreach (var m in pm.Map.GetMobilesInRange(pm.Location, 12))
        {
            if (m != pm && m != crier && m.Alive && Talkers.Names(m.Name, text))
            {
                return true;
            }
        }

        return false;
    }

    // Every few seconds (ChronicleTick): each crier with a player in earshot cries a headline now and then, in turn.
    private static void CrierShouts(long now)
    {
        if (!D.CriersEnabled)
        {
            return;
        }

        foreach (var c in _criers)
        {
            if (c.Deleted || _crierNextShout.TryGetValue(c.Serial, out var next) && now - next < 0)
            {
                continue;
            }

            var heard = false;

            foreach (var m in c.Map.GetMobilesInRange(c.Location, 16))
            {
                if (m is PlayerMobile { Alive: true })
                {
                    heard = true;
                    break;
                }
            }

            if (!heard)
            {
                continue;
            }

            _crierNextShout[c.Serial] = now + Math.Max(20, D.CrierShoutSeconds) * 1000L;
            var heads = Headlines(5).ToList();

            if (heads.Count == 0)
            {
                CrierSay(c, "The Britain Chronicle! Ask me for the news!");
                continue;
            }

            var n = _crierHeadline.TryGetValue(c.Serial, out var k) ? k : 0;
            _crierHeadline[c.Serial] = n + 1;
            CrierSay(c, $"Hear ye, hear ye! {heads[n % heads.Count]}");
        }
    }

    private static void CrierSay(Mobile c, string line)
    {
        c.Say(line);
        logger.Information("GTUO: {Name} the town crier says: \"{Line}\"", c.Name, line);
    }

    // What the paper prints: news (a day/night old) or proclaimed, nothing hushed, newest first.
    private static IEnumerable<ChronicleEntry> Printed()
    {
        var delay = TimeSpan.FromMinutes(D.ChronicleDelayMinutes);
        var now = Core.Now;
        return Entries().Where(e => !e.Hushed && (e.Public || now - e.When >= delay)).OrderByDescending(e => e.When);
    }

    private static IEnumerable<string> Headlines(int count) =>
        Printed().OrderByDescending(e => e.Weight).ThenByDescending(e => e.When).Take(count).Select(e => e.Text);

    /// <summary>The paper's edition (ChronicleBook.Edition): headed by day, newest first, as far back as the Chronicle goes.</summary>
    private static List<string> Edition(Mobile reader)
    {
        var lines = new List<string> { "~ The Britain Chronicle ~", "All the news a town crier can carry, as the town tells it." };
        string day = null;

        foreach (var e in Printed().Take(Math.Max(1, D.ChroniclePaperEntries)))
        {
            var when = NewsAgo(e.When);

            if (when != day)
            {
                day = when;
                lines.Add($"~ {char.ToUpperInvariant(when[0])}{when[1..]} ~");
            }

            lines.Add(e.Text);
        }

        return lines.Count > 2 ? lines : [];
    }
}
