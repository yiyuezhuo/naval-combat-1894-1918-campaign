using System;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

// These are orders, not changes to the order of battle. IDs and geographic positions
// survive a save. A missing order in an older scenario means ordinary automatic control.
public partial class ShipGroup
{
    public string battleLineId;          // Optional division/squadron assignment. "Independent" opts out.
    public LatLon fleetWithdrawalPoint;  // Optional scenario exit on the side's root group.
    public FleetCommand fleetCommand;
}

public partial class ShipLog
{
    public LineDeparture lineDeparture;
    public DateTime unableToKeepStationSince;
    public bool ShouldSerializeunableToKeepStationSince() => unableToKeepStationSince != default;
}

public enum DepartureReason { Straggling, Disengaging, EmergencyWithdrawal }

public class LineDeparture
{
    public DepartureReason reason;
    public string divisionShipId;
    public DateTime leftAt;
    public double clearCourse;
    public double withdrawalCourse;
}

public class FleetCommand
{
    public List<BattleLine> lines = new();
    public int initialShips;
    public double initialStrength;
    public int adverseAssessments;
    public DateTime? disengagingSince;
    public int openingAssessments;
    public List<FleetContact> lastContacts = new();
    public double threatBearing = -1;
    public bool withdrawing;
    public LatLon exit;
    public double exitCourse;
    public bool passedExit;
    public List<StrengthReport> recent = new();
    public bool cruiserForce;
}

public class FleetContact
{
    public string shipId;
    public LatLon position;
}

public class StrengthReport
{
    public DateTime time;
    public double strength;
}

public partial class NavalGameState
{
    DateTime nextStationCheck;
    static bool Capital(ShipLog s) => s.shipClass?.type is ShipType.Battleship or ShipType.Battlecruiser;
    static bool Gunship(ShipLog s) => Capital(s) || s.shipClass?.type is ShipType.ArmoredCruiser or ShipType.LightCruiser;
    static bool UnderFleetOrders(ShipLog s) =>
        s.doctrine.GetManeuverAutomaticType() == AutomaticType.Automatic && !s.IsSurpriseRestricted() &&
        s.torpedoManeuver?.playerDirected != true &&
        !(s.controlMode == ControlMode.ScreenTarget && s.automaticScreenGroupId == null);

    static double Bearing(LatLon from, LatLon to) => MeasureUtils.NormalizeAngle(
        MeasureStats.Approximation.CalculateInitialBearing(from.LatDeg, from.LonDeg, to.LatDeg, to.LonDeg));
    static double Distance(ShipLog a, ShipLog b) => MeasureUtils.ApproximateDistanceYards(a.position, b.position);
    static LatLon Ahead(LatLon from, double course, double yards)
    {
        var (lat, lon) = MeasureStats.Approximation.CalculateNewPosition(from.LatDeg, from.LonDeg, course, yards * .9144);
        return new LatLon(lat, lon);
    }

    static void OrderHelm(ShipLog leader, double course, double knots, HashSet<ShipLog> assigned)
    {
        if (leader.HasManualRoute()) leader.ClearManualRoute();
        leader.ClearAutomaticOperationalRouteState();
        leader.desiredHeadingDeg = MeasureUtils.NormalizeAngle(course);
        leader.desiredSpeedKnots = Math.Min(leader.GetMaxSpeedKnots(), knots);
        assigned.Add(leader);
    }

    // Keep the slowest *design* in the plan, not the slowest casualty. Otherwise
    // slowing down for a straggler hides the very speed deficit that should release it.
    static double PlannedSpeed(IEnumerable<ShipLog> ships) =>
        Math.Max(5, ships.Min(s => s.shipClass.speedKnots) - 2);

    static double GunFraction(ShipLog ship)
    {
        int barrels = 0, usable = 0;
        foreach (var battery in ship.batteryStatus)
        {
            if (battery.GetBatteryRecord()?.fireControlType?.role != FireControlSystemRole.Primary) continue;
            foreach (var mount in battery.mountStatus)
            {
                barrels += mount.barrels;
                if (mount.IsOperational()) usable += mount.barrels;
            }
        }
        return barrels == 0 ? 1 : (double)usable / barrels;
    }

