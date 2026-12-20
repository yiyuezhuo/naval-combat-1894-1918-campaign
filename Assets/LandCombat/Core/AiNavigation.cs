namespace LandCombat.Core;

public sealed partial class Battle
{
    // Snapshot indices for one path query, sharing the exact movement formula with live actions.
    internal Func<Hex, Hex, double> PlanningMovement(LandUnit unit)
    {
        var occupation = OnMapUnits.Where(u => u.Id != unit.Id && IsVisible(unit.Side, u)).GroupBy(u => u.Position).ToDictionary(g => g.Key, g => g.ToArray());
        var known = KnownEnemyPositions(unit.Side);
        var enemies = OnMapUnits.Where(u => u.Side != unit.Side && IsVisible(unit.Side, u)).Select(u => u.Position).ToArray();
        var chain = CommandChain(unit);
        double Command(Hex from, Hex to)
        {
            if (unit.Side != ActiveSide || chain.Count == 0 || !enemies.Any(h => h.Distance(from) <= CommandEnemyDistance + 1e-6 || h.Distance(to) <= CommandEnemyDistance + 1e-6)) return 1;
            var first = chain[0]; var roll = commandRolls.GetValueOrDefault(first.Headquarters);
            var contribution = LinkStatus(unit, first.Headquarters, to) == CommandStatus.InCommand ? roll.Normal : roll.Disconnected;
            return 1 + Math.Clamp(contribution + chain.Skip(1).Sum(c => c.Contribution), 0, .25);
        }
        return (from, to) => MovementCostCore(unit, from, to, true, occupation, known, Command);
    }
    // Hypothetical queries use only the acting side's observations, never move live units.
    public bool PlanningLineOfSight(LandUnit unit, Hex origin, Hex target) =>
        TraceSight(AiNavigation.Proxy(unit, origin, unit.Formation), target, false, unit.Side).Clear;

    // Scoped to one action-free candidate pass; discard before any unit actions take place.
    internal Func<LandUnit, Hex, Hex, bool> PlanningSightSnapshot(int side)
    {
        var occupation = OnMapUnits.Where(u => IsVisible(side, u)).GroupBy(u => u.Position)
            .ToDictionary(g => g.Key, g => g.Select(u => u.Id).ToArray());
        var results = new Dictionary<(Hex Origin, Hex Target), SightTrace>();
        var exceptions = new Dictionary<(Hex Origin, Hex Target, Hex Excluded), bool>();
        return (unit, origin, target) =>
        {
            var proxy = AiNavigation.Proxy(unit, origin, unit.Formation);
            var key = (origin, target);
            if (!results.TryGetValue(key, out var trace))
                results[key] = trace = TraceSight(proxy, target, false, occupied: occupation.ContainsKey);
            // Removing this gun cannot invalidate a clear ray or a blocker elsewhere.
            if (trace.Clear || trace.Blocker != unit.Position &&
                !(trace.BlockedEdge is { } edge && (edge.A == unit.Position || edge.B == unit.Position))) return trace.Clear;
            if (!occupation.TryGetValue(unit.Position, out var occupants) || occupants.Length != 1 || occupants[0] != unit.Id) return false;
            var exception = (origin, target, unit.Position);
            if (exceptions.TryGetValue(exception, out var cached)) return cached;
            return exceptions[exception] = TraceSight(proxy, target, false,
                occupied: h => h != unit.Position && occupation.ContainsKey(h)).Clear;
        };
    }

    public double ExpectedFirepowerReduction(LandUnit attacker, LandUnit target)
        => Reduction(attacker, target, PreviewFire(attacker, target));

    internal double EstimateFirepowerReduction(LandUnit attacker, LandUnit target, int facing)
        => Reduction(attacker, target, PreviewFireCore(attacker, target, FireRate.Normal, false, facing));

    private double Reduction(LandUnit attacker, LandUnit target, FirePreview preview)
    {
        if (!preview.Allowed) return 0;
        var before = LandAi.Power(target);
        var remaining = 0d;
        var headquarters = DirectHeadquarters(target);
        var knownCommandDamage = headquarters is not null && !IsVisible(attacker.Side, headquarters) ? 1 : TacticalCommand(target).Damage;
        // Same damage/state formulas as combat; inexpensive deterministic quadrature for AI.
        const int samples = 64;
        for (var i = 0; i < samples; i++)
        {
            var loss = FireLoss(preview.Lethality, (i + .5) / samples, FireDensityMultiplier(target.Position));
            var floor = Math.Floor(loss); var fraction = loss - floor;
            for (var branch = 0; branch < 2; branch++)
            {
                var state = ResolveImpact(target, loss, (int)Math.Min(target.Strength, floor + branch), commandDamage: knownCommandDamage);
                var power = target.Routed || state.Strength == 0 || state.Morale <= 0 ? 0 :
                    target.Template.Lethality(FireRate.Normal, Hex.MetersPerHex) * state.Strength / target.Template.BaseStrength *
                    (1 - .5 * state.Suppression) * (.5 + .5 * state.Morale) * (1 - .5 * state.Fatigue);
                remaining += power * (branch == 0 ? 1 - fraction : fraction) / samples;
            }
        }
        return before - remaining;
    }
}

