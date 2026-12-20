namespace LandCombat.Core;

public static partial class MapGenerator
{
    public static MapDocument Generate(int width, int height, int seed, bool blank = false,
        MapGenerationOptions? options = null, IEnumerable<Hex>? requiredConnections = null)
        => GenerateWithSites(width, height, seed, blank, options, requiredConnections).Map;

    public static MapGenerationResult GenerateWithSites(int width, int height, int seed, bool blank = false,
        MapGenerationOptions? options = null, IEnumerable<Hex>? requiredConnections = null, IEnumerable<Hex>? fallbackConnections = null)
    {
        if (width is < 1 or > 300 || height is < 1 or > 300) throw new ArgumentOutOfRangeException(nameof(width), "Map dimensions must be 1–300.");
        options ??= new();
        var issues = options.Issues().ToArray();
        if (issues.Length != 0) throw new ArgumentException(string.Join("\n", issues), nameof(options));
        var map = new Battlefield();
        for (var row = 0; row < height; row++) for (var col = 0; col < width; col++)
        {
            var h = new Hex(col, row); map.Tiles.Add(h, new(h));
        }
        if (blank) return new(MapDocument.From(map, width, height, seed, options), [], []);

        Heights(map, seed, options);
        Rivers(map, seed, options.RiverDensity);
        var waterDistance = WaterDistances(map);
        var towns = Settlements(map, seed, options.SettlementDensity, waterDistance);
        Vegetation(map, seed, options, towns, waterDistance);

        // Out-of-bounds deployments remain the editor's validation responsibility.
        var required = (requiredConnections ?? []).Concat(towns.Count == 0 ? fallbackConnections ?? [] : [])
            .Where(map.Tiles.ContainsKey).Distinct().OrderBy(h => h.Y).ThenBy(h => h.X).ToArray();
        var entries = options.GenerateRoads ? Roads(map, towns, seed) : [];
        var destinations = towns.Concat(entries).Concat(required).Distinct().ToArray();
        if (options.EnsureConnected) Connect(map, destinations);
        // Quantize only the final heights, preserving the continuous drainage, land cover and road decisions.
        if (options.QuantizeElevation) foreach (var h in map.Tiles.Keys.ToArray())
            map.Tiles[h] = map.Tiles[h] with { Elevation = Math.Round(map.Tiles[h].Elevation / options.ElevationStep) * options.ElevationStep };
        return new(MapDocument.From(map, width, height, seed, options), towns.ToArray(), entries);
    }

