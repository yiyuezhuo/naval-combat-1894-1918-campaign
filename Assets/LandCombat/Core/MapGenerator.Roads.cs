namespace LandCombat.Core;

public static partial class MapGenerator
{
    private sealed record RoadSearch(Dictionary<Hex, Hex> Previous, Dictionary<Hex, double> Cost, Hex? Destination);

    private static double RoadCost(Battlefield map, Hex a, Hex b, bool reuse = true)
    {
        var feature = map.Edges.GetValueOrDefault(Edge.Between(a, b));
        var cost = 1 + Math.Abs(map.Tiles[a].Elevation - map.Tiles[b].Elevation) / 30
            + (map.Tiles[a].Terrain == Terrain.Forest ? .35 : 0) + (map.Tiles[b].Terrain == Terrain.Forest ? .35 : 0)
            + (map.Tiles[a].Terrain == Terrain.Water ? 4 : 0) + (map.Tiles[b].Terrain == Terrain.Water ? 4 : 0)
            + (feature?.River is River.Stream or River.Creek ? 3 : 0);
        return reuse && feature?.Road is Road.Trail or Road.Road or Road.Pike ? cost * .3 : cost;
    }

    private static RoadSearch SearchRoads(Battlefield map, IEnumerable<Hex> starts, Func<Hex, bool>? destination = null)
    {
        var queue = new PriorityQueue<Hex, (double Cost, int Y, int X)>();
        var cost = new Dictionary<Hex, double>(); var previous = new Dictionary<Hex, Hex>();
        foreach (var h in starts.Distinct().OrderBy(h => h.Y).ThenBy(h => h.X))
        {
            cost[h] = 0; queue.Enqueue(h, (0, h.Y, h.X));
        }
        while (queue.TryDequeue(out var h, out var priority))
        {
            if (priority.Cost > cost[h]) continue;
            if (destination?.Invoke(h) == true) return new(previous, cost, h);
            for (var d = 0; d < 6; d++)
            {
                var n = h.Neighbor(d); if (!map.Tiles.ContainsKey(n)) continue;
                var next = priority.Cost + RoadCost(map, h, n);
                if (cost.TryGetValue(n, out var old) && next >= old) continue;
                cost[n] = next; previous[n] = h; queue.Enqueue(n, (next, n.Y, n.X));
            }
        }
        return new(previous, cost, null);
    }

    private static void LayRoad(Battlefield map, Edge edge) =>
        map.Edges[edge] = (map.Edges.GetValueOrDefault(edge) ?? new()) with { Road = Road.Road };

    private static void LayRoute(Battlefield map, RoadSearch route, Hex end)
    {
        for (var h = end; route.Previous.TryGetValue(h, out var parent); h = parent) LayRoad(map, Edge.Between(h, parent));
    }

    internal static Hex[] Roads(Battlefield map, IReadOnlyList<Hex> towns, int seed)
    {
        if (map.Tiles.Count < 2) return [];
        // Grow a sparse connected network by connecting the nearest remaining town to the actual
        // roads already laid, rather than routing every destination back to the first town.
        var pending = towns.Skip(1).ToHashSet();
        var network = towns.Take(1).ToHashSet();
        while (pending.Count > 0)
        {
            var route = SearchRoads(map, network, pending.Contains);
            var next = route.Destination!.Value; LayRoute(map, route, next); pending.Remove(next);
            network.UnionWith(map.Edges.Where(e => e.Value.Road != Road.None).SelectMany(e => new[] { e.Key.A, e.Key.B }));
        }
        if (network.Count == 0)
        {
            var x = map.Tiles.Keys.Average(h => h.WorldX); var y = map.Tiles.Keys.Average(h => h.WorldY);
            network.Add(map.Tiles.Keys.OrderBy(h => Math.Pow(h.WorldX - x, 2) + Math.Pow(h.WorldY - y, 2)).ThenBy(h => h.Y).ThenBy(h => h.X).First());
        }
        var approach = SearchRoads(map, network);
        var exits = ChooseRoadExits(map, approach, towns, seed);
        foreach (var exit in exits) LayRoute(map, approach, exit);
        foreach (var town in towns)
        {
            var region = TownRegion(map, town);
            if (ThroughRoutes(map, town, region, exits, roadsOnly: true) is not null) continue;
            var repair = ThroughRoutes(map, town, region, exits, roadsOnly: false);
            if (repair is null) throw new ArgumentException("The map cannot provide two distinct road exits for a town.");
            foreach (var edge in repair) LayRoad(map, edge);
        }
        return exits;
    }

