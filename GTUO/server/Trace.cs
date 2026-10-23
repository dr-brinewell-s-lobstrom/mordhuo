using System;
using System.Collections.Generic;
using Server.Commands;
using Server.Gumps;
using Server.Logging;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     What townsfolk did and why, for tuning (Captain, 2026-10-19: behaviour, reactions, lines and decisions in
///     answer to players will be tuned a lot). Every decision that touches a player is noted: what was heard and
///     why this one heard it, how it was answered, the action asked for and what came of it, leading and
///     following, stopping for a player, fights, tempers, muggings. Each note goes to the shard's log, to the
///     townsperson's and the player's recent trail (<c>[GtuoTrace</c>), and down the voice link to the voice host, where the
///     broker writes it to <c>GTUO/llama/logs/</c> beside the model's own requests and answers, so a session on
///     the droplet can be read back without going there.
/// </summary>
public static class Trace
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Trace));

    private const int PerTrail = 80;
    private const int MaxTrails = 4000;

    private static readonly Dictionary<uint, Trail> _trails = [];

    public static void Initialize()
    {
        CommandSystem.Register("GtuoTrace", AccessLevel.GameMaster, OnTraceCommand);
    }

    /// <summary>
    ///     A note on <paramref name="npc" />, with <paramref name="who" /> the player (or other) it concerns.
    ///     <paramref name="text" /> reads after the townsperson's name: "leads Tobin to the bank (britain.bank_1)".
    ///     <paramref name="journal" /> false keeps a frequent one (a walker stopping for a player) out of the
    ///     shard's log; the trail and the link get it all the same.
    /// </summary>
    public static void Note(Mobile npc, Mobile who, string kind, string text, bool journal = true)
    {
        if (npc == null || string.IsNullOrEmpty(text))
        {
            return;
        }

        var now = Core.Now;
        var line = $"{now:HH:mm:ss} [{kind}] {npc.Name}: {text}";
        Add(npc, line, now);

        if (who != null && who != npc)
        {
            Add(who, line, now);
        }

        if (journal)
        {
            logger.Information("GTUO: {Npc} {Text}", npc.Name, text);
        }

        VoiceLink.Send(
            new TraceMessage
            {
                Kind = kind,
                Npc = npc.Name,
                Serial = npc.Serial.Value,
                Who = who?.Name,
                Text = text
            }
        );
    }

    private static void Add(Mobile m, string line, DateTime now)
    {
        if (!_trails.TryGetValue(m.Serial.Value, out var trail))
        {
            if (_trails.Count >= MaxTrails)
            {
                Prune();
            }

            _trails[m.Serial.Value] = trail = new Trail();
        }

        trail.Name = m.Name;
        trail.Last = now;
        trail.Lines.Enqueue(line);

        while (trail.Lines.Count > PerTrail)
        {
            trail.Lines.Dequeue();
        }
    }

    // The least recently noted quarter goes: walkers come and go by the thousand.
    private static void Prune()
    {
        var all = new List<(DateTime Last, uint Serial)>(_trails.Count);

        foreach (var (serial, trail) in _trails)
        {
            all.Add((trail.Last, serial));
        }

        all.Sort((a, b) => a.Last.CompareTo(b.Last));

        for (var i = 0; i < all.Count / 4; i++)
        {
            _trails.Remove(all[i].Serial);
        }
    }

    [Usage("GtuoTrace")]
    [Description("Target a townsperson for what it did and why lately, or a player for every townsperson's dealings with them.")]
    private static void OnTraceCommand(CommandEventArgs e)
    {
        e.Mobile.SendMessage("Target a townsperson, or a player (yourself for your own dealings with townsfolk).");
        e.Mobile.BeginTarget(
            18, false, Server.Targeting.TargetFlags.None, (from, o) =>
            {
                if (o is not Mobile m)
                {
                    from.SendMessage("Not a mobile.");
                    return;
                }

                if (!_trails.TryGetValue(m.Serial.Value, out var trail) || trail.Lines.Count == 0)
                {
                    from.SendMessage($"Nothing noted for {m.Name} since the last restart.");
                    return;
                }

                from.SendGump(new TraceGump(m is PlayerMobile ? $"Townsfolk and {m.Name}" : m.Name, [..trail.Lines]));
            }
        );
    }

    private sealed class Trail
    {
        public readonly Queue<string> Lines = new();
        public DateTime Last;
        public string Name;
    }
}

/// <summary>A trail, newest last, scrolled to read.</summary>
public sealed class TraceGump : DynamicGump
{
    private readonly string _title;
    private readonly string[] _lines;

    public TraceGump(string title, string[] lines) : base(40, 40)
    {
        _title = title;
        _lines = lines;
    }

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        const int width = 760;
        const int height = 520;

        builder.AddPage();
        builder.AddBackground(0, 0, width, height, 5054);
        builder.AddImageTiled(10, 10, width - 20, height - 20, 2624);
        builder.AddAlphaRegion(10, 10, width - 20, height - 20);
        builder.AddLabel(20, 16, 1152, $"GTUO trace: {_title} ({_lines.Length} notes, newest last)");

        // Gump HTML: the lines escaped, so a player's words can't format the page.
        var html = string.Join("<br>", Array.ConvertAll(_lines, l => l.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")));
        builder.AddHtml(20, 44, width - 40, height - 64, $"<basefont color=#FFFFFF>{html}", background: false, scrollbar: true);
    }
}
