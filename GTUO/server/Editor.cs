using System;
using System.Collections.Generic;
using System.Linq;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     The Chronicle's editor (Captain, 2026-10-27: "riot near bank, 12 dead ... if that ability to group events into
///     headlines is generalized, like the job of an editor ... fold clusters of events by proximity and blast radius and
///     duration, detecting such clusters and naming them just like 'riot near bank' or 'string of murders near the
///     river'"). An event written to the Chronicle joins a story already running when it is of the same kind and
///     fits it: by place for deaths in the street (within EditorPlaceTiles of the story's centre and EditorPlaceMinutes
///     of its last event), by culprit for what a player does (the same player within EditorCulpritMinutes, anywhere in
///     town). The story's headline is written again from all it holds: its count, its names, its centre and spread
///     ("near the bank", "around the docks", "across Britain"), its span of time. Deterministic, like every entry.
/// </summary>
public static partial class Walkers
{
    private static bool ByCulprit(string kind) => kind is "murder" or "horror" or "beast" or "prank" or "tax";

    private static bool Foldable(string kind) => kind is "murder" or "killed" or "death" or "horror" or "beast" or "prank" or "tax";

    // The story this event belongs to, if one is running.
    private static ChronicleEntry StoryFor(string kind, Mobile about, Point3D? at)
    {
        if (!D.EditorEnabled || !Foldable(kind))
        {
            return null;
        }

        var now = Core.Now;
        var culprit = about is PlayerMobile ? about.Serial.Value : 0u;
        ChronicleEntry best = null;

        foreach (var e in Entries())
        {
            if (e.Kind != kind || e.Hushed)
            {
                continue;
            }

            if (ByCulprit(kind))
            {
                if (culprit != 0 && e.Player == culprit && now - e.Last <= TimeSpan.FromMinutes(D.EditorCulpritMinutes) &&
                    (best == null || e.Last > best.Last))
                {
                    best = e;
                }

                continue;
            }

            if (at is not { } p || e.Members is not { Count: > 0 } || now - e.Last > TimeSpan.FromMinutes(D.EditorPlaceMinutes))
            {
                continue;
            }

            var (cx, cy, _) = Spread(e);

            if (Math.Max(Math.Abs(cx - p.X), Math.Abs(cy - p.Y)) <= D.EditorPlaceTiles && (best == null || e.Last > best.Last))
            {
                best = e;
            }
        }

        return best;
    }

    // The story's centre and how far it reaches from it (its blast radius), in tiles.
    private static (int X, int Y, int Radius) Spread(ChronicleEntry e)
    {
        var ms = e.Members.Where(m => m.X != 0 || m.Y != 0).ToList();

        if (ms.Count == 0)
        {
            return (0, 0, 0);
        }

        var cx = (int)Math.Round(ms.Average(m => m.X));
        var cy = (int)Math.Round(ms.Average(m => m.Y));
        return (cx, cy, ms.Max(m => Math.Max(Math.Abs(m.X - cx), Math.Abs(m.Y - cy))));
    }

    // Where a story happened, as the town would say it: at a place, near it, around it, or across the town.
    private static string StoryPlace(ChronicleEntry e)
    {
        var (cx, cy, r) = Spread(e);

        if (cx == 0 && cy == 0)
        {
            return "";
        }

        if (r > D.EditorAcrossTiles)
        {
            return " across Britain";
        }

        var near = PlaceNear(new Point3D(cx, cy, 0), Math.Max(8, r + 6));
        return near == null ? "" : r > 12 && near.StartsWith("near ", StringComparison.Ordinal) ? " around " + near[5..] : " " + near;
    }

    // "an afternoon", "an hour": how long the story ran, if long enough to say.
    private static string StorySpan(ChronicleEntry e)
    {
        var span = e.Last - e.When;
        return span.TotalHours >= 4 ? " over a few days" : span.TotalHours >= 1.5 ? " over a day" : span.TotalMinutes >= 30 ? " in an afternoon" : "";
    }

    private static string MemberNames(List<ChronicleMember> ms, int show = 4)
    {
        var names = ms.Select(m => m.Name).Where(n => !string.IsNullOrEmpty(n)).Distinct().ToList();

        if (names.Count == 0)
        {
            return "";
        }

        if (names.Count > show)
        {
            return $"{string.Join(", ", names.Take(show - 1))} and {names.Count - (show - 1)} others";
        }

        return names.Count == 1 ? names[0] : $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}";
    }

    // The headline of a story of more than one event; a single event keeps the line written for it.
    private static string Headline(ChronicleEntry e)
    {
        var n = e.Members.Count;
        var place = StoryPlace(e);
        var span = StorySpan(e);
        var who = e.Culprit;
        var names = MemberNames(e.Members);

        return e.Kind switch
        {
            "killed" when n >= 3 => $"A riot{place}{span}: {n} dead, {names}.",
            "killed" => $"{names} were killed in a brawl{place}.",
            "death" when n >= 3 => $"A battle{place}{span}: {names} struck down.",
            "death" => $"{names} were struck down{place}.",
            "murder" when n >= 3 => $"A string of murders{place}{span}: {who} has killed {names}.",
            "murder" => $"{who} murdered {names}{place}.",
            "horror" => $"{who} has summoned {(n >= 3 ? "one monster after another" : "monsters")} in the street{place}{span}, {n} times now: {names}.",
            "beast" => $"{who} set {e.Detail ?? "beasts"} on {names}{place}{span}, {n} times now.",
            "prank" when n >= 3 => $"That loon {who} keeps setting {e.Detail ?? "beasts"} on folk{place}: {names}.",
            "prank" => $"{who} set {e.Detail ?? "a beast"} on {names}{place}.",
            "tax" => $"{who} has changed the tax {n} times{span}; it now stands at {e.Members[^1].Name}.",
            _ => e.Text
        };
    }

    // An event added to its story: members, witnesses, weight and regard grow with it, and the headline is written again.
    private static void Fold(ChronicleEntry story, ChronicleMember member, List<string> witnesses, int weight, int regard)
    {
        story.Members.Add(member);
        story.Last = member.When;

        foreach (var id in witnesses)
        {
            if (!story.Witnesses.Contains(id))
            {
                story.Witnesses.Add(id);
            }

            (StateOf(id).Looked ??= [])[story.Id] = DateTime.MaxValue;
        }

        story.Weight = Math.Max(story.Weight, story.Members.Count >= 3 ? 2 : weight);
        story.Regard = Math.Clamp(story.Regard + regard, -D.EditorRegardCap, D.EditorRegardCap);
        story.Text = Headline(story);
        _chronicleDirty = true;
        logger.Information("GTUO: chronicle editor: {Count} in the story now: {Text}", story.Members.Count, story.Text);
    }
}

/// <summary>One event in a Chronicle story (Editor.cs): whom it named, when, where.</summary>
public sealed class ChronicleMember
{
    public string Name { get; set; }
    public DateTime When { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
}
