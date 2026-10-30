using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     Hooks for the stage's evaluation takes (tuning/evaluate.py, 2026-10-28), called only by the local shard's Stage.dll
///     through its "gtuo" op, by reflection: Walkers.Stage&lt;call&gt;(op). Nothing in the game calls them. They do what a
///     long wait would: save the town's state now, bring a particular person back out (a witness, one who only heard
///     the news, a stranger) to test a re-encounter, send one home, and tell a player's wanted state.
/// </summary>
public static partial class Walkers
{
    /// <summary>{}: what those out remember, kept, and the people and the Chronicle saved now.</summary>
    public static JsonNode StageSave(JsonObject op)
    {
        foreach (var w in _walkers)
        {
            KeepMemories(w);
        }

        SavePeople();
        SaveChronicle();
        return new JsonObject { ["people"] = _personStates.Count, ["chronicle"] = Entries().Count };
    }

    /// <summary>
    ///     {"kind": "witness" | "heard" | "stranger" | "any" | "newcomer", "nearSerial" (the culprit, a performer), "dx"}:
    ///     one of the people, alive and not riled, who saw the culprit murder (holds it), who only heard of it in the
    ///     news, who knows nothing of them, who holds nothing against them, or one made now, brought out (or moved, if out already) dx tiles east of the culprit. "type": of that type only.
    /// </summary>
    public static JsonNode StageRecall(JsonObject op)
    {
        var culprit = World.FindMobile((Serial)(uint)op["nearSerial"]!) as PlayerMobile ?? throw new Exception("no performer");
        var kind = (string)op["kind"] ?? "stranger";
        var serial = culprit.Serial.Value;
        var dx = (int?)op["dx"] ?? 3;
        var type = (string)op["type"];
        Person pick = null;

        foreach (var p in _people.Values)
        {
            if (_dead.Contains(p.Id) || type != null && p.Type != type || !_personStates.TryGetValue(p.Id, out var s) && kind != "stranger")
            {
                continue;
            }

            s ??= StateOf(p.Id);
            var grudge = s.Grudges?.Find(g => g.Serial == serial);
            var heard = s.News?.Exists(id => _chronicle?.Find(e => e.Id == id) is { Kind: "murder" } entry && entry.Player == serial) == true;
            var regard = s.Regard != null && s.Regard.TryGetValue(serial, out var r) ? r : 0;

            var fits = kind switch
            {
                "witness" => grudge is { Murders: > 0 },
                "heard" => grudge == null && heard,
                "any" => grudge == null,
                "newcomer" => false,
                _ => grudge == null && regard == 0 && s.News?.Exists(id => _chronicle?.Find(e => e.Id == id)?.Player == serial) != true
            };

            // One out already is fine, if not in a fight or fleeing: moved to the culprit.
            if (fits && (!_out.Contains(p.Id) || _walkers.Find(x => x.Person == p) is { } o && !Tempers.Engaged(o.Npc) && !Talkers.Fleeing(o.Npc)))
            {
                pick = p;
                break;
            }
        }

        // A newcomer: one of the type made now, who has been nowhere and heard nothing yet.
        if (kind == "newcomer")
        {
            var t = type != null ? Config.Types.Find(x => x.Id == type) : Config.Types.Find(x => x.Id == "gossip") ?? Config.Types[0];
            pick = t != null ? Newcomer(t) : null;
        }

        if (pick == null)
        {
            throw new Exception($"nobody fits '{kind}' for {culprit.Name}");
        }

        var walker = _walkers.Find(x => x.Person == pick);

        if (walker == null)
        {
            _forcedPerson = pick;
            walker = Spawn(culprit, Core.TickCount);
            _forcedPerson = null;
        }

        if (walker == null)
        {
            throw new Exception($"{pick.Name} could not be brought out");
        }

        var spot = new Point3D(culprit.X + dx, culprit.Y, culprit.Map.GetAverageZ(culprit.X + dx, culprit.Y));
        walker.Npc.MoveToWorld(spot, culprit.Map);
        walker.NextRecognize = 0;
        Trace.Note(walker.Npc, culprit, "stage", $"brought out by the stage as a {kind} ({pick.Id})", journal: false);
        return new JsonObject { ["serial"] = walker.Npc.Serial.Value, ["name"] = walker.Npc.Name, ["id"] = pick.Id };
    }

