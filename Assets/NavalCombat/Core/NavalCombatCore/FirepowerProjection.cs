using System;
using System.Collections.Generic;
using System.Linq;

namespace NavalCombatCore;

// Lifetime is one assignment. Snapshot things that do not depend on the opponent
// once, including inherited modifiers, ready mounts, doctrine and ammunition.
internal sealed class FirepowerProjection
{
    internal sealed class Ship
    {
        public readonly ShipLog log;
        public readonly ShipClass design;
        public readonly AmmunitionType preferredAmmo;
        public readonly double beltFactor;
        public readonly bool surprised;
        public readonly List<IWTABattery> batteries;
        public readonly double rapidRange, torpedoRange, assignmentRange;
        public readonly List<TorpedoMountStatusRecord> loadedTubes = new();

        // A manoeuvre estimate uses the contact's design, not its hidden
        // ammunition, orders or damage. Only the shooter's full snapshot is needed.
        public Ship(ShipLog log)
        {
            this.log = log;
            design = log.shipClass;
            preferredAmmo = BatteryStatus.PreferredAmmunitionFor(log);
            beltFactor = 1;
        }

        public Ship(ShipLog log, List<IWTABattery> batteries) : this(log)
        {
            this.batteries = batteries;
            beltFactor = log.GetSubStates<IArmorModifier>().Select(m => m.GetMainBeltArmorCoef()).DefaultIfEmpty(1).Min();
            surprised = log.IsSurpriseRestricted();
            var limit = log.doctrine.GetMaximumFiringDistanceYardsFor100mmLess();
            rapidRange = limit.isSpecified ? limit.value : double.PositiveInfinity;
            foreach (var battery in batteries)
            {
                var range = battery switch
                {
                    BatteryStatus gun => gun.GetBatteryRecord().rangeYards,
                    RapidFiringBatteryStatusOneSide rapid => rapid.original.GetRapidFireBatteryRecord().maxRangeYards,
                    TorpedoBattery => log.TorpedoAssignmentRangeYards(),
                    _ => double.PositiveInfinity
                };
                assignmentRange = Math.Max(assignmentRange, range);
            }
            if (!log.torpedoSectorStatus.CanLaunch()) return;
            foreach (var setting in design.torpedoSector.torpedoSettings)
                if (setting.speedKnots > 0) torpedoRange = Math.Max(torpedoRange, setting.rangeYards);
            var torpedoLimit = log.doctrine.GetMaximumFiringDistanceYardsForTorpedo();
            if (torpedoLimit.isSpecified) torpedoRange = Math.Min(torpedoRange, torpedoLimit.value);
            foreach (var mount in log.torpedoSectorStatus.mountStatus)
                if (mount.currentLoad > 0 && mount.IsOperational() && mount.MountRecord != null)
                    loadedTubes.Add(mount);
        }

        // A spherical great-circle distance can exceed WGS84 by under 1%.
        // Keep a margin and use exact bearings/ranges for all survivors, including
        // pairs near a range boundary or across the antimeridian.
        public bool MayReach(Ship other) => assignmentRange > 0 &&
            MeasureStats.Approximation.HaversineDistanceYards(log.position, other.log.position) <= assignmentRange * 1.01;
    }

    sealed class Gun
    {
        public readonly BatteryRecord record;
        public readonly double maxRange;
        public readonly List<(int index, GunMountRecord mount, double barrels, AmmunitionType armored, AmmunitionType light)> mounts = new();

        public Gun(BatteryStatus battery, Doctrine doctrine)
        {
            record = battery.GetBatteryRecord();
            maxRange = Math.Min(record.rangeYards, BatteryStatus.MaxDoctrineRange(doctrine, record.shellSizeInch));
            var auto = doctrine.GetAmmunitionSwitchAutomaticType() == AutomaticType.Automatic;
            var fallback = doctrine.GetAmmunitionFallbackable();
            var ap = battery.ChooseAmmunitionByPreferredType(AmmunitionType.ArmorPiercing);
            var he = battery.ChooseAmmunitionByPreferredType(AmmunitionType.HighExplosive);
            var directional = battery.DirectionalFireControlFactor();
            for (var index = 0; index < battery.mountStatus.Count; index++)
            {
                var mount = battery.mountStatus[index];
                if (mount.MountRecord == null || !mount.IsOperational()) continue;
                var armored = auto ? ap
                    : fallback ? battery.ChooseAmmunitionByPreferredType(mount.ammunitionType) : mount.ammunitionType;
                if (battery.ammunition.GetValue(armored) <= 0) continue;
                var light = auto ? he : armored;
                mounts.Add((index, mount.MountRecord, BatteryStatus.EffectiveBarrelsOnMount(mount) * directional, armored, light));
            }
        }
    }

