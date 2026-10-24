using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;
using Server.Mobiles;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     The crowd's record for the tuning (tuning/PLAN.md 3): with the Director's CrowdLog on, one JSON line per
///     decision and a snapshot each second, to Logs/gtuo-crowd-YYYYMMDD.jsonl. Numbers, kinds and serials only:
///     never what anyone said (PLAN.md 9). Buffered and written once a second (open, append, close).
/// </summary>
public static partial class Walkers
{
    private static readonly StringBuilder _crowdLog = new();
    private static readonly Dictionary<string, object> _ev = [];

    private static string CrowdLogPath =>
        Path.Combine(Core.BaseDirectory, "Logs", $"gtuo-crowd-{DateTime.UtcNow:yyyyMMdd}.jsonl");

    private static long UnixMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    /// <summary>A decision: <paramref name="kind" /> by <paramref name="npc" />, about <paramref name="who" />.</summary>
    public static void CrowdEvent(
        string kind, Mobile npc, Mobile who = null, string why = null, double? odds = null, double? roll = null
    )
    {
        if (!D.CrowdLog || npc == null)
        {
            return;
        }

        _ev.Clear();
        _ev["t"] = UnixMs;
        _ev["k"] = "ev";
        _ev["e"] = kind;
        _ev["n"] = npc.Serial.Value;
        _ev["x"] = npc.X;
        _ev["y"] = npc.Y;

        if (_byNpc.TryGetValue(npc, out var w))
        {
            _ev["ty"] = w.Type.Id;
        }

        if (who != null)
        {
            _ev["w"] = who.Serial.Value;
            _ev["wp"] = who.Player;
            _ev["d"] = Math.Round(npc.GetDistanceToSqrt(who), 1);
        }

        if (why != null)
        {
            _ev["why"] = why;
        }

        if (odds is { } o)
        {
            _ev["p"] = Math.Round(o, 3);
        }

        if (roll is { } r)
        {
            _ev["r"] = Math.Round(r, 3);
        }

        _crowdLog.Append(JsonSerializer.Serialize(_ev)).Append('\n');
    }

    // Once a second, with the Director: each player's street, the town's totals, then the buffer to disk.
    private static void CrowdSnapshot()
    {
        if (!D.CrowdLog)
        {
            _crowdLog.Clear();
            return;
        }

        var t = UnixMs;
        var seers = new List<Mobile>();

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Map == Map.Felucca && Routes.Bounds.Contains(pm.Location))
            {
                seers.Add(pm);
            }
        }

        bool Seen(Point3D at)
        {
            foreach (var p in seers)
            {
                if (p.Alive && Utility.InRange(p.Location, at, 18))
                {
                    return true;
                }
            }

            return false;
        }

        var fighting = new List<(Mobile Npc, Mobile Target)>();
        var fleeing = new List<Mobile>();
        var riled = new List<Mobile>();
        Tempers.Census(fighting, fleeing, riled);

        foreach (var pm in seers)
        {
            int view = 0, viewPeople = 0, onP = 0, near = 0, other = 0, flee = 0, ril = 0;

            foreach (var w in _walkers)
            {
                if (w.Npc.Alive && w.Npc.InRange(pm, 18))
                {
                    view++;
                    viewPeople += w.Person != null && _personStates.TryGetValue(w.Person.Id, out var ps) && ps.Grudges?.Exists(g => g.Serial == pm.Serial.Value) == true ? 1 : 0;
                }
            }

            foreach (var (npc, target) in fighting)
            {
                onP += target == pm ? 1 : 0;

                if (npc.InRange(pm, 18))
                {
                    near++;
                    other += target != pm && !(target?.Player ?? false) ? 1 : 0;
                }
            }

            foreach (var m in fleeing)
            {
                flee += m.InRange(pm, 18) ? 1 : 0;
            }

            foreach (var m in riled)
            {
                ril += m.InRange(pm, 18) ? 1 : 0;
            }

            _crowdLog.Append(
                JsonSerializer.Serialize(
                    new Dictionary<string, object>
                    {
                        ["t"] = t, ["k"] = "snap", ["s"] = pm.Serial.Value, ["name"] = pm.Name, ["x"] = pm.X, ["y"] = pm.Y,
                        ["alive"] = pm.Alive, ["hp"] = pm.Hits, ["hpMax"] = pm.HitsMax, ["stam"] = pm.Stam,
                        ["stamMax"] = pm.StamMax, ["mounted"] = pm.Mount != null, ["crim"] = pm.Criminal, ["kills"] = pm.Kills,
                        ["view"] = view, ["holders"] = viewPeople, ["onP"] = onP, ["fightNear"] = near, ["fightOther"] = other,
                        ["flee"] = flee, ["riled"] = ril,
                        ["held"] = _grudgeHolders.TryGetValue(pm.Serial.Value, out var h) ? h.Count : 0,
                        ["heat"] = HeatLevel(pm)
                    }
                )
            ).Append('\n');
        }

        int unseen = 0, fightsUnseen = 0;

        foreach (var (npc, _) in fighting)
        {
            unseen += Seen(npc.Location) ? 0 : 1;
        }

        foreach (var f in _fights)
        {
            fightsUnseen += Seen(f.Center) ? 0 : 1;
        }

        _crowdLog.Append(
            JsonSerializer.Serialize(
                new Dictionary<string, object>
                {
                    ["t"] = t, ["k"] = "town", ["walkers"] = _walkers.Count, ["fighting"] = fighting.Count,
                    ["fightingUnseen"] = unseen, ["fights"] = _fights.Count, ["fightsUnseen"] = fightsUnseen,
                    ["fleeing"] = fleeing.Count, ["people"] = _people.Count - _dead.Count, ["held"] = _grudgeHolders.Count
                }
            )
        ).Append('\n');

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(CrowdLogPath)!);
            File.AppendAllText(CrowdLogPath, _crowdLog.ToString());
        }
        catch (IOException)
        {
            // The tuning's record, not the game's: a missed second is no harm.
        }

        _crowdLog.Clear();
    }
}