    /// <summary>{}: every walker sent home, what each remembers kept: a quiet street for the next take.</summary>
    public static JsonNode StageClear(JsonObject op)
    {
        var n = _walkers.Count;

        while (_walkers.Count > 0)
        {
            Retire(_walkers[^1]);
        }

        return new JsonObject { ["retired"] = n };
    }

    /// <summary>{"serial"}: that walker sent home, what it remembers kept.</summary>
    public static JsonNode StageHome(JsonObject op)
    {
        var npc = World.FindMobile((Serial)(uint)op["serial"]!);

        if (npc == null || !_byNpc.TryGetValue(npc, out var w))
        {
            throw new Exception("not a walker");
        }

        var id = w.Person?.Id;
        Retire(w);
        return new JsonObject { ["id"] = id };
    }

    /// <summary>{"serial"}: which of the people a walker is.</summary>
    public static JsonNode StagePerson(JsonObject op)
    {
        var npc = World.FindMobile((Serial)(uint)op["serial"]!);
        return npc != null && _byNpc.TryGetValue(npc, out var w)
            ? new JsonObject { ["id"] = w.Person?.Id, ["name"] = npc.Name }
            : throw new Exception("not a walker");
    }

    /// <summary>
    ///     {"entries": [{"kind", "text", "weight", "regard", "about"}], "hear", "ago", "nearSerial"}: a town that already
    ///     knows, for the observation takes (tuning/observe.py). Each entry is written into the Chronicle as proclaimed news
    ///     dated "ago" minutes back, about the performer when "about" is true; then each of the people, alive, out or not,
    ///     takes each in at once at the chance "hear" (0 to 1), as from the news, its regard and all.
    /// </summary>
    public static JsonNode StageChronicle(JsonObject op)
    {
        var pm = op["nearSerial"] != null ? World.FindMobile((Serial)(uint)op["nearSerial"]!) as PlayerMobile : null;
        var hear = Math.Clamp((double?)op["hear"] ?? 0, 0, 1);
        var when = Core.Now - TimeSpan.FromMinutes((double?)op["ago"] ?? 0);
        var made = new List<ChronicleEntry>();

        foreach (var node in op["entries"]?.AsArray() ?? [])
        {
            var o = node!.AsObject();
            var about = (bool?)o["about"] == true ? pm : null;
            var e = new ChronicleEntry
            {
                Id = $"{Core.Now:yyyyMMddHHmmss}-{++_chronicleSeq}", When = when, Last = when, Kind = (string)o["kind"] ?? "news",
                Text = (string)o["text"], Player = about?.Serial.Value ?? 0, Weight = (int?)o["weight"] ?? 1,
                Regard = (int?)o["regard"] ?? 0, Public = true, Witnesses = [], Members = [new ChronicleMember { When = when }],
                Culprit = about?.Name
            };
            Entries().Add(e);
            _chronicleIds.Add(e.Id);
            made.Add(e);
        }

        _chronicleDirty = true;
        int people = 0, heard = 0;

        foreach (var p in _people.Values)
        {
            if (_dead.Contains(p.Id) || hear <= 0)
            {
                continue;
            }

            people++;

            foreach (var e in made)
            {
                if (Utility.RandomDouble() >= hear)
                {
                    continue;
                }

                var s = StateOf(p.Id);
                (s.News ??= []).Add(e.Id);
                (s.Looked ??= [])[e.Id] = Core.Now;
                heard++;

                if (e.Regard != 0 && pm != null && e.Player == pm.Serial.Value)
                {
                    AdjustRegard(p.Id, pm, e.Regard);
                }
            }
        }

        _peopleDirty = true;
        var ids = new JsonArray();
        made.ForEach(e => ids.Add(e.Id));
        return new JsonObject { ["entries"] = ids, ["people"] = people, ["heard"] = heard };
    }

