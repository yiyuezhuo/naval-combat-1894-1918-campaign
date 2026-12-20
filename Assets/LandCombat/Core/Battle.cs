namespace LandCombat.Core;

/// <summary>One local, serial tactical session. No dependency on strategic or naval state.</summary>
public sealed partial class Battle
{
    private readonly Random random;
    private readonly HashSet<string>[] visible = [[], []];
    private readonly Dictionary<string, Contact>[] contacts = [[], []];
    public Battlefield Map { get; }
    public List<LandUnit> Units { get; }
    public IEnumerable<LandUnit> OnMapUnits => Units.Where(u => u.State == UnitState.OnMap);
    public IReadOnlyList<Organization> Organizations { get; }
    public List<Objective> Objectives { get; }
    public IReadOnlyList<UnitBaseline> Baseline { get; }
    public string[] SideNames { get; }
    public string[] SideEnglishNames { get; }
    public DateTime Time { get; private set; }
    public DateTime EndTime { get; }
    public int ActiveSide { get; private set; }
    public int Round { get; private set; } = 1;
    public int TotalRounds { get; }
    public bool Finished { get; private set; }
    public bool FriendlyAiActive { get; private set; }
    public bool FogOfWar { get; private set; } = true;
    public List<BattleEvent> Events { get; } = [];
    public event Action<MovementStep>? UnitMoved;

    public Battle(Battlefield map, IEnumerable<LandUnit> units, IEnumerable<Objective> objectives,
        DateTime start, DateTime end, int seed = 18940101, IEnumerable<Organization>? organizations = null, string[]? sideNames = null, string[]? sideEnglishNames = null)
    {
        Map = map; Units = units.ToList(); Objectives = objectives.ToList(); Time = start; EndTime = end;
        Organizations = organizations?.ToArray() ?? []; SideNames = sideNames ?? ["第一師団", "第二師団"];
        SideEnglishNames = sideEnglishNames ?? (sideNames is null ? ["1st Division", "2nd Division"] : ["", ""]);
        random = new(seed); commandRandom = new(unchecked(seed ^ 0x484351));
        RollCommand();
        if (end <= start || (end - start).TotalMinutes % 20 != 0) throw new ArgumentException("Scenario duration must be a positive multiple of 20 minutes.");
        TotalRounds = (int)(end - start).TotalMinutes / 20;
        if (Units.Any(u => !Enum.IsDefined(u.State.GetType(), u.State) || u.Side is < 0 or > 1 || (u.State == UnitState.Destroyed ? u.Strength != 0 : u.Strength <= 0) || u.Template.BaseStrength < u.Strength ||
            u.Suppression is < 0 or > 1 || u.Morale is < 0 or > 1 || u.Fatigue is < 0 or > 1 || u.State == UnitState.OnMap && !Map.Tiles.ContainsKey(u.Position)))
            throw new ArgumentException("Invalid initial unit state.");
        if (Units.Select(u => u.Id).Distinct().Count() != Units.Count) throw new ArgumentException("Duplicate unit id.");
        if (OnMapUnits.GroupBy(u => u.Position).Any(g => g.Select(u => u.Side).Distinct().Count() > 1 || g.Sum(u => u.Strength) > 1000 || g.Sum(u => u.Guns) > 12 + 1e-9))
            throw new ArgumentException("Invalid initial stack.");
        Baseline = Units.Select(u => new UnitBaseline(u.Id, u.Side, u.Strength, u.Suppression, u.Morale, u.Fatigue, u.Position, u.Facing, u.Formation)).ToArray();
        foreach (var u in OnMapUnits) UpdateRout(u);
        foreach (var u in OnMapUnits) Capture(u);
        RefreshObservation();
        BeginSide();
    }

    public void SetFogOfWar(bool value) { FogOfWar = value; RefreshObservation(); }
    public bool IsVisible(int side, LandUnit unit) => unit.State == UnitState.OnMap && (unit.Side == side || !FogOfWar || visible[side].Contains(unit.Id));
    public IReadOnlyCollection<Contact> Contacts(int side) => contacts[side].Values;
    public IReadOnlyList<Hex> KnownEnemyPositions(int side) => contacts[side].Values.Select(c => c.Position).Distinct().ToArray();
    private readonly Dictionary<(int Side, Hex Target), bool> observationCache = [];
    private (LandUnit Unit, Hex Position, UnitState State)[] observationUnits = [];
    private KeyValuePair<Hex, Tile>[] observationTiles = [];
    private HashSet<Hex>? observationOccupation;
    public bool CanObserve(int side, Hex target)
    {
        if (!FogOfWar) return true;
        if (observationOccupation is not null && observationCache.TryGetValue((side, target), out var cached)) return cached;
        var result = OnMapUnits.Any(u => u.Side == side && u.Position.Distance(target) <= 4500 + 1e-6 &&
            TraceSight(u, target, false, occupied: observationOccupation is { } occupied ? occupied.Contains : null).Clear);
        if (observationOccupation is not null) observationCache[(side, target)] = result;
        return result;
    }

