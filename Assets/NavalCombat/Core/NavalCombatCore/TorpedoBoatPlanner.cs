using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using Record = NavalCombatCore.LowLevelCoursePlanner.ExtrapolatedRecord;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

public enum TorpedoManeuver { Screen, PrepareAttack, TorpedoAttack, BreakAway, Regroup }

// Orders belong to the formation leader. Saving mid-run must not reset a
// withdrawal, even if the tubes have already reloaded by the next decision.
public sealed class TorpedoManeuverState
{
    public TorpedoManeuver mode;
    public string targetId;
    public DateTime since;
    public DateTime retryAt;
    public int committedShips;
    // Keep the last observed bearing for a withdrawal that runs out of contact.
    public double threatBearingDeg = -1;
    [XmlIgnore] internal DateTime plannedAt;
    [XmlIgnore] internal double speedLimit;
    [XmlIgnore] public double attackScore, expectedDamageFraction;

    internal void Set(TorpedoManeuver next, DateTime now, string target = null)
    {
        if (mode != next || targetId != target) since = now;
        mode = next;
        targetId = target;
    }

    internal void BreakAway(DateTime now)
    {
        Set(TorpedoManeuver.BreakAway, now);
        retryAt = now.AddMinutes(8);
    }
}

// One planner per side and maneuver tick. Only independent destroyer /
// torpedo-boat formations receive orders. Followers keep their formation.
internal sealed class TorpedoBoatPlanner
{
    const double StationDepthYards = 2000;
    const double SupportRangeYards = 10000;
    readonly List<ShipLog> enemies;
    readonly FirepowerProjection projection = new();
    readonly Dictionary<ShipLog, FirepowerProjection.Ship> snapshots = new();
    readonly Dictionary<string, int> attacks = new();
    readonly double horizon;
    static double YardsPerSecond(double knots) => knots * MeasureUtils.navalMileToYard / 3600;
    static Vec Direction(double degrees)
    {
        double rad = degrees * Math.PI / 180;
        return new Vec(Math.Sin(rad), Math.Cos(rad));
    }
    static double Bearing(Vec v) => MeasureUtils.NormalizeAngle(Math.Atan2(v.X, v.Y) * 180 / Math.PI);
    static Vec Velocity(ShipLog ship) => Direction(ship.headingDeg) * YardsPerSecond(ship.speedKnots);
    static Vec Offset(ShipLog from, ShipLog to)
    {
        var (km, bearing) = MeasureStats.Approximation.CalculateDistanceKmAndBearingDeg(from, to);
        return Direction(bearing) * (km * 1000 * MeasureUtils.meterToYard);
    }
    static bool Active(ShipLog ship) => ship.mapState == MapState.Deployed &&
        ship.operationalState == ShipOperationalState.Operational;

    internal TorpedoBoatPlanner(List<Record> enemyRecords, IEnumerable<Record> leaders, double seconds)
    {
        enemies = enemyRecords.Select(r => r.original).OfType<ShipLog>().Where(Active).ToList();
        foreach (var leader in leaders)
            if (leader.original is ShipLog ship && ship.torpedoManeuver is
                { mode: TorpedoManeuver.TorpedoAttack, targetId: string id })
                attacks[id] = attacks.GetValueOrDefault(id) + 1;
        horizon = Math.Clamp(seconds, 120, 600);
    }

    FirepowerProjection.Ship Capture(ShipLog ship)
    {
        if (!snapshots.TryGetValue(ship, out var snapshot))
            snapshots[ship] = snapshot = projection.Capture(ship, ship.GetBatteries().ToList());
        return snapshot;
    }

    static ShipLog FindSupport(ShipLog lead)
    {
        if (((IShipGroupMember)lead).GetRootParent() is not ShipGroup side) return null;
        // A cruiser scouting ahead of the line should not pull the screen through it.
        ShipLog line = null, nearest = null;
        double lineDistance = SupportRangeYards, nearestDistance = double.PositiveInfinity;
        foreach (var ship in side.Walk<ShipLog>())
        {
            if (!Active(ship)) continue;
            bool capital = ship.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser;
            if (!capital && ship.shipClass.type is not (ShipType.ArmoredCruiser or ShipType.LightCruiser)) continue;
            double distance = MeasureStats.Approximation.HaversineDistanceYards(lead, ship);
            if (capital && distance < lineDistance) (line, lineDistance) = (ship, distance);
            if (distance < nearestDistance) (nearest, nearestDistance) = (ship, distance);
        }
        return line ?? nearest;
    }

