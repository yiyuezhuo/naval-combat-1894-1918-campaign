using System.Collections.Generic;
using System.Linq;
using System.Collections;

namespace NavalCombatCore
{
    public interface IWTAObject : IDF4Model
    {
        // double EvaluateArmorScore();
        // double EvaluateArmorScore(TargetAspect targetAspect, RangeBand rangeBand);
        double EvaluateSurvivability();
        // double EvaluateBatteryFirepowerScore();
        // double EvaluateBatteryFirepowerScore(double distanceYards, TargetAspect targetAspect, double targetSpeedKnots, double bearingRelativeToBowDeg);
        // double EvaluateTorpedoThreatScore();
        // double EvaluateRapidFiringFirepowerScore();
        double EvaluateFirepowerScore();
        // double EvaluateGeneralScore();
        IWTAObject GetManualFireTarget();

        IEnumerable<IWTABattery> GetBatteries();
    }

    public interface IWTABattery
    {
        double EvaluateFirepowerScore(double distanceYards, TargetAspect targetAspect, double targetSpeedKnots, double bearingRelativeToBowDeg);
        IWTAObject GetCurrentFiringTarget();
        void SetFiringTarget(IWTAObject target);
        void ResetFiringTarget();
        int GetOverConcentrationCoef();
        bool IsChangeTargetBlocked();
    }

    public class WeaponTargetAssignmentSolver // WTA Problem Solver
    {
        // The primary goal is to reduce hostile potential firepower effectiveness. Thus:
        // 1. Fire Suppression: Deliver minimal firepower to enemy to create "under-fire" debuff to decrease their current fire projection.
        // 2. Mission Kill: Prior to attack low-survivability platform with high firepower.
        // 3. Prevent Over-concentration: it is possible that some available batteries are not used.
        // 4. Firepower stickiness: Firing platforms tend to remain engaged with the same target to avoid target-switching debuffs and to preserve visual coherence.

        // Though global optimal solution seems too "rational" for a era that gunnery officer make decision independently, the algorithm self is greedy and cannot be very closer to the global optimal solution.

        public double underfireCoef = 0.1d;
        public double overconcentrateCoef = 0.2d;
        public double changeTargetCoef = 0d; // Legacy flat stickiness is disabled in favor of state-based retention bonuses.
        public static double currentTargetTrackingEffectivenessBonus = 0.2d; // Bonus when keeping fire on a target already under Tracking/Hitting.
        public double longTermThreatWeight = 0.025d;
        public double shortTermThreatWeight = 0.975d;

        // Urgency boost for loaded tubes bearing at knife-fight distances.
        public static double torpedoThreatRangeYards = 1500d;
        public static double torpedoThreatTargetUrgencyFactor = 2.0d;
        public static double subjectiveCloseRangePreferenceMinFactor = 0.5d;

        public class ShooterRecord
        {
            public IWTAObject original;
            // Frozen Values
            public List<BatteryRecord> batteries = new();
            public TargetRecord manualFireTarget;
            // Solver States

            public override string ToString()
            {
                return $"ShooterRecord({original})";
            }
        }

        public class TargetRecord
        {
            public IWTAObject original;
            // Frozen Values
            public double survivability;
            public double selfFirepowerScore;
            internal FirepowerProjection.Ship projection;
            public double speedKnots;
            // Solver states
            public double underFirepower;
            public int overConcentrationScore;
            internal int revision;

            public override string ToString()
            {
                return $"TargetRecord({original})";
            }
        }

        // All batteries on a ship share the same return-fire estimate. Another
        // ship on the same side may be out of range or on the enemy's blind side.
        internal sealed class Engagement
        {
            public TargetRecord target;
            public double distanceYards;
            public double shortTermThreat;
            public double blendedThreat;
            public double urgency;
        }

        public class BatteryRecord
        {
            public IWTABattery original;
            // Frozen Values
            public TargetRecord currentTarget;
            public double currentTargetFireEffectivenessFactor = 1d;
            // Solver States
            internal readonly List<Candidate> candidates = new();
            internal MountPlan plan;
            public TargetRecord assignedTarget; // Single-target weapons only (rapid fire and torpedoes).
            public int overConcentrationCoef = 1;
            public bool isChangeTargetBlocked;

