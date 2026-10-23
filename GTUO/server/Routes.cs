using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using Server.Commands;
using Server.Logging;
using Server.Mobiles;
using Server.PathAlgorithms;

namespace Server.Gtuo;

/// <summary>
///     Britain's route network (GTUO.md 5). ModernUO's A* searches a 38-tile box, and a town is ten times
///     that, so routes are baked once by staff ([GtuoBakeRoutes): street nodes on a grid over the town's
///     walkable ground, a node at every place, and each pair of near nodes joined by the steps A* found
///     between them. At runtime a route is a shortest path over a few hundred nodes, then those steps.
/// </summary>
public static class Routes
{
    private static readonly ILogger logger = LogFactory.GetLogger(typeof(Routes));

    // The bake: grid spacing, how far apart two nodes may be joined (a place a little further: A* still
    // has room to go round within its box), and what counts as Britain.
    private const int GridStep = 14;
    private const int JoinRange = 22;
    private const int PlaceJoinRange = 32;

    // Mending: a piece left apart (across a bridge no grid node fell on, a shop A* can't leave from its
    // vendor's spot) tries the longest links A*'s box allows, and a place a few spots near its own.
    private const int MendRange = 36;
    private const int MendTries = 4;
    private const int PlaceNudgeTiles = 4;
    public static readonly Rectangle2D Bounds = new(1093, 1408, 1740 - 1093, 1907 - 1408);

    public static readonly List<Place> Places = [];
    public static readonly Dictionary<string, Place> ByTag = new(StringComparer.OrdinalIgnoreCase);
    public static RouteGraph Graph { get; private set; }

    private static string PlacesPath => Path.Combine(GtuoSettings.ConfigDirectory, "places", "britain.json");
    // Baked from the map, so not config: kept with GTUO's other state, made again when missing.
    private static string RoutesPath => Path.Combine(Core.BaseDirectory, "GTUO", "britain-routes.json");

    public static void Load()
    {
        Places.Clear();
        ByTag.Clear();

        if (File.Exists(PlacesPath))
        {
            foreach (var p in JsonSerializer.Deserialize<List<Place>>(File.ReadAllText(PlacesPath), VoiceLink.Options) ?? [])
            {
                Places.Add(p);
                ByTag[p.Tag] = p;
            }
        }

        Graph = File.Exists(RoutesPath)
            ? JsonSerializer.Deserialize<RouteGraph>(File.ReadAllText(RoutesPath), VoiceLink.Options)
            : null;

        // Baked by an older set of rules: baked again (at startup, when Graph is null).
        if (Graph != null && Graph.Version != RouteGraph.CurrentVersion)
        {
            logger.Information("GTUO: routes from bake rules v{Old}, now v{New}: baking again", Graph.Version, RouteGraph.CurrentVersion);
            Graph = null;
        }

        Graph?.Index();

        logger.Information(
            "GTUO: {Places} places, {Nodes} route nodes, {Edges} links",
            Places.Count, Graph?.Nodes.Count ?? 0, Graph?.Edges.Count ?? 0
        );
    }

    public static void Initialize()
    {
        CommandSystem.Register("GtuoBakeRoutes", AccessLevel.Administrator, OnBake);
        Load();

        if (Graph == null && Places.Count > 0)
        {
            Bake();
        }
    }

    // ------------------------------------------------------------------ the bake

    [Usage("GtuoBakeRoutes")]
    [Description("GTUO: bakes Britain's route network from the map again (a few seconds; the server pauses).")]
    private static void OnBake(CommandEventArgs e)
    {
        Load();
        e.Mobile.SendMessage($"GTUO: {Bake()}");
    }

