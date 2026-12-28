using System.Collections.Generic;
using System.Data;
using System.Linq;
using System;
using GeographicLib;
using System.Xml.Serialization;

using CoreUtils;

namespace NavalCombatCore
{
    public partial class BatteryStatus : UnitModule, IWTABattery
    {
        // public string objectId { get; set; }
        public BatteryAmmunitionRecord ammunition = new(); // TODO: based on mount instead of battery?
        public List<MountStatusRecord> mountStatus = new();
        // public int fireControlHits;
        public List<FireControlSystemStatusRecord> fireControlSystemStatusRecords = new();

        public bool fireControlRadarDisabled;

        public override IEnumerable<IObjectIdLabeled> GetSubObjects()
        {
            foreach (var so in base.GetSubObjects())
                yield return so;

            foreach (var mount in mountStatus)
            {
                yield return mount;
            }
            foreach (var fireControlSystemStatusRecord in fireControlSystemStatusRecords)
            {
                yield return fireControlSystemStatusRecord;
            }
        }

        public override string ToString()
        {
            return $"BatteryStatus({GetBatteryRecord()?.name?.GetMergedNamePure()})";
        }

        public BatteryRecord GetBatteryRecord()
        {
            var shipLog = EntityManager.Instance.GetParent<ShipLog>(this);
            if (shipLog == null)
                return null;
            var idx = shipLog.batteryStatus.IndexOf(this);
            var shipClass = shipLog.shipClass;
            if (shipClass == null || idx < 0 || idx >= shipClass.batteryRecords.Count)
                return null;
            return shipClass.batteryRecords[idx];
        }

        public void ResetDamageExpenditureState(ResetDamageExpenditureStateContext ctx)
        {
            var batteryRecord = GetBatteryRecord();
            if (batteryRecord == null)
                return;

            // ammunition.ArmorPiercing = batteryRecord.ammunitionCapacity / 2;
            // ammunition.common = batteryRecord.ammunitionCapacity / 2;
            // ctx.SetAmmunition(batteryRecord.shellSizeInch, batteryRecord.ammunitionCapacity, ammunition);
            ResetExpenditureState(ctx);

            var expectedLength = batteryRecord.mountLocationRecords.Count;
            CoreCollectionUtils.SyncListToLength(expectedLength, mountStatus, this);
            for (var i = 0; i < mountStatus.Count; i++)
            {
                mountStatus[i].mountRecordId = batteryRecord.mountLocationRecords[i].objectId;
                mountStatus[i].Bind(batteryRecord.mountLocationRecords[i]);
                mountStatus[i].ResetDamageExpenditureState();
            }

            // fireControlHits = 0;
            CoreCollectionUtils.SyncListToLength(batteryRecord.fireControlPositions, fireControlSystemStatusRecords, this);
            foreach (var s in fireControlSystemStatusRecords)
                s.ResetToIntegrityState();

            fireControlRadarDisabled = false;
        }

        public void ResetExpenditureState(ResetDamageExpenditureStateContext ctx)
        {
            var batteryRecord = GetBatteryRecord();
            if (batteryRecord == null)
                return;

            ctx.SetAmmunition(batteryRecord.shellSizeInch, batteryRecord.ammunitionCapacity, ammunition);
        }

        internal static double EffectiveBarrelsOnMount(MountStatusRecord m) => m.barrels *
                m.GetSubStates<IRateOfFireModifier>().Select(m => m.GetRateOfFireCoef()).DefaultIfEmpty(1).Min() *
                m.GetSubStates<IFireControlValueModifier>().Select(m => Math.Max(0, m.GetFireControlValueCoef() + m.GetFireControlValueOffset() * 0.05d)).DefaultIfEmpty(1).Min();

        internal double DirectionalFireControlFactor() =>
            GetSubStates<ILocalizedDirectionalFireControlValueModifier>().Any() ? 0.9d : 1d;

        public double GetEffectiveBarrels(IEnumerable<MountStatusRecord> consideredMounts) =>
            consideredMounts.Sum(EffectiveBarrelsOnMount) * DirectionalFireControlFactor();

        public double EvaluateFirepowerScore()
        {
            var batteryRecord = GetBatteryRecord();
            var firepoweScorePerBarrel = batteryRecord.EvaluateFirepowerPerBarrel();

            var availableBarrels = GetEffectiveBarrels(
                mountStatus.Where(
                    m => m.IsOperational()
                )
            );

            return availableBarrels * firepoweScorePerBarrel;
        }

