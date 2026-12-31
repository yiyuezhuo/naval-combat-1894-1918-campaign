using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using CoreUtils;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

// A temporary formation. Original Follow and Relative relationships are never
// rewritten. Keeping the roster in the save also preserves wave order on losses.
public sealed class TorpedoAttackWave
{
    public List<string> shipIds = new();
    public TorpedoManeuverState orders = new();
    public bool departed, recovered;
    [XmlIgnore] public bool Detached => departed && !recovered;
}

internal sealed partial class TorpedoBoatPlanner
{
    static List<ShipLog> OrderedBoats(ShipLog controller, List<ShipLog> group, string leaderId = null)
    {
        var eligible = group.ToHashSet();
        var boats = NavalGameState.Instance.FormationInFollowOrder(controller).Where(eligible.Contains).ToList();
        int i = leaderId == null ? -1 : boats.FindIndex(s => s.objectId == leaderId);
        if (i > 0)
        {
            var leader = boats[i];
            boats.RemoveAt(i);
            boats.Insert(0, leader);
        }
        return boats;
    }

    static List<TorpedoAttackWave> BuildWaves(ShipLog controller, List<ShipLog> boats)
    {
        var ordered = OrderedBoats(controller, boats);
        var waves = new List<TorpedoAttackWave>();
        // Keep established divisions intact. A single long column, or the
        // remainder of very small groups, splits evenly without a lone tail.
        void Split(List<ShipLog> ships)
        {
            int cursor = 0;
            for (int left = (ships.Count + 4) / 5; left > 0; left--)
            {
                int count = (ships.Count - cursor + left - 1) / left;
                var wave = new TorpedoAttackWave();
                for (int i = 0; i < count; i++) wave.shipIds.Add(ships[cursor++].objectId);
                waves.Add(wave);
            }
        }
        var groups = ordered.GroupBy(s => s.parentObjectId).ToList();
        if (groups.All(g => g.Count() >= 3))
            foreach (var group in groups) Split(group.ToList());
        else Split(ordered);
        return waves;
    }

    static Vec Rally(ShipLog from, ShipLog controller, ShipLog support, TorpedoManeuverState state)
    {
        if (state.independent && state.rallyPosition != null) return Offset(from, state.rallyPosition);
        if (!controller.IsTorpedoCraft()) return Offset(from, controller) + Velocity(controller) * 120;
        if (support != null) return Station(Offset(from, support) + Velocity(support) * 120, state);
        return Offset(from, state.rallyPoint);
    }

    // Small divisions have one set of orders. They use the same helm as
    // individual waves, without needing a second copy of the tactical state.
    void UpdateFormationHelm(ShipLog controller, List<ShipLog> group, TorpedoManeuverState state, DateTime now)
    {
        if (state.HasDetachedWaves || state.mode == TorpedoManeuver.TorpedoAttack)
        {
            state.SetFormationHelm(true, now);
            return;
        }

        var mode = state.mode;
        bool preparing = mode == TorpedoManeuver.PrepareAttack && group.Count > 1;
        // A sighted patrol can cross the column even when it is not a
        // mission target. Keep the search course and give the tail room to turn.
        bool approaching = state.NextAttackWaypoint != null && group.Count > 1 &&
            (preparing || mode == TorpedoManeuver.Search && InDanger(group));
        bool checkingExit = mode == TorpedoManeuver.Withdraw || (mode == TorpedoManeuver.Regroup && state.formationHelm);
        bool leaving = mode == TorpedoManeuver.BreakAway || (checkingExit && InDanger(group));
        bool returning = mode == TorpedoManeuver.Regroup && state.sortieLeaderId != null;
        state.SetFormationHelm(approaching || preparing || leaving || returning, now);
        if (!state.formationHelm) return;

        var boats = OrderedBoats(controller, group, state.sortieLeaderId);
        if (boats.Count == 0) return;
        var lead = boats[0];
        double knots = Math.Max(1, boats.Min(b => b.GetMaxSpeedKnots()) - 2);
        if (leaving)
        {
            var course = Direction(lead.desiredHeadingDeg);
            if (mode == TorpedoManeuver.Withdraw || state.independent && !state.repeatAttack)
                course = Direction(controller.desiredHeadingDeg);
            else if (controller != lead && (mode == TorpedoManeuver.Regroup || state.sortieLeaderId == null))
            {
                var contacts = ContactsFrom(lead);
                if (contacts.Count > 0) course = -Vec.Normalize(contacts[0].position);
            }
            SteerEscape(boats, knots, course);
            return;
        }

        // Stage on the boat leader's original station off the covering cruiser.
        var advance = Direction(controller.desiredHeadingDeg) * YardsPerSecond(knots) * 120;
        if (lead != controller)
        {
            var station = lead.GetEffectiveControlMode() == ControlMode.RelativeToTarget
                ? Direction(lead.relativeToTargetAzimuth + (lead.relativeToAbsolute ? 0 : controller.headingDeg)) *
                    lead.relativeToTargetDistanceYards
                : -Direction(controller.headingDeg) * lead.followDistanceYards;
            advance = Offset(lead, controller) + Velocity(controller) * 120 + station;
        }
        var spread = preparing ? Math.Clamp((now - state.since).TotalSeconds / 120, .25, 1) : .25;
        SteerWave(boats, knots, advance, 1, spread);
        // A crossing picket may clear the leader and still cut through a wing.
        if (approaching)
            foreach (var boat in boats)
                if (boat != controller)
                    boat.desiredHeadingDeg = ClearTurn(boat, boat.desiredHeadingDeg, onRoute: true);
    }

