using System;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;

namespace NavalCombatCore;

public enum CruiserMission { Automatic, Scout, Screen, CounterScreen, Intercept, Support, Independent }

public partial class ShipGroup
{
    // Optional scenario override, inherited from the nearest enclosing group.
    [System.ComponentModel.DefaultValue(CruiserMission.Automatic)]
    public CruiserMission cruiserMission;
}

public partial class ShipLog
{
    public CruiserOrder cruiserOrder;
}

public sealed class CruiserOrder
{
    public CruiserMission mission;
    public string supportId;
    public string targetId;
    public LatLon station;
    public double speed;
    public DateTime since;

    // Score the same six-minute trials as the gunnery planner. Keep the
    // tactical target on the flank and stay inside the moving patrol area.
    internal double Cost(LowLevelCoursePlanner.ExtrapolatedRecord trial,
        List<LowLevelCoursePlanner.ExtrapolatedRecord> enemies)
    {
        var frame = new MeasureUtils.LocalProjection(trial.latitudeDeg, trial.longitudeDeg);
        double Range(double lat, double lon)
        {
            double x = frame.LongitudeToX(lon), y = frame.LatitudeToY(lat);
            return Math.Sqrt(x * x + y * y);
        }
        double separation = Range(station.LatDeg, station.LonDeg);
        double standOff = mission == CruiserMission.Support ? 9500 : 12000;
        double safety = 0, engagement = 0;
        foreach (var contact in enemies)
        {
            if (contact.original is not ShipLog s) continue;
            bool capital = s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser;
            if (!capital && s.objectId != targetId) continue;
            double range = Range(contact.latitudeDeg, contact.longitudeDeg);
            if (capital)
                safety = Math.Max(safety, Math.Max(0, standOff - range) / 1600);
            if (s.objectId == targetId)
            {
                double desired = mission == CruiserMission.Intercept ? 3500 : mission == CruiserMission.CounterScreen ? 6000 : standOff;
                engagement = Math.Abs(range - desired) / 8500;
            }
        }
        return separation / 4200 + safety + engagement;
    }
}

public partial class NavalGameState
{
    static CruiserMission MissionFor(ShipLog lead)
    {
        for (var group = ((IShipGroupMember)lead).GetParentGroup(); group != null;
            group = ((IShipGroupMember)group).GetParentGroup())
            if (group.cruiserMission != CruiserMission.Automatic) return group.cruiserMission;
        return CruiserMission.Automatic;
    }

    // Assign a single division per immediate threat. Other screens remain
    // between the fleet and the enemy rather than joining a general chase.
    static ShipLog ScreenTarget(ShipLog lead, ShipLog support, List<ShipLog> contacts,
        HashSet<ShipLog> claimed, bool intercept)
    {
        ShipLog best = null;
        double bestCost = double.PositiveInfinity;
        foreach (var s in contacts)
        {
            if (!(intercept ? s.IsTorpedoCraft() : Cruiser(s)) || claimed.Contains(s)) continue;
            double distance = Distance(support, s);
            if (distance > (intercept ? 14000 : 16000) || Distance(lead, s) > 16000) continue;
            var (time, miss) = ClosestApproach(Offset(support.position, s.position), Motion(s) - Motion(support));
            if (intercept ? miss > 7500 || time == 0 && distance > 4000 : miss > 12000) continue;
            double cost = Distance(lead, s) + miss;
            if (s.objectId == lead.cruiserOrder?.targetId) cost -= 2500;
            if (cost < bestCost) (best, bestCost) = (s, cost);
        }
        return best;
    }

