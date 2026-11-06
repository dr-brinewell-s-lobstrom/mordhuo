using System;
using System.Collections.Generic;
using Server.Network;

namespace Server.Gtuo;

/// <summary>
///     Quiet around named players (DirectorSettings.HushTiles and HushNames). Made for filming the trailer
///     (stagecraft/mordhuo-trailer/BOTPLAN.md; Captain, 2026-10-20: "creating space for the performers throughout the
///     performance by keeping the NPCs at bay"): overhead text from townsfolk crowds the performers' own.
///     A townsperson within HushTiles of an online player named in HushNames says nothing, and nothing
///     those players say is taken as talk (Captain's take, 2026-10-20: "Watch the blade." was answered
///     by a passer-by, in frame). A scene that wants a live answer runs with HushTiles 0. And walkers keep
///     ClearTiles away from them: a step into that ring is refused like a step into someone, so the
///     walker waits, goes round or turns to another errand, as it would for any crowd. Both off while 0,
///     as shipped.
/// </summary>
internal static class Hush
{
    private static string _parsedFrom;
    private static HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether this townsperson keeps quiet now.</summary>
    public static bool Silenced(Mobile npc)
    {
        var d = Walkers.Config.Director;

        if (d.HushTiles <= 0 || !Names(d) || npc?.Map == null)
        {
            return false;
        }

        var range = (int)Math.Ceiling(d.HushTiles);

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is { Deleted: false } m && m.Map == npc.Map && _names.Contains(m.Name ?? "") &&
                npc.InRange(m.Location, range))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether what this player says is ignored by the townsfolk: one of the hushed (HushTiles on).</summary>
    public static bool Ignores(Mobile speaker)
    {
        var d = Walkers.Config.Director;

        return d.HushTiles > 0 && Names(d) && _names.Contains(speaker?.Name ?? "");
    }

    /// <summary>Whether a walker's step this way would take it into a named player's ring (ClearTiles).</summary>
    public static bool KeepsOut(Mobile npc, Direction dir)
    {
        var d = Walkers.Config.Director;

        if (d.ClearTiles <= 0 || !Names(d) || npc?.Map == null)
        {
            return false;
        }

        int nx = npc.X, ny = npc.Y;
        Movement.Movement.Offset(dir, ref nx, ref ny);
        var clear = d.ClearTiles;
        var near = (int)Math.Ceiling(clear) + 2;

        foreach (var ns in NetState.Instances)
        {
            if (ns.Mobile is not { Deleted: false } m || m.Map != npc.Map || !_names.Contains(m.Name ?? "") ||
                !npc.InRange(m.Location, near))
            {
                continue;
            }

            double ax = nx - m.X, ay = ny - m.Y, bx = npc.X - m.X, by = npc.Y - m.Y;
            var next = Math.Sqrt(ax * ax + ay * ay);

            // Into the ring, or deeper in it: refused. Out of it (a walker already inside): allowed.
            if (next <= clear && next < Math.Sqrt(bx * bx + by * by))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Names(DirectorSettings d)
    {
        if (string.IsNullOrWhiteSpace(d.HushNames))
        {
            return false;
        }

        if (!ReferenceEquals(_parsedFrom, d.HushNames))
        {
            _names = new HashSet<string>(
                d.HushNames.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase
            );
            _parsedFrom = d.HushNames;
        }

        return true;
    }
}
