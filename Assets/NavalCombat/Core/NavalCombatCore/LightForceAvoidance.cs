using System;
using System.Collections.Generic;
using System.Linq;
using Vec = NavalCombatCore.DoubleVector2;

namespace NavalCombatCore;

public partial class ShipLog
{
    // Division heads retain the unmodified tactical order through a short turn.
    public ScreenAvoidance avoidance;
}

public enum AvoidancePhase { Guard, Emergency, Recover }

public sealed class ScreenAvoidance
{
    public AvoidancePhase phase;
    public double formationCourse;
    public double orderedCourse;
    public DateTime clearAfter;

    internal ScreenAvoidance Copy() => (ScreenAvoidance)MemberwiseClone();
}

public partial class NavalGameState
{
    const double LookAheadSeconds = 300;
    static double YardsPerSecond(double knots) => knots * MeasureUtils.navalMileToYard / 3600;

    static bool Cruiser(ShipLog s) => s.shipClass?.type is ShipType.ArmoredCruiser or ShipType.LightCruiser;
    static Vec Motion(ShipLog s) => Axis(s.headingDeg) * YardsPerSecond(s.speedKnots);

    // Shared local, constant-velocity CPA for formation safety and cruiser interception.
    static (double seconds, double yards) ClosestApproach(Vec offset, Vec relativeVelocity)
    {
        double squared = relativeVelocity.LengthSquared();
        double seconds = squared < 1e-6 ? 0 :
            Math.Clamp(-Vec.Dot(offset, relativeVelocity) / squared, 0, LookAheadSeconds);
        return (seconds, Math.Sqrt((offset + relativeVelocity * seconds).LengthSquared()));
    }

    readonly struct LightContact
    {
        public readonly ShipLog ship;
        public readonly Vec velocity;
        public readonly double caution, danger, reach;

        public LightContact(ShipLog target)
        {
            ship = target;
            velocity = Motion(target);
            // Only class data and observed motion. A slow long-range setting
            // cannot cover its full catalogue range during a short encounter.
            reach = 0;
            var sector = target.shipClass.torpedoSector;
            if (sector != null && sector.mountLocationRecords.Count > 0)
                foreach (var setting in sector.torpedoSettings)
                    if (setting.speedKnots > 0 && setting.rangeYards > 0)
                        reach = Math.Max(reach, Math.Min(setting.rangeYards, YardsPerSecond(setting.speedKnots) * 420));

            (double alert, double close) = target.shipClass.type switch
            {
                ShipType.ArmoredCruiser => (12000, 6000),
                ShipType.LightCruiser => (10000, 5000),
                ShipType.Destroyer => (12000, 6000),
                _ => (8000, 4000)
            };
            if (target.IsTorpedoCraft())
                close = Math.Clamp(reach + 1500, 2500, close + 1500);
            danger = Math.Max(close, .85 * reach);
            caution = Math.Max(alert, danger + 3500);
        }
    }

    readonly struct Encounter
    {
        public readonly Vec offset;
        public readonly LightContact contact;
        public readonly double approach;

        public Encounter(Vec position, LightContact target)
        {
            offset = position;
            contact = target;
            // A retiring ship is much less dangerous than an inbound sortie.
            approach = Math.Clamp(1 - Vec.Dot(Vec.Normalize(position), target.velocity) / 18, .3, 1.8);
        }

        public double Risk(Vec velocity, ref bool urgent)
        {
            Vec relative = contact.velocity - velocity;
            var (time, distance) = ClosestApproach(offset, relative);
            if (distance >= contact.caution) return 0;
            double end = Math.Sqrt((offset + relative * LookAheadSeconds).LengthSquared());
            double span = contact.caution - contact.danger;
            double depth = (contact.caution - distance) / span;
            double lingering = Math.Max(0, (contact.caution - end) / span);
            if (time <= 120 && distance < contact.danger && (time > 0 || end < contact.danger))
                urgent = true;
            // Even when the closest point is now, reward courses that open
            // the range. The extra inner cost discourages crossing a launch lane.
            double launch = Math.Max(0, (contact.reach - distance) / 2500);
            return approach * (depth * depth + .65 * lingering * lingering + 2 * launch * launch);
        }
    }

