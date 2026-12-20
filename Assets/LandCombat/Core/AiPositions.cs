namespace LandCombat.Core;

public sealed partial class LandAi
{
    private readonly Dictionary<string, Hex> defensePositions = new(StringComparer.Ordinal);
    private string? defenseSignature;

    private bool Deployable(Hex h) => battle.Map.Tiles.TryGetValue(h, out var tile) && tile.Terrain != Terrain.Water;
    private bool Fits(LandUnit unit, Hex hex, IReadOnlyDictionary<LandUnit, Hex> placements, HashSet<LandUnit> moving)
    {
        var others = Map.Friends.Where(u => u != unit && !moving.Contains(u) && u.Position == hex)
            .Concat(placements.Where(p => p.Key != unit && p.Value == hex).Select(p => p.Key));
        return others.Sum(u => u.Strength) + unit.Strength <= 1000 && others.Sum(u => u.Guns) + unit.Guns <= 12 + 1e-8;
    }

    private Dictionary<LandUnit, Hex> FillLine(LandUnit[] units, IReadOnlyDictionary<Hex, int> depths, bool spread)
    {
        var result = new Dictionary<LandUnit, Hex>(); var remaining = units.Where(Usable).ToHashSet(); var moving = remaining.ToHashSet();
        var paths = remaining.ToDictionary(u => u, u => AiNavigation.Paths(battle, u, Formation.Deployed, cancellation));
        foreach (var row in depths.Where(p => Deployable(p.Key)).GroupBy(p => p.Value).OrderBy(g => g.Key))
        {
            var candidates = row.Select(p => p.Key).Where(h => remaining.Any(u => paths[u].Costs.ContainsKey(h))).ToArray();
            var slots = spread ? AiMap.Spread(candidates, Math.Min(remaining.Count, candidates.Length)) : candidates;
            // Only VP defense spreads units across the frontage before reinforcing.
            // Engagements fill nearby cells to strength 200 before searching farther.
            foreach (var reinforce in spread ? new[] { false, true } : new[] { true })
            {
                while (remaining.Count > 0)
                {
                    var open = slots.Where(h => result.Where(p => p.Value == h).Sum(p => p.Key.Strength) < (reinforce ? 200 : 1)).ToArray();
                    var pairs = remaining.SelectMany(u => open.Where(h => paths[u].Costs.ContainsKey(h) && Fits(u, h, result, moving))
                        .Select(h => (Unit: u, Hex: h, Distance: u.Position.Steps(h))));
                    var chosen = pairs.OrderBy(p => p.Distance).ThenBy(p => p.Unit.Id, StringComparer.Ordinal).ThenBy(p => p.Hex.Y).ThenBy(p => p.Hex.X).FirstOrDefault();
                    if (chosen.Unit is null) break;
                    result[chosen.Unit] = chosen.Hex; remaining.Remove(chosen.Unit);
                }
            }
            if (remaining.Count == 0) break;
        }
        return result;
    }

