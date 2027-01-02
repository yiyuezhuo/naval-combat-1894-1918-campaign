
using System.Collections.Generic;
using System.Linq;
using System;
using GeographicLib;


namespace NavalCombatCore
{
    public interface IExtrapolable : IDF4Model
    {
        LowLevelCoursePlanner.ExtrapolatedRecord.Role GetRole();

        // Control related
        ControlMode GetControlMode();
        IExtrapolable GetFollowedTarget();
        double GetFollowDistanceYards();
        IExtrapolable GetRelativeToTarget();
        double GetRelativeToTargetDistanceYards();
        double GetRelativeToTargetAzimuth();
        bool GetRelativeToTargetAbsolute();

        // Effect related
        void SetDesiredHeadingDeg(double desiredHeadingDeg);
    }

    public class LowLevelCoursePlanner
    {
        public double angleStepDeg => CoreParameter.Instance.angleStepDeg; // 360 / 18 = 20 test angles => (0, 18, 36, 54, ...)
        public class ExtrapolatedRecord : IDF4Model
        {
            public IExtrapolable original;

            public enum Role
            {
                Line, // normal scoring
                Screen, // Light forces get formation orders from TorpedoBoatPlanner.
                Disengage // Noncombatants open the range.
            }

            // Frozen States
            public ControlMode controlMode;
            public ExtrapolatedRecord followedTarget;
            public double followDistanceYards;
            public ExtrapolatedRecord relativeToTarget;
            public double relativeToTargetDistanceYards;
            public double relativeToTargetAzimuth;
            public bool relativeToTargetAbsolute;

            public Role role = Role.Line;

            // Planner State
            public double latitudeDeg;
            public double longitudeDeg;
            public double headingDeg;
            public double speedKnots;

            public override string ToString()
            {
                return $"ExtrapolatedRecord({original})";
            }

            public double GetLatitudeDeg() => latitudeDeg;
            public double GetLongitudeDeg() => longitudeDeg;
            public double GetHeadingDeg() => headingDeg;
            public double GetSpeedKnots() => speedKnots;

            public ExtrapolatedRecord ResetDF4ToOriginal()
            {
                latitudeDeg = original.GetLatitudeDeg();
                longitudeDeg = original.GetLongitudeDeg();
                headingDeg = original.GetHeadingDeg();
                speedKnots = original.GetSpeedKnots();
                return this;
            }

            public void DoExtrapolate(double simulationSeconds)
            {
                if (controlMode == ControlMode.FollowTarget && followedTarget != null)
                {
                    var distanceMeter = followDistanceYards * MeasureUtils.yardToMeter;
                    var inverseLine = Geodesic.WGS84.InverseLine(followedTarget.latitudeDeg, followedTarget.longitudeDeg, latitudeDeg, longitudeDeg);
                    inverseLine.Position(distanceMeter, out var lat2, out var lon2, out var azi2);
                    latitudeDeg = (double)lat2;
                    longitudeDeg = (double)lon2;
                    headingDeg = (double)azi2;
                }
                else if (controlMode == ControlMode.RelativeToTarget && relativeToTarget != null)
                {
                    var azi = relativeToTargetAbsolute
                        ? MeasureUtils.NormalizeAngle(relativeToTargetAzimuth)
                        : MeasureUtils.NormalizeAngle(relativeToTargetAzimuth + relativeToTarget.headingDeg);
                    var distMeter = relativeToTargetDistanceYards * MeasureUtils.yardToMeter;
                    Geodesic.WGS84.Direct(relativeToTarget.latitudeDeg, relativeToTarget.longitudeDeg, azi, distMeter, out var lat2, out var lon2);
                    latitudeDeg = (double)lat2;
                    longitudeDeg = (double)lon2;
                    headingDeg = relativeToTarget.headingDeg;
                }
                else // (controlMode == ControlMode.Independent)
                {
                    var moveDistanceMeter = speedKnots / 3600 * simulationSeconds * MeasureUtils.navalMileToMeter;
                    double arcLength = Geodesic.WGS84.Direct(latitudeDeg, longitudeDeg, headingDeg, moveDistanceMeter, out var lat2, out var lon2);
                    latitudeDeg = (double)lat2;
                    longitudeDeg = (double)lon2;
                }
            }

            public ExtrapolatedRecord GetControlLead()
            {
                if (controlMode == ControlMode.RelativeToTarget)
                {
                    return relativeToTarget.GetControlLead();
                }
                else if (controlMode == ControlMode.FollowTarget)
                {
                    return followedTarget.GetControlLead();
                }
                return this; // Independent or unsupported mode control itself.
            }

        }