    private static Hex[] ChooseRoadExits(Battlefield map, RoadSearch approach, IReadOnlyList<Hex> towns, int seed)
    {
        var boundary = map.Tiles.Keys.Where(h => Enumerable.Range(0, 6).Any(d => !map.Tiles.ContainsKey(h.Neighbor(d)))).ToArray();
        // Keep town and exit victory sites distinct and legible, while allowing constrained maps
        // to use any boundary cell if there is not room for two sites away from settlements.
        var awayFromTowns = boundary.Where(h => towns.All(t => h.Distance(t) >= 3 * Hex.MetersPerHex)).ToArray();
        if (awayFromTowns.Length >= 2) boundary = awayFromTowns;
        var minX = map.Tiles.Keys.Min(h => h.WorldX); var maxX = map.Tiles.Keys.Max(h => h.WorldX);
        var minY = map.Tiles.Keys.Min(h => h.WorldY); var maxY = map.Tiles.Keys.Max(h => h.WorldY);
        var diameter = Math.Sqrt(Math.Pow(maxX - minX, 2) + Math.Pow(maxY - minY, 2));
        var noise = Noise(seed, 11);
        double Score(Hex h)
        {
            // Prefer an approach pointing out of the map, with seeded tie-breaking instead of
            // always taking the topmost flat cell. No edge has a reserved role.
            var alignment = 0d;
            if (approach.Previous.TryGetValue(h, out var parent))
            {
                var dx = (h.WorldX - parent.WorldX) / Hex.MetersPerHex;
                var dy = (h.WorldY - parent.WorldY) / Hex.MetersPerHex;
                var outward = Enumerable.Range(0, 6).Where(d => !map.Tiles.ContainsKey(h.Neighbor(d)))
                    .Max(d => (dx * Hex.Directions[d].X + dy * Hex.Directions[d].Y) / Hex.MetersPerHex);
                alignment = 3 * (1 - outward);
            }
            return approach.Cost[h] + Slope(map, h) * 6 + alignment + noise.Fractal(h.WorldX, h.WorldY, 600) * 2;
        }
        var result = new List<Hex>();
        var count = map.Tiles.Count >= 40000 ? 4 : map.Tiles.Count >= 10000 ? 3 : 2;
        for (var i = 0; i < Math.Min(count, boundary.Length); i++)
        {
            var remaining = boundary.Where(h => !result.Contains(h)).ToArray();
            var spread = i == 1 ? .55 : .3;
            var separated = remaining.Where(h => result.All(e => e.Distance(h) >= diameter * spread)).ToArray();
            // Very narrow maps may not have room for the requested number of separated sites.
            if (separated.Length == 0)
                separated = remaining.OrderByDescending(h => result.Min(e => e.Distance(h))).Take(1).ToArray();
            result.Add(separated.OrderBy(Score).ThenBy(h => h.Y).ThenBy(h => h.X).First());
        }
        return result.ToArray();
    }

    private static HashSet<Hex> TownRegion(Battlefield map, Hex town)
    {
        var region = new HashSet<Hex> { town }; var queue = new Queue<Hex>(); queue.Enqueue(town);
        while (queue.TryDequeue(out var h)) for (var d = 0; d < 6; d++)
        {
            var n = h.Neighbor(d);
            if (map.Tiles.TryGetValue(n, out var tile) && tile.Terrain == Terrain.Town && region.Add(n)) queue.Enqueue(n);
        }
        return region;
    }
}
