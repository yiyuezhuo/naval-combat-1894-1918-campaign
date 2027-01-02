using System;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

public enum LinePhase { Cruising, Deploying, Engaging }

public class BattleLine
{
    public List<string> leaderIds = new();
    public LinePhase phase;
    public double course;
    public double plannedSpeed;
    public double deploymentHeading;
    public DateTime turnStarted;
    public DateTime deploymentEnds;
    public List<LatLon> track = new(); // Newest first, shared across all division leaders.
}

public partial class NavalGameState
{
    static Vec Axis(double heading)
    {
        var angle = heading * Math.PI / 180;
        return new Vec(Math.Sin(angle), Math.Cos(angle));
    }

    static Vec Offset(LatLon from, LatLon to)
    {
        var frame = new MeasureUtils.LocalProjection(from.LatDeg, from.LonDeg);
        return new Vec(frame.LongitudeToX(to.LonDeg), frame.LatitudeToY(to.LatDeg));
    }

    static string LineAssignment(ShipLog ship)
    {
        for (var g = ((IShipGroupMember)ship).GetParentGroup(); g != null; g = ((IShipGroupMember)g).GetParentGroup())
            if (!string.IsNullOrEmpty(g.battleLineId)) return g.battleLineId;
        return null;
    }

    static bool CanCombine(ShipLog a, ShipLog b)
    {
        var assignment = LineAssignment(a);
        if (assignment != LineAssignment(b)) return false;
        if (assignment != null) return true;
        return a.shipClass.type == b.shipClass.type && Distance(a, b) <= 8000 &&
            Math.Abs(a.shipClass.speedKnots - b.shipClass.speedKnots) <= 5 &&
            MeasureUtils.GetPositiveAngleDifference(a.headingDeg, b.headingDeg) <= 40;
    }

    static ShipLog Lead(string id) => EntityManager.Instance.GetOnMapShipLog(id);

    // Form connected groups, so the rear of an already extended battle line need
    // not be within signalling distance of its van. Only unassigned roots compete.
    static void FormLines(FleetCommand command, List<ShipLog> free)
    {
        while (free.Count > 0)
        {
            var block = new List<ShipLog> { free[0] };
            free.RemoveAt(0);
            for (int i = 0; i < block.Count; ++i)
                for (int j = free.Count - 1; j >= 0; --j)
                    if (CanCombine(block[i], free[j]))
                    {
                        block.Add(free[j]);
                        free.RemoveAt(j);
                    }
            if (block.Count < 2)
            {
                var ship = block[0];
                foreach (var existing in command.lines)
                {
                    var rear = Lead(existing.leaderIds.Last());
                    if (!CanCombine(rear, ship) || Vec.Dot(Offset(rear.position, ship.position), Axis(rear.headingDeg)) > -500) continue;
                    existing.leaderIds.Add(ship.objectId);
                    break;
                }
                continue;
            }
            var lead = block[0];
            var fore = Axis(lead.headingDeg);
            var across = Axis(lead.headingDeg + 90);
            double Projection(ShipLog s, Vec axis) => Vec.Dot(Offset(lead.position, s.position), axis);
            double Span(Vec axis) => block.Max(s => Projection(s, axis)) - block.Min(s => Projection(s, axis));
            bool abreast = Span(across) > Span(fore);
            var ordered = block.OrderByDescending(s => Projection(s, abreast ? across : fore)).ToList();
            command.lines.Add(new BattleLine
            {
                leaderIds = ordered.Select(s => s.objectId).ToList(),
                course = abreast ? lead.headingDeg : ordered[0].headingDeg,
                phase = abreast ? LinePhase.Cruising : LinePhase.Engaging,
            });
        }
    }

    static void Deploy(BattleLine line, ShipLog threat, DateTime now)
    {
        var first = Lead(line.leaderIds[0]);
        var last = Lead(line.leaderIds.Last());
        // The more distant wing gives the columns room to turn without crossing
        // the enemy van. Each division turns at its own head, keeping its internal chain.
        if (Distance(first, threat) < Distance(last, threat))
        {
            line.leaderIds.Reverse();
            (first, last) = (last, first);
        }
        line.course = Bearing(last.position, first.position);
        line.phase = LinePhase.Deploying;
        line.deploymentHeading = first.headingDeg;
        line.turnStarted = now;
        line.deploymentEnds = now.AddMinutes(7);
        first.AddStringLog("Deploying into line of battle.");
    }