            public override string ToString()
            {
                return $"BatteryRecord({original})";
            }
        }

        public class DecisionRecord
        {
            public ShooterRecord shooter;
            public BatteryRecord battery;
            public TargetRecord target;
            public double gain;
            public double firepowerScore;

            public override string ToString()
            {
                return $"DecisionRecord({shooter}, {battery} -> {target}, {gain}, {firepowerScore})";
            }
        }

        // One entry per battery/target. Only the selected battery needs its
        // candidate powers refreshed when some of its mounts become occupied.
        internal sealed class Candidate
        {
            public BatteryRecord battery;
            public Engagement pair;
            public int start, end; // slice of MountPlan.contributions
            public double preference, localFactor;
            public int mountCount, director = -1;
            public double power, retention = 1;
            public bool current;
            public double EffectivePower => power * retention;
            public int scoredRevision = -1;
            public double cachedGain;
        }

        internal sealed class MountPlan
        {
            readonly BatteryStatus gun;
            readonly ShipLog[] mounts, directors;
            readonly bool[] eligible, operational;
            readonly List<(int index, double power)> contributions;
            internal int availableCount { get; private set; }
            internal int assignedCount { get; private set; }

            internal MountPlan(BatteryStatus gun, List<(int index, double power)> contributions)
            {
                this.gun = gun;
                this.contributions = contributions;
                mounts = new ShipLog[gun.mountStatus.Count];
                eligible = new bool[mounts.Length];
                directors = new ShipLog[gun.fireControlSystemStatusRecords.Count];
                operational = new bool[directors.Length];
                for (int i = 0; i < directors.Length; i++)
                    operational[i] = gun.fireControlSystemStatusRecords[i].IsOperational();
            }

            // Keep an existing solution first. Prefer an idle station over
            // taking one already tracking a different, still viable target.
            int ChooseDirector(ShipLog target, bool locked)
            {
                int best = -1, bestRank = -1;
                for (int i = 0; i < directors.Length; i++)
                {
                    if (!operational[i] || directors[i] != null) continue;
                    var fcs = gun.fireControlSystemStatusRecords[i];
                    bool same = fcs.targetObjectId == target.objectId;
                    if (locked && !same) continue;
                    int rank = same ? fcs.trackingState switch
                    {
                        TrackingSystemState.Hitting => 4,
                        TrackingSystemState.Tracking => 3,
                        _ => 2
                    } : fcs.targetObjectId == null ? 1 : 0;
                    if (rank > bestRank) { bestRank = rank; best = i; }
                }
                return best;
            }

            bool Available(int index, ShipLog target, bool locked) =>
                mounts[index] == null && (!locked || gun.mountStatus[index].firingTargetObjectId == target.objectId);

            internal void Refresh(Candidate candidate)
            {
                candidate.scoredRevision = -1;
                var target = (ShipLog)candidate.pair.target.original;
                bool locked = candidate.battery.isChangeTargetBlocked;
                double power = 0, progress = 0;
                int count = 0, retained = 0;
                for (int i = candidate.start; i < candidate.end; i++)
                {
                    var (index, share) = contributions[i];
                    if (!Available(index, target, locked)) continue;
                    if (!eligible[index]) { eligible[index] = true; availableCount++; }
                    power += share;
                    count++;
                    var mount = gun.mountStatus[index];
                    if (mount.firingTargetObjectId != target.objectId) continue;
                    progress += mount.processSeconds;
                    retained++;
                }

                candidate.mountCount = count;
                candidate.power = power * candidate.preference;
                if (count == 0) return;
                candidate.current = retained > 0;
                candidate.retention = 1 + progress / (120d * count);
                candidate.director = ChooseDirector(target, locked);
                if (candidate.director < 0)
                    candidate.power *= candidate.localFactor;
                else
                {
                    var fcs = gun.fireControlSystemStatusRecords[candidate.director];
                    if (fcs.targetObjectId == target.objectId &&
                        (fcs.trackingState == TrackingSystemState.Tracking || fcs.trackingState == TrackingSystemState.Hitting))
                        candidate.retention += currentTargetTrackingEffectivenessBonus;
                }
            }

