namespace LandCombat.Core;

public sealed record DeploymentArea(int MinX, int MinY, int MaxX, int MaxY, int Facing)
{
    public bool Contains(Hex h) => h.X >= MinX && h.X <= MaxX && h.Y >= MinY && h.Y <= MaxY;
}
public sealed record DeploymentOptions(DeploymentArea SideA, DeploymentArea SideB, int? Side = null, string? OrganizationId = null);
public sealed record DeploymentPosition(string UnitId, Hex Position, int Facing, Formation Formation);
public sealed record DeploymentIssue(string UnitId, string Code);
public sealed class DeploymentPlan
{
    internal string ScenarioSnapshot { get; }
    internal string EquipmentSnapshot { get; }
    public IReadOnlyList<DeploymentPosition> Positions { get; }
    public IReadOnlyList<DeploymentIssue> Unplaced { get; }
    public IReadOnlyList<DeploymentIssue> Warnings { get; }
    internal DeploymentPlan(ScenarioDocument s, EquipmentDocument e, List<DeploymentPosition> positions, List<DeploymentIssue> unplaced, List<DeploymentIssue> warnings)
    {
        ScenarioSnapshot = DocumentStore.Serialize(s); EquipmentSnapshot = DocumentStore.Serialize(e);
        Positions = positions.AsReadOnly(); Unplaced = unplaced.AsReadOnly(); Warnings = warnings.AsReadOnly();
    }
}

/// <summary>Deterministic editor planning. Never moves existing units or consumes simulation randomness.</summary>
public static class AutoDeployment
{
    public static DeploymentOptions Defaults(MapDocument map)
    {
        var minX = map.Tiles.Min(t => t.X); var maxX = map.Tiles.Max(t => t.X);
        var minY = map.Tiles.Min(t => t.Y); var maxY = map.Tiles.Max(t => t.Y);
        if (maxX - minX >= (maxY - minY) * Math.Sqrt(3) / 2)
        {
            var depth = (int)((maxX - minX) * .3);
            return new(new(minX, minY, minX + depth, maxY, 0), new(maxX - depth, minY, maxX, maxY, 3));
        }
        var rows = (int)((maxY - minY) * .3);
        return new(new(minX, minY, maxX, minY + rows, 1), new(minX, maxY - rows, maxX, maxY, 4));
    }

    public static void Apply(ScenarioDocument scenario, EquipmentDocument equipment, DeploymentPlan plan)
    {
        // A stale preview is rejected before the first mutation, including changes to terrain/equipment.
        if (DocumentStore.Serialize(scenario) != plan.ScenarioSnapshot || DocumentStore.Serialize(equipment) != plan.EquipmentSnapshot)
            throw new InvalidOperationException("DeploymentStale");
        var units = scenario.Units.ToDictionary(u => u.Id);
        foreach (var p in plan.Positions)
        {
            var unit = units[p.UnitId]; unit.X = p.Position.X; unit.Y = p.Position.Y;
            unit.Facing = p.Facing; unit.Formation = p.Formation; unit.State = UnitState.OnMap;
        }
    }

