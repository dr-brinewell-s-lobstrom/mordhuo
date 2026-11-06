using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Server.Commands;
using Server.Items;
using Server.Json;
using Server.Logging;
using Server.Mobiles;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     The Director's crowd (GTUO.md 5, G3): townsfolk walking Britain's streets on errands. They are
///     made just out of sight of a player, already on their way somewhere, walk the baked routes
///     (Routes.cs) a step at a time, stop in a shop a while, then go on or, unseen, go home: deleted.
///     Each talks, with a persona made from its type (config/townsfolk.json) and its errand.
///     Walkers are stock Actors, so the save holds nothing of GTUO's; any left over at a restart are
///     removed (walkers.json lists them).
/// </summary>
public static partial class Walkers
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Walkers));

    private static readonly List<Walker> _walkers = [];
    private static readonly Dictionary<Mobile, Walker> _byNpc = [];

    // Every walker made since startup, gone home or not: the world save loaded at a restart can be older
    // than a walker's going home, and brings it back. All are removed at the next startup.
    private static readonly HashSet<uint> _everMade = [];
    private static readonly HashSet<uint> _recentlyGone = [];
    private static readonly Dictionary<uint, long> _goneAt = [];

    private static void Gone(Mobile npc)
    {
        _recentlyGone.Add(npc.Serial.Value);
        _goneAt[npc.Serial.Value] = Core.TickCount;
    }
    private static readonly List<Mobile> _players = [];
    private static readonly HashSet<string> _unknownItems = new(StringComparer.OrdinalIgnoreCase);
    private static long _nextDirect, _nextReport;
    private static bool _dirty;
    private static int _made, _retired, _stuck;

    public static TownsfolkConfig Config { get; private set; } = new();
    private static DirectorSettings D => Config.Director;

    private static string ConfigPath => Path.Combine(GtuoSettings.ConfigDirectory, "townsfolk.json");
    private static string StatePath => Path.Combine(Core.BaseDirectory, "GTUO", "walkers.json");

    public static void Initialize()
    {
        Load();
        RemoveLeftovers();

        // Once every system has started (Talkers has its attachments): any walker the lists missed.
        Timer.StartTimer(TimeSpan.Zero, SweepOrphans);
        CommandSystem.Register("GtuoDirector", AccessLevel.GameMaster, OnDirectorCommand);
        Server.Mordhuo.MordhuoRules.PlayerDied += pm => Talkers.Safe(() => PlayerDied(pm), "player death");
        // Often, so each pass is short: a walker steps when its time comes, and a pass doing a large crowd's
        // steps all at once held the shard's 60 Hz loop up (on the droplet's shared vCPU most of all).
        var tick = TimeSpan.FromMilliseconds(Math.Clamp(D.TickMs, 10, 100));
        Timer.StartTimer(tick, tick, Tick);
    }

    public static void Load()
    {
        Config = File.Exists(ConfigPath) ? JsonConfig.Deserialize<TownsfolkConfig>(ConfigPath) ?? new() : new();
        _baseDirector = JsonSerializer.Serialize(Config.Director);
        _overrideStamp = default;
        CheckOverrides();
        _unknownItems.Clear();
        CheckOutfits();
        LoadPeople();
        logger.Information(
            "GTUO: {Types} townsfolk types, {People} people ({Dead} dead), Director {State}",
            Config.Types.Count, _people.Count, _dead.Count, D.Enabled ? "on" : "off"
        );
    }

    // ------------------------------------------------------------------ the people (G4)

    // Britain's people (corpus/pregen.py → config/people/*.json), by type; who is out walking now; who has
    // been killed (dead stays dead); and what each remembers between walks.
    private static readonly Dictionary<string, Person> _people = [];
    private static readonly Dictionary<string, List<Person>> _peopleByType = [];
    private static readonly HashSet<string> _out = [];
    private static readonly Dictionary<string, PersonState> _personStates = [];
    private static readonly HashSet<string> _dead = [];
    private static bool _peopleDirty;
    private static long _nextPeopleSave;

    private static string PeopleDir => Path.Combine(GtuoSettings.ConfigDirectory, "people");
    private static string PeopleStatePath => Path.Combine(Core.BaseDirectory, "GTUO", "people.json");

    private static void LoadPeople()
    {
        _people.Clear();
        _peopleByType.Clear();

        if (Directory.Exists(PeopleDir))
        {
            foreach (var file in Directory.GetFiles(PeopleDir, "*.json"))
            {
                foreach (var p in JsonSerializer.Deserialize<List<Person>>(File.ReadAllText(file), PersonJson) ?? [])
                {
                    if (string.IsNullOrEmpty(p.Id) || string.IsNullOrEmpty(p.Name))
                    {
                        continue;
                    }

                    AddPerson(p);
                }
            }
        }

        _personStates.Clear();
        _dead.Clear();

        if (File.Exists(PeopleStatePath))
        {
            foreach (var s in JsonSerializer.Deserialize<List<PersonState>>(File.ReadAllText(PeopleStatePath), VoiceLink.Options) ?? [])
            {
                _personStates[s.Id] = s;

                if (s.Dead)
                {
                    _dead.Add(s.Id);
                }
            }
        }

        LoadNewcomersAndGrudges();
    }

    private static readonly JsonSerializerOptions PersonJson = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    private static void SavePeople()
    {
        _peopleDirty = false;
        Directory.CreateDirectory(Path.GetDirectoryName(PeopleStatePath)!);
        var keep = new List<PersonState>(_personStates.Count);

        // A newcomer out walking with nothing to carry yet isn't one of Britain's people (People.cs).
        foreach (var s in _personStates.Values)
        {
            if (!IsNewcomer(s.Id) || Noteworthy(s))
            {
                keep.Add(s);
            }
        }

        File.WriteAllText(PeopleStatePath, JsonSerializer.Serialize(keep, VoiceLink.Options));
    }

    private static PersonState StateOf(string id)
    {
        if (!_personStates.TryGetValue(id, out var s))
        {
            _personStates[id] = s = new PersonState { Id = id };
        }

        return s;
    }

    // Someone of the type not out walking and not dead; none left (or no people yet), a newcomer (People.cs).
    private static Person PickPerson(TownsfolkType type)
    {
        if (_forcedPerson is { } forced && forced.Type == type.Id)
        {
            _forcedPerson = null;
            return forced;
        }

        var free = new List<Person>();

        foreach (var p in _peopleByType.TryGetValue(type.Id, out var list) ? list : [])
        {
            if (!_out.Contains(p.Id) && !_dead.Contains(p.Id))
            {
                free.Add(p);
            }
        }

        return free.Count > 0 ? free[Utility.Random(free.Count)] : Newcomer(type);
    }

    // What they remember goes home with them, for next time.
    private static void KeepMemories(Walker w)
    {
        if (w.Person != null && Talkers.MemoriesOf(w.Npc) is { } memories)
        {
            StateOf(w.Person.Id).Memories = memories;
            _peopleDirty = true;
        }
    }

    // ------------------------------------------------------------------ the Director

    private static void Tick()
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();

        try
        {
            Run();
        }
        catch (Exception ex)
        {
            // GTUO must never take the shard down (§3a): the crowd stands down, the shard goes on.
            D.Enabled = false;
            logger.Error(ex, "GTUO: the Director failed and is off; [GtuoDirector on to try again");
        }

        Stats.WalkersTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
    }

    private static void Run()
    {
        var now = Core.TickCount;

        if (now - _nextDirect >= 0)
        {
            _nextDirect = now + 1000;
            var start = System.Diagnostics.Stopwatch.GetTimestamp();
            Direct(now);
            Stats.DirectTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
            Census();
        }

        for (var i = _walkers.Count - 1; i >= 0; i--)
        {
            var w = _walkers[i];

            if (w.Npc.Deleted)
            {
                // Not retired by the Director: killed (or deleted by staff). The dead stay dead.
                _walkers.RemoveAt(i);
                _byNpc.Remove(w.Npc);
                Gone(w.Npc);

                // One verdict for everything that answers the death (Deaths.cs): the killer (a follower's kill is
                // its master's when it started it, or is a summoned horror), murder or not, and who saw it.
                var verdict = Verdict(w.Npc);
                var killer = verdict.Killer;
                CrowdEvent("dead", w.Npc, killer);
                KilledOutright(w.Npc, killer, now);
                DeadSeen(w.Npc.Name, w.Npc, verdict.Witnesses);
                HeatMurder(verdict);
                ChronicleDeath(w.Npc, verdict);

                if (w.Person != null)
                {
                    Died(w.Person);
                    logger.Information("GTUO: {Name} ({Id}) is dead", w.Person.Name, w.Person.Id);
                }

                _dirty = true;
                continue;
            }

            Walk(w, now);
        }
    }

    private static void Direct(long now)
    {
        CheckOverrides();

        // The list of walkers made, kept every ten seconds at most (with a big crowd it changes every second).
        if (_dirty && now - _nextStateSave >= 0)
        {
            _dirty = false;
            _nextStateSave = now + 10000;
            SaveState();
        }

        // What those out walking remember, kept every minute: a restart deletes walkers without retiring them.
        if (now - _nextPeopleSave >= 0)
        {
            _nextPeopleSave = now + 60000;

            foreach (var w in _walkers)
            {
                KeepMemories(w);
            }

            if (_peopleDirty)
            {
                SavePeople();
            }
        }
        else if (_peopleDirty && _walkers.Count == 0)
        {
            SavePeople();
        }

        _players.Clear();
        _absent = 0;

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Map == Map.Felucca && Routes.Bounds.Contains(pm.Location))
            {
                if (Absent(pm, now))
                {
                    _absent++;
                }
                else
                {
                    _players.Add(pm);
                }
            }
        }

        // Kept a while after a logout, so an auto-reconnect comes back as idle as it left.
        var keepMs = Math.Max(1, D.IdleMinutes) * 60000L;

        foreach (var (m, a) in _activity)
        {
            if (now - a.Seen > keepMs)
            {
                _activity.Remove(m);
            }
        }

        // Unseen a while: gone home.
        for (var i = _walkers.Count - 1; i >= 0; i--)
        {
            var w = _walkers[i];

            if (Near(w.Npc.Location, D.NearTiles + 6))
            {
                w.LastSeen = now;
            }
            // Off every screen long enough, home: a chase (Tempers.cs) included, never a conversation.
            else if (now - w.LastSeen > D.RetireUnseenSeconds * 1000L && (!Talkers.Busy(w.Npc) || Tempers.Engaged(w.Npc)))
            {
                Retire(w);
            }
        }

        if (now - _nextReport >= 0)
        {
            _nextReport = now + 60000;

            if (_players.Count > 0 || _walkers.Count > 0)
            {
                logger.Information("GTUO: Director: {Status}", Status());
            }
        }

        if (!D.Enabled || Routes.Graph == null || Config.Types.Count == 0)
        {
            return;
        }

        StartChats(now);
        Fights(now);
        Grudges(now);
        WatchDeaths();
        ChronicleTick(now);
        HeatTick(now);
        CrowdSnapshot();

        // Each player in town gets a street around them: up to PerPlayer walkers near, a few at a time.
        var density = Math.Max(0, D.DensityFactor);
        var budget = (int)Math.Round(D.SpawnPerSecond * density);
        var maxWalkers = (int)Math.Round(D.MaxWalkers * density);

        if (D.TownCap > 0 && maxWalkers > D.TownCap)
        {
            maxWalkers = D.TownCap;
        }
        var perPlayer = (int)Math.Round(D.PerPlayer * density);
        _unseenNodes = null;

        foreach (var p in _players)
        {
            if (budget <= 0 || _walkers.Count >= maxWalkers)
            {
                break;
            }

            // Counted out to the spawn ring's far edge: counting only to NearTiles missed those just made
            // beyond it, and the Director made more and more (the density study, 2026-10-18).
            var near = 0;
            var reach = Math.Max(D.NearTiles, D.SpawnMaxTiles);

            foreach (var w in _walkers)
            {
                if (w.Npc.InRange(p.Location, reach))
                {
                    near++;
                }
            }

            for (var n = near; n < perPlayer && budget > 0 && _walkers.Count < maxWalkers; n++)
            {
                budget--;

                if (Spawn(p, now) == null)
                {
                    break;
                }
            }
        }
    }

    // Two walkers passing close, where a player can see, now and then stop for a word (Ruling 38). A few
    // chats at once at most: each line is a model request.
    private static void StartChats(long now)
    {
        if (Talkers.ChatCount >= D.MaxChats)
        {
            return;
        }

        for (var i = 0; i < _walkers.Count; i++)
        {
            var a = _walkers[i];

            if (!CanChat(a, now))
            {
                continue;
            }

            if (!Near(a.Npc.Location, D.ViewTiles))
            {
                continue;
            }

            // Those standing close, from the map's sectors (every pair of walkers was too many in a crowd).
            Walker b = null;

            foreach (var m in a.Npc.Map.GetMobilesInRange(a.Npc.Location, D.ChatRangeTiles))
            {
                if (m != a.Npc && _byNpc.TryGetValue(m, out var other) && CanChat(other, now))
                {
                    b = other;
                    break;
                }
            }

            if (b == null)
            {
                continue;
            }

            // Met: whether they stop or not, not again for a while.
            a.NextChat = b.NextChat = now + D.ChatCooldownSeconds * 1000L;

            if (Utility.RandomDouble() < D.ChatChance &&
                Talkers.StartChat(a.Npc, b.Npc, Utility.RandomMinMax(D.ChatMinLines, D.ChatMaxLines)))
            {
                WordOfMouth(a, b);

                if (Talkers.ChatCount >= D.MaxChats)
                {
                    return;
                }
            }
        }
    }

    // The crowd as players see it, for Stats: how many townsfolk in each player's view, and near them.
    private static void Census()
    {
        int walking = 0, lingering = 0, stopped = 0, inViewMax = 0;
        long inView = 0, near = 0;
        _stoppedFor.Clear();

        foreach (var w in _walkers)
        {
            if (w.Lingering)
            {
                lingering++;
            }
            else if (w.Watcher != null)
            {
                stopped++;
                _stoppedFor[w.Watcher] = _stoppedFor.GetValueOrDefault(w.Watcher) + 1;
            }
            else
            {
                walking++;
            }
        }

        foreach (var p in _players)
        {
            var seen = 0;

            foreach (var w in _walkers)
            {
                if (w.Npc.InRange(p.Location, D.ViewTiles))
                {
                    seen++;
                    near += w.Npc.InRange(p.Location, D.NearTiles) ? 1 : 0;
                }
                else if (w.Npc.InRange(p.Location, D.NearTiles))
                {
                    near++;
                }
            }

            inView += seen;
            inViewMax = Math.Max(inViewMax, seen);
        }

        var free = 0;

        foreach (var p in _people.Values)
        {
            free += !_out.Contains(p.Id) && !_dead.Contains(p.Id) ? 1 : 0;
        }

        var n = Math.Max(1, _players.Count);
        Stats.Second(
            D.StatsCsv, _players.Count, _walkers.Count, walking, lingering, stopped, (double)inView / n, inViewMax,
            (double)near / n, free, Talkers.ChatCount
        );
    }

    // ------------------------------------------------------------------ live settings

    // Distribution/GTUO/director.json: Director settings over townsfolk.json's, reread whenever it changes,
    // without a restart (the density study; staff: [GtuoDirector set <key> <value>, [GtuoDirector unset).
    // Deleted, townsfolk.json's own settings again.
    private static string OverridePath => Path.Combine(Core.BaseDirectory, "GTUO", "director.json");
    private static string _baseDirector;
    private static DateTime _overrideStamp;

    private static readonly JsonSerializerOptions DirectorJson = new()
    {
        PropertyNameCaseInsensitive = true, WriteIndented = true
    };

    private static void CheckOverrides()
    {
        var stamp = File.Exists(OverridePath) ? File.GetLastWriteTimeUtc(OverridePath) : DateTime.MinValue;

        if (stamp == _overrideStamp)
        {
            return;
        }

        _overrideStamp = stamp;
        ApplyOverrides();
    }

    private static void ApplyOverrides()
    {
        var merged = System.Text.Json.Nodes.JsonNode.Parse(_baseDirector ?? JsonSerializer.Serialize(new DirectorSettings()))!.AsObject();
        var applied = new List<string>();

        if (File.Exists(OverridePath))
        {
            try
            {
                var over = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(OverridePath))?.AsObject();

                foreach (var (key, value) in over ?? [])
                {
                    var name = FindKey(merged, key);

                    if (name == null)
                    {
                        logger.Warning("GTUO: director.json: no Director setting {Key}", key);
                        continue;
                    }

                    merged[name] = value?.DeepClone();
                    applied.Add($"{name} {value?.ToJsonString()}");
                }
            }
            catch (Exception ex)
            {
                logger.Warning("GTUO: director.json unreadable, townsfolk.json's settings kept: {Error}", ex.Message);
                return;
            }
        }

        var enabled = D.Enabled;
        Config.Director = merged.Deserialize<DirectorSettings>(DirectorJson) ?? new DirectorSettings();

        // On or off is staff's ([GtuoDirector on|off) unless the file says.
        if (!applied.Exists(a => a.StartsWith("Enabled ", StringComparison.Ordinal)))
        {
            Config.Director.Enabled = enabled;
        }

        logger.Information(
            "GTUO: Director settings {From}",
            applied.Count > 0 ? "from director.json: " + string.Join(", ", applied) : "from townsfolk.json"
        );
    }

    private static string FindKey(System.Text.Json.Nodes.JsonObject o, string key)
    {
        foreach (var (k, _) in o)
        {
            if (k.Equals(key, StringComparison.OrdinalIgnoreCase))
            {
                return k;
            }
        }

        return null;
    }

    private static void SetOverride(string key, string value) => SetDirector([(key, value)]);

    /// <summary>The Director's settings as townsfolk.json has them, before director.json.</summary>
    public static DirectorSettings DirectorDefaults =>
        JsonSerializer.Deserialize<DirectorSettings>(_baseDirector ?? "{}", DirectorJson) ?? new DirectorSettings();

    /// <summary>The settings director.json sets.</summary>
    public static HashSet<string> DirectorOverridden()
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (k, _) in ReadOverrides())
        {
            keys.Add(k);
        }

        return keys;
    }

    /// <summary>Settings set live (the [Gtuo panel, [GtuoDirector set), kept in director.json.</summary>
    public static void SetDirector(IEnumerable<(string Key, string Value)> changes)
    {
        var over = ReadOverrides();
        var names = System.Text.Json.Nodes.JsonNode.Parse(_baseDirector ?? "{}")!.AsObject();

        foreach (var (key, value) in changes)
        {
            var name = FindKey(names, key) ?? key;

            if (FindKey(over, name) is { } existing)
            {
                over.Remove(existing);
            }

            over[name] = bool.TryParse(value, out var b) ? b :
                double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
                    ? (System.Text.Json.Nodes.JsonNode)(v % 1 == 0 && Math.Abs(v) < int.MaxValue ? (int)v : v)
                    : value;
        }

        WriteOverrides(over);
    }

    /// <summary>Settings back to townsfolk.json's.</summary>
    public static void ResetDirector(IEnumerable<string> keys)
    {
        var over = ReadOverrides();

        foreach (var key in keys)
        {
            if (FindKey(over, key) is { } existing)
            {
                over.Remove(existing);
            }
        }

        WriteOverrides(over);
    }

    private static System.Text.Json.Nodes.JsonObject ReadOverrides() =>
        File.Exists(OverridePath)
            ? System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(OverridePath))?.AsObject() ?? []
            : [];

    private static void WriteOverrides(System.Text.Json.Nodes.JsonObject over)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OverridePath)!);
        File.WriteAllText(OverridePath, over.ToJsonString(DirectorJson) + "\n");
        _overrideStamp = File.GetLastWriteTimeUtc(OverridePath);
        ApplyOverrides();
    }

    private static bool CanChat(Walker w, long now) =>
        now - w.NextChat >= 0 && !w.Paused && w.Watcher == null && !Talkers.Busy(w.Npc);

    // When each player in town last changed tile; dropped IdleMinutes after they leave the scan (logged out).
    private sealed class Activity
    {
        public Point3D Location;
        public long At;
        public long Seen;
    }

    private static readonly Dictionary<Mobile, Activity> _activity = [];
    private static int _absent;

    /// <summary>
    ///     A player the Director treats as not there: a ghost, or idle IdleMinutes (still on one tile). Townsfolk
    ///     around them go home as if nobody were there, and none are made for them, until they move (Captain,
    ///     2026-10-22: a kicked idle player came straight back on an auto-reconnect, and the town went on
    ///     spawning and talking round him). Movement only: a macro can use a skill, speak or turn on the spot
    ///     for hours. A login counts as a move, unless they were here within IdleMinutes: then their clock goes
    ///     on, so a client reconnecting by itself after a kick doesn't buy a fresh IdleMinutes each time (a
    ///     restart forgets, and does give one). Updated once a Director pass.
    /// </summary>
    private static bool Absent(PlayerMobile pm, long now)
    {
        if (!_activity.TryGetValue(pm, out var a))
        {
            _activity[pm] = a = new Activity { Location = pm.Location, At = now };
        }
        else if (a.Location != pm.Location)
        {
            a.Location = pm.Location;
            a.At = now;
        }

        a.Seen = now;

        return !pm.Alive || D.IdleMinutes > 0 && now - a.At > D.IdleMinutes * 60000L;
    }

    /// <summary>Whether the Director last found this player a ghost or idle (Absent): muggers leave them be too.</summary>
    public static bool IsAbsent(Mobile m) =>
        !m.Alive || D.IdleMinutes > 0 && _activity.TryGetValue(m, out var a) && Core.TickCount - a.At > D.IdleMinutes * 60000L;

    private static bool Near(Point3D p, int range)
    {
        foreach (var m in _players)
        {
            if (Utility.InRange(m.Location, p, range))
            {
                return true;
            }
        }

        return false;
    }

    // The main network's nodes out of every player's view, worked out once a Director pass (when first wanted):
    // with many players and walkers, a node-by-player scan for every spawn was the pass's biggest cost.
    private static List<RouteNode> _unseenNodes;

    // Which route nodes lie within the town's own region (SpawnRegion): townsfolk are made only there. The
    // network's rectangle reaches past the town, and a quarter of its nodes (322 of 1,299: the graveyard, the
    // outskirts) made the graveyard as busy as the high street (Captain, 2026-10-19); outside, the wilds'
    // own spawns hold sway. Containment in that region itself, not the region found at the point: a practice
    // arena by the inn is a region of its own, above the town's. Worked out once a network and setting.
    private static HashSet<int> _townNodes;
    private static (RouteGraph Graph, string Region) _townNodesFor;

    private static bool InTown(RouteNode n)
    {
        if (string.IsNullOrEmpty(D.SpawnRegion))
        {
            return true;
        }

        if (_townNodes == null || _townNodesFor.Graph != Routes.Graph || _townNodesFor.Region != D.SpawnRegion)
        {
            _townNodesFor = (Routes.Graph, D.SpawnRegion);
            _townNodes = [];
            var town = Region.Find(D.SpawnRegion, Map.Felucca);

            if (town == null)
            {
                logger.Warning("GTUO: no region {Region} on Felucca: townsfolk are made anywhere on the routes", D.SpawnRegion);
            }

            foreach (var node in Routes.Graph.Nodes)
            {
                if (town == null || town.Contains(node.Location))
                {
                    _townNodes.Add(node.Id);
                }
            }

            logger.Information(
                "GTUO: townsfolk are made in {Region}: {In} of {All} route nodes", D.SpawnRegion, _townNodes.Count, Routes.Graph.Nodes.Count
            );
        }

        return _townNodes.Contains(n.Id);
    }

    // Somewhere on the network a little beyond the player's view and out of every player's view, in town.
    private static RouteNode SpawnNode(Mobile p)
    {
        var graph = Routes.Graph;

        if (_unseenNodes == null)
        {
            _unseenNodes = [];

            foreach (var n in graph.Nodes)
            {
                if (graph.Main.Contains(n.Id) && InTown(n) && !Near(n.Location, D.ViewTiles))
                {
                    _unseenNodes.Add(n);
                }
            }
        }

        var picks = new List<RouteNode>();

        foreach (var n in _unseenNodes)
        {
            var d = Math.Max(Math.Abs(n.X - p.X), Math.Abs(n.Y - p.Y));

            if (d >= D.SpawnMinTiles && d <= D.SpawnMaxTiles)
            {
                picks.Add(n);
            }
        }

        for (var tries = 0; tries < 6 && picks.Count > 0; tries++)
        {
            var n = picks[Utility.Random(picks.Count)];

            if (Map.Felucca.CanSpawnMobile(n.X, n.Y, n.Z))
            {
                return n;
            }
        }

        return null;
    }

    private static Walker Spawn(Mobile p, long now)
    {
        var start = SpawnNode(p);
        var type = _forcedPerson != null ? Config.Types.Find(t => t.Id == _forcedPerson.Type) : PickType();

        if (start == null || type == null)
        {
            Stats.SpawnFails++;
            return null;
        }

        var (goal, route) = PickErrand(type, start.Location, p.Location, start.Place);

        if (goal == null)
        {
            Stats.SpawnFails++;
            return null;
        }

        var person = PickPerson(type);
        var npc = Make(type, person);
        npc.MoveToWorld(start.Location, Map.Felucca);
        npc.Direction = route.Legs[0].Steps.Length > 0 ? route.Legs[0].Steps[0] : Direction.South;

        var w = new Walker
        {
            Npc = npc,
            Type = type,
            Person = person,
            StepMs = Utility.RandomMinMax(D.StepMinMs, D.StepMaxMs),
            LastSeen = now,
            NextStep = now + Utility.Random(400)
        };
        w.Persona = MakePersona(type, npc, person);
        SetErrand(w, goal, route);
        Talkers.AttachTransient(npc, w.Persona, person != null ? StateOf(person.Id).Memories : null);

        if (person != null)
        {
            _out.Add(person.Id);
        }

        _walkers.Add(w);
        _byNpc[npc] = w;
        _everMade.Add(npc.Serial.Value);
        _dirty = true;
        _made++;
        Stats.Spawned++;
        return w;
    }

    private static void Retire(Walker w)
    {
        _walkers.Remove(w);
        _byNpc.Remove(w.Npc);
        KeepMemories(w);

        if (w.Person != null)
        {
            _out.Remove(w.Person.Id);
            MaybeForgetNewcomer(w.Person);
        }

        Talkers.Release(w.Npc);
        LeaveFights(w.Npc);
        Gone(w.Npc);
        w.Npc.Delete();
        _dirty = true;
        _retired++;
        Stats.Retired++;
    }

    public static bool IsWalker(Mobile npc) => _byNpc.ContainsKey(npc);

    /// <summary>A mugger (Muggers.cs), dressed as the "cutpurse" type; listed for the leftover sweep. Null without that type.</summary>
    public static Mobile MakeCutpurse()
    {
        var type = Config.Types.Find(t => t.Id == "cutpurse");

        if (type == null)
        {
            return null;
        }

        var npc = Make(type, null);
        _everMade.Add(npc.Serial.Value);
        _dirty = true;
        return npc;
    }

    // ------------------------------------------------------------------ leading and following (7.4)

    /// <summary>
    ///     The walker takes the player to a place by its routes, waiting when they fall behind. False, with
    ///     <paramref name="why" />, when it can't: not one of the Director's walkers, no such place, or no way
    ///     from where it stands onto the routes.
    /// </summary>
    public static bool Lead(Mobile npc, Mobile player, string placeTag, out string why)
    {
        if (!_byNpc.TryGetValue(npc, out var w))
        {
            why = "not one of the Director's walkers";
            return false;
        }

        if (player == null || placeTag == null || !Routes.ByTag.TryGetValue(placeTag, out var place))
        {
            why = placeTag == null ? "no place named" : $"no place {placeTag}";
            return false;
        }

        // Asked again on the way ("lead on", "where is it?"): the lead under way goes on, from where they are.
        if (w.Escort == player && !w.Following && w.Goal?.Tag == place.Tag)
        {
            w.EscortUntil = Core.TickCount + D.LeadMaxSeconds * 1000L;
            why = null;
            Trace.Note(npc, player, "escort", $"carries on leading {player.Name} to {place.Spoken} ({place.Tag}), asked again");
            return true;
        }

        if (Join(npc, place.Tag, urgent: true) is not { } route)
        {
            why = $"no way from {npc.Location} onto the routes: {JoinDiagnosis(npc, place.Tag)}";
            return false;
        }

        w.Escort = player;
        w.Following = false;
        w.WaitingForEscort = false;
        w.EscortUntil = Core.TickCount + D.LeadMaxSeconds * 1000L;
        SetErrand(w, place, route);
        w.Persona.Scene = $"Daytime. You are walking through the streets of Britain, showing {player.Name} the way to {place.Spoken}.";
        why = null;
        Trace.Note(npc, player, "escort", $"leads {player.Name} to {place.Spoken} ({place.Tag}): {Describe(route)}");
        return true;
    }

    /// <summary>Leading this player now, and where to.</summary>
    public static bool IsLeading(Mobile npc, Mobile player, out string where)
    {
        var leading = _byNpc.TryGetValue(npc, out var w) && w.Escort == player && !w.Following && w.Goal != null;
        where = leading ? $"{w.Goal.Spoken} ({w.Goal.Tag})" : null;
        return leading;
    }

    /// <summary>The walker walks along with the player a while.</summary>
    public static bool Follow(Mobile npc, Mobile player)
    {
        if (!_byNpc.TryGetValue(npc, out var w) || player == null)
        {
            return false;
        }

        var wasLeading = w.Escort == player && !w.Following && w.Goal != null ? $" (gives up leading them to {w.Goal.Spoken})" : "";
        w.Escort = player;
        w.Following = true;
        w.WaitingForEscort = false;
        w.EscortUntil = Core.TickCount + D.FollowMaxSeconds * 1000L;
        w.Lingering = false;
        w.Persona.Scene = $"Daytime. You are walking through the streets of Britain alongside {player.Name}.";
        Trace.Note(npc, player, "escort", $"follows {player.Name} for up to {D.FollowMaxSeconds} s{wasLeading}");
        return true;
    }

    /// <summary>Done leading or following (said goodbye, lost them, ran out of time): back to their own business.</summary>
    public static void StopEscort(Mobile npc, string line, string why)
    {
        if (!_byNpc.TryGetValue(npc, out var w) || w.Escort == null)
        {
            return;
        }

        Trace.Note(
            npc, w.Escort, "escort",
            $"stops {(w.Following ? "following" : "leading")} {w.Escort.Name}: {why}{(string.IsNullOrEmpty(line) ? "" : $" (says \"{line}\")")}"
        );
        w.Escort = null;

        if (!string.IsNullOrEmpty(line) && !Hush.Silenced(npc))
        {
            npc.Say(Thrones.Rename(line));
        }

        // A guide arrived stays a while where they brought them; a companion picks up an errand.
        if (w.Following || !w.Lingering)
        {
            w.Following = false;
            w.Lingering = true;
            w.LingerUntil = Core.TickCount + 3000;
        }

        w.Paused = true;
    }

    // A step of leading or following, instead of the walker's own errand.
    private static void Escort(Walker w, long now)
    {
        var npc = w.Npc;
        var player = w.Escort;

        if (player.Deleted || !player.Alive || player.Map != npc.Map || !npc.InRange(player, D.EscortLoseTiles) ||
            now - w.EscortUntil >= 0)
        {
            StopEscort(
                npc, w.Following ? "I'll be on my way, then." : "I can't wait any longer, I've my own errands.",
                now - w.EscortUntil >= 0 ? $"{(w.Following ? D.FollowMaxSeconds : D.LeadMaxSeconds)} s are up"
                : player.Deleted || !player.Alive || player.Map != npc.Map ? $"{player.Name} is gone"
                : $"lost {player.Name} (past {D.EscortLoseTiles} tiles)"
            );
            return;
        }

        var distance = Math.Max(Math.Abs(player.X - npc.X), Math.Abs(player.Y - npc.Y));

        if (w.Following)
        {
            if (distance <= 2)
            {
                Face(npc, player);
                return;
            }

            var d = npc.GetDirectionTo(player) & Direction.Mask;

            foreach (var turn in (ReadOnlySpan<int>)[0, 1, -1, 2, -2])
            {
                if (StepFree(npc, (Direction)(((int)d + turn + 8) % 8)))
                {
                    return;
                }
            }

            return;
        }

        // Leading: the way there, but never more than LeadWaitTiles ahead of them.
        if (distance > D.LeadWaitTiles)
        {
            if (!w.WaitingForEscort)
            {
                w.WaitingForEscort = true;
                Trace.Note(
                    npc, player, "escort", $"waits at {npc.Location} for {player.Name}, {distance} tiles behind ({PlaceAt(npc)})",
                    journal: false
                );
            }

            Face(npc, player);
            return;
        }

        if (w.WaitingForEscort)
        {
            w.WaitingForEscort = false;
            Trace.Note(npc, player, "escort", $"leads on, {player.Name} caught up", journal: false);
        }

        var legs = w.Route.Legs;

        while (w.Leg < legs.Count && w.Step >= legs[w.Leg].Steps.Length)
        {
            w.Leg++;
            w.Step = 0;
        }

        if (w.Leg >= legs.Count)
        {
            var place = w.Goal.Spoken;
            Arrive(w, now);
            StopEscort(npc, $"Here we are, {place}.", $"arrived at {place} ({w.Goal.Tag})");
            return;
        }

        if (StepFree(npc, legs[w.Leg].Steps[w.Step]))
        {
            w.Step++;
            w.Blocked = 0;
        }
        else if (++w.Blocked % 5 == 0)
        {
            Rejoin(w);
        }
    }

    private static void Face(Mobile npc, Mobile m)
    {
        var face = npc.GetDirectionTo(m);

        if ((npc.Direction & Direction.Mask) != face)
        {
            npc.Direction = face;
        }
    }

    // A step while in conversation with the one escorted: Talkers holds a talking townsperson with CantWalk,
    // which this walking with them overrides for the step.
    private static bool StepFree(Mobile npc, Direction d)
    {
        var cantWalk = npc.CantWalk;
        npc.CantWalk = false;

        try
        {
            return Step(npc, d) || Routes.DoorAt(npc.Map, npc.X + XOffset(d), npc.Y + YOffset(d), npc.Z) && PassDoor(npc, d);
        }
        finally
        {
            npc.CantWalk = cantWalk;
        }
    }

    private static int XOffset(Direction d)
    {
        var x = 0;
        var y = 0;
        Movement.Movement.Offset(d, ref x, ref y);
        return x;
    }

    private static int YOffset(Direction d)
    {
        var x = 0;
        var y = 0;
        Movement.Movement.Offset(d, ref x, ref y);
        return y;
    }

    private static bool PassDoor(Mobile npc, Direction d)
    {
        if (BodyAhead(npc, d))
        {
            return false;
        }

        npc.Location = new Point3D(npc.X + XOffset(d), npc.Y + YOffset(d), npc.Z);
        return true;
    }

    /// <summary>Eased aside by a rider (Crowd.cs): off the baked way, so a fresh one after a moment.</summary>
    // Eased aside a step (Crowd.cs): a moment, then the step back onto their way and on, as if never moved;
    // the way back still taken after a few tries, the way found again from where they stand.
    public static void OnPushed(Mobile npc, Direction moved)
    {
        if (_byNpc.TryGetValue(npc, out var w))
        {
            w.Return = w.Return == null ? (Direction)(((int)moved + 4) % 8) : null;
            w.ReturnTries = 0;
            w.Paused = w.Return == null;
            w.NextStep = Core.TickCount + D.PushedPauseMs;
        }
    }

    // ------------------------------------------------------------------ errands

    private static TownsfolkType PickType()
    {
        var total = 0;

        foreach (var t in Config.Types)
        {
            total += Math.Max(0, t.Weight);
        }

        var roll = Utility.Random(Math.Max(1, total));

        foreach (var t in Config.Types)
        {
            if ((roll -= Math.Max(0, t.Weight)) < 0)
            {
                return t;
            }
        }

        return null;
    }

    // A place of the type's trades, likelier the nearer it is to the player (so the street around them
    // fills), and a route there.
    private static (Place, Route) PickErrand(TownsfolkType type, Point3D from, Point3D near, string notTag)
    {
        var graph = Routes.Graph;
        var choices = new List<(Place Place, double Weight)>();
        var total = 0.0;

        foreach (var place in Routes.Places)
        {
            if (place.Tag == notTag || type.Places == null || !type.Places.TryGetValue(place.Kind, out var weight) ||
                weight <= 0 || !graph.TryPlaceNode(place.Tag, out var node) || !graph.Main.Contains(node.Id))
            {
                continue;
            }

            var d = Math.Sqrt((place.X - near.X) * (place.X - near.X) + (place.Y - near.Y) * (place.Y - near.Y));
            var w = weight / (1 + d / Math.Max(1, D.ErrandNearTiles));
            choices.Add((place, w));
            total += w;
        }

        for (var tries = 0; tries < 3 && choices.Count > 0; tries++)
        {
            var roll = Utility.RandomDouble() * total;
            var pick = choices[^1].Place;

            foreach (var (place, w) in choices)
            {
                if ((roll -= w) < 0)
                {
                    pick = place;
                    break;
                }
            }

            var route = Routes.Find(from, pick.Tag);

            if (route.Found)
            {
                return (pick, route);
            }
        }

        return (null, null);
    }

    private static void SetErrand(Walker w, Place goal, Route route)
    {
        w.Goal = goal;
        w.Route = route;
        w.Leg = 0;
        w.Step = 0;
        w.Blocked = 0;
        w.Lingering = false;
        w.Persona.Scene = $"Daytime. You are walking through the streets of Britain on your way to {goal.Spoken}.";
        FillLines(w);
    }

    private static void Arrive(Walker w, long now)
    {
        w.Lingering = true;
        w.LingerUntil = now + Utility.RandomMinMax(D.LingerMinSeconds, D.LingerMaxSeconds) * 1000L;
        w.Persona.Scene = $"Daytime. You have just come into {w.Goal.Spoken} in Britain on an errand.";
        FillLines(w);
    }

    private static void NextErrand(Walker w, long now)
    {
        // Unseen, some go home; the rest find another errand.
        if (!Near(w.Npc.Location, D.ViewTiles) && Utility.RandomDouble() < D.GoHomeChance)
        {
            Retire(w);
            return;
        }

        var near = _players.Count > 0 ? _players[Utility.Random(_players.Count)].Location : w.Npc.Location;
        var (goal, _) = PickErrand(w.Type, w.Npc.Location, near, w.Goal?.Tag);
        var route = goal == null ? null : Join(w.Npc, goal.Tag);

        if (route == null)
        {
            w.LingerUntil = now + 10000;
            return;
        }

        SetErrand(w, goal, route);
    }

    // ------------------------------------------------------------------ walking

    private static void Walk(Walker w, long now)
    {
        var npc = w.Npc;

        // Paralyzed (a spell, a field) or frozen: held where they stand, as UO's own AI is.
        if (npc.Frozen || npc.Paralyzed)
        {
            return;
        }

        var fleeing = Talkers.Fleeing(npc);

        // The crowd's steps are GTUO's: the AI stays asleep (a player's coming wakes it), except while the
        // townsperson runs from someone, which Talkers drives.
        // Fighting (Tempers.cs): the AI has them until they stand down.
        if (Tempers.Engaged(npc))
        {
            w.Paused = true;
            return;
        }

        if (!fleeing && npc is BaseCreature { AIObject: { } ai } && ai.AITimer.Running)
        {
            ai.Deactivate();
        }

        // Leading or following a player: talking with them doesn't stop it; danger does.
        if (w.Escort != null)
        {
            if (fleeing || Talkers.Endangered(npc))
            {
                Trace.Note(
                    npc, w.Escort, "escort",
                    $"stops {(w.Following ? "following" : "leading")} {w.Escort.Name}: {(fleeing ? "running" : "in danger")}"
                );
                w.Escort = null;
                w.Following = false;
            }
            else
            {
                if (now - w.NextStep >= 0)
                {
                    w.NextStep = now + w.StepMs;
                    Escort(w, now);
                }

                return;
            }
        }

        // A fight near: out of the way, or back to watch (Fights.cs), whatever else they were about.
        if (w.Fight != null && !fleeing)
        {
            React(w, now);
            return;
        }

        if (Talkers.Busy(npc))
        {
            w.Paused = true;
            w.NextStep = now + w.StepMs;
            return;
        }

        if (now - w.NextStep < 0)
        {
            return;
        }

        w.NextStep = now + w.StepMs;

        // A player close by: they stop and look, so there's a chance to speak (talk range is short). Not
        // forever: after StopMaxSeconds they walk on, and pay that player no mind for a while.
        var stopStart = System.Diagnostics.Stopwatch.GetTimestamp();
        var watcher = StoppedFor(w, now);
        Stats.StopTicks += System.Diagnostics.Stopwatch.GetTimestamp() - stopStart;

        if (watcher != null)
        {
            var face = npc.GetDirectionTo(watcher);

            if ((npc.Direction & Direction.Mask) != face)
            {
                npc.Direction = face;
            }

            return;
        }

        // After a talk or a fright, on from wherever they are now.
        if (w.Paused)
        {
            w.Paused = false;

            if (!w.Lingering && !Rejoin(w))
            {
                return;
            }
        }

        if (w.Lingering)
        {
            if (now - w.LingerUntil >= 0)
            {
                NextErrand(w, now);
            }

            return;
        }

        if (w.Return is { } back)
        {
            if (Step(npc, back))
            {
                w.Return = null;
            }
            else if (++w.ReturnTries >= 3)
            {
                w.Return = null;
                Rejoin(w);
            }

            return;
        }

        var legs = w.Route.Legs;

        while (w.Leg < legs.Count && w.Step >= legs[w.Leg].Steps.Length)
        {
            w.Leg++;
            w.Step = 0;
        }

        if (w.Leg >= legs.Count)
        {
            Arrive(w, now);
            return;
        }

        var d = legs[w.Leg].Steps[w.Step];

        // The second half of a diagonal taken as two straight steps: it ends where the diagonal would.
        if (w.Corner is { } corner)
        {
            w.Corner = null;

            if (Step(npc, corner))
            {
                w.Step++;
                w.Blocked = 0;
                return;
            }

            Rejoin(w);
            return;
        }

        if (Step(npc, d))
        {
            w.Step++;
            w.Blocked = 0;
            return;
        }

        // A diagonal is refused when anyone stands on either corner beside it: round the corner instead.
        if (((int)d & 1) == 1)
        {
            var left = (Direction)(((int)d + 7) % 8);
            var right = (Direction)(((int)d + 1) % 8);
            var (a, b) = Utility.RandomBool() ? (left, right) : (right, left);

            if (Step(npc, a))
            {
                w.Corner = b;
                return;
            }

            if (Step(npc, b))
            {
                w.Corner = a;
                return;
            }
        }

        // Blocked: a closed door is opened; someone in the way is stepped round, then the way found again.
        w.Blocked++;

        // In a crush, try again less often: each refused step is a full step's checks (1,000 of 2,200 a second refused
        // at 32 players). Up to BlockedBackoffSteps step-times between tries.
        if (w.Blocked >= 2 && D.BlockedBackoffSteps > 1)
        {
            w.NextStep = now + (long)w.StepMs * Math.Min(D.BlockedBackoffSteps, w.Blocked);
        }

        // Nearly there, and the shop's own spot taken (its vendor stands on it, or another customer): here
        // will do.
        if (w.Leg == legs.Count - 1 && w.Blocked >= 2 &&
            Math.Max(Math.Abs(w.Goal.X - npc.X), Math.Abs(w.Goal.Y - npc.Y)) <= D.ArriveTiles)
        {
            Arrive(w, now);
            return;
        }

        // A door: walked through. Opened, it swings onto the next tile and blocks that instead, so a walker
        // slips through as a ghost does (the bake allowed for it).
        var dx = npc.X;
        var dy = npc.Y;
        Movement.Movement.Offset(d, ref dx, ref dy);

        if (Routes.DoorAt(npc.Map, dx, dy, npc.Z) && !BodyAhead(npc, d))
        {
            npc.Location = new Point3D(dx, dy, npc.Z);
            w.Step++;
            w.Blocked = 0;
            return;
        }

        if (w.Blocked == 1)
        {
            OpenDoor(npc, d);
        }
        else if (w.Blocked == 2 && MobileAhead(npc, d) is { } body && Crowd.Nudge(body, d, npc))
        {
            if (Step(npc, d))
            {
                w.Step++;
                w.Blocked = 0;
            }
        }
        else if (w.Blocked == 3 && BodyAhead(npc, d) && Sidestep(npc, d))
        {
            Rejoin(w);
        }
        else if (w.Blocked == 5 || w.Blocked == 11)
        {
            Rejoin(w);
        }
        else if (w.Blocked >= 20)
        {
            if (Near(npc.Location, D.ViewTiles))
            {
                w.Blocked = 0;
                NextErrand(w, now);
            }
            else
            {
                _stuck++;
                Stats.Stuck++;
                LogStuck(w, d);
                Retire(w);
            }
        }
    }

    // Walkers stopped for each player (counted with the census each second, and as each stops).
    private static readonly Dictionary<Mobile, int> _stoppedFor = [];

    // A word off the errand, now and then, so a player sees why (DirectorSettings.RemarkGapMs: one at a time).
    private static long _nextRemark;

    internal static void Remark(Mobile npc, double chance, string[] lines)
    {
        var now = Core.TickCount;

        if (now - _nextRemark < 0 || Utility.RandomDouble() >= chance || Talkers.Busy(npc))
        {
            return;
        }

        _nextRemark = now + D.RemarkGapMs;
        Talkers.Shout(npc, Persona.Pick(lines));
    }

    private static Mobile StoppedFor(Walker w, long now)
    {
        var npc = w.Npc;
        Mobile nearest = null;
        var best = int.MaxValue;
        var range = w.Watcher != null ? D.ResumeTiles : D.StopForPlayerTiles;

        foreach (var m in _players)
        {
            var d = Math.Max(Math.Abs(m.X - npc.X), Math.Abs(m.Y - npc.Y));

            // Distance first: Occupied looks through the talkers, and this runs for every walker's every step.
            // Not for one in warmode: nobody waits for a word with someone swinging a blade (at a practice
            // dummy, a ring of them stood in its reach; Captain, 2026-10-19: "NPCs should take no interest
            // in attacks vs dummies"). A real fight is Fights.cs's. Not for one passing through (they'd stand
            // in the way of a player pushing through a crowd), and only a few at a time for anyone.
            if (d > range || d >= best || m.Hidden || !m.Alive || m.Warmode || m.Map != npc.Map ||
                w.Watcher != m && (now - m.LastMoveTime < D.StopMovingMs || _stoppedFor.GetValueOrDefault(m) >= D.StopMaxPerPlayer) ||
                m == w.Ignored && now - w.IgnoredUntil < 0 || Talkers.Occupied(m, npc, D.BusyTalkingMs))
            {
                continue;
            }

            if (d <= range && d < best)
            {
                nearest = m;
                best = d;
            }
        }

        if (nearest == null)
        {
            if (w.Watcher is { } was)
            {
                Trace.Note(npc, was, "stop", $"walks on: {WhyNotStopped(w, was, now)}", journal: false);
            }

            w.Watcher = null;
            return null;
        }

        if (w.Watcher != nearest)
        {
            w.Watcher = nearest;
            w.WatchUntil = now + D.StopMaxSeconds * 1000L;
            _stoppedFor[nearest] = _stoppedFor.GetValueOrDefault(nearest) + 1;
            Remark(npc, D.StopRemarkChance, Config.Defaults.StopFor);
            Trace.Note(npc, nearest, "stop", $"stops for {nearest.Name}, {best} tiles off, for up to {D.StopMaxSeconds} s", journal: false);
        }

        if (now - w.WatchUntil < 0)
        {
            return nearest;
        }

        // Waited long enough.
        w.Ignored = nearest;
        w.IgnoredUntil = now + D.StopIgnoreSeconds * 1000L;
        w.Watcher = null;
        Trace.Note(npc, nearest, "stop", $"walks on: waited {D.StopMaxSeconds} s for {nearest.Name}; pays them no mind for {D.StopIgnoreSeconds} s", journal: false);
        return null;
    }

    // Why the player a walker stopped for no longer holds it (StoppedFor's tests, in its order).
    private static string WhyNotStopped(Walker w, Mobile m, long now)
    {
        var npc = w.Npc;
        var d = Math.Max(Math.Abs(m.X - npc.X), Math.Abs(m.Y - npc.Y));

        return d > D.ResumeTiles ? $"{m.Name} is past {D.ResumeTiles} tiles"
            : m.Hidden || !m.Alive || m.Map != npc.Map ? $"{m.Name} is gone"
            : m.Warmode ? $"{m.Name} went to war mode"
            : Talkers.Occupied(m, npc, D.BusyTalkingMs) ? $"{m.Name} is talking with someone else"
            : $"{m.Name} is no longer the nearest";
    }

    private static Mobile MobileAhead(Mobile npc, Direction d)
    {
        var x = npc.X;
        var y = npc.Y;
        Movement.Movement.Offset(d, ref x, ref y);

        foreach (var m in npc.Map.GetMobilesInRange(new Point3D(x, y, npc.Z), 0))
        {
            if (m != npc && m.X == x && m.Y == y)
            {
                return m;
            }
        }

        return null;
    }

    private static bool BodyAhead(Mobile npc, Direction d)
    {
        var x = npc.X;
        var y = npc.Y;
        Movement.Movement.Offset(d, ref x, ref y);

        foreach (var m in npc.Map.GetMobilesInRange(new Point3D(x, y, npc.Z), 0))
        {
            if (m != npc && m.X == x && m.Y == y)
            {
                return true;
            }
        }

        return false;
    }

    // Round someone in the way: a diagonal past them, else a step aside.
    private static bool Sidestep(Mobile npc, Direction d)
    {
        var first = Utility.RandomBool() ? 1 : -1;

        foreach (var turn in (ReadOnlySpan<int>)[first, -first, 2 * first, -2 * first])
        {
            if (Step(npc, (Direction)(((int)d + turn + 8) % 8)))
            {
                return true;
            }
        }

        return false;
    }

    // Why a walker gave up: where it stood, where it was going, and what is in the tile it couldn't enter.
    private static void LogStuck(Walker w, Direction d)
    {
        if (_stuck > 60)
        {
            return;
        }

        var npc = w.Npc;
        var x = npc.X;
        var y = npc.Y;
        Movement.Movement.Offset(d, ref x, ref y);
        string blocker = null;

        // Ahead, and for a diagonal the two corners beside it (either blocks it).
        var tiles = new List<(int X, int Y)> { (x, y) };

        if (((int)d & 1) == 1)
        {
            foreach (var turn in (ReadOnlySpan<int>)[7, 1])
            {
                var cx = npc.X;
                var cy = npc.Y;
                Movement.Movement.Offset((Direction)(((int)d + turn) % 8), ref cx, ref cy);
                tiles.Add((cx, cy));
            }
        }

        foreach (var (tx, ty) in tiles)
        {
            foreach (var m in npc.Map.GetMobilesInRange(new Point3D(tx, ty, npc.Z), 0))
            {
                if (m != npc && m.X == tx && m.Y == ty && blocker == null)
                {
                    blocker = $"{m.GetType().Name} {m.Name}" + (_byNpc.ContainsKey(m) ? " (walker)" : "") +
                              (tx == x && ty == y ? "" : " on a corner");
                }
            }
        }

        // The map alone (the walker treated as led, so nobody standing about counts).
        var bc = npc as BaseCreature;
        var wasControlled = bc?.Controlled ?? false;

        if (bc != null)
        {
            bc.Controlled = true;
        }

        var mapAllows = Movement.Movement.CheckMovement(npc, npc.Map, npc.Location, d, out var stepZ);

        if (bc != null)
        {
            bc.Controlled = wasControlled;
        }

        var items = new List<string>();

        foreach (var item in npc.Map.GetItemsInRange(new Point3D(x, y, npc.Z), 0))
        {
            if (item.X == x && item.Y == y)
            {
                items.Add($"{item.GetType().Name} z{item.Z}" + (item is BaseDoor door ? (door.Open ? " open" : " shut") : ""));
            }
        }

        if (blocker == null && items.Count > 0)
        {
            blocker = string.Join(", ", items);
        }

        var leg = w.Route.Legs[Math.Min(w.Leg, w.Route.Legs.Count - 1)];
        var end = leg.End;
        logger.Information(
            "GTUO: stuck {Name} ({Type}) at {At} going {Dir} to {Goal}: leg {Leg}/{Legs}, step {Step}/{Steps}, " +
            "{ToLegEnd} tiles to the leg's end, {ToGoal} to the goal; blocked by {Blocker}; the map alone {Map}",
            npc.Name, w.Type.Id, npc.Location, d, w.Goal.Tag, w.Leg + 1, w.Route.Legs.Count, w.Step, leg.Steps.Length,
            Math.Max(Math.Abs(end.X - npc.X), Math.Abs(end.Y - npc.Y)),
            Math.Max(Math.Abs(w.Goal.X - npc.X), Math.Abs(w.Goal.Y - npc.Y)),
            blocker ?? (NearDummy(npc, d) ? "the room kept around a training dummy (DummyClearTiles)" : $"the map (z {npc.Z})"),
            mapAllows ? $"allows it (to z {stepZ})" : "refuses it"
        );
    }

    // Britain's training dummies, where they stand (refreshed every 10 s: they're few and seldom move).
    private static readonly List<Point3D> _dummies = [];
    private static long _nextDummyScan;

    // Room kept around the training dummies (Captain, 2026-10-24: "NPCs should be avoidant of the training
    // dummys, they get in the way too much"): a step that ends closer than DummyClearTiles to one, and closer than
    // before, is refused like a step into someone, so the walker waits, goes round or takes another errand. Out of
    // the ring is allowed: one jostled inside by a crowd can step back out (Captain, 2026-10-27: "keep NPCs at least
    // 2 tiles away from dummies, to prevent accidental hits"; 2.5 closed the street where they stand).
    private static bool NearDummy(Mobile npc, Direction d)
    {
        var clear = D.DummyClearTiles;

        if (clear <= 0)
        {
            return false;
        }

        var now = Core.TickCount;

        if (now - _nextDummyScan >= 0)
        {
            _nextDummyScan = now + 10000;
            _dummies.Clear();

            foreach (var m in World.Mobiles.Values)
            {
                if (m is Server.Mordhuo.TrainingDummy { Deleted: false } && m.Map == Map.Felucca && Routes.Bounds.Contains(m.Location))
                {
                    _dummies.Add(m.Location);
                }
            }
        }

        if (_dummies.Count == 0)
        {
            return false;
        }

        int nx = npc.X, ny = npc.Y;
        Movement.Movement.Offset(d, ref nx, ref ny);

        foreach (var p in _dummies)
        {
            double ax = nx - p.X, ay = ny - p.Y;
            var next = Math.Sqrt(ax * ax + ay * ay);

            if (next < clear)
            {
                double bx = npc.X - p.X, by = npc.Y - p.Y;

                if (next < Math.Sqrt(bx * bx + by * by))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool Step(Mobile npc, Direction d)
    {
        // Room kept around named players (ClearTiles), and around the training dummies: refused like a step into
        // someone.
        if (Hush.KeepsOut(npc, d) || NearDummy(npc, d))
        {
            Stats.Blocked++;
            return false;
        }

        if ((npc.Direction & Direction.Mask) != d)
        {
            npc.Direction = d;
        }

        Stats.Steps++;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        var moved = npc.Move(d);
        Stats.MoveTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;

        if (moved)
        {
            // Gliding ([SmoothNpcs), a diagonal step is drawn as the longer way it is: walked at the same
            // pace, not √2 faster (which read as a sprint; Captain, 2026-10-19).
            if (((int)d & 1) == 1 && Server.Mordhuo.MordhuoMovement.IsGliding(npc) && _byNpc.TryGetValue(npc, out var w))
            {
                w.NextStep += (long)(w.StepMs * (Math.Sqrt(2) - 1));
            }

            return true;
        }

        Stats.Blocked++;
        return false;
    }

    private static void OpenDoor(Mobile npc, Direction d)
    {
        var x = npc.X;
        var y = npc.Y;
        Movement.Movement.Offset(d, ref x, ref y);

        foreach (var item in npc.Map.GetItemsInRange(new Point2D(x, y), 1))
        {
            if (item is BaseDoor { Open: false } door && door.X == x && door.Y == y &&
                (!door.Locked || !door.UseLocks()) && door.Z < npc.Z + 16 && npc.Z < door.Z + door.ItemData.Height)
            {
                door.Use(npc);
                return;
            }
        }
    }

    // Off the baked way (talked to, ran, walked round someone): a fresh route to the same place, joined by
    // ModernUO's own A* from where they stand to its first node.
    private static bool Rejoin(Walker w)
    {
        var route = Join(w.Npc, w.Goal.Tag);

        if (route == null)
        {
            return false;
        }

        w.Route = route;
        w.Leg = 0;
        w.Step = 0;
        w.Corner = null;
        return true;
    }

    // From where they stand onto the network and on to the place: A* to one of the few nearest nodes, its
    // way checked step by step as the bake checks (A* passes what a step can't), then the baked route.
    private static Route Join(Mobile npc, string placeTag, bool urgent = false)
    {
        // Rationed (not for an escort a player asked for): a walker whose last join failed waits JoinBackoffMs,
        // doubling to JoinBackoffMaxMs, before searching again, and the town spends at most JoinBudgetPerSecond. In a
        // packed street most joins fail (107 of 169 a second at 32 players), each failure up to four A* searches.
        var now = Core.TickCount;

        if (!urgent && !JoinAllowed(npc, now))
        {
            Stats.JoinSkips++;
            return null;
        }

        // A townsperson in conversation is held with CantWalk (Talkers), which A* and the step check both
        // honour: every way would be refused. The search is made as if free to walk (a lead starts mid-talk).
        var cantWalk = npc.CantWalk;
        npc.CantWalk = false;
        var start = System.Diagnostics.Stopwatch.GetTimestamp();

        try
        {
            var route = JoinFree(npc, placeTag);
            Stats.Joins++;
            Stats.JoinFails += route == null ? 1 : 0;
            JoinResult(npc, route != null, now);
            return route;
        }
        finally
        {
            npc.CantWalk = cantWalk;
            Stats.JoinTicks += System.Diagnostics.Stopwatch.GetTimestamp() - start;
        }
    }

    private static readonly Dictionary<Mobile, (long Until, int Fails)> _joinBackoff = [];
    private static double _joinTokens;
    private static long _joinTokensAt;

    private static bool JoinAllowed(Mobile npc, long now)
    {
        if (_joinBackoff.TryGetValue(npc, out var b) && now - b.Until < 0)
        {
            return false;
        }

        if (D.JoinBudgetPerSecond <= 0)
        {
            return true;
        }

        var rate = D.JoinBudgetPerSecond;
        _joinTokens = Math.Min(rate / 4.0, _joinTokens + (now - _joinTokensAt) * rate / 1000.0);
        _joinTokensAt = now;

        if (_joinTokens < 1)
        {
            return false;
        }

        _joinTokens--;
        return true;
    }

    private static void JoinResult(Mobile npc, bool found, long now)
    {
        if (found || npc.Deleted)
        {
            _joinBackoff.Remove(npc);
            return;
        }

        // Townsfolk come and go by the thousand an hour: past a few thousand entries, the gone and the long-expired go.
        if (_joinBackoff.Count > 4000)
        {
            List<Mobile> stale = null;

            foreach (var (m, e) in _joinBackoff)
            {
                if (m.Deleted || now - e.Until > D.JoinBackoffMaxMs)
                {
                    (stale ??= []).Add(m);
                }
            }

            if (stale != null)
            {
                foreach (var m in stale)
                {
                    _joinBackoff.Remove(m);
                }
            }
        }

        var fails = _joinBackoff.TryGetValue(npc, out var b) ? b.Fails + 1 : 1;
        var wait = Math.Min(D.JoinBackoffMaxMs, D.JoinBackoffMs << Math.Min(fails - 1, 10));
        _joinBackoff[npc] = (now + wait, fails);
    }

    // Why a join failed, node by node: run only after a failure, so the join itself stays as cheap as it was.
    private static string JoinDiagnosis(Mobile npc, string placeTag)
    {
        var cantWalk = npc.CantWalk;
        npc.CantWalk = false;

        try
        {
            var notes = new List<string>();

            foreach (var node in Routes.Graph.NearestFew(npc.Location, 4))
            {
                var at = $"node {node.Id} ({node.X}, {node.Y})";

                if (!Routes.Find(node.Location, placeTag).Found)
                {
                    notes.Add($"{at}: no route on to the place");
                    continue;
                }

                var path = new MovementPath(npc, node.Location);

                if (!path.Success)
                {
                    notes.Add($"{at}: A* found no way");
                    continue;
                }

                notes.Add($"{at}: A*'s {path.Directions.Length} steps refused by the step check{Blocker(npc, path.Directions)}");
            }

            return notes.Count > 0 ? string.Join("; ", notes) : "no nodes near";
        }
        finally
        {
            npc.CantWalk = cantWalk;
        }
    }

    // The first step of a way that movement refuses, and who or what stands there.
    private static string Blocker(Mobile npc, Direction[] steps)
    {
        var p = npc.Location;

        for (var i = 0; i < steps.Length; i++)
        {
            var x = p.X;
            var y = p.Y;
            Movement.Movement.Offset(steps[i], ref x, ref y);

            if (Movement.Movement.CheckMovement(npc, npc.Map, p, steps[i], out var z))
            {
                p = new Point3D(x, y, z);
                continue;
            }

            if (Routes.DoorAt(npc.Map, x, y, p.Z))
            {
                p = new Point3D(x, y, p.Z);
                continue;
            }

            var who = new List<string>();

            foreach (var m in npc.Map.GetMobilesInRange(new Point3D(x, y, p.Z), 0))
            {
                if (m != npc)
                {
                    who.Add(m.Name ?? "someone");
                }
            }

            return $" at step {i + 1}, ({x}, {y}){(who.Count > 0 ? ", where " + string.Join(", ", who) + " stands" : "")}";
        }

        return " (all steps pass; it ends off the node)";
    }

    // A route in a line: its length, and any places it passes on the way (routes avoid going through them).
    private static string Describe(Route route)
    {
        var steps = 0;
        var via = new List<string>();

        for (var i = 0; i < route.Legs.Count; i++)
        {
            steps += route.Legs[i].Steps.Length;

            if (i < route.Legs.Count - 1 && Routes.PlaceAt(route.Legs[i].End) is { } p)
            {
                via.Add(p.Spoken);
            }
        }

        return $"{steps} steps{(via.Count > 0 ? ", by way of " + string.Join(", ", via) : "")}";
    }

    // Where a walker stands, as a place if it's at one.
    private static string PlaceAt(Mobile npc) => PlaceNear(npc.Location, 3) ?? "in the street";

    // The nearest place within so many tiles, spoken ("at the bank", "near the bank"); null if none.
    private static string PlaceNear(Point3D p, int tiles)
    {
        Place best = null;
        var bestD = int.MaxValue;

        foreach (var place in Routes.ByTag.Values)
        {
            var d = Math.Max(Math.Abs(place.X - p.X), Math.Abs(place.Y - p.Y));

            if (d <= tiles && d < bestD)
            {
                best = place;
                bestD = d;
            }
        }

        return best == null ? null : bestD <= 3 ? $"at {best.Spoken}" : $"near {best.Spoken}";
    }

    private static Route JoinFree(Mobile npc, string placeTag)
    {
        foreach (var node in Routes.Graph.NearestFew(npc.Location, 4))
        {
            var route = Routes.Find(node.Location, placeTag);

            if (!route.Found)
            {
                continue;
            }

            if (node.X == npc.X && node.Y == npc.Y)
            {
                return route;
            }

            var path = new MovementPath(npc, node.Location);

            if (path.Success && Routes.Walkable(npc, npc.Map, npc.Location, node.Location, path.Directions))
            {
                route.Legs.Insert(0, (node.Location, path.Directions));
                return route;
            }
        }

        return null;
    }

    // ------------------------------------------------------------------ making townsfolk

    private static Mobile Make(TownsfolkType type, Person person)
    {
        var female = person?.Female ?? Utility.RandomDouble() < type.FemaleChance;
        var npc = new Actor();

        foreach (var item in npc.Items.ToArray())
        {
            if (item.Layer != Layer.Backpack)
            {
                item.Delete();
            }
        }

        npc.Female = female;
        npc.Body = female ? 0x191 : 0x190;
        npc.Name = person?.Name ?? NameList.RandomName(female ? "female" : "male");
        npc.Title = person?.Title ?? (female ? type.TitleFemale : type.TitleMale) ?? type.Title;
        Utility.AssignRandomHair(npc);

        if (female)
        {
            npc.FacialHairItemID = 0;
        }
        else if (Utility.RandomBool())
        {
            Utility.AssignRandomFacialHair(npc, npc.HairHue);
        }

        if (npc.Backpack is { } pack)
        {
            var gold = new List<Gold>();

            foreach (var g in pack.FindItemsByType<Gold>())
            {
                gold.Add(g);
            }

            foreach (var g in gold)
            {
                g.Delete();
            }

            pack.DropItem(new Gold(Utility.RandomMinMax(D.GoldMin, D.GoldMax)));
        }

        foreach (var slot in (female ? type.OutfitFemale : null) ?? type.Outfit ?? [])
        {
            Dress(npc, slot);
        }

        Arm(npc, type, female);
        return npc;
    }

    // ------------------------------------------------------------------ arms (Captain, 2026-10-18)

    // "let's arm the NPC citizenry ... 50% of them should be armed, not carrying around visibly until warmode.
    // Random or character-themed items ... very little armor, maybe 10% have a chest, or a chest and pants, or a
    // few more articles ... of the same armor type so it's not a clown show." A weapon from the type's list
    // waits in the pack (Draw, when a fight starts); armour is worn, one material, replacing what it covers.
    private static readonly (string Name, string[] Pieces, string[] Female)[] ArmorSets =
    [
        ("leather", ["LeatherChest", "LeatherLegs", "LeatherArms", "LeatherGloves", "LeatherGorget", "LeatherCap"],
            ["FemaleLeatherChest", "LeatherLegs", "LeatherArms", "LeatherGloves", "LeatherGorget", "LeatherCap"]),
        ("studded", ["StuddedChest", "StuddedLegs", "StuddedArms", "StuddedGloves", "StuddedGorget", "LeatherCap"],
            ["FemaleStuddedChest", "StuddedLegs", "StuddedArms", "StuddedGloves", "StuddedGorget", "LeatherCap"]),
        ("ringmail", ["RingmailChest", "RingmailLegs", "RingmailArms", "RingmailGloves"],
            ["RingmailChest", "RingmailLegs", "RingmailArms", "RingmailGloves"]),
        ("chainmail", ["ChainChest", "ChainLegs", "ChainCoif"], ["ChainChest", "ChainLegs", "ChainCoif"])
    ];

    private static void Arm(Mobile npc, TownsfolkType type, bool female)
    {
        if (type.Weapons is { Length: > 0 } weapons && Utility.RandomDouble() < D.ArmedChance &&
            CreateItem(weapons[Utility.Random(weapons.Length)]) is BaseWeapon weapon)
        {
            weapon.Movable = D.ArmsLootable;
            npc.Backpack?.DropItem(weapon);
            Strong(npc, weapon.StrRequirement);
        }

        if (Utility.RandomDouble() >= D.ArmorChance)
        {
            return;
        }

        // A chest piece always; legs half the time; each other piece now and then.
        var set = ArmorSets[Utility.Random(ArmorSets.Length)];
        var pieces = female ? set.Female : set.Pieces;
        var wear = new List<string> { pieces[0] };

        if (Utility.RandomBool())
        {
            wear.Add(pieces[1]);
        }

        for (var i = 2; i < pieces.Length; i++)
        {
            if (Utility.RandomDouble() < 0.2)
            {
                wear.Add(pieces[i]);
            }
        }

        foreach (var name in wear)
        {
            if (CreateItem(name) is not { } armor)
            {
                continue;
            }

            // What it covers comes off: a dress under a chest piece goes, and legs armour takes its place.
            if (npc.FindItemOnLayer(armor.Layer) is { } covered)
            {
                if (covered.Layer == Layer.InnerTorso && !wear.Contains(pieces[1]) && CreateItem(pieces[1]) is { } legs)
                {
                    npc.FindItemOnLayer(legs.Layer)?.Delete();
                    legs.Movable = D.ArmsLootable;

                    if (!npc.EquipItem(legs))
                    {
                        legs.Delete();
                    }
                }

                covered.Delete();
            }

            armor.Movable = D.ArmsLootable;
            Strong(npc, (armor as BaseArmor)?.StrRequirement ?? 0);

            if (!npc.EquipItem(armor))
            {
                armor.Delete();
            }
        }
    }

    // Strong enough for what they carry (townsfolk are 31; a pitchfork wants 55, ringmail 40): ModernUO
    // refuses to equip it otherwise, and the weapon would never come out.
    private static void Strong(Mobile npc, int requirement)
    {
        if (npc.RawStr < requirement + 5)
        {
            npc.RawStr = requirement + 5;
        }
    }

    /// <summary>The weapon in the pack drawn (a fight, Tempers.cs); null if they carry none.</summary>
    public static BaseWeapon Draw(Mobile npc)
    {
        if (npc.FindItemOnLayer(Layer.OneHanded) is BaseWeapon held1)
        {
            return held1;
        }

        if (npc.FindItemOnLayer(Layer.TwoHanded) is BaseWeapon held2)
        {
            return held2;
        }

        if (npc.Backpack?.FindItemByType<BaseWeapon>() is not { } weapon)
        {
            return null;
        }

        if (npc.EquipItem(weapon))
        {
            return weapon;
        }

        npc.Backpack.DropItem(weapon);
        return null;
    }

    /// <summary>The weapon put away again (the fight over).</summary>
    public static void Sheathe(Mobile npc)
    {
        foreach (var layer in (ReadOnlySpan<Layer>)[Layer.OneHanded, Layer.TwoHanded])
        {
            if (npc.FindItemOnLayer(layer) is BaseWeapon weapon)
            {
                npc.Backpack?.DropItem(weapon);
            }
        }
    }

    // "Shirt|FancyShirt@dyed?40": one of the items, in a hue of that kind, worn 40% of the time.
    private static void Dress(Mobile npc, string slot)
    {
        var chance = 100;
        var q = slot.IndexOf('?');

        if (q >= 0)
        {
            int.TryParse(slot.AsSpan(q + 1), out chance);
            slot = slot[..q];
        }

        if (Utility.Random(100) >= chance)
        {
            return;
        }

        var hue = "plain";
        var at = slot.IndexOf('@');

        if (at >= 0)
        {
            hue = slot[(at + 1)..];
            slot = slot[..at];
        }

        var names = slot.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (names.Length == 0)
        {
            return;
        }

        var name = names[Utility.Random(names.Length)];

        if (_unknownItems.Contains(name) || CreateItem(name) is not { } item)
        {
            return;
        }

        item.Hue = hue switch
        {
            "dyed"    => Utility.RandomDyedHue(),
            "neutral" => Utility.RandomNeutralHue(),
            _         => 0
        };

        if (!npc.EquipItem(item))
        {
            item.Delete();
        }
    }

    // Clothing takes an optional hue (Robe(int hue = 0)), which plain reflection can't call;
    // ModernUO's CreateInstance fills optional arguments.
    private static Item CreateItem(string name) =>
        AssemblyHandler.FindTypeByName(name) is { } t && typeof(Item).IsAssignableFrom(t) ? t.CreateInstance<Item>() : null;

    // Every item an outfit names, made once and thrown away, so a typo shows at startup, not mid-street.
    private static void CheckOutfits()
    {
        var bad = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var type in Config.Types)
        {
            foreach (var slot in (type.Outfit ?? []).Concat(type.OutfitFemale ?? []).Concat(type.Weapons ?? [])
                         .Concat(ArmorSets.SelectMany(a => a.Pieces.Concat(a.Female))))
            {
                var names = slot.Split('@', '?')[0].Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                foreach (var name in names)
                {
                    Item item = null;

                    try
                    {
                        item = CreateItem(name);
                    }
                    catch (Exception)
                    {
                        // Listed below.
                    }

                    if (item == null)
                    {
                        bad.Add(name);
                    }

                    item?.Delete();
                }
            }
        }

        _unknownItems.UnionWith(bad);

        if (bad.Count > 0)
        {
            logger.Warning("GTUO: townsfolk outfits name items that can't be made: {Items}", string.Join(", ", bad));
        }
    }

    private static Persona MakePersona(TownsfolkType type, Mobile npc, Person person)
    {
        var d = Config.Defaults;
        var reaction = type.Reaction ?? "meek";

        return new Persona
        {
            Id = person != null ? "person." + person.Id : "walker." + type.Id,
            Name = npc.Name,
            Title = npc.Title,
            Female = npc.Female,
            Card = person?.Card != null ? PersonCard(person, reaction) : Fill(type.Card, npc, null),
            Rules = type.Rules ?? d.Rules,
            AllowShove = type.AllowShove,
            RulerGossip = person?.RulerGossip,
            SanctumGossip = person?.SanctumGossip,
            Reaction = reaction,
            Attacked = Lines(person?.Attacked) ?? type.Attacked ?? d.Attacked ?? [],
            Callouts = [],
            Fillers = Lines(person?.Fillers) ?? type.Fillers ?? d.Fillers ?? [],
            GiveUp = type.GiveUp ?? d.GiveUp ?? [],
            Busy = type.Busy ?? d.Busy ?? []
        };
    }

    private static string[] Lines(string[] lines) => lines is { Length: > 0 } ? lines : null;

    // Who they are, as the model reads it: the written card, then home, family, what they think and the
    // gossip they might pass on (for talk with players now, and with each other later, Ruling 38).
    private static string PersonCard(Person p, string reaction)
    {
        var card = $"{p.Card} Home: {p.Home}. Family: {p.Family}. Reaction to trouble: " +
                   (reaction == "meek" ? "meek." : "stands firm.");

        if (p.Opinions is { Length: > 0 })
        {
            card += " What you think: " + string.Join(" ", p.Opinions);
        }

        if (p.Gossip is { Length: > 0 })
        {
            card += " Gossip you might pass on: " + string.Join(" ", p.Gossip);
        }

        return card;
    }

    // The lines that name the errand, filled again whenever it changes.
    private static void FillLines(Walker w)
    {
        var d = Config.Defaults;
        var router = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        foreach (var (intent, lines) in d.Router ?? [])
        {
            router[intent] = Fill(lines, w);
        }

        foreach (var (intent, lines) in w.Type.Router ?? [])
        {
            router[intent] = Fill(lines, w);
        }

        // Their own ways of saying hello, goodbye and their name.
        if (w.Person is { } p)
        {
            if (Lines(p.Greet) is { } greet)
            {
                router["greet"] = greet;
            }

            if (Lines(p.Farewell) is { } farewell)
            {
                router["farewell"] = farewell;
            }

            if (!string.IsNullOrEmpty(p.NameLine))
            {
                router["name"] = [p.NameLine];
            }
        }

        w.Persona.Router = router;
        w.Persona.Fallback = Fill(w.Type.Fallback ?? d.Fallback ?? [], w);
    }

    private static string[] Fill(string[] lines, Walker w)
    {
        var filled = new string[lines.Length];

        for (var i = 0; i < lines.Length; i++)
        {
            filled[i] = Fill(lines[i], w.Npc, w.Goal);
        }

        return filled;
    }

    private static string Fill(string text, Mobile npc, Place goal) =>
        text?.Replace("{name}", npc.Name).Replace("{title}", npc.Title ?? "").Replace("{place}", goal?.Spoken ?? "town");

    // ------------------------------------------------------------------ leftovers

    private static long _nextStateSave;

    private static void SaveState()
    {
        // Gone a while (deleted, and a world save since: autosaves come every 20 minutes): no save can bring
        // it back, so it needn't be listed. Without this the list grew with every walker ever made.
        _everMade.RemoveWhere(serial => World.FindMobile((Serial)serial) == null && !_recentlyGone.Contains(serial));
        _recentlyGone.RemoveWhere(serial => _goneAt.TryGetValue(serial, out var at) && Core.TickCount - at > 25 * 60000L);

        foreach (var serial in _goneAt.Keys.ToList())
        {
            if (!_recentlyGone.Contains(serial))
            {
                _goneAt.Remove(serial);
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(StatePath)!);
        File.WriteAllText(StatePath, JsonSerializer.Serialize(_everMade));
    }

    private static void RemoveLeftovers()
    {
        if (!File.Exists(StatePath))
        {
            return;
        }

        var removed = 0;

        foreach (var serial in JsonSerializer.Deserialize<List<uint>>(File.ReadAllText(StatePath)) ?? [])
        {
            if (World.FindMobile((Serial)serial) is Actor { Deleted: false } npc)
            {
                npc.Delete();
                removed++;
            }
        }

        File.Delete(StatePath);

        if (removed > 0)
        {
            logger.Information("GTUO: {Count} walkers left from the last run removed", removed);
        }
    }

    // A stock Actor wearing a townsfolk type's title and talking for no one: a walker from an earlier run.
    private static void SweepOrphans()
    {
        var titles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var t in Config.Types)
        {
            foreach (var title in new[] { t.Title, t.TitleMale, t.TitleFemale })
            {
                if (!string.IsNullOrEmpty(title))
                {
                    titles.Add(title);
                }
            }
        }

        var orphans = new List<Mobile>();

        foreach (var m in World.Mobiles.Values)
        {
            if (m is Actor { Deleted: false } a && a.Title != null && titles.Contains(a.Title) && !_byNpc.ContainsKey(a) &&
                !Talkers.IsTalker(a))
            {
                orphans.Add(a);
            }
        }

        foreach (var m in orphans)
        {
            m.Delete();
        }

        if (orphans.Count > 0)
        {
            logger.Information("GTUO: {Count} orphaned walkers removed", orphans.Count);
        }
    }

    // ------------------------------------------------------------------ staff

    [Usage("GtuoDirector [on|off|clear|reload|stats|set <key> <value>|unset]")]
    [Description(
        "GTUO: the Director's crowd: status, or turn it on or off, clear the streets, reread townsfolk.json, the last " +
        "second's costs, or set one of its settings live (GTUO/director.json, kept over restarts until unset)."
    )]
    private static void OnDirectorCommand(CommandEventArgs e)
    {
        switch (e.Length > 0 ? e.GetString(0).ToLowerInvariant() : "")
        {
            case "on":
                D.Enabled = true;
                break;
            case "off":
                D.Enabled = false;
                break;
            case "clear":
                while (_walkers.Count > 0)
                {
                    Retire(_walkers[^1]);
                }

                break;
            case "reload":
                Load();
                break;
            case "set" when e.Length >= 3:
                SetOverride(e.GetString(1), e.GetString(2));
                break;
            case "unset":
                if (File.Exists(OverridePath))
                {
                    File.Delete(OverridePath);
                }

                CheckOverrides();
                break;
            case "stats":
                e.Mobile.SendMessage($"GTUO Director, the last second: {Stats.Last}");
                return;
        }

        e.Mobile.SendMessage($"GTUO Director: {Status()}");
    }

    private static string Status()
    {
        var walking = 0;

        foreach (var w in _walkers)
        {
            walking += w.Lingering ? 0 : 1;
        }

        return $"{(D.Enabled ? "on" : "off")}, {_walkers.Count} townsfolk ({walking} walking), {_made} made and " +
               $"{_retired} gone home since start ({_stuck} of them stuck), {_players.Count} players in Britain ({_absent} more idle or dead, ignored); " +
               $"{_people.Count - _dead.Count} people alive ({_newcomersMade} newcomers since start), {_grudgeHolders.Count} players held in lasting grudges";
    }

    private sealed class Walker
    {
        public Mobile Npc;
        public TownsfolkType Type;
        public Person Person;
        public Persona Persona;
        public Place Goal;
        public Route Route;
        public int Leg;
        public int Step;
        public int Blocked;
        public int StepMs;
        public long NextStep;
        public long LastSeen;
        public bool Lingering;
        public long LingerUntil;
        public bool Paused;
        public Direction? Corner;

        // Leading a player to Goal, or (Following) walking along with them, until when.
        public Mobile Escort;
        public bool Following;
        public long EscortUntil;

        // Leading, and stopped for them to catch up (only so the trace notes it once).
        public bool WaitingForEscort;

        // Stopped for a player near, until when; and one waited for long enough, left alone until when.
        public Mobile Watcher;
        public long WatchUntil;
        public Mobile Ignored;
        public long IgnoredUntil;

        // Not to stop for a chat again before this (a walker met another, Ruling 38).
        public long NextChat = Core.TickCount + 20000;

        // A fight nearby (Fights.cs): running from it, or standing back to watch; when they took it up,
        // and once it's over, until when they stay; whether they've talked it over with someone yet.
        public Fight Fight;
        public bool Watching;
        public long ReactStarted;
        public long ReactUntil;
        public bool FightTalked;

        // Knew someone they hold a lasting grudge against (People.cs): not again before this.
        public long NextRecognize;

        // Eased aside by someone passing (Crowd.cs): the step back onto the way, and tries at it so far.
        public Direction? Return;
        public int ReturnTries;
    }
}

/// <summary>One of Britain's people (corpus/pregen.py): who exists by code, who they are by the model.</summary>
public sealed class Person
{
    public string Id { get; set; }
    public string Type { get; set; }
    public string Name { get; set; }
    public bool Female { get; set; }
    public string Title { get; set; }
    public string Age { get; set; }
    public string Card { get; set; }
    public string Home { get; set; }
    public string Family { get; set; }
    public string Temperament { get; set; }
    public string Speech { get; set; }
    public string[] Opinions { get; set; }
    public string[] Gossip { get; set; }
    public string[] Greet { get; set; }
    public string[] Farewell { get; set; }
    public string NameLine { get; set; }
    public string[] Fillers { get; set; }
    public string[] Attacked { get; set; }

    /// <summary>1 to 5: how much of the day's Chronicle they take in (Ruling 37).</summary>
    public int Curiosity { get; set; }

    /// <summary>A rumour about "Lord British", and one about "Mondain": whoever holds their rooms (Thrones.Rename).</summary>
    public string RulerGossip { get; set; }
    public string SanctumGossip { get; set; }
}

/// <summary>What has become of a person: what they remember from their walks, and whether they died.</summary>
public sealed class PersonState
{
    public string Id { get; set; }
    public bool Dead { get; set; }
    public DateTime Died { get; set; }
    public List<Talkers.Memory> Memories { get; set; }

    /// <summary>Kept for life, apart from the memories (People.cs).</summary>
    public List<LastingGrudge> Grudges { get; set; }

    /// <summary>What they think of each player they've met, by serial: -100 to 100, 0 left out (Influence.cs).</summary>
    public Dictionary<uint, int> Regard { get; set; }

    /// <summary>The last dead they saw fall, oldest first (Sightings.cs).</summary>
    public List<SeenDead> Corpses { get; set; }

    /// <summary>
    ///     The Chronicle's entries they have taken in, and when each other entry was last looked at (Chronicle.cs): a
    ///     chance a day, so one long away comes back with the days' gossip.
    /// </summary>
    public List<string> News { get; set; }

    public Dictionary<string, DateTime> Looked { get; set; }

    /// <summary>A newcomer's who (People.cs): the written people have theirs in config/people.</summary>
    public string Type { get; set; }
    public string Name { get; set; }
    public bool Female { get; set; }
}

public sealed class TownsfolkConfig
{
    public DirectorSettings Director { get; set; } = new();
    public TownsfolkDefaults Defaults { get; set; } = new();
    public List<TownsfolkType> Types { get; set; } = [];
}

public sealed class DirectorSettings
{
    public bool Enabled { get; set; } = true;

    /// <summary>How often walkers are stepped (startup only): each pass does the steps that have come due.</summary>
    public int TickMs { get; set; } = 25;

    /// <summary>
    ///     Multiplies the crowd: PerPlayer, MaxWalkers and SpawnPerSecond, as set (Captain, 2026-10-19: "multiply
    ///     NPC density x4 temporarily so i can really test crowds"). 1 is the crowd as set; back to it with reset.
    /// </summary>
    public double DensityFactor { get; set; } = 1;

    /// <summary>
    ///     Quiet around the players named in HushNames (comma-separated): townsfolk within this many tiles of
    ///     one say nothing, and take nothing those players say as talk (Hush; made for filming). 0, as
    ///     shipped: off.
    /// </summary>
    public double HushTiles { get; set; } = 0;

    /// <summary>
    ///     Room around the players named in HushNames: walkers don't step within this many tiles of one (Hush;
    ///     made for filming). 0, as shipped: off.
    /// </summary>
    public double ClearTiles { get; set; } = 0;

    /// <summary>Walkers keep this far from a training dummy (Walkers.NearDummy). 0: they don't.</summary>
    public double DummyClearTiles { get; set; } = 2;

    /// <summary>The players HushTiles and ClearTiles are about, comma-separated. Empty: nobody.</summary>
    public string HushNames { get; set; } = "";

    public int PerPlayer { get; set; } = 100;
    public int MaxWalkers { get; set; } = 1200;

    /// <summary>
    ///     The most townsfolk out at once, whatever DensityFactor x MaxWalkers allows (0: no cap). The town's size is
    ///     the server's base load: ~300 ms of loop work a second at ~1,400 townsfolk on a dev-machine core, so 450 keeps
    ///     a busy town and leaves the droplet's slower vCPU room (Captain, 2026-11-05: "set it to 400-500 locally and
    ///     we'll keep droplet in sync"; stagecraft/scaling/SCALING.md). With many players online the cap holds and each
    ///     one's street thins.
    /// </summary>
    public int TownCap { get; set; } = 450;

    /// <summary>
    ///     The town's size: living people kept in the pool, written and newcomers (People.cs: MakeRoom). A newcomer who
    ///     carries something takes the place of one at home who carries less. 0: no cap.
    /// </summary>
    public int PeopleMax { get; set; } = 1000;
    public int NearTiles { get; set; } = 24;
    public int ViewTiles { get; set; } = 18;
    /// <summary>
    ///     The region townsfolk are made in (ModernUO's own, by name, on Felucca); empty: anywhere on the routes.
    ///     They may still walk out of it on an errand (an acolyte to the graveyard).
    /// </summary>
    public string SpawnRegion { get; set; } = "Britain";

    public int SpawnMinTiles { get; set; } = 19;
    public int SpawnMaxTiles { get; set; } = 30;
    public int SpawnPerSecond { get; set; } = 10;
    public int RetireUnseenSeconds { get; set; } = 45;

    /// <summary>
    ///     A player who hasn't left their tile in this many minutes counts as not there, like a ghost: no
    ///     townsfolk are made for them, and those round them go home (RetireUnseenSeconds), until they move.
    ///     Skill use, speech and turning don't count (macros do all three). 0: idle players count.
    /// </summary>
    public int IdleMinutes { get; set; } = 5;
    public int StepMinMs { get; set; } = 380;
    public int StepMaxMs { get; set; } = 520;
    public int LingerMinSeconds { get; set; } = 6;
    public int LingerMaxSeconds { get; set; } = 40;
    public double GoHomeChance { get; set; } = 0.35;
    public int ErrandNearTiles { get; set; } = 45;
    public int GoldMin { get; set; } = 2;
    public int GoldMax { get; set; } = 30;

    /// <summary>
    ///     Arms (Walkers.Arm): this share of walkers carry a weapon of their type's, hidden until they fight;
    ///     this share wear a little armour of one material. Lootable from their corpses (Captain, 2026-10-18:
    ///     "our game lets you 7xGM in minutes and gear is plentiful and death is frequent"), unless ArmsLootable
    ///     is turned off.
    /// </summary>
    public double ArmedChance { get; set; } = 0.5;
    public double ArmorChance { get; set; } = 0.1;
    public bool ArmsLootable { get; set; } = true;

    /// <summary>The costs (Stats.cs) once a second to Logs/gtuo-*.csv.</summary>
    public bool StatsCsv { get; set; }

    /// <summary>
    ///     A player this close stops a walker; it walks on when they're past ResumeTiles. Not one in warmode,
    ///     nor one moving (stepped within StopMovingMs: passing through, not stopping to talk), and no more
    ///     than StopMaxPerPlayer at a time for one player (Captain, 2026-10-19: they crowded round him idle).
    /// </summary>
    public int StopForPlayerTiles { get; set; } = 3;
    public int ResumeTiles { get; set; } = 4;
    public int StopMaxSeconds { get; set; } = 12;
    public int StopIgnoreSeconds { get; set; } = 30;
    public int StopMovingMs { get; set; } = 1000;
    public int StopMaxPerPlayer { get; set; } = 3;

    /// <summary>
    ///     Townsfolk off their errand say why, now and then (Captain, 2026-10-19: "some should talk about it
    ///     out loud so I know why they're doing the things they're doing"): stopping for a player, being
    ///     pushed, going back to their business after watching a fight. One remark in the town per
    ///     RemarkGapMs at most, so a crowd doesn't chorus.
    /// </summary>
    public double StopRemarkChance { get; set; } = 0.3;
    public double PushRemarkChance { get; set; } = 0.25;
    public double FightOverRemarkChance { get; set; } = 0.3;
    public int RemarkGapMs { get; set; } = 1500;

    /// <summary>
    ///     Riders ease townsfolk aside (Crowd.cs), a step to the side. On foot in peace mode (PushOnFoot), a
    ///     player walking into one nudges them on along the line between them (billiard balls, rounded to UO's
    ///     eight directions), after PushContactMs of contact, a step per PushGapOnFootMs (walk speed), and
    ///     each into the next as far as the crowd goes (PushChainOnFoot, a safety bound) (Captain, 2026-10-19).
    ///     No contact delay since (it seemed to rubber-band); each push costs PushStaminaCost instead.
    /// </summary>
    public bool PushMounted { get; set; } = true;
    public bool PushOnFoot { get; set; } = true;
    public int PushChainDepth { get; set; } = 4;
    public int PushChainOnFoot { get; set; } = 64;
    public int PushContactMs { get; set; }
    public int PushStaminaCost { get; set; } = 1;
    public int PushGapOnFootMs { get; set; } = 400;
    public int PushedPauseMs { get; set; } = 800;
    public int PushGapMs { get; set; } = 250;

    /// <summary>A player who spoke this recently is talking with someone: walkers don't stop for them.</summary>
    public int BusyTalkingMs { get; set; } = 8000;

    /// <summary>Blocked this close to the shop's spot, a walker counts as arrived.</summary>
    public int ArriveTiles { get; set; } = 2;

    /// <summary>
    ///     Route joins (a walker off its baked way finding it again: up to four A* searches). After a failed one the walker
    ///     waits JoinBackoffMs, doubling each failure to JoinBackoffMaxMs; the town makes at most JoinBudgetPerSecond (0: no
    ///     budget). An escort a player asked for is never rationed.
    /// </summary>
    public int JoinBackoffMs { get; set; } = 1000;

    public int JoinBackoffMaxMs { get; set; } = 8000;
    public int JoinBudgetPerSecond { get; set; } = 80;

    /// <summary>A blocked walker tries its step again after up to this many step-times (1: every step-time, as before).</summary>
    public int BlockedBackoffSteps { get; set; } = 3;

    /// <summary>
    ///     Townsfolk stopping for a word with each other (Ruling 38): always on, being how word goes round. MaxChats 0
    ///     stops them for a test (and FightMaxChats 0 those a fight starts).
    /// </summary>
    public double ChatChance { get; set; } = 0.25;
    public int MaxChats { get; set; } = 3;
    public int ChatRangeTiles { get; set; } = 2;
    public int ChatCooldownSeconds { get; set; } = 90;
    public int ChatMinLines { get; set; } = 3;
    public int ChatMaxLines { get; set; } = 6;

    /// <summary>Leading a player somewhere, or walking along with them (7.4).</summary>
    public int LeadWaitTiles { get; set; } = 5;
    public int LeadMaxSeconds { get; set; } = 300;
    public int FollowMaxSeconds { get; set; } = 120;
    public int EscortLoseTiles { get; set; } = 15;

    /// <summary>Muggers (8.7): how often one comes for each player in Britain, and what he takes.</summary>
    public bool MuggersEnabled { get; set; } = true;
    public int MaxMuggers { get; set; } = 4;
    public int MuggingEveryMinSeconds { get; set; } = 90;
    public int MuggingEveryMaxSeconds { get; set; } = 240;
    public int MuggerApproachSeconds { get; set; } = 120;
    public int MuggerRunStepMs { get; set; } = 220;
    public int MuggerGoldPercent { get; set; } = 10;
    public int MuggerItemsMin { get; set; } = 1;
    public int MuggerItemsMax { get; set; } = 2;

    /// <summary>
    ///     A fight in the street (Fights.cs): townsfolk within ScatterTiles make way, most running RunTiles off,
    ///     some (WatchChance; meek ones less) standing back WatchMinTiles from it to watch and talk it over.
    ///     A blow in the last BlowSeconds keeps a fight going; none for OverSeconds, it's over.
    /// </summary>
    public bool FightsEnabled { get; set; } = true;
    public int FightBlowSeconds { get; set; } = 6;
    public int FightOverSeconds { get; set; } = 8;
    public int FightScatterTiles { get; set; } = 9;
    public int FightRunTiles { get; set; } = 15;
    public int FightRunMaxSeconds { get; set; } = 12;
    public int FightRunStepMs { get; set; } = 220;

    /// <summary>
    ///     What those near a fight do (Captain, 2026-10-18), as shares of them: pile in (Join) and stand back to
    ///     watch (Watch); the rest run. A player killing a townsperson, a player attacking one, and a fight
    ///     between others (players, or a player and a monster). Each witness's boldness tilts it, around
    ///     FightBoldMean (the town's average).
    /// </summary>
    public double FightMurderJoin { get; set; } = 0.25;
    public double FightMurderWatch { get; set; } = 0.25;
    public double FightAssaultJoin { get; set; } = 0.15;
    public double FightAssaultWatch { get; set; } = 0.35;
    public double FightPvpJoin { get; set; } = 0.07;
    public double FightPvpWatch { get; set; } = 0.6;
    public double FightBoldMean { get; set; } = 0.45;
    public int FightWatchMinTiles { get; set; } = 6;

    /// <summary>
    ///     Those making way from a fight (watching or running) keep this far from every fighter, not only from the fight's
    ///     centre (Fights.React): a watcher 6 tiles from the centre of a brawl spread round a player was inside the
    ///     player's reach, and was killed by a blow meant for an attacker (Poloma, local, 2026-10-30; Captain: "quicker
    ///     'move away' reactions when fights occur unless the NPC has already decided to involve themselves"). 0: the
    ///     centre alone, as before.
    /// </summary>
    public double FightClearTiles { get; set; } = 4;

    /// <summary>Within this of a fighter (a blade's reach and a little), one making way goes at a run.</summary>
    public double FightReachTiles { get; set; } = 3;
    public int FightLingerMinSeconds { get; set; } = 5;
    public int FightLingerMaxSeconds { get; set; } = 15;
    public int FightTalkTiles { get; set; } = 3;
    public int FightMaxChats { get; set; } = 2;
    public double FightShoutChance { get; set; } = 0.3;
    public int FightShoutGapMs { get; set; } = 2500;

    /// <summary>
    ///     Tempers (Tempers.cs): each townsperson's temper sets the rage they swing at (2.5 twitchy to 10
    ///     stoic, fixed); RageFactor, the one knob, multiplies every rage gain. Rage drains RageDecayPerSecond. A blow adds HitRage and HitThreat on the striker; seeing a townsperson
    ///     struck within WitnessTiles adds Witness* (by how twitchy); a jostle in a crush Jostle* (twitchy only,
    ///     really); the model's mood line Mood*. Riled, they fight if their nerve is FightNerve or more, else run.
    ///     A grudge lasts ForgetMin-MaxSeconds by focus; nobody is chased past PursueTiles. A brawler yields
    ///     below YieldHits of their health. A blow from someone unseen past TemperSeeTiles is blamed on whoever
    ///     near (ConfusionTiles) is already in it.
    /// </summary>
    public bool TempersEnabled { get; set; } = true;

    /// <summary>
    ///     How quickly the town loses its temper: every rage gain is multiplied by it, and so are the shares who
    ///     pile into a fight and the pull of piling on, so higher is angrier and 1 is the shares as set
    ///     (Captain, 2026-10-18: one knob, in place of the rage thresholds, where lower was angrier).
    /// </summary>
    public double RageFactor { get; set; } = 0.1;

    public double RageDecayPerSecond { get; set; } = 0.25;
    public double HitRage { get; set; } = 4;
    public double HitThreat { get; set; } = 5;
    public int WitnessTiles { get; set; } = 8;
    public double WitnessRage { get; set; } = 2.5;
    public double WitnessThreat { get; set; } = 3;

    /// <summary>Townsfolk fighting townsfolk stir onlookers by this share of what a player's attack does.</summary>
    public double BrawlWitnessFactor { get; set; } = 0.2;
    public double JostleRage { get; set; } = 0.6;
    public double JostleThreat { get; set; } = 0.4;
    public double MoodAnnoyed { get; set; } = 1.2;
    public double MoodAngry { get; set; } = 2.5;
    public double MoodFurious { get; set; } = 4;
    public double MoodAfraid { get; set; } = 1;
    public double MoodCalm { get; set; } = 2;
    public double FightNerve { get; set; } = 0.45;
    public double ForgetMinSeconds { get; set; } = 6;
    public double ForgetMaxSeconds { get; set; } = 30;
    /// <summary>
    ///     A grudge's target is seen within this many tiles (and in sight); the one a fighter is on is kept to this + 6.
    ///     12 kept a pursuer on someone to 18 tiles, the edge of the screen, and it came on from off screen (Captain,
    ///     2026-11-05: "pursuers pursue quite far from the player ... there's room to trim"): 9, so 15.
    /// </summary>
    public int PursueTiles { get; set; } = 9;

    /// <summary>
    ///     A grudge whose target is out of sight is dropped after GrudgeUnseenSeconds + GrudgeUnseenFocusSeconds x focus
    ///     (the holder's focus, 0 to 1). Was a fixed 3 + 10 x focus: a focused pursuer held on 13 s unseen and was back
    ///     on the player the moment they stopped.
    /// </summary>
    public double GrudgeUnseenSeconds { get; set; } = 2;

    public double GrudgeUnseenFocusSeconds { get; set; } = 4;
    public double MuggingJoin { get; set; } = 0.25;

    /// <summary>
    ///     Lasting grudges (People.cs): one of the pool's people struck by a player, fighting one, or seeing one
    ///     kill someone holds it for life, or until the player dies; seeing them again (TemperSeeTiles, in sight),
    ///     riled at once, not again for GrudgeRecognizeSeconds.
    /// </summary>
    public bool GrudgesLast { get; set; } = true;

    /// <summary>
    ///     The wanted level (Heat.cs): a blow on a townsperson HeatPunch (a weapon or a flurry HeatAssault), a murder
    ///     HeatMurder and each further one HeatMurderMore; it falls a step each HeatFallSeconds out of every
    ///     townsperson's sight. HeatCap1..5: how many may fight a player at each level (0: no cap).
    /// </summary>
    public bool HeatEnabled { get; set; } = true;
    public double HeatPunch { get; set; } = 1;
    public double HeatAssault { get; set; } = 2;
    public double HeatMurder { get; set; } = 3;
    public double HeatMurderMore { get; set; } = 1;
    public int HeatFallSeconds { get; set; } = 60;
    public int HeatCap1 { get; set; } = 2;
    public int HeatCap2 { get; set; } = 4;
    public int HeatCap3 { get; set; } = 8;
    /// <summary>
    ///     Levels 4 and 5 were 15 and none: at 5 the whole street could pile on one player, and every one of them
    ///     chasing is AI, combat and pathfinding the loop pays for (SCALING.md, the profiled run). The town still sends
    ///     more against a rampage than a brawl; MaxFighting bounds the town as a whole.
    /// </summary>
    public int HeatCap4 { get; set; } = 12;

    public int HeatCap5 { get; set; } = 20;

    /// <summary>At level 0 (nothing the town saw), how many besides those with their own reason may join against them.</summary>
    public int HeatCap0 { get; set; }

    /// <summary>Death clears gray and red; a townsperson murdered makes the murderer red (at least HeatRedKills kills).</summary>
    public bool HeatDeathClears { get; set; } = true;
    public bool HeatMurderRed { get; set; } = true;
    public int HeatRedKills { get; set; } = 5;

    /// <summary>A player polymorphed into one of these bodies is a monster in the street: wanted level HeatMonsterLevel.</summary>
    public string HeatMonsterBodies { get; set; } = "0x33,0x11,0x21,0x04,0x01,0x36,0x02,0x09";
    public int HeatMonsterLevel { get; set; } = 3;

    /// <summary>The crowd's record for the tuning (CrowdLog.cs, tuning/PLAN.md 3): off as shipped.</summary>
    public bool CrowdLog { get; set; }
    public int GrudgeRecognizeSeconds { get; set; } = 30;

    /// <summary>
    ///     Piling on (Fights.cs): each second, each watcher or walker in view of a fight joins with this chance
    ///     for every townsperson already fighting its target (to PileOnMax), tilted by boldness.
    /// </summary>
    public double PileOnPerAttacker { get; set; } = 0.06;
    public double PileOnMax { get; set; } = 0.6;

    /// <summary>A riled townsperson's brawling: Wrestling, Tactics and Anatomy at least this, fists doing Min-Max.</summary>
    public double BrawlSkill { get; set; } = 65;
    public int BrawlDamageMin { get; set; } = 3;
    public int BrawlDamageMax { get; set; } = 9;
    public double YieldHits { get; set; } = 0.25;
    public int YieldSeconds { get; set; } = 30;

    /// <summary>
    ///     For this long after yielding, blows on a townsperson are taken without a fight, the yield cried out
    ///     again (at most every YieldCryMs); struck after it, they fight back whoever struck them (Captain,
    ///     2026-10-27: Kern yielded and was struck again; "beyond that (a few seconds) getting hit again should
    ///     provoke retaliation/self-defense").
    /// </summary>
    public int YieldGraceSeconds { get; set; } = 4;

    public int YieldCryMs { get; set; } = 1500;

    /// <summary>
    ///     Influence (Influence.cs, GTUO.md 8.8): regard, debts paid in gold, apologies for accidents, the tax's grievance
    ///     and the lord's word. PayoffGold pays any grudge in full (Captain: 1000 gp); partly paid, it riles on sight
    ///     only while PartPaidRilesFrom points or more are owed. A blow is likely an accident when the same player
    ///     struck someone or something else within AccidentSeconds. Toward the throne of Britain's holder, regard falls
    ///     by stake x rate x TaxRegardFactor. The lord's word: obeyed with 0.5 + regard/200 - ObeyRageWeight x rage
    ///     share (at most 1.5) + LordObeyBonus; the model's mood moves regard LordMoodFactor times as much for a throne's holder.
    /// </summary>
    public bool InfluenceEnabled { get; set; } = true;

    /// <summary>Every line a townsperson says or cries goes to the shard's log (tuning/playtest.py's transcripts). Off as shipped.</summary>
    public bool SpeechLog { get; set; }

    public int PayoffGold { get; set; } = 1000;
    public int PartPaidRilesFrom { get; set; } = 30;
    public double AccidentSeconds { get; set; } = 3;
    public double TaxRegardFactor { get; set; } = 0.6;
    public double LordObeyBonus { get; set; } = 0.2;
    public double ObeyRageWeight { get; set; } = 0.2;
    public double LordMoodFactor { get; set; } = 1.5;

    /// <summary>How far talk alone (the model's mood) moves regard either way; deeds go further.</summary>
    public int MoodRegardLimit { get; set; } = 20;

    /// <summary>
    ///     Ghosts (Sightings.cs): a townsperson who sees one (as a player would: manifest) remembers it once in
    ///     GhostNoteMinutes, and remarks on it at GhostRemarkChance. 0 minutes: ghosts go unnoticed.
    /// </summary>
    public int GhostNoteMinutes { get; set; } = 10;

    public double GhostRemarkChance { get; set; } = 0.1;

    /// <summary>
    ///     The Chronicle (Chronicle.cs, Ruling 37): in the paper at once; townsfolk read ChronicleEditionsPerDay
    ///     editions a UO day of ChronicleDayMinutes; kept until ChronicleMaxEntries newer push them out; each
    ///     townsperson out looks every ChronicleReadSeconds and has a chance an edition at each entry of ChronicleReadBase + ChronicleReadPerCuriosity x curiosity
    ///     (x ChronicleSignificantRead if significant); a chat passes one on at ChronicleWordOfMouth; ChronicleTold
    ///     pieces go into a talk.
    /// </summary>
    public bool ChronicleEnabled { get; set; } = true;

    public int ChronicleDayMinutes { get; set; } = 120;
    public int ChronicleEditionsPerDay { get; set; } = 8;
    public int ChronicleReadSeconds { get; set; } = 30;
    public double ChronicleReadBase { get; set; } = 0.017;
    public double ChronicleReadPerCuriosity { get; set; } = 0.033;
    public double ChronicleSignificantRead { get; set; } = 1.6;
    public double ChronicleWordOfMouth { get; set; } = 0.3;
    public int ChronicleTold { get; set; } = 4;

    /// <summary>How each day's chance at an entry falls as it grows old (1: never; 0.6: a day-old entry 60% as likely).</summary>
    public double ChronicleFreshness { get; set; } = 0.6;

    public int ChronicleMaxEntries { get; set; } = 300;

    /// <summary>
    ///     The Chronicle's editor (Editor.cs): deaths in the street within EditorPlaceTiles and EditorPlaceMinutes of a
    ///     story's last are one story; a player's doings within EditorCulpritMinutes are one; a story spread wider than
    ///     EditorAcrossTiles is "across Britain"; what hearing of a story costs its culprit is capped at EditorRegardCap.
    /// </summary>
    public bool EditorEnabled { get; set; } = true;

    public int EditorPlaceTiles { get; set; } = 20;
    public int EditorPlaceMinutes { get; set; } = 10;
    public int EditorCulpritMinutes { get; set; } = 360;
    public int EditorAcrossTiles { get; set; } = 60;
    public int EditorRegardCap { get; set; } = 30;
    public int ChroniclePaperEntries { get; set; } = 80;

    /// <summary>The town criers (Criers.cs): by these places (tags), heard within CrierHearTiles, crying every CrierShoutSeconds.</summary>
    public bool CriersEnabled { get; set; } = true;

    public string CrierPlaces { get; set; } = "britain.bank_2,britain.bank_1";
    public int CrierHearTiles { get; set; } = 5;
    public int CrierShoutSeconds { get; set; } = 120;

    /// <summary>What hearing of a player's deeds does to a reader's regard for them.</summary>
    public int ChronicleMurderRegard { get; set; } = 10;
    public int ChronicleHorrorRegard { get; set; } = 5;
    public int ChronicleBeastRegard { get; set; } = 3;

    /// <summary>How many of the dead they saw fall each of the pool's people keeps by name (Sightings.cs).</summary>
    public int CorpsesRemembered { get; set; } = 10;

    /// <summary>
    ///     Monsters at a player's heel (Sightings.cs): who sees one may attack it (summoned and tamed odds, scaled by
    ///     boldness), else run with its fear (hit points against CompanionFearHits), at most the cap fighting each.
    /// </summary>
    public bool CompanionsEnabled { get; set; } = true;

    public double CompanionSummonedAttack { get; set; } = 0.35;
    public double CompanionTamedAttack { get; set; } = 0.12;
    public int CompanionSummonedCap { get; set; } = 4;
    public int CompanionTamedCap { get; set; } = 3;

    /// <summary>Menace (0 to 1): hit points that make a monster's body 1; an animal's body counts this much of it.</summary>
    public int FollowerMenaceHits { get; set; } = 300;
    public double FollowerAnimalMenace { get; set; } = 0.35;

    /// <summary>
    ///     Menace by creature type where hit points and body misjudge it (the 117 tameable and summoned creatures scored,
    ///     2026-10-27: a Nightmare and a Hiryu came out a war horse's 0.35, an animal's body capping them; a pack beetle,
    ///     hundreds of hit points of plodding, the same).
    /// </summary>
    public Dictionary<string, double> FollowerMenaceOf { get; set; } = new()
    {
        ["Nightmare"] = 0.8, ["Reptalon"] = 0.75, ["Hiryu"] = 0.7, ["LesserHiryu"] = 0.55, ["FireSteed"] = 0.6,
        ["CuSidhe"] = 0.5, ["BakeKitsune"] = 0.4, ["HellHound"] = 0.35, ["PredatorHellCat"] = 0.3,
        ["ScaledSwampDragon"] = 0.35, ["SwampDragon"] = 0.3, ["FireBeetle"] = 0.3, ["Beetle"] = 0.25,
        ["Unicorn"] = 0.25, ["Kirin"] = 0.25, ["Gaman"] = 0.2,
        ["CoMWarHorse"] = 0.2, ["MinaxWarHorse"] = 0.2, ["SLWarHorse"] = 0.2, ["TBWarHorse"] = 0.2,
        ["Drake"] = 0.85, ["Raptor"] = 0.8, ["RuneBeetle"] = 0.7, ["DeathwatchBeetle"] = 0.6, ["GiantIceWorm"] = 0.6,
        ["StoneSlith"] = 0.5, ["LavaLizard"] = 0.4, ["Slith"] = 0.35
    };

    /// <summary>Below this menace a follower is beneath notice until it harms someone, and its harm a prank.</summary>
    public double FollowerNoticeMenace { get; set; } = 0.15;

    /// <summary>A summoned follower from this menace is a horror: its summoning in town a hostile act.</summary>
    public double FollowerHostileMenace { get; set; } = 0.3;

    /// <summary>An innocent follower's fear (menace over boldness) past this sends some to keep clear.</summary>
    public double FollowerWaryFear { get; set; } = 0.6;

    public double FollowerRemarkChance { get; set; } = 0.15;
    public double FollowerSwatOdds { get; set; } = 0.25;
    public int FollowerSummonSeenMs { get; set; } = 6000;
    public int FollowerToldTiles { get; set; } = 10;
    public int FollowerGuiltySeconds { get; set; } = 60;
    public int FollowerSummonRegard { get; set; } = 8;
    public int FollowerHarmRegard { get; set; } = 10;

    /// <summary>The model's judgment of a notable moment: one in this many seconds a follower, within these tiles.</summary>
    public int FollowerJudgeSeconds { get; set; } = 20;
    public int FollowerJudgeTiles { get; set; } = 8;
    public int FollowerHarmJudgeSeconds { get; set; } = 6;

    /// <summary>A tamed follower paraded is judged by the model from this menace (a dragon, not a wolf).</summary>
    public double FollowerJudgeMenace { get; set; } = 0.5;

    /// <summary>Regard at which a townsperson won't join a fight against a player (Influence.cs: Friendly).</summary>
    public int FriendlyRegard { get; set; } = 15;

    /// <summary>
    ///     How much regard moves a townsperson's readiness to join a fight against a player (Fights: the onlookers'
    ///     choice and piling on): the odds times 1 - regard/100 x this. At 1, one who despises the player (-60) joins
    ///     1.6 times as readily, one who thinks a little well of them (+10) 0.9 times; Friendly keeps out those at
    ///     FriendlyRegard and over. The wanted level's cap still holds (Heat.cs). The ground of the town taking sides
    ///     (Captain, 2026-10-30: low regard altering "townsfolk appetite for supporting in a fight, or joining in a
    ///     fight against, seems to be one of the important fundamental units of control" of the politics to come).
    /// </summary>
    public double RegardJoinFactor { get; set; } = 1;

    /// <summary>A fighter with nobody to fight stands down after this; its reach (AI perception) meanwhile.</summary>
    public int FightLostSeconds { get; set; } = 4;
    /// <summary>
    ///     A riled townsperson's AI perception: 20 reached past the 18-tile screen, so fighters kept on players they
    ///     could not be seen from. 14 keeps a fight on screen.
    /// </summary>
    public int FightPerceptionTiles { get; set; } = 14;

    /// <summary>
    ///     The most townsfolk fighting at once, town-wide (0: no cap). Past it, one more who would join a fight (set on,
    ///     piling in, riled by what it saw) holds back instead and tries again later; one struck itself still defends
    ///     itself. A chasing townsperson costs the loop its AI on the fast clock, its blows and its path searches: at
    ///     ~640 chasing, 32 players saturated a dev-machine core (SCALING.md, the profiled run).
    /// </summary>
    public int MaxFighting { get; set; } = 250;

    /// <summary>Held back by MaxFighting: how long before it may try to join again.</summary>
    public int FightHoldMs { get; set; } = 3000;
    public int TemperSeeTiles { get; set; } = 12;
    public int ConfusionTiles { get; set; } = 6;
    public int MuggerEscapeTiles { get; set; } = 35;
}

public sealed class TownsfolkDefaults
{
    public string Rules { get; set; }
    public string[] Attacked { get; set; }
    public string[] Fillers { get; set; }
    public string[] GiveUp { get; set; }
    public string[] Busy { get; set; }
    public string[] Fallback { get; set; }
    public Dictionary<string, string[]> Router { get; set; }

    /// <summary>Called out at a fight in the street (Fights.cs): running from it, and standing back to watch.</summary>
    public string[] FightRun { get; set; } = ["A fight! Run!", "Mind yourselves!", "Out of the way!", "Fight! Fight!"];

    public string[] FightWatch { get; set; } =
        ["Somebody fetch the guards!", "Go on, hit him!", "Break it up, the pair of you!", "Ooh, that'll leave a mark."];

    /// <summary>Tempers (Tempers.cs): starting a fight, yielding one, and letting it go.</summary>
    public string[] TemperRiled { get; set; } = ["That's it!", "You'll pay for that!", "Right, you asked for it!", "Come here, you!"];

    public string[] TemperYield { get; set; } = ["Enough! I yield!", "Stop, stop! I'm done!", "All right, all right, you win!"];

    public string[] TemperCalm { get; set; } = ["Hmph. Not worth it.", "Get out of my sight.", "And stay away!"];

    public string[] TemperThief { get; set; } = ["Stop, thief!", "Thief! Stop him!", "Oi! Come back here!", "Somebody stop that man!"];

    /// <summary>Remarks off the errand (DirectorSettings.*RemarkChance): why they stopped, were shifted, move on.</summary>
    public string[] StopFor { get; set; } =
        ["Need something, friend?", "Hm? Did you want me?", "Aye? Something I can do for you?", "Looking for someone?"];

    public string[] Pushed { get; set; } =
        ["Oi, mind yourself!", "Watch where you're shoving!", "Pardon me, then.", "Easy there!", "No need to push!"];

    public string[] FightOver { get; set; } =
        ["Well, that's done with.", "Show's over, I suppose.", "Back to it, then.", "Glad that's finished."];

    /// <summary>Influence (Influence.cs): an accident forgiven, a grudge paid off or paid toward, a gift, the lord's word.</summary>
    public string[] Forgive { get; set; } =
        ["Accidents happen. Mind your swing.", "Aye, well, no harm meant, I suppose.", "Just watch where you're swinging next time."];

    public string[] Pardoned { get; set; } =
        ["That settles it, then. We'll say no more of it.", "Paid in full. I'll not hold it against you.", "Well. That squares us."];

    public string[] PartPaid { get; set; } =
        ["It's a start. It's not enough.", "Coin won't buy all of it back. Not yet.", "Hmph. Keep paying, and we'll see."];

    public string[] Thanks { get; set; } =
        ["For me? Bless you!", "Why, thank you kindly!", "That's generous of you, truly.", "I'll not forget this."];

    public string[] Obey { get; set; } = ["As you command, my lord.", "Yes, my lord.", "As you wish. I'll go."];

    public string[] Defy { get; set; } =
        ["Your word means nothing to me!", "Lord or no, you'll not command me!", "Command someone else!"];
}

/// <summary>A kind of townsperson: who they are, where their errands take them, what they wear.</summary>
public sealed class TownsfolkType
{
    public string Id { get; set; }
    public string Title { get; set; }
    public string TitleMale { get; set; }
    public string TitleFemale { get; set; }
    public int Weight { get; set; } = 1;
    public double FemaleChance { get; set; } = 0.5;
    public string Reaction { get; set; }
    public bool AllowShove { get; set; }

    /// <summary>Place kinds (Routes' places) and how often an errand goes to one.</summary>
    public Dictionary<string, int> Places { get; set; }

    public string Card { get; set; }
    public string Rules { get; set; }
    public string[] Outfit { get; set; }
    public string[] OutfitFemale { get; set; }

    /// <summary>What they may carry, hidden in the pack until a fight (Director.ArmedChance of them).</summary>
    public string[] Weapons { get; set; }

    /// <summary>
    ///     Influence (Influence.cs): how much the trade tax touches them, 0 to 1 (a merchant's living, a beggar's
    ///     nothing), and the gold that is a fair gift to them, which raises their regard by 10 (a beggar's 10 gp, a
    ///     noble's 200).
    /// </summary>
    public double TaxStake { get; set; } = 0.5;

    public int Wealth { get; set; } = 50;
    public string[] Attacked { get; set; }
    public string[] Fillers { get; set; }
    public string[] GiveUp { get; set; }
    public string[] Busy { get; set; }
    public string[] Fallback { get; set; }
    public Dictionary<string, string[]> Router { get; set; }
}