            internal void Assign(Candidate choice)
            {
                var target = (ShipLog)choice.pair.target.original;
                for (int i = choice.start; i < choice.end; i++)
                {
                    var index = contributions[i].index;
                    if (!Available(index, target, choice.battery.isChangeTargetBlocked)) continue;
                    mounts[index] = target;
                    availableCount--;
                }
                if (choice.director >= 0) directors[choice.director] = target;
                assignedCount++;

                // Every bearing mount was consumed for this target. It cannot
                // be picked a second time or add a second concentration point.
                var candidates = choice.battery.candidates;
                if (availableCount == 0) { candidates.Clear(); return; }
                int keep = 0;
                for (int i = 0; i < candidates.Count; i++)
                {
                    var candidate = candidates[i];
                    if (candidate == choice) continue;
                    Refresh(candidate);
                    if (candidate.mountCount > 0) candidates[keep++] = candidate;
                }
                candidates.RemoveRange(keep, candidates.Count - keep);
            }

            internal void Apply(bool partial = false)
            {
                // Step-by-step inspection must not reset the timers of mounts
                // and directors whose assignments have yet to be decided.
                for (int i = 0; i < mounts.Length; i++)
                    if (!partial || mounts[i] != null)
                        gun.mountStatus[i].SetFiringTarget(mounts[i]);
                for (int i = 0; i < directors.Length; i++)
                {
                    var station = gun.fireControlSystemStatusRecords[i];
                    if (directors[i] == null)
                    {
                        if (partial) continue;
                        // A spare director may already have a valid solution
                        // on one of the chosen targets. Do not erase its track.
                        if (operational[i] && station.GetTarget() is ShipLog tracked &&
                            System.Array.IndexOf(directors, tracked) >= 0) continue;
                    }
                    station.SetTrackingTarget(directors[i]);
                }
            }
        }

        public void Solve(IEnumerable<IWTAObject> shooterObjects, IEnumerable<IWTAObject> targetObjects)
        {
            var state = InitializeSolverState(shooterObjects, targetObjects);
            ApplyNonChangeableAssignments(state);

            var active = state.shooters.SelectMany(s => s.batteries).Where(b => b.candidates.Count > 0).ToList();
            while (TryFindBestDecision(active, out var best))
            {
                ApplyDecision(best);
                if (best.battery.candidates.Count == 0) active.Remove(best.battery);
            }

            // Apply result
            ApplyAssignmentsToOriginal(state);
        }

        public WeaponTargetAssignmentInspectionSession CreateInspectionSession(IEnumerable<IWTAObject> shooterObjects, IEnumerable<IWTAObject> targetObjects)
        {
            var state = InitializeSolverState(shooterObjects, targetObjects);
            ApplyNonChangeableAssignments(state);
            return new WeaponTargetAssignmentInspectionSession(this, state);
        }

