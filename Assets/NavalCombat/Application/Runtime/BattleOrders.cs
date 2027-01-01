using CoreUtils;
using NavalCombatCore;

namespace NavalCombat.Application;

public enum BattleOrderKind { Course, Follow, Relative, Screen, FireDoctrine, AttackConstraint, ClearConstraint, ManualBattery }

public sealed record BattleOrder(BattleOrderKind Kind, string ShipId, string TargetId = null,
    double? Heading = null, double? Knots = null, double? Yards = null, double? Bearing = null,
    bool Absolute = false, DoctrineSetting? Doctrine = null, int? Battery = null);
public sealed record OrderResult(int Index, bool Valid, bool Applied, string Reason);

public sealed partial class BattleSession
{
    void RequireCommandWindow(DateTime at)
    {
        RequirePlayerView();
        if (Phase != BattlePhase.Running || Speed != SimulationSpeed.Paused || AwaitingEndDecision ||
            UsesFleetTurns && !HumanCanPlan)
            throw new InvalidOperationException("Orders require a paused battle with no pending end decision.");
        if (GameState.scenarioState.dateTime != at)
            throw new InvalidOperationException("Stale turn. Read the current situation first.");
    }

    public OrderResult[] ValidateOrders(DateTime at, IReadOnlyList<BattleOrder> orders) => ProcessOrders(at, orders, false);
    public OrderResult[] SubmitOrders(DateTime at, IReadOnlyList<BattleOrder> orders) => ProcessOrders(at, orders, true);

    OrderResult[] ProcessOrders(DateTime at, IReadOnlyList<BattleOrder> orders, bool submit)
    {
        RequireCommandWindow(at);
        if (orders == null) throw new ArgumentNullException(nameof(orders));
        var results = new OrderResult[orders.Count];
        var actions = new Action[orders.Count];
        var leaders = new Dictionary<ShipLog, ShipLog>();
        var edits = new HashSet<(string, BattleOrderKind, int?)>();
        for (var i = 0; i < orders.Count; i++)
        {
            try
            {
                var o = orders[i] ?? throw new ArgumentException("Missing order.");
                var kind = o.Kind == BattleOrderKind.ClearConstraint ? BattleOrderKind.AttackConstraint : o.Kind;
                if (!edits.Add((o.ShipId, kind, kind == BattleOrderKind.ManualBattery ? o.Battery : null)))
                    throw new InvalidOperationException("Duplicate or conflicting order.");
                actions[i] = PrepareOrder(o, leaders);
                results[i] = new(i, true, false, null);
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                results[i] = new(i, false, false, e.Message);
            }
        }
        // Preflight the entire list, including links introduced by earlier orders in it.
        if (!submit || results.Any(r => !r.Valid)) return results;
        for (int i = 0; i < actions.Length; i++)
        {
            try
            {
                actions[i]();
                results[i] = results[i] with { Applied = true };
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException)
            {
                results[i] = new(i, false, false, e.Message);
                break;
            }
        }
        return results;
    }

    Action PrepareOrder(BattleOrder o, Dictionary<ShipLog, ShipLog> leaders)
    {
        var id = o.ShipId;
        var ship = Friendly(id);
        RequireDeployedPlayerShip(id);
        var target = o.TargetId;
        switch (o.Kind)
        {
            case BattleOrderKind.FireDoctrine:
                if (o.Doctrine is not { } value || !Enum.IsDefined(typeof(DoctrineSetting), value))
                    throw new ArgumentException("Specify a fire doctrine.");
                return () => { SetDoctrineValue(ship.doctrine.fireAutomaticType, value); NotifyChanged(); };
            case BattleOrderKind.ClearConstraint:
                return () => CancelAttackConstraint(id);
            case BattleOrderKind.ManualBattery:
            case BattleOrderKind.AttackConstraint:
                if (!Contacts().Any(x => x.objectId == target)) throw new InvalidOperationException("No such contact.");
                var enemy = RequireAttackTarget(ship, target);
                if (o.Kind == BattleOrderKind.AttackConstraint) return () => SetAttackConstraint(id, target);
                if (o.Battery is not int index || index < 0 || index >= ship.batteryStatus.Count)
                    throw new ArgumentException("Specify a battery index.");
                var battery = ship.batteryStatus[index];
                if (battery.IsChangeTargetBlocked()) throw new InvalidOperationException("Battery cannot change target.");
                var bearing = MeasureStats.MeasureApproximation(ship, enemy).observerToTargetBearingRelativeToBowDeg;
                var edit = new ManualTargetOrders();
                foreach (var m in battery.mountStatus.Where(m => m.IsOperational() && m.MountRecord.IsInArc(bearing)))
                    edit.Guns[m] = true;
                if (edit.Guns.Count == 0) throw new InvalidOperationException("No operational mount bears on this target.");
                foreach (var d in battery.fireControlSystemStatusRecords.Where(d => d.IsOperational()))
                    edit.Directors[d] = true;
                return () => SetManualTargets(id, target, edit);
        }

        RequireCommandableShip(id);
        if (leaders.ContainsKey(ship)) throw new InvalidOperationException("Only one movement order per ship is allowed.");
        if (o.Kind == BattleOrderKind.Course)
        {
            if (o.Heading is not (>= 0 and < 360) || o.Knots is not double speed || !double.IsFinite(speed) ||
                speed < ship.GetMinSpeedKnots() || speed > ship.GetMaxSpeedKnots())
                throw new ArgumentException("Invalid heading or speed outside the ship's current limits.");
            leaders.Add(ship, null);
            return () => IssueIndependentOrder(id, o.Heading.Value, speed);
        }

        var leader = Friendly(target);
        RequireFriendlyControlTarget(ship, target);
        EnsureControlRelationshipIsValid(ship, leader);
        var seen = new HashSet<ShipLog> { ship };
        for (var p = leader; p != null; p = leaders.TryGetValue(p, out var next) ? next :
            p.GetEffectiveControlMode() == ControlMode.ScreenTarget ? p.screenTarget : p.GetControlPredecessorOnMap())
            if (!seen.Add(p)) throw new InvalidOperationException("The orders create a control loop.");

        if (o.Kind == BattleOrderKind.Relative || o.Kind == BattleOrderKind.Follow && o.Yards.HasValue)
            ValidatePositiveDistance(o.Yards ?? 0, "Station distance");
        if (o.Kind == BattleOrderKind.Relative && o.Bearing is not (>= 0 and < 360))
            throw new ArgumentException("Specify a bearing from 0 to less than 360 degrees.");
        if (o.Kind == BattleOrderKind.Screen && (!CanOrderTorpedoDivision(ship) || !leader.CanBeScreened()))
            throw new InvalidOperationException("This division cannot screen that ship.");
        leaders.Add(ship, leader);
        return o.Kind switch
        {
            BattleOrderKind.Follow => () => SetFollowTarget(id, target, o.Yards),
            BattleOrderKind.Relative => () => SetRelativeTarget(id, target, (o.Yards.Value, o.Bearing.Value, o.Absolute)),
            BattleOrderKind.Screen => () => SetScreenTarget(id, target),
            _ => throw new ArgumentException("Unknown order.")
        };
    }
}