        public (List<ExtrapolatedRecord>, Dictionary<IExtrapolable, ExtrapolatedRecord>, Dictionary<ExtrapolatedRecord, List<ExtrapolatedRecord>>) Setup(IEnumerable<IExtrapolable> objects)
        {
            var records = objects.Select(f => new ExtrapolatedRecord()
            {
                original = f,
                controlMode = f.GetControlMode(),
                followDistanceYards = f.GetFollowDistanceYards(), // Calculate the current distance or just use the setting distance?
                relativeToTargetDistanceYards = f.GetRelativeToTargetDistanceYards(),
                relativeToTargetAzimuth = f.GetRelativeToTargetAzimuth(),
                relativeToTargetAbsolute = f.GetRelativeToTargetAbsolute(),
                role = f.GetRole(),
            }.ResetDF4ToOriginal()).ToList();

            // Correct Invalid controlMode (E.X a unit is set to follow an invalid target would be treated as independent)

            var originalToRecords = records.ToDictionary(r => r.original, r => r);

            foreach (var record in records)
            {
                if (record.controlMode == ControlMode.FollowTarget)
                {
                    var followedTarget = record.original.GetFollowedTarget();
                    if (followedTarget == null || !originalToRecords.ContainsKey(followedTarget))
                    {
                        record.controlMode = ControlMode.Independent;
                    }
                    else
                    {
                        record.followedTarget = originalToRecords[followedTarget];
                    }
                }
                else if (record.controlMode == ControlMode.RelativeToTarget)
                {
                    var relativeToTarget = record.original.GetRelativeToTarget();
                    if (relativeToTarget == null || !originalToRecords.ContainsKey(relativeToTarget))
                    {
                        record.controlMode = ControlMode.Independent;
                    }
                    else
                    {
                        record.relativeToTarget = originalToRecords[relativeToTarget];
                    }
                }
            }

            var _leadToSubInducedRecords = records.GroupBy(g =>
            {
                var ret = g.GetControlLead();
                // System.Diagnostics.Debug.Assert(ret != null);
                if (ret == null)
                {
                    throw new ArgumentException($"{g} => {ret}");
                }
                return ret;
            }).ToList();
            var leadToSubInducedRecords = _leadToSubInducedRecords.ToDictionary(g => g.Key, g => g.ToList());

            return (records, originalToRecords, leadToSubInducedRecords);
        }

        public void DoExtrapolatePair(ExtrapolatedRecord leadRecord, List<ExtrapolatedRecord> subRecords, double extrapolateSeconds)
        {
            leadRecord.DoExtrapolate(extrapolateSeconds);
            foreach (var subRecord in subRecords)
            {
                // Setup includes the lead in its own group. Project it once,
                // and start each follower trial from the same measured fix.
                if (subRecord == leadRecord) continue;
                subRecord.ResetDF4ToOriginal();
                subRecord.DoExtrapolate(extrapolateSeconds);
            }
        }

        public void DoExtrapolate(Dictionary<ExtrapolatedRecord, List<ExtrapolatedRecord>> leadToSubInducedRecords, double extrapolateSeconds)
        {
            foreach (var (leadRecord, subRecords) in leadToSubInducedRecords)
            {
                DoExtrapolatePair(leadRecord, subRecords, extrapolateSeconds);
            }
        }

        public void Plan(IEnumerable<IExtrapolable> friendlyObjects, IEnumerable<IExtrapolable> enemyObjects, double extrapolateSeconds)
        {
            var (_, _, friendlyLeadToSubInducedRecords) = Setup(friendlyObjects);
            var (enemyRecords, objectToEnemyRecord, enemyLeadToSubInducedRecords) = Setup(enemyObjects);

            // Naive Enemy Extrapolation
            DoExtrapolate(enemyLeadToSubInducedRecords, extrapolateSeconds);

            // Greedy friendly extrapolation based search
            var contacts = enemyRecords.Select(r => r.original).OfType<ShipLog>().ToList();
            var battleships = enemyRecords.Where(r => r.original is ShipLog s &&
                    s.operationalState == ShipOperationalState.Operational &&
                    s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser)
                .Select(r => (r, GunEngagement.DesignRange((ShipLog)r.original))).ToList();
            TorpedoBoatPlanner boats = null;
            foreach (var (friendlyLeadRecord, friendlySubRecords) in friendlyLeadToSubInducedRecords)
            {
                if (friendlyLeadRecord.original is ShipLog lead && lead.GetControlRoot() == lead &&
                    (lead.IsTorpedoCraft() || lead.shipClass.type == ShipType.LightCruiser) &&
                    lead.CanLeadTorpedoDivision(friendlySubRecords.Select(r => (ShipLog)r.original)))
                {
                    boats ??= new TorpedoBoatPlanner(enemyRecords, friendlyLeadToSubInducedRecords.Keys, extrapolateSeconds);
                    boats.Plan(lead, friendlySubRecords.Select(r => (ShipLog)r.original).ToList());
                    continue;
                }
                if (friendlyLeadRecord.original is not ShipLog head) continue;
                var focus = GunEngagement.Focus(head, contacts);
                if (focus == null) continue;
                var target = objectToEnemyRecord[focus];
                var patrol = head.cruiserOrder;
                var formation = friendlySubRecords.Select(r => (ShipLog)r.original);
                var engagement = new GunEngagement(formation, focus);
                double best = double.NegativeInfinity, course = head.headingDeg;
                for (var angle = 0d; angle < 360; angle += angleStepDeg)
                {
                    friendlyLeadRecord.ResetDF4ToOriginal();
                    friendlyLeadRecord.headingDeg = angle;
                    if (patrol != null) friendlyLeadRecord.speedKnots = patrol.speed;
                    DoExtrapolatePair(friendlyLeadRecord, friendlySubRecords, extrapolateSeconds);
                    double turn = MeasureUtils.GetPositiveAngleDifference(angle, head.headingDeg) / 90;
                    double score = friendlyLeadRecord.role == ExtrapolatedRecord.Role.Disengage
                        ? MeasureStats.Approximation.HaversineDistanceYards(friendlyLeadRecord, target) / 2000
                        : engagement.Score(friendlySubRecords, target);
                    if (patrol != null)
                        score = .55 * score - patrol.Cost(friendlyLeadRecord, target, engagement, battleships);
                    // An instantaneous reversal in the projection costs real
                    // time under helm. Prefer keeping the current tack on ties.
                    score -= .18 * turn * turn;
                    if (score > best) (best, course) = (score, angle);
                }
                friendlyLeadRecord.original.SetDesiredHeadingDeg(course);
            }
        }
    }
}