    static double BattleCourse(ShipLog van, ShipLog enemy, double previous, bool pursuing, double desired)
    {
        double range = Distance(van, enemy);
        double bearing = Bearing(van.position, enemy.position);
        // Steer into the chosen band, then present the broadside. Shorter
        // ranged lines need a steeper approach over a smaller distance.
        double scale = Math.Max(35, desired / (pursuing && range > desired ? 145 : 65));
        double angle = Math.Clamp(90 - (range - desired) / scale, 0, 120);
        double sign = MeasureUtils.NormalizeAngle(bearing - previous) < 180 ? -1 : 1;
        return MeasureUtils.MoveAngleTowards(previous, MeasureUtils.NormalizeAngle(bearing + angle * sign), 12);
    }

    // The wake is measured in yards, so changes of speed do not move the turning
    // point. Seed it from the actual deployment and retain only one line length.
    static void RecordTrack(BattleLine line, List<ShipLog> heads, double length)
    {
        var path = line.track;
        if (path.Count == 0) path.AddRange(heads.Select(s => s.position.Clone()));
        if (MeasureUtils.ApproximateDistanceYards(path[0], heads[0].position) >= 80)
            path.Insert(0, heads[0].position.Clone());
        double distance = 0;
        for (int i = 1; i < path.Count; ++i)
        {
            distance += MeasureUtils.ApproximateDistanceYards(path[i - 1], path[i]);
            if (distance < length + 2500) continue;
            path.RemoveRange(i + 1, path.Count - i - 1);
            break;
        }
    }

    // Project a division onto the wake near its assigned station. Aim along
    // the local tangent, not at a future station that may have already turned.
    static (double along, double across, double course) Station(List<LatLon> track, LatLon position, double astern)
    {
        double arc = 0, best = double.PositiveInfinity;
        (double, double, double) result = default;
        for (int i = 1; i < track.Count; ++i)
        {
            var a = track[i - 1];
            var b = track[i];
            var segment = Offset(a, b);
            double length = Math.Sqrt(segment.LengthSquared());
            if (length < .1) continue;
            var axis = segment * (-1 / length);
            var error = Offset(position, a);
            double along = Vec.Dot(error, axis);
            double across = Vec.Dot(error, new Vec(axis.Y, -axis.X));
            double end = i == track.Count - 1 ? double.PositiveInfinity : length;
            double miss = along - Math.Clamp(along, 0, end);
            double cost = across * across + miss * miss + .01 * Math.Pow(arc + along - astern, 2);
            if (cost < best)
            {
                best = cost;
                result = (arc + along - astern, across, Math.Atan2(axis.X, axis.Y) * 180 / Math.PI);
            }
            arc += length;
        }
        return result;
    }

    static void SteerLine(BattleLine line, List<ShipLog> heads, Dictionary<string, List<ShipLog>> divisions,
        HashSet<ShipLog> assigned, DateTime now)
    {
        var members = heads.SelectMany(s => divisions[s.objectId]).ToList();
        line.plannedSpeed = PlannedSpeed(members);
        // Keep a reserve for catching up. An isolated engine failure must not
        // throttle all other divisions while its two-minute grace period runs.
        double speed = Math.Min(line.plannedSpeed, members.Select(s => s.GetMaxSpeedKnots())
            .Where(k => k > line.plannedSpeed - 3).DefaultIfEmpty(line.plannedSpeed).Min());
        if (line.phase != LinePhase.Engaging)
        {
            double course = line.course;
            if (line.phase == LinePhase.Deploying)
            {
                // Limit the wheel to the slowest division's response. Faster
                // divisions otherwise turn across slower neighbours' sterns.
                double rate = Math.Max(.25, heads.Min(h => h.TurnCapForStep(false, 1)));
                course = MeasureUtils.MoveAngleTowards(line.deploymentHeading, line.course,
                    (15 + (now - line.turnStarted).TotalSeconds) * rate);
            }
            for (int i = 0; i < heads.Count; ++i)
            {
                double stagger = line.phase == LinePhase.Deploying ? 5d * i / (heads.Count - 1) : 0;
                var ordered = speed - stagger;
                if (i > 0 && line.phase == LinePhase.Deploying &&
                    MeasureUtils.GetPositiveAngleDifference(course, line.course) < 40)
                {
                    var previous = heads[i - 1];
                    double gap = Distance(heads[i], previous) - Length(previous);
                    if (gap < 690) ordered = Math.Min(ordered, previous.speedKnots + (gap - 690) / 120);
                }
                OrderHelm(heads[i], course, Math.Max(7, ordered), assigned);
            }
            return;
        }

        double Length(ShipLog head) => divisions[head.objectId].Where(s => s != head).Sum(s => s.followDistanceYards);
        RecordTrack(line, heads, heads.Sum(Length) + 800 * heads.Count);
        var track = line.track;
        double astern = -MeasureUtils.ApproximateDistanceYards(heads[0].position, track[0]);
        OrderHelm(heads[0], line.course, speed, assigned);
        for (int i = 1; i < heads.Count; ++i)
        {
            var ship = heads[i];
            var previous = heads[i - 1];
            var length = Length(previous);
            astern += length + 800;
            var (along, across, course) = Station(track, ship.position, astern);
            var correction = Math.Atan2(across, 1100) * 180 / Math.PI;
            var desired = course + Math.Clamp(correction, -32, 32);
            double gap = Distance(ship, previous) - length;
            double knots = speed + Math.Clamp(along / 240, -4, 3);
            knots = Math.Min(knots, previous.speedKnots + (gap - 740) / 200);
            OrderHelm(ship, desired, Math.Max(5, knots), assigned);
        }
    }

