using NavalCombatCore;

namespace NavalCombat.Application;

public enum FormationAction { DeployLine, Detach, Regroup }
public sealed record FormationOrder(FormationAction Action, string[] ShipIds, double SpacingYards = 500,
    double? MinimumKnots = null, double? DamageLimitPercent = null);
public sealed record FormationResult(bool Valid, bool Applied, string Reason, string[] Line, string[] Detached);

public sealed partial class BattleSession
{
    public FormationResult ValidateFormation(DateTime at, FormationOrder order) => PlanFormation(at, order, false);
    public FormationResult SubmitFormation(DateTime at, FormationOrder order) => PlanFormation(at, order, true);

    FormationResult PlanFormation(DateTime at, FormationOrder order, bool apply)
    {
        RequireCommandWindow(at);
        try
        {
            if (order?.ShipIds == null || order.ShipIds.Length == 0 ||
                !Enum.IsDefined(typeof(FormationAction), order.Action))
                throw new ArgumentException("Select ships for a formation order.");
            ValidatePositiveDistance(order.SpacingYards, "Line spacing");
            if (order.MinimumKnots is double min && (!double.IsFinite(min) || min < 0) ||
                order.DamageLimitPercent is double limit && (!double.IsFinite(limit) || limit <= 0))
                throw new ArgumentException("Invalid regroup limits.");
            var selected = order.ShipIds.Select(Friendly).ToList();
            if (selected.Distinct().Count() != selected.Count)
                throw new ArgumentException("Each ship can appear only once.");
            var lead = selected[0].GetControlRoot();
            if (order.Action == FormationAction.DeployLine)
            {
                if (selected.Count < 2 || selected.Any(x => x.GetControlRoot() != x))
                    throw new ArgumentException("Select at least two independent division leaders in sailing order.");
            }
            else if (selected.Any(x => x.GetControlRoot() != lead))
                throw new ArgumentException("Select ships from one formation.");

            // Preserve the existing order within each division. Flatten branches in scenario order.
            var members = new List<ShipLog>();
            var visited = new HashSet<ShipLog>();
            var children = GameState.shipLogsOnMap.ToLookup(x => x.GetControlPredecessorOnMap());
            void Append(ShipLog x)
            {
                if (!visited.Add(x)) throw new InvalidOperationException("Overlapping or cyclic formations.");
                if (!IsPlayerShip(x) || x.IsLandBattery() || !x.HasOperationalCrew || x.IsSurpriseCommandChangeBlocked() ||
                    x.GetEffectiveControlMode() == ControlMode.ScreenTarget)
                    throw new InvalidOperationException("Every member must be an available ship under your command, outside screening duty.");
                members.Add(x);
                foreach (var child in children[x]) Append(child);
            }
            if (order.Action == FormationAction.DeployLine)
                foreach (var ship in selected) Append(ship);
            else Append(lead);

            bool Drop(ShipLog x) => order.Action switch
            {
                FormationAction.Detach => selected.Contains(x),
                FormationAction.Regroup => x.GetMaxSpeedKnots() < order.MinimumKnots ||
                    x.damagePoint * 100d / Math.Max(1d, x.shipClass.damagePoint) >= order.DamageLimitPercent,
                _ => false
            };
            var detached = members.Where(Drop).ToList();
            var line = members.Where(x => !detached.Contains(x)).ToList();
            if (line.Count == 0) throw new InvalidOperationException("The order leaves no ship to lead the line.");
            if (apply)
            {
                var heading = lead.desiredHeadingDeg;
                var speed = lead.desiredSpeedKnots;
                foreach (var x in detached)
                {
                    TakeManualManeuverControl(x, ControlMode.Independent);
                    x.desiredHeadingDeg = x.headingDeg;
                    x.desiredSpeedKnots = Math.Clamp(x.speedKnots, x.GetMinSpeedKnots(), x.GetMaxSpeedKnots());
                }
                if (line[0] != lead)
                {
                    TakeManualManeuverControl(line[0], ControlMode.Independent);
                    line[0].desiredHeadingDeg = heading;
                    line[0].desiredSpeedKnots = Math.Clamp(speed, line[0].GetMinSpeedKnots(), line[0].GetMaxSpeedKnots());
                }
                SetManualManeuverDoctrine(line[0]);
                for (int i = 1; i < line.Count; i++)
                {
                    var ship = line[i];
                    TakeManualManeuverControl(ship, ControlMode.FollowTarget);
                    ship.followedTargetObjectId = line[i - 1].objectId;
                    ship.followDistanceYards = order.SpacingYards;
                }
                NotifyChanged();
            }
            return new(true, apply, null, line.Select(x => x.objectId).ToArray(), detached.Select(x => x.objectId).ToArray());
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException)
        {
            return new(false, false, e.Message, Array.Empty<string>(), Array.Empty<string>());
        }
    }
}