    public static DeploymentPlan Plan(ScenarioDocument scenario, EquipmentDocument equipment, DeploymentOptions options)
    {
        foreach (var area in new[] { options.SideA, options.SideB })
            if (area.MinX > area.MaxX || area.MinY > area.MaxY || area.Facing is < 0 or > 5) throw new ArgumentException("DeploymentInvalidArea");
        if (options.Side is < 0 or > 1) throw new ArgumentException("DeploymentInvalidArea");
        var map = scenario.Map.Build();
        var organizations = scenario.Organizations.ToDictionary(o => o.Id);
        var templates = equipment.ResolveTemplates();
        var placed = new List<DeploymentPosition>(); var unplaced = new List<DeploymentIssue>(); var warnings = new List<DeploymentIssue>();
        var positions = scenario.Units.Where(u => u.State == UnitState.OnMap).ToDictionary(u => u.Id, u => new Hex(u.X, u.Y));
        var occupied = positions.Values.ToHashSet();
        var byId = scenario.Units.ToDictionary(u => u.Id);
        var paths = new Dictionary<string, string[]>();
        foreach (var u in scenario.Units)
        {
            var path = new List<string>(); var id = u.ParentId;
            while (!string.IsNullOrEmpty(id))
            {
                if (path.Contains(id)) throw new InvalidDataException("DeploymentInvalidHierarchy");
                if (!organizations.TryGetValue(id, out var org) || org.Side != u.Side) throw new InvalidDataException("DeploymentInvalidHierarchy");
                path.Add(id); id = org.ParentId;
            }
            paths[u.Id] = path.ToArray();
        }
        if (options.OrganizationId is { } root && !organizations.ContainsKey(root)) throw new InvalidDataException("DeploymentInvalidHierarchy");
        bool InScope(UnitDocument u) => (options.Side is null || options.Side == u.Side) &&
            (options.OrganizationId is null || paths[u.Id].Contains(options.OrganizationId));
        var requested = scenario.Units.Where(u => u.State == UnitState.OffMap && InScope(u)).ToArray();
        var valid = new List<UnitDocument>();
        foreach (var u in requested)
        {
            if (!templates.TryGetValue(u.TemplateId, out var template)) unplaced.Add(new(u.Id, "DeploymentMissingTemplate"));
            else if (u.Side is < 0 or > 1 || u.Strength <= 0 || u.Strength > template.BaseStrength || u.Strength > 1000 || u.Build(template).Guns > 12 + 1e-9)
                unplaced.Add(new(u.Id, "DeploymentInvalidUnit"));
            else valid.Add(u);
        }
        var connected = map.Tiles.Keys.Where(h => map.Tiles[h].Terrain != Terrain.Water &&
            Enumerable.Range(0, 6).Any(d => AiNavigation.LandConnection(map, h, h.Neighbor(d)))).ToHashSet();
        if (scenario.Map.GenerationOptions?.EnsureConnected == true)
        {
            var components = AiNavigation.Components(map.Tiles.Keys, (a, b) => AiNavigation.LandConnection(map, a, b));
            Hex? anchor = positions.Values.Concat(scenario.Objectives.Select(o => new Hex(o.X, o.Y))).Cast<Hex?>().FirstOrDefault();
            var component = anchor is { } at ? components.FirstOrDefault(c => c.Contains(at)) : components.OrderByDescending(c => c.Count).FirstOrDefault();
            connected.IntersectWith(component ?? []);
        }
        var sight = new SightQuery();
        int FiringLanes(LandUnit unit, Hex h, int facing)
        {
            var range = unit.Template.Weapons.Select(w => w.Weapon.EffectiveRange).DefaultIfEmpty(600).Max();
            var steps = Math.Clamp((int)(range / 150), 2, 12); var clear = 0;
            foreach (var d in new[] { facing, (facing + 1) % 6, (facing + 5) % 6 })
            {
                var end = h;
                for (var n = 0; n < steps && map.Tiles.ContainsKey(end.Neighbor(d)); n++) end = end.Neighbor(d);
                if (h.Steps(end) >= 2 && sight.Trace(map, h, end, occupied: occupied.Contains).Clear) clear++;
            }
            return clear;
        }
        foreach (var side in new[] { 0, 1 })
        {
            var pending = valid.Where(u => u.Side == side).ToArray();
            if (pending.Length == 0) continue;
            var area = side == 0 ? options.SideA : options.SideB;
            var otherArea = side == 0 ? options.SideB : options.SideA;
            var enemy = positions.Where(p => byId[p.Key].Side != side).Select(p => p.Value).ToArray();
            // Exclude the opposing deployment zone too: overlapping zones never favour the side planned first.
            var cells = connected.Where(h => area.Contains(h) && !otherArea.Contains(h) && !occupied.Contains(h) && enemy.All(e => e.Steps(h) > 2))
                .OrderBy(h => h.Y).ThenBy(h => h.X).ToArray();
            if (cells.Length == 0) { unplaced.AddRange(pending.Select(u => new DeploymentIssue(u.Id, "DeploymentNoSpace"))); continue; }
            var direction = Hex.Directions[area.Facing]; var dx = direction.X / Hex.MetersPerHex; var dy = direction.Y / Hex.MetersPerHex;
            double Front(Hex h) => -h.WorldX * dy + h.WorldY * dx;
            double Depth(Hex h) => h.WorldX * dx + h.WorldY * dy;
            var low = cells.Min(Front); var high = cells.Max(Front); var rear = cells.Min(Depth); var front = cells.Max(Depth);
            var population = scenario.Units.Where(u => u.Side == side && u.State != UnitState.Destroyed && InScope(u)).ToArray();
            var width = Math.Min(high - low, Math.Max(300, Math.Sqrt(population.Length) * 300));
            var middle = (low + high) / 2; var depth = Math.Min(front - rear, Math.Max(450, Math.Sqrt(population.Length) * 150));
            var targets = new Dictionary<string, (double Front, double Depth)>();
            void Allocate(UnitDocument[] members, int level, double left, double right, bool reserve)
            {
                var children = members.GroupBy(u => paths[u.Id].Length > level ? "o:" + paths[u.Id][^(level + 1)] : "u:" + u.Id)
                    .OrderBy(g => g.Key.StartsWith("o:") ? organizations[g.Key[2..]].SortOrder : byId[g.Key[2..]].SortOrder)
                    .ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
                var total = members.Count(u => templates.GetValueOrDefault(u.TemplateId)?.Type != UnitType.HeadQuarter);
                var cursor = left;
                for (var i = 0; i < children.Length; i++)
                {
                    var group = children[i].ToArray(); var hq = group.Length == 1 && templates.GetValueOrDefault(group[0].TemplateId)?.Type == UnitType.HeadQuarter;
                    var span = hq ? right - left : (right - left) * group.Count(u => templates.GetValueOrDefault(u.TemplateId)?.Type != UnitType.HeadQuarter) / Math.Max(1, total);
                    var a = hq ? left : cursor; var b = a + span; if (!hq) cursor = b;
                    var isReserve = reserve || level == 1 && children.Length >= 3 && i == children.Length - 1 && !hq;
                    if (children[i].Key.StartsWith("o:")) { Allocate(group, level + 1, a, b, isReserve); continue; }
                    var unit = group[0]; var type = templates.GetValueOrDefault(unit.TemplateId)?.Type ?? UnitType.Infantry;
                    var setback = type switch { UnitType.HeadQuarter => .72, UnitType.Artillery or UnitType.MountainArtillery or UnitType.HeavyArtillery => .42,
                        UnitType.Engineer => .58, UnitType.Cavalry => .4, _ => isReserve ? .62 : .12 };
                    var targetFront = (a + b) / 2; var targetDepth = front - depth * setback;
                    if (type == UnitType.Cavalry) targetFront = targetFront < middle ? middle - width / 2 : middle + width / 2;
                    // Nearest already deployed kin anchor incomplete formations, without leaving the chosen area.
                    foreach (var parent in paths[unit.Id])
                    {
                        var kin = population.Where(u => positions.ContainsKey(u.Id) && paths[u.Id].Contains(parent)).Select(u => positions[u.Id]).ToArray();
                        if (kin.Length == 0) continue;
                        targetFront = .25 * targetFront + .75 * kin.Average(Front);
                        targetDepth = .4 * targetDepth + .6 * kin.Average(Depth); break;
                    }
                    targets[unit.Id] = (targetFront, targetDepth);
                }
            }
            Allocate(population, 0, middle - width / 2, middle + width / 2, false);
            foreach (var unit in pending.OrderBy(u => templates[u.TemplateId].Type switch { UnitType.HeadQuarter => 2,
                UnitType.Artillery or UnitType.MountainArtillery or UnitType.HeavyArtillery or UnitType.MachineGun => 1, _ => 0 }).ThenBy(u => targets[u.Id].Front).ThenBy(u => u.Id, StringComparer.Ordinal))
            {
                var template = templates[unit.TemplateId]; var target = targets[unit.Id];
                var kin = population.Where(u => positions.ContainsKey(u.Id) && paths[u.Id].Contains(unit.ParentId)).Select(u => positions[u.Id]).ToArray();
                if (template.Type == UnitType.HeadQuarter && kin.Length > 0) target = (kin.Average(Front), kin.Average(Depth) - 150);
                double DistanceScore(Hex h) => (Math.Pow((Front(h) - target.Front) / 150, 2) + Math.Pow((Depth(h) - target.Depth) / 150, 2));
                var choices = cells.Where(h => !occupied.Contains(h)).OrderBy(DistanceScore).Take(40).ToArray();
                if (choices.Length == 0) { unplaced.Add(new(unit.Id, "DeploymentNoSpace")); continue; }
                var proxy = unit.Build(template); proxy.State = UnitState.OnMap;
                double Score(Hex h)
                {
                    var score = DistanceScore(h); var tile = map.Tiles[h];
                    var exits = Enumerable.Range(0, 6).Count(d => AiNavigation.LandConnection(map, h, h.Neighbor(d)));
                    score += (6 - exits) * .3;
                    if (template.Type is UnitType.Cavalry or UnitType.Artillery or UnitType.HeavyArtillery) score += tile.Terrain is Terrain.Forest or Terrain.Town ? 7 : 0;
                    else if (tile.Terrain is Terrain.Forest or Terrain.Town || map.HasTrench(h)) score -= 1.5;
                    if (template.Type is UnitType.Engineer or UnitType.Cavalry && Enumerable.Range(0, 6).Any(d => map.Feature(h, h.Neighbor(d)).Road != Road.None)) score -= 1;
                    if (template.Type == UnitType.HeadQuarter)
                    {
                        var radius = Battle.CommandRadius(organizations.GetValueOrDefault(unit.ParentId)?.Size);
                        score += kin.Count(k => k.Distance(h) > radius) * 8;
                    }
                    if (template.IsArtillery || template.Type == UnitType.MachineGun)
                        score += (3 - FiringLanes(proxy, h, area.Facing)) * 5;
                    return score;
                }
                var best = choices.OrderBy(Score).ThenBy(h => h.Y).ThenBy(h => h.X).First();
                occupied.Add(best); positions.Add(unit.Id, best);
                placed.Add(new(unit.Id, best, area.Facing, template.Type is UnitType.HeadQuarter or UnitType.Cavalry or UnitType.Engineer ? Formation.Travel : Formation.Deployed));
            }
        }
        foreach (var p in placed)
        {
            var unit = byId[p.UnitId];
            var template = templates[unit.TemplateId];
            if (template.IsArtillery || template.Type == UnitType.MachineGun)
            {
                var query = unit.Build(template); query.State = UnitState.OnMap;
                if (FiringLanes(query, p.Position, p.Facing) == 0) warnings.Add(new(unit.Id, "DeploymentBlockedFire"));
            }
            var ancestors = paths[unit.Id].AsEnumerable();
            if (templates[unit.TemplateId].Type == UnitType.HeadQuarter) ancestors = ancestors.Skip(1);
            var hq = ancestors.Select(parent => scenario.Units.Where(u => u.Side == unit.Side && u.ParentId == parent && templates.GetValueOrDefault(u.TemplateId)?.Type == UnitType.HeadQuarter)
                .OrderBy(u => u.SortOrder).FirstOrDefault()).FirstOrDefault(u => u is not null);
            if (hq is not null && (!positions.TryGetValue(hq.Id, out var at) || at.Distance(p.Position) > Battle.CommandRadius(organizations.GetValueOrDefault(hq.ParentId)?.Size)))
                warnings.Add(new(unit.Id, "DeploymentCommandGap"));
        }
        return new(scenario, equipment, placed, unplaced, warnings);
    }
}