    private static TerrainNoise Noise(int seed, int channel) => new(unchecked(seed + channel * 0x1f123bb5));
    private static double Slope(Battlefield map, Hex h) => Enumerable.Range(0, 6).Select(h.Neighbor)
        .Where(map.Tiles.ContainsKey).Select(n => Math.Abs(map.Tiles[h].Elevation - map.Tiles[n].Elevation) / Hex.MetersPerHex).DefaultIfEmpty().Max();
    private static double Smooth(double t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    private static void Heights(Battlefield map, int seed, MapGenerationOptions options)
    {
        var regions = Noise(seed, 1); var ridges = Noise(seed, 2); var detail = Noise(seed, 3); var warpX = Noise(seed, 4); var warpY = Noise(seed, 5);
        var scores = map.Tiles.Keys.ToDictionary(h => h, h => regions.Fractal(h.WorldX, h.WorldY, options.MountainScale * 2));
        var sorted = scores.Values.Order().ToArray();
        var threshold = sorted[Math.Clamp((int)Math.Floor((1 - options.MountainCoverage) * sorted.Length), 0, sorted.Length - 1)];
        foreach (var h in map.Tiles.Keys.ToArray())
        {
            var mask = options.MountainCoverage == 0 ? 0 : options.MountainCoverage == 1 ? 1 : Smooth((scores[h] - threshold) / .12 + .5);
            var x = h.WorldX + (warpX.Fractal(h.WorldX, h.WorldY, options.MountainScale) - .5) * options.MountainScale * .6;
            var y = h.WorldY + (warpY.Fractal(h.WorldX, h.WorldY, options.MountainScale) - .5) * options.MountainScale * .6;
            var ridge = Math.Pow(ridges.Fractal(x, y, options.MountainScale, .5, true), 3);
            var small = detail.Fractal(h.WorldX, h.WorldY, 600, .35 + options.Roughness * .4);
            var elevation = options.MountainRelief * (mask * (.85 * ridge + .15 * options.Roughness * small)
                + (1 - mask) * .08 * options.Roughness * small);
            // Drainage and slope calculations use continuous heights; optional quantization is applied last.
            map.Tiles[h] = new(h, Terrain.Clear, elevation);
        }
    }

    private static void Rivers(Battlefield map, int seed, double density)
    {
        if (density == 0) return;
        // Rivers run between hex corners along shared borders. Tile centres describe the banks,
        // not river endpoints; crossing from one tile centre to another crosses the river.
        var vertices = new Dictionary<RiverCorner, RiverVertex>();
        foreach (var tile in map.Tiles.Values) for (var corner = 0; corner < 6; corner++)
        {
            var key = RiverCorner.At(tile.Hex, corner);
            if (!vertices.TryGetValue(key, out var vertex)) vertices.Add(key, vertex = new());
            vertex.Height += tile.Elevation; vertex.TileCount++;
        }
        foreach (var h in map.Tiles.Keys) for (var d = 0; d < 3; d++)
        {
            var n = h.Neighbor(d); if (!map.Tiles.ContainsKey(n)) continue;
            var a = RiverCorner.At(h, (d + 5) % 6); var b = RiverCorner.At(h, d); var border = Edge.Between(h, n);
            vertices[a].Links.Add((b, border)); vertices[b].Links.Add((a, border));
        }
        // Priority flood fills depressions in the corner surface. Each corner drains through an
        // actual border segment to an earlier corner, ending where the border meets the map boundary.
        var queue = new PriorityQueue<RiverCorner, (double Height, int Y, int X)>(); var visited = new HashSet<RiverCorner>();
        var drainage = new Dictionary<RiverCorner, (RiverCorner Parent, Edge Border)>();
        var surface = new Dictionary<RiverCorner, double>(); var order = new List<RiverCorner>();
        var tie = Noise(seed, 6);
        foreach (var (key, vertex) in vertices)
        {
            vertex.Height = vertex.Height / vertex.TileCount + tie.Fractal(key.WorldX, key.WorldY, 450) * .00001;
            if (vertex.TileCount == 3) continue;
            visited.Add(key); surface[key] = vertex.Height;
            queue.Enqueue(key, (surface[key], key.Y, key.X));
        }
        while (queue.TryDequeue(out var corner, out _))
        {
            order.Add(corner);
            foreach (var (next, border) in vertices[corner].Links)
            {
                if (!visited.Add(next)) continue;
                drainage[next] = (corner, border); surface[next] = Math.Max(vertices[next].Height, surface[corner] + .00001);
                queue.Enqueue(next, (surface[next], next.Y, next.X));
            }
        }
        // Each tile contributes 1/6 of its area to each of its six corners. Accumulate integer
        // sixths to avoid rounding at the Stream/Creek thresholds; density still uses tile areas.
        var flow = vertices.ToDictionary(v => v.Key, v => v.Value.TileCount);
        foreach (var corner in order.AsEnumerable().Reverse())
            if (drainage.TryGetValue(corner, out var downstream)) flow[downstream.Parent] += flow[corner];
        var threshold = Math.Max(3, 12 / density) * 6;
        foreach (var corner in order)
        {
            if (flow[corner] < threshold || !drainage.TryGetValue(corner, out var downstream)) continue;
            map.Edges[downstream.Border] = new(River: flow[corner] >= threshold * 3 ? River.Creek : River.Stream);
        }
    }

    // Exact lattice coordinates shared by all tiles touching a corner; no floating point matching.
    private readonly record struct RiverCorner(int X, int Y)
    {
        public double WorldX => X * Hex.MetersPerHex / 2;
        public double WorldY => Y * Hex.MetersPerHex / (2 * Math.Sqrt(3));
        public static RiverCorner At(Hex hex, int corner)
        {
            var (dx, dy) = corner switch { 0 => (1, 1), 1 => (0, 2), 2 => (-1, 1), 3 => (-1, -1), 4 => (0, -2), _ => (1, -1) };
            return new(2 * hex.X + (hex.Y & 1) + dx, 3 * hex.Y + dy);
        }
    }
    private sealed class RiverVertex
    {
        public double Height;
        public int TileCount;
        public List<(RiverCorner Next, Edge Border)> Links { get; } = [];
    }

    private static Dictionary<Hex, int> WaterDistances(Battlefield map)
    {
        var distances = new Dictionary<Hex, int>(); var queue = new Queue<Hex>();
        var sources = map.Tiles.Keys.Where(h => map.Tiles[h].Terrain == Terrain.Water)
            .Concat(map.Edges.Where(e => e.Value.River != River.None).SelectMany(e => new[] { e.Key.A, e.Key.B })).Distinct();
        foreach (var h in sources) { distances[h] = 0; queue.Enqueue(h); }
        while (queue.TryDequeue(out var h)) for (var d = 0; d < 6; d++)
        {
            var n = h.Neighbor(d); if (map.Tiles.ContainsKey(n) && distances.TryAdd(n, distances[h] + 1)) queue.Enqueue(n);
        }
        return distances;
    }

    private static List<Hex> Settlements(Battlefield map, int seed, double density, Dictionary<Hex, int> waterDistance)
    {
        var count = (int)Math.Round(map.Tiles.Count / 600d * density); var towns = new List<Hex>(); var noise = Noise(seed, 7);
        var candidates = map.Tiles.Keys.Where(h => map.Tiles[h].Terrain != Terrain.Water)
            .OrderByDescending(h => noise.Fractal(h.WorldX, h.WorldY, 900) - Slope(map, h) * 2 + .2 / (1 + waterDistance.GetValueOrDefault(h, 20)))
            .ThenBy(h => h.Y).ThenBy(h => h.X);
        foreach (var h in candidates)
        {
            if (towns.Count >= count) break;
            if (towns.Any(t => t.Distance(h) < 900)) continue;
            towns.Add(h);
            foreach (var n in Enumerable.Range(0, 6).Select(h.Neighbor).Append(h))
                if (map.Tiles.TryGetValue(n, out var tile) && tile.Terrain != Terrain.Water && Slope(map, n) < .25)
                    map.Tiles[n] = tile with { Terrain = Terrain.Town };
            map.Tiles[h] = map.Tiles[h] with { Terrain = Terrain.Town };
        }
        return towns;
    }

    private static void Vegetation(Battlefield map, int seed, MapGenerationOptions options, List<Hex> towns, Dictionary<Hex, int> waterDistance)
    {
        var farmland = Noise(seed, 8); var forest = Noise(seed, 9); var moisture = Noise(seed, 10);
        var land = map.Tiles.Keys.Where(h => map.Tiles[h].Terrain == Terrain.Clear).ToArray();
        var fieldCount = (int)Math.Round(land.Length * options.FarmlandCoverage);
        foreach (var h in land.OrderByDescending(h => farmland.Fractal(h.WorldX, h.WorldY, 750) - Slope(map, h) * 2
            + .4 / (1 + waterDistance.GetValueOrDefault(h, 20))
            + (towns.Count == 0 ? 0 : 1 / (1 + towns.Min(t => t.Distance(h)) / 450))).ThenBy(h => h.Y).ThenBy(h => h.X).Take(fieldCount))
            map.Tiles[h] = map.Tiles[h] with { Terrain = Terrain.Field };
        var eligible = land.Where(h => map.Tiles[h].Terrain == Terrain.Clear).ToArray();
        var forestCount = (int)Math.Round(eligible.Length * options.ForestCoverage);
        foreach (var h in eligible.OrderByDescending(h => forest.Fractal(h.WorldX, h.WorldY, options.ForestScale, .35)
            + .12 * moisture.Fractal(h.WorldX, h.WorldY, 1800) + .06 / (1 + waterDistance.GetValueOrDefault(h, 20))
            - Math.Max(0, Slope(map, h) - .5) * .1).ThenBy(h => h.Y).ThenBy(h => h.X).Take(forestCount))
            map.Tiles[h] = map.Tiles[h] with { Terrain = Terrain.Forest };
    }

    private static Dictionary<Hex, Hex> Paths(Battlefield map, Hex start, Func<Hex, Hex, double> cost)
    {
        var queue = new PriorityQueue<Hex, (double Cost, int Y, int X)>(); var distance = new Dictionary<Hex, double> { [start] = 0 };
        var previous = new Dictionary<Hex, Hex>(); queue.Enqueue(start, (0, start.Y, start.X));
        while (queue.TryDequeue(out var h, out var priority))
        {
            if (priority.Cost > distance[h]) continue;
            for (var d = 0; d < 6; d++)
            {
                var n = h.Neighbor(d); if (!map.Tiles.ContainsKey(n)) continue;
                var next = priority.Cost + cost(h, n);
                if (distance.TryGetValue(n, out var old) && next >= old) continue;
                distance[n] = next; previous[n] = h; queue.Enqueue(n, (next, n.Y, n.X));
            }
        }
        return previous;
    }

    internal static void Connect(Battlefield map, Hex[] destinations)
    {
        if (destinations.Length < 2) return;
        var reached = new HashSet<Hex> { destinations[0] }; var queue = new Queue<Hex>(); queue.Enqueue(destinations[0]);
        while (queue.TryDequeue(out var current)) for (var d = 0; d < 6; d++)
        {
            var n = current.Neighbor(d);
            if (AiNavigation.LandConnection(map, current, n) && reached.Add(n)) queue.Enqueue(n);
        }
        if (destinations.All(reached.Contains)) return;
        var paths = Paths(map, destinations[0], (a, b) => AiNavigation.LandConnection(map, a, b) ? 1 : 1000);
        foreach (var destination in destinations.Skip(1)) for (var h = destination; paths.TryGetValue(h, out var parent); h = parent)
            if (!AiNavigation.LandConnection(map, h, parent))
                map.Edges[Edge.Between(h, parent)] = map.Feature(h, parent) with { Road = Road.Trail };
    }
}
