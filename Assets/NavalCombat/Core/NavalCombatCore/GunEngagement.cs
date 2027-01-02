using System;
using System.Collections.Generic;
using System.Linq;
using Record = NavalCombatCore.LowLevelCoursePlanner.ExtrapolatedRecord;

namespace NavalCombatCore;

// One division against one observed opponent for one planning cycle. Stations,
// fleet helms and independent tactical searches use the same range policy.
internal sealed class GunEngagement
{
    internal static bool IsLineShip(ShipLog s) => s.shipClass.type is ShipType.Battleship or
        ShipType.Battlecruiser or ShipType.ArmoredCruiser or ShipType.LightCruiser;

    // A nearby picket can still draw defensive fire. Do not let it establish
    // the battle distance when an enemy fighting formation is in contact.
    internal static ShipLog Focus(ShipLog lead, IEnumerable<ShipLog> contacts)
    {
        ShipLog best = null;
        double cost = double.PositiveInfinity;
        var order = lead.cruiserOrder;
        foreach (var s in contacts)
        {
            if (s.operationalState != ShipOperationalState.Operational || !s.IsOnMap()) continue;
            if (s.objectId == order?.targetId) return s;
            var distance = MeasureUtils.ApproximateDistanceYards(lead.position, s.position);
            if (!IsLineShip(s)) distance += s.IsTorpedoCraft() ? 12000 : 20000;
            else if (s.shipClass.type == ShipType.LightCruiser) distance += 2000;
            if (distance < cost) (best, cost) = (s, distance);
        }
        return best;
    }

    internal static double DesignRange(ShipLog ship)
    {
        double reach = 0;
        foreach (var b in ship.shipClass.batteryRecords) reach = Math.Max(reach, b.rangeYards);
        foreach (var b in ship.shipClass.rapidFireBatteryRecords) reach = Math.Max(reach, b.maxRangeYards);
        return reach;
    }

    // Conservative catalogue estimate for an enemy. A short-legged weapon
    // cannot make an entire 10,000-yard patrol zone a launch opportunity.
    internal static double TorpedoReach(ShipLog ship)
    {
        double reach = 0;
        var sector = ship.shipClass.torpedoSector;
        if (sector == null || sector.mountLocationRecords.Count == 0) return 0;
        foreach (var t in sector.torpedoSettings)
            if (t.speedKnots > 0 && t.rangeYards > 0)
                reach = Math.Max(reach, Math.Min(.8 * t.rangeYards, t.speedKnots * MeasureUtils.navalMileToYard / 12));
        return reach;
    }

    static double Visibility(ShipLog s, ShipLog target)
    {
        var game = NavalGameState.Instance;
        if (game == null || !game.FogOfWarEnabled) return double.PositiveInfinity;
        var state = game.scenarioState;
        var light = state.GetSunPosition(s.position).GetDayNightLevel();
        return RuleChart.GetVisibilityRangeYards(s.shipClass.targetSizeModifier, target.shipClass.targetSizeModifier,
            state.visibility, light, light == DayNightLevel.Night && !state.HasMoonlightAt(s.position),
            targetSilhouettedByHorizonLightOrBurningShip: NavalUtils.IsAfire(target),
            searchVesselSpeedKnots: s.speedKnots, targetSpeedKnots: target.speedKnots);
    }

    // Four firing directions, twelve distance samples per weapon. Round the
    // distance up within each weapon, so a short-range secondary never fires
    // beyond its actual or doctrinal limit. All armour and ROF work is done
    // here, before the heading trials.
    sealed class BatteryCurve
    {
        const int Steps = 12;
        readonly double[,] power = new double[Steps, 4];
        public readonly double reach;
        public BatteryCurve(FirepowerProjection projection, FirepowerProjection.Ship shooter,
            FirepowerProjection.Ship target, IWTABattery gun, double range)
        {
            reach = range;
            for (int i = 0; i < Steps; ++i)
                for (int side = 0; side < 4; ++side)
                    power[i, side] = projection.Score(shooter, gun, target,
                        range * (i + 1) / Steps, side * 90, TargetAspect.Broad, out _);
        }

        public double At(double yards, double angle)
        {
            if (yards > reach) return 0;
            int i = Math.Clamp((int)Math.Ceiling(yards / reach * Steps) - 1, 0, Steps - 1);
            int side = (int)(angle / 90) % 4;
            double f = angle / 90 - Math.Floor(angle / 90);
            return power[i, side] * (1 - f) + power[i, (side + 1) % 4] * f;
        }
    }

    sealed class Hull
    {
        readonly List<BatteryCurve> guns = new();
        readonly FirepowerProjection.Ship ship;
        readonly int torpedoes;
        public double reach;
        public double reference;
        public double useful;

