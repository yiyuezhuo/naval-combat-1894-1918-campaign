

namespace LandCombat.Core;

// File documents contain configuration only. Runtime fields and derived values are never persisted.
public sealed class EquipmentDocument
{
    public int Version { get; set; } = 1;
    public List<WeaponDocument> Weapons { get; set; } = [];
    public List<TemplateDocument> Templates { get; set; } = [];
    public List<OrganizationTemplateDocument> OrganizationTemplates { get; set; } = [];
    public Dictionary<string, UnitTemplate> ResolveTemplates()
    {
        var weapons = Weapons.ToDictionary(w => w.Id, w => w.Build());
        return Templates.ToDictionary(t => t.Id, t => new UnitTemplate(t.Name, t.Size, t.Type, t.BaseStrength,
            t.Marksmanship, t.Quality, t.Weapons.Select(w => new WeaponLoad(weapons[w.WeaponId], w.Count, w.Load)).ToArray(), t.EnglishName));
    }
}
public sealed class WeaponDocument
{
    public string Notes { get; set; } = "";
    public List<string> Sources { get; set; } = [];
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public bool IsGun { get; set; }
    public double Slow { get; set; }
    public double Normal { get; set; }
    public double Rapid { get; set; }
    public double ShellWeight { get; set; }
    public double CarryingWeight { get; set; }
    public double EffectiveRange { get; set; }
    public double MaxRange { get; set; }
    public double BurstRadius { get; set; }
    public double Reliability { get; set; } = 1;
    public double MuzzleVelocity { get; set; }
    public double Caliber { get; set; }
    public int Crew { get; set; } = 1;
    public Weapon Build() => new(Name, EnglishName, IsGun, Slow, Normal, Rapid, ShellWeight, CarryingWeight,
        EffectiveRange, MaxRange, BurstRadius, Reliability, MuzzleVelocity, Caliber, Crew);
    public override string ToString() => $"{Id} · {Name}";
}
public sealed class TemplateDocument
{
    public string Notes { get; set; } = "";
    public List<string> Sources { get; set; } = [];
    public string EnglishName { get; set; } = "";
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public UnitSize Size { get; set; } = UnitSize.Company;
    public UnitType Type { get; set; }
    public int BaseStrength { get; set; } = 100;
    public double Marksmanship { get; set; } = 1;
    public Quality Quality { get; set; } = Quality.Average;
    public List<LoadDocument> Weapons { get; set; } = [];
    public override string ToString() => $"{Id} · {Name}";
}
public sealed class LoadDocument
{
    public string WeaponId { get; set; } = "";
    public int Count { get; set; } = 1;
    public int Load { get; set; }
}
public sealed class ScenarioDocument
{
    public int Version { get; set; } = 1;
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public string Description { get; set; } = "";
    public string EquipmentFile { get; set; } = "equipment.json";
    public DateTime Start { get; set; } = new(1894, 1, 1, 12, 0, 0);
    public DateTime End { get; set; } = new(1894, 1, 1, 17, 0, 0);
    public int Seed { get; set; } = 18940101;
    public bool FogOfWar { get; set; } = true;
    public List<SideDocument> Sides { get; set; } = [new() { Name = "A" }, new() { Name = "B" }];
    public MapDocument Map { get; set; } = new();
    public List<OrganizationDocument> Organizations { get; set; } = [];
    public List<UnitDocument> Units { get; set; } = [];
    public List<ObjectiveDocument> Objectives { get; set; } = [];
}
public sealed class SideDocument
{
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
}
public sealed class MapDocument
{
    public int Width { get; set; } = 50;
    public int Height { get; set; } = 50;
    public int GenerationSeed { get; set; } = 18940101;
    public MapGenerationOptions? GenerationOptions { get; set; }
    public List<TileDocument> Tiles { get; set; } = [];
    public List<EdgeDocument> Edges { get; set; } = [];
    public Battlefield Build()
    {
        var map = new Battlefield();
        foreach (var t in Tiles) map.Tiles.Add(new(t.X, t.Y), new(new(t.X, t.Y), t.Terrain, t.Elevation));
        foreach (var e in Edges) map.Edges.Add(Edge.Between(new(e.AX, e.AY), new(e.BX, e.BY)), new(e.Road, e.River, e.Trench));
        return map;
    }
    public static MapDocument From(Battlefield map, int width, int height, int seed, MapGenerationOptions? options = null) => new()
    {
        Width = width, Height = height, GenerationSeed = seed,
        GenerationOptions = options,
        Tiles = map.Tiles.Values.Select(t => new TileDocument { X = t.Hex.X, Y = t.Hex.Y, Terrain = t.Terrain, Elevation = t.Elevation }).ToList(),
        Edges = map.Edges.Select(e => new EdgeDocument { AX = e.Key.A.X, AY = e.Key.A.Y, BX = e.Key.B.X, BY = e.Key.B.Y, Road = e.Value.Road, River = e.Value.River, Trench = e.Value.Trench }).ToList()
    };
}
public sealed class TileDocument
{
    public int X { get; set; }
    public int Y { get; set; }
    public Terrain Terrain { get; set; }
    public double Elevation { get; set; }
}
public sealed class EdgeDocument
{
    public int AX { get; set; }
    public int AY { get; set; }
    public int BX { get; set; }
    public int BY { get; set; }
    public Road Road { get; set; }
    public River River { get; set; }
    public bool Trench { get; set; }
}
public sealed class OrganizationDocument
{
    public int SortOrder { get; set; }
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public UnitSize Size { get; set; } = UnitSize.Battalion;
    public string? ParentId { get; set; }
    public int Side { get; set; }
    public override string ToString() => $"{Id} · {Name}";
}
public sealed class UnitDocument
{
    public int SortOrder { get; set; }
    public UnitState State { get; set; } = UnitState.OnMap;
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public string ParentId { get; set; } = "";
    public LandLeader? Leader { get; set; }
    public string TemplateId { get; set; } = "";
    public int Side { get; set; }
    public int X { get; set; }
    public int Y { get; set; }
    public int Facing { get; set; }
    public Formation Formation { get; set; }
    public int Strength { get; set; } = 100;
    public double Suppression { get; set; }
    public double Morale { get; set; } = 1;
    public double Fatigue { get; set; }
    public LandUnit Build(UnitTemplate template, ResolvedName? name = null) => new() { Id = Id, Name = name?.Name ?? Name, EnglishName = name?.EnglishName ?? EnglishName, ParentId = ParentId, Template = template,
        SortOrder = SortOrder, Leader = Leader, Side = Side, State = State, Position = new(X, Y), Facing = Facing, Formation = Formation, Strength = Strength, Suppression = Suppression, Morale = Morale, Fatigue = Fatigue };
    public override string ToString() => $"{Id} · {Name}";
}
public sealed class ObjectiveDocument
{
    public string Name { get; set; } = "";
    public int X { get; set; }
    public int Y { get; set; }
    public int Points { get; set; } = 500;
    public int? Owner { get; set; }
    public override string ToString() => $"{Name} · {X},{Y}";
}
public sealed record ScenarioPackage(ScenarioDocument Scenario, EquipmentDocument Equipment)
{
    public Battle CreateBattle()
    {
        DocumentValidation.ThrowIfInvalid(DocumentValidation.Scenario(Scenario, Equipment));
        var templates = Equipment.ResolveTemplates();
        var names = new ScenarioNames(Scenario);
        var battle = new Battle(Scenario.Map.Build(), Scenario.Units.Select(u => u.Build(templates[u.TemplateId], names.Resolve(u))),
            Scenario.Objectives.Select(o => new Objective(o.Name, new(o.X, o.Y), o.Points, o.Owner)), Scenario.Start, Scenario.End, Scenario.Seed,
            Scenario.Organizations.Select(o => new Organization(o.Id, names.Resolve(o).Name, o.Size, o.ParentId, o.Side, names.Resolve(o).EnglishName, o.SortOrder)),
            Scenario.Sides.Select(s => s.Name).ToArray(), Scenario.Sides.Select(s => s.EnglishName).ToArray());
        battle.SetFogOfWar(Scenario.FogOfWar); return battle;
    }
    public ScenarioPackage Copy() => new(DocumentStore.Clone(Scenario), DocumentStore.Clone(Equipment));
}