    private static string Bake()
    {
        var map = Map.Felucca;
        var watch = Stopwatch.StartNew();
        var graph = new RouteGraph { Version = RouteGraph.CurrentVersion };

        // A walker-shaped probe for A*'s and the movement checks; never placed in the world. Marked
        // controlled so the checks ignore whoever happens to stand in the street during the bake.
        var probe = new Actor { Controlled = true };

        try
        {
            for (var x = Bounds.X; x <= Bounds.X + Bounds.Width; x += GridStep)
            {
                for (var y = Bounds.Y; y <= Bounds.Y + Bounds.Height; y += GridStep)
                {
                    if (FindStanding(map, x, y, out var p))
                    {
                        graph.Nodes.Add(new RouteNode { Id = graph.Nodes.Count, X = p.X, Y = p.Y, Z = p.Z });
                    }
                }
            }

            foreach (var place in Places)
            {
                var at = new Point3D(place.X, place.Y, place.Z);

                if (FindStanding(map, at.X, at.Y, out var p, at.Z))
                {
                    graph.Nodes.Add(new RouteNode { Id = graph.Nodes.Count, X = p.X, Y = p.Y, Z = p.Z, Place = place.Tag });
                }
            }

            var tried = 0;

            for (var i = 0; i < graph.Nodes.Count; i++)
            {
                for (var j = i + 1; j < graph.Nodes.Count; j++)
                {
                    var a = graph.Nodes[i];
                    var b = graph.Nodes[j];
                    var d = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

                    if (d > (a.Place != null || b.Place != null ? PlaceJoinRange : JoinRange))
                    {
                        continue;
                    }

                    tried += 2;
                    AddLink(graph, probe, map, a, b);
                }
            }

            graph.Index();
            tried += Mend(graph, map, probe);
            var unreachable = graph.UnreachablePlaces(Places);
            Directory.CreateDirectory(Path.GetDirectoryName(RoutesPath)!);
            File.WriteAllText(RoutesPath, JsonSerializer.Serialize(graph, VoiceLink.Options));
            Graph = graph;

            var summary = $"routes baked: {graph.Nodes.Count} nodes, {graph.Edges.Count} links from {tried} searches " +
                          $"in {watch.ElapsedMilliseconds} ms; not joined to the town: " +
                          (unreachable.Count > 0 ? string.Join(", ", unreachable) : "none");
            logger.Information("GTUO: {Summary}", summary);
            return summary;
        }
        finally
        {
            probe.Delete();
        }
    }

    // Each way searched on its own: a step down a ledge can't be climbed back, so a way walked backwards
    // isn't a way. One that works only one way is kept one way.
    private static bool AddLink(RouteGraph graph, Mobile probe, Map map, RouteNode a, RouteNode b)
    {
        var there = BitmapAStarAlgorithm.Instance.Find(probe, map, a.Location, b.Location);
        var back = BitmapAStarAlgorithm.Instance.Find(probe, map, b.Location, a.Location);
        var hasThere = there is { Length: > 0 } && Walkable(probe, map, a.Location, b.Location, there);
        var hasBack = back is { Length: > 0 } && Walkable(probe, map, b.Location, a.Location, back);

        if (hasThere)
        {
            graph.Edges.Add(new RouteEdge { A = a.Id, B = b.Id, Steps = Encode(there), Back = hasBack ? Encode(back) : null });
        }
        else if (hasBack)
        {
            graph.Edges.Add(new RouteEdge { A = b.Id, B = a.Id, Steps = Encode(back) });
        }

        return hasThere || hasBack;
    }

    // A*'s way, walked step by step with ModernUO's own movement check, as a walker will walk it: A* can
    // pass what a step can't (the walkers stuck at the same few tiles). Doors are walked through (Walkers
    // does). It must end on the far node's floor, not one above or below it.
    public static bool Walkable(Mobile probe, Map map, Point3D from, Point3D to, Direction[] steps)
    {
        var p = from;

        foreach (var d in steps)
        {
            var x = p.X;
            var y = p.Y;
            Movement.Movement.Offset(d, ref x, ref y);

            if (Movement.Movement.CheckMovement(probe, map, p, d, out var z))
            {
                p = new Point3D(x, y, z);
            }
            else if (DoorAt(map, x, y, p.Z))
            {
                p = new Point3D(x, y, p.Z);
            }
            else
            {
                return false;
            }
        }

        return p.X == to.X && p.Y == to.Y && Math.Abs(p.Z - to.Z) <= 10;
    }

    /// <summary>A door (shut, or swung open onto the tile) at a tile, at about this height.</summary>
    public static bool DoorAt(Map map, int x, int y, int z)
    {
        foreach (var item in map.GetItemsInRange(new Point2D(x, y), 1))
        {
            if (item is Server.Items.BaseDoor && item.X == x && item.Y == y && item.Z < z + 16 && z < item.Z + 20)
            {
                return true;
            }
        }

        return false;
    }