    readonly Dictionary<BatteryStatus, Gun> guns = new();
    readonly Dictionary<(BatteryRecord, PenetrationTableRecord, AmmunitionType, ShipClass, TargetAspect, double), double> damage = new();

    public Ship Capture(ShipLog log, List<IWTABattery> batteries)
    {
        foreach (var weapon in batteries)
            if (weapon is BatteryStatus battery)
                guns[battery] = new Gun(battery, log.doctrine);
        return new Ship(log, batteries);
    }

    // Score in hundredths of a DP per two minutes. I1 returns percent, keeping
    // this near the scale of the existing torpedo and long-term threat scores.
    // For assignment, keep gun contributions per percentage point of hit
    // probability. The solver applies local control and concentration after
    // choosing the participating mounts and director.
    public double Score(Ship source, IWTABattery weapon, Ship target, double yards, double bearing, TargetAspect aspect,
        out double fireControl, List<(int index, double power)> contributions = null)
    {
        fireControl = 0;
        if (weapon is RapidFiringBatteryStatusOneSide side)
        {
            if (yards > source.rapidRange || NavalUtils.GetBatterySide(bearing) != side.side) return 0;
            var rapid = side.original;
            var record = rapid.GetRapidFireBatteryRecord();
            if (yards > record.maxRangeYards || record.damageFactor <= 0) return 0;
            var fc = rapid.GetFireControlScore(yards);
            if (fc <= 0) return 0;
            return rapid.GetAvailableBarrels(side.side) * RuleChart.GetHitProbP100(fc + target.design.targetSizeModifier)
                * RuleChart.ExpectedRapidFireDamage(record.damageFactor);
        }
        if (weapon is not BatteryStatus battery)
            return weapon.EvaluateFirepowerScore(yards, aspect, target.log.speedKnots, bearing);

        var gun = guns[battery];
        if (yards > gun.maxRange || gun.mounts.Count == 0 || gun.record.damageRating <= 0) return 0;
        PenetrationTableRecord range = null;
        foreach (var row in gun.record.penetrationTableRecords)
            if (yards <= row.distanceYards) { range = row; break; }
        if (range == null || range.rateOfFire <= 0) return 0;

        var speed = target.log.speedKnots;
        FireControlTableRecord control = null;
        foreach (var row in gun.record.fireControlTableRecords)
            if (speed <= row.speedThresholdKnot) { control = row; break; }
        if (control == null) return 0;
        fireControl = control.GetValue(range.rangeBand, aspect);
        if (yards <= 4500 && range.rangeBand == RangeBand.Short)
            fireControl = Math.Max(fireControl, RuleChart.GetCloseRangeFireControlScore(yards, speed, aspect));
        if (fireControl <= 0) return 0;

        var scale = range.rateOfFire * CoreParameter.Instance.globalHitCoef;
        double salvo = 0;
        foreach (var (index, mount, barrels, armored, light) in gun.mounts)
        {
            if (!mount.IsInArc(bearing) || barrels <= 0) continue;
            var ammo = target.preferredAmmo == AmmunitionType.HighExplosive ? light : armored;
            var key = (gun.record, range, ammo, target.design, aspect, target.beltFactor);
            if (!damage.TryGetValue(key, out var mean))
            {
                mean = RuleChart.ExpectedShellDamage(gun.record, range, ammo, target.design, aspect, target.beltFactor);
                damage.Add(key, mean);
            }
            salvo += barrels * mean;
            if (mean > 0) contributions?.Add((index, barrels * mean * scale));
        }
        return salvo * scale * RuleChart.GetHitProbP100(fireControl + target.design.targetSizeModifier);
    }

    public double ReturnFire(Ship enemy, Ship friendly, MeasureStats stats, out bool torpedoThreat)
    {
        torpedoThreat = false;
        if (enemy.surprised || !NavalGameState.Instance.CanSee(enemy.log, friendly.log)) return 0;
        var bearing = stats.targetToObserverBearingRelativeToBowDeg;
        var yards = stats.distanceYards;
        var aspect = stats.observerPresentAspectFromTarget;
        double score = 0;
        foreach (var weapon in enemy.batteries)
            if (weapon is not TorpedoBattery)
                score += Score(enemy, weapon, friendly, yards, bearing, aspect, out _);

        // The normal torpedo assignment deliberately allows turning and closing.
        // Immediate danger requires loaded tubes actually bearing and in range.
        if (yards < enemy.torpedoRange)
            foreach (var tube in enemy.loadedTubes)
                if (tube.MountRecord.IsInArc(bearing))
                {
                    torpedoThreat = true;
                    score += 200d * Math.Min(tube.barrels, tube.currentLoad);
                }
        return score;
    }
}
