namespace LandCombat.Core;

public static partial class MapGenerator
{
    // Two units of min-cost flow on a vertex-split graph. Town cells can be shared; all
    // cells outside that town and each distinct boundary exit have capacity one.
    // Residual reverse arcs can reroute the first path when a greedy second path would fail.
    private sealed class RoadArc(int to, int reverse, int capacity, double cost, Edge? border)
    {
        public int To { get; } = to;
        public int Reverse { get; } = reverse;
        public int InitialCapacity { get; } = capacity;
        public int Capacity { get; set; } = capacity;
        public double Cost { get; } = cost;
        public Edge? Border { get; } = border;
    }

    private static HashSet<Edge>? ThroughRoutes(Battlefield map, Hex town, HashSet<Hex> region, Hex[] exits, bool roadsOnly)
    {
        var cells = (roadsOnly ? map.Edges.Where(e => e.Value.Road != Road.None).SelectMany(e => new[] { e.Key.A, e.Key.B })
            .Concat(region).Concat(exits).Distinct() : map.Tiles.Keys.AsEnumerable()).OrderBy(h => h.Y).ThenBy(h => h.X).ToArray();
        var ids = cells.Select((h, i) => (h, i)).ToDictionary(p => p.h, p => p.i);
        var sink = cells.Length * 2; var graph = new List<RoadArc>[sink + 1];
        for (var i = 0; i < graph.Length; i++) graph[i] = [];
        void Add(int from, int to, int capacity, double cost, Edge? border = null)
        {
            var forward = new RoadArc(to, graph[to].Count, capacity, cost, border);
            var reverse = new RoadArc(from, graph[from].Count, 0, -cost, null);
            graph[from].Add(forward); graph[to].Add(reverse);
        }
        foreach (var h in cells)
        {
            var id = ids[h]; Add(id * 2, id * 2 + 1, region.Contains(h) ? 2 : 1, 0);
            for (var d = 0; d < 6; d++)
            {
                var n = h.Neighbor(d); if (!ids.TryGetValue(n, out var next)) continue;
                var edge = Edge.Between(h, n);
                if (roadsOnly && (map.Edges.GetValueOrDefault(edge)?.Road ?? Road.None) == Road.None) continue;
                Add(id * 2 + 1, next * 2, region.Contains(h) && region.Contains(n) ? 2 : 1,
                    roadsOnly ? 1 : RoadCost(map, h, n), edge);
            }
        }
        foreach (var exit in exits) Add(ids[exit] * 2 + 1, sink, 1, 0);
        var source = ids[town] * 2;
        var potential = new double[graph.Length];
        for (var flow = 0; flow < 2; flow++)
        {
            var distance = Enumerable.Repeat(double.PositiveInfinity, graph.Length).ToArray();
            var previous = new (int Node, int Arc)[graph.Length];
            var queue = new PriorityQueue<int, (double Cost, int Node)>(); distance[source] = 0; queue.Enqueue(source, (0, source));
            while (queue.TryDequeue(out var node, out var priority))
            {
                if (priority.Cost > distance[node]) continue;
                if (node == sink) break;
                for (var i = 0; i < graph[node].Count; i++)
                {
                    var arc = graph[node][i]; if (arc.Capacity == 0) continue;
                    var next = distance[node] + Math.Max(0, arc.Cost + potential[node] - potential[arc.To]);
                    if (next >= distance[arc.To]) continue;
                    distance[arc.To] = next; previous[arc.To] = (node, i); queue.Enqueue(arc.To, (next, arc.To));
                }
            }
            if (!double.IsFinite(distance[sink])) return null;
            for (var i = 0; i < potential.Length; i++) potential[i] += Math.Min(distance[i], distance[sink]);
            for (var node = sink; node != source;)
            {
                var parent = previous[node]; var arc = graph[parent.Node][parent.Arc];
                arc.Capacity--; graph[node][arc.Reverse].Capacity++; node = parent.Node;
            }
        }
        return graph.SelectMany(arcs => arcs).Where(a => a.Border is not null && a.InitialCapacity > a.Capacity)
            .Select(a => a.Border!.Value).ToHashSet();
    }
}
