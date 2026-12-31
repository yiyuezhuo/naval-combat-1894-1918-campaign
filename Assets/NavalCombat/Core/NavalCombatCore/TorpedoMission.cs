using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Serialization;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

public enum TorpedoMission { Automatic, Screen, IndependentAttack }

public sealed partial class TorpedoManeuverState
{
    public const int ObjectiveRadiusYards = 2500;
    public const int AttackStartScore = 70;
    public const int AttackContinueScore = 45;

    // The mission survives tactical orders, a change of leader, and a save.
    // Never use the ordinary helm route as the source of mission waypoints.
    public TorpedoMission mission;
    public string pausedScreenTargetId;
    public List<LatLon> missionRoute = new();
    public LatLon objectivePosition, rallyPosition;
    public bool repeatAttack = true;
    public int routeIndex, searchLeg;
    public LatLon lastContactPosition, sortieOrigin;
    public DateTime lastContactAt;
    // An exit is a transit point. Beyond it, retain the outbound course
    // even if the contacts that triggered the withdrawal disappear.
    public LatLon withdrawalPoint;
    public double withdrawalCourseDeg = -1;
    public double outboundCourseDeg = -1;
    public bool passedExit;
    public bool sortieStarted, surpriseLost;
    public int sortieStrength;
    public bool independent;
    [XmlIgnore] public TorpedoMission EffectiveMission => mission == TorpedoMission.Automatic
        ? (independent ? TorpedoMission.IndependentAttack : TorpedoMission.Screen) : mission;

    // The controller owns the ingress route, including when boats sortie in waves.
    // Keep the cursor intact on an early attack. A skipped leg was not visited.
    [XmlIgnore] public LatLon NextAttackWaypoint =>
        EffectiveMission == TorpedoMission.IndependentAttack && !sortieStarted && routeIndex < missionRoute.Count &&
        (order is TorpedoManeuverOrder.Automatic or TorpedoManeuverOrder.PrepareAttack) &&
        (mode is TorpedoManeuver.Search or TorpedoManeuver.PrepareAttack or TorpedoManeuver.Screen)
            ? missionRoute[routeIndex] : null;

    internal const int WaypointRadiusYards = 450;
    const int WaypointRadiusSquared = WaypointRadiusYards * WaypointRadiusYards;

    double WaypointRangeSquared(ShipLog controller) => NextAttackWaypoint is LatLon point
        ? MeasureUtils.ApproximateDistanceSquaredYards(controller.position, point) : double.PositiveInfinity;

    internal bool NeedsWaypointUpdate(ShipLog controller, DateTime now)
    {
        // A fast division can cross the entire circle between helm ticks.
        // Correct the approach more often near a turn or a crossing patrol.
        double rangeSquared = WaypointRangeSquared(controller);
        return rangeSquared <= WaypointRadiusSquared ||
            (rangeSquared < 2500 * 2500 && (now - plannedAt).TotalSeconds >= 30);
    }

    internal void AdvanceWaypoints(ShipLog controller)
    {
        while (WaypointRangeSquared(controller) <= WaypointRadiusSquared) routeIndex++;
    }

    internal void BeginSortie(ShipLog controller, int strength)
    {
        if (!independent || sortieStarted) return;
        sortieStarted = true;
        ResetExit();
        sortieOrigin = controller.position.Clone();
        sortieStrength = strength;
    }

    void ResetExit()
    {
        passedExit = false;
        outboundCourseDeg = -1;
    }

    internal bool MustWithdraw(List<ShipLog> boats)
    {
        if (!independent || !sortieStarted) return false;
        if (!repeatAttack || boats.Count * 3 <= sortieStrength * 2) return true;
        double strength = boats.Sum(s => Math.Max(0, s.shipClass.damagePoint - s.damagePoint)) /
            Math.Max(1d, boats.Sum(s => s.shipClass.damagePoint));
        return strength < .6 || !boats.Any(s => s.torpedoSectorStatus.GetAmmunitionMagazinePlusLoaded() > 0 &&
            s.torpedoSectorStatus.mountStatus.Any(m => m.IsOperational()));
    }

    internal void StartWithdrawal(DateTime now)
    {
        waves = null;
        sortieLeaderId = null;
        rallyPoint = null;
        salvoUntil = retryAt = nextWaveAt = default;
        sortieStarted = false;
        independent = true;
        Set(TorpedoManeuver.Withdraw, now);
    }

    internal void FinishSortie(DateTime now, List<ShipLog> boats)
    {
        Recover(now);
        if (MustWithdraw(boats))
        {
            StartWithdrawal(now);
            return;
        }
        if (!sortieStarted) return;
        sortieStarted = false;
        if (!independent) return;
        sortieOrigin = null;
        lastContactPosition = null;
        routeIndex = searchLeg = 0;
        Set(TorpedoManeuver.Search, now);
    }
}

internal sealed partial class TorpedoBoatPlanner
{
    static Vec Offset(ShipLog from, LatLon point)
    {
        var (km, bearing) = MeasureStats.Approximation.CalculateDistanceKmAndBearingDeg(
            from.position.LatDeg, from.position.LonDeg, point.LatDeg, point.LonDeg);
        return Direction(bearing) * (km * 1000 * MeasureUtils.meterToYard);
    }

