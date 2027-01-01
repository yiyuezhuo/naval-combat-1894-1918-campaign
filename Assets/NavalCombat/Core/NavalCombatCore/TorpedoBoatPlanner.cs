using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using Record = NavalCombatCore.LowLevelCoursePlanner.ExtrapolatedRecord;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

public enum TorpedoManeuverOrder { Automatic, Screen, PrepareAttack, TorpedoAttack, BreakAway, Regroup, Withdraw }
public enum TorpedoManeuver { Screen, PrepareAttack, TorpedoAttack, BreakAway, Regroup, Search, Withdraw, Rally }

// Orders belong to the formation leader. Saving mid-run must not reset a
// withdrawal, even if the tubes have already reloaded by the next decision.
public sealed partial class TorpedoManeuverState
{
    // A standing order survives a single sortie, including its withdrawal.
    public TorpedoManeuverOrder order;
    public TorpedoManeuverOrder standingOrder;
    public bool playerDirected;
    public string orderedTargetId;
    public string standingTargetId;
    public string sortieLeaderId;
    [XmlIgnore] public List<TorpedoAttackWave> waves;
    // XmlSerializer initializes missing List fields on older saves. An absent
    // wave plan must stay absent for single-division orders.
    [XmlArray("waves")]
    public TorpedoAttackWave[] SavedWaves
    {
        get => waves?.ToArray();
        set => waves = value is { Length: > 0 } ? value.ToList() : null;
    }
    public DateTime nextWaveAt;
    public LatLon rallyPoint;

    public TorpedoAttackWave WaveFor(string id)
    {
        if (waves != null)
            foreach (var wave in waves)
                if (wave.shipIds.Contains(id)) return wave;
        return null;
    }

    [XmlIgnore] public bool HasDetachedWaves => waves != null && waves.Any(w => w.departed && !w.recovered);
    internal const double SalvoSeconds = 45;
    const int RunSeconds = 600;
    const int ExtraClosingSeconds = 180;

    internal void CheckTurnBy(DateTime when)
    {
        if (nextTurnCheck == default || when < nextTurnCheck) nextTurnCheck = when;
    }

    internal bool WithinRunTime(DateTime now, double secondsToRelease)
    {
        // A late first shot still gets its normal salvo window. Before that
        // shot, allow a short, low-risk finish without resetting the run clock.
        if (salvoUntil != default) return now < salvoUntil;
        double elapsed = (now - since).TotalSeconds;
        return elapsed < RunSeconds || (elapsed < RunSeconds + ExtraClosingSeconds &&
            expectedDamageFraction < .2 && attackScore >= AttackStartScore && secondsToRelease <= 120);
    }

    internal void PlanRunCheck(DateTime now)
    {
        nextTurnCheck = default;
        if (order != TorpedoManeuverOrder.Automatic || salvoUntil != default) return;
        var deadline = since.AddSeconds(RunSeconds);
        CheckTurnBy(now < deadline ? deadline : deadline.AddSeconds(ExtraClosingSeconds));
    }

    public DateTime salvoUntil;
    // Persist the temporary helm independently of the permanent control tree.
    public bool formationHelm;
    public DateTime rejoinUntil;
    public List<string> turningOut = new();
    public DateTime nextTurnCheck;

    internal bool OwnsHelm(string id) => waves != null
        ? sortieLeaderId != null && WaveFor(id) != null
        : formationHelm || mode == TorpedoManeuver.TorpedoAttack;

    internal void SetFormationHelm(bool active, DateTime now)
    {
        if (active) rejoinUntil = default;
        else if (formationHelm) rejoinUntil = now.AddSeconds(120);
        formationHelm = active;
    }

    // A save can fall between a launch and the next movement pulse.
    public bool needsPlan;
    public TorpedoManeuver mode;
    public string targetId;
    public List<TorpedoBoatAim> boatAims = new();

