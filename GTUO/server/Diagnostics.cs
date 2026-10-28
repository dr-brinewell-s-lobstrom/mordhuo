using System.Collections.Generic;
using Server.Commands;
using Server.Misc;
using Server.Mobiles;
using Server.Spells.Seventh;
using Server.Targeting;

namespace Server.Gtuo;

/// <summary>Staff diagnostics for the living town.</summary>
public static class Diagnostics
{
    public static void Initialize()
    {
        CommandSystem.Register("GtuoWhy", AccessLevel.GameMaster, OnWhy);

        // A one-shot check, run when its trigger file is present at startup: two meek townsfolk, one
        // striking the other (the bystander hit that once overflowed the stack and killed the shard).
        var trigger = System.IO.Path.Combine(GtuoSettings.ConfigDirectory, "selftest-brawl");

        if (System.IO.File.Exists(trigger))
        {
            System.IO.File.Delete(trigger);
            Timer.StartTimer(System.TimeSpan.FromSeconds(3), SelfTestBrawl);
        }

        Timer.StartTimer(System.TimeSpan.FromSeconds(2), System.TimeSpan.FromSeconds(2), () => Talkers.Safe(Spread, "spread"));

        // A one-shot check that a riled townsperson really fights (Tempers.cs): one enlisted against another
        // 6 tiles off has hurt it within 8 s (it may have stepped back since: the AI backs off at times). It
        // needs a player near: with nobody near its sector a creature's AI sleeps.
        var temper = System.IO.Path.Combine(GtuoSettings.ConfigDirectory, "selftest-temper");

        if (System.IO.File.Exists(temper))
        {
            System.IO.File.Delete(temper);
            Timer.StartTimer(System.TimeSpan.FromSeconds(5), SelfTestTemper);
        }
    }