    static double Damage(ShipLog s) => s.damagePoint / Math.Max(1, s.shipClass.damagePoint);
    static double Weight(ShipLog s) => Math.Max(1, s.shipClass.displacementTons);
    static double Strength(ShipLog s)
    {
        if (!s.CanBeScreened() || s.lineDeparture != null) return 0;
        return Weight(s) * Math.Max(0, 1 - Damage(s)) * (.25 + .75 * GunFraction(s)) *
            Math.Min(1, s.GetMaxSpeedKnots() / Math.Max(1, s.shipClass.speedKnots - 2));
    }

    // Called before combat changes the opening strength, including on a partially
    // damaged scenario start. Persist it with the side through save/load.
    void CaptureFleetStrength()
    {
        foreach (var side in shipGroups)
        {
            if (!string.IsNullOrEmpty(side.parentObjectId) || side.fleetCommand != null) continue;
            var ships = side.Walk<ShipLog>().Where(s => Gunship(s) && s.CanBeScreened()).ToList();
            bool cruisers = !ships.Any(Capital);
            if (!cruisers) ships.RemoveAll(s => !Capital(s));
            if (ships.Count > 0)
                side.fleetCommand = new FleetCommand
                {
                    initialShips = ships.Count, initialStrength = ships.Sum(Strength), cruiserForce = cruisers
                };
        }
    }

    static ShipLog Nearest(ShipLog ship, List<ShipLog> contacts)
    {
        ShipLog nearest = null;
        double best = double.PositiveInfinity;
        foreach (var target in contacts)
        {
            var d = MeasureUtils.ApproximateDistanceSquaredYards(ship.position, target.position);
            if (d < best) (best, nearest) = (d, target);
        }
        return nearest;
    }

    // Compare both sides on the same observable basis. Slow ships can still fire.
    // Neither hidden damage nor the opponent's orders enter the local balance.
    static double Presence(ShipLog s) =>
        Weight(s) * (.5 + .5 * Math.Clamp(s.speedKnots / Math.Max(1, s.shipClass.speedKnots - 2), 0, 1));

    double AssessContacts(ShipGroup side, ShipLog anchor, List<ShipLog> local, DateTime now)
    {
        var command = side.fleetCommand;
        var last = command.recent.LastOrDefault();
        var elapsed = last == null ? 0 : (now - last.time).TotalSeconds;
        double opening = 0, total = 0, opposing = 0;
        Vec threat = default;
        var previous = command.lastContacts.ToDictionary(c => c.shipId, c => c.position);
        command.lastContacts.Clear();
        foreach (var target in local)
        {
            // A lone flanker can be the nearest ship while the main body
            // lies abeam. Average unit bearings so distant ships get no extra vote.
            var weight = Presence(target);
            threat += Vec.Normalize(Offset(anchor.position, target.position)) * weight;
            opposing += weight;
            command.lastContacts.Add(new FleetContact { shipId = target.objectId, position = target.position.Clone() });
            total += Weight(target);
            if (elapsed <= 0 || elapsed > 180 || !previous.TryGetValue(target.objectId, out var old) ||
                FogOfWarEnabled && ContactSince(side.objectId, target) > last.time) continue;

            // Measure both fixes from the same point. Our own turn away, a
            // change of flagship or a lost contact must not manufacture a retreat.
            var gain = Distance(anchor, target) - MeasureUtils.ApproximateDistanceYards(anchor.position, old);
            if (gain >= 5 * MeasureUtils.navalMileToYard * elapsed / 3600) opening += Weight(target);
        }
        command.openingAssessments = total > 0 && opening >= .60 * total
            ? Math.Min(2, command.openingAssessments + 1) : 0;
        if (threat.LengthSquared() > .01 * opposing * opposing)
            command.threatBearing = MeasureUtils.NormalizeAngle(Math.Atan2(threat.X, threat.Y) * 180 / Math.PI);
        else if (Nearest(anchor, local) is { } nearest)
            command.threatBearing = Bearing(anchor.position, nearest.position);
        return opposing;
    }

