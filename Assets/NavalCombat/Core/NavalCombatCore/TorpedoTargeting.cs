using System;
using System.Collections.Generic;
using CoreUtils;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

// A boat can leave its division's axis for a nearby firing solution. Keep
// that decision through a save between the helm and the next launch check.
public sealed class TorpedoBoatAim
{
    public string boatId, targetId;
    public double quality;
}

internal sealed partial class TorpedoBoatPlanner
{
    readonly Dictionary<string, (int boats, double damage)> pressure = new();

    // Before reaching the search area, do not spend a raid on a distant
    // picket, or let its last sighting pull the search off the mission route.
    static bool BypassPicket(TorpedoManeuverState state, ShipLog ship) =>
        state.independent && state.objectivePosition != null && state.order == TorpedoManeuverOrder.Automatic &&
        state.orderedTargetId == null && ship.IsTorpedoCraft() &&
        MeasureUtils.ApproximateDistanceSquaredYards(state.objectivePosition, ship.position) >
        TorpedoManeuverState.ObjectiveRadiusYards * TorpedoManeuverState.ObjectiveRadiusYards;

    static double TargetValue(TorpedoManeuverState state, ShipLog ship)
    {
        double value = ship.shipClass.type switch
        {
            ShipType.Battleship or ShipType.Battlecruiser => .75,
            ShipType.ArmoredCruiser => .45,
            ShipType.LightCruiser => .15,
            ShipType.Destroyer or ShipType.TorpedoBoat => -.55,
            _ => 0
        };
        if (state.independent && state.objectivePosition != null)
        {
            double yards = MeasureUtils.ApproximateDistanceYards(state.objectivePosition, ship.position);
            value += Math.Max(0, 1 - yards / TorpedoManeuverState.ObjectiveRadiusYards);
        }
        return value;
    }

    // Use the weighted mean from the damage chart, without consuming any
    // simulation RNG. Launch quality is a proxy for contact probability.
    static double ExpectedDamage(ShipLog boat, double quality)
    {
        var sector = boat.shipClass.torpedoSector;
        var table = RuleChart.torpedoDamageTable;
        int col = Math.Min(table.cols.Length - 1, (int)sector.damageClass * 2 + (int)sector.pistolType);
        double damage = 0, total = 0;
        for (int i = 0; i < table.rows.Length; i++)
        {
            damage += table.rows[i] * table.cells[i, col];
            total += table.rows[i];
        }
        return damage / total * (1 - sector.dudProbability) * quality;
    }

    static int ReadyShots(ShipLog boat)
    {
        var sector = boat.torpedoSectorStatus;
        if (!sector.CanLaunch() || boat.IsSurpriseRestricted()) return 0;
        int loaded = 0;
        foreach (var tube in sector.mountStatus)
            if (tube.currentLoad > 0 && tube.IsOperational() && tube.MountRecord != null)
                loaded += tube.currentLoad;
        return Math.Min(loaded, TorpedoFirePolicy.SalvoLimit - sector.salvoShots);
    }

    void TrackAim(ShipLog boat, TorpedoBoatAim aim, int sign)
    {
        int shots = ReadyShots(boat);
        if (shots == 0) return;
        var (count, damage) = pressure.GetValueOrDefault(aim.targetId);
        pressure[aim.targetId] = (count + sign, damage + sign * shots * ExpectedDamage(boat, aim.quality));
    }

    void TrackAims(TorpedoManeuverState orders, int sign)
    {
        if (orders?.mode != TorpedoManeuver.TorpedoAttack) return;
        foreach (var aim in orders.boatAims)
        {
            if (orders.turningOut.Contains(aim.boatId)) continue;
            var boat = EntityManager.Instance.GetOnMapShipLog(aim.boatId);
            if (boat != null && Active(boat)) TrackAim(boat, aim, sign);
        }
    }

    void CountCommitments(IEnumerable<ShipLog> leaders)
    {
        IShipGroupMember side = null;
        foreach (var ship in leaders)
        {
            side ??= NavalGameState.FindRoot(ship);
            if (ship.torpedoManeuver?.waves is { } waves)
            {
                foreach (var wave in waves)
                    if (wave.Detached) TrackAims(wave.orders, 1);
            }
            else TrackAims(ship.torpedoManeuver, 1);
        }
        if (side == null) return;
        foreach (var torpedo in NavalGameState.Instance.launchedTorpedosOnMap)
        {
            if (torpedo.desiredTargetObjectId is not string id) continue;
            var shooter = torpedo.GetShooter();
            if (shooter == null || NavalGameState.FindRoot(shooter) != side) continue;
            var target = torpedo.GetDesiredTarget();
            if (target == null || !enemies.Contains(target)) continue;
            double distance = torpedo.movedDistanceYards + MeasureUtils.ApproximateDistanceYards(torpedo.position, target.position);
            double quality = TorpedoFirePolicy.Score(distance, torpedo.maxRangeYards, torpedo.speedKnots);
            var (count, damage) = pressure.GetValueOrDefault(id);
            pressure[id] = (count, damage + ExpectedDamage(shooter, quality));
        }
    }