    public void RefreshObservation()
    {
        var units = Units.Select(u => (u, u.Position, u.State)).ToArray();
        var tiles = Map.Tiles.ToArray();
        if (!units.SequenceEqual(observationUnits) || !tiles.SequenceEqual(observationTiles)) observationCache.Clear();
        observationUnits = units; observationTiles = tiles;
        observationOccupation = OnMapUnits.Select(u => u.Position).ToHashSet();
        try
        {
            for (var side = 0; side < 2; side++)
            {
                visible[side].Clear();
                foreach (var enemy in OnMapUnits.Where(u => u.Side != side))
                    if (CanObserve(side, enemy.Position))
                    {
                        visible[side].Add(enemy.Id);
                        contacts[side][enemy.Id] = new(enemy.Id, enemy.Name, enemy.Template.Type, enemy.Position, enemy.Strength, enemy.Facing, enemy.Formation, Time, Round, enemy.EnglishName, enemy.Template.Size);
                    }
                foreach (var old in contacts[side].Values.ToArray())
                    if (!visible[side].Contains(old.UnitId) && CanObserve(side, old.Position) &&
                        !OnMapUnits.Any(u => u.Id == old.UnitId && u.Position == old.Position)) contacts[side].Remove(old.UnitId);
            }
        }
        finally { observationOccupation = null; }
    }

    // Clip against hex interiors; a ray along an edge is blocked only by both adjacent cells.
    public bool HasLineOfSight(LandUnit observer, Hex target) => TraceSight(observer, target, false).Clear;
    public SightTrace TraceLineOfSight(LandUnit observer, Hex target) => TraceSight(observer, target, true);
    private readonly SightQuery sightQuery = new();
    private SightTrace TraceSight(LandUnit observer, Hex target, bool findNearest, int? knowledgeSide = null, Func<Hex, bool>? occupied = null)
    {
        if (observer.State != UnitState.OnMap) return new(false, target, 0);
        return sightQuery.Trace(Map, observer.Position, target, findNearest, occupied ?? (cell => OnMapUnits.Any(u =>
            u.Id != observer.Id && u.Position == cell && (knowledgeSide is null || IsVisible(knowledgeSide.Value, u)))));
    }

    public static bool InFront(Hex origin, int facing, Hex target)
    {
        var dir = Hex.Directions[(facing + 6) % 6];
        return (target.WorldX - origin.WorldX) * dir.X + (target.WorldY - origin.WorldY) * dir.Y >= -1e-6;
    }
    public const int FireArcHalfDegrees = 60;
    private static readonly double FireArcCosine = Math.Cos(FireArcHalfDegrees * Math.PI / 180);
    public static bool InFiringArc(Hex origin, int facing, Hex target)
    {
        var dir = Hex.Directions[(facing + 6) % 6];
        var dot = (target.WorldX - origin.WorldX) * dir.X + (target.WorldY - origin.WorldY) * dir.Y;
        return dot >= origin.Distance(target) * Hex.MetersPerHex * FireArcCosine - 1e-6;
    }
    public bool EnemyControl(LandUnit unit, Hex hex, bool planning = false) => OnMapUnits.Any(e => e.Side != unit.Side && !e.Routed &&
        e.Formation == Formation.Deployed && (!planning || IsVisible(unit.Side, e)) &&
        new[] { e.Facing, (e.Facing + 1) % 6, (e.Facing + 5) % 6 }.Any(d => e.Position.Neighbor(d) == hex));
    public bool TowardEnemy(LandUnit unit, Hex from, Hex to)
    {
        var known = KnownEnemyPositions(unit.Side);
        return known.Count > 0 && known.Min(to.Distance) < known.Min(from.Distance) - 1e-6;
    }
    public double MovementCost(LandUnit unit, Hex from, Hex to, bool planning = false)
        => MovementCostCore(unit, from, to, planning, null, null, null);