    static void GuardDivisions(FleetCommand command, Dictionary<string, List<ShipLog>> divisions, List<ShipLog> contacts,
        DateTime now, HashSet<ShipLog> assigned, bool planning)
    {
        var lights = new List<LightContact>();
        var heavy = new List<ShipLog>();
        foreach (var ship in contacts)
        {
            if (ship.IsTorpedoCraft() || Cruiser(ship)) lights.Add(new LightContact(ship));
            else if (Capital(ship)) heavy.Add(ship);
        }
        var threats = new List<Encounter>();
        // Abreast divisions must not choose opposite sides of the same screen.
        // Use a single turn until deployment finishes. In column the divisions
        // follow the actual wake, with a local override for a threatened rear.
        var parallel = new HashSet<string>();
        foreach (var line in command.lines)
        {
            if (line.phase == LinePhase.Engaging) continue;
            var van = Lead(line.leaderIds[0]);
            Protect(van, line.leaderIds.SelectMany(id => divisions[id]).ToList());
            foreach (var id in line.leaderIds)
            {
                parallel.Add(id);
                var head = Lead(id);
                if (head == van) continue;
                head.avoidance = van.avoidance?.Copy();
                OrderHelm(head, van.desiredHeadingDeg, head.desiredSpeedKnots, assigned);
            }
        }
        foreach (var (id, members) in divisions)
        {
            var lead = Lead(id);
            if (parallel.Contains(id) || !Capital(lead) || lead.torpedoManeuver != null ||
                !members.All(s => Capital(s) && UnderFleetOrders(s))) continue;
            Protect(lead, members);
        }

        void Protect(ShipLog lead, List<ShipLog> members)
        {
            var state = lead.avoidance;
            double normal = planning || assigned.Contains(lead) ? lead.desiredHeadingDeg :
                state?.formationCourse ?? lead.desiredHeadingDeg;
            double speed = YardsPerSecond(Math.Max(lead.speedKnots, lead.desiredSpeedKnots));
            threats.Clear();
            // Check every division including the centre and rear. Sample all
            // hulls in that division, but change only its head's helm.
            foreach (var member in members)
                foreach (var target in lights)
                {
                    Vec delta = Offset(member.position, target.ship.position);
                    double radius = target.caution + LookAheadSeconds * (speed + YardsPerSecond(Math.Abs(target.ship.speedKnots)));
                    if (delta.LengthSquared() <= radius * radius)
                        threats.Add(new Encounter(delta, target));
                }

            double Exposure(double course, out bool emergency)
            {
                double worst = 0, sum = 0;
                emergency = false;
                Vec velocity = Axis(course) * speed;
                foreach (var threat in threats)
                {
                    double cost = threat.Risk(velocity, ref emergency);
                    worst = Math.Max(worst, cost);
                    sum += cost;
                }
                // A distant mass of boats should not by itself drive the
                // battle line out of action. Cap crowding at one extra peak.
                return worst + Math.Min(worst, .35 * sum / members.Count);
            }

            double risk = Exposure(normal, out bool urgent);
            bool careful = urgent || risk >= .45;
            if (!careful && state == null) return;
            double previous = state?.orderedCourse ?? lead.headingDeg;
            double ordered;
            double selected = normal;
            if (careful)
            {
                // Keep the broadside when equally safe, favour the wake and
                // penalize changing tack. The physical turn rate still applies.
                var enemy = Nearest(lead, heavy);
                double bearing = enemy == null ? 0 : Bearing(lead.position, enemy.position);
                double best = double.PositiveInfinity;
                int limit = urgent ? 90 : risk >= 1.5 ? 60 : 30;
                for (int delta = -limit; delta <= limit; delta += 15)
                {
                    double heading = MeasureUtils.NormalizeAngle(normal + delta);
                    double cost = delta == 0 ? risk : Exposure(heading, out _);
                    double turn = MeasureUtils.GetPositiveAngleDifference(previous, heading);
                    double aspect = Math.Cos((heading - bearing) * Math.PI / 180);
                    cost += .00012 * delta * delta + .003 * turn + (enemy == null ? 0 : .15 * aspect * aspect);
                    if (cost < best) (best, selected) = (cost, heading);
                }
            }
            if (MeasureUtils.GetPositiveAngleDifference(selected, normal) > .1)
            {
                state ??= lead.avoidance = new ScreenAvoidance();
                state.phase = urgent ? AvoidancePhase.Emergency : AvoidancePhase.Guard;
                state.clearAfter = now.AddSeconds(45);
                ordered = MeasureUtils.MoveAngleTowards(previous, selected, urgent ? 75 : 30);
            }
            else if (state == null) return;
            else if (now < state.clearAfter && !urgent)
                ordered = previous;
            else
            {
                state.phase = AvoidancePhase.Recover;
                ordered = MeasureUtils.MoveAngleTowards(previous, normal, 12);
                if (MeasureUtils.GetPositiveAngleDifference(ordered, normal) < .1)
                    lead.avoidance = null;
            }
            state.formationCourse = normal;
            state.orderedCourse = ordered;
            OrderHelm(lead, ordered, lead.desiredSpeedKnots, assigned);
        }
    }
}