    static void CoordinateLines(FleetCommand command, Dictionary<string, List<ShipLog>> divisions,
        List<ShipLog> contacts, DateTime now, bool planning, HashSet<ShipLog> assigned, HashSet<ShipLog> core)
    {
        var eligible = divisions.Keys.Select(Lead).Where(lead => (core?.Contains(lead) ?? Capital(lead)) &&
            lead.torpedoManeuver == null && LineAssignment(lead) != "Independent" &&
            divisions[lead.objectId].All(s => (core == null ? Capital(s) : Cruiser(s)) &&
                UnderFleetOrders(s) && s.controlMode != ControlMode.RelativeToTarget)).ToList();
        var free = new List<ShipLog>(eligible);
        foreach (var line in command.lines)
        {
            if (line.leaderIds.Count > 0 && !eligible.Contains(Lead(line.leaderIds[0]))) line.track.Clear();
            line.leaderIds.RemoveAll(id => !eligible.Contains(Lead(id)));
            if (line.leaderIds.Count < 2) continue;
            foreach (var id in line.leaderIds) free.Remove(Lead(id));
        }
        command.lines.RemoveAll(l => l.leaderIds.Count < 2);
        FormLines(command, free);
        bool fallingBack = command.disengagingSince.HasValue;
        double away = MeasureUtils.NormalizeAngle(command.threatBearing + 180);
        var targets = contacts.Where(s => s.shipClass.type == ShipType.Battleship).ToList();
        if (targets.Count == 0) targets = contacts.Where(Capital).ToList();
        if (targets.Count == 0) targets = contacts.Where(s => s.shipClass.type == ShipType.ArmoredCruiser).ToList();
        if (targets.Count == 0) targets = contacts.Where(Cruiser).ToList();
        if (targets.Count == 0) targets = contacts.Where(s => s.shipClass.IsCombatShip()).ToList();
        foreach (var line in command.lines)
        {
            var van = Lead(line.leaderIds[0]);
            var enemy = Nearest(van, targets);
            if (!fallingBack && line.phase == LinePhase.Cruising && enemy != null && Distance(van, enemy) < 24500)
                Deploy(line, enemy, now);
            if (line.phase == LinePhase.Deploying && now >= line.deploymentEnds)
            {
                line.phase = LinePhase.Engaging;
                line.track.Add(van.position.Clone());
                line.track.Add(Ahead(van.position, line.course + 180, Distance(van, Lead(line.leaderIds.Last()))));
            }
            if (planning && fallingBack)
                line.course = MeasureUtils.MoveAngleTowards(line.course, away, 30);
            else if (planning && enemy != null && line.phase == LinePhase.Engaging)
            {
                var engagement = new GunEngagement(line.leaderIds.SelectMany(id => divisions[id]), enemy);
                line.course = BattleCourse(van, enemy, line.course, command.openingAssessments >= 2, engagement.preferred);
            }
            SteerLine(line, line.leaderIds.Select(Lead).ToList(), divisions, assigned, now);
        }
        if (!fallingBack) return;
        // Divisions outside a line have no shared wake.
        foreach (var (id, members) in divisions)
        {
            var lead = Lead(id);
            if (assigned.Contains(lead) || !(command.cruiserForce ? Gunship(lead) : Capital(lead)) ||
                lead.torpedoManeuver != null || !members.All(UnderFleetOrders)) continue;
            double course = planning ? MeasureUtils.MoveAngleTowards(lead.headingDeg, away, 30) : lead.desiredHeadingDeg;
            OrderHelm(lead, course, PlannedSpeed(members), assigned);
        }
    }
}