    private static int Mend(RouteGraph graph, Map map, Mobile probe)
    {
        var tried = 0;

        foreach (var n in graph.Nodes)
        {
            if (graph.Main.Contains(n.Id))
            {
                continue;
            }

            // A place's own spot first, then (if nothing walks from it yet) the spots around it.
            var spots = new List<Point3D> { n.Location };

            if (n.Place != null && !graph.HasLinks(n.Id))
            {
                for (var dx = -PlaceNudgeTiles; dx <= PlaceNudgeTiles; dx++)
                {
                    for (var dy = -PlaceNudgeTiles; dy <= PlaceNudgeTiles; dy++)
                    {
                        if ((dx != 0 || dy != 0) && map.CanSpawnMobile(n.X + dx, n.Y + dy, n.Z))
                        {
                            spots.Add(new Point3D(n.X + dx, n.Y + dy, n.Z));
                        }
                    }
                }

                spots.Sort((a, b) => Dist(a, n.Location).CompareTo(Dist(b, n.Location)));
            }

            var targets = new List<RouteNode>();

            foreach (var m in graph.Nodes)
            {
                if (graph.Main.Contains(m.Id) && Dist(m.Location, n.Location) <= MendRange)
                {
                    targets.Add(m);
                }
            }

            targets.Sort((a, b) => Dist(a.Location, n.Location).CompareTo(Dist(b.Location, n.Location)));

            foreach (var spot in spots)
            {
                var joined = false;

                for (var i = 0; i < Math.Min(MendTries, targets.Count) && !joined; i++)
                {
                    tried += 2;
                    var (x, y, z) = (n.X, n.Y, n.Z);
                    n.X = spot.X;
                    n.Y = spot.Y;
                    n.Z = spot.Z;

                    // Both ways, or it's no join: a walker sent there must be able to leave.
                    var count = graph.Edges.Count;

                    if (AddLink(graph, probe, map, n, targets[i]) && graph.Edges[^1].Back != null)
                    {
                        joined = true;
                    }
                    else
                    {
                        graph.Edges.RemoveRange(count, graph.Edges.Count - count);
                        (n.X, n.Y, n.Z) = (x, y, z);
                    }
                }

                if (joined)
                {
                    graph.Index();
                    break;
                }

                if (spots.Count > 1 && tried > 4000)
                {
                    break;
                }
            }
        }

        return tried;
    }

    private static double Dist(Point3D a, Point3D b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    // A standing spot at or near (x, y): the first tile a mobile could stand on, spiralling out 3 tiles.
    private static bool FindStanding(Map map, int x, int y, out Point3D p, int zHint = int.MinValue)
    {
        for (var r = 0; r <= 3; r++)
        {
            for (var dx = -r; dx <= r; dx++)
            {
                for (var dy = -r; dy <= r; dy++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != r)
                    {
                        continue;
                    }

                    var tx = x + dx;
                    var ty = y + dy;
                    var z = zHint != int.MinValue ? zHint : map.GetAverageZ(tx, ty);

                    if (map.CanSpawnMobile(tx, ty, z))
                    {
                        p = new Point3D(tx, ty, z);
                        return true;
                    }
                }
            }
        }

        p = Point3D.Zero;
        return false;
    }

    private static string Encode(Direction[] steps)
    {
        var sb = new StringBuilder(steps.Length);

        foreach (var s in steps)
        {
            sb.Append((char)('0' + (int)(s & Direction.Mask)));
        }

        return sb.ToString();
    }

    // ------------------------------------------------------------------ at runtime

    /// <summary>
    ///     The way from <paramref name="from" /> to a place: the waypoints (node locations) and, for each
    ///     leg, the steps that walk it. Empty when there is no network or no way.
    /// </summary>
    public static Route Find(Point3D from, string placeTag) =>
        Graph?.Find(from, placeTag) ?? Route.None;

    /// <summary>The place whose node stands at <paramref name="p" />, if one does.</summary>
    public static Place PlaceAt(Point3D p) =>
        Graph?.PlaceTagAt(p) is { } tag && ByTag.TryGetValue(tag, out var place) ? place : null;
}