    double Saturation(ShipLog ship)
    {
        var (boats, damage) = pressure.GetValueOrDefault(ship.objectId);
        var remaining = Math.Max(1, ship.shipClass.damagePoint - ship.damagePoint - ship.pendingDamagePoint);
        return Math.Clamp(.075 * boats + .8 * damage / remaining, 0, 1.6);
    }

    Approach? ChooseRun(ShipLog lead, List<(ShipLog boat, Vec origin)> ready, List<Contact> contacts,
        TorpedoManeuverState state, double speed, double lookahead, double durability, double visibility)
    {
        bool attacking = state.mode == TorpedoManeuver.TorpedoAttack;
        Approach? best = null;
        double bestScore = double.NegativeInfinity;
        foreach (var target in contacts)
        {
            if (target.distance > 12000 && state.order == TorpedoManeuverOrder.Automatic) break;
            var ship = target.ship;
            if (ship.IsLandBattery() || (attacking && ship.objectId != state.targetId) ||
                (state.orderedTargetId != null && ship.objectId != state.orderedTargetId) ||
                (!attacking && BypassPicket(state, ship))) continue;
            double value = TargetValue(state, ship) - Saturation(ship) + (ship.objectId == state.targetId ? .2 : 0);
            Approach? candidate = null;
            double score = bestScore;
            foreach (var (boat, origin) in ready)
            {
                if (!NavalGameState.Instance.CanSee(boat, ship)) continue;
                if (FindApproach(boat, origin, target, speed, lookahead) is not Approach option) continue;
                double priority = value + option.quality - option.seconds / (2 * horizon);
                if (priority <= score) continue;
                candidate = option;
                score = priority;
            }
            // Risk can only lower the score. Project once per competitive
            // target, not once per boat or for an already dominated solution.
            if (candidate is not Approach run) continue;
            double risk = Exposure(lead, contacts, run, speed, durability, visibility);
            score -= 2 * risk;
            if (score <= bestScore) continue;
            bestScore = score;
            best = run;
            state.expectedDamageFraction = risk;
        }
        return best;
    }

    // Test the actual turn from this boat's bow, not an instantaneous change
    // of course at the division's nominal speed. Sample both rudders up to
    // one helm interval ahead, and stop at the first usable release position.
    static double ReleaseCourse(ShipLog boat, Vec offset, Approach aim)
    {
        if (boat.speedKnots < 4) return aim.course;
        bool emergency = boat.emergencyRudder && boat.speedKnots >= 12;
        double rate = boat.TurnCapForStep(emergency, 1);
        if (rate <= 0) return boat.headingDeg;
        var relative = aim.target.position - offset;
        var velocity = aim.target.velocity;
        var sector = boat.torpedoSectorStatus;
        var remaining = sector.GetAmmunitionMagazinePlusLoaded();
        var limit = boat.doctrine.GetMaximumFiringDistanceYardsForTorpedo();
        var tubes = sector.mountStatus.Where(m => m.currentLoad > 0 && m.MountRecord != null && m.IsOperational()).ToList();

        // A prediction does not authorize a launch. The mount checks actual
        // visibility, safe passage, doctrine and score again when it fires.
        bool CanRelease(Vec p, double heading)
        {
            if (limit.isSpecified && p.LengthSquared() >= limit.value * limit.value) return false;
            foreach (var setting in boat.shipClass.torpedoSector.torpedoSettings)
            {
                if (setting.speedKnots <= 0 || setting.rangeYards <= 0) continue;
                double speed = YardsPerSecond(setting.speedKnots);
                double flight = InterceptionPointSolver.SolveArrivalSeconds((p.X, p.Y), (velocity.X, velocity.Y), speed);
                if (flight <= 0 || !TorpedoFirePolicy.ShouldFire(
                    TorpedoFirePolicy.Score(flight * speed, setting.rangeYards, setting.speedKnots), remaining)) continue;
                double bearing = MeasureUtils.NormalizeAngle(Bearing(p + velocity * flight) - heading);
                foreach (var tube in tubes)
                    if (tube.MountRecord.IsInArc(bearing)) return true;
            }
            return false;
        }

        if (CanRelease(relative, boat.headingDeg)) return boat.headingDeg;
        var mods = boat.GetSubStates<IDynamicModifier>().ToList();
        bool port = boat.CanTurnTo(boat.headingDeg - 90, mods);
        bool starboard = boat.CanTurnTo(boat.headingDeg + 90, mods);
        if (!port && !starboard) return boat.headingDeg;

        const double step = 5;
        double decay = Math.Pow(emergency ? .5 : .75, step / 120);
        double advance = YardsPerSecond(boat.speedKnots) * step;
        Vec right = relative, left = relative;
        for (double t = step; t <= 120 && rate * t <= 120; t += step)
        {
            double mid = (t - step / 2) * rate;
            right += velocity * step - Direction(boat.headingDeg + mid) * advance;
            left += velocity * step - Direction(boat.headingDeg - mid) * advance;
            advance *= decay;
            double plus = MeasureUtils.NormalizeAngle(boat.headingDeg + rate * t);
            double minus = MeasureUtils.NormalizeAngle(boat.headingDeg - rate * t);
            if (starboard && CanRelease(right, plus)) return plus;
            if (port && CanRelease(left, minus)) return minus;
        }
        return aim.course;
    }

