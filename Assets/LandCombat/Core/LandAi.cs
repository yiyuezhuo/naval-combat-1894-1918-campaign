namespace LandCombat.Core;

public enum AiTaskKind { Capture, Defend, Engage, Idle }
public sealed record AiOrder(AiTaskKind Kind, Objective? Objective = null, int? ZoneId = null);
public sealed record AiStep(string Action, string? UnitId = null, Hex? Position = null);
public sealed record AiAssaultPlan(Hex Target, IReadOnlyList<LandUnit> Attackers);

/// <summary>Serial, rule-bound controller for the eligible units of one side. Orders affect direct members only.</summary>
public sealed partial class LandAi
{
    private readonly Battle battle;
    private readonly Func<LandUnit, bool> controls;
    private CancellationToken cancellation;
    private readonly Dictionary<string, AiOrder> orders = new(StringComparer.Ordinal);
    public int Side { get; }
    public AiMap Map { get; }
    public IReadOnlyDictionary<string, AiOrder> Orders => orders;
    public const double RequiredRatio = 3;
    public LandAi(Battle battle, int side, Func<LandUnit, bool>? controls = null)
    { this.battle = battle; Side = side; Map = new(battle, side); this.controls = controls ?? (_ => true); }
    public static double Power(LandUnit unit) => unit.State != UnitState.OnMap || unit.Routed || unit.Template.Type == UnitType.HeadQuarter
        ? 0 : unit.Lethality(FireRate.Normal, Hex.MetersPerHex);
    private bool Ready(LandUnit u) => !battle.Finished && u.Side == Side && u.State == UnitState.OnMap && !u.Routed;
    private bool Usable(LandUnit u) => Ready(u) && controls(u);
    private static bool Line(LandUnit u) => u.Template.Type is UnitType.Infantry or UnitType.Cavalry or UnitType.Engineer;
    private LandUnit[] Members(string id) => Map.Friends.Where(u => u.ParentId == id).ToArray();
    private bool HeadquartersOnly(string id)
    {
        var members = Members(id);
        return members.Length > 0 && members.All(u => u.Template.Type == UnitType.HeadQuarter);
    }
    private AiOrder HeadquartersOrder(string id)
    {
        var parents = battle.Organizations.Where(o => o.Side == Side).ToDictionary(o => o.Id, o => o.ParentId);
        bool Descendant(string group)
        {
            var seen = new HashSet<string>();
            while (seen.Add(group) && parents.TryGetValue(group, out var parent) && parent is not null)
            {
                if (parent == id) return true;
                group = parent;
            }
            return false;
        }
        // Sum each controlled combat unit once, from its direct formation's task.
        var power = Map.Friends.Where(u => controls(u) && Power(u) > 0 && Descendant(u.ParentId))
            .Where(u => orders.GetValueOrDefault(u.ParentId) is { Kind: AiTaskKind.Engage, ZoneId: not null })
            .GroupBy(u => orders[u.ParentId].ZoneId!.Value).ToDictionary(g => g.Key, g => g.Sum(Power));
        var previous = orders.GetValueOrDefault(id)?.ZoneId;
        var zone = Map.Zones.Where(z => power.GetValueOrDefault(z.Id) > 0)
            .OrderByDescending(z => power[z.Id]).ThenBy(z => z.Id == previous ? 0 : 1)
            .ThenBy(z => Distance(id, z)).ThenBy(z => z.Id).FirstOrDefault();
        return zone is null ? new(AiTaskKind.Idle) : new(AiTaskKind.Engage, ZoneId: zone.Id);
    }
    private double GroupPower(string id) => Members(id).Where(controls).Sum(Power);
    private double Distance(string id, EngagementZone zone) => Members(id).Where(controls).SelectMany(u => zone.Cells.Select(u.Position.Steps))
        .Select(d => (double)d).DefaultIfEmpty(double.PositiveInfinity).Min();
    private double Assigned(EngagementZone zone) => Map.Friends.Where(u => !controls(u) && Map.At(u.Position)?.Id == zone.Id).Sum(Power) + orders.Where(o => o.Value.Kind == AiTaskKind.Engage && o.Value.ZoneId == zone.Id).Sum(o => GroupPower(o.Key));
    private bool Needs(EngagementZone z) => Assigned(z) + 1e-9 < RequiredRatio * z.EnemyPower;

    private void Observe(bool influence = false)
    {
        Map.Refresh(influence, cancellation);
        foreach (var id in orders.Keys.ToArray())
            if (orders[id] is { Kind: AiTaskKind.Engage, ZoneId: { } zone } order && Map.Redirects.TryGetValue(zone, out var replacement))
                orders[id] = order with { ZoneId = replacement };
    }