public sealed class Place
{
    public string Tag { get; set; }
    public string Kind { get; set; }
    public string Spoken { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public string[] Vendors { get; set; }
    public string Sign { get; set; }
    public string Region { get; set; }

    public Point3D Location => new(X, Y, Z);
}

public sealed class RouteNode
{
    public int Id { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Z { get; set; }
    public string Place { get; set; }

    public Point3D Location => new(X, Y, Z);
}

public sealed class RouteEdge
{
    public int A { get; set; }
    public int B { get; set; }

    /// <summary>The steps from A to B, one digit (0-7, the Direction) each.</summary>
    public string Steps { get; set; }

    /// <summary>The steps from B to A, searched on their own; null when the way only goes from A to B.</summary>
    public string Back { get; set; }
}

/// <summary>A walk: the legs in order, each its steps and where it ends.</summary>
public sealed class Route
{
    public static readonly Route None = new([]);

    public Route(List<(Point3D End, Direction[] Steps)> legs) => Legs = legs;

    public List<(Point3D End, Direction[] Steps)> Legs { get; }

    public bool Found => Legs.Count > 0;
}

public sealed class RouteGraph
{
    /// <summary>
    ///     The bake's rules: a file baked under others is baked again. 3: through the practice arena again
    ///     (2 kept out of it; the arena now changes no one's notoriety, Captain 2026-10-18).
    /// </summary>
    public const int CurrentVersion = 3;

    // 0 in a file baked before versions; the bake stamps its own.
    public int Version { get; set; }

    public List<RouteNode> Nodes { get; set; } = [];
    public List<RouteEdge> Edges { get; set; } = [];

    private readonly Dictionary<int, List<(int To, RouteEdge Edge)>> _links = [];
    private readonly Dictionary<string, int> _placeNode = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(int, int), string> _placeAt = [];

    /// <summary>
    ///     What passing through a place's node costs, in steps, on the way to somewhere else. A place's node is
    ///     inside its shop, and as a plain waypoint it drew routes through shops: 241 of Britain's 2,162 routes
    ///     between places, the Conservatory's from the inn by way of the Merchants' Guild among them (Odelia,
    ///     2026-10-19). Measured on the baked network: at 30 or more, none do, 147 routes grow (by 3 steps at
    ///     the median, 23 at most), and no place becomes unreachable.
    /// </summary>
    public const int PlaceTransitSteps = 100;

    public string PlaceTagAt(Point3D p) => _placeAt.GetValueOrDefault((p.X, p.Y));

    public void Index()
    {
        _links.Clear();
        _placeNode.Clear();
        _placeAt.Clear();

        foreach (var e in Edges)
        {
            Link(e.A, e.B, e);

            if (e.Back != null)
            {
                Link(e.B, e.A, e);
            }
        }

        foreach (var n in Nodes)
        {
            if (n.Place != null)
            {
                _placeNode[n.Place] = n.Id;
                _placeAt[(n.X, n.Y)] = n.Place;
            }
        }

        FindMain();
    }

    private void Link(int from, int to, RouteEdge e)
    {
        if (!_links.TryGetValue(from, out var list))
        {
            _links[from] = list = [];
        }

        list.Add((to, e));
    }

    public bool HasLinks(int id) => _links.ContainsKey(id);

    public bool TryPlaceNode(string tag, out RouteNode node)
    {
        node = _placeNode.TryGetValue(tag, out var id) ? Nodes[id] : null;
        return node != null;
    }

    /// <summary>The main-network nodes nearest a point, nearest first.</summary>
    public List<RouteNode> NearestFew(Point3D p, int count)
    {
        var all = new List<(int D, RouteNode N)>();

        foreach (var n in Nodes)
        {
            if (Main.Contains(n.Id))
            {
                all.Add(((n.X - p.X) * (n.X - p.X) + (n.Y - p.Y) * (n.Y - p.Y), n));
            }
        }

        all.Sort((a, b) => a.D.CompareTo(b.D));
        return all.GetRange(0, Math.Min(count, all.Count)).ConvertAll(x => x.N);
    }