    public string DirectedTorpedoTargetFor(string boatId)
    {
        if (mode != TorpedoManeuver.TorpedoAttack) return null;
        if (orderedTargetId != null) return orderedTargetId;
        foreach (var aim in boatAims)
            if (aim.boatId == boatId) return aim.targetId;
        return targetId;
    }
    public DateTime since;
    public DateTime retryAt;
    public int committedShips;
    // Keep the last observed bearing for a withdrawal that runs out of contact.
    public double threatBearingDeg = -1;
    [XmlIgnore] internal DateTime plannedAt;
    [XmlIgnore] internal double speedLimit;
    [XmlIgnore] public bool hasAttackScore;
    [XmlIgnore] public double attackScore, expectedDamageFraction;

    internal void Set(TorpedoManeuver next, DateTime now, string target = null)
    {
        if (mode != next || targetId != target)
        {
            since = now;
            turningOut.Clear();
            boatAims.Clear();
            nextTurnCheck = default;
        }
        mode = next;
        targetId = target;
    }

    public void Issue(TorpedoManeuverOrder requested, string target, DateTime now)
    {
        if (requested == TorpedoManeuverOrder.Withdraw)
        {
            playerDirected = true;
            order = requested;
            orderedTargetId = null;
            ResetExit();
            StartWithdrawal(now);
            return;
        }
        if (waves != null)
        {
            // A recall also cancels boats still queued for this sortie.
            if (!HasDetachedWaves || requested == TorpedoManeuverOrder.TorpedoAttack)
            {
                waves = null;
                rallyPoint = null;
                sortieLeaderId = null;
            }
            else
                foreach (var wave in waves)
                {
                    if (!wave.departed)
                    {
                        wave.recovered = true;
                        wave.orders.Set(TorpedoManeuver.Screen, now);
                    }
                    else if (!wave.recovered)
                        wave.orders.Issue(requested == TorpedoManeuverOrder.Regroup ? requested : TorpedoManeuverOrder.BreakAway, null, now);
                }
            nextWaveAt = default;
        }
        if (mode == TorpedoManeuver.Withdraw)
        {
            routeIndex = searchLeg = 0;
            lastContactPosition = sortieOrigin = null;
            retryAt = default;
        }
        playerDirected = true;
        if (requested is TorpedoManeuverOrder.Automatic or TorpedoManeuverOrder.Screen or TorpedoManeuverOrder.PrepareAttack)
        {
            standingOrder = requested;
            standingTargetId = target;
        }
        order = requested;
        orderedTargetId = target;
        salvoUntil = default;
        if (requested == TorpedoManeuverOrder.BreakAway)
            BreakAway(now);
        else if (requested == TorpedoManeuverOrder.Regroup)
        {
            Set(TorpedoManeuver.Regroup, now);
            if (retryAt < now.AddMinutes(2)) retryAt = now.AddMinutes(2);
        }
        else if (requested == TorpedoManeuverOrder.TorpedoAttack)
        {
            retryAt = default;
            Set(TorpedoManeuver.Screen, now);
        }
        else if (mode == TorpedoManeuver.TorpedoAttack)
            BreakAway(now);
        else if (sortieLeaderId == null)
            Set(TorpedoManeuver.Screen, now);
    }

    internal void RecordLaunch(DateTime now, string boatId)
    {
        if (mode != TorpedoManeuver.TorpedoAttack)
        {
            if (order == TorpedoManeuverOrder.Automatic &&
                mode is TorpedoManeuver.Screen or TorpedoManeuver.PrepareAttack) BreakAway(now);
            return;
        }
        if (committedShips <= 1) BreakAway(now);
        else if (!turningOut.Contains(boatId))
        {
            // One boat can turn out while the rest still have a firing opportunity.
            turningOut.Add(boatId);
            if (salvoUntil == default) salvoUntil = now.AddSeconds(SalvoSeconds);
            needsPlan = true;
        }
    }

    internal void Recover(DateTime now)
    {
        order = standingOrder;
        orderedTargetId = standingTargetId;
        Set(TorpedoManeuver.Screen, now);
    }