    // Crossing the tactical boundary or losing contact must not turn an
    // aborted attack straight back into an operational pursuit.
    internal static bool RegroupOutsideCombat(ShipLog lead, DateTime now)
    {
        var state = lead.torpedoManeuver;
        if (state.mode == TorpedoManeuver.TorpedoAttack) state.BreakAway(now);
        if (now >= state.retryAt)
        {
            state.Set(TorpedoManeuver.Screen, now);
            return false;
        }
        state.Set(TorpedoManeuver.Regroup, now);
        var support = FindSupport(lead);
        if (support != null)
        {
            var anchor = Offset(lead, support) + Velocity(support) * 120;
            lead.desiredHeadingDeg = Bearing(Station(anchor, state));
        }
        return true;
    }

    readonly record struct Contact(ShipLog ship, Vec position, Vec velocity, double distance);
    readonly record struct Approach(ShipLog boat, Contact target, double course, double seconds, double quality);

    // Use only the side's contacts. Sum bearings with inverse-range weighting,
    // so a remote squadron has less influence than the local battle line.
    static Vec ThreatDirection(List<Contact> contacts, Vec supportPosition)
    {
        Vec line = default, other = default;
        foreach (var contact in contacts)
        {
            if (contact.ship.IsTorpedoCraft() || !contact.ship.shipClass.IsCombatShip()) continue;
            var offset = contact.position - supportPosition;
            var weighted = offset * (1 / Math.Max(1000 * 1000, offset.LengthSquared()));
            if (contact.ship.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser or ShipType.ArmoredCruiser)
                line += weighted;
            else
                other += weighted;
        }
        if (line.LengthSquared() > 1e-16) return Vec.Normalize(line);
        if (other.LengthSquared() > 1e-16) return Vec.Normalize(other);
        return Vec.Normalize(contacts[0].position - supportPosition);
    }

    static Vec Station(Vec anchor, TorpedoManeuverState state)
    {
        if (state.threatBearingDeg < 0) return anchor;
        var threat = Direction(state.threatBearingDeg);
        var lateral = new Vec(threat.Y, -threat.X);
        return anchor - threat * StationDepthYards
            + lateral * Math.Clamp(Vec.Dot(-anchor, lateral), -2000, 2000);
    }

    // A provisional approach can move along the line toward its launch point.
    // Keep a boat in cover until the attack is committed. Boats already out on
    // the engaged side and detached formations can still approach normally.
    static Vec StageApproach(Vec goal, ShipLog support, Vec position, Vec anchor, TorpedoManeuverState state)
    {
        if (support == null || position.LengthSquared() >= SupportRangeYards * SupportRangeYards ||
            support.shipClass.type is not (ShipType.Battleship or ShipType.Battlecruiser or ShipType.ArmoredCruiser))
            return goal;
        var threat = Direction(state.threatBearingDeg);
        if (Vec.Dot(position, threat) < 0) return goal;
        double forward = Vec.Dot(goal - anchor, threat);
        return goal - threat * Math.Max(0, forward + 1000);
    }

    // Intercept a run against the protected ship even if another contact is
    // closer to the screen. Do not chase a passing boat away from the line.
    static Contact? IncomingBoat(List<Contact> contacts, Vec supportPosition, Vec supportVelocity)
    {
        Contact? incoming = null;
        double closest = 5000 * 5000;
        foreach (var contact in contacts)
        {
            if (!contact.ship.IsTorpedoCraft()) continue;
            var offset = contact.position - supportPosition;
            double distance = offset.LengthSquared();
            if (distance >= closest) continue;
            if (distance > 2200 * 2200 && Vec.Dot(offset, contact.velocity - supportVelocity) >= 0) continue;
            incoming = contact;
            closest = distance;
        }
        return incoming;
    }