        public double EvaluateFirepowerScore(double distanceYards, TargetAspect targetAspect, double targetSpeedKnots, double bearingRelativeToBowDeg)
        {
            var batteryRecord = GetBatteryRecord();
            if (distanceYards > batteryRecord.rangeYards)
                return 0;

            if (!IsMaxDistanceDoctrineRespected(distanceYards))
                return 0;

            var firepowerPerBarrel = batteryRecord.EvaluateFirepowerPerBarrel(distanceYards, targetAspect, targetSpeedKnots);

            var barrels = GetEffectiveBarrels(
                mountStatus.Where(
                    m => m.IsOperational() &&
                         (m.MountRecord?.IsInArc(bearingRelativeToBowDeg) ?? false)
                )
            );

            return barrels * firepowerPerBarrel;
        }

        public bool IsMaxDistanceDoctrineRespected(double distanceYards)
        {
            var shellSize = GetBatteryRecord()?.shellSizeInch ?? 0;
            var doctrine = EntityManager.Instance.GetParent<ShipLog>(this)?.doctrine;
            return distanceYards <= MaxDoctrineRange(doctrine, shellSize);
        }

        internal static double MaxDoctrineRange(Doctrine doctrine, double shellSize)
        {
            var limit = shellSize > 8 ? doctrine?.GetMaximumFiringDistanceYardsFor200mmPlus()
                : shellSize > 4 ? doctrine?.GetMaximumFiringDistanceYardsFor100mmTo200mm() : null;
            return limit?.isSpecified == true ? limit.value : double.PositiveInfinity;
        }

        public void SetFiringTargetAutomatic(ShipLog target) // For automatic fire
        {
            if (target == null)
            {
                ResetFiringTarget();
                return;
            }

            var shipLog = EntityManager.Instance.GetParent<ShipLog>(this);
            var batteryRecord = GetBatteryRecord();
            if (shipLog == null || batteryRecord == null)
            {
                ResetFiringTarget();
                return;
            }

            var stats = MeasureStats.Measure(shipLog, target);
            if (stats.distanceYards > batteryRecord.rangeYards || !IsMaxDistanceDoctrineRespected(stats.distanceYards))
            {
                ResetFiringTarget();
                return;
            }

            foreach (var fcs in fireControlSystemStatusRecords)
            {
                fcs.SetTrackingTarget(target);
            }

            foreach (var mnt in mountStatus)
            {
                if (mnt.IsOperational() &&
                    mnt.MountRecord.IsInArc(stats.observerToTargetBearingRelativeToBowDeg))
                {
                    mnt.SetFiringTarget(target);
                }
                else
                {
                    mnt.SetFiringTarget(null);
                }
            }
        }

        void IWTABattery.SetFiringTarget(IWTAObject target) => SetFiringTargetAutomatic(target as ShipLog); // TODO: Support other IWTAObject (land targets?)

        public void ResetFiringTarget()
        {
            foreach (var fcs in fireControlSystemStatusRecords)
            {
                fcs.SetTrackingTarget(null);
            }

            foreach (var mnt in mountStatus)
            {
                mnt.SetFiringTarget(null);
            }
        }

        public void NotifyHitOnTarget(ShipLog target)
        {
            if (target == null)
                return;

            foreach (var fcs in fireControlSystemStatusRecords)
            {
                fcs.NotifyTrackedTargetHit(target);
            }
        }

        IWTAObject IWTABattery.GetCurrentFiringTarget()
        {
            var targetMounts = mountStatus.Where(m => m.GetFiringTarget() != null)
                .GroupBy(m => m.GetFiringTarget())
                .Select(g => (g.Key, g.Count()))
                .ToList();
            if (targetMounts.Count == 0)
                return null;
            var maxCount = targetMounts.Max(r => r.Item2);
            return targetMounts.First(r => r.Item2 == maxCount).Item1;
        }

        public void Step(double deltaSeconds)
        {
            // TODO: Use general SubChildren and active to propagate Step command?

            // TODO: Do actual firing resolution
            foreach (var fcs in fireControlSystemStatusRecords)
                fcs.Step(deltaSeconds);
            foreach (var mnt in mountStatus)
                mnt.Step(deltaSeconds);

            if(ammunition.GetTotalValue() <= 0)
            {
                foreach(var fcs in fireControlSystemStatusRecords)
                    fcs.ResetTargetting();
                foreach(var mnt in mountStatus)
                    mnt.ResetTargetting();
            }
        }