        internal WeaponTargetAssignmentSolverState InitializeSolverState(IEnumerable<IWTAObject> shooterObjects, IEnumerable<IWTAObject> targetObjects)
        {
            var projection = new FirepowerProjection();
            var shooters = shooterObjects.Select(s => new ShooterRecord()
            {
                original = s,
                batteries = s.GetBatteries().Select(b => new BatteryRecord()
                {
                    original = b,
                    overConcentrationCoef = b.GetOverConcentrationCoef()
                }).ToList()
            }).ToList();

            var targets = targetObjects.Select(t => new TargetRecord()
            {
                original = t,
                survivability = t.EvaluateSurvivability(),
                selfFirepowerScore = t.EvaluateFirepowerScore(),
                projection = t is ShipLog ship ? projection.Capture(ship, ship.GetBatteries().ToList()) : null,
                speedKnots = t.GetSpeedKnots(),
            }).ToList();

            var oriToTarget = targets.ToDictionary(t => t.original, t => t);
            // One append-only buffer per solve, indexed by candidate. A battery
            // with no shot never needs a plan or a scan of its directors.
            var contributions = new List<(int index, double power)>();

            foreach (var shooter in shooters)
            {
                var source = shooter.original is ShipLog ship
                    ? projection.Capture(ship, shooter.batteries.Select(b => b.original).ToList()) : null;
                var manualFireTarget = shooter.original.GetManualFireTarget();
                if (manualFireTarget != null)
                {
                    shooter.manualFireTarget = oriToTarget.GetValueOrDefault(manualFireTarget);
                }

                foreach (var battery in shooter.batteries)
                {
                    if (source != null && battery.original is BatteryStatus) continue;

                    var current = battery.original.GetCurrentFiringTarget();
                    if (current == null) continue;
                    battery.currentTarget = oriToTarget.GetValueOrDefault(current);
                    if (battery.currentTarget != null)
                    {
                        battery.isChangeTargetBlocked = battery.original.IsChangeTargetBlocked();
                        battery.currentTargetFireEffectivenessFactor = GetCurrentTargetFireEffectivenessFactor(battery);
                    }
                }

                foreach (var target in targets)
                {
                    var ships = source != null && target.projection != null;
                    if (ships && (!NavalGameState.Instance.CanSee(source.log, target.projection.log)
                        || !source.MayReach(target.projection))) continue;
                    var stats = MeasureStats.Measure(shooter.original, target.original);
                    var yards = stats.distanceYards;
                    var bearing = stats.observerToTargetBearingRelativeToBowDeg;
                    var aspect = stats.targetPresentAspectFromObserver;
                    var preference = GetSubjectiveCloseRangePreferenceFactor(yards);
                    Engagement pair = null;

                    foreach (var battery in shooter.batteries)
                    {
                        int start = contributions.Count;
                        double localFactor = 1;
                        var power = ships
                            ? projection.Score(source, battery.original, target.projection, yards, bearing, aspect, out localFactor, contributions)
                            : battery.original.EvaluateFirepowerScore(yards, aspect, target.speedKnots, bearing);
                        // A powerless battery must not earn the under-fire bonus on another battery's fire.
                        if (!(power > 0d)) continue;
                        if (ships && battery.original is BatteryStatus gun && battery.plan == null)
                        {
                            battery.isChangeTargetBlocked = gun.IsChangeTargetBlocked();
                            battery.plan = new MountPlan(gun, contributions);
                        }
                        var requiredTarget = battery.isChangeTargetBlocked ? battery.currentTarget : shooter.manualFireTarget;
                        if (requiredTarget != null && requiredTarget != target) continue;
                        if (pair == null)
                        {
                            var torpedoes = false;
                            var immediate = ships
                                ? projection.ReturnFire(target.projection, source, stats, out torpedoes)
                                : target.selfFirepowerScore;
                            pair = new Engagement
                            {
                                target = target,
                                distanceYards = yards,
                                shortTermThreat = immediate,
                                blendedThreat = target.selfFirepowerScore * longTermThreatWeight + immediate * shortTermThreatWeight,
                                urgency = torpedoes && yards < torpedoThreatRangeYards ? torpedoThreatTargetUrgencyFactor : 1d
                            };
                        }
                        var candidate = new Candidate
                        {
                            battery = battery, pair = pair, preference = preference, localFactor = localFactor,
                            start = start, end = contributions.Count, power = power * preference,
                            current = battery.currentTarget == target,
                            retention = battery.currentTarget == target ? battery.currentTargetFireEffectivenessFactor : 1
                        };
                        if (battery.plan != null)
                        {
                            battery.plan.Refresh(candidate);
                            if (candidate.mountCount == 0) continue;
                        }
                        battery.candidates.Add(candidate);
                    }
                }
            }

            return new WeaponTargetAssignmentSolverState(shooters);
        }