    private double MovementCostCore(LandUnit unit, Hex from, Hex to, bool planning,
        IReadOnlyDictionary<Hex, LandUnit[]>? occupation, IReadOnlyCollection<Hex>? knownEnemies, Func<Hex, Hex, double>? commandMultiplier)
    {
        if (unit.State != UnitState.OnMap || from.Steps(to) != 1 || !Map.Tiles.TryGetValue(to, out var tile) || !Map.Tiles.TryGetValue(from, out var origin)) return double.PositiveInfinity;
        if (unit.Template.IsArtillery && unit.Formation != Formation.Travel) return double.PositiveInfinity;
        var occupants = occupation is null ? OnMapUnits.Where(u => u != unit && u.Position == to && (!planning || IsVisible(unit.Side, u))).ToArray() :
            occupation.GetValueOrDefault(to) ?? [];
        if (occupants.Any(u => u.Side != unit.Side) || occupants.Sum(u => u.Strength) + unit.Strength > 1000 || occupants.Sum(u => u.Guns) + unit.Guns > 12 + 1e-9)
            return double.PositiveInfinity;
        var edge = Map.Feature(from, to);
        var road = unit.Formation == Formation.Travel && edge.Road != Road.None;
        if ((tile.Terrain == Terrain.Water || origin.Terrain == Terrain.Water || edge.River == River.Creek) && !road) return double.PositiveInfinity;
        var toward = knownEnemies is null ? TowardEnemy(unit, from, to) :
            knownEnemies.Count > 0 && knownEnemies.Min(to.Distance) < knownEnemies.Min(from.Distance) - 1e-6;
        if (unit.Routed && toward) return double.PositiveInfinity;
        var travel = unit.Formation == Formation.Travel;
        var cavalry = unit.Template.Type == UnitType.Cavalry;
        double speed;
        if (road) speed = edge.Road == Road.Trail ? (cavalry ? 57 : 34) : cavalry ? 114 : 68;
        else speed = tile.Terrain switch
        {
            Terrain.Clear => cavalry && travel ? 57 : 34,
            Terrain.Field => cavalry && travel ? 38 : 34,
            Terrain.Forest => unit.Template.IsArtillery ? 8 : cavalry && travel ? 19 : travel ? 17 : 13,
            Terrain.Town => unit.Template.IsArtillery ? 17 : cavalry && travel ? 28 : travel ? 22 : 11,
            _ => 0
        };
        if (!unit.Routed) speed *= toward ? 1 - unit.Suppression : 1 - unit.Suppression * .5;
        if (tile.Elevation > origin.Elevation + 1e-6) speed *= .5;
        return speed <= 0 ? double.PositiveInfinity : (Hex.MetersPerHex / speed + (edge.River == River.Stream && !road ? 2 : 0)) *
            (commandMultiplier?.Invoke(from, to) ?? MovementCommandMultiplier(unit, from, to));
    }