    bool InDanger(List<ShipLog> boats)
    {
        // The head can already be clear while the tail is still in the anchorage.
        foreach (var boat in boats)
            foreach (var enemy in enemies)
                if (MeasureUtils.ApproximateDistanceSquaredYards(boat.position, enemy.position) < 3500 * 3500)
                    return true;
        return false;
    }

    // Keep the current lateral order on the way out. Rebuilding the attack
    // slots on a reversed heading crosses the two wings and brakes the tail.
    void SteerEscape(List<ShipLog> boats, double knots, Vec course)
    {
        var forward = Vec.Normalize(course);
        var lateral = new Vec(forward.Y, -forward.X);
        for (int i = 0; i < boats.Count; i++)
        {
            var boat = boats[i];
            var offset = i == 0 ? default : Offset(boats[0], boat);
            var side = Vec.Dot(offset, lateral);
            double separation = i == 0 ? 0 : Math.Max(0, 260 - Math.Abs(side)) *
                (Math.Abs(side) < 1 ? (i % 2 == 1 ? 1 : -1) : Math.Sign(side));
            double heading = Bearing(forward * YardsPerSecond(knots) * 120 + lateral * separation);
            boat.desiredHeadingDeg = ClearTurn(boat, heading);
            boat.desiredSpeedKnots = Math.Min(knots, boat.GetMaxSpeedKnots());
        }
    }

    void SteerAttack(List<ShipLog> boats, double knots, int flank, Approach run, TorpedoManeuverState orders, List<Contact> contacts)
    {
        SteerWave(boats, knots, Direction(run.course) * YardsPerSecond(knots) * 120, flank);
        AssignBoatTargets(boats, knots, run, orders, contacts);
        if (orders.salvoUntil == default) return;
        var now = NavalGameState.Instance.scenarioState.dateTime;
        foreach (var boat in boats)
        {
            if (!orders.turningOut.Contains(boat.objectId))
            {
                // The remaining boats may stay on the run until the latest
                // safe turn, even when no further tubes actually fire.
                var target = EntityManager.Instance.GetOnMapShipLog(orders.DirectedTorpedoTargetFor(boat.objectId));
                var seconds = TurnDeadline(boat, run.target.ship);
                if (target != null && target != run.target.ship) seconds = Math.Min(seconds, TurnDeadline(boat, target));
                if (seconds > 1)
                {
                    if (seconds < (orders.salvoUntil - now).TotalSeconds)
                        orders.CheckTurnBy(now.AddSeconds(Math.Floor(seconds)));
                    continue;
                }
                orders.turningOut.Add(boat.objectId);
            }
            var exit = orders.withdrawalPoint;
            var course = exit != null && !orders.passedExit ? Offset(boat, exit) :
                orders.withdrawalCourseDeg >= 0 ? Direction(orders.withdrawalCourseDeg) : Offset(run.target.ship, boat);
            boat.desiredHeadingDeg = ClearTurn(boat, Bearing(course));
            boat.desiredSpeedKnots = knots;
        }
    }

