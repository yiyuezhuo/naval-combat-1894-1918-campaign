namespace LandCombat.Core;

public enum Terrain { Clear, Forest, Field, Town, Water }
public enum Road { None, Trail, Road, Pike }
public enum River { None, Stream, Creek }
public enum UnitType { Infantry, Cavalry, Artillery, MountainArtillery, HeadQuarter, Engineer, MachineGun, HeavyArtillery }
public enum UnitSize { Platoon, Company, Battalion, Regiment, Brigade, Division, Corps }
public enum UnitState { OnMap, Destroyed, OffMap }
public enum Formation { Travel, Deployed }
public enum Quality { Abysmal, Inferior, BelowAverage, Average, Superior, Elite }
public enum FireRate { Slow, Normal, Rapid }

/// <summary>Zero-based column/row coordinates; odd rows are shifted half a hex right. Adjacent centres are 150 metres apart.</summary>
public readonly record struct Hex(int X, int Y)
{
    public const double MetersPerHex = 150;
    public static readonly (double X, double Y)[] Directions = [(MetersPerHex, 0), ((MetersPerHex / 2), MetersPerHex * Math.Sqrt(3) / 2), (-(MetersPerHex / 2), MetersPerHex * Math.Sqrt(3) / 2), (-MetersPerHex, 0), (-(MetersPerHex / 2), -MetersPerHex * Math.Sqrt(3) / 2), ((MetersPerHex / 2), -MetersPerHex * Math.Sqrt(3) / 2)];
    public double WorldX => MetersPerHex * (X + (Y & 1) * .5);
    public double WorldY => MetersPerHex * Math.Sqrt(3) / 2 * Y;
    public Hex Neighbor(int facing)
    {
        var odd = Y & 1;
        return ((facing % 6 + 6) % 6) switch
        {
            0 => new(X + 1, Y), 1 => new(X + odd, Y + 1), 2 => new(X + odd - 1, Y + 1),
            3 => new(X - 1, Y), 4 => new(X + odd - 1, Y - 1), _ => new(X + odd, Y - 1)
        };
    }
    public double Distance(Hex other) => Math.Sqrt(Math.Pow(WorldX - other.WorldX, 2) + Math.Pow(WorldY - other.WorldY, 2));
    public int Steps(Hex other)
    {
        var dx = X - (Y - (Y & 1)) / 2 - other.X + (other.Y - (other.Y & 1)) / 2;
        var dy = Y - other.Y;
        return (Math.Abs(dx) + Math.Abs(dy) + Math.Abs(dx + dy)) / 2;
    }
    public static Hex FromWorld(double x, double y)
    {
        var r = y / (MetersPerHex * Math.Sqrt(3) / 2); var q = x / MetersPerHex - r / 2; var s = -q - r;
        var rq = Math.Round(q); var rr = Math.Round(r); var rs = Math.Round(s);
        if (Math.Abs(rq - q) > Math.Abs(rr - r) && Math.Abs(rq - q) > Math.Abs(rs - s)) rq = -rr - rs;
        else if (Math.Abs(rr - r) > Math.Abs(rs - s)) rr = -rq - rs;
        var row = (int)rr;
        return new((int)rq + (row - (row & 1)) / 2, row);
    }
    public override string ToString() => $"{X},{Y}";
}

public sealed record Tile(Hex Hex, Terrain Terrain = Terrain.Clear, double Elevation = 0);
public readonly record struct Edge(Hex A, Hex B)
{
    public static Edge Between(Hex a, Hex b) => a.X < b.X || a.X == b.X && a.Y < b.Y ? new(a, b) : new(b, a);
}
/// <summary>Road and Trench join tile centres; River runs along the shared border between its corners.</summary>
public sealed record EdgeFeature(Road Road = Road.None, River River = River.None, bool Trench = false);
public sealed class Battlefield
{
    public Dictionary<Hex, Tile> Tiles { get; } = [];
    public Dictionary<Edge, EdgeFeature> Edges { get; } = [];
    public EdgeFeature Feature(Hex a, Hex b) => Edges.GetValueOrDefault(Edge.Between(a, b)) ?? new();
    /// <summary>A trench protects units occupying either end of its centre-to-centre connection.</summary>
    public bool HasTrench(Hex hex)
    {
        for (var d = 0; d < 6; d++)
            if (Edges.GetValueOrDefault(Edge.Between(hex, hex.Neighbor(d)))?.Trench == true) return true;
        return false;
    }
}

public sealed record Weapon(string Name, string EnglishName, bool IsGun, double Slow, double Normal, double Rapid,
    double ShellWeight, double CarryingWeight, double EffectiveRange, double MaxRange, double BurstRadius,
    double Reliability, double MuzzleVelocity, double Caliber, int Crew)
{
    public double Rate(FireRate rate) => rate switch { FireRate.Slow => Slow, FireRate.Rapid => Rapid, _ => Normal };
    public double Accuracy(double distance) => distance > EffectiveRange ? 0 : distance <= 0 ? 1 :
        1 - Math.Exp(Math.Log(.67) * EffectiveRange * EffectiveRange / (distance * distance));
    public double Lethality(FireRate rate, double distance) => Rate(rate) * Reliability * Accuracy(distance) *
        (IsGun ? ShellWeight * 3.5 * (1 + BurstRadius / 10) : 1);
}
public sealed record WeaponLoad(Weapon Weapon, int Count, int Load);
public sealed record UnitTemplate(string Name, UnitSize Size, UnitType Type, int BaseStrength,
    double Marksmanship, Quality Quality, IReadOnlyList<WeaponLoad> Weapons, string EnglishName = "")
{
    public bool IsArtillery => Type is UnitType.Artillery or UnitType.MountainArtillery or UnitType.HeavyArtillery;
    public double Lethality(FireRate rate, double distance) => Weapons.Sum(w => w.Count * w.Weapon.Lethality(rate, distance)) * Marksmanship;
}
public sealed record Organization(string Id, string Name, UnitSize Size, string? ParentId, int Side, string EnglishName = "", int SortOrder = 0);
public sealed record LandPortrait(string Path, bool IsBuiltin = true);
public sealed record LandLeader(string Name, CommandAbility Operational = CommandAbility.Average,
    CommandAbility Tactical = CommandAbility.Average, LandPortrait? PortraitReference = null, string? UmaAppearance = null);