        public string DescribeFireControlDetail()
        {
            var lines = new List<string>();

            lines.Add($"Battery Detail: {objectId}");

            List<IGrouping<(string targetObjectId, string signature), (int idx, MountStatusRecord.HitProbabilityBreakdown breakdown, string mountLabel)>> groupedBreakdowns;
            using (var fireCtx = GunneryFireContext.Begin())
            {
                var entries = mountStatus.Select((mount, idx) => new
                {
                    idx,
                    breakdown = mount.GetCurrentHitProbabilityBreakdown(fireCtx),
                    mountLabel = mount.GetMountRecordInfo()?.Summary() ?? mount.objectId
                }).Select(e => (e.idx, e.breakdown, e.mountLabel)).ToList();

                groupedBreakdowns = entries
                    .GroupBy(e => (
                        targetObjectId: e.breakdown?.targetObjectId ?? "[NoTarget]",
                        signature: e.breakdown?.GetBreakdownSignature() ?? "NoBreakdown"
                    ))
                    .OrderBy(g => g.Min(e => e.idx))
                    .ToList();
            }

            foreach (var group in groupedBreakdowns)
            {
                lines.Add("");
                var first = group.First();
                lines.AddRange(MountStatusRecord.BuildHitProbabilityBreakdownLines(
                    first.breakdown,
                    group.Select(x => x.mountLabel)
                ));
            }

            var subStateDescriptions = subStates
                .Select(s => s?.Describe())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
            if (subStateDescriptions.Count > 0)
            {
                if (lines.Count > 0 && lines[^1] != "")
                    lines.Add("");
                lines.Add("SubStates:");
                lines.AddRange(subStateDescriptions.Select(desc => $"- {desc}"));
            }

            return string.Join("\n", lines);
        }

        public string DescribeDetail()
        {
            var lines = new List<string>();
            var fireControlDetail = DescribeFireControlDetail();
            if (!string.IsNullOrWhiteSpace(fireControlDetail))
                lines.Add(fireControlDetail);

            var logsFlatten = mountStatus.SelectMany(mount => mount.logs).ToList();
            logsFlatten.Sort((log1, log2) => log1.firingTime.CompareTo(log2.firingTime));
            if (logsFlatten.Count > 0)
            {
                if (lines.Count > 0 && lines[^1] != "")
                    lines.Add("");
            }
            lines.AddRange(logsFlatten.Select(log => log.Summary()));

            return string.Join("\n", lines);
        }

        static Dictionary<AmmunitionType, List<AmmunitionType>> ammunitionTypeFallbackChain = new()
        {
            { AmmunitionType.ArmorPiercing, new() { AmmunitionType.SemiArmorPiercing, AmmunitionType.Common, AmmunitionType.HighExplosive} },
            { AmmunitionType.SemiArmorPiercing, new() { AmmunitionType.Common, AmmunitionType.ArmorPiercing, AmmunitionType.HighExplosive} },
            { AmmunitionType.Common, new() { AmmunitionType.SemiArmorPiercing, AmmunitionType.HighExplosive, AmmunitionType.ArmorPiercing} },
            { AmmunitionType.HighExplosive, new() { AmmunitionType.Common, AmmunitionType.SemiArmorPiercing, AmmunitionType.ArmorPiercing} },
        };

        /// <summary>
        /// Choose "closest" ammunition type which has > 0 capacity.
        /// </summary>
        internal static AmmunitionType PreferredAmmunitionFor(ShipLog target) => target.EvaluateArmorScore() < 0.5
            ? AmmunitionType.HighExplosive : AmmunitionType.ArmorPiercing;

        public AmmunitionType ChooseAmmunitionByPreferredType(AmmunitionType preferAmmu)
        {
            if (ammunition.GetValue(preferAmmu) > 0) return preferAmmu;
            foreach (var type in ammunitionTypeFallbackChain[preferAmmu])
                if (ammunition.GetValue(type) > 0) return type;
            return preferAmmu;
        }

        public int GetOverConcentrationCoef()
        {
            return 1; // TODO: Handle barrage fire 
        }

        public bool IsChangeTargetBlocked()
        {
            var mountChangeAnyBlocked = mountStatus.Any(
                mnt => mnt.GetSubStates<IBatteryTargetChangeBlocker>()
                    .Any(m => m.IsBatteryTargetChangeBlocked())
            );

            var fcsChangeAnyBlocked = fireControlSystemStatusRecords.Any(
                fcs => fcs.GetSubStates<IFireControlSystemTargetChangeBlocker>()
                    .Any(m => m.IsFireControlSystemTargetChangeBlocked())
            );

            return mountChangeAnyBlocked || fcsChangeAnyBlocked;
        }

        public void TrimMissHitLogs()
        {
            foreach(var mnt in mountStatus)
            {
                mnt.TrimMissHitLogs();
            }
        }
    }
}