    public void Plan(CancellationToken cancellation = default)
    {
        this.cancellation = cancellation; defenseSignature = null; Observe(true);
        var groups = Map.Friends.Where(controls).Select(u => u.ParentId).Distinct().Order(StringComparer.Ordinal).ToArray();
        foreach (var stale in orders.Keys.Except(groups).ToArray()) orders.Remove(stale);
        // Reconsider all tasks each phase. Existing engagement assignments seed reduction, then global reinforcement.
        foreach (var id in groups.Where(id => !HeadquartersOnly(id)))
            if (!orders.TryGetValue(id, out var o) || o.Kind != AiTaskKind.Engage || !Map.Zones.Any(z => z.Id == o.ZoneId)) orders[id] = new(AiTaskKind.Idle);
        foreach (var zone in Map.Zones)
        {
            var allocated = orders.Where(o => o.Value.Kind == AiTaskKind.Engage && o.Value.ZoneId == zone.Id && !HeadquartersOnly(o.Key)).Select(o => o.Key)
                .OrderByDescending(id => Distance(id, zone)).ThenBy(id => Members(id).Where(controls).Average(u => u.Morale)).ThenBy(id => id, StringComparer.Ordinal).ToArray();
            foreach (var id in allocated)
                if (Assigned(zone) - GroupPower(id) + 1e-9 >= RequiredRatio * zone.EnemyPower) orders[id] = new(AiTaskKind.Idle);
        }
        var available = groups.Where(id => !HeadquartersOnly(id) && orders[id].Kind == AiTaskKind.Idle).ToHashSet();
        var pairs = available.Where(id => GroupPower(id) > 0).SelectMany(id => Map.Zones.Select(z => (Id: id, Zone: z, Distance: Distance(id, z))))
            .OrderBy(p => p.Distance).ThenBy(p => p.Id, StringComparer.Ordinal).ThenBy(p => p.Zone.Id).ToArray();
        foreach (var pair in pairs)
            if (available.Contains(pair.Id) && Needs(pair.Zone))
            { orders[pair.Id] = new(AiTaskKind.Engage, ZoneId: pair.Zone.Id); available.Remove(pair.Id); }
        foreach (var id in available.Order(StringComparer.Ordinal)) orders[id] = ObjectiveOrder(id);
        foreach (var id in groups.Where(HeadquartersOnly)) orders[id] = HeadquartersOrder(id);
        PublishOrders(clearPositions: true);
    }

    private AiOrder ObjectiveOrder(string id)
    {
        double DistanceTo(Objective o) => Members(id).Where(controls).Select(u => (double)u.Position.Steps(o.Position)).DefaultIfEmpty(double.PositiveInfinity).Min();
        var target = battle.Objectives.Where(o => o.Owner != Side).OrderBy(DistanceTo).ThenBy(o => o.Position.Y).ThenBy(o => o.Position.X).FirstOrDefault();
        if (target is not null) return new(AiTaskKind.Capture, target);
        target = battle.Objectives.Where(o => o.Owner == Side).OrderBy(DistanceTo).ThenBy(o => o.Position.Y).ThenBy(o => o.Position.X).FirstOrDefault();
        return target is null ? new(AiTaskKind.Idle) : new(AiTaskKind.Defend, target);
    }

    private AiOrder Order(LandUnit unit)
    {
        if (HeadquartersOnly(unit.ParentId))
        {
            var headquartersOrder = HeadquartersOrder(unit.ParentId);
            orders[unit.ParentId] = headquartersOrder; PublishOrders();
            return headquartersOrder;
        }
        var order = orders.GetValueOrDefault(unit.ParentId) ?? new(AiTaskKind.Idle);
        var valid = order.Kind switch
        {
            AiTaskKind.Capture => order.Objective is { } capture && capture.Owner != Side,
            AiTaskKind.Defend => order.Objective is { } defend && defend.Owner == Side,
            AiTaskKind.Engage => Map.Zones.Any(z => z.Id == order.ZoneId),
            _ => true
        };
        if (!valid)
        {
            orders[unit.ParentId] = new(AiTaskKind.Idle);
            var zone = Map.Zones.Where(Needs).OrderBy(z => Distance(unit.ParentId, z)).ThenBy(z => z.Id).FirstOrDefault();
            order = zone is not null && GroupPower(unit.ParentId) > 0 ? new(AiTaskKind.Engage, ZoneId: zone.Id) : ObjectiveOrder(unit.ParentId);
            orders[unit.ParentId] = order;
        }
        PublishOrders();
        return order;
    }
    private EngagementZone? Zone(LandUnit u)
    {
        var order = Order(u);
        return Map.At(u.Position) ?? (order.Kind == AiTaskKind.Engage ? Map.Zones.FirstOrDefault(z => z.Id == order.ZoneId) : null);
    }

