using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text.Json;
using Server.Commands;
using Server.Gumps;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     [Gtuo (Captain, 2026-10-18: "a [Gtuo gump with all adjustable values"; "anything we can use a slider for
///     instead of a typed value would help a lot"): every live setting by group, found by reflection. Numbers
///     have a slider (a bar with notches to click, and -/+ for a fine step), switches a box; each takes effect
///     at once. "Type" shows boxes instead, for an exact value and for each slider's range, kept in
///     GTUO/ranges.json so the ranges can be narrowed to sensible limits over time. Changed settings show
///     yellow, with a button back to the default. The Director's are kept in GTUO/director.json, the talk
///     settings in GTUO/talk.json, both over restarts.
/// </summary>
public sealed class SettingsGump : DynamicGump
{
    private const int Rows = 18;
    private const int Notches = 11;
    private const int White = 1152;
    private const int Yellow = 53;
    private const int Grey = 946;

    // The groups, in order, with which Director settings fall in each (by name); the rest are the crowd's.
    private static readonly (string Name, Func<string, bool> Has)[] DirectorGroups =
    [
        ("Tempers", n => n.StartsWith("Temper") || n.StartsWith("Rage") || n.StartsWith("Hit") || n.StartsWith("Witness") ||
                         n.StartsWith("Jostle") || n.StartsWith("Mood") || n.StartsWith("Forget") || n.StartsWith("Pursue") ||
                         n.StartsWith("Yield") || n.StartsWith("Confusion") || n.StartsWith("Brawl") || n == "FightNerve" ||
                         n.StartsWith("Grudge") || n.StartsWith("Heat")),
        ("Fights", n => n.StartsWith("Fight") || n.StartsWith("PileOn")),
        ("Muggers", n => n.Contains("Mugg")),
        ("Chats", n => n.StartsWith("Chat") || n == "BusyTalkingMs"),
        ("Escorts", n => n.StartsWith("Lead") || n.StartsWith("Follow") || n.StartsWith("Escort")),
        ("Pushing", n => n.StartsWith("Push")),
        ("Crowd", _ => true)
    ];

    // "Boats" is MORDHUO's (New Boats, BOATS.md): its settings live in MORDHUO's boats.json, shown here because GTUO may
    // depend on MORDHUO and not the other way round.
    private static readonly string[] GroupOrder = ["Crowd", "Pushing", "Chats", "Escorts", "Muggers", "Fights", "Tempers", "Talk", "Boats"];

    // Read at startup only: changed here, they take effect after a restart.
    private static readonly HashSet<string> RestartOnly = ["TickMs"];

    private readonly string _group;
    private readonly int _page;
    private readonly bool _typing;

    public override bool Singleton => true;

    public SettingsGump(string group = "Tempers", int page = 0, bool typing = false) : base(30, 30)
    {
        _group = Array.IndexOf(GroupOrder, group) >= 0 ? group : "Tempers";
        _page = page;
        _typing = typing;
    }

    public static void Initialize()
    {
        CommandSystem.Register("Gtuo", AccessLevel.GameMaster, e => e.Mobile.SendGump(new SettingsGump()));
    }

    private bool Talk => _group == "Talk";

    private bool Boats => _group == "Boats";

    private static bool Shown(PropertyInfo p) =>
        p.GetSetMethod() != null &&
        (p.PropertyType == typeof(int) || p.PropertyType == typeof(double) || p.PropertyType == typeof(bool));

    private static List<PropertyInfo> PropsOf(string group)
    {
        var list = new List<PropertyInfo>();

        if (group == "Talk")
        {
            list.AddRange(GtuoSettings.TalkProperties());
            return list;
        }

        if (group == "Boats")
        {
            foreach (var p in typeof(Mordhuo.BoatsConfig).GetProperties())
            {
                if (Shown(p))
                {
                    list.Add(p);
                }
            }

            return list;
        }

        foreach (var p in typeof(DirectorSettings).GetProperties())
        {
            if (p.GetSetMethod() == null ||
                p.PropertyType != typeof(int) && p.PropertyType != typeof(double) && p.PropertyType != typeof(bool))
            {
                continue;
            }

            foreach (var (name, has) in DirectorGroups)
            {
                if (has(p.Name))
                {
                    if (name == group)
                    {
                        list.Add(p);
                    }

                    break;
                }
            }
        }

        return list;
    }

    private object Current(PropertyInfo p) =>
        Boats ? p.GetValue(Mordhuo.MordhuoBoats.Config) : p.GetValue(Talk ? GtuoSettings.Current : Walkers.Config.Director);

    private object Default(PropertyInfo p) =>
        Boats ? p.GetValue(Mordhuo.MordhuoBoats.Defaults) :
        Talk ? GtuoSettings.TalkDefaults.GetValueOrDefault(p.Name) : p.GetValue(Walkers.DirectorDefaults);

    private HashSet<string> BoatsOverridden()
    {
        var names = new HashSet<string>();

        foreach (var p in PropsOf("Boats"))
        {
            if (!Equals(Current(p), Default(p)))
            {
                names.Add(p.Name);
            }
        }

        return names;
    }

    private static double Number(object v) => v is bool b ? b ? 1 : 0 : Convert.ToDouble(v, CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ drawing

    protected override void BuildLayout(ref DynamicGumpBuilder builder)
    {
        var props = PropsOf(_group);
        var pages = Math.Max(1, (props.Count + Rows - 1) / Rows);
        var page = Math.Clamp(_page, 0, pages - 1);
        var overridden = Boats ? BoatsOverridden() : Talk ? GtuoSettings.TalkOverridden() : Walkers.DirectorOverridden();
        const int width = 860;
        const int height = 44 + Rows * 24 + 70;

        builder.AddPage();
        builder.AddBackground(0, 0, width, height, 5054);
        builder.AddImageTiled(10, 10, width - 20, height - 20, 2624);
        builder.AddAlphaRegion(10, 10, width - 20, height - 20);

        builder.AddLabel(20, 16, White, (Boats ? "MORDHUO settings: New Boats" : $"GTUO settings: {_group}") + (pages > 1 ? $" ({page + 1}/{pages})" : ""));

        if (_typing)
        {
            builder.AddLabel(345, 16, Grey, "value");
            builder.AddLabel(455, 16, Grey, "slider from");
            builder.AddLabel(565, 16, Grey, "to");
            builder.AddLabel(675, 16, Grey, "default");
        }
        else
        {
            builder.AddLabel(400, 16, Grey, "click the bar or -/+: applies at once");
            builder.AddLabel(705, 16, Grey, "default");
        }

        for (var g = 0; g < GroupOrder.Length; g++)
        {
            var y = 44 + g * 26;
            builder.AddButton(20, y, GroupOrder[g] == _group ? 4006 : 4005, 4007, 100 + g);
            builder.AddLabel(54, y + 2, GroupOrder[g] == _group ? Yellow : White, GroupOrder[g]);
        }

        for (var i = 0; i < Rows && page * Rows + i < props.Count; i++)
        {
            var p = props[page * Rows + i];
            var y = 44 + i * 24;
            var changed = overridden.Contains(p.Name);
            var hue = changed ? Yellow : White;
            var value = Current(p);
            var (min, max, step) = SettingRanges.Of(p, Default(p), Current(p));

            builder.AddLabelCropped(150, y, 185, 20, hue, p.Name + (RestartOnly.Contains(p.Name) ? " (restart)" : ""));

            if (_typing)
            {
                builder.AddImageTiled(343, y, 96, 20, 0xBBC);
                builder.AddTextEntry(347, y, 90, 20, 0, i * 3, GtuoSettings.Show(value));

                if (p.PropertyType != typeof(bool))
                {
                    builder.AddImageTiled(453, y, 96, 20, 0xBBC);
                    builder.AddTextEntry(457, y, 90, 20, 0, i * 3 + 1, Show(min, p));
                    builder.AddImageTiled(563, y, 96, 20, 0xBBC);
                    builder.AddTextEntry(567, y, 90, 20, 0, i * 3 + 2, Show(max, p));
                }

                builder.AddLabelCropped(675, y, 80, 20, Grey, GtuoSettings.Show(Default(p)));
            }
            else if (p.PropertyType == typeof(bool))
            {
                var on = value is true;
                builder.AddButton(345, y, on ? 0xD3 : 0xD2, on ? 0xD2 : 0xD3, 3200 + i);
                builder.AddLabel(372, y, hue, on ? "on" : "off");
                builder.AddLabelCropped(705, y, 70, 20, Grey, GtuoSettings.Show(Default(p)));
            }
            else
            {
                Slider(ref builder, i, y, Number(value), min, max, p, hue);
                builder.AddLabelCropped(705, y, 70, 20, Grey, GtuoSettings.Show(Default(p)));
            }

            if (changed)
            {
                builder.AddButton(775, y, 4017, 4019, 1000 + i);
                builder.AddLabel(808, y, Grey, "def");
            }
        }

        var by = height - 50;

        if (_typing)
        {
            builder.AddButton(150, by, 4023, 4025, 1);
            builder.AddLabel(184, by + 2, White, "Apply");
            builder.AddButton(260, by, 4011, 4013, 5);
            builder.AddLabel(294, by + 2, White, "Back to sliders");
        }
        else
        {
            builder.AddButton(150, by, 4011, 4013, 5);
            builder.AddLabel(184, by + 2, White, "Type values and ranges");
        }

        if (page > 0)
        {
            builder.AddButton(430, by, 4014, 4016, 2);
            builder.AddLabel(464, by + 2, White, "Previous");
        }

        if (page < pages - 1)
        {
            builder.AddButton(540, by, 4005, 4007, 3);
            builder.AddLabel(574, by + 2, White, "Next");
        }

        builder.AddButton(650, by, 4017, 4019, 4);
        builder.AddLabel(684, by + 2, Grey, $"All {_group} to default");
    }

    // value | - [bar with notches] + | the range's ends under the bar
    private static void Slider(ref DynamicGumpBuilder builder, int row, int y, double value, double min, double max, PropertyInfo p, int hue)
    {
        const int barX = 400;
        const int barW = 250;

        builder.AddLabelCropped(343, y, 50, 20, hue, Show(value, p));
        builder.AddButton(380, y + 2, 0x15E3, 0x15E7, 3000 + row);

        var fraction = max > min ? Math.Clamp((value - min) / (max - min), 0, 1) : 0;
        builder.AddImageTiled(barX, y + 6, barW, 8, 0x0A40);
        builder.AddImageTiled(barX, y + 6, Math.Max(1, (int)(barW * fraction)), 8, 0x0BBC);

        for (var n = 0; n < Notches; n++)
        {
            builder.AddButton(barX - 5 + n * barW / (Notches - 1), y + 4, 2103, 2104, 2000 + row * 16 + n);
        }

        builder.AddButton(barX + barW + 8, y + 2, 0x15E1, 0x15E5, 3100 + row);
    }

    private static string Show(double v, PropertyInfo p) =>
        p.PropertyType == typeof(int)
            ? ((int)Math.Round(v)).ToString(CultureInfo.InvariantCulture)
            : v.ToString("0.###", CultureInfo.InvariantCulture);

    // ------------------------------------------------------------------ answering

    public override void OnResponse(NetState sender, in RelayInfo info)
    {
        var from = sender.Mobile;
        var button = info.ButtonID;

        if (from == null || from.AccessLevel < AccessLevel.GameMaster || button == 0)
        {
            return;
        }

        if (button >= 100 && button < 100 + GroupOrder.Length)
        {
            from.SendGump(new SettingsGump(GroupOrder[button - 100], 0, _typing));
            return;
        }

        var props = PropsOf(_group);
        var pages = Math.Max(1, (props.Count + Rows - 1) / Rows);
        var page = Math.Clamp(_page, 0, pages - 1);
        var shown = props.GetRange(page * Rows, Math.Min(Rows, props.Count - page * Rows));

        switch (button)
        {
            case 1:
                {
                    Apply(from, info, shown);
                    from.SendGump(new SettingsGump(_group, page, true));
                    return;
                }
            case 2:
                {
                    from.SendGump(new SettingsGump(_group, page - 1, _typing));
                    return;
                }
            case 3:
                {
                    from.SendGump(new SettingsGump(_group, page + 1, _typing));
                    return;
                }
            case 4:
                {
                    Reset(props.ConvertAll(p => p.Name));
                    from.SendMessage($"GTUO: every {_group} setting back to its default.");
                    from.SendGump(new SettingsGump(_group, page, _typing));
                    return;
                }
            case 5:
                {
                    from.SendGump(new SettingsGump(_group, page, !_typing));
                    return;
                }
        }

        var row = -1;
        double? set = null;

        if (button >= 1000 && button < 1000 + Rows)
        {
            row = button - 1000;

            if (row < shown.Count)
            {
                Reset([shown[row].Name]);
                from.SendMessage($"GTUO: {shown[row].Name} back to its default, {GtuoSettings.Show(Current(shown[row]))}.");
            }

            from.SendGump(new SettingsGump(_group, page, _typing));
            return;
        }

        if (button >= 2000 && button < 2000 + Rows * 16)
        {
            row = (button - 2000) / 16;

            if (row < shown.Count)
            {
                var (min, max, _) = SettingRanges.Of(shown[row], Default(shown[row]), Current(shown[row]));
                set = min + (max - min) * ((button - 2000) % 16) / (Notches - 1);
            }
        }
        else if (button >= 3000 && button < 3000 + Rows || button >= 3100 && button < 3100 + Rows)
        {
            row = button % 100;

            if (row < shown.Count)
            {
                var (_, _, step) = SettingRanges.Of(shown[row], Default(shown[row]), Current(shown[row]));
                set = Number(Current(shown[row])) + (button >= 3100 ? step : -step);
            }
        }
        else if (button >= 3200 && button < 3200 + Rows)
        {
            row = button - 3200;

            if (row < shown.Count)
            {
                set = Current(shown[row]) is true ? 0 : 1;
            }
        }

        if (set is { } v && row >= 0 && row < shown.Count)
        {
            var p = shown[row];
            var before = GtuoSettings.Show(Current(p));
            var text = p.PropertyType == typeof(bool) ? v >= 0.5 ? "true" : "false"
                : p.PropertyType == typeof(int) ? ((int)Math.Round(Math.Max(0, v))).ToString(CultureInfo.InvariantCulture)
                : Math.Round(Math.Max(0, v), 4).ToString("0.####", CultureInfo.InvariantCulture);
            Save([(p.Name, text)]);
            from.SendMessage($"GTUO: {p.Name} {before} -> {GtuoSettings.Show(Current(p))}.");
        }

        from.SendGump(new SettingsGump(_group, page, _typing));
    }

    // The typed page: values that changed, and slider ranges.
    private void Apply(Mobile from, in RelayInfo info, List<PropertyInfo> shown)
    {
        var changes = new List<(string, string)>();
        var report = new List<string>();

        for (var i = 0; i < shown.Count; i++)
        {
            var p = shown[i];
            var text = info.GetTextEntry(i * 3)?.Trim();
            var now = GtuoSettings.Show(Current(p));

            if (!string.IsNullOrEmpty(text) && text != now)
            {
                if (GtuoSettings.Parse(p.PropertyType, text) is { } value)
                {
                    changes.Add((p.Name, GtuoSettings.Show(value)));
                    report.Add($"{p.Name} {now} -> {GtuoSettings.Show(value)}");
                }
                else
                {
                    from.SendMessage(0x22, $"{p.Name}: \"{text}\" isn't a {(p.PropertyType == typeof(bool) ? "true or false" : "number")}; left at {now}.");
                }
            }

            if (p.PropertyType == typeof(bool))
            {
                continue;
            }

            var (min, max, _) = SettingRanges.Of(p, Default(p), Current(p));
            var minText = info.GetTextEntry(i * 3 + 1)?.Trim();
            var maxText = info.GetTextEntry(i * 3 + 2)?.Trim();
            var newMin = double.TryParse(minText, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) ? a : min;
            var newMax = double.TryParse(maxText, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) ? b : max;

            if ((newMin != min || newMax != max) && newMax > newMin)
            {
                SettingRanges.Set(p.Name, newMin, newMax);
                report.Add($"{p.Name}'s slider {Show(newMin, p)} to {Show(newMax, p)}");
            }
        }

        if (changes.Count > 0)
        {
            Save(changes);
        }

        if (report.Count > 0)
        {
            from.SendMessage($"GTUO: {string.Join(", ", report)}.");
        }
    }

    private void Save(List<(string, string)> changes)
    {
        if (Boats)
        {
            foreach (var (name, text) in changes)
            {
                var p = typeof(Mordhuo.BoatsConfig).GetProperty(name);

                if (p != null && GtuoSettings.Parse(p.PropertyType, text) is { } value)
                {
                    Mordhuo.MordhuoBoats.Set(name, value);
                }
            }
        }
        else if (Talk)
        {
            GtuoSettings.SetTalk(changes);
        }
        else
        {
            Walkers.SetDirector(changes);
        }
    }

    private void Reset(List<string> names)
    {
        if (Boats)
        {
            Mordhuo.MordhuoBoats.Reset(names);
        }
        else if (Talk)
        {
            GtuoSettings.ResetTalk(names);
        }
        else
        {
            Walkers.ResetDirector(names);
        }
    }
}

/// <summary>
///     Each slider's range: set in the panel (GTUO/ranges.json), else guessed from the default: shares and
///     chances (a fraction at most 1) 0 to 1; anything else 0 to four times its default (at least 10). The
///     fine step is about a hundredth of the range, rounded to 1, 2 or 5 of a power of ten.
/// </summary>
public static class SettingRanges
{
    private static Dictionary<string, double[]> _ranges;

    // Ranges the guess from the default would get wrong (a factor of 1 isn't a share, 0 to 1), unless set.
    private static readonly Dictionary<string, double[]> Builtin = new(StringComparer.OrdinalIgnoreCase)
    {
        ["DensityFactor"] = [0, 8]
    };

    private static string FilePath => Path.Combine(Core.BaseDirectory, "GTUO", "ranges.json");

    public static (double Min, double Max, double Step) Of(PropertyInfo p, object defaultValue, object current = null)
    {
        Load();

        double min, max;

        if ((_ranges.TryGetValue(p.Name, out var r) || Builtin.TryGetValue(p.Name, out r)) && r.Length == 2 && r[1] > r[0])
        {
            (min, max) = (r[0], r[1]);
        }
        else
        {
            var d = defaultValue is bool ? 1 : Convert.ToDouble(defaultValue ?? 0, CultureInfo.InvariantCulture);
            min = 0;
            max = p.PropertyType == typeof(double) && d <= 1 ? 1 : Math.Max(10, Math.Ceiling(d * 4));

            // Never short of the value now (set by hand past the guess).
            if (current is int or double)
            {
                max = Math.Max(max, Math.Ceiling(Convert.ToDouble(current, CultureInfo.InvariantCulture)));
            }
        }

        var raw = (max - min) / 100;
        var power = Math.Pow(10, Math.Floor(Math.Log10(Math.Max(raw, 1e-9))));
        var step = raw / power < 1.5 ? power : raw / power < 3.5 ? 2 * power : raw / power < 7.5 ? 5 * power : 10 * power;

        if (p.PropertyType == typeof(int))
        {
            step = Math.Max(1, Math.Round(step));
        }

        return (min, max, step);
    }

    public static void Set(string name, double min, double max)
    {
        Load();
        _ranges[name] = [min, max];
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(_ranges, new JsonSerializerOptions { WriteIndented = true }) + "\n");
    }

    private static void Load()
    {
        if (_ranges != null)
        {
            return;
        }

        _ranges = new Dictionary<string, double[]>(StringComparer.OrdinalIgnoreCase);

        try
        {
            if (File.Exists(FilePath))
            {
                foreach (var (k, v) in JsonSerializer.Deserialize<Dictionary<string, double[]>>(File.ReadAllText(FilePath)) ?? [])
                {
                    _ranges[k] = v;
                }
            }
        }
        catch (Exception)
        {
            // An unreadable file: the guessed ranges.
        }
    }
}