    static double Clearance(ShipLog boat, ShipLog ship) =>
        (boat.GetLengthFoot() + ship.GetLengthFoot()) * MeasureUtils.footToYard * .5 + 15;

    static double TurnDeadline(ShipLog boat, ShipLog target)
    {
        var relative = Velocity(boat) - Velocity(target);
        double speed = Math.Sqrt(relative.LengthSquared());
        if (speed < .1) return double.PositiveInfinity;
        var p = Offset(boat, target);
        double ahead = Vec.Dot(p, relative) / speed;
        double clearance = Clearance(boat, target);
        if (ahead < 0 || p.LengthSquared() - ahead * ahead > clearance * clearance)
            return double.PositiveInfinity;
        // A circular turn of radius R clears a stationary obstacle of radius
        // r when the initial distance is at least sqrt(r*r + 2*R*r).
        double radius = YardsPerSecond(Math.Max(0, boat.speedKnots)) * 120 * 180 /
            (Math.PI * Math.Max(1, boat.GetTurnCap(false)));
        return (ahead - Math.Sqrt(clearance * (clearance + 2 * radius))) / speed;
    }

    // A straight ray can be clear while the turn itself hits another ship.
    // On approach, the planned release and turn-out handle the intended target.
    double ClearTurn(ShipLog boat, double course, ShipLog approachTarget = null, bool onRoute = false)
    {
        if (boat.speedKnots < 4) return course;
        double speed = YardsPerSecond(boat.speedKnots);
        double turn = boat.GetTurnCap(false) / 8;
        // On the way in, leave 30 s beyond the next course decision for
        // the rudder to take effect before an intervening hull is reached.
        bool inbound = onRoute || approachTarget != null;
        int steps = inbound ? 10 : 8;
        double Margin(double desired)
        {
            double margin = double.PositiveInfinity;
            foreach (var ship in enemies)
            {
                if (ship == approachTarget) continue;
                double reach = steps * 15 * (speed + Math.Abs(YardsPerSecond(ship.speedKnots))) + 200;
                if (MeasureUtils.ApproximateDistanceSquaredYards(boat.position, ship.position) > reach * reach) continue;
                var p = Offset(boat, ship);
                var v = Velocity(ship);
                var heading = boat.headingDeg;
                var clearance = Clearance(boat, ship);
                for (int i = 0; i < steps; i++)
                {
                    var mid = MeasureUtils.MoveAngleTowards(heading, desired, turn / 2);
                    var delta = (v - Direction(mid) * speed) * 15;
                    var t = Math.Clamp(-Vec.Dot(p, delta) / Math.Max(1, delta.LengthSquared()), 0, 1);
                    margin = Math.Min(margin, Math.Sqrt((p + delta * t).LengthSquared()) - clearance);
                    p += delta;
                    heading = MeasureUtils.MoveAngleTowards(heading, desired, turn);
                }
            }
            return margin;
        }
        double intended = Margin(course);
        if (intended >= 0) return course;
        if (inbound)
        {
            // Pass a screening hull on the nearest clear course. A full
            // reversal here would abandon the run before the salvo.
            double best = course;
            for (int delta = 5; delta <= 45; delta += 10)
            {
                double left = MeasureUtils.NormalizeAngle(course - delta);
                double right = MeasureUtils.NormalizeAngle(course + delta);
                double port = Margin(left), starboard = Margin(right);
                if (Math.Max(port, starboard) <= intended) continue;
                best = port > starboard ? left : right;
                intended = Math.Max(port, starboard);
                if (intended >= 0) break;
            }
            return best;
        }
        double other = MeasureUtils.NormalizeAngle(boat.headingDeg +
            (MeasureUtils.NormalizeAngle(course - boat.headingDeg) < 180 ? -150 : 150));
        return Margin(other) > intended + 5 ? other : course;
    }