    public static bool CanTakeOver(LandUnit unit) => unit.State == UnitState.OnMap && !unit.Routed &&
        !unit.Moved && !unit.Fired && !unit.ActedBeforeFiring;

    public IEnumerable<AiStep> PlayPhase(bool endPhase = true, CancellationToken cancellation = default)
    {
        if (!battle.FriendlyAiActive) return PlayControlledPhase(endPhase, cancellation);
        // Freeze eligibility at handoff so an AI move can still be followed by a turn or a shot.
        var remaining = battle.Units.Where(u => u.Side == Side && controls(u) && CanTakeOver(u)).ToHashSet();
        return new LandAi(battle, Side, remaining.Contains).PlayControlledPhase(endPhase, cancellation);
    }

    private IEnumerable<AiStep> PlayControlledPhase(bool endPhase, CancellationToken cancellation)
    {
        if (battle.Finished || battle.ActiveSide != Side) yield break;
        Plan(cancellation); yield return new("Plan");
        // Rear-area movement retains Line -> Support -> HQ order. Contact interrupts each individual step.
        foreach (var unit in Map.Friends.Where(u => u.Template.Type != UnitType.HeadQuarter).OrderBy(u => Line(u) ? 0 : 1).ThenBy(u => u.Id, StringComparer.Ordinal).ToArray())
        {
            if (!Usable(unit) || Zone(unit) is not null) continue;
            foreach (var step in Strategic(unit)) yield return step;
        }
        // Fire preparation precedes line movement. Support positions are allocated globally by pair score.
        foreach (var step in SupportActions()) yield return step;
        foreach (var step in LineActions()) yield return step;
        var plans = PlanAssaults();
        PublishPositions(plans.SelectMany(p => p.Attackers.Select(u => new KeyValuePair<LandUnit, Hex>(u, p.Target))), "Assault");
        var committed = plans.SelectMany(p => p.Attackers).ToHashSet();
        foreach (var unit in Map.Friends.Where(Line).ToArray())
            if (Usable(unit) && !committed.Contains(unit)) foreach (var step in Shoot(unit)) yield return step;
        foreach (var plan in plans)
        {
            foreach (var unit in plan.Attackers)
            {
                cancellation.ThrowIfCancellationRequested();
                if (!Usable(unit) || !battle.CanJoinAssault(unit, plan.Target).Success) continue;
                battle.Execute(new(Side, BattleCommandKind.JoinAssault, unit.Id, plan.Target)); Observe(); yield return new("JoinAssault", unit.Id, plan.Target);
            }
            if (battle.Finished) break;
            if (battle.HasAssault(plan.Target)) { battle.Execute(new(Side, BattleCommandKind.ResolveAssault, Target: plan.Target)); Observe(); yield return new("ResolveAssault", Position: plan.Target); }
        }
        battle.PublishAiPlans(Side, [], battle.AiPlans.Where(p => p.Side == Side && p.Purpose == "Assault").Select(p => p.Key).ToArray());
        foreach (var step in HeadquartersActions()) yield return step;
        if (endPhase && !battle.Finished && battle.ActiveSide == Side)
        { cancellation.ThrowIfCancellationRequested(); battle.Execute(new(Side, BattleCommandKind.EndPhase)); yield return new("EndPhase"); }
    }

    public IReadOnlyList<AiAssaultPlan> PlanAssaults()
    {
        var plans = new List<AiAssaultPlan>(); var used = new HashSet<LandUnit>();
        foreach (var target in Map.Enemies.Select(u => u.Position).Distinct().OrderBy(h => h.Y).ThenBy(h => h.X))
        {
            var attackers = Map.Friends.Where(u => Line(u) && Usable(u) && !used.Contains(u) && battle.CanJoinAssault(u, target).Success).ToArray();
            var attack = attackers.Sum(u => battle.AssaultValue(u, true, target));
            var defense = Map.Enemies.Where(u => u.Position == target).Sum(u => battle.AssaultValue(u, false, target));
            if (attack <= 0 || attack <= 2 * defense) continue;
            plans.Add(new(target, attackers)); used.UnionWith(attackers);
        }
        return plans;
    }