    internal void BreakAway(DateTime now)
    {
        needsPlan = true;
        salvoUntil = default;
        if (order == TorpedoManeuverOrder.TorpedoAttack)
        {
            order = TorpedoManeuverOrder.BreakAway;
            orderedTargetId = null;
        }
        Set(TorpedoManeuver.BreakAway, now);
        retryAt = now.AddMinutes(8);
    }
}

// One planner per side and maneuver tick. The permanent control root owns
// the order even when the destroyers are on a detached attack run.
internal sealed partial class TorpedoBoatPlanner
{
    const double StationDepthYards = 2000;
    const double SupportRangeYards = 10000;
    readonly List<ShipLog> enemies;
    readonly FirepowerProjection projection = new();
    readonly Dictionary<ShipLog, FirepowerProjection.Ship> snapshots = new();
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
        : this(enemyRecords.Select(r => r.original).OfType<ShipLog>(), leaders.Select(r => r.original).OfType<ShipLog>(), seconds) { }

    internal TorpedoBoatPlanner(IEnumerable<ShipLog> contacts, IEnumerable<ShipLog> leaders, double seconds)
    {
        enemies = contacts.Where(Active).ToList();
        CountCommitments(leaders);
        horizon = Math.Clamp(seconds, 120, 600);
    }

    FirepowerProjection.Ship Capture(ShipLog ship)
    {
        if (!snapshots.TryGetValue(ship, out var snapshot))
            snapshots[ship] = snapshot = projection.Capture(ship, ship.GetBatteries().ToList());
        return snapshot;
    }

    internal static ShipLog FindSupport(ShipLog lead)
    {
        // A raid may pass friendly heavy ships without acquiring an escort duty.
        if (lead.torpedoManeuver is { mission: TorpedoMission.IndependentAttack } or
            { independent: true, mode: TorpedoManeuver.Withdraw }) return null;
        // A human order stays pinned even when a nearer ship becomes available.
        // Formation adjustment normally handles loss of the protected ship first.
        if (lead.controlMode == ControlMode.ScreenTarget)
        {
            var assigned = lead.screenTarget;
            if (assigned != null && assigned.CanBeScreened() &&
                (assigned.lineDeparture == null || lead.automaticScreenGroupId == null) &&
                (lead.automaticScreenGroupId == null || lead.automaticScreenGroupId == lead.parentObjectId) &&
                NavalGameState.FindRoot(lead) == NavalGameState.FindRoot(assigned))
                return assigned;
            if (lead.automaticScreenGroupId == null) return null;
            lead.ClearScreen();
        }
        if (!lead.IsManeuverLeader() || !lead.CanBeScreened()) return null;

        // Prefer a ship in our own division, then our squadron, then the fleet.
        // Distance only breaks ties within a ship category at the same OOB level.
        ShipLog fallback = null;
        for (var group = ((IShipGroupMember)lead).GetParentGroup(); group != null;
             group = ((IShipGroupMember)group).GetParentGroup())
        {
            ShipLog best = null;
            int rank = int.MaxValue;
            double distance = double.PositiveInfinity;
            foreach (var ship in group.Walk<ShipLog>())
            {
                if (ship == lead || ship.lineDeparture != null || ship.IsTorpedoCraft() || !ship.CanBeScreened()) continue;
                int priority = ship.shipClass.type switch
                {
                    ShipType.Battleship or ShipType.Battlecruiser => 0,
                    ShipType.ArmoredCruiser => 1,
                    ShipType.LightCruiser => 2,
                    _ => 3
                };
                if (priority > rank) continue;
                var yards = MeasureStats.Approximation.HaversineDistanceYards(lead, ship);
                if (priority == rank && yards >= distance) continue;
                if (lead.CheckGiveControlTo(ship) != ShipLog.CheckGiveControlToResult.Ok) continue;
                (best, rank, distance) = (ship, priority, yards);
            }
            if (best == null) continue;
            // A flotilla leader may share an OOB group with other light cruisers
            // (e.g. Zhemchug and Izumrud). Seek the battle line before a peer.
            if (!lead.IsTorpedoCraft() && rank > 1)
            {
                fallback ??= best;
                continue;
            }
            lead.AssignScreen(best, automatic: true);
            return best;
        }
        if (fallback != null) lead.AssignScreen(fallback, automatic: true);
        return fallback;
    }