    void AssignBoatTargets(List<ShipLog> boats, double knots, Approach run, TorpedoManeuverState orders,
        List<Contact> contacts)
    {
        var now = NavalGameState.Instance.scenarioState.dateTime;
        orders.PlanRunCheck(now);
        if (run.seconds <= 180) orders.CheckTurnBy(now.AddSeconds(30));
        var next = new List<TorpedoBoatAim>(boats.Count);
        foreach (var boat in boats)
        {
            if (orders.turningOut.Contains(boat.objectId))
            {
                // A second tube may still bear during the turn. It keeps
                // its aim but no longer reserves another approach.
                foreach (var prior in orders.boatAims)
                    if (prior.boatId == boat.objectId) next.Add(prior);
                continue;
            }
            if (ReadyShots(boat) == 0) continue;
            var offset = boat == boats[0] ? default : Offset(boats[0], boat);
            var aim = run;
            bool close = (run.target.position - offset).LengthSquared() <= 2500 * 2500;
            if (close || run.seconds <= 120)
            {
                double speed = YardsPerSecond(knots);
                // Long-range torpedoes can require a turn before the boat
                // enters the zone in which it may select a local alternative.
                var own = close ? CloseApproach(boat, offset, speed, run, orders, contacts)
                    : FindApproach(boat, offset, run.target, speed, horizon);
                if (own.HasValue)
                {
                    aim = own.Value;
                    boat.desiredHeadingDeg = ReleaseCourse(boat, offset, aim);
                    boat.desiredSpeedKnots = knots;
                }
                orders.CheckTurnBy(now.AddSeconds(10));
            }
            // A predicted shot can remain masked. Do not run into its target
            // while waiting for a safe lane. After the first launch the salvo
            // logic already schedules each boat's last safe turn.
            bool passTarget = close && orders.salvoUntil == default && TurnDeadline(boat, aim.target.ship) <= 20;
            boat.desiredHeadingDeg = passTarget ? ClearTurn(boat, boat.desiredHeadingDeg, onRoute: true)
                : ClearTurn(boat, boat.desiredHeadingDeg, aim.target.ship);
            var assignment = new TorpedoBoatAim
                { boatId = boat.objectId, targetId = aim.target.ship.objectId, quality = aim.quality };
            next.Add(assignment);
            TrackAim(boat, assignment, 1);
        }
        orders.boatAims = next;
    }

    Approach? CloseApproach(ShipLog boat, Vec offset, double speed, Approach run,
        TorpedoManeuverState orders, List<Contact> contacts)
    {
        var primary = run.target;
        var game = NavalGameState.Instance;
        var main = game.CanSee(boat, primary.ship) ? FindApproach(boat, offset, primary, speed, horizon) : null;
        if (orders.orderedTargetId != null) return main;
        var previous = orders.DirectedTorpedoTargetFor(boat.objectId);
        var axis = primary.position - offset;
        // Stay in the same sector and within the division's 45 s salvo.
        // A better ship in the next column is not a reason to start a chase.
        // A shot at the near edge starts the clock for everyone. Reserve
        // two thirds of the window for the main run and the trailing boats.
        double earliest = run.seconds - TorpedoManeuverState.SalvoSeconds / 3;
        double latest = Math.Min(120, run.seconds + TorpedoManeuverState.SalvoSeconds);
        if (orders.salvoUntil != default)
        {
            earliest = 0;
            latest = (orders.salvoUntil - game.scenarioState.dateTime).TotalSeconds;
        }
        if (earliest > latest) return main;
        double Score(Approach option)
        {
            var target = option.target.ship;
            return option.quality - option.seconds / 180 + .5 * TargetValue(orders, target)
                - Saturation(target) + (target == primary.ship ? .12 : 0) + (target.objectId == previous ? .10 : 0);
        }

        var best = main;
        double score = main.HasValue ? Score(main.Value) : double.NegativeInfinity;
        foreach (var candidate in contacts)
        {
            if (candidate.ship == primary.ship || candidate.ship.IsLandBattery() ||
                (candidate.position - primary.position).LengthSquared() > 1500 * 1500 ||
                !game.CanSee(boat, candidate.ship) || BypassPicket(orders, candidate.ship)) continue;
            var direction = candidate.position - offset;
            if (Vec.Dot(axis, direction) < .5 * Math.Sqrt(axis.LengthSquared() * direction.LengthSquared())) continue;
            if (FindApproach(boat, offset, candidate, speed, horizon) is not Approach option ||
                option.seconds < earliest || option.seconds > latest) continue;
            double value = Score(option);
            if (value <= score) continue;
            best = option;
            score = value;
        }
        return best;
    }
}