    void AssessFleet(ShipGroup side, List<ShipLog> capitals, List<ShipLog> contacts, DateTime now)
    {
        var command = side.fleetCommand;
        if (command.withdrawing || command.initialStrength <= 0 || command.initialShips < 2 ||
            side.doctrine.GetManeuverAutomaticType() != AutomaticType.Automatic) return;

        var effective = capitals.Where(s => s.CanBeScreened() && s.lineDeparture == null).ToList();
        var own = effective.Sum(Strength);
        var loss = 1 - own / command.initialStrength;
        var anchor = effective.FirstOrDefault() ?? capitals.FirstOrDefault();
        if (anchor == null) anchor = side.Walk<ShipLog>().FirstOrDefault(s => s.CanBeScreened() && UnderFleetOrders(s));
        if (anchor == null) return;

        var local = contacts.Where(s => (command.cruiserForce ? Gunship(s) : Capital(s)) && Distance(anchor, s) <= 30000).ToList();
        var opposing = AssessContacts(side, anchor, local, now);
        if (local.Count == 0 && Nearest(anchor, contacts) is { } enemy)
            command.threatBearing = Bearing(anchor.position, enemy.position);
        var history = command.recent;
        history.RemoveAll(r => (now - r.time).TotalMinutes > 10);
        bool deteriorating = history.Count > 0 && history[0].strength - own >= .12 * command.initialStrength;
        history.Add(new StrengthReport { time = now, strength = own });
        if (loss < .55)
        {
            // A single disabled division can affect all three loss measures.
            // Require a separate indication of pressure before breaking contact.
            var depleted = loss >= .30 || effective.Count * 3 <= command.initialShips * 2 || deteriorating;
            var friendly = capitals.Where(s => s.operationalState == ShipOperationalState.Operational &&
                Distance(anchor, s) <= 30000).Sum(Presence);
            bool fallingBack = command.disengagingSince.HasValue;
            bool pressed = friendly < opposing * (fallingBack ? 1 : .85);
            if (loss < .15 || !depleted || !pressed || command.openingAssessments >= 2)
            {
                if (fallingBack) anchor.AddStringLog("Fleet resuming battle manoeuvres.");
                command.disengagingSince = null;
                command.adverseAssessments = 0;
                return;
            }
            if (!fallingBack)
            {
                if (++command.adverseAssessments >= 2)
                {
                    command.disengagingSince = now;
                    anchor.AddStringLog("Fleet temporarily opening the range.");
                }
                return;
            }
            // Give an emerging enemy turn a second observation before committing.
            if ((now - command.disengagingSince.Value).TotalMinutes < 6 || command.openingAssessments == 1) return;
        }

        command.disengagingSince = null;
        command.withdrawing = true;
        command.lines.Clear();
        command.exitCourse = side.fleetWithdrawalPoint != null ? Bearing(anchor.position, side.fleetWithdrawalPoint)
            : MeasureUtils.NormalizeAngle((command.threatBearing >= 0 ? command.threatBearing : anchor.headingDeg) + 180);
        command.exit = side.fleetWithdrawalPoint?.Clone() ?? Ahead(anchor.position, command.exitCourse, 60000);
        anchor.AddStringLog("Fleet ordered to withdraw.");
    }

    static DepartureReason? CheckCasualty(ShipLog s, double speed, DateTime now, bool inColumn)
    {
        double damage = Damage(s);
        if (damage >= .68 || s.subStates.Any(m => m is SevereFloodingState or UncontrolledFlooding or
            ShipboardFireState { severity: >= 80 })) return DepartureReason.EmergencyWithdrawal;
        double guns = GunFraction(s);
        bool slow = s.GetMaxSpeedKnots() <= speed - 3;
        if (damage >= .50 || damage >= .35 && (slow || guns <= .5 ||
            s.GetSubStates<IDynamicModifier>().Any(m => m.IsCourseChangeBlocked() || m is RudderDamaged)) ||
            (guns == 0 && damage >= .1)) return DepartureReason.Disengaging;
        if (!inColumn || !slow) s.unableToKeepStationSince = default;
        else if (s.unableToKeepStationSince == default) s.unableToKeepStationSince = now;
        else if ((now - s.unableToKeepStationSince).TotalSeconds >= 120) return DepartureReason.Straggling;
        return null;
    }