        internal void ApplyNonChangeableAssignments(WeaponTargetAssignmentSolverState state)
        {
            foreach (var shooter in state.shooters)
            {
                foreach (var battery in shooter.batteries)
                {
                    if (!battery.isChangeTargetBlocked) continue;
                    // Locked plans contain only the original in-arc mounts for
                    // each target. These may already be split across targets.
                    while (battery.candidates.Count > 0)
                        ApplyDecision(battery.candidates[0]);
                }
            }
        }

        double RawGain(Candidate candidate)
        {
            var pair = candidate.pair;
            var target = pair.target;
            return GetTargettingScoreGain(pair.blendedThreat, target.survivability, pair.urgency,
                target.underFirepower, target.overConcentrationScore, candidate.EffectivePower,
                candidate.battery.overConcentrationCoef);
        }

        double ChangeMultiplier(Candidate candidate) => candidate.current ? 1 + changeTargetCoef : 1;

        bool TryFindBestDecision(List<BatteryRecord> active, out Candidate best)
        {
            best = null;
            double bestGain = 0;
            foreach (var battery in active)
            {
                foreach (var candidate in battery.candidates)
                {
                    // A decision affects its own battery (Refresh) and every
                    // candidate aiming at the selected target (revision).
                    var revision = candidate.pair.target.revision;
                    if (candidate.scoredRevision != revision)
                    {
                        candidate.scoredRevision = revision;
                        candidate.cachedGain = RawGain(candidate) * ChangeMultiplier(candidate);
                    }
                    if (candidate.cachedGain > bestGain)
                    {
                        bestGain = candidate.cachedGain;
                        best = candidate;
                    }
                }
            }
            return best != null;
        }

        internal List<WeaponTargetAssignmentGainRow> BuildGainRows(WeaponTargetAssignmentSolverState state, out WeaponTargetAssignmentGainRow bestRow)
        {
            var rows = new List<WeaponTargetAssignmentGainRow>();
            bestRow = null;
            var bestGain = 0d;
            var hasDecision = false;
            var scanOrder = 0;

            foreach (var shooter in state.shooters)
            {
                foreach (var battery in shooter.batteries)
                {
                    foreach (var candidate in battery.candidates)
                    {
                        scanOrder++;
                        var pair = candidate.pair;
                        var target = pair.target;
                        var gain = RawGain(candidate);
                        var multiplier = ChangeMultiplier(candidate);
                        var row = new WeaponTargetAssignmentGainRow
                        {
                            scanOrder = scanOrder,
                            shooterName = ResolveObjectShortName(shooter.original),
                            batteryName = ResolveBatteryShortName(battery.original),
                            targetName = ResolveObjectShortName(target.original),
                            finalGain = gain * multiplier,
                            rawGainBeforeStickiness = gain,
                            distanceYards = pair.distanceYards,
                            targetSelfFirepower = pair.blendedThreat,
                            targetLongTermThreat = target.selfFirepowerScore,
                            targetShortTermThreat = pair.shortTermThreat,
                            threatDistanceFactor = 1d, // Range is already included in projected fire.
                            targetSurvivability = target.survivability,
                            targetUrgencyFactor = pair.urgency,
                            currentUnderFirepower = target.underFirepower,
                            currentOverConcentrationScore = target.overConcentrationScore,
                            tryAddedFirepowerScoreBase = candidate.power,
                            tryAddedFirepowerScoreEffective = candidate.EffectivePower,
                            tryAddedOverconcentrationScore = battery.overConcentrationCoef,
                            isCurrentTarget = candidate.current,
                            currentTargetFireEffectivenessFactor = candidate.retention,
                            changeTargetMultiplier = multiplier,
                            remainingMounts = battery.plan?.availableCount ?? 0,
                            candidateMounts = candidate.mountCount,
                            assignedTargets = battery.plan?.assignedCount ?? 0,
                            directorIndex = candidate.director,
                            localControl = battery.plan != null && candidate.director < 0,
                            candidate = candidate,
                        };
                        rows.Add(row);

                        if (!hasDecision || row.finalGain > bestGain)
                        {
                            hasDecision = true;
                            bestGain = row.finalGain;
                            bestRow = row;
                        }
                    }
                }
            }

            return rows;
        }

