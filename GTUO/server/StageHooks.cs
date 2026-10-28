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
