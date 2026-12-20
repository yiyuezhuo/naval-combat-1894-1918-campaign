namespace LandCombat.Core;

public static class DocumentValidation
{
    public static void ThrowIfInvalid(IEnumerable<string> issues, string file = "document")
    {
        var all = issues.ToArray(); if (all.Length > 0) throw new InvalidDataException(file + ":\n" + string.Join("\n", all));
    }
    private static bool Fraction(double n) => double.IsFinite(n) && n >= 0 && n <= 1;
    private static bool Positive(double n) => double.IsFinite(n) && n > 0;
    private static void Ids(IEnumerable<string> ids, string field, List<string> errors)
    {
        foreach (var g in ids.GroupBy(id => id)) if (string.IsNullOrWhiteSpace(g.Key) || g.Count() > 1) errors.Add($"{field}[{g.Key}]: empty or duplicate ID.");
    }
    public static List<string> Equipment(EquipmentDocument e)
    {
        var errors = new List<string>();
        if (e.Version != 1) errors.Add("version: unsupported equipment version.");
        if (e.Weapons is null || e.Templates is null || e.Weapons.Any(w => w is null) || e.Templates.Any(t => t is null)) return ["weapons/templates: null records are not allowed."];
        Ids(e.Weapons.Select(w => w.Id), "weapons", errors); Ids(e.Templates.Select(t => t.Id), "templates", errors);
        var weapons = e.Weapons.Select(w => w.Id).ToHashSet();
        foreach (var w in e.Weapons)
        {
            if (string.IsNullOrWhiteSpace(w.Name)) errors.Add($"weapons[{w.Id}].name: required.");
            if (!Fraction(w.Reliability) || !Positive(w.EffectiveRange) || w.MaxRange < w.EffectiveRange || !double.IsFinite(w.MaxRange) || w.Crew < 1 ||
                new[] { w.Slow, w.Normal, w.Rapid, w.ShellWeight, w.CarryingWeight, w.BurstRadius, w.MuzzleVelocity, w.Caliber }.Any(n => !double.IsFinite(n) || n < 0))
                errors.Add($"weapons[{w.Id}]: invalid weapon parameters (ranges > 0, max ≥ effective, reliability 0–1, crew ≥ 1, other values ≥ 0).");
        }
        foreach (var t in e.Templates)
        {
            if (string.IsNullOrWhiteSpace(t.Name) || t.BaseStrength <= 0 || !Fraction(t.Marksmanship) || !Enum.IsDefined(t.Size.GetType(), t.Size) || !Enum.IsDefined(t.Type.GetType(), t.Type) || !Enum.IsDefined(t.Quality.GetType(), t.Quality)) errors.Add($"templates[{t.Id}]: invalid name, strength, marksmanship or enum.");
            if (t.Weapons is null || t.Weapons.Any(w => w is null)) { errors.Add($"templates[{t.Id}].weapons: null list or item."); continue; }
            foreach (var w in t.Weapons) if (!weapons.Contains(w.WeaponId) || w.Count <= 0 || w.Load < 0) errors.Add($"templates[{t.Id}].weapons[{w.WeaponId}]: missing weapon or invalid count/load.");
        }
        errors.AddRange(OrganizationTemplates.Issues(e));
        return errors;
    }
    public static List<string> Scenario(ScenarioDocument s, EquipmentDocument e)
    {
        var errors = Equipment(e);
        if (s.Version != 1) errors.Add("version: unsupported scenario version.");
        if (string.IsNullOrWhiteSpace(s.Name)) errors.Add("name: required.");
        if (!DocumentStore.IsFileName(s.EquipmentFile)) errors.Add("equipmentFile: must be a same-directory file name.");
        if (s.End <= s.Start || (s.End - s.Start).TotalMinutes % 20 != 0) errors.Add("start/end: duration must be a positive multiple of 20 minutes.");
        if (s.Sides is null || s.Sides.Count != 2 || s.Sides.Any(x => x is null || string.IsNullOrWhiteSpace(x.Name))) errors.Add("sides: exactly two named sides required.");
        if (s.Map is null || s.Map.Tiles is null || s.Map.Edges is null || s.Units is null || s.Organizations is null || s.Objectives is null) { errors.Add("map/units/organizations/objectives: required."); return errors; }
        if (s.Map.Tiles.Any(t => t is null) || s.Map.Edges.Any(t => t is null) || s.Units.Any(t => t is null) || s.Organizations.Any(t => t is null) || s.Objectives.Any(t => t is null)) { errors.Add("null records are not allowed."); return errors; }
        var map = s.Map; var cells = map.Tiles.Select(t => new Hex(t.X, t.Y)).ToHashSet();
        if (map.GenerationOptions is { } generation) errors.AddRange(generation.Issues().Select(issue => "map.generationOptions." + issue));
        if (map.Width is < 1 or > 300 || map.Height is < 1 or > 300 || map.Tiles.Count != (long)map.Width * map.Height || cells.Count != map.Tiles.Count) errors.Add("map: dimensions must be 1–300; exactly one tile per cell required.");
        foreach (var t in map.Tiles) if (t.Y < 0 || t.Y >= map.Height || t.X < 0 || t.X >= map.Width || !double.IsFinite(t.Elevation) || !Enum.IsDefined(t.Terrain.GetType(), t.Terrain)) errors.Add($"map.tiles[{t.X},{t.Y}]: invalid coordinates, height or terrain.");
        var edges = new HashSet<Edge>();
        foreach (var f in map.Edges)
        {
            var a = new Hex(f.AX, f.AY); var b = new Hex(f.BX, f.BY);
            if (!cells.Contains(a) || !cells.Contains(b) || a.Steps(b) != 1 || !edges.Add(Edge.Between(a, b)) || !Enum.IsDefined(f.Road.GetType(), f.Road) || !Enum.IsDefined(f.River.GetType(), f.River)) errors.Add($"map.edges[{a}/{b}]: invalid or duplicate edge.");
        }
        Ids(s.Organizations.Select(o => o.Id), "organizations", errors); Ids(s.Units.Select(u => u.Id), "units", errors);
        var organizations = s.Organizations.GroupBy(o => o.Id ?? "").ToDictionary(g => g.Key, g => g.First());
        foreach (var o in s.Organizations)
        {
            if (o.Side is < 0 or > 1 || !Enum.IsDefined(o.Size.GetType(), o.Size) || string.IsNullOrWhiteSpace(o.Name)) errors.Add($"organizations[{o.Id}]: invalid side, size or name.");
            var seen = new HashSet<string> { o.Id }; var parent = o.ParentId;
            while (!string.IsNullOrEmpty(parent))
            {
                if (!seen.Add(parent)) { errors.Add($"organizations[{o.Id}]: parent cycle."); break; }
                if (!organizations.TryGetValue(parent, out var p) || p.Side != o.Side) { errors.Add($"organizations[{o.Id}]: missing parent or different side."); break; }
                parent = p.ParentId;
            }
        }
        var templates = (e.Templates ?? []).Where(t => t is not null).GroupBy(t => t.Id ?? "").ToDictionary(g => g.Key, g => g.First());
        foreach (var u in s.Units)
        {
            if (u.Leader is { } leader && (string.IsNullOrWhiteSpace(leader.Name) || !Enum.IsDefined(typeof(CommandAbility), leader.Operational) || !Enum.IsDefined(typeof(CommandAbility), leader.Tactical))) errors.Add($"units[{u.Id}]: invalid command ability.");
            if (!templates.TryGetValue(u.TemplateId ?? "", out var t) || (u.State == UnitState.Destroyed ? u.Strength != 0 : u.Strength <= 0) || u.Strength > t.BaseStrength) errors.Add($"units[{u.Id}]: missing template or strength outside template capacity.");
            if (!organizations.TryGetValue(u.ParentId ?? "", out var parent) || parent.Side != u.Side) errors.Add($"units[{u.Id}].parentId: missing organization or different side.");
            if (!Enum.IsDefined(u.State.GetType(), u.State) || u.State == UnitState.OnMap && !cells.Contains(new(u.X, u.Y)) || u.Side is < 0 or > 1 || u.Facing is < 0 or > 5 || !Enum.IsDefined(u.Formation.GetType(), u.Formation) || !Fraction(u.Suppression) || !Fraction(u.Morale) || !Fraction(u.Fatigue) || string.IsNullOrWhiteSpace(u.Name)) errors.Add($"units[{u.Id}]: invalid position, side, facing, formation, name or fraction.");
        }
        if (!s.Units.Any(u => u.Side == 0) || !s.Units.Any(u => u.Side == 1)) errors.Add("units: both sides need at least one unit.");
        var names = new ScenarioNames(s);
        foreach (var record in s.Organizations.Cast<object>().Concat(s.Units))
            try { names.Resolve(record); } catch (InvalidDataException ex) { errors.Add(ex.Message); }
        foreach (var o in s.Objectives) if (!cells.Contains(new(o.X, o.Y)) || o.Points < 0 || o.Owner is < 0 or > 1 || string.IsNullOrWhiteSpace(o.Name)) errors.Add($"objectives[{o.Name}]: invalid position, points, owner or name.");
        if (errors.Count == 0)
        {
            var resolved = e.ResolveTemplates(); var battlefield = map.Build();
            foreach (var g in s.Units.Where(u => u.State == UnitState.OnMap).GroupBy(u => new Hex(u.X, u.Y)))
                if (g.Select(u => u.Side).Distinct().Count() > 1 || g.Sum(u => (long)u.Strength) > 1000 || g.Sum(u => u.Build(resolved[u.TemplateId]).Guns) > 12 + 1e-9) errors.Add($"units[{g.Key}]: invalid stack (one side, ≤ 1000 strength, ≤ 12 guns).");
            foreach (var h in s.Units.Where(u => u.State == UnitState.OnMap).Select(u => new Hex(u.X, u.Y)).Concat(s.Objectives.Select(o => new Hex(o.X, o.Y))).Distinct())
            {
                bool CanLeave(Hex n)
                {
                    if (!battlefield.Tiles.TryGetValue(n, out var tile)) return false;
                    var f = battlefield.Feature(h, n);
                    return f.Road != Road.None || battlefield.Tiles[h].Terrain != Terrain.Water && tile.Terrain != Terrain.Water && f.River != River.Creek;
                }
                if (!Enumerable.Range(0, 6).Any(d => CanLeave(h.Neighbor(d)))) errors.Add($"deployment[{h}]: isolated or impassable cell (water/river without a bridge).");
            }
            if (map.GenerationOptions?.EnsureConnected == true)
            {
                var required = s.Units.Where(u => u.State == UnitState.OnMap).Select(u => new Hex(u.X, u.Y))
                    .Concat(s.Objectives.Select(o => new Hex(o.X, o.Y))).Distinct().ToArray();
                if (required.Length > 0)
                {
                    var reached = new HashSet<Hex> { required[0] }; var queue = new Queue<Hex>(); queue.Enqueue(required[0]);
                    while (queue.TryDequeue(out var h)) for (var d = 0; d < 6; d++)
                    {
                        var n = h.Neighbor(d);
                        if (AiNavigation.LandConnection(battlefield, h, n) && reached.Add(n)) queue.Enqueue(n);
                    }
                    foreach (var h in required.Where(h => !reached.Contains(h))) errors.Add($"deployment[{h}]: no land route to other deployments/objectives (connected generation enabled).");
                }
            }
        }
        return errors;
    }
}