    // Predict a firing position rather than aiming for the enemy's hull.
    // The final solution, visual contact and friendly-fire check still belong
    // to TorpedoFireEvaluation when the mount actually fires.
    static Approach? FindApproach(ShipLog boat, Vec origin, Contact target, double speed, double horizon)
    {
        var sector = boat.torpedoSectorStatus;
        var limit = boat.doctrine.GetMaximumFiringDistanceYardsForTorpedo();
        var remaining = sector.GetAmmunitionMagazinePlusLoaded();
        var p = target.position - origin;
        var distance = Math.Sqrt(p.LengthSquared());
        var v = target.velocity;
        double intercept = InterceptionPointSolver.SolveArrivalSeconds((p.X, p.Y), (v.X, v.Y), speed);
        if (intercept <= 0 || distance < 1) return null;
        double course = Bearing(p + v * intercept);
        Approach? best = null;
        foreach (var setting in boat.shipClass.torpedoSector.torpedoSettings)
        {
            if (setting.speedKnots <= 0 || setting.rangeYards <= 0) continue;
            double reach = limit.isSpecified ? Math.Min(limit.value, setting.rangeYards) : setting.rangeYards;
            if (reach <= 0) continue;
            // A reserve shot needs a shorter transit. Try a closer release if
            // the target is moving away or the longer shot misses the threshold.
            for (double fraction = 0.6; fraction >= 0.14; fraction *= 0.5)
            {
                double ratio = Math.Min(1, reach * fraction / distance);
                double seconds = intercept * (1 - ratio);
                if (seconds > horizon * 2) break;
                var offset = p * ratio;
                double knots = setting.speedKnots;
                double flight = InterceptionPointSolver.SolveArrivalSeconds((offset.X, offset.Y), (v.X, v.Y), YardsPerSecond(knots));
                if (flight <= 0) continue;
                double quality = TorpedoFirePolicy.Score(flight * YardsPerSecond(knots), setting.rangeYards, knots);
                if (!TorpedoFirePolicy.ShouldFire(quality, remaining)) continue;
                double azimuth = Bearing(offset + v * flight);
                double turn = 360;
                foreach (var tube in sector.mountStatus)
                    if (tube.IsOperational() && tube.currentLoad > 0 && tube.MountRecord != null)
                        turn = Math.Min(turn, tube.MountRecord.AngleDifferenceFromArc(MeasureUtils.NormalizeAngle(azimuth - course)));
                if (turn > 120) continue;
                double heading = course;
                if (turn > 0 && seconds < 120)
                {
                    double right = MeasureUtils.NormalizeAngle(course + turn + 1);
                    heading = sector.mountStatus.Any(m => m.currentLoad > 0 && m.IsOperational() &&
                        m.MountRecord?.IsInArc(MeasureUtils.NormalizeAngle(azimuth - right)) == true)
                        ? right : MeasureUtils.NormalizeAngle(course - turn - 1);
                }
                quality *= 1 - turn / 360;
                if (best == null || quality > best.Value.quality) best = new Approach(boat, target, heading, seconds, quality);
                break;
            }
        }
        return best;
    }

    // Integrate projected gunnery along the approach. FirepowerProjection
    // returns hundredths of a damage point per 120 seconds. Use one exposed
    // craft as a representative target and the formation's remaining DP.
    double Exposure(ShipLog lead, List<Contact> contacts, Approach run, double speed,
        double durability, double visibility)
    {
        double duration = Math.Clamp(run.seconds, 30, horizon);
        var course = Direction(run.course) * speed;
        var victim = Capture(run.boat);
        var origin = run.boat == lead ? default : Offset(lead, run.boat);
        double loss = 0;
        foreach (var enemy in contacts)
        {
            if (enemy.distance > 16000 || enemy.ship.IsSurpriseRestricted()) continue;
            var source = Capture(enemy.ship);
            double power = 0;
            for (int i = 1; i <= 3; i++)
            {
                Vec relative = enemy.position - origin + (enemy.velocity - course) * (duration * i / 3);
                double yards = Math.Sqrt(relative.LengthSquared());
                if (yards > source.assignmentRange) continue;
                double bearing = Bearing(relative);
                var aspect = MeasureStats.GetXPresentAspectFromY(MeasureUtils.NormalizeAngle(bearing - run.course));
                double gunBearing = MeasureUtils.NormalizeAngle(bearing + 180 - enemy.ship.headingDeg);
                foreach (var weapon in source.batteries)
                    if (weapon is not TorpedoBattery)
                        power += projection.Score(source, weapon, victim, yards, gunBearing, aspect, out _);
            }
            if (power <= 0) continue;
            // A ship already duelling the battle line has less fire to divert.
            if (enemy.ship.batteryStatus.Any(b => b.mountStatus.Any(m => m.GetFiringTarget() is ShipLog t && !t.IsTorpedoCraft())))
                power *= 0.5;
            loss += power * duration / (3 * 120 * 100);
        }
        return loss * visibility / Math.Max(1, durability);
    }