    void ReleaseCasualties(List<ShipLog> ships, List<ShipLog> contacts, ShipGroup side, DateTime now)
    {
        var detached = new HashSet<ShipLog>();
        foreach (var formation in ships.GroupBy(s => s.GetControlRoot()))
        {
            var lead = formation.Key;
            if (!Gunship(lead) || lead.torpedoManeuver != null || lead.CanLeadTorpedoDivision(formation)) continue;
            var members = formation.Where(s => Gunship(s) && s.CanBeScreened()).ToList();
            if (members.Count == 0 || formation.Any(s => !UnderFleetOrders(s))) continue;
            var command = side.fleetCommand;
            var line = command.lines.Find(l => l.leaderIds.Contains(lead.objectId));
            var speed = line?.plannedSpeed ?? PlannedSpeed(members);
            foreach (var s in members)
            {
                var reason = CheckCasualty(s, speed, now, members.Count > 1 || line != null);
                if (reason == null) continue;
                if (s.lineDeparture is { } existing)
                {
                    // Escalation must never restart the clearing turn or detach
                    // an already independent casualty a second time.
                    if (existing.reason < reason.Value)
                    {
                        existing.reason = reason.Value;
                        s.AddStringLog(reason == DepartureReason.EmergencyWithdrawal
                            ? "Damage worsened. Emergency withdrawal." : "Too damaged to rejoin the division.");
                    }
                    continue;
                }
                var enemy = Nearest(s, contacts);
                var threat = enemy != null ? Bearing(s.position, enemy.position) :
                    command is { threatBearing: >= 0 } ? command.threatBearing : s.headingDeg;
                double hand = MeasureUtils.NormalizeAngle(threat - s.headingDeg) < 180 ? -1 : 1;
                s.lineDeparture = new LineDeparture
                {
                    reason = reason.Value, leftAt = now,
                    divisionShipId = members.FirstOrDefault(other => other != s)?.objectId,
                    clearCourse = MeasureUtils.NormalizeAngle(s.headingDeg + hand * 65),
                    withdrawalCourse = side.fleetWithdrawalPoint != null ? Bearing(s.position, side.fleetWithdrawalPoint) :
                        MeasureUtils.NormalizeAngle(threat + 180)
                };
                s.unableToKeepStationSince = default;
                detached.Add(s);
                s.AddStringLog(reason == DepartureReason.Straggling ? "Unable to keep station. Falling astern." :
                    "Leaving the battle line due to damage.");
            }
        }
        if (detached.Count > 0) ReleaseFormationMembers(detached);
    }

    void SteerDeparture(ShipLog ship, FleetCommand command, List<ShipLog> ships, DateTime now, HashSet<ShipLog> assigned)
    {
        var order = ship.lineDeparture;
        var speed = ship.GetMaxSpeedKnots();
        if ((now - order.leftAt).TotalSeconds < 120)
        {
            OrderHelm(ship, order.clearCourse, speed, assigned);
            return;
        }
        if (command.withdrawing)
        {
            OrderHelm(ship, command.exitCourse, speed, assigned);
            return;
        }
        if (order.reason == DepartureReason.Straggling)
        {
            var leader = EntityManager.Instance.GetOnMapShipLog(order.divisionShipId)?.GetControlRoot();
            if (leader == null || leader.lineDeparture != null || !UnderFleetOrders(leader))
                leader = ships.FirstOrDefault(s => s.parentObjectId == ship.parentObjectId && s.lineDeparture == null &&
                    Gunship(s) && s.CanBeScreened() && UnderFleetOrders(s))?.GetControlRoot();
            if (leader != null && leader != ship && leader.CanBeScreened() && UnderFleetOrders(leader))
            {
                var division = ships.Where(s => s.GetControlRoot() == leader && Gunship(s)).ToList();
                var tail = division.OrderByDescending(s => s.GetControlPredecessorsOnMap().Count).First();
                var goal = Ahead(tail.position, tail.headingDeg + 180, 700);
                if (speed >= PlannedSpeed(division) && MeasureUtils.ApproximateDistanceYards(ship.position, goal) < 900 &&
                    Vec.Dot(Offset(tail.position, ship.position), Axis(tail.headingDeg)) < -300 &&
                    ship.CheckGiveControlTo(tail) == ShipLog.CheckGiveControlToResult.Ok)
                {
                    ship.lineDeparture = null;
                    ship.controlMode = ControlMode.FollowTarget;
                    ship.followedTargetObjectId = tail.objectId;
                    ship.AddStringLog("Rejoined the division.");
                    return;
                }
                OrderHelm(ship, Bearing(ship.position, goal), speed, assigned);
                return;
            }
        }
        OrderHelm(ship, order.withdrawalCourse, speed, assigned);
    }