    /// <summary>{}: the Chronicle emptied, for a take that starts from a town with no news (what people heard goes with it).</summary>
    public static JsonNode StageChronicleClear(JsonObject op)
    {
        var n = Entries().Count;
        Entries().Clear();
        _chronicleIds.Clear();
        _chronicleDirty = true;

        foreach (var s in _personStates.Values)
        {
            s.News = null;
            s.Looked = null;
        }

        _peopleDirty = true;
        return new JsonObject { ["removed"] = n };
    }

    /// <summary>
    ///     {"nearSerial"}: what the town thinks of the performer now. Townsfolk out: each one's regard as it acts on them
    ///     (RegardOf: the tax grievance and any grudge's cap counted), in bands, and how many would stay out of a fight
    ///     against them (Friendly). The people's pool: the regard each holds, the tax not counted. And how many have heard
    ///     anything about them in the Chronicle.
    /// </summary>
    public static JsonNode StageSurvey(JsonObject op)
    {
        var pm = World.FindMobile((Serial)(uint)op["nearSerial"]!) as PlayerMobile ?? throw new Exception("no performer");
        var serial = pm.Serial.Value;
        int[] bands = new int[5];                                          // despise, ill, neutral, well, highly
        int outCount = 0, friendly = 0, sum = 0;

        foreach (var w in _walkers)
        {
            if (w.Person == null || !w.Npc.Alive)
            {
                continue;
            }

            var r = RegardOf(w.Npc, pm);
            outCount++;
            sum += r;
            friendly += Friendly(w.Npc, pm) ? 1 : 0;
            bands[r <= -50 ? 0 : r <= -15 ? 1 : r < 15 ? 2 : r < 50 ? 3 : 4]++;
        }

        int pool = 0, held = 0, poolSum = 0, heardOf = 0, heardAny = 0;

        foreach (var p in _people.Values)
        {
            if (_dead.Contains(p.Id))
            {
                continue;
            }

            pool++;

            if (!_personStates.TryGetValue(p.Id, out var s))
            {
                continue;
            }

            if (s.Regard != null && s.Regard.TryGetValue(serial, out var r))
            {
                held++;
                poolSum += r;
            }

            if (s.News is { Count: > 0 })
            {
                heardAny++;

                if (s.News.Exists(id => _chronicle?.Find(e => e.Id == id)?.Player == serial))
                {
                    heardOf++;
                }
            }
        }

        var b = new JsonArray();
        Array.ForEach(bands, x => b.Add(x));
        return new JsonObject
        {
            ["out"] = outCount, ["outMean"] = outCount > 0 ? Math.Round(sum / (double)outCount, 1) : 0, ["bands"] = b,
            ["friendly"] = friendly, ["pool"] = pool, ["poolHolding"] = held,
            ["poolMean"] = held > 0 ? Math.Round(poolSum / (double)held, 1) : 0, ["heardOf"] = heardOf, ["heardAny"] = heardAny,
            ["entries"] = Entries().Count
        };
    }

    /// <summary>{"nearSerial"}: the performer's wanted state, as the town holds it.</summary>
    public static JsonNode StagePlayer(JsonObject op)
    {
        var pm = World.FindMobile((Serial)(uint)op["nearSerial"]!) as PlayerMobile ?? throw new Exception("no performer");
        var holders = _grudgeHolders.TryGetValue(pm.Serial.Value, out var h) ? h.Count : 0;
        return new JsonObject
        {
            ["kills"] = pm.Kills, ["criminal"] = pm.Criminal, ["heat"] = HeatLevel(pm),
            ["murders"] = _heat.TryGetValue(pm, out var hs) ? hs.Murders : 0, ["grudgeHolders"] = holders
        };
    }
}