    static void PlanCruisers(Dictionary<string, List<ShipLog>> divisions, List<ShipLog> ships,
        List<ShipLog> contacts, FleetCommand command, DateTime now)
    {
        var supportShips = ships.Where(s => Capital(s) && s.lineDeparture == null && s.CanBeScreened()).ToList();
        var enemyLine = contacts.Where(Capital).ToList();
        var claimed = new HashSet<ShipLog>();
        int screenIndex = 0;
        // Give scenario assignments first choice of their contacts. Stable
        // ordering preserves the normal patrol slots within each priority.
        var patrols = divisions.Keys.Select(Lead).Where(Cruiser)
            .Select(lead => (lead, assignment: MissionFor(lead)))
            .OrderBy(p => p.assignment == CruiserMission.Automatic);
        foreach (var (lead, assignment) in patrols)
        {
            var members = divisions[lead.objectId];
            // CL flotilla leaders with DD/TB followers keep TorpedoBoatPlanner.
            if (lead.torpedoManeuver != null || !members.All(s => Cruiser(s) && UnderFleetOrders(s)))
            {
                lead.cruiserOrder = null;
                continue;
            }
            var task = assignment;
            var support = Nearest(lead, supportShips);
            if (support == null || task == CruiserMission.Independent)
            {
                lead.cruiserOrder = null;
                continue;
            }
            var old = lead.cruiserOrder;
            var previous = supportShips.Find(s => s.objectId == old?.supportId);
            if (previous != null && Distance(lead, previous) < Distance(lead, support) + 3000)
                support = previous;

            // Distribute stations on both sides of the threat bearing, even
            // before the fleet has a contact. Keep a reserve close to the line.
            bool armored = lead.shipClass.type == ShipType.ArmoredCruiser;
            int slot = screenIndex++;
            double flank = slot % 2 == 0 ? 1 : -1;
            var enemy = Nearest(support, enemyLine);
            double bearing = enemy != null ? Bearing(support.position, enemy.position) : support.headingDeg;

            ShipLog target = null;
            if (command.disengagingSince.HasValue) task = CruiserMission.Screen;
            if (task == CruiserMission.Intercept || task == CruiserMission.Automatic && !armored && slot % 3 != 2)
                target = ScreenTarget(lead, support, contacts, claimed, true);
            if (target != null) task = CruiserMission.Intercept;
            else if (task == CruiserMission.CounterScreen || task == CruiserMission.Automatic && slot % 3 == 1)
            {
                target = ScreenTarget(lead, support, contacts, claimed, false);
                if (target != null) task = CruiserMission.CounterScreen;
            }
            if (task == CruiserMission.Automatic)
                task = armored ? CruiserMission.Support :
                    slot % 3 == 0 ? CruiserMission.Scout : CruiserMission.Screen;

            double radius = task switch
            {
                CruiserMission.Scout => 8200,
                CruiserMission.Support => 3200,
                CruiserMission.CounterScreen => 6000,
                _ => 4500
            };
            double angle = bearing + flank * (18 + 12 * (slot / 2 % 4));
            if (target != null)
            {
                claimed.Add(target);
                var projected = Ahead(target.position, target.headingDeg, YardsPerSecond(target.speedKnots) * 120);
                angle = Bearing(support.position, projected);
                // Interpose without running through the attacking formation.
                double gap = task == CruiserMission.Intercept ? 3000 : 5000;
                radius = Math.Clamp(MeasureUtils.ApproximateDistanceYards(support.position, projected) - gap, 1500, 8000);
            }
            else if (task == CruiserMission.Scout || task == CruiserMission.Support)
                target = enemy;

            var station = Ahead(support.position, angle, radius);
            double speed = Math.Max(6, support.speedKnots + (MeasureUtils.ApproximateDistanceYards(lead.position, station) - 750) / 350);
            // Lead a moving station. At stand-off, the patrol falls in parallel.
            station = Ahead(station, support.headingDeg, YardsPerSecond(support.speedKnots) * 300);
            lead.cruiserOrder = new CruiserOrder
            {
                mission = task, station = station, supportId = support.objectId, targetId = target?.objectId,
                speed = Math.Min(speed, members.Min(s => s.GetMaxSpeedKnots())), since = old?.mission == task ? old.since : now
            };
        }
    }
}