    // Fleet orders own the helm only. The ordinary target solver still selects
    // defensive fire. Recheck station keeping between the slower gunnery decisions.
    HashSet<ShipLog> UpdateFleetOrders(bool planning, DateTime now, out Action guardHelms)
    {
        guardHelms = null;
        if (!planning && now < nextStationCheck) return null;
        if (nextStationCheck == default) CaptureFleetStrength();
        nextStationCheck = now.AddSeconds(15);
        var assigned = new HashSet<ShipLog>();
        foreach (var (ships, others) in GetOpposeSidePairs())
        {
            if (FindRoot(ships[0]) is not ShipGroup side || side.fleetCommand == null) continue;
            var command = side.fleetCommand;
            var contacts = others.Where(s => s.operationalState == ShipOperationalState.Operational &&
                SideHasContact(side.objectId, s)).ToList();
            var gunships = ships.Where(Gunship).ToList();
            foreach (var s in gunships)
                if (!UnderFleetOrders(s) || !s.IsManeuverLeader() && s.lineDeparture != null)
                {
                    s.lineDeparture = null;
                    s.unableToKeepStationSince = default;
                }

            ReleaseCasualties(ships, contacts, side, now);
            if (planning) AssessFleet(side, command.cruiserForce ? gunships : gunships.Where(Capital).ToList(), contacts, now);
            foreach (var ship in gunships)
                if (ship.lineDeparture != null && ship.operationalState == ShipOperationalState.Operational &&
                    UnderFleetOrders(ship) && ship.IsManeuverLeader())
                    SteerDeparture(ship, command, ships, now, assigned);

            var divisions = ships.GroupBy(s => s.GetControlRoot())
                .Where(g => g.Key.CanBeScreened() && g.Key.lineDeparture == null && UnderFleetOrders(g.Key))
                .ToDictionary(g => g.Key.objectId, g => g.ToList());
            foreach (var ship in gunships)
            {
                if (command.withdrawing || !divisions.TryGetValue(ship.objectId, out var members) ||
                    ship.torpedoManeuver != null || !members.All(UnderFleetOrders))
                {
                    ship.avoidance = null;
                    ship.ClearCruiserOrder();
                }
            }
            if (command.withdrawing)
                WithdrawFleet(command, divisions, assigned);
            else
            {
                var core = command.cruiserForce ? CruiserCore(divisions) : null;
                if (core != null)
                    foreach (var leader in core) leader.ClearCruiserOrder();
                CoordinateLines(command, divisions, contacts, now, planning, assigned, core);
                guardHelms += () => GuardDivisions(command, divisions, contacts, now, assigned, planning, core);
                if (planning)
                    PlanCruisers(divisions, ships, contacts, command, now, core);
            }
        }
        return assigned;
    }

    static void WithdrawFleet(FleetCommand command, Dictionary<string, List<ShipLog>> divisions, HashSet<ShipLog> assigned)
    {
        var anchor = divisions.Keys.Select(Lead).FirstOrDefault(Gunship);
        if (!command.passedExit && anchor != null)
        {
            var course = Bearing(anchor.position, command.exit);
            if (MeasureUtils.ApproximateDistanceYards(anchor.position, command.exit) < 1000 ||
                MeasureUtils.GetPositiveAngleDifference(course, command.exitCourse) > 90)
                command.passedExit = true;
            else
                command.exitCourse = MeasureUtils.MoveAngleTowards(command.exitCourse, course, 5);
        }
        foreach (var (id, members) in divisions)
        {
            var lead = Lead(id);
            lead.torpedoManeuver = null;
            lead.ClearScreen();
            // Parallel tracks keep neighbouring divisions from converging on a single point.
            OrderHelm(lead, command.exitCourse, members.Min(s => s.GetMaxSpeedKnots()) - 1, assigned);
        }
    }
}
