namespace LandCombat.Core;

public enum AiOverlay { None, Voronoi, FriendlyPower, EnemyPower, FriendlyDistance, EnemyDistance, Engagements }
public sealed record VoronoiCell(Objective? Nearest, Objective? Second);
public sealed record AiInfluence(double FriendlyPower, double EnemyPower, double FriendlyDistance, double EnemyDistance);
public sealed class EngagementZone(int id, string name, HashSet<Hex> cells)
{
    public int Id { get; } = id;
    public string Name { get; } = name;
    public HashSet<Hex> Cells { get; internal set; } = cells;
    public double FriendlyPower { get; internal set; }
    public double EnemyPower { get; internal set; }
}

/// <summary>Static objective geometry and side-specific current-observation analysis.</summary>
public sealed class AiMap
{
    private readonly Battle battle;
    private int nextZoneId = 1;
    public int Side { get; }
    public IReadOnlyDictionary<Hex, VoronoiCell> Voronoi { get; }
    public IReadOnlyDictionary<Hex, AiInfluence> Influence { get; private set; } = new Dictionary<Hex, AiInfluence>();
    public IReadOnlyList<EngagementZone> Zones { get; private set; } = [];
    public IReadOnlyDictionary<int, int> Redirects { get; private set; } = new Dictionary<int, int>();
    public LandUnit[] Enemies { get; private set; } = [];
    public LandUnit[] Friends { get; private set; } = [];
    private Dictionary<Hex, EngagementZone> zoneAt = [];
    public EngagementZone? At(Hex hex) => zoneAt.GetValueOrDefault(hex);

    public AiMap(Battle battle, int side)
    {
        this.battle = battle; Side = side;
        Voronoi = battle.Map.Tiles.Keys.ToDictionary(h => h, h =>
        {
            var nearest = battle.Objectives.OrderBy(o => h.Steps(o.Position)).ThenBy(o => o.Position.Y)
                .ThenBy(o => o.Position.X).ThenBy(o => o.Name, StringComparer.Ordinal).Take(2).ToArray();
            return new VoronoiCell(nearest.FirstOrDefault(), nearest.Skip(1).FirstOrDefault());
        });
    }

    public void Refresh(bool influence = false, CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        Friends = battle.OnMapUnits.Where(u => u.Side == Side).OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
        Enemies = battle.OnMapUnits.Where(u => u.Side != Side && battle.IsVisible(Side, u)).OrderBy(u => u.Id, StringComparer.Ordinal).ToArray();
        var potential = new HashSet<Hex>();
        foreach (var enemy in Enemies)
        {
            cancellation.ThrowIfCancellationRequested();
            var reached = new HashSet<Hex> { enemy.Position }; var queue = new Queue<Hex>(); queue.Enqueue(enemy.Position);
            while (queue.TryDequeue(out var h))
            {
                potential.Add(h);
                for (var d = 0; d < 6; d++)
                {
                    var n = h.Neighbor(d);
                    if (!reached.Contains(n) && n.Distance(enemy.Position) <= 1000 && AiNavigation.LandConnection(battle.Map, h, n))
                    { reached.Add(n); queue.Enqueue(n); }
                }
            }
        }
        var components = AiNavigation.Components(potential, (a, b) => AiNavigation.LandConnection(battle.Map, a, b));
        // Each old zone nominates only its largest surviving child. Merges keep the largest old zone.
        var nominations = Zones.Select(z => (Zone: z, Child: components.Select((c, i) => (Index: i, Overlap: c.Count(z.Cells.Contains), Size: c.Count))
            .Where(c => c.Overlap > 0).OrderByDescending(c => c.Size).ThenBy(c => c.Index).Select(c => (int?)c.Index).FirstOrDefault())).ToArray();
        var redirects = new Dictionary<int, int>(); var updated = new List<EngagementZone>();
        for (var i = 0; i < components.Count; i++)
        {
            var old = nominations.Where(n => n.Child == i).Select(n => n.Zone).OrderByDescending(z => z.Cells.Count).ThenBy(z => z.Id).ToArray();
            var zone = old.FirstOrDefault() ?? NewZone(components[i]);
            foreach (var merged in old) redirects[merged.Id] = zone.Id;
            // Delay mutation until after all merge winners have been chosen.
            updated.Add(new(zone.Id, zone.Name, components[i])
            {
                FriendlyPower = Friends.Where(u => components[i].Contains(u.Position)).Sum(LandAi.Power),
                EnemyPower = Enemies.Where(u => components[i].Contains(u.Position)).Sum(LandAi.Power)
            });
        }
        Zones = updated.OrderBy(z => z.Id).ToArray(); Redirects = redirects;
        zoneAt = Zones.SelectMany(z => z.Cells.Select(h => (Hex: h, Zone: z))).ToDictionary(x => x.Hex, x => x.Zone);
        if (influence)
            Influence = battle.Map.Tiles.Keys.ToDictionary(h => h, h => new AiInfluence(
                Friends.Where(u => h.Distance(u.Position) <= 1000).Sum(LandAi.Power),
                Enemies.Where(u => h.Distance(u.Position) <= 1000).Sum(LandAi.Power),
                Friends.Select(u => (double)h.Steps(u.Position)).DefaultIfEmpty(double.PositiveInfinity).Min(),
                Enemies.Select(u => (double)h.Steps(u.Position)).DefaultIfEmpty(double.PositiveInfinity).Min()));
    }