    // Crossing the tactical boundary or losing contact must not turn an
    // aborted attack straight back into an operational pursuit.
    internal static bool ScreenOutsideCombat(ShipLog lead, ShipLog support, ShipLog contact, DateTime now)
    {
        if (support == null && lead.torpedoManeuver == null) return false;
        var state = lead.torpedoManeuver ??= new();
        if (state.mode == TorpedoManeuver.TorpedoAttack) state.BreakAway(now);
        state.SetFormationHelm(false, now);
        bool regroup = now < state.retryAt;
        if (regroup) state.Set(TorpedoManeuver.Regroup, now);
        else state.Recover(now);
        state.needsPlan = false;
        if (support == null) return regroup;
        // Without a bearing from the last engagement, trail the protected ship.
        if (contact != null && (!contact.IsTorpedoCraft() || state.threatBearingDeg < 0))
            state.threatBearingDeg = Bearing(Offset(support, contact));
        var anchor = Offset(lead, support) + Velocity(support) * 120;
        var depth = lead.IsTorpedoCraft() ? StationDepthYards : 3000;
        var goal = state.threatBearingDeg < 0
            ? anchor - Direction(support.headingDeg) * depth : Station(anchor, state, depth);
        lead.desiredHeadingDeg = Bearing(goal);
        state.plannedAt = now;
        state.speedLimit = goal.LengthSquared() < 1500 * 1500 ? Math.Max(8, support.speedKnots) : double.PositiveInfinity;
        return true;
    }

    readonly record struct Contact(ShipLog ship, Vec position, Vec velocity, double distance);
    readonly record struct Approach(ShipLog boat, Contact target, double course, double seconds, double quality, double launchDistance);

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

    static Vec Station(Vec anchor, TorpedoManeuverState state, double depth = StationDepthYards)
    {
        if (state.threatBearingDeg < 0) return anchor;
        var threat = Direction(state.threatBearingDeg);
        var lateral = new Vec(threat.Y, -threat.X);
        return anchor - threat * depth
            + lateral * Math.Clamp(Vec.Dot(-anchor, lateral), -2000, 2000);
    }

