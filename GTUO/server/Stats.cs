using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;

namespace Server.Gtuo;

/// <summary>
///     What the living town costs (the density study, GTUO.md 11d): GTUO's own time on the loop by part, the
///     crowd's work (steps, blocked steps, A* joins, pushes), the crowd as players see it (townsfolk in each
///     player's view), and memory. Once a second to Logs/gtuo-*.csv while the Director's StatsCsv is on, by
///     wall clock (unixMs) so it joins MORDHUO's netstats-*.csv; [GtuoDirector stats shows the last second.
/// </summary>
public static class Stats
{
    // Stopwatch ticks spent, and counts, this second.
    public static long WalkersTicks, DirectTicks, JoinTicks, TalkersTicks, MuggersTicks, PushTicks, MoveTicks, StopTicks, TempersTicks;
    public static int Steps, Blocked, Joins, JoinFails, JoinSkips, Pushes, Spawned, Retired, Stuck, SpawnFails, Nudges;

    private static long _nextRow;
    private static StreamWriter _csv;
    private static string _last = "no second measured yet";

    private const string Header =
        "unixMs,players,walkers,walking,lingering,stopped,inViewAvg,inViewMax,nearAvg,mobiles,peopleFree," +
        "spawned,spawnFails,retired,stuck,steps,blocked,joins,joinFails,pushes,chats," +
        "walkersMs,directMs,joinMs,talkersMs,muggersMs,pushMs,gtuoMs,workingSetMB,gcHeapMB,moveMs,stopMs,nudges,tempersMs,joinSkips";

    public static double Ms(long ticks) => ticks * 1000.0 / Stopwatch.Frequency;

    public static string Last => _last;

    /// <summary>Called once a second by the Director with the crowd as it stands.</summary>
    public static void Second(
        bool csv, int players, int walkers, int walking, int lingering, int stopped, double inViewAvg, int inViewMax,
        double nearAvg, int peopleFree, int chats
    )
    {
        var now = Core.TickCount;

        if (now - _nextRow < 0)
        {
            return;
        }

        _nextRow = now + 1000;

        var gtuo = WalkersTicks + TalkersTicks + MuggersTicks + PushTicks + TempersTicks;
        var row = string.Join(
            ",",
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture),
            I(players), I(walkers), I(walking), I(lingering), I(stopped), F(inViewAvg), I(inViewMax), F(nearAvg),
            I(World.Mobiles.Count), I(peopleFree),
            I(Spawned), I(SpawnFails), I(Retired), I(Stuck), I(Steps), I(Blocked), I(Joins), I(JoinFails), I(Pushes), I(chats),
            F(Ms(WalkersTicks)), F(Ms(DirectTicks)), F(Ms(JoinTicks)), F(Ms(TalkersTicks)), F(Ms(MuggersTicks)),
            F(Ms(PushTicks)), F(Ms(gtuo)),
            F(Environment.WorkingSet / 1048576.0), F(GC.GetTotalMemory(false) / 1048576.0), F(Ms(MoveTicks)), F(Ms(StopTicks)), I(Nudges), F(Ms(TempersTicks)), I(JoinSkips)
        );

        _last = $"{walkers} townsfolk ({walking} walking, {stopped} stopped for players), {inViewAvg:0.#} in view a player " +
                $"(max {inViewMax}); this second: {Steps} steps, {Blocked} blocked, {Joins} joins ({Ms(JoinTicks):0.0} ms), " +
                $"{Pushes} pushes; GTUO {Ms(gtuo):0.0} ms (walkers {Ms(WalkersTicks):0.0}, talkers {Ms(TalkersTicks):0.0}); " +
                $"{World.Mobiles.Count} mobiles, {Environment.WorkingSet / 1048576.0:0} MB";

        WalkersTicks = DirectTicks = JoinTicks = TalkersTicks = MuggersTicks = PushTicks = MoveTicks = StopTicks = TempersTicks = 0;
        Steps = Blocked = Joins = JoinFails = JoinSkips = Pushes = Spawned = Retired = Stuck = SpawnFails = Nudges = 0;

        if (!csv)
        {
            if (_csv != null)
            {
                _csv.Dispose();
                _csv = null;
            }

            return;
        }

        if (_csv == null)
        {
            var dir = Path.Combine(Core.BaseDirectory, "Logs");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"gtuo-{DateTime.UtcNow:yyyyMMdd-HHmmss}.csv");
            _csv = new StreamWriter(path, false, new UTF8Encoding(false)) { AutoFlush = true };
            _csv.WriteLine(Header);
        }

        _csv.WriteLine(row);
    }

    private static string I(int v) => v.ToString(CultureInfo.InvariantCulture);

    private static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
}