    internal void Plan(ShipLog lead, List<Record> formation)
    {
        var now = NavalGameState.Instance.scenarioState.dateTime;
        var state = lead.torpedoManeuver ??= new();
        state.plannedAt = now;
        state.speedLimit = double.PositiveInfinity;
        state.attackScore = state.expectedDamageFraction = 0;
        var group = formation.Select(r => (ShipLog)r.original).Where(Active).ToList();
        if (group.Count == 0) return;
        double speed = YardsPerSecond(Math.Max(0, group.Min(s => s.GetMaxSpeedKnots()) - 2));
        var support = FindSupport(lead);
        var contacts = new List<Contact>(enemies.Count);
        foreach (var enemy in enemies)
        {
            var relative = Offset(lead, enemy);
            contacts.Add(new Contact(enemy, relative, Velocity(enemy), Math.Sqrt(relative.LengthSquared())));
        }
        contacts.Sort((a, b) => a.distance.CompareTo(b.distance));
        var supportPosition = support == null ? default : Offset(lead, support);
        if (contacts.Count > 0)
            state.threatBearingDeg = Bearing(ThreatDirection(contacts, supportPosition));
        bool attacking = state.mode == TorpedoManeuver.TorpedoAttack;
        if (attacking && state.targetId != null) attacks[state.targetId]--;
        double durability = group.Sum(s => Math.Max(0, s.shipClass.damagePoint - s.damagePoint));
        double strength = durability / Math.Max(1, group.Sum(s => s.shipClass.damagePoint));
        var ready = group.Where(s => s.torpedoSectorStatus.CanLaunch() && !s.IsSurpriseRestricted() &&
            s.torpedoSectorStatus.mountStatus.Any(t => t.IsOperational() && t.currentLoad > 0 && t.MountRecord != null))
            .Select(s => (boat: s, origin: s == lead ? default : Offset(lead, s))).ToList();
        Approach? run = null;
        if (now >= state.retryAt && ready.Count > 0 && speed > 0 && strength >= 0.6)
        {
            var scenario = NavalGameState.Instance.scenarioState;
            var light = scenario.GetSunPosition(lead.position).GetDayNightLevel();
            bool night = light == DayNightLevel.Night;
            bool haze = scenario.visibility <= VisibilityDescription.Haze;
            double visibility = (night ? 0.3 : light == DayNightLevel.Twilight ? 0.65 : 1) * (haze ? 0.6 : 1);
            // Rank feasible launches first. Only the best run needs the costly
            // incoming fire calculation. Never select an unobserved target.
            double best = double.NegativeInfinity;
            foreach (var target in contacts)
            {
                if (target.distance > 12000) break;
                if (target.ship.IsLandBattery() || (attacking && target.ship.objectId != state.targetId)) continue;
                foreach (var (boat, origin) in ready)
                {
                    if (!NavalGameState.Instance.CanSee(boat, target.ship)) continue;
                    var option = FindApproach(boat, origin, target, speed, horizon);
                    if (option == null) continue;
                    double priority = option.Value.quality - option.Value.seconds / (2 * horizon)
                        + (target.ship.IsTorpedoCraft() ? -0.5 : 0)
                        + (target.ship.objectId == state.targetId ? 0.2 : 0);
                    if (priority <= best) continue;
                    run = option;
                    best = priority;
                }
            }

            if (run is Approach attack)
            {
                var target = attack.target;
                bool isolated = true, screened = false;
                foreach (var escort in contacts)
                {
                    if (escort.ship == target.ship || !escort.ship.shipClass.IsCombatShip()) continue;
                    if ((escort.position - target.position).LengthSquared() > 3500 * 3500) continue;
                    isolated = false;
                    if (escort.ship.IsTorpedoCraft() && escort.distance < target.distance) screened = true;
                }
                bool busy = target.ship.GetFiringToTargets().Any(t => !t.IsTorpedoCraft());
                bool supported = support != null && supportPosition.LengthSquared() < SupportRangeYards * SupportRangeYards;
                bool vulnerable = target.ship.speedKnots < 6 || target.ship.damagePoint > target.ship.shipClass.damagePoint * 0.5;
                double risk = Exposure(lead, contacts, attack, speed, durability, visibility);
                state.expectedDamageFraction = risk;
                // Existing runs keep their orders. A fresh formation weighs
                // the diminishing benefit of following others into daylight.
                int committed = attacks.GetValueOrDefault(target.ship.objectId);
                double crowding = attacking ? 0 : Math.Min(40, committed * (night ? 8 : 20));
                state.attackScore = 20 + (night ? 35 : light == DayNightLevel.Twilight ? 15 : 0)
                    + (haze ? 20 : 0) + (isolated ? 20 : 0) + (busy ? 20 : 0)
                    + (vulnerable ? 20 : 0) + (speed > YardsPerSecond(target.ship.speedKnots + 5) ? 10 : 0)
                    + 20 * attack.quality - (screened ? 25 : 0) - (supported ? 0 : 15)
                    - (strength < 0.8 ? 25 : 0) - Math.Min(60, risk * 120) - crowding;

                // Hysteresis avoids reversing the order every two minutes.
                if (attack.seconds <= horizon && risk < 0.4 && state.attackScore >= (attacking ? 45 : 70)
                    && (!attacking || (group.Count * 3 > state.committedShips * 2 && (now - state.since).TotalMinutes < 10)))
                {
                    if (!attacking) state.committedShips = group.Count;
                    state.Set(TorpedoManeuver.TorpedoAttack, now, target.ship.objectId);
                    attacks[target.ship.objectId] = committed + 1;
                    lead.desiredHeadingDeg = attack.course;
                    return;
                }
            }
        }

        if (attacking) state.BreakAway(now);
        if (now < state.retryAt)
        {
            if (state.mode == TorpedoManeuver.BreakAway && (now - state.since).TotalMinutes >= 2
                && (contacts.Count == 0 || contacts[0].distance > 3500))
                state.Set(TorpedoManeuver.Regroup, now);
        }
        else if (run.HasValue && state.attackScore >= 40 && state.expectedDamageFraction < 0.4)
            state.Set(TorpedoManeuver.PrepareAttack, now, run.Value.target.ship.objectId);
        else
            state.Set(TorpedoManeuver.Screen, now);

        Screen(lead, support, supportPosition, contacts, state, run, speed);
    }