    private EngagementZone NewZone(HashSet<Hex> cells)
    {
        var id = nextZoneId++;
        var center = new Hex((int)Math.Round(cells.Average(h => h.X)), (int)Math.Round(cells.Average(h => h.Y)));
        var anchor = battle.Objectives.OrderBy(o => cells.Contains(o.Position) ? 0 : 1).ThenBy(o => center.Steps(o.Position))
            .ThenBy(o => o.Position.Y).ThenBy(o => o.Position.X).FirstOrDefault();
        string name;
        if (anchor is not null)
            name = anchor.Name + (cells.Contains(anchor.Position) ? "" : Direction(center.X - anchor.Position.X, center.Y - anchor.Position.Y));
        else
        {
            var tiles = battle.Map.Tiles.Keys;
            var x = Math.Clamp(3 * (center.X - tiles.Min(h => h.X)) / Math.Max(1, tiles.Max(h => h.X) - tiles.Min(h => h.X) + 1), 0, 2);
            var y = Math.Clamp(3 * (center.Y - tiles.Min(h => h.Y)) / Math.Max(1, tiles.Max(h => h.Y) - tiles.Min(h => h.Y) + 1), 0, 2);
            name = new[,] { { "北西", "北部", "北東" }, { "西部", "中央", "東部" }, { "南西", "南部", "南東" } }[y, x];
        }
        return new(id, $"{name} {id}", cells);
    }
    private static string Direction(int x, int y) => (Math.Sign(x), Math.Sign(y)) switch
    {
        (-1, -1) => "北西", (0, -1) => "北", (1, -1) => "北東", (-1, 0) => "西", (1, 0) => "東",
        (-1, 1) => "南西", (0, 1) => "南", (1, 1) => "南東", _ => ""
    };

    /// <summary>Geometric depth is computed before filtering water/unreachable cells.</summary>
    public IReadOnlyDictionary<Hex, int> DefenseDepth(Objective objective)
    {
        var result = new Dictionary<Hex, int>();
        if (battle.Objectives.Count < 2 || objective.Owner != Side) return result;
        foreach (var other in battle.Objectives.Where(o => o.Owner != Side))
        {
            var sector = Voronoi.Where(p => p.Value.Nearest == objective && p.Value.Second == other).Select(p => p.Key).ToHashSet();
            var boundary = Voronoi.Where(p => p.Value.Nearest == objective && Enumerable.Range(0, 6)
                .Any(d => Voronoi.GetValueOrDefault(p.Key.Neighbor(d))?.Nearest == other)).Select(p => p.Key).ToArray();
            foreach (var h in sector.Union(boundary))
            {
                if (boundary.Length == 0) continue;
                var depth = boundary.Min(h.Steps);
                if (!result.TryGetValue(h, out var old) || depth < old) result[h] = depth;
            }
        }
        return result;
    }

    // Split frontage into connected pieces, apportion slots by length, then sample a stable traversal evenly.
    public static IReadOnlyList<Hex> Spread(IEnumerable<Hex> cells, int count)
    {
        var parts = AiNavigation.Components(cells); var selected = new List<Hex>();
        var quotas = new int[parts.Count];
        for (var assigned = 0; assigned < Math.Min(count, parts.Sum(p => p.Count)); assigned++)
        {
            var i = Enumerable.Range(0, parts.Count).Where(i => quotas[i] < parts[i].Count)
                .OrderByDescending(i => (double)parts[i].Count / (quotas[i] + 1)).ThenBy(i => i).First();
            quotas[i]++;
        }
        for (var i = 0; i < parts.Count; i++)
        {
            if (quotas[i] == 0) continue;
            var part = parts[i];
            if (quotas[i] == 1)
            {
                selected.Add(part.OrderBy(h => part.Sum(p => (long)h.Steps(p))).ThenBy(h => h.Y).ThenBy(h => h.X).First());
                continue;
            }
            IEnumerable<Hex> Neighbors(Hex h) => Enumerable.Range(0, 6).Select(h.Neighbor).Where(part.Contains);
            var start = part.OrderBy(h => Neighbors(h).Count()).ThenBy(h => h.Y).ThenBy(h => h.X).First();
            var stack = new Stack<Hex>(); var seen = new HashSet<Hex>(); var ordered = new List<Hex>(); stack.Push(start);
            while (stack.TryPop(out var h))
            {
                if (!seen.Add(h)) continue;
                ordered.Add(h);
                foreach (var n in Neighbors(h).OrderByDescending(h => h.Y).ThenByDescending(h => h.X)) stack.Push(n);
            }
            for (var slot = 0; slot < quotas[i]; slot++)
                selected.Add(ordered[(int)Math.Round((double)slot * (ordered.Count - 1) / (quotas[i] - 1))]);
        }
        return selected;
    }
}