    private IEnumerable<AiStep> FormationTo(LandUnit unit, Formation formation)
    {
        cancellation.ThrowIfCancellationRequested();
        if (Usable(unit) && unit.Formation != formation && battle.Execute(new(Side, BattleCommandKind.Formation, unit.Id)).Result.Success)
        { Observe(); yield return new("Formation", unit.Id, unit.Position); }
    }
    private int BestFacing(LandUnit unit, Hex at, IEnumerable<LandUnit>? targets = null, int? preferredFacing = null)
    {
        var enemies = (targets ?? Map.Enemies).Where(e => e.Position.Steps(at) <= 3).ToArray();
        return Enumerable.Range(0, 6).OrderByDescending(f => enemies.Count(e => Battle.InFront(at, f, e.Position)))
            .ThenBy(f => f == (preferredFacing ?? unit.Facing) ? 0 : 1).ThenBy(f => f).First();
    }
    private double TurnCost(LandUnit unit, int facing)
    {
        var delta = (facing - unit.Facing + 6) % 6;
        var baseCost = delta == 0 ? 0 : delta == 3 ? (unit.Template.Type == UnitType.Cavalry ? 2 : 3) :
            Math.Min(delta, 6 - delta) * (unit.Template.Type == UnitType.Cavalry ? 2.5 : 3);
        if (unit.Template.Type == UnitType.Cavalry && delta is 2 or 4) baseCost = 4.5;
        return baseCost * (1 + battle.OperationalPenalty(unit));
    }
    private IEnumerable<AiStep> Face(LandUnit unit, int facing)
    {
        for (var attempt = 0; attempt < 2 && Usable(unit) && unit.Facing != facing; attempt++)
        {
            cancellation.ThrowIfCancellationRequested();
            var delta = (facing - unit.Facing + 6) % 6;
            var reverseFirst = unit.Template.Type == UnitType.Cavalry && delta is 2 or 4;
            if (!battle.Execute(new(Side, BattleCommandKind.Turn, unit.Id, Steps: delta == 3 || reverseFirst ? 3 : delta < 3 ? 1 : -1)).Result.Success) break;
            Observe(); yield return new("Turn", unit.Id, unit.Position);
        }
    }
    private IEnumerable<AiStep> Walk(LandUnit unit, Hex destination, bool stopAtContact, bool reserveFacing = false)
    {
        if (!Usable(unit) || unit.Minutes <= 0 || destination == unit.Position) yield break;
        var path = AiNavigation.Paths(battle, unit, unit.Formation, cancellation, destination).To(destination);
        foreach (var next in path.Skip(1))
        {
            cancellation.ThrowIfCancellationRequested();
            if (!Usable(unit) || unit.Minutes <= 0 || stopAtContact && Map.At(unit.Position) is not null) break;
            var cost = battle.MovementCost(unit, unit.Position, next, true);
            if (cost > unit.Minutes + 1e-8) break;
            if (reserveFacing)
            {
                var movingFacing = Enumerable.Range(0, 6).First(d => unit.Position.Neighbor(d) == next);
                var best = BestFacing(unit, next, preferredFacing: movingFacing);
                var proxy = AiNavigation.Proxy(unit, next, unit.Formation); proxy.Facing = movingFacing;
                var remaining = battle.EnemyControl(unit, next, true) ? 0 : unit.Minutes - cost;
                if (movingFacing != best && remaining + 1e-8 < TurnCost(proxy, best))
                { foreach (var step in Face(unit, BestFacing(unit, unit.Position))) yield return step; break; }
            }
            var before = unit.Position;
            var result = battle.Execute(new(Side, BattleCommandKind.Move, unit.Id, next)).Result; Observe();
            if (unit.Position != before) yield return new("Move", unit.Id, unit.Position);
            if (!result.Success || unit.Position == before || stopAtContact && Map.At(unit.Position) is not null) break;
        }
    }

    private IEnumerable<AiStep> Shoot(LandUnit unit)
    {
        if (!Usable(unit) || unit.Fired || unit.Formation != Formation.Deployed) yield break;
        var target = Map.Enemies.Where(t => battle.PreviewFire(unit, t).Allowed)
            .OrderByDescending(t => battle.ExpectedFirepowerReduction(unit, t)).ThenBy(t => t.Id, StringComparer.Ordinal).FirstOrDefault();
        if (target is not null)
        { cancellation.ThrowIfCancellationRequested(); battle.Execute(new(Side, BattleCommandKind.Fire, unit.Id, TargetId: target.Id)); Observe(); yield return new("Fire", unit.Id, target.Position); }
    }
}
