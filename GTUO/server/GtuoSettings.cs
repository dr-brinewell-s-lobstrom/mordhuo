using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Server.Json;
using Server.Logging;

namespace Server.Gtuo;

/// <summary>GTUO's server settings (Configuration/GTUO/gtuo.json) and personas (Configuration/GTUO/personas/*.json).</summary>
public sealed class GtuoSettings
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(GtuoSettings));

    public string BrokerHost { get; set; } = "127.0.0.1";
    public int BrokerPort { get; set; } = 2597;
    public int TalkRangeTiles { get; set; } = 2;
    public int LeaveRangeTiles { get; set; } = 4;
    public int SilenceEndsSeconds { get; set; } = 30;
    public int TurnCooldownMs { get; set; } = 2000;
    // Only for a slow answer (a cold slot, a busy server): answers come in under half a second (Captain:
    // "the model is so fast that the staller is not needed at all").
    public int FillerAfterMs { get; set; } = 1500;
    public int SecondFillerAfterMs { get; set; } = 4000;
    public int GiveUpAfterMs { get; set; } = 6000;
    public int MaxHistoryTurns { get; set; } = 8;
    public int ClauseGapMinMs { get; set; } = 900;
    public int ClauseMsPerWord { get; set; } = 250;
    public int CalloutRangeTiles { get; set; } = 8;
    public int CalloutMinSeconds { get; set; } = 20;
    public int CalloutMaxSeconds { get; set; } = 40;
    public int MaxPlayerLineLength { get; set; } = 200;

    /// <summary>After an attack, this long in danger: no router lines, no callouts, the situation in every prompt.</summary>
    public int DangerSeconds { get; set; } = 60;

    /// <summary>A meek persona attacked runs from the attacker this long.</summary>
    public int FleeSeconds { get; set; } = 20;

    /// <summary>A townsperson remembers this many things at most, the newest kept (GTUO.md 7.5).</summary>
    public int MaxMemories { get; set; } = 8;

    // Room for a player's whole line (MaxPlayerLineLength) quoted, with who said it.
    public int MaxMemoryLength { get; set; } = 240;

    /// <summary>The shortest gap between two cries for help.</summary>
    public int AttackedCryGapMs { get; set; } = 8000;

    /// <summary>
    ///     Cries and shouts in a crowd (attacked, fights, tempers): at most CryCrowdMax within CryCrowdTiles of
    ///     each other in any CryCrowdMs, so a riot is heard without flooding the screen. 0: no limit.
    /// </summary>
    public int CryCrowdMax { get; set; } = 3;
    public int CryCrowdTiles { get; set; } = 10;
    public int CryCrowdMs { get; set; } = 4000;
    public Dictionary<string, string> Intents { get; set; } = [];

    /// <summary>An apology (Influence.cs: it forgives an accident) and the ruler's command to stand down.</summary>
    public string ApologyPattern { get; set; } =
        @"\b(sorry|apologi[sz]e|apologies|my apologies|forgive me|pardon me|my mistake|my bad|an accident|didn'?t mean)\b";

    public string CommandPattern { get; set; } =
        @"\b(stop|halt|enough|stand down|cease|desist|leave (me|him|her|them|it) be|lay down your|put (it|that|your \w+) away|go home|be (calm|still|at peace)|calm down|i command)\b";

    public Regex Apology { get; private set; }
    public Regex Command { get; private set; }
    public string MetaPattern { get; set; } = "";

    /// <summary>Internal names that must never be spoken: actions, quests, steps, place tags (7.4).</summary>
    public string LeakPattern { get; set; } = "";

    /// <summary>A recalled memory matching this is small talk, not kept (7.5): greetings, questions.</summary>
    public string TrivialMemoryPattern { get; set; } = "";

    /// <summary>Milliseconds between the steps of a townsperson running away.</summary>
    public int FleeStepMs { get; set; } = 300;

    /// <summary>A fixed townsperson (not the Director's) asked along: how long it walks with the player, and its pace.</summary>
    public int FixedFollowSeconds { get; set; } = 120;
    public int FixedFollowStepMs { get; set; } = 450;

    /// <summary>A line naming anyone this close (on screen) is for them; other townsfolk let it go.</summary>
    public int NameHeardTiles { get; set; } = 18;

    /// <summary>A chat between townsfolk cut short by a player: how long the other hangs about (Ruling 38).</summary>
    public int ChatLingerMinSeconds { get; set; } = 5;
    public int ChatLingerMaxSeconds { get; set; } = 20;

    /// <summary>A persistent townsperson killed (Mirabel) comes back home this long after (Revival.cs).</summary>
    public int RespawnMinutes { get; set; } = 10;

    // Compiled once on load: the router's intents (GTUO.md 7.1a) and the out-of-character filter (7.7).
    public List<(string Name, Regex Pattern)> IntentPatterns { get; private set; } = [];
    public Regex Meta { get; private set; }
    public Regex Leak { get; private set; }
    public Regex TrivialMemory { get; private set; }

    /// <summary>A line no townsperson may say: out of character, or naming the game's internals.</summary>
    public bool Unspeakable(string text) => Meta?.IsMatch(text) == true || Leak?.IsMatch(text) == true;

    public static GtuoSettings Current { get; private set; } = new();
    public static Dictionary<string, Persona> Personas { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public static string ConfigDirectory => Path.Combine(Core.BaseDirectory, "Configuration", "GTUO");

    // ---- set live (the [Gtuo panel): numbers and switches, over gtuo.json's, kept in GTUO/talk.json

    private static string TalkOverridePath => Path.Combine(Core.BaseDirectory, "GTUO", "talk.json");

    /// <summary>gtuo.json's values of the settings the panel shows, before talk.json.</summary>
    public static Dictionary<string, object> TalkDefaults { get; private set; } = [];

    /// <summary>The talk settings that can be set live: numbers and switches (not the broker's address).</summary>
    public static System.Reflection.PropertyInfo[] TalkProperties() =>
        Array.FindAll(
            typeof(GtuoSettings).GetProperties(),
            p => p.GetSetMethod() != null && p.Name is not ("BrokerHost" or "BrokerPort") &&
                 (p.PropertyType == typeof(int) || p.PropertyType == typeof(double) || p.PropertyType == typeof(bool))
        );

    public static HashSet<string> TalkOverridden() => new(ReadTalk().Keys, StringComparer.OrdinalIgnoreCase);

    public static void SetTalk(IEnumerable<(string Key, string Value)> changes)
    {
        var over = ReadTalk();

        foreach (var (key, value) in changes)
        {
            over[key] = value;
        }

        WriteTalk(over);
    }

    public static void ResetTalk(IEnumerable<string> keys)
    {
        var over = ReadTalk();

        foreach (var key in keys)
        {
            over.Remove(key);
        }

        WriteTalk(over);
    }

    private static Dictionary<string, string> ReadTalk()
    {
        var empty = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (!File.Exists(TalkOverridePath))
            {
                return empty;
            }

            foreach (var (k, v) in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(TalkOverridePath)) ?? [])
            {
                empty[k] = v;
            }
        }
        catch (Exception)
        {
            // An unreadable file sets nothing.
        }

        return empty;
    }

    private static void WriteTalk(Dictionary<string, string> over)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(TalkOverridePath)!);
        File.WriteAllText(
            TalkOverridePath,
            System.Text.Json.JsonSerializer.Serialize(over, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }) + "\n"
        );
        ApplyTalkOverrides(false);
    }

    // talk.json's values over gtuo.json's; just loaded, gtuo.json's are kept first as the defaults.
    private static void ApplyTalkOverrides(bool loaded)
    {
        var props = TalkProperties();

        if (loaded || TalkDefaults.Count == 0)
        {
            TalkDefaults = [];

            foreach (var p in props)
            {
                TalkDefaults[p.Name] = p.GetValue(Current);
            }
        }

        var over = ReadTalk();

        foreach (var p in props)
        {
            var value = TalkDefaults[p.Name];

            if (over.TryGetValue(p.Name, out var text) && Parse(p.PropertyType, text) is { } parsed)
            {
                value = parsed;
            }

            p.SetValue(Current, value);
        }
    }

    /// <summary>A number or switch read from what staff typed; null if it isn't one.</summary>
    public static object Parse(Type type, string text)
    {
        text = text?.Trim().ToLowerInvariant();
        var inv = System.Globalization.CultureInfo.InvariantCulture;

        if (type == typeof(bool))
        {
            return text switch
            {
                "true" or "1" or "on" or "yes" => true,
                "false" or "0" or "off" or "no" => false,
                _ => null
            };
        }

        if (type == typeof(int))
        {
            return int.TryParse(text, System.Globalization.NumberStyles.Integer, inv, out var i) ? i : null;
        }

        if (type == typeof(double))
        {
            return double.TryParse(text, System.Globalization.NumberStyles.Float, inv, out var d) ? d : null;
        }

        return null;
    }

    /// <summary>A setting's value as the panel shows it.</summary>
    public static string Show(object value) =>
        value switch
        {
            double d => d.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture),
            bool b => b ? "true" : "false",
            null => "",
            _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture)
        };

    public static void Load()
    {
        var path = Path.Combine(ConfigDirectory, "gtuo.json");
        var settings = File.Exists(path) ? JsonConfig.Deserialize<GtuoSettings>(path) ?? new GtuoSettings() : new GtuoSettings();

        foreach (var (name, pattern) in settings.Intents)
        {
            settings.IntentPatterns.Add((name, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)));
        }

        settings.Meta = string.IsNullOrEmpty(settings.MetaPattern)
            ? null
            : new Regex(settings.MetaPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        settings.Leak = string.IsNullOrEmpty(settings.LeakPattern)
            ? null
            : new Regex(settings.LeakPattern, RegexOptions.CultureInvariant);
        settings.TrivialMemory = string.IsNullOrEmpty(settings.TrivialMemoryPattern)
            ? null
            : new Regex(settings.TrivialMemoryPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        settings.Apology = string.IsNullOrEmpty(settings.ApologyPattern)
            ? null
            : new Regex(settings.ApologyPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        settings.Command = string.IsNullOrEmpty(settings.CommandPattern)
            ? null
            : new Regex(settings.CommandPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        Current = settings;
        ApplyTalkOverrides(true);

        var personas = new Dictionary<string, Persona>(StringComparer.OrdinalIgnoreCase);
        var dir = Path.Combine(ConfigDirectory, "personas");

        if (Directory.Exists(dir))
        {
            foreach (var file in Directory.GetFiles(dir, "*.json"))
            {
                try
                {
                    var persona = JsonConfig.Deserialize<Persona>(file);

                    if (persona != null)
                    {
                        persona.Id = Path.GetFileNameWithoutExtension(file);
                        personas[persona.Id] = persona;
                    }
                }
                catch (Exception ex)
                {
                    logger.Warning(ex, "GTUO: persona {File} could not be read", file);
                }
            }
        }

        Personas = personas;
        logger.Information("GTUO: {Count} personas, voice broker on {Host}:{Port}", personas.Count, settings.BrokerHost, settings.BrokerPort);
    }
}

/// <summary>A townsperson's card and lines (GTUO.md 4, 7.1a, 7.1b, 7.3). Hand-written for G1; pregenerated later.</summary>
public sealed class Persona
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Title { get; set; }
    public bool Female { get; set; }
    // Who they are, in plain words (every request), and what actions they may choose (talk only: the
    // recall never sees the game's names, so a memory can't carry them).
    public string Card { get; set; }
    public string Rules { get; set; }
    public string Scene { get; set; }
    public bool AllowShove { get; set; }

    // Rumours about whoever holds Lord British's throne and Mondain's sanctum, written with those names
    // (Thrones.Rename puts the holders in), told only while someone holds them.
    public string RulerGossip { get; set; }
    public string SanctumGossip { get; set; }

    /// <summary>How they meet violence (GTUO.md 8.2): meek runs, hold and intervene stand and fight.</summary>
    public string Reaction { get; set; } = "hold";

    /// <summary>Cried out the moment they are attacked.</summary>
    public string[] Attacked { get; set; } = [];

    public string[] Callouts { get; set; } = [];
    public string[] Fillers { get; set; } = [];
    public string[] GiveUp { get; set; } = [];
    public string[] Busy { get; set; } = [];
    public string[] Fallback { get; set; } = [];
    public Dictionary<string, string[]> Router { get; set; } = [];

    public static string Pick(string[] lines) => lines is { Length: > 0 } ? lines[Utility.Random(lines.Length)] : null;
}