        internal static void ApplyDecision(Candidate choice)
        {
            var battery = choice.battery;
            var target = choice.pair.target;
            target.underFirepower += choice.EffectivePower;
            target.overConcentrationScore += battery.overConcentrationCoef;
            target.revision++;
            if (battery.plan != null)
                battery.plan.Assign(choice);
            else
            {
                battery.assignedTarget = target;
                battery.candidates.Clear();
            }
        }

        internal void ApplyAssignmentsToOriginal(WeaponTargetAssignmentSolverState state)
        {
            foreach (var shooter in state.shooters)
            {
                foreach (var battery in shooter.batteries)
                {
                    if (battery.plan != null) battery.plan.Apply();
                    else battery.original.SetFiringTarget(battery.assignedTarget?.original);
                }
            }
        }

        static string ResolveObjectShortName(IWTAObject obj)
        {
            if (obj is ShipLog shipLog)
            {
                return shipLog.namedShip?.name?.GetShortName()
                    ?? shipLog.namedShip?.name?.GetMergedName()
                    ?? shipLog.objectId
                    ?? "[Invalid]";
            }

            return obj?.ToString() ?? "[Invalid]";
        }

        static string ResolveBatteryShortName(IWTABattery battery)
        {
            if (battery is BatteryStatus gunBattery)
            {
                return gunBattery.GetBatteryRecord()?.name?.GetShortName()
                    ?? "Battery";
            }

            if (battery is RapidFiringBatteryStatusOneSide rapidBattery)
            {
                var baseName = rapidBattery.original.GetRapidFireBatteryRecord()?.name?.GetShortName()
                    ?? "Rapid Firing";
                return $"{baseName} ({rapidBattery.side})";
            }

            if (battery is TorpedoBattery torpedoBattery)
            {
                return torpedoBattery.original?.shipClass?.torpedoSector?.name?.GetShortName()
                    ?? "Torpedo";
            }

            return battery?.ToString() ?? "[Invalid]";
        }

        public double GetTargettingScore(double targetSelfFirepower, double targetSurvivability, double targetUrgencyFactor, double targetUnderFirepower, int overConcentrationScore)
        {
            // var score = targetSelfFirepower / (1 + targetSurvivability) * targetUnderFirepower;
            var targetValue = (1 + targetSelfFirepower) / (1 + targetSurvivability) * targetUrgencyFactor;
            var score = targetValue * targetUnderFirepower;
            if (overConcentrationScore == 1)
            {
                score *= 1 + underfireCoef;
            }
            else if (overConcentrationScore >= 2)
            {
                score *= 1 - overconcentrateCoef * (overConcentrationScore - 1);
            }
            return score;
        }

        public double GetTargettingScoreGain(double targetSelfFirepower, double targetSurvivability, double targetUrgencyFactor,
            double currentTargetUnderFirepower, int currentOverConcentrationScore,
            double newBatteryFirepower, int tryAddedOverconcentrationScore)
        {
            var currentScore = GetTargettingScore(targetSelfFirepower, targetSurvivability, targetUrgencyFactor,
                currentTargetUnderFirepower, currentOverConcentrationScore);
            var newScore = GetTargettingScore(targetSelfFirepower, targetSurvivability, targetUrgencyFactor,
                currentTargetUnderFirepower + newBatteryFirepower, currentOverConcentrationScore + tryAddedOverconcentrationScore);
            return newScore - currentScore;
        }

        static double GetSubjectiveCloseRangePreferenceFactor(double distanceYards)
        {
            if (distanceYards <= 2000d)
            {
                return LerpByDistance(1d, 0.9d, distanceYards, 0d, 2000d);
            }

            if (distanceYards <= 4500d)
            {
                return LerpByDistance(0.9d, 0.7d, distanceYards, 2000d, 4500d);
            }

            if (distanceYards <= 8000d)
            {
                return LerpByDistance(0.7d, 0.5d, distanceYards, 4500d, 8000d);
            }

            return subjectiveCloseRangePreferenceMinFactor;
        }