    private (Dictionary<Hex, double> Costs, Dictionary<Hex, Hex> Previous) FindPaths(LandUnit unit, double budget, bool planning)
    {
        var costs = new Dictionary<Hex, double> { [unit.Position] = 0 }; var previous = new Dictionary<Hex, Hex>();
        var queue = new PriorityQueue<Hex, double>(); queue.Enqueue(unit.Position, 0);
        while (queue.TryDequeue(out var from, out var spent))
        {
            if (spent > costs[from] + 1e-8 || from != unit.Position && EnemyControl(unit, from, planning)) continue;
            for (var d = 0; d < 6; d++)
            {
                var to = from.Neighbor(d); var next = spent + MovementCost(unit, from, to, planning);
                if (next > budget + 1e-8 || !double.IsFinite(next) || costs.TryGetValue(to, out var old) && next >= old - 1e-8) continue;
                costs[to] = next; previous[to] = from; queue.Enqueue(to, next);
            }
        }
        return (costs, previous);
    }
    public IReadOnlyDictionary<Hex, double> Reachable(LandUnit unit) => IsActive(unit) && !IsAssaulting(unit) ? FindPaths(unit, unit.Minutes, true).Costs : new Dictionary<Hex, double>();
    public AiPaths? PreviewRoutes(LandUnit unit)
    {
        if (!IsActive(unit) || IsAssaulting(unit)) return null;
        var paths = FindPaths(unit, unit.Minutes, true);
        return new(unit.Position, paths.Costs, paths.Previous);
    }
    private bool IsActive(LandUnit unit) => !Finished && unit.State == UnitState.OnMap && Units.Contains(unit) && unit.Side == ActiveSide;
    private int Audience(LandUnit unit) => (1 << unit.Side) | (CanObserve(1 - unit.Side, unit.Position) ? 1 << (1 - unit.Side) : 0);
    public ActionResult Move(LandUnit unit, Hex target)
    {
        if (!IsActive(unit)) return ActionResult.Fail("Inactive");
        if (IsAssaulting(unit)) return ActionResult.Fail("AssaultCommitted");
        return MoveWithin(unit, target, unit.Minutes, true);
    }
    private ActionResult MoveWithin(LandUnit unit, Hex target, double budget, bool planning)
    {
        var paths = FindPaths(unit, budget, planning);
        if (!paths.Costs.ContainsKey(target) || target == unit.Position) return ActionResult.Fail("Unreachable");
        var route = new Stack<Hex>(); var p = target;
        while (p != unit.Position) { route.Push(p); p = paths.Previous[p]; }
        var spent = 0d;
        var wasRouted = unit.Routed;
        while (route.TryPop(out var step))
        {
            var cost = MovementCost(unit, unit.Position, step);
            if (!double.IsFinite(cost) || cost + spent > budget + 1e-8 || cost > unit.Minutes + 1e-8)
            { Events.Add(new("PathInterrupted", unit.Name, Audience: 1 << unit.Side)); return ActionResult.Fail("PathInterrupted"); }
            var from = unit.Position;
            unit.Facing = Enumerable.Range(0, 6).Single(d => unit.Position.Neighbor(d) == step);
            unit.Position = step; unit.Minutes = Math.Max(0, unit.Minutes - cost); spent += cost; unit.Moved = true; unit.ActedBeforeFiring = true;
            Capture(unit); RefreshObservation();
            UnitMoved?.Invoke(new(unit, from, step, unit.Facing));
            RecordBoundary(new("Move", unit.Id, from, step, unit.Facing, Audience: VisibleAudience(unit)));
            var suppressionBefore = unit.Suppression;
            OpportunityFire(unit);
            if (unit.State != UnitState.OnMap || Finished || (!wasRouted && unit.Routed) || (unit.Suppression >= 1 && suppressionBefore < 1))
            { Events.Add(new("PathInterrupted", unit.Name, Audience: 1 << unit.Side)); return ActionResult.Fail("PathInterrupted"); }
            if (EnemyControl(unit, step)) { unit.Minutes = 0; break; }
        }
        Events.Add(new("Moved", unit.Name, unit.Position.ToString(), spent, Audience: Audience(unit)));
        return ActionResult.Ok();
    }
    public ActionResult Turn(LandUnit unit, int steps)
    {
        if (!IsActive(unit)) return ActionResult.Fail("Inactive");
        if (IsAssaulting(unit)) return ActionResult.Fail("AssaultCommitted");
        if (steps is not (-1 or 1 or 3)) return ActionResult.Fail("InvalidTurn");
        var cost = unit.Template.Type == UnitType.Cavalry ? steps == 3 ? 2 : 2.5 : 3;
        cost *= 1 + OperationalPenalty(unit);
        if (unit.Minutes + 1e-8 < cost) return ActionResult.Fail("NoTime");
        unit.ActedBeforeFiring = true;
        unit.Minutes -= cost; unit.Facing = (unit.Facing + steps + 6) % 6;
        Events.Add(new("Turned", unit.Name, Audience: Audience(unit))); RefreshObservation(); RecordBoundary(new("State", unit.Id)); OpportunityFire(unit); return ActionResult.Ok();
    }
    public ActionResult ChangeFormation(LandUnit unit)
    {
        if (!IsActive(unit)) return ActionResult.Fail("Inactive");
        if (IsAssaulting(unit)) return ActionResult.Fail("AssaultCommitted");
        if (unit.Routed) return ActionResult.Fail("Routed");
        if (Map.Tiles[unit.Position].Terrain == Terrain.Water) return ActionResult.Fail("BridgeFormation");
        double cost = unit.Template.IsArtillery ? 5 : unit.Template.Type == UnitType.Cavalry ? 6 : 7;
        cost *= 1 + OperationalPenalty(unit);
        if (unit.Minutes + 1e-8 < cost) return ActionResult.Fail("NoTime");
        unit.ActedBeforeFiring = true;
        unit.Minutes -= cost; unit.Formation = unit.Formation == Formation.Travel ? Formation.Deployed : Formation.Travel;
        Events.Add(new("Formation", unit.Name, Audience: Audience(unit))); RefreshObservation(); RecordBoundary(new("State", unit.Id)); OpportunityFire(unit); return ActionResult.Ok();
    }
    public FirePreview PreviewFire(LandUnit attacker, LandUnit target, FireRate rate = FireRate.Normal) => PreviewFireCore(attacker, target, rate, false);
    public FirePreview PreviewOpportunityFire(LandUnit attacker, LandUnit target) => PreviewFireCore(attacker, target, FireRate.Normal, true);
    private FirePreview PreviewFireCore(LandUnit attacker, LandUnit target, FireRate rate, bool opportunity, int? facing = null)
    {
        if (attacker.State != UnitState.OnMap || target.State != UnitState.OnMap) return new(false, attacker.State != UnitState.OnMap ? "Inactive" : "InvalidTarget", 0, 0, 0, 0);
        var distance = attacker.Position.Distance(target.Position);
        var code = Finished || !Units.Contains(attacker) || (!opportunity && !IsActive(attacker)) ? "Inactive" : target.State != UnitState.OnMap || target.Side == attacker.Side || !Units.Contains(target) ? "InvalidTarget" :
            !IsVisible(attacker.Side, target) ? "Hidden" : attacker.Routed ? "Routed" :
            !opportunity && IsAssaulting(attacker) ? "AssaultCommitted" : !opportunity && attacker.Fired ? "AlreadyFired" : attacker.Formation == Formation.Travel ? "TravelFire" :
            !InFiringArc(attacker.Position, facing ?? attacker.Facing, target.Position) ? "OutsideArc" :
            !HasLineOfSight(attacker, target.Position) ? "BlockedLos" :
            !attacker.Template.Weapons.Any(w => distance <= w.Weapon.EffectiveRange) ? "OutOfRange" : "Ok";
        var modifier = InFront(target.Position, target.Facing, attacker.Position) ? 1 : 1.4;
        modifier *= Map.Tiles[target.Position].Terrain switch { Terrain.Forest => .6, Terrain.Field => .9, Terrain.Town => .7, _ => 1 };
        modifier *= TrenchFireMultiplier(target.Position);
        if (Map.Tiles[target.Position].Elevation > Map.Tiles[attacker.Position].Elevation) modifier *= .8;
        if (!opportunity && (attacker.ActedBeforeFiring || facing is { } direction && direction != attacker.Facing)) modifier *= 1 - OperationalPenalty(attacker);
        var lethality = attacker.Lethality(rate, distance) * modifier;
        return new(code == "Ok", code, distance, lethality, FireLoss(lethality, .5, FireDensityMultiplier(target.Position)), modifier);
    }
    public FireOutcome Fire(LandUnit attacker, LandUnit target, FireRate rate = FireRate.Normal)
    {
        var preview = PreviewFire(attacker, target, rate);
        if (!preview.Allowed) return new(ActionResult.Fail(preview.Code), 0, 0);
        var outcome = ResolveFire(attacker, target, preview, false);
        OpportunityFire(attacker);
        return outcome;
    }
    private FireOutcome ResolveFire(LandUnit attacker, LandUnit target, FirePreview preview, bool opportunity)
    {
        var targetAudience = VisibleAudience(target);
        var shotAudience = VisibleAudience(attacker) & targetAudience;
        var l = FireLoss(preview.Lethality, random.NextDouble(), FireDensityMultiplier(target.Position)) * (opportunity ? .5 : 1);
        var casualties = Math.Min(target.Strength, (int)Math.Floor(l) + (random.NextDouble() < l % 1 ? 1 : 0));
        if (!opportunity) { attacker.Fired = true; attacker.Minutes = 0; }
        attacker.RecordKills(target.Id, casualties);
        ApplyImpact(target, l, casualties);
        Events.Add(new(opportunity ? "OpportunityFire" : "Fired", attacker.Name, target.Name, casualties, l, 1 << attacker.Side));
        Events.Add(new("Hit", target.Name, Value: casualties, Expected: l, Audience: 1 << target.Side));
        if (opportunity) OpportunityFired?.Invoke(new(attacker.Position, target.Position, casualties));
        RefreshObservation(); CheckAnnihilation();
        RecordBoundary(new(opportunity ? "OpportunityFire" : "Fire", attacker.Id, attacker.Position, target.Position, Casualties: casualties,
            Audience: shotAudience, TargetId: target.Id, TargetAudience: targetAudience));
        return new(ActionResult.Ok(), l, casualties);
    }
    private void UpdateRout(LandUnit unit)
    {
        if (unit.Morale <= 0 && !unit.Routed) { unit.Routed = true; unit.Formation = Formation.Travel; Events.Add(new("Rout", unit.Name, Audience: Audience(unit))); }
        else if (unit.Routed && unit.Morale >= .25) { unit.Routed = false; Events.Add(new("Rallied", unit.Name, Audience: Audience(unit))); }
    }
    private void Capture(LandUnit unit)
    {
        foreach (var objective in Objectives.Where(o => o.Position == unit.Position && o.Owner != unit.Side))
        { objective.Owner = unit.Side; Events.Add(new("Captured", unit.Name, objective.Name, objective.Points, Audience: Audience(unit))); }
    }
    private void CheckAnnihilation()
    {
        if (Finished) return;
        if (OnMapUnits.Any(u => u.Side == 0) && OnMapUnits.Any(u => u.Side == 1)) return;
        Finished = true;
        var survivor = OnMapUnits.FirstOrDefault()?.Side;
        if (survivor is not null) foreach (var objective in Objectives) objective.Owner = survivor;
        Events.Add(new("Finished"));
    }
    private void BeginSide()
    {
        foreach (var unit in OnMapUnits.Where(u => u.Side == ActiveSide).ToArray())
        {
            if (Finished || unit.State != UnitState.OnMap) continue;
            unit.Minutes = 20;
            if (!unit.Routed) continue;
            unit.Formation = Formation.Travel;
            var known = KnownEnemyPositions(unit.Side);
            if (known.Count > 0)
            {
                var reachable = FindPaths(unit, 10, true).Costs;
                var target = reachable.Keys.OrderByDescending(p => known.Min(p.Distance)).ThenBy(p => reachable[p]).ThenBy(p => p.Y).ThenBy(p => p.X).First();
                if (target != unit.Position) MoveWithin(unit, target, 10, true);
            }
            // The automatic retreat allocation expires even if terrain or a stack blocks it.
            if (unit.State == UnitState.OnMap) unit.Minutes = 10;
        }
        RefreshObservation();
    }
    public ActionResult EndPhase()
    {
        if (Finished) return ActionResult.Fail("Finished");
        FriendlyAiActive = false;
        assaults.Clear();
        // Recovery belongs to the side finishing its action, before the opponent begins.
        foreach (var unit in OnMapUnits.Where(u => u.Side == ActiveSide))
        {
            unit.Suppression = Math.Max(0, unit.Suppression - 20 * Math.Max(.01, unit.Suppression * .025) * TacticalCommand(unit).Recovery);
            unit.Morale = Math.Min(1, unit.Morale + .032 * TacticalCommand(unit).Recovery);
            if (!unit.Fired && !unit.Moved && !unit.Attacked) unit.Fatigue = Math.Max(0, unit.Fatigue - .008);
            UpdateRout(unit);
            unit.Fired = unit.Moved = unit.Attacked = unit.ActedBeforeFiring = false;
        }
        if (ActiveSide == 0) { ActiveSide = 1; BeginSide(); return ActionResult.Ok(); }
        Time = Time.AddMinutes(20);
        Events.Add(new("RoundEnded", Value: Round));
        if (Time >= EndTime) { Finished = true; Events.Add(new("Finished")); RefreshObservation(); return ActionResult.Ok(); }
        Round++; RollCommand(); ActiveSide = 0; BeginSide(); return ActionResult.Ok();
    }
    public VictoryResult Score()
    {
        var a = Baseline.Where(u => u.Side == 0).Sum(u => u.Strength); var b = Baseline.Where(u => u.Side == 1).Sum(u => u.Strength);
        return Victory.Calculate(a, b, a - Units.Where(u => u.Side == 0).Sum(u => u.Strength), b - Units.Where(u => u.Side == 1).Sum(u => u.Strength),
            Objectives.Where(o => o.Owner == 0).Sum(o => o.Points), Objectives.Where(o => o.Owner == 1).Sum(o => o.Points), Objectives.Sum(o => o.Points));
    }
}
