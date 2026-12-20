using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace Campaign3
{
    // Coordinates use (longitude, latitude). The graph and the chart artwork are baked
    // together from the project's coastline by Tools/Campaign/bake_world_chart.py.
    internal sealed class WorldSeaChart
    {
        readonly int width, height, scale;
        public float PolarLimit { get; }
        readonly byte[] ocean;
        readonly Vector2[] centers;
        readonly Dictionary<long, int> tiles = new();
        readonly int[] offsets, neighbors;
        readonly float[] costs;
        readonly SemaphoreSlim searchSlot = new(1, 1);
        readonly ConcurrentDictionary<(Vector2, Vector2), IReadOnlyList<Vector2>> portRoutes = new();
        readonly MinHeap heap = new();
        readonly double[] distance;
        readonly int[] parent, visited;
        int searchId;

        public WorldSeaChart(byte[] data)
        {
            using var stream = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            using var reader = new BinaryReader(stream);
            width = reader.ReadInt32();
            height = reader.ReadInt32();
            scale = reader.ReadInt32();
            int count = reader.ReadInt32(), edges = reader.ReadInt32();
            ocean = reader.ReadBytes(width * height / 8);
            centers = new Vector2[count];
            distance = new double[count];
            parent = new int[count];
            visited = new int[count];
            for (int i = 0; i < count; i++)
            {
                int x = reader.ReadUInt16(), y = reader.ReadUInt16(), side = reader.ReadUInt16();
                centers[i] = Geo(x + side * .5f, y + side * .5f);
                tiles.Add(Key(x, y, side), i);
            }
            offsets = new int[count + 1];
            var ends = new int[edges * 2];
            for (int i = 0; i < ends.Length; i++)
            {
                ends[i] = reader.ReadInt32();
                offsets[ends[i] + 1]++;
            }
            PolarLimit = reader.ReadSingle();
            for (int i = 1; i < offsets.Length; i++) offsets[i] += offsets[i - 1];
            var cursor = (int[])offsets.Clone();
            neighbors = new int[ends.Length];
            costs = new float[ends.Length];
            for (int i = 0; i < ends.Length; i += 2)
            {
                int a = ends[i], b = ends[i + 1];
                int ab = cursor[a]++, ba = cursor[b]++;
                neighbors[ab] = b;
                neighbors[ba] = a;
                costs[ab] = costs[ba] = (float)Miles(centers[a], centers[b]);
            }
        }

        static long Key(int x, int y, int side) => ((long)side << 32) | ((long)y << 16) | (uint)x;
        public static float Wrap(float lon) => lon >= -180 && lon < 180 ? lon : Mathf.Repeat(lon + 180, 360) - 180;
        public static float Delta(float from, float to) => Wrap(to - from);
        Vector2 Geo(float x, float y) => new(x / scale - 180, 90 - y / scale);
        Vector2 Grid(Vector2 p) => new((Wrap(p.x) + 180) * scale, (90 - p.y) * scale);
        bool Water(int x, int y)
        {
            if (y < 0 || y >= height) return false;
            x = (x % width + width) % width;
            int bit = y * width + x;
            return (ocean[bit >> 3] & (1 << (bit & 7))) != 0;
        }

        public Vector2 Approach(Vector2 proposed)
        {
            if (Mathf.Abs(proposed.y) >= PolarLimit)
                throw new InvalidDataException("Port entrance is beyond the polar navigation limit: " + proposed);
            var grid = Grid(proposed);
            int cx = Mathf.FloorToInt(grid.x), cy = Mathf.FloorToInt(grid.y);
            if (Water(cx, cy)) return proposed;
            // Never silently place an inland port on a different distant coast.
            float best = float.MaxValue;
            Vector2 result = default;
            for (int y = cy - 8; y <= cy + 8; y++)
            for (int x = cx - 8; x <= cx + 8; x++)
            {
                float d = (new Vector2(x + .5f, y + .5f) - grid).sqrMagnitude;
                if (d >= best || !Water(x, y)) continue;
                best = d;
                result = Geo(x + .5f, y + .5f);
            }
            if (best == float.MaxValue) throw new InvalidDataException("No ocean entrance near " + proposed);
            return result;
        }

        int Tile(Vector2 p)
        {
            if (Mathf.Abs(p.y) >= PolarLimit) return -1;
            Vector2 g = Grid(p);
            int x = Mathf.FloorToInt(g.x), y = Mathf.FloorToInt(g.y);
            for (int side = 1; side <= 64; side *= 2)
                if (tiles.TryGetValue(Key(x / side * side, y / side * side, side), out int id)) return id;
            return -1;
        }

        public static double Miles(Vector2 a, Vector2 b)
        {
            const double rad = Math.PI / 180;
            double dlat = Math.Sin((b.y - a.y) * rad / 2);
            double dlon = Math.Sin((b.x - a.x) * rad / 2);
            double h = dlat * dlat + Math.Cos(a.y * rad) * Math.Cos(b.y * rad) * dlon * dlon;
            return 2 * 3440.065 * Math.Asin(Math.Sqrt(Math.Min(1, h)));
        }

        public static Vector2 Along(Vector2 a, Vector2 b, double fraction) =>
            new(Wrap(a.x + Delta(a.x, b.x) * (float)fraction), Mathf.Lerp(a.y, b.y, (float)fraction));

        // Supercover traversal checks the cells actually crossed, including the two
        // neighbours of an exact corner. Checking endpoints alone can cut through islands.
        public bool Clear(Vector2 a, Vector2 b)
        {
            if (Mathf.Abs(a.y) >= PolarLimit || Mathf.Abs(b.y) >= PolarLimit) return false;
            Vector2 p = Grid(a), q = Grid(b);
            if (q.x - p.x > width / 2) q.x -= width;
            if (p.x - q.x > width / 2) q.x += width;
            int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
            int endX = Mathf.FloorToInt(q.x), endY = Mathf.FloorToInt(q.y);
            int sx = Math.Sign(q.x - p.x), sy = Math.Sign(q.y - p.y);
            double dx = sx == 0 ? double.PositiveInfinity : 1.0 / Math.Abs(q.x - p.x);
            double dy = sy == 0 ? double.PositiveInfinity : 1.0 / Math.Abs(q.y - p.y);
            double tx = sx == 0 ? dx : (sx > 0 ? x + 1 - p.x : p.x - x) * dx;
            double ty = sy == 0 ? dy : (sy > 0 ? y + 1 - p.y : p.y - y) * dy;
            while (Water(x, y))
            {
                if (x == endX && y == endY) return true;
                if (x == endX || (y != endY && ty < tx)) { y += sy; ty += dy; }
                else if (y == endY || tx < ty) { x += sx; tx += dx; }
                else
                {
                    if (!Water(x + sx, y) || !Water(x, y + sy)) return false;
                    x += sx; y += sy; tx += dx; ty += dy;
                }
            }
            return false;
        }

        public List<Vector2> Route(Vector2 start, Vector2 goal)
        {
            searchSlot.Wait();
            try { return FindRoute(start, goal, CancellationToken.None); }
            finally { searchSlot.Release(); }
        }

        // A chart serves all fleets. Dock-to-dock orders can share an immutable
        // result; a diversion at sea always starts at the fleet's exact position.
        public Task<IReadOnlyList<Vector2>> RouteToPortAsync(Vector2 start, ChartPort departure,
            ChartPort destination, CancellationToken token) =>
            RouteAsync(start, destination.Entrance, departure != null && start.Equals(departure.Entrance), token);

        public async Task<IReadOnlyList<Vector2>> RouteAsync(Vector2 start, Vector2 goal, bool cacheable, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            var key = (start, goal);
            if (cacheable && portRoutes.TryGetValue(key, out var hit)) return hit;
            await searchSlot.WaitAsync(token).ConfigureAwait(false);
            try
            {
                if (cacheable && portRoutes.TryGetValue(key, out hit)) return hit;
                var path = await Task.Run(() => FindRoute(start, goal, token), token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                if (path == null) return null;
                var result = path.AsReadOnly();
                if (cacheable) portRoutes[key] = result;
                return result;
            }
            finally { searchSlot.Release(); }
        }

        List<Vector2> FindRoute(Vector2 start, Vector2 goal, CancellationToken token)
        {
            int first = Tile(start), last = Tile(goal);
            if (first < 0 || last < 0) return null;
            if (Miles(start, goal) < 180 && Clear(start, goal)) return new() { goal };
            if (searchId == int.MaxValue) { Array.Clear(visited, 0, visited.Length); searchId = 0; }
            ++searchId;
            heap.Clear();
            visited[first] = searchId;
            distance[first] = 0;
            heap.Push(first, 0, 0);
            while (heap.Count > 0)
            {
                token.ThrowIfCancellationRequested();
                var entry = heap.Pop();
                int u = entry.id;
                if (entry.distance > distance[u]) continue;
                if (u == last) break;
                for (int i = offsets[u]; i < offsets[u + 1]; i++)
                {
                    int v = neighbors[i];
                    double d = distance[u] + costs[i];
                    if (visited[v] == searchId)
                    {
                        if (d == distance[v] && u < parent[v]) parent[v] = u;
                        if (d >= distance[v]) continue;
                    }
                    visited[v] = searchId;
                    parent[v] = u;
                    distance[v] = d;
                    // Keep the heuristic below sums of single-precision edge costs.
                    heap.Push(v, d, d + .99999 * Miles(centers[v], centers[last]));
                }
            }
            if (visited[last] != searchId) return null;
            var path = new List<Vector2> { goal };
            for (int v = last; ; v = parent[v])
            {
                path.Add(centers[v]);
                if (v == first) break;
            }
            path.Reverse();
            var result = new List<Vector2>();
            Vector2 from = start;
            for (int i = 0; i < path.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                int next = i;
                while (next + 1 < path.Count && Miles(from, path[next + 1]) < 180 &&
                       Clear(from, path[next + 1])) next++;
                if (!Clear(from, path[next])) return null;
                result.Add(path[next]);
                from = path[next];
                i = next;
            }
            return result;
        }

        sealed class MinHeap
        {
            readonly List<(int id, double distance, double priority)> items = new();
            public int Count => items.Count;
            public void Clear() => items.Clear();
            public void Push(int id, double distance, double priority)
            {
                int i = items.Count;
                items.Add(default);
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (items[parent].priority <= priority) break;
                    items[i] = items[parent];
                    i = parent;
                }
                items[i] = (id, distance, priority);
            }
            public (int id, double distance, double priority) Pop()
            {
                var head = items[0];
                var tail = items[items.Count - 1];
                items.RemoveAt(items.Count - 1);
                if (items.Count == 0) return head;
                int i = 0;
                while (i * 2 + 1 < items.Count)
                {
                    int child = i * 2 + 1;
                    if (child + 1 < items.Count && items[child + 1].priority < items[child].priority) child++;
                    if (items[child].priority >= tail.priority) break;
                    items[i] = items[child];
                    i = child;
                }
                items[i] = tail;
                return head;
            }
        }
    }
}