    // A provisional approach can move along the line toward its launch point.
    // Keep a boat in cover until the attack is committed. Boats already out on
    // the engaged side and detached formations can still approach normally.
    static Vec StageApproach(Vec goal, ShipLog support, Vec position, Vec anchor, TorpedoManeuverState state)
    {
        if (support == null || position.LengthSquared() >= SupportRangeYards * SupportRangeYards ||
            support.shipClass.type is not (ShipType.Battleship or ShipType.Battlecruiser or ShipType.ArmoredCruiser or ShipType.LightCruiser))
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
                // Rank the straight approach here. Only simulate rudder and tube
                // bearings for the target actually assigned to each boat.
                quality *= 1 - turn / 360;
                if (best == null || quality > best.Value.quality) best = new Approach(boat, target, course, seconds, quality, distance * ratio);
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

    List<Contact> ContactsFrom(ShipLog origin)
    {
        var contacts = new List<Contact>(enemies.Count);
        foreach (var enemy in enemies)
        {
            var p = Offset(origin, enemy);
            contacts.Add(new Contact(enemy, p, Velocity(enemy), Math.Sqrt(p.LengthSquared())));
        }
        contacts.Sort((a, b) => a.distance.CompareTo(b.distance));
        return contacts;
    }

    internal void Plan(ShipLog controller, List<ShipLog> formation)
    {
        var now = NavalGameState.Instance.scenarioState.dateTime;
        var state = controller.torpedoManeuver ??= new();
        state.plannedAt = now;
        state.needsPlan = false;
        state.speedLimit = double.PositiveInfinity;
        state.hasAttackScore = false;
        state.attackScore = state.expectedDamageFraction = 0;
        var group = formation.Where(s => Active(s) && s.IsTorpedoCraft()).ToList();
        if (group.Count == 0)
        {
            state.SetFormationHelm(false, now);
            return;
        }
        PlanDivision(controller, group, state, now);
        if (state.NextAttackWaypoint != null && enemies.Count > 0)
            controller.desiredHeadingDeg = ClearTurn(controller, controller.desiredHeadingDeg, onRoute: true);
        UpdateFormationHelm(controller, group, state, now);
    }

    void PlanDivision(ShipLog controller, List<ShipLog> group, TorpedoManeuverState state, DateTime now)
    {
        bool cruiser = !controller.IsTorpedoCraft();
        var lead = cruiser ? group.FirstOrDefault(s => s.GetControlPredecessorOnMap() == controller) : controller;
        if (lead == null) return;
        if (cruiser && state.sortieLeaderId != null)
        {
            lead = group.FirstOrDefault(s => s.objectId == state.sortieLeaderId) ?? lead;
            state.sortieLeaderId = lead.objectId;
        }
        double knots = Math.Max(0, group.Min(s => s.GetMaxSpeedKnots()) - 2);
        double speed = YardsPerSecond(knots);
        var support = FindSupport(controller);
        state.independent = state.mode == TorpedoManeuver.Withdraw ||
            (support == null && state.mission != TorpedoMission.Screen && state.order != TorpedoManeuverOrder.Screen);
        var contacts = ContactsFrom(lead);
        if (state.independent)
        {
            if (state.mode == TorpedoManeuver.Withdraw)
            {
                Withdraw(controller, state, ContactsFrom(controller));
                return;
            }
            // Persist a sighting, never the live position of an unseen ship.
            if (contacts.Count > 0 && state.mode is not (TorpedoManeuver.BreakAway or TorpedoManeuver.Regroup or TorpedoManeuver.Rally))
            {
                var sighting = contacts.FirstOrDefault(c => !c.ship.IsLandBattery() && !BypassPicket(state, c.ship));
                if (sighting.ship != null)
                {
                    state.lastContactPosition = sighting.ship.position.Clone();
                    state.lastContactAt = now;
                }
            }
            if (!state.surpriseLost && group.Any(s => s.lastAttackedMinuteKey != long.MinValue))
                state.surpriseLost = true;
        }
        var supportPosition = support == null ? default : Offset(lead, support);
        if (contacts.Count > 0)
            state.threatBearingDeg = Bearing(ThreatDirection(contacts, supportPosition));

        if (state.waves != null)
        {
            PlanWaves(controller, group, support, state, now);
            return;
        }

        if (state.mode == TorpedoManeuver.BreakAway &&
            (now >= state.retryAt || ((now - state.since).TotalMinutes >= 2 &&
                (contacts.Count == 0 || contacts[0].distance > 3500))))
            state.Set(TorpedoManeuver.Regroup, now);
        if (state.mode is TorpedoManeuver.Regroup or TorpedoManeuver.Rally)
        {
            // A terminal run never requires a return to the launch point.
            // Restore the original formation links and regroup on the way out.
            if (state.MustWithdraw(group))
            {
                state.FinishSortie(now, group);
                Withdraw(controller, state, ContactsFrom(controller));
                return;
            }
            if (state.sortieLeaderId != null && MeasureStats.Approximation.HaversineDistanceYards(lead, controller) <= 1200)
                state.sortieLeaderId = null;
            if (state.independent && state.sortieStarted && state.rallyPosition != null)
                state.Set(TorpedoManeuver.Rally, now);
            if (state.sortieLeaderId == null && now >= state.retryAt)
            {
                if (state.independent && state.sortieStarted && (state.rallyPosition ?? state.sortieOrigin) is LatLon rally &&
                    Offset(controller, rally).LengthSquared() > 1200 * 1200)
                {
                    ReturnToRally(controller, state, ContactsFrom(controller));
                    return;
                }
                state.FinishSortie(now, group);
            }
        }

        // Check before evaluating a run so the last waypoint releases the
        // attack on this very decision, even with continuous contact.
        state.AdvanceWaypoints(controller);

        // Test the size after recovery too. The first tick off cooldown can
        // already have a firing solution for the next sortie.
        if (group.Count >= 8 && now >= state.retryAt &&
            (state.mode is TorpedoManeuver.Screen or TorpedoManeuver.PrepareAttack or TorpedoManeuver.Search) &&
            state.order != TorpedoManeuverOrder.Screen)
        {
            PlanWaves(controller, group, support, state, now);
            return;
        }

        bool committedRun = DecideRun(lead, group, support, supportPosition, contacts, state, speed, now,
            state.NextAttackWaypoint != null, out var run);
        if (committedRun && cruiser) state.sortieLeaderId = lead.objectId;
        if (committedRun)
        {
            state.BeginSortie(controller, group.Count);
            if (group.Count > 1)
            {
                var boats = OrderedBoats(controller, group, lead.objectId);
                SteerAttack(boats, knots, 1, run.Value, state, contacts);
            }
            else
            {
                lead.desiredHeadingDeg = run.Value.course;
                lead.desiredSpeedKnots = knots;
                AssignBoatTargets(group, knots, run.Value, state, contacts);
            }
            if (!cruiser) return;
        }

        // The cruiser covers the sortie from its own station, never from
        // the destroyer's computed launch point.
        if (state.sortieLeaderId != null && !committedRun)
        {
            lead.desiredSpeedKnots = knots;
            var home = state.independent && state.rallyPosition != null
                ? Offset(lead, state.rallyPosition) : Offset(lead, controller) + Velocity(controller) * 120;
            lead.desiredHeadingDeg = state.mode == TorpedoManeuver.BreakAway && contacts.Count > 0
                ? Bearing(-contacts[0].position) : Bearing(home);
        }
        var station = support == null ? default : Offset(controller, support);
        var local = cruiser ? ContactsFrom(controller) : contacts;
        if (!MissionHelm(controller, state, local, now))
            Screen(controller, support, station, local, state, run,
                cruiser ? YardsPerSecond(Math.Max(0, controller.GetMaxSpeedKnots() - 2)) : speed);
        if (cruiser && state.mode == TorpedoManeuver.Regroup)
            state.speedLimit = Math.Min(state.speedLimit, Math.Min(12, knots * 0.65));
        state.needsPlan = false;
    }

    bool DecideRun(ShipLog lead, List<ShipLog> group, ShipLog support, Vec supportPosition,
        List<Contact> contacts, TorpedoManeuverState state, double speed, DateTime now,
        bool onRoute, out Approach? run)
    {
        var order = state.order;
        bool forced = order == TorpedoManeuverOrder.TorpedoAttack;
        bool preparing = order == TorpedoManeuverOrder.PrepareAttack;
        bool attacking = state.mode == TorpedoManeuver.TorpedoAttack;
        if (attacking) TrackAims(state, -1);
        double durability = group.Sum(s => Math.Max(0, s.shipClass.damagePoint - s.damagePoint));
        double strength = durability / Math.Max(1, group.Sum(s => s.shipClass.damagePoint));
        var ready = group.Where(s => !state.turningOut.Contains(s.objectId) && ReadyShots(s) > 0)
            .Select(s => (boat: s, origin: s == lead ? default : Offset(lead, s))).ToList();
        bool committedRun = false;
        run = null;
        if ((forced || preparing || order == TorpedoManeuverOrder.Automatic) &&
            state.mode is not (TorpedoManeuver.Regroup or TorpedoManeuver.Rally or TorpedoManeuver.BreakAway) &&
            now >= state.retryAt && ready.Count > 0 && speed > 0 && (forced || preparing || strength >= 0.6))
        {
            var scenario = NavalGameState.Instance.scenarioState;
            var light = scenario.GetSunPosition(lead.position).GetDayNightLevel();
            bool night = light == DayNightLevel.Night;
            bool haze = scenario.visibility <= VisibilityDescription.Haze;
            double visibility = (night ? 0.3 : light == DayNightLevel.Twilight ? 0.65 : 1) * (haze ? 0.6 : 1);
            double lookahead = forced || preparing ? 1800 : state.independent ? Math.Max(900, horizon) : horizon;
            run = ChooseRun(lead, ready, contacts, state, speed, lookahead, durability, visibility);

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
                double risk = state.expectedDamageFraction;
                // Existing runs keep their orders. A fresh formation weighs
                // the diminishing benefit of following others into daylight.
                var committed = pressure.GetValueOrDefault(target.ship.objectId).boats;
                double crowding = attacking ? 0 : Math.Min(40, committed * (night ? 2 : 20));
                state.hasAttackScore = true;
                state.attackScore = 20 + (night ? 35 : light == DayNightLevel.Twilight ? 15 : 0)
                    + (haze ? 20 : 0) + (isolated ? 20 : 0) + (busy ? 20 : 0)
                    + (vulnerable ? 20 : 0) + (speed > YardsPerSecond(target.ship.speedKnots + 5) ? 10 : 0)
                    + 20 * attack.quality - (screened ? 25 : 0)
                    + (state.independent ? 10 : supported ? 0 : -15)
                    - (strength < 0.8 ? 25 : 0) - Math.Min(60, risk * 120) - crowding;

                // Hysteresis avoids reversing the order every two minutes.
                if (forced || (!preparing && attack.seconds <= horizon && risk < 0.4 &&
                    state.attackScore >= (attacking ? TorpedoManeuverState.AttackContinueScore : TorpedoManeuverState.AttackStartScore)
                    && (!attacking || (group.Count * 3 > state.committedShips * 2 && state.WithinRunTime(now, attack.seconds)))
                    && (!onRoute || HasImmediateShot(ready, target.ship))))
                {
                    if (!attacking) state.committedShips = group.Count;
                    state.Set(TorpedoManeuver.TorpedoAttack, now, target.ship.objectId);
                    committedRun = true;
                }
            }
        }

        if (!committedRun && (attacking || forced))
            state.BreakAway(now);
        else if (!committedRun && state.mode is not (TorpedoManeuver.BreakAway or TorpedoManeuver.Regroup or TorpedoManeuver.Rally))
        {
            if (preparing || (run.HasValue && (onRoute || state.attackScore >= 40 && state.expectedDamageFraction < 0.4)))
                state.Set(TorpedoManeuver.PrepareAttack, now, run?.target.ship.objectId);
            else if (state.independent && run == null && (onRoute || contacts.Count == 0 ||
                contacts[0].distance > 6000 || state.objectivePosition != null))
                state.Set(TorpedoManeuver.Search, now);
            else state.Set(TorpedoManeuver.Screen, now);
        }

        return committedRun;
    }