    // The walker nearest a load-test player is asked to lead it to a place, then asked again 5 s later, as a
    // player saying "lead on" mid-way would (Odelia, 2026-10-19): the second must carry the same lead on, not
    // turn into following. Each step is in the trace ([GtuoTrace on the walker or the bot).
    private static void SelfTestLead(string tag)
    {
        var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));
        PlayerMobile bot = null;

        foreach (var ns in Server.Network.NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Name?.StartsWith("Bot ") == true)
            {
                bot = pm;
                break;
            }
        }

        Mobile guide = null;

        if (bot != null)
        {
            foreach (var m in bot.Map.GetMobilesInRange(bot.Location, 16))
            {
                if (Walkers.IsWalker(m) && m.Alive && !Tempers.Engaged(m) &&
                    (guide == null || m.GetDistanceToSqrt(bot) < guide.GetDistanceToSqrt(bot)))
                {
                    guide = m;
                }
            }
        }

        if (guide == null)
        {
            log.Information("GTUO: selftest lead: no load-test player with a walker near");
            return;
        }

        var first = Walkers.Lead(guide, bot, tag, out var why);
        log.Information("GTUO: selftest lead: {Guide} asked to lead {Bot} to {Tag}: {Result}", guide.Name, bot.Name, tag, first ? "leading" : why);

        Timer.DelayCall(
            System.TimeSpan.FromSeconds(5), () =>
            {
                var again = Walkers.Lead(guide, bot, tag, out var why2);
                var leading = Walkers.IsLeading(guide, bot, out var where);
                log.Information(
                    "GTUO: selftest lead {Result}: asked again, {Again}; leading {Leading} ({Where})",
                    first && again && leading ? "PASSED" : "FAILED", again ? "accepted" : why2, leading, where ?? "-"
                );
            }
        );
    }

    // Ten walkers nearest a load-test player ("Bot ...") set on it; after 10 s, how many still fight it,
    // how near they stand, and how often their warmode went off meanwhile (the flicker).
    private static void SelfTestMob()
    {
        var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));
        PlayerMobile bot = null;

        foreach (var ns in Server.Network.NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Name?.StartsWith("Bot ") == true)
            {
                bot = pm;
                break;
            }
        }

        if (bot == null)
        {
            log.Information("GTUO: selftest mob: no load-test player on");
            return;
        }

        var near = new List<Mobile>();

        foreach (var m in bot.Map.GetMobilesInRange(bot.Location, 16))
        {
            if (Walkers.IsWalker(m) && m.Alive)
            {
                near.Add(m);
            }
        }

        near.Sort((a, b) => a.GetDistanceToSqrt(bot).CompareTo(b.GetDistanceToSqrt(bot)));
        var mob = near.GetRange(0, System.Math.Min(10, near.Count));
        var flickers = 0;
        var enlisted = 0;

        foreach (var m in mob)
        {
            enlisted += Tempers.Enlist(m, bot) ? 1 : 0;
        }

        var hits = bot.Hits;
        log.Information("GTUO: selftest mob: {N} of {Near} walkers near set on {Bot}", enlisted, near.Count, bot.Name);
        var warm = new Dictionary<Mobile, bool>();

        var watch = Timer.DelayCall(System.TimeSpan.FromMilliseconds(100), System.TimeSpan.FromMilliseconds(100), 100, () =>
        {
            foreach (var m in mob)
            {
                if (warm.TryGetValue(m, out var was) && was && !m.Warmode)
                {
                    flickers++;
                }

                warm[m] = m.Warmode;
            }
        });

        Timer.StartTimer(System.TimeSpan.FromSeconds(10), () =>
        {
            var fighting = 0;
            var close = 0;

            foreach (var m in mob)
            {
                fighting += Tempers.Engaged(m) && m.Combatant == bot && m is BaseCreature { AIObject.Action: ActionType.Combat } ? 1 : 0;
                close += m.InRange(bot, 2) ? 1 : 0;
            }

            foreach (var m in mob)
            {
                log.Information(
                    "GTUO: selftest mob: {Name} ({Weapon}) engaged {Engaged}, AI {Action}, combatant {Combatant}, {Distance:0.0} tiles, warmode {Warmode}, swing ready {Next}",
                    m.Name, (m.FindItemOnLayer(Layer.OneHanded) ?? m.FindItemOnLayer(Layer.TwoHanded))?.GetType().Name ?? "fists", Tempers.Engaged(m), (m as BaseCreature)?.AIObject?.Action.ToString() ?? "-", m.Combatant?.Name ?? "-",
                    m.GetDistanceToSqrt(bot), m.Warmode, m.NextCombatTime - Core.TickCount
                );
            }

            log.Information(
                "GTUO: selftest mob {Result}: {Fighting} of {N} fighting in combat, {Close} within 2 tiles, warmode off " +
                "{Flickers} times in 10 s, the bot {Hits}/{Was} hits",
                fighting >= mob.Count * 0.7 && flickers <= mob.Count ? "PASSED" : "FAILED", fighting, mob.Count, close,
                flickers, bot.Hits, hits
            );
        });
    }

    // One scrap between two walkers near a load-test player; how many townsfolk are fighting 10, 20 and 30 s on
    // (a scuffle should stay one, not become a riot).
    private static void SelfTestRiot()
    {
        var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));
        PlayerMobile bot = null;

        foreach (var ns in Server.Network.NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Name?.StartsWith("Bot ") == true)
            {
                bot = pm;
                break;
            }
        }

        var near = new List<Mobile>();

        if (bot != null)
        {
            foreach (var m in bot.Map.GetMobilesInRange(bot.Location, 10))
            {
                if (Walkers.IsWalker(m) && m.Alive)
                {
                    near.Add(m);
                }
            }
        }

        if (near.Count < 2)
        {
            log.Information("GTUO: selftest riot: no crowd near a load-test player");
            return;
        }

        Tempers.Enlist(near[0], near[1]);
        Tempers.Enlist(near[1], near[0]);
        log.Information("GTUO: selftest riot: {A} and {B} set on each other, {N} walkers within 10 tiles", near[0].Name, near[1].Name, near.Count);

        foreach (var s in (System.ReadOnlySpan<int>)[10, 20, 30])
        {
            var at = s;
            Timer.StartTimer(System.TimeSpan.FromSeconds(at), () =>
                log.Information("GTUO: selftest riot: {S} s on, {N} townsfolk fighting", at, Tempers.FightingCount()));
        }
    }

    private static void SelfTestTemper()
    {
        var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));
        var spot = new Point3D(1500, 1640, 0);
        var a = new Actor { Name = "Selftest Brawler" };
        var b = new Actor { Name = "Selftest Target" };
        a.MoveToWorld(new Point3D(spot.X, spot.Y, Map.Felucca.GetAverageZ(spot.X, spot.Y)), Map.Felucca);
        b.MoveToWorld(new Point3D(spot.X + 6, spot.Y, Map.Felucca.GetAverageZ(spot.X + 6, spot.Y)), Map.Felucca);
        b.CantWalk = true;
        var hold = new Persona { Id = "selftest-brawler", Name = "Selftest", Reaction = "hold", Attacked = ["Oi!"] };
        Talkers.AttachTransient(a, hold);
        Talkers.AttachTransient(b, new Persona { Id = "selftest-target", Name = "Selftest", Reaction = "meek", Attacked = ["Ow!"] });
        var hits = b.Hits;
        var enlisted = Tempers.Enlist(a, b);
        log.Information("GTUO: selftest temper: brawler enlisted {Enlisted}, 6 tiles off", enlisted);

        Timer.StartTimer(System.TimeSpan.FromSeconds(8), () =>
        {
            var distance = a.GetDistanceToSqrt(b);
            log.Information(
                "GTUO: selftest temper {Result}: brawler {Distance:0.0} tiles from the target, target {Hits}/{Was} hits, AI {Action}",
                b.Hits < hits ? "PASSED" : "FAILED", distance, b.Hits, hits,
                a.AIObject?.Action.ToString() ?? "none"
            );
            Talkers.Release(a);
            Talkers.Release(b);
            a.Delete();
            b.Delete();
        });
    }

    // The density study (GTUO.md 11d): load-test players ("Bot ...", not the camera's Bot Aaa) split into
    // groups at places on the route network far apart, each group drawing its own crowd. Triggered by
    // GTUO/spread.txt holding the number of groups; the file is deleted once done.
    private static void Spread()
    {
        // The temper self-test on demand: it wants a player near (an AI with nobody near its sector sleeps).
        var temper = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-temper.txt");

        if (System.IO.File.Exists(temper))
        {
            System.IO.File.Delete(temper);
            SelfTestTemper();
        }

        var riot = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-riot.txt");

        if (System.IO.File.Exists(riot))
        {
            System.IO.File.Delete(riot);
            SelfTestRiot();
        }

        // The revival self-test: GTUO/selftest-revive.txt names a persistent townsperson, who is killed.
        var revive = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-revive.txt");

        if (System.IO.File.Exists(revive))
        {
            var name = System.IO.File.ReadAllText(revive).Trim();
            System.IO.File.Delete(revive);
            var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));

            if (Talkers.FindPersistent(name) is { } victim)
            {
                log.Information("GTUO: selftest revive: killing {Name} at {At}", victim.Name, victim.Location);
                victim.Kill();
            }
            else
            {
                log.Information("GTUO: selftest revive: no persistent townsperson {Name}", name);
            }
        }

        var influence = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-influence.txt");

        if (System.IO.File.Exists(influence))
        {
            var who = System.IO.File.ReadAllText(influence);
            System.IO.File.Delete(influence);
            Walkers.SelfTestInfluence(who);
        }

        var grudge = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-grudge.txt");

        if (System.IO.File.Exists(grudge))
        {
            System.IO.File.Delete(grudge);
            Walkers.SelfTestGrudge();
        }

        var mob = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-mob.txt");

        if (System.IO.File.Exists(mob))
        {
            System.IO.File.Delete(mob);
            SelfTestMob();
        }

        // The lead self-test: GTUO/selftest-lead.txt holds a place tag (britain.bard_hall_1 if empty).
        var lead = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "selftest-lead.txt");

        if (System.IO.File.Exists(lead))
        {
            var tag = System.IO.File.ReadAllText(lead).Trim();
            System.IO.File.Delete(lead);
            SelfTestLead(tag.Length > 0 ? tag : "britain.bard_hall_1");
        }

        var path = System.IO.Path.Combine(Core.BaseDirectory, "GTUO", "spread.txt");

        if (!System.IO.File.Exists(path) || Routes.Graph == null)
        {
            return;
        }

        int.TryParse(System.IO.File.ReadAllText(path).Trim(), out var groups);
        System.IO.File.Delete(path);
        groups = System.Math.Clamp(groups, 1, 20);

        // Spots far apart: each the main-network node farthest from those already chosen.
        var nodes = Routes.Graph.Nodes.FindAll(n => Routes.Graph.Main.Contains(n.Id));
        var spots = new List<Point3D> { nodes[Utility.Random(nodes.Count)].Location };

        while (spots.Count < groups)
        {
            Point3D best = default;
            var bestD = -1;

            foreach (var n in nodes)
            {
                var d = int.MaxValue;

                foreach (var s in spots)
                {
                    d = System.Math.Min(d, System.Math.Max(System.Math.Abs(n.X - s.X), System.Math.Abs(n.Y - s.Y)));
                }

                if (d > bestD)
                {
                    bestD = d;
                    best = n.Location;
                }
            }

            spots.Add(best);
        }

        var i = 0;

        foreach (var ns in Server.Network.NetState.Instances)
        {
            if (ns.Mobile is PlayerMobile { Deleted: false } pm && pm.Name?.StartsWith("Bot ") == true && pm.Name != "Bot Aaa")
            {
                pm.MoveToWorld(spots[i++ % spots.Count], Map.Felucca);
            }
        }

        Server.Logging.LogFactory.GetLogger(typeof(Diagnostics)).Information(
            "GTUO: spread {Bots} load-test players over {Groups} spots: {Spots}", i, spots.Count, string.Join(" ", spots)
        );
    }

    private static void SelfTestBrawl()
    {
        var log = Server.Logging.LogFactory.GetLogger(typeof(Diagnostics));
        var spot = new Point3D(1500, 1640, 0);
        var a = new Actor { Name = "Selftest A" };
        var b = new Actor { Name = "Selftest B" };
        a.MoveToWorld(new Point3D(spot.X, spot.Y, Map.Felucca.GetAverageZ(spot.X, spot.Y)), Map.Felucca);
        b.MoveToWorld(new Point3D(spot.X + 1, spot.Y, Map.Felucca.GetAverageZ(spot.X + 1, spot.Y)), Map.Felucca);
        var meek = new Persona { Id = "selftest", Name = "Selftest", Reaction = "meek", Attacked = ["Ow!"] };
        Talkers.AttachTransient(a, meek);
        Talkers.AttachTransient(b, meek);

        log.Information("GTUO: selftest brawl: A strikes B");
        a.DoHarmful(b);
        b.DoHarmful(a);
        log.Information("GTUO: selftest brawl survived: no loop (A combatant {A}, B combatant {B})", a.Combatant?.Name, b.Combatant?.Name);

        Timer.StartTimer(System.TimeSpan.FromSeconds(5), () =>
        {
            Talkers.Release(a);
            Talkers.Release(b);
            a.Delete();
            b.Delete();
            log.Information("GTUO: selftest brawl cleaned up");
        });
    }

    // Why a mobile's name shows the colour it does to you: each of ModernUO's notoriety checks in turn.
    [Usage("GtuoWhy")]
    [Description("GTUO: target a mobile; shows its notoriety to you and each check that decides it.")]
    private static void OnWhy(CommandEventArgs e)
    {
        e.Mobile.BeginTarget(
            18, false, TargetFlags.None, (from, targeted) =>
            {
                if (targeted is not Mobile m)
                {
                    return;
                }

                var bc = m as BaseCreature;
                var noto = Notoriety.Compute(from, m);
                var names = new[] { "?", "Innocent", "Ally", "CanBeAttacked", "Criminal", "Enemy", "Murderer", "Invulnerable" };
                var checks = new List<string>
                {
                    $"notoriety to you: {(noto >= 0 && noto < names.Length ? names[noto] : noto.ToString())}",
                    $"type {m.GetType().Name}, body 0x{m.Body.BodyID:X} ({m.Body.Type}), human {m.Body.IsHuman}",
                    $"criminal {m.Criminal}, murderer {m.Murderer} (kills {m.Kills}), karma {m.Karma}, access {m.AccessLevel}",
                    $"initial innocent {bc?.InitialInnocent}, always attackable {bc?.AlwaysAttackable}, controlled {bc?.Controlled}, summoned {bc?.Summoned}",
                    $"can begin polymorph {m.CanBeginAction<PolymorphSpell>()}, blessed {m.Blessed}",
                    $"in your aggressors {NotorietyHandlers.CheckAggressor(from.Aggressors, m)}, in your aggressed {NotorietyHandlers.CheckAggressed(from.Aggressed, m)}",
                    $"house flag {NotorietyHandlers.CheckHouseFlag(from, m, m.Location, m.Map)}, your guild {from.Guild?.Name ?? "none"}, theirs {m.Guild?.Name ?? "none"}",
                    $"you: criminal {from.Criminal}, access {from.AccessLevel}"
                };

                foreach (var line in checks)
                {
                    from.SendMessage(line);
                }

                Server.Logging.LogFactory.GetLogger(typeof(Diagnostics))
                    .Information("GTUO: GtuoWhy {From} -> {Name}: {Checks}", from.Name, m.Name, string.Join(" | ", checks));
            }
        );
    }
}
