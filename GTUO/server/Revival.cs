using System;
using System.Collections.Generic;
using Server.Mobiles;

namespace Server.Gtuo;

/// <summary>
///     Persistent townsfolk come back (Captain, 2026-10-18: "like players, special quest NPCs like Mirabel are
///     presumed to travel to a healer as ghost and resurrect then return, but we don't need them to actually do
///     that, just respawn her after 10 minutes"). Their look (body, skin, hair, what they wear) and home are
///     kept while they live; killed (a corpse left: staff removing one leaves none, and it stays gone), they
///     appear at home again RespawnMinutes later, the same persona and memories on a new body.
/// </summary>
public static partial class Talkers
{
    public sealed class Look
    {
        public string Type { get; set; }
        public string Name { get; set; }
        public string Title { get; set; }
        public int Body { get; set; }
        public int Hue { get; set; }
        public bool Female { get; set; }
        public int HairId { get; set; }
        public int HairHue { get; set; }
        public int FacialHairId { get; set; }
        public int FacialHairHue { get; set; }
        public int SpeechHue { get; set; }
        public bool CantWalk { get; set; }
        public int HomeX { get; set; }
        public int HomeY { get; set; }
        public int HomeZ { get; set; }
        public string Map { get; set; }
        public List<Worn> Worn { get; set; } = [];

        public static Look Of(Mobile m)
        {
            var home = m is BaseCreature { Home: var h } && h != Point3D.Zero ? h : m.Location;
            var look = new Look
            {
                Type = m.GetType().Name, Name = m.Name, Title = m.Title, Body = m.Body, Hue = m.Hue, Female = m.Female,
                HairId = m.HairItemID, HairHue = m.HairHue, FacialHairId = m.FacialHairItemID, FacialHairHue = m.FacialHairHue,
                SpeechHue = m.SpeechHue, CantWalk = m.CantWalk, HomeX = home.X, HomeY = home.Y, HomeZ = home.Z,
                Map = (m.Map ?? Server.Map.Felucca).Name
            };

            foreach (var item in m.Items)
            {
                if (item.Layer is not (Layer.Backpack or Layer.Hair or Layer.FacialHair or Layer.Mount or Layer.Bank))
                {
                    look.Worn.Add(new Worn { Type = item.GetType().Name, Hue = item.Hue });
                }
            }

            return look;
        }
    }

    public sealed class Worn
    {
        public string Type { get; set; }
        public int Hue { get; set; }
    }

    /// <summary>A persistent townsperson by name, alive now; null if none (the revival self-test).</summary>
    public static Mobile FindPersistent(string name)
    {
        foreach (var t in _talkers.Values)
        {
            if (!t.Transient && !t.Npc.Deleted && t.Npc.Alive && string.Equals(t.Npc.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return t.Npc;
            }
        }

        return null;
    }

    private static long _nextRevival;

    // Every 30 s (from Run): looks kept fresh, and those whose time has come brought back.
    private static void Revivals(long now)
    {
        if (now - _nextRevival < 0)
        {
            return;
        }

        _nextRevival = now + 30000;

        foreach (var t in _talkers.Values)
        {
            if (!t.Transient && !t.Npc.Deleted && t.Npc.Alive && t.Npc.Map != null && t.Npc.Map != Map.Internal)
            {
                t.Look = Look.Of(t.Npc);
            }
        }

        List<Attachment> due = null;

        foreach (var a in _dormant.Values)
        {
            if (a.DiedAt is { } died && a.Look != null && DateTime.UtcNow - died >= TimeSpan.FromMinutes(S.RespawnMinutes))
            {
                (due ??= []).Add(a);
            }
        }

        foreach (var a in due ?? [])
        {
            Revive(a);
        }
    }

    private static void Revive(Attachment a)
    {
        var look = a.Look;
        var map = Server.Map.Parse(look.Map) ?? Map.Felucca;

        if (AssemblyHandler.FindTypeByName(look.Type) is not { } type || !typeof(Mobile).IsAssignableFrom(type) ||
            type.CreateInstance<Mobile>() is not { } npc)
        {
            logger.Warning("GTUO: {Name} can't come back: no mobile type {Type}", look.Name, look.Type);
            a.DiedAt = null;
            return;
        }

        foreach (var item in npc.Items.ToArray())
        {
            if (item.Layer != Layer.Backpack)
            {
                item.Delete();
            }
        }

        npc.Name = look.Name;
        npc.Title = look.Title;
        npc.Body = look.Body;
        npc.Hue = look.Hue;
        npc.Female = look.Female;
        npc.HairItemID = look.HairId;
        npc.HairHue = look.HairHue;
        npc.FacialHairItemID = look.FacialHairId;
        npc.FacialHairHue = look.FacialHairHue;
        npc.SpeechHue = look.SpeechHue;
        npc.CantWalk = look.CantWalk;

        foreach (var w in look.Worn)
        {
            if (AssemblyHandler.FindTypeByName(w.Type) is { } t && typeof(Item).IsAssignableFrom(t) && t.CreateInstance<Item>() is { } item)
            {
                item.Hue = w.Hue;

                if (!npc.EquipItem(item))
                {
                    item.Delete();
                }
            }
        }

        var home = new Point3D(look.HomeX, look.HomeY, look.HomeZ);

        if (npc is BaseCreature bc)
        {
            bc.Home = home;
            bc.RangeHome = 3;
        }

        npc.MoveToWorld(home, map);
        _dormant.Remove(a.Serial);

        if (!Attach(npc, a.Persona))
        {
            logger.Warning("GTUO: {Name} came back without a persona ({Persona} unknown)", look.Name, a.Persona);
            return;
        }

        var t2 = _talkers[npc];
        t2.Memories.AddRange(a.Memories ?? []);
        t2.Look = look;
        t2.Formerly = [..a.Formerly ?? [], a.Serial];
        SaveAttachments();
        logger.Information("GTUO: {Name} is back at {Home}, {Minutes} minutes after dying", look.Name, home, S.RespawnMinutes);
    }
}