public sealed class LandUnit
{
    private Dictionary<string, int> killsByUnit = [];
    internal LandUnit DisplayCopy()
    {
        var copy = (LandUnit)MemberwiseClone();
        copy.killsByUnit = new(killsByUnit);
        // Templates and weapon loads are scenario definitions, never mutated by battle execution.
        return copy;
    }
    internal void UpdateDisplay(LandUnit source)
    {
        State = source.State; Position = source.Position; Facing = source.Facing; Formation = source.Formation;
        Strength = source.Strength; Suppression = source.Suppression; Morale = source.Morale; Fatigue = source.Fatigue;
        Routed = source.Routed; Minutes = source.Minutes; Fired = source.Fired; Moved = source.Moved;
        Attacked = source.Attacked; ActedBeforeFiring = source.ActedBeforeFiring;
        killsByUnit.Clear(); foreach (var pair in source.killsByUnit) killsByUnit.Add(pair.Key, pair.Value);
    }
    internal void ApplyRecorded(RecordedUnit record)
    {
        var s = record.Condition;
        State = s.State; Position = s.Position; Facing = s.Facing; Formation = s.Formation; Strength = s.Strength;
        Suppression = s.Suppression; Morale = s.Morale; Fatigue = s.Fatigue; Routed = s.Routed; Minutes = s.Minutes;
        Fired = s.Fired; Moved = s.Moved; Attacked = s.Attacked; ActedBeforeFiring = s.ActedBeforeFiring;
        killsByUnit.Clear(); foreach (var kill in record.Kills) killsByUnit.Add(kill.TargetId, kill.Count);
    }
    public IReadOnlyDictionary<string, int> KillsByUnit => new System.Collections.ObjectModel.ReadOnlyDictionary<string, int>(killsByUnit);
    internal void RecordKills(string targetId, int count)
    {
        if (count > 0) killsByUnit[targetId] = killsByUnit.GetValueOrDefault(targetId) + count;
    }
    public int SortOrder { get; init; }
    public string Id { get; init; } = null!;
    public string Name { get; init; } = null!;
    public string EnglishName { get; init; } = "";
    public string ParentId { get; init; } = null!;
    public LandLeader? Leader { get; init; }
    public bool ActedBeforeFiring { get; internal set; }
    public UnitTemplate Template { get; init; } = null!;
    public int Side { get; init; }
    public UnitState State { get; set; } = UnitState.OnMap;
    public Hex Position { get; set; }
    public int Facing { get; set; }
    public Formation Formation { get; set; } = Formation.Deployed;
    public int Strength { get; set; }
    public double Suppression { get; set; }
    public double Morale { get; set; } = 1;
    public double Fatigue { get; set; }
    public bool Routed { get; internal set; }
    public double Minutes { get; internal set; } = 20;
    public bool Fired { get; internal set; }
    public bool Moved { get; internal set; }
    public bool Attacked { get; internal set; }
    public double Guns => Template.Weapons.Where(w => w.Weapon.IsGun).Sum(w => w.Count) * (double)Strength / Template.BaseStrength;
    public double Lethality(FireRate rate, double distance) => Template.Lethality(rate, distance) * Strength / Template.BaseStrength *
        (1 - .5 * Suppression) * (.5 + .5 * Morale) * (1 - .5 * Fatigue);
}
public sealed record UnitBaseline(string Id, int Side, int Strength, double Suppression, double Morale, double Fatigue, Hex Position, int Facing, Formation Formation);
public sealed class Objective(string name, Hex position, int points, int? owner = null)
{
    public string Name { get; } = name;
    public Hex Position { get; } = position;
    public int Points { get; } = points;
    public int? Owner { get; internal set; } = owner;
}
public sealed record Contact(string UnitId, string Name, UnitType Type, Hex Position, int Strength, int Facing, Formation Formation, DateTime SeenAt, int SeenRound, string EnglishName = "", UnitSize Size = UnitSize.Company);
public sealed record BattleEvent(string Code, string Actor = "", string Target = "", double Value = 0, double Expected = 0, int Audience = 3);
public sealed record ActionResult(bool Success, string Code)
{
    public static ActionResult Ok() => new(true, "Ok");
    public static ActionResult Fail(string code) => new(false, code);
}
public sealed record FirePreview(bool Allowed, string Code, double Distance, double Lethality, double ExpectedLoss, double Modifier);
public sealed record FireOutcome(ActionResult Result, double L, int Casualties);

public sealed record MovementStep(LandUnit Unit, Hex From, Hex To, int Facing);

public sealed record SightTrace(bool Clear, Hex? Blocker, double StopFraction, Edge? BlockedEdge = null);