public sealed record AiPaths(Hex Origin, IReadOnlyDictionary<Hex, double> Costs, IReadOnlyDictionary<Hex, Hex> Previous)
{
    public IReadOnlyList<Hex> To(Hex destination)
    {
        if (!Costs.ContainsKey(destination)) return [];
        var path = new List<Hex> { destination };
        while (path[^1] != Origin) path.Add(Previous[path[^1]]);
        path.Reverse(); return path;
    }
}

public static class AiNavigation
{
    internal static LandUnit Proxy(LandUnit u, Hex at, Formation formation) => new()
    {
        Id = u.Id, Name = u.Name, ParentId = u.ParentId, Side = u.Side, Template = u.Template,
        Position = at, Formation = formation, Strength = u.Strength, Facing = u.Facing,
        Suppression = u.Suppression, Morale = u.Morale, Fatigue = u.Fatigue, Routed = u.Routed
    };

    // With a destination, only its route/cost is guaranteed final. Partial fields are never cached.
    public static AiPaths Paths(Battle battle, LandUnit unit, Formation formation, CancellationToken cancellation = default, Hex? destination = null)
    {
        cancellation.ThrowIfCancellationRequested();
        var cache = battle.NavigationCache(unit);
        if (cache.TryGetValue((unit, formation), out var cached)) return cached;
        var proxy = Proxy(unit, unit.Position, formation);
        var movementCost = battle.PlanningMovement(proxy);
        var costs = new Dictionary<Hex, double> { [unit.Position] = 0 };
        var previous = new Dictionary<Hex, Hex>();
        var queue = new PriorityQueue<Hex, (double, int, int)>(); queue.Enqueue(unit.Position, (0, unit.Position.Y, unit.Position.X));
        while (queue.TryDequeue(out var from, out var priority))
        {
            cancellation.ThrowIfCancellationRequested();
            var spent = priority.Item1;
            if (spent > costs[from] + 1e-8) continue;
            if (from == destination) break;
            for (var d = 0; d < 6; d++)
            {
                var to = from.Neighbor(d);
                var next = spent + movementCost(from, to);
                if (!double.IsFinite(next) || costs.TryGetValue(to, out var old) && next >= old - 1e-8) continue;
                costs[to] = next; previous[to] = from; queue.Enqueue(to, (next, to.Y, to.X));
            }
        }
        var result = new AiPaths(unit.Position, costs, previous);
        if (destination is null) cache[(unit, formation)] = result;
        return result;
    }

    public static bool LandConnection(Battlefield map, Hex from, Hex to)
    {
        if (!map.Tiles.ContainsKey(from) || !map.Tiles.ContainsKey(to)) return false;
        var edge = map.Feature(from, to);
        return edge.Road != Road.None || (map.Tiles[from].Terrain != Terrain.Water && map.Tiles[to].Terrain != Terrain.Water && edge.River != River.Creek);
    }

    public static List<HashSet<Hex>> Components(IEnumerable<Hex> cells, Func<Hex, Hex, bool>? connection = null)
    {
        var remaining = cells.ToHashSet(); var result = new List<HashSet<Hex>>();
        foreach (var start in remaining.OrderBy(h => h.Y).ThenBy(h => h.X).ToArray())
        {
            if (!remaining.Remove(start)) continue;
            var component = new HashSet<Hex> { start }; var queue = new Queue<Hex>(); queue.Enqueue(start);
            while (queue.TryDequeue(out var h))
                for (var d = 0; d < 6; d++)
                {
                    var n = h.Neighbor(d);
                    if (remaining.Contains(n) && (connection is null || connection(h, n)))
                    { remaining.Remove(n); component.Add(n); queue.Enqueue(n); }
                }
            result.Add(component);
        }
        return result.OrderByDescending(c => c.Count).ThenBy(c => c.Min(h => h.Y)).ThenBy(c => c.Min(h => h.X)).ToList();
    }
}