    // Only a shot good enough to spend reserve torpedoes right now can
    // interrupt a planned approach. Predicted quality after a turn is not enough.
    static bool HasImmediateShot(List<(ShipLog boat, Vec origin)> ready, ShipLog target)
    {
        using var context = TorpedoAttackContext.Begin();
        foreach (var (boat, _) in ready)
        {
            if (boat.doctrine.GetFireAutomaticType() != AutomaticType.Automatic) continue;
            foreach (var tube in boat.torpedoSectorStatus.mountStatus)
            {
                if (tube.currentLoad <= 0 || !tube.IsOperational()) continue;
                foreach (var shot in TorpedoFireEvaluation.Evaluate(boat, target, tube, context))
                    if (shot.CanFire && shot.Score >= TorpedoFirePolicy.ReserveThreshold) return true;
            }
        }
        return false;
    }

    // Keep the screen on the disengaged side unless intercepting or attacking.
    static void Screen(ShipLog lead, ShipLog support, Vec supportPosition, List<Contact> contacts, TorpedoManeuverState state,
        Approach? run, double speed)
    {
        bool leaving = state.mode == TorpedoManeuver.BreakAway;
        bool preparing = state.mode == TorpedoManeuver.PrepareAttack;
        var supportVelocity = support == null ? default : Velocity(support);
        var anchor = supportPosition + supportVelocity * 120;
        var waypoint = state.NextAttackWaypoint;
        if (contacts.Count == 0)
        {
            if (waypoint != null)
                lead.desiredHeadingDeg = Bearing(Offset(lead, waypoint));
            else if (support != null)
                lead.desiredHeadingDeg = Bearing(Station(anchor, state, lead.IsTorpedoCraft() ? StationDepthYards : 3000));
            return;
        }
        var nearest = contacts[0];
        Vec goal;
        if (waypoint != null)
            goal = Offset(lead, waypoint);
        else if (leaving)
            goal = -Vec.Normalize(nearest.position) * 5000;
        else if (preparing && run.HasValue)
            goal = StageApproach(Direction(run.Value.course) * 4000, support, supportPosition, anchor, state);
        else if (state.mode == TorpedoManeuver.Screen &&
            IncomingBoat(contacts, supportPosition, supportVelocity) is Contact incoming)
            goal = incoming.position + incoming.velocity * 120 - Vec.Normalize(incoming.position) * 2200;
        else if (support == null)
            goal = nearest.position - Vec.Normalize(nearest.position) * 5500;
        else
            goal = Station(anchor, state, lead.IsTorpedoCraft() ? StationDepthYards : 3000);
        double stagingDistance = 4000;
        if (preparing && state.independent && run is Approach stagingRun)
        {
            var scenario = NavalGameState.Instance.scenarioState;
            var light = scenario.GetSunPosition(lead.position).GetDayNightLevel();
            // Use the scenario's surprise order until the boats come under fire.
            // Do not consult the defenders' hidden alarm countdown.
            double margin = light == DayNightLevel.Night ? (scenario.surpriseAttack && !state.surpriseLost ? 200 : 500)
                : light == DayNightLevel.Twilight || scenario.visibility <= VisibilityDescription.Haze ? 1000 : 2000;
            stagingDistance = stagingRun.launchDistance + margin;
        }
        // Compare the next decision interval, including the closest point
        // along it. A formation cannot jump across a danger zone in one tick.
        double best = double.PositiveInfinity;
        double course = lead.headingDeg;
        double distance = Math.Sqrt(goal.LengthSquared());
        double goalScale = Math.Max(1000, distance);
        // On ingress, sample around the exact leg bearing. Avoid a picket
        // locally, but keep making progress even if it guards the waypoint.
        double axis = waypoint == null ? 0 : Bearing(goal);
        // Shrink the tactical standoff as the ordered point draws near.
        // A patrol crossing the leg must not force an orbit.
        double standoff = waypoint == null ? double.PositiveInfinity :
            Math.Max(TorpedoManeuverState.WaypointRadiusYards, distance / 2);
        double seconds = waypoint == null ? 120 : Math.Min(120, distance / Math.Max(1, speed));
        for (double offset = 0; offset < 360; offset += CoreParameter.Instance.angleStepDeg)
        {
            if (waypoint != null && offset > 45 && offset < 315) continue;
            double angle = MeasureUtils.NormalizeAngle(axis + offset);
            var travel = Direction(angle) * speed * seconds;
            double cost = (travel - goal).LengthSquared() / goalScale;
            cost += 3 * MeasureUtils.GetPositiveAngleDifference(lead.headingDeg, angle);
            double danger = 0;
            foreach (var enemy in contacts)
            {
                if (enemy.distance > 12000) break;
                if (!enemy.ship.shipClass.IsCombatShip()) continue;
                var delta = enemy.velocity * seconds - travel;
                double closest = Math.Clamp(-Vec.Dot(enemy.position, delta) / Math.Max(1, delta.LengthSquared()), 0, 1);
                double approach = Math.Sqrt((enemy.position + delta * closest).LengthSquared());
                double end = Math.Sqrt((enemy.position + delta).LengthSquared());
                double keepOut = enemy.ship.IsTorpedoCraft() ? 1800 : preparing ? stagingDistance : 6000;
                double shortfall = Math.Min(keepOut, standoff) - (approach + end) * 0.5;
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