    // Approach the next point at a speed that allows the next helm tick to
    // capture it. A dead stop is intentional at a completed search or rally.
    static void Navigate(ShipLog lead, TorpedoManeuverState state, Vec goal, double radius)
    {
        var yards = Math.Sqrt(goal.LengthSquared());
        if (yards > radius) lead.desiredHeadingDeg = Bearing(goal);
        state.speedLimit = yards <= radius ? 0 : Math.Max(4, yards / YardsPerSecond(120));
    }

    static void Search(ShipLog lead, TorpedoManeuverState state, DateTime now)
    {
        const double radius = TorpedoManeuverState.WaypointRadiusYards;
        if (state.NextAttackWaypoint is LatLon waypoint)
        {
            lead.desiredHeadingDeg = Bearing(Offset(lead, waypoint));
            return;
        }
        if (state.lastContactPosition != null)
        {
            var last = Offset(lead, state.lastContactPosition);
            if ((now - state.lastContactAt).TotalMinutes < 10 && last.LengthSquared() > radius * radius)
            {
                Navigate(lead, state, last, radius);
                return;
            }
            state.lastContactPosition = null;
        }
        // One bounded sweep of the designated area. With neither orders nor
        // intelligence, retain the existing route/course, never look up enemies.
        if (state.objectivePosition == null) return;
        var center = Offset(lead, state.objectivePosition);
        while (state.searchLeg < 6)
        {
            var goal = state.searchLeg is 0 or 5 ? center : center + Direction(90 * (state.searchLeg - 1)) * 1400;
            if (goal.LengthSquared() > radius * radius)
            {
                Navigate(lead, state, goal, radius);
                return;
            }
            state.searchLeg++;
        }
        state.speedLimit = 0;
    }

    // A heading is latched once per sortie. Do not reverse to chase an
    // overshot exit, or adopt a new direction each time visibility changes.
    static Vec WithdrawalDirection(ShipLog lead, TorpedoManeuverState state, List<Contact> contacts)
    {
        var point = state.withdrawalPoint;
        var toExit = point == null ? default : Offset(lead, point);
        if (state.outboundCourseDeg < 0)
        {
            state.outboundCourseDeg = state.withdrawalCourseDeg >= 0 ? state.withdrawalCourseDeg
                : toExit.LengthSquared() > 1 ? Bearing(toExit)
                : state.threatBearingDeg >= 0 ? MeasureUtils.NormalizeAngle(state.threatBearingDeg + 180)
                : state.objectivePosition != null ? Bearing(-Offset(lead, state.objectivePosition))
                : lead.headingDeg;
        }
        var outbound = Direction(state.outboundCourseDeg);
        if (point == null || toExit.LengthSquared() <= 800 * 800 || Vec.Dot(toExit, outbound) <= 0)
            state.passedExit = true;
        var course = state.passedExit ? outbound : Vec.Normalize(toExit);
        foreach (var contact in contacts)
        {
            if (contact.distance > 3500) break;
            // Only divert for a ship ahead. A pursuer astern does not pull
            // the division back toward the anchorage.
            var toward = Vec.Normalize(contact.position);
            if (Vec.Dot(course, toward) < .65) continue;
            var tangent = new Vec(toward.Y, -toward.X);
            if (Vec.Dot(tangent, course) < 0) tangent = -tangent;
            return tangent;
        }
        return course;
    }

    static void Withdraw(ShipLog controller, TorpedoManeuverState state, List<Contact> contacts)
    {
        controller.desiredHeadingDeg = Bearing(WithdrawalDirection(controller, state, contacts));
        // Use normal formation cruising speed through and beyond the exit.
        state.speedLimit = double.PositiveInfinity;
    }

    static void ReturnToRally(ShipLog controller, TorpedoManeuverState state, List<Contact> contacts)
    {
        var rally = state.rallyPosition ?? state.sortieOrigin;
        if (rally == null) return;
        var goal = Offset(controller, rally);
        // Do not turn back through an observed hostile formation to get home.
        foreach (var contact in contacts)
        {
            if (contact.distance > 3500) break;
            if (Vec.Dot(goal, contact.position) <= 0) continue;
            var away = -Vec.Normalize(contact.position);
            var side = new Vec(away.Y, -away.X);
            goal = away * 1800 + side * (Vec.Dot(goal, side) >= 0 ? 2400 : -2400);
            break;
        }
        Navigate(controller, state, goal, 500);
    }

    static bool MissionHelm(ShipLog controller, TorpedoManeuverState state, List<Contact> contacts, DateTime now)
    {
        if (!state.independent) return false;
        if (state.mode == TorpedoManeuver.Search)
        {
            Search(controller, state, now);
            return true;
        }
        // Start turning toward open water as soon as the final run breaks
        // off. Fleeing directly away from a picket can lead straight inland.
        if (state.mode == TorpedoManeuver.Withdraw ||
            (state.mode == TorpedoManeuver.BreakAway && state.sortieStarted && !state.repeatAttack))
        {
            Withdraw(controller, state, contacts);
            return true;
        }
        if (state.mode == TorpedoManeuver.Rally || state.mode == TorpedoManeuver.Regroup ||
            (state.mode == TorpedoManeuver.BreakAway && contacts.Count == 0))
        {
            ReturnToRally(controller, state, contacts);
            if (state.mode == TorpedoManeuver.Regroup) state.speedLimit = Math.Min(12, state.speedLimit);
            return true;
        }
        if (!controller.IsTorpedoCraft() && state.sortieLeaderId != null)
        {
            // Cover the boats at the rendezvous instead of joining their run.
            ReturnToRally(controller, state, contacts);
            return true;
        }
        return false;
    }
}