    private void PrepareDefense()
    {
        var signature = string.Join(";", orders.Where(p => p.Value.Kind == AiTaskKind.Defend).OrderBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => $"{p.Key}:{p.Value.Objective?.Position}"));
        if (signature == defenseSignature) return;
        defenseSignature = signature;
        defensePositions.Clear();
        foreach (var objective in battle.Objectives.Where(o => o.Owner == Side))
        {
            var units = Map.Friends.Where(u => Usable(u) && orders.GetValueOrDefault(u.ParentId) is { Kind: AiTaskKind.Defend } order && order.Objective == objective).ToArray();
            if (units.Length == 0) continue;
            var depths = Map.DefenseDepth(objective);
            if (depths.Count == 0) continue;
            foreach (var p in FillLine(units.Where(Line).ToArray(), depths, spread: true)) defensePositions[p.Key.Id] = p.Value;
            var support = units.Where(u => u.Template.IsArtillery).ToArray();
            var placement = new Dictionary<LandUnit, Hex>(); var moving = support.ToHashSet();
            var paths = support.ToDictionary(u => u, u => AiNavigation.Paths(battle, u, Formation.Travel, cancellation));
            var valid = depths.Where(p => Deployable(p.Key) && support.Any(u => paths[u].Costs.ContainsKey(p.Key))).ToArray();
            if (valid.Length == 0) continue;
            var preferred = Math.Min(4, valid.Max(p => p.Value));
            var remaining = support.ToHashSet();
            var rows = valid.GroupBy(p => p.Value).OrderBy(g => g.Key == preferred ? 0 : g.Key > preferred ? 1 : 2)
                .ThenBy(g => g.Key >= preferred ? g.Key : -g.Key);
            foreach (var row in rows)
            {
                var slots = AiMap.Spread(row.Select(p => p.Key), row.Count());
                foreach (var h in slots)
                {
                    var u = remaining.Where(u => paths[u].Costs.ContainsKey(h) && Fits(u, h, placement, moving))
                        .OrderBy(u => u.Position.Steps(h)).ThenBy(u => u.Id, StringComparer.Ordinal).FirstOrDefault();
                    if (u is null) continue;
                    placement[u] = h; remaining.Remove(u);
                }
                if (remaining.Count == 0) break;
            }
            foreach (var u in remaining)
            {
                var h = paths[u].Costs.Keys.Where(h => Deployable(h) && Fits(u, h, placement, moving))
                    .OrderBy(h => h.Steps(objective.Position)).ThenBy(h => h.Y).ThenBy(h => h.X).Select(h => (Hex?)h).FirstOrDefault();
                if (h is { } at) placement[u] = at;
            }
            foreach (var p in placement) defensePositions[p.Key.Id] = p.Value;
        }
        PublishPositions(Map.Friends.Where(u => defensePositions.ContainsKey(u.Id))
            .Select(u => new KeyValuePair<LandUnit, Hex>(u, defensePositions[u.Id])), "Defend",
            Map.Friends.Where(u => Usable(u) && orders.GetValueOrDefault(u.ParentId)?.Kind == AiTaskKind.Defend));
    }

    private IEnumerable<AiStep> Strategic(LandUnit unit)
    {
        // Bound task changes by the finite objective set; waiting/failed movement never spins.
        for (var attempts = 0; attempts <= battle.Objectives.Count && Usable(unit); attempts++)
        {
            var order = Order(unit);
            if (Zone(unit) is not null) break;
            if (order.Kind == AiTaskKind.Capture && order.Objective is { } target)
            {
                foreach (var step in FormationTo(unit, Formation.Travel)) yield return step;
                if (unit.Formation != Formation.Travel || !Usable(unit)) break;
                var destination = target.Position;
                if (unit.Template.IsArtillery)
                {
                    var rear = Members(unit.ParentId).Where(u => Line(u) && Ready(u)).OrderByDescending(u => u.Position.Steps(target.Position)).ThenBy(u => u.Id, StringComparer.Ordinal).FirstOrDefault();
                    if (rear is not null) destination = rear.Position;
                }
                PublishPosition(unit, destination, "Capture");
                var before = unit.Position;
                foreach (var step in Walk(unit, destination, true)) yield return step;
                if (Map.At(unit.Position) is not null)
                { foreach (var step in FormationTo(unit, Formation.Deployed)) yield return step; break; }
                if (target.Owner != Side || unit.Position == before || unit.Minutes <= 0) break;
                continue;
            }
            if (order.Kind == AiTaskKind.Defend && order.Objective is { })
            {
                PrepareDefense();
                if (!defensePositions.TryGetValue(unit.Id, out var destination)) break;
                PublishPosition(unit, destination, "Defend");
                if (unit.Position != destination)
                {
                    foreach (var step in FormationTo(unit, Formation.Travel)) yield return step;
                    foreach (var step in Walk(unit, destination, true)) yield return step;
                }
                if (unit.Position == destination || Map.At(unit.Position) is not null)
                {
                    foreach (var step in FormationTo(unit, Formation.Deployed)) yield return step;
                    var enemyObjective = Map.Voronoi.GetValueOrDefault(destination)?.Second;
                    if (Map.At(unit.Position) is null && enemyObjective is not null)
                    {
                        var facing = Enumerable.Range(0, 6).OrderBy(d => unit.Position.Neighbor(d).Distance(enemyObjective.Position)).First();
                        foreach (var step in Face(unit, facing)) yield return step;
                    }
                    foreach (var step in Shoot(unit)) yield return step;
                }
            }
            break;
        }
    }

    private IEnumerable<AiStep> LineActions()
    {
        foreach (var unit in Map.Friends.Where(Line).ToArray())
        {
            if (!Usable(unit) || Zone(unit) is not { } zone || Map.At(unit.Position) is not null) continue;
            foreach (var step in FormationTo(unit, Formation.Travel)) yield return step;
            var paths = AiNavigation.Paths(battle, unit, unit.Formation, cancellation);
            var target = zone.Cells.Where(paths.Costs.ContainsKey).OrderBy(unit.Position.Steps).ThenBy(h => paths.Costs[h])
                .ThenBy(h => h.Y).ThenBy(h => h.X).Select(h => (Hex?)h).FirstOrDefault();
            if (target is { } at)
            { PublishPosition(unit, at, "Engage"); foreach (var step in Walk(unit, at, true)) yield return step; }
        }
        foreach (var unit in Map.Friends.Where(u => Line(u) && Usable(u) && Map.At(u.Position) is not null).ToArray())
            foreach (var step in FormationTo(unit, Formation.Deployed)) yield return step;
        foreach (var zone in Map.Zones.ToArray())
        {
            var enemies = Map.Enemies.Where(e => zone.Cells.Contains(e.Position)).ToArray();
            if (enemies.Length == 0) continue;
            var units = Map.Friends.Where(u => Line(u) && Usable(u) && u.Formation == Formation.Deployed && Map.At(u.Position)?.Id == zone.Id).ToArray();
            var depths = zone.Cells.Where(h => !enemies.Any(e => e.Position == h)).ToDictionary(h => h, h => enemies.Min(e => h.Steps(e.Position)) - 1);
            var positions = FillLine(units, depths, spread: false);
            PublishPositions(positions, "Frontline", units);
            foreach (var p in positions.OrderBy(p => p.Key.Id, StringComparer.Ordinal))
            {
                foreach (var step in Walk(p.Key, p.Value, false, true)) yield return step;
                foreach (var step in Face(p.Key, BestFacing(p.Key, p.Key.Position))) yield return step;
            }
        }
    }

    private IEnumerable<AiStep> SupportActions()
    {
        var units = Map.Friends.Where(u => u.Template.IsArtillery && Usable(u) && Zone(u) is not null).ToArray();
        var moving = units.ToHashSet(); var placements = new Dictionary<LandUnit, Hex>();
        var candidates = new List<(LandUnit Unit, Hex Hex, double Score)>();
        var sight = battle.PlanningSightSnapshot(Side);
        foreach (var unit in units)
        {
            var zone = Zone(unit)!;
            var targets = Map.Enemies.Where(e => zone.Cells.Contains(e.Position)).ToArray();
            if (targets.Length == 0) continue;
            var paths = AiNavigation.Paths(battle, unit, Formation.Travel, cancellation);
            var count = 0;
            foreach (var h in paths.Costs.Keys.Where(Deployable))
            {
                cancellation.ThrowIfCancellationRequested();
                if (++count % 32 == 0) yield return new("PlanSupport", unit.Id);
                var inSight = targets.Where(e => unit.Template.Weapons.Any(w => h.Distance(e.Position) <= w.Weapon.EffectiveRange) && sight(unit, h, e.Position)).ToArray();
                if (inSight.Length == 0) continue;
                var opportunities = Enumerable.Range(0, 6).Max(f => inSight.Count(e => Battle.InFiringArc(h, f, e.Position)));
                var front = Map.Enemies.Select(e => h.Steps(e.Position)).DefaultIfEmpty(int.MaxValue).Min();
                var score = -Math.Max(0, 5 - front) - .5 * inSight.Min(e => h.Steps(e.Position)) + Math.Sqrt(opportunities) - unit.Position.Steps(h);
                candidates.Add((unit, h, score));
            }
        }
        foreach (var p in candidates.OrderByDescending(p => p.Score).ThenBy(p => p.Unit.Position == p.Hex ? 0 : 1)
            .ThenBy(p => p.Unit.Id, StringComparer.Ordinal).ThenBy(p => p.Hex.Y).ThenBy(p => p.Hex.X))
            if (!placements.ContainsKey(p.Unit) && Fits(p.Unit, p.Hex, placements, moving)) placements[p.Unit] = p.Hex;
        PublishPositions(placements, "Artillery", units);
        foreach (var unit in units)
        {
            if (!Usable(unit)) continue;
            if (placements.TryGetValue(unit, out var target) && unit.Position != target)
            {
                foreach (var step in FormationTo(unit, Formation.Travel)) yield return step;
                if (unit.Formation == Formation.Travel) foreach (var step in Walk(unit, target, false)) yield return step;
            }
            if (!placements.TryGetValue(unit, out var assigned) || unit.Position == assigned)
                foreach (var step in FormationTo(unit, Formation.Deployed)) yield return step;
            if (!Usable(unit) || unit.Formation != Formation.Deployed || unit.Fired) continue;
            // Choose the best target among all orientations affordable now; long-term score has no setup-time cost.
            var shot = Map.Enemies.Where(e => unit.Template.Weapons.Any(w => unit.Position.Distance(e.Position) <= w.Weapon.EffectiveRange) && battle.PlanningLineOfSight(unit, unit.Position, e.Position))
                .SelectMany(e => Enumerable.Range(0, 6).Where(f => Battle.InFiringArc(unit.Position, f, e.Position) && TurnCost(unit, f) <= unit.Minutes + 1e-8)
                    .Select(f => (Enemy: e, Facing: f, Power: ExpectedAfterTurning(unit, e, f))))
                .OrderByDescending(p => p.Power).ThenBy(p => TurnCost(unit, p.Facing)).ThenBy(p => p.Enemy.Id, StringComparer.Ordinal).FirstOrDefault();
            if (shot.Enemy is not null) foreach (var step in Face(unit, shot.Facing)) yield return step;
            foreach (var step in Shoot(unit)) yield return step;
        }
    }

    private double ExpectedAfterTurning(LandUnit unit, LandUnit enemy, int facing) =>
        battle.EstimateFirepowerReduction(unit, enemy, facing);

    private int HeadquartersDepth(LandUnit unit)
    {
        var depth = 0; var seen = new HashSet<string>(); var parent = unit.ParentId;
        while (seen.Add(parent) && battle.Organizations.FirstOrDefault(o => o.Id == parent) is { } org)
        { depth++; parent = org.ParentId ?? ""; }
        return depth;
    }
    private IEnumerable<AiStep> HeadquartersActions()
    {
        foreach (var unit in Map.Friends.Where(u => u.Template.Type == UnitType.HeadQuarter).OrderByDescending(HeadquartersDepth).ThenBy(u => u.Id, StringComparer.Ordinal).ToArray())
        {
            if (!Usable(unit)) continue;
            var lower = Map.Friends.Where(u => u != unit && battle.DirectHeadquarters(u) == unit).ToArray();
            var order = Order(unit);
            var paths = AiNavigation.Paths(battle, unit, Formation.Travel, cancellation);
            Hex? destination;
            if (order.Kind == AiTaskKind.Capture && order.Objective is { } target && Map.At(unit.Position) is null)
            {
                var line = Members(unit.ParentId).Where(u => Line(u) && Ready(u)).ToArray();
                var limit = line.Length == 0 ? 0 : line.Min(u => u.Position.Distance(target.Position)) + 300;
                destination = paths.Costs.Keys.Where(h => h.Distance(target.Position) + 1e-8 >= limit)
                    .OrderBy(h => h.Steps(target.Position)).ThenBy(h => paths.Costs[h]).Select(h => (Hex?)h).FirstOrDefault();
            }
            else
            {
                var defense = order.Kind == AiTaskKind.Defend && order.Objective is { } point && Map.At(unit.Position) is null ? Map.DefenseDepth(point) : null;
                if (defense is { Count: 0 }) continue;
                double Score(Hex h)
                {
                    var coverage = lower.Sum(u => h.Distance(u.Position) <= battle.CommandRadius(unit) ? 1 : h.Distance(u.Position) <= battle.CommandRadius(unit) + 1000 ? .5 : 0);
                    var distance = defense is not null ? defense.GetValueOrDefault(h, 0) : Map.Enemies.Select(e => h.Steps(e.Position)).DefaultIfEmpty(5).Min();
                    // Boundary depth zero is the first line, whereas enemy distance one is the first contact line.
                    if (defense is not null) distance++;
                    return coverage * Math.Clamp(distance / 5d, 0, 1);
                }
                destination = paths.Costs.Keys.Where(h => defense is null || defense.ContainsKey(h))
                    .OrderByDescending(Score).ThenBy(h => h == unit.Position ? 0 : 1).ThenBy(h => paths.Costs[h])
                    .ThenBy(h => h.Y).ThenBy(h => h.X).Select(h => (Hex?)h).FirstOrDefault();
            }
            if (destination is { } planned) PublishPosition(unit, planned, "Headquarters");
            if (destination is { } at && at != unit.Position)
            {
                foreach (var step in FormationTo(unit, Formation.Travel)) yield return step;
                foreach (var step in Walk(unit, at, order.Kind == AiTaskKind.Capture)) yield return step;
            }
        }
    }
}
