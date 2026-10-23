using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Server.Logging;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     Shopkeepers who talk (Captain, 2026-10-17: "can we map all those vendors to our NPC personality/chat
///     system"). Every stock vendor at one of Britain's shops gets a persona of its own: its name and title,
///     its shop's spoken name, a trait of its own (chosen by its serial, so the same each run), staying in the
///     shop. It only gains a voice: its own AI keeps it home, and trade words (vendor buy, sell, bank...)
///     still go to the vendor's own menus (Talkers lets them through). What it remembers is kept with its
///     serial across restarts.
/// </summary>
public static class Vendors
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Vendors));

    private static readonly string[] Traits =
    [
        "Cheerful and chatty with every customer", "Gruff, but fair in every price", "Proud of the shop, which was a parent's before",
        "Tired, and dreaming of selling up", "Sharp-eyed for thieves since a robbery last year", "Fond of haggling for the sport of it",
        "Gossips about every customer once they've gone", "Quiet, and glad of a word", "Worried that trade is slow",
        "Boastful of the best goods in Britain", "Kind to the poor, slipping a little extra", "Suspicious of adventurers' coin",
        "Forever polishing the wares", "Full of stories of the old days", "Newly come to the shop, and eager to please",
        "Superstitious about the moons and trade", "Devout, quoting the Virtues", "Grumbles about the throne's taxes"
    ];

    private static readonly Dictionary<uint, List<Talkers.Memory>> _memories = [];
    private static bool _dirty;

    private static string StatePath => Path.Combine(Core.BaseDirectory, "GTUO", "vendors.json");

    public static void Initialize()
    {
        if (File.Exists(StatePath))
        {
            foreach (var (serial, memories) in JsonSerializer.Deserialize<Dictionary<uint, List<Talkers.Memory>>>(
                         File.ReadAllText(StatePath), VoiceLink.Options) ?? [])
            {
                _memories[serial] = memories;
            }
        }

        // After every system has started (the routes' places loaded); then now and then, for vendors who
        // came back to life at their spawners.
        Timer.StartTimer(TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), () => Talkers.Safe(Sweep, "vendors"));
        Timer.StartTimer(TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(60), () => Talkers.Safe(Keep, "vendor memories"));
    }

    private static readonly HashSet<BaseVendor> _voiced = [];

    private static void Sweep()
    {
        var added = 0;

        foreach (var place in Routes.Places)
        {
            if (place.Vendors is not { Length: > 0 })
            {
                continue;
            }

            foreach (var m in Map.Felucca.GetMobilesInRange(place.Location, 10))
            {
                if (m is not BaseVendor { Deleted: false, Alive: true } v || Talkers.IsTalker(v))
                {
                    continue;
                }

                _memories.TryGetValue(v.Serial.Value, out var memories);
                Talkers.AttachTransient(v, PersonaFor(v, place), memories);
                _voiced.Add(v);
                added++;
            }
        }

        if (added > 0)
        {
            logger.Information("GTUO: {Count} shopkeepers given a voice ({Total} in all)", added, _voiced.Count);
        }
    }

    // What they remember, kept by serial every minute.
    private static void Keep()
    {
        _voiced.RemoveWhere(v => v.Deleted);

        foreach (var v in _voiced)
        {
            if (Talkers.MemoriesOf(v) is { Count: > 0 } memories)
            {
                _memories[v.Serial.Value] = memories;
                _dirty = true;
            }
        }

        if (_dirty)
        {
            _dirty = false;
            Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
            File.WriteAllText(StatePath, JsonSerializer.Serialize(_memories, VoiceLink.Options));
        }
    }

    private static Persona PersonaFor(BaseVendor v, Place place)
    {
        var title = string.IsNullOrEmpty(v.Title) ? "the shopkeeper" : v.Title;
        var trade = title.StartsWith("the ", StringComparison.OrdinalIgnoreCase) ? title[4..] : title;
        var shop = place.Spoken;
        var trait = Traits[(int)(v.Serial.Value % (uint)Traits.Length)];

        return new Persona
        {
            Id = "vendor." + v.Serial.Value,
            Name = v.Name,
            Title = title,
            Female = v.Female,
            Card = $"{v.Name}, {trade} at {shop} in Britain. {trait}. Minds the shop and knows the trade well: the " +
                   "wares, the prices, the regulars, the news customers bring. Speaks plainly, with a shopkeeper's easy " +
                   "talk. Reaction to trouble: meek.",
            Rules = "You keep your shop: never offer to lead or follow anyone, and you may not choose shove_and_leave. " +
                    "To trade with you, folk say \"vendor buy\" or \"vendor sell\".",
            Scene = $"Daytime. You are minding {shop}.",
            Reaction = "meek",
            Attacked = ["Thief! Help!", "Help! Guards!", "Leave my shop be!"],
            Callouts = [],
            Fillers = ["Hmm...", "Let me see..."],
            GiveUp = ["Forgive me, my mind's on the stock."],
            Busy = ["One moment, I'm with a customer."],
            Fallback = ["Say \"vendor buy\" to see my wares.", "Can I sell you something?"],
            Router = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["greet"] = [$"Welcome to {shop}!", "Good day! Say \"vendor buy\" to see my wares."],
                ["farewell"] = ["Come again!", "Good day to you."],
                ["name"] = [$"{v.Name}, {title}."],
                ["going"] = ["Nowhere: I've a shop to mind."],
                ["doing"] = ["Minding the shop, as ever.", "Keeping the shelves stocked."],
                ["thanks"] = ["My pleasure.", "Thank you, come again."]
            }
        };
    }
}