    // Stagger boats across the course instead of making every tube pass the
    // same point in a long line. Close to release, solve each boat's own arc.
    void SteerWave(List<ShipLog> boats, double knots, Vec advance, int flank, double spread = 1)
    {
        var forward = Vec.Normalize(advance);
        var lateral = new Vec(forward.Y, -forward.X);
        for (int i = 0; i < boats.Count; i++)
        {
            var boat = boats[i];
            var offset = i == 0 ? default : Offset(boats[0], boat);
            int rank = (i + 1) / 2;
            var slot = advance + lateral * (flank * (i % 2 == 1 ? 1 : -1) * 260 * rank * spread) - forward * (120 * rank * spread);
            var goal = slot - offset;
            boat.desiredHeadingDeg = Bearing(goal);
            boat.desiredSpeedKnots = Math.Min(boat.GetMaxSpeedKnots(),
                Math.Min(knots + 2, Math.Sqrt(goal.LengthSquared()) / YardsPerSecond(120)));
        }
    }

    void PlanWaves(ShipLog controller, List<ShipLog> group, ShipLog support, TorpedoManeuverState state, DateTime now)
    {
        state.waves ??= BuildWaves(controller, group);
        if (!state.HasDetachedWaves) state.rallyPoint = controller.position.Clone();
        var live = group.ToDictionary(s => s.objectId);
        bool night = NavalGameState.Instance.scenarioState.GetSunPosition(controller.position).GetDayNightLevel() == DayNightLevel.Night;
        int limit = night ? 2 : 1;
        int active = state.waves.Count(w => w.Detached && w.orders.mode == TorpedoManeuver.TorpedoAttack);
        if (now >= state.nextWaveAt) state.nextWaveAt = default;
        bool staging = false, searching = false;
        bool withdrawing = state.MustWithdraw(group);
        var holding = new List<(List<ShipLog> ships, int index)>();
        Approach? preparation = null;
        for (int i = 0; i < state.waves.Count; i++)
        {
            var wave = state.waves[i];
            var orders = wave.orders;
            wave.shipIds.RemoveAll(id => !live.ContainsKey(id));
            if (wave.shipIds.Count == 0)
            {
                wave.recovered = true;
                continue;
            }
            var boats = wave.shipIds.Select(id => live[id]).ToList();
            var lead = boats[0];
            int flank = i % 2 == 0 ? 1 : -1;
            double knots = Math.Max(1, boats.Min(s => s.GetMaxSpeedKnots()) - 2);
            orders.needsPlan = false;
            if (wave.recovered)
            {
                if (orders.mode == TorpedoManeuver.Withdraw)
                {
                    var course = WithdrawalDirection(lead, orders, ContactsFrom(lead));
                    SteerEscape(boats, knots, course);
                    continue;
                }
                holding.Add((boats, i));
                continue;
            }
            if (!wave.departed && (active >= limit || state.nextWaveAt > now))
            {
                // Only the next wave stages. Keep later reserves on screen.
                orders.Set(staging ? TorpedoManeuver.Screen : TorpedoManeuver.PrepareAttack,
                    now, staging ? null : state.orderedTargetId);
                staging = true;
                holding.Add((boats, i));
                continue;
            }
            var contacts = ContactsFrom(lead);
            if (wave.Detached && orders.mode == TorpedoManeuver.BreakAway &&
                (now >= orders.retryAt || ((now - orders.since).TotalMinutes >= 2 &&
                    (contacts.Count == 0 || contacts[0].distance > 3500))))
                orders.Set(TorpedoManeuver.Regroup, now);
            if (wave.Detached && orders.mode == TorpedoManeuver.Regroup)
            {
                if (withdrawing)
                {
                    // Finished batches can leave while later batches are still
                    // attacking. Do not park them at the old waiting stations.
                    wave.recovered = true;
                    orders.Set(TorpedoManeuver.Withdraw, now);
                    var course = WithdrawalDirection(lead, orders, contacts);
                    SteerEscape(boats, knots, course);
                    continue;
                }
                var home = Rally(lead, controller, support, state);
                if (home.LengthSquared() > 1200 * 1200)
                {
                    SteerWave(boats, knots, home, flank);
                    continue;
                }
                wave.recovered = true;
                orders.Set(TorpedoManeuver.Screen, now);
                holding.Add((boats, i));
                continue;
            }

            if (!wave.departed)
            {
                orders.independent = state.independent;
                orders.withdrawalPoint = state.withdrawalPoint;
                orders.withdrawalCourseDeg = state.withdrawalCourseDeg;
                orders.threatBearingDeg = state.threatBearingDeg;
                orders.objectivePosition = state.objectivePosition;
                orders.order = state.order;
                orders.orderedTargetId = state.orderedTargetId;
                orders.playerDirected = state.playerDirected;
            }
            if (orders.mode != TorpedoManeuver.BreakAway)
            {
                orders.attackScore = orders.expectedDamageFraction = 0;
                var position = support == null ? default : Offset(lead, support);
                bool committed = DecideRun(lead, boats, support, position, contacts, orders,
                    YardsPerSecond(knots), now, state.NextAttackWaypoint != null, out var run);
                if (orders.attackScore >= state.attackScore)
                {
                    state.attackScore = orders.attackScore;
                    state.expectedDamageFraction = orders.expectedDamageFraction;
                }
                if (committed)
                {
                    if (!wave.departed)
                    {
                        state.BeginSortie(controller, group.Count);
                        wave.departed = true;
                        state.nextWaveAt = now.AddSeconds(night ? 60 : 120);
                        active++;
                    }
                    SteerAttack(boats, knots, flank, run.Value, orders, contacts);
                    continue;
                }
                if (orders.mode == TorpedoManeuver.PrepareAttack) preparation ??= run;
                if (orders.mode == TorpedoManeuver.Search) searching = true;
            }
            if (!wave.departed)
            {
                // No feasible solution for a one-shot order. Do not retry it forever.
                if (orders.mode == TorpedoManeuver.BreakAway)
                {
                    wave.recovered = true;
                    orders.Set(TorpedoManeuver.Screen, now);
                }
                holding.Add((boats, i));
                continue;
            }
            var escape = withdrawing ? WithdrawalDirection(lead, orders, contacts) :
                contacts.Count > 0 ? -contacts[0].position : Rally(lead, controller, support, state);
            SteerEscape(boats, knots, escape);
            orders.needsPlan = false;
        }

        var current = state.waves.FirstOrDefault(w => w.Detached && w.orders.mode == TorpedoManeuver.TorpedoAttack)
            ?? state.waves.FirstOrDefault(w => w.Detached);
        state.sortieLeaderId = current?.shipIds[0];
        if (current != null)
        {
            state.Set(current.orders.mode, now, current.orders.targetId);
            foreach (var (boats, index) in holding)
            {
                var home = Rally(boats[0], controller, support, state);
                // Preserve separate waiting stations so later waves do not
                // form up behind a boat already on its run.
                double depth = state.waves[index].orders.mode == TorpedoManeuver.PrepareAttack ? 600 : 1050 + 450 * index;
                var station = home - Direction(controller.headingDeg) * depth;
                SteerWave(boats, Math.Max(1, boats.Min(s => s.GetMaxSpeedKnots()) - 2), station, 1);
            }
            if (controller.IsTorpedoCraft()) return;
        }
        else if (state.waves.Any(w => w.departed) || state.waves.All(w => w.recovered))
        {
            state.retryAt = state.waves.Max(w => w.orders.retryAt);
            state.waves = null;
            state.rallyPoint = null;
            state.nextWaveAt = default;
            state.FinishSortie(now, group);
            if (state.mode != TorpedoManeuver.Withdraw && now < state.retryAt)
                state.Set(TorpedoManeuver.Regroup, now);
        }
        else
        {
            // Until the first departure, normal formation control and firing
            // still apply. Rebuild from the live roster at the next decision.
            state.waves = null;
            state.rallyPoint = null;
            state.Set(preparation != null || state.order == TorpedoManeuverOrder.PrepareAttack
                ? TorpedoManeuver.PrepareAttack : searching ? TorpedoManeuver.Search : TorpedoManeuver.Screen,
                now, preparation?.target.ship.objectId);
        }
        var stationOrigin = support == null ? default : Offset(controller, support);
        var local = ContactsFrom(controller);
        if (!MissionHelm(controller, state, local, now))
            Screen(controller, support, stationOrigin, local, state, preparation,
                YardsPerSecond(Math.Max(0, controller.GetMaxSpeedKnots() - 2)));
        if (state.mode == TorpedoManeuver.Regroup) state.speedLimit = Math.Min(12, group.Min(s => s.GetMaxSpeedKnots()) * .65);
        state.needsPlan = false;
    }
}