        public Hull(ShipLog s, FirepowerProjection projection, FirepowerProjection.Ship enemy)
        {
            ship = projection.Capture(s, s.GetBatteries().ToList());
            if (ship.loadedTubes.Count != 0) torpedoes = s.torpedoSectorStatus.GetAmmunitionMagazinePlusLoaded();
            var sight = Visibility(s, enemy.log);
            foreach (var weapon in ship.batteries)
            {
                double range;
                if (weapon is BatteryStatus battery)
                {
                    var record = battery.GetBatteryRecord();
                    range = Math.Min(record.rangeYards, BatteryStatus.MaxDoctrineRange(s.doctrine, record.shellSizeInch));
                }
                else if (weapon is RapidFiringBatteryStatusOneSide rapid)
                    range = Math.Min(ship.rapidRange, rapid.original.GetRapidFireBatteryRecord().maxRangeYards);
                else continue;
                range = Math.Min(range, sight);
                if (!(range > 0)) continue;
                var curve = new BatteryCurve(projection, ship, enemy, weapon, range);
                guns.Add(curve);
                for (int j = 12; j > 0; --j)
                {
                    var yards = range * j / 12;
                    if (yards <= reach) break;
                    if (curve.At(yards, 90) + curve.At(yards, 270) + curve.At(yards, 0) + curve.At(yards, 180) > 0)
                        reach = yards;
                }
            }
            if (reach <= 0) return;
            // How far can the battery retain a useful fraction of close-range
            // delivery against this design, at its observed speed?
            for (int j = 1; j <= 12; ++j)
            {
                var yards = reach * j / 12;
                double damage = Math.Max(Math.Max(Guns(yards, 90), Guns(yards, 270)),
                    Math.Max(Guns(yards, 0), Guns(yards, 180)));
                reference = Math.Max(reference, damage);
                if (damage > 0 && damage >= .3 * reference) useful = yards;
            }
        }

        public double Guns(double yards, double angle)
        {
            double power = 0;
            foreach (var gun in guns) power += gun.At(yards, angle);
            return power;
        }

        public double TubeOpportunity(Record own, Record enemy, double distance, double azimuth)
        {
            if (torpedoes <= 0 || distance >= ship.torpedoRange) return 0;
            double bearing = azimuth * Math.PI / 180;
            double course = enemy.headingDeg * Math.PI / 180;
            double knots = MeasureUtils.navalMileToYard / 3600;
            double x = distance * Math.Sin(bearing), y = distance * Math.Cos(bearing);
            double vx = enemy.speedKnots * knots * Math.Sin(course), vy = enemy.speedKnots * knots * Math.Cos(course);
            foreach (var t in ship.design.torpedoSector.torpedoSettings)
            {
                if (t.speedKnots <= 0 || t.rangeYards <= 0) continue;
                double speed = t.speedKnots * knots;
                double flight = InterceptionPointSolver.SolveArrivalSeconds((x, y), (vx, vy), speed);
                if (flight <= 0) continue;
                double score = TorpedoFirePolicy.Score(flight * speed, t.rangeYards, t.speedKnots);
                if (!TorpedoFirePolicy.ShouldFire(score, torpedoes)) continue;
                double aim = MeasureUtils.NormalizeAngle(Math.Atan2(x + vx * flight, y + vy * flight) * 180 / Math.PI - own.headingDeg);
                foreach (var mount in ship.loadedTubes)
                    if (mount.MountRecord.IsInArc(aim)) return score;
            }
            return 0;
        }
    }

    readonly List<Hull> hulls = new();
    readonly double enemyGuns, enemyTubes;
    public readonly double preferred;
    public readonly double reach;

    public GunEngagement(IEnumerable<ShipLog> members, ShipLog target)
    {
        var projection = new FirepowerProjection();
        var observed = new FirepowerProjection.Ship(target);
        enemyGuns = DesignRange(target);
        enemyTubes = TorpedoReach(target);
        double total = 0, useful = 0;
        foreach (var s in members)
        {
            var hull = new Hull(s, projection, observed);
            hulls.Add(hull);
            if (hull.reference <= 0) continue;
            double weight = Math.Sqrt(hull.reference);
            reach += hull.reach * weight;
            useful += hull.useful * weight;
            total += weight;
        }
        if (total == 0)
        {
            preferred = Math.Max(1800, enemyGuns + 500);
            return;
        }
        reach /= total;
        useful /= total;
        // A shorter-ranged division closes decisively. A material reach
        // advantage is worth preserving while an effective salvo is possible.
        var normal = .34 * reach + .26 * useful;
        double advantage = enemyGuns > 0 ? (reach - enemyGuns) / reach : 0;
        double goal = normal + Math.Clamp(advantage, -.22, .22) * .48 * reach;
        if (advantage > .15 && useful > enemyGuns)
            goal = Math.Max(goal, Math.Min(useful, enemyGuns + .06 * reach));
        preferred = Math.Min(.84 * reach, Math.Max(goal, Math.Min(.65 * reach, enemyTubes + 600)));
    }

    public double Score(List<Record> members, Record target)
    {
        double sum = 0;
        var config = CoreParameter.Instance;
        for (int i = 0; i < members.Count; ++i)
        {
            var unit = members[i];
            var hull = hulls[i];
            double d = MeasureStats.Approximation.HaversineDistanceYards(unit, target);
            double bearing = MeasureStats.Approximation.CalculateInitialBearing(unit, target);
            double angle = MeasureUtils.NormalizeAngle(bearing - unit.headingDeg);
            double power = hull.Guns(d, angle);
            double attack = Math.Sqrt(power / Math.Max(.001, hull.reference)) +
                .25 * hull.TubeOpportunity(unit, target, d, bearing);
            double counter = enemyGuns > 0 && d <= enemyGuns ? 1 - .6 * d / enemyGuns : 0;
            double danger = enemyTubes > 0 ? Math.Max(0, 1 - d / enemyTubes) : 0;
            // Scale error by the distance one division can change in a trial.
            // Keep an incentive to close even while every battery is silent.
            double error = Math.Abs(d - preferred) / Math.Clamp(.32 * preferred, 1300, 3200);
            sum += config.attackCoef * attack - config.defenceCoef * counter -
                config.distanceCoef * error - 1.6 * danger;
        }
        return sum / members.Count;
    }
}