    /// <summary>The main-network node nearest a point (for a start, or a walker that wandered off its way).</summary>
    public RouteNode Nearest(Point3D p)
    {
        RouteNode best = null;
        var bestD = double.MaxValue;

        foreach (var n in Nodes)
        {
            if (!Main.Contains(n.Id))
            {
                continue;
            }

            var d = (n.X - p.X) * (n.X - p.X) + (n.Y - p.Y) * (n.Y - p.Y);

            if (d < bestD)
            {
                best = n;
                bestD = d;
            }
        }

        return best;
    }

    public Route Find(Point3D from, string placeTag)
    {
        var start = Nearest(from);

        if (start == null || !TryPlaceNode(placeTag, out var goal))
        {
            return Route.None;
        }

        // Dijkstra over the network, costs in steps, and another place's node dear to pass (PlaceTransitSteps).
        var dist = new Dictionary<int, int> { [start.Id] = 0 };
        var prev = new Dictionary<int, (int From, RouteEdge Edge)>();
        var queue = new PriorityQueue<int, int>();
        queue.Enqueue(start.Id, 0);

        while (queue.TryDequeue(out var at, out var cost))
        {
            if (at == goal.Id)
            {
                break;
            }

            if (cost > dist[at] || !_links.TryGetValue(at, out var links))
            {
                continue;
            }

            foreach (var (to, edge) in links)
            {
                var next = cost + (edge.A == at ? edge.Steps : edge.Back).Length +
                           (to != goal.Id && Nodes[to].Place != null ? PlaceTransitSteps : 0);

                if (!dist.TryGetValue(to, out var known) || next < known)
                {
                    dist[to] = next;
                    prev[to] = (at, edge);
                    queue.Enqueue(to, next);
                }
            }
        }

        if (!dist.ContainsKey(goal.Id))
        {
            return Route.None;
        }

        var legs = new List<(Point3D End, Direction[] Steps)>();

        for (var at = goal.Id; at != start.Id; at = prev[at].From)
        {
            var (fromId, edge) = prev[at];
            legs.Add((Nodes[at].Location, Decode(edge.A == fromId ? edge.Steps : edge.Back)));
        }

        legs.Reverse();
        return new Route(legs);
    }

    private static Direction[] Decode(string encoded)
    {
        var steps = new Direction[encoded.Length];

        for (var i = 0; i < encoded.Length; i++)
        {
            steps[i] = (Direction)(encoded[i] - '0');
        }

        return steps;
    }

    /// <summary>
    ///     The town's main network: nodes that can be reached from it and can get back to it (links may be
    ///     one way). Where walkers start and go.
    /// </summary>
    public HashSet<int> Main { get; } = [];

    private void FindMain()
    {
        Main.Clear();

        // The best-linked node is surely in the town proper; the main network is everything it can reach
        // that can also reach it.
        var hub = -1;
        var most = 0;

        foreach (var (id, links) in _links)
        {
            if (links.Count > most)
            {
                hub = id;
                most = links.Count;
            }
        }

        if (hub < 0)
        {
            return;
        }

        var reverse = new Dictionary<int, List<int>>();

        foreach (var (from, links) in _links)
        {
            foreach (var (to, _) in links)
            {
                if (!reverse.TryGetValue(to, out var list))
                {
                    reverse[to] = list = [];
                }

                list.Add(from);
            }
        }

        var forward = Reach(hub, id => _links.TryGetValue(id, out var l) ? l.ConvertAll(x => x.To) : null);
        var backward = Reach(hub, id => reverse.TryGetValue(id, out var l) ? l : null);
        forward.IntersectWith(backward);
        Main.UnionWith(forward);
    }

    private static HashSet<int> Reach(int start, Func<int, List<int>> next)
    {
        var seen = new HashSet<int> { start };
        var stack = new Stack<int>();
        stack.Push(start);

        while (stack.TryPop(out var at))
        {
            foreach (var to in next(at) ?? [])
            {
                if (seen.Add(to))
                {
                    stack.Push(to);
                }
            }
        }

        return seen;
    }

    public List<string> UnreachablePlaces(List<Place> places)
    {
        var missing = new List<string>();

        foreach (var p in places)
        {
            if (!TryPlaceNode(p.Tag, out var node) || !Main.Contains(node.Id))
            {
                missing.Add(p.Tag);
            }
        }

        return missing;
    }
}