        static double LerpByDistance(double startValue, double endValue, double distanceYards, double startDistanceYards, double endDistanceYards)
        {
            if (endDistanceYards <= startDistanceYards)
                return endValue;

            var t = (distanceYards - startDistanceYards) / (endDistanceYards - startDistanceYards);
            if (t < 0d)
                t = 0d;
            else if (t > 1d)
                t = 1d;
            return startValue + (endValue - startValue) * t;
        }

        static double GetCurrentTargetFireEffectivenessFactor(BatteryRecord battery)
        {
            if (battery.currentTarget == null)
                return 1d;

            var factor = 1d;

            if (battery.original is RapidFiringBatteryStatusOneSide rapidBattery)
            {
                var currentTargetShip = battery.currentTarget.original as ShipLog;
                var processingSeconds = rapidBattery.original.targettingRecords
                    .Where(r => r.location == rapidBattery.side && r.GetTarget() == currentTargetShip)
                    .Select(r => r.processingSeconds)
                    .DefaultIfEmpty(0d)
                    .First();
                factor += processingSeconds / 120d;
            }

            return factor;
        }
    }

    internal sealed class WeaponTargetAssignmentSolverState
    {
        public readonly List<WeaponTargetAssignmentSolver.ShooterRecord> shooters;
        public WeaponTargetAssignmentSolverState(List<WeaponTargetAssignmentSolver.ShooterRecord> shooters)
        {
            this.shooters = shooters;
        }
    }

    public sealed class WeaponTargetAssignmentGainRow
    {
        public int scanOrder;
        public string shooterName;
        public string batteryName;
        public string targetName;
        public double finalGain;
        public double rawGainBeforeStickiness;
        public double distanceYards;
        public double targetSelfFirepower;
        public double targetLongTermThreat;
        public double targetShortTermThreat;
        public double threatDistanceFactor;
        public double targetSurvivability;
        public double targetUrgencyFactor;
        public double currentUnderFirepower;
        public int currentOverConcentrationScore;
        public double tryAddedFirepowerScoreBase;
        public double tryAddedFirepowerScoreEffective;
        public int tryAddedOverconcentrationScore;
        public bool isCurrentTarget;
        public double currentTargetFireEffectivenessFactor;
        public double changeTargetMultiplier;

        // Snapshot before this decision. Remaining mounts have at least one
        // viable target. A director index of -1 means no station was selected.
        public int remainingMounts, candidateMounts, assignedTargets, directorIndex;
        public bool localControl;
        internal WeaponTargetAssignmentSolver.Candidate candidate;
    }

    public sealed class WeaponTargetAssignmentInspectionSession
    {
        readonly WeaponTargetAssignmentSolver solver;
        readonly WeaponTargetAssignmentSolverState state;

        public List<WeaponTargetAssignmentGainRow> CurrentRows { get; private set; } = new();
        public WeaponTargetAssignmentGainRow BestRow { get; private set; }
        public int StepIndex { get; private set; }
        public bool CanStep => BestRow != null && BestRow.finalGain > 0d;

        internal WeaponTargetAssignmentInspectionSession(WeaponTargetAssignmentSolver solver, WeaponTargetAssignmentSolverState state)
        {
            this.solver = solver;
            this.state = state;
            RecomputeDecisionSpace();
        }

        public void RecomputeDecisionSpace()
        {
            CurrentRows = solver.BuildGainRows(state, out var bestRow);
            BestRow = bestRow;
        }

        public bool StepNext()
        {
            if (!CanStep)
                return false;

            var choice = BestRow.candidate;
            WeaponTargetAssignmentSolver.ApplyDecision(choice);
            StepIndex++;
            RecomputeDecisionSpace();
            if (!CanStep) solver.ApplyAssignmentsToOriginal(state);
            else if (choice.battery.plan != null) choice.battery.plan.Apply(partial: true);
            else choice.battery.original.SetFiringTarget(choice.pair.target.original);
            return true;
        }
    }

}