    // Keep the screen on the disengaged side unless intercepting or attacking.
    static void Screen(ShipLog lead, ShipLog support, Vec supportPosition, List<Contact> contacts, TorpedoManeuverState state,
        Approach? run, double speed)
    {
        if (contacts.Count == 0) return;
        bool leaving = state.mode == TorpedoManeuver.BreakAway;
        bool preparing = state.mode == TorpedoManeuver.PrepareAttack;
        var supportVelocity = support == null ? default : Velocity(support);
        var anchor = supportPosition + supportVelocity * 120;
        var nearest = contacts[0];
        Vec goal;
        if (leaving)
            goal = -Vec.Normalize(nearest.position) * 5000;
        else if (preparing && run.HasValue)
            goal = StageApproach(Direction(run.Value.course) * 4000, support, supportPosition, anchor, state);
        else if (state.mode == TorpedoManeuver.Screen &&
            IncomingBoat(contacts, supportPosition, supportVelocity) is Contact incoming)
            goal = incoming.position + incoming.velocity * 120 - Vec.Normalize(incoming.position) * 2200;
        else if (support == null)
            goal = nearest.position - Vec.Normalize(nearest.position) * 5500;
        else
            goal = Station(anchor, state);
        // Compare the next decision interval, including the closest point
        // along it. A formation cannot jump across a danger zone in one tick.
        double best = double.PositiveInfinity;
        double course = lead.headingDeg;
        double goalScale = Math.Max(1000, Math.Sqrt(goal.LengthSquared()));
        for (double angle = 0; angle < 360; angle += CoreParameter.Instance.angleStepDeg)
        {
            var travel = Direction(angle) * speed * 120;
            double cost = (travel - goal).LengthSquared() / goalScale;
            cost += 3 * MeasureUtils.GetPositiveAngleDifference(lead.headingDeg, angle);
            double danger = 0;
            foreach (var enemy in contacts)
            {
                if (enemy.distance > 12000) break;
                if (!enemy.ship.shipClass.IsCombatShip()) continue;
                var delta = enemy.velocity * 120 - travel;
                double closest = Math.Clamp(-Vec.Dot(enemy.position, delta) / Math.Max(1, delta.LengthSquared()), 0, 1);
                double approach = Math.Sqrt((enemy.position + delta * closest).LengthSquared());
                double end = Math.Sqrt((enemy.position + delta).LengthSquared());
                double keepOut = enemy.ship.IsTorpedoCraft() ? 1800 : preparing ? 4000 : 6000;
                double shortfall = keepOut - (approach + end) * 0.5;
                danger = Math.Max(danger, shortfall);
            }
            cost += 5 * danger;
            if (cost < best) { best = cost; course = angle; }
        }
        lead.desiredHeadingDeg = course;
        if (!preparing && !leaving && nearest.distance > 6000 && goal.LengthSquared() < 1500 * 1500)
            state.speedLimit = Math.Max(8, support?.speedKnots ?? 8);
    }
}
