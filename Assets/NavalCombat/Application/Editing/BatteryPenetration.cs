using YYZ;
using NavalCombatCore;
using YYZ.Ballistic;
namespace NavalCombat.Application.Editing;

public enum PenetrationModel { Mixed, Facehard, M79 }
public sealed record BatteryCalculation(BallisticSample Sample, double Delay, IReadOnlyList<PenetrationTableRecord> Records,
    IReadOnlyList<McCoyPlusFacehardM79Row> Trajectories, IReadOnlyList<string> Warnings);
public static class BatteryPenetration
{
    public static readonly double[] StandardRanges = FittedPenetration.StandardRanges;
    public static double[] Targets(BatteryRecord battery, double maximum)
    {
        var ranges = battery.penetrationTableRecords.Where(r => r.distanceYards > 0).Select(r => r.distanceYards).ToArray();
        return (ranges.Length > 0 ? ranges : StandardRanges).Where(r => r < maximum - .5).Append(maximum).Distinct().OrderBy(value => value).ToArray();
    }
    public static double RateOfFire(double time, double delay, double gunRate) => Math.Min(120 / (time + delay), Math.Max(0, gunRate) * 2);
    public static FacehardInput FacehardInputFor(BallisticSample sample)
    {
        var f = FacehardInput.CreateDefault();
        f.ProjectilePresetId = string.IsNullOrWhiteSpace(sample.ProjectilePresetId) ? f.ProjectilePresetId : sample.ProjectilePresetId;
        f.ProjectileDiameter = sample.ProjectileDiameter; f.ProjectileWeight = sample.ProjectileWeight;
        f.ProjectileBodyWeight = sample.ProjectileBodyWeight; f.CapType = sample.CapType;
        f.NoseCondition = FacehardNoseCondition.Intact; f.WindscreenWeight = sample.WindscreenWeight;
        if (f.ProjectilePresetId == "custom")
        {
            f.NoseSchema = sample.NoseSchema; f.JapaneseCapHead = sample.JapaneseCapHead <= 1 ? 1 : 2;
            f.ProjectileLimitQuality = sample.ProjectileLimitQuality; f.ProjectileDamageQuality = sample.ProjectileDamageQuality;
            f.ShatterResistance = sample.ShatterResistance; f.BreakUnderNbl = sample.BreakUnderNbl; f.LightCase = sample.LightCase;
        }
        var weights = FacehardCalculator.FacehardNoseCoveringWeights(f);
        f.WindscreenCapHeadWeight = weights.SchemaKind == FacehardNoseSchema.JapaneseCapHead && weights.CapHead == 2 ? sample.WindscreenCapHeadWeight : 0;
        return f;
    }
    public static McCoyPlusInput TrajectoryInput(BallisticSample sample) => new()
    {
        ProjectileId = sample.Label, BallisticCoefficient = sample.BallisticCoefficient,
        MuzzleVelocity = sample.MuzzleVelocity, MaxRange = sample.MaxRange, RangeUnit = McCoyRangeUnit.Yards,
        DragTable = McCoyPlus.DragPresets().First(p => p.Function == sample.DragFunction).Points,
        DragName = sample.DragFunction.ToString()
    };
    public static BatteryCalculation Calculate(BatteryRecord battery, BallisticSample sample, double delay,
        PenetrationModel model, bool round, CancellationToken token = default, IProgress<BallisticProgress> progress = null)
    {
        if (!double.IsFinite(delay) || delay < 0 || sample.MaxRange <= 0 || sample.MaxRange > McCoyPlus.SweepLimit
            || sample.BallisticCoefficient <= 0 || sample.MuzzleVelocity <= 0 || sample.ProjectileDiameter <= 0
            || sample.ProjectileWeight <= 0 || sample.ProjectileBodyWeight <= 0)
            throw new ArgumentException(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.InvalidProjectile"));
        token.ThrowIfCancellationRequested();
        if (typeof(BallisticSample).GetFields().Any(f => f.GetValue(sample) is double n && (!double.IsFinite(n) || n < 0)))
            throw new ArgumentException(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.ProjectileNonnegative"));
        if (FacehardCalculator.FacehardProjectilePresets.All(p => p.Id != sample.ProjectilePresetId))
            throw new ArgumentException(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.UnknownProjectile"));
        var targets = Targets(battery, sample.MaxRange);
        var f = FacehardInputFor(sample);
        var bridge = new FacehardBridgeInput { ProjectileDiameter = sample.ProjectileDiameter, PlateThickness = f.PlateThickness };
        var calculator = FacehardBridge.Create(f);
        var m79 = M79.DefaultInput(); m79.ProjectileDiameter = sample.ProjectileDiameter; m79.ProjectileWeight = sample.ProjectileWeight;
        var trajectory = TrajectoryInput(sample);
        List<McCoyPlusFacehardM79Row> rows;
        List<string> warnings;
        if (model == PenetrationModel.Mixed)
        {
            var result = McCoyPlusFacehardM79.Calculate(new() { McCoy = trajectory, Facehard = bridge, M79 = m79 }, targets, calculator, token, progress);
            rows = result.Rows; warnings = result.Warnings;
        }
        else
        {
            var result = McCoyPlus.CalculateTargetsParallel(trajectory, targets, cancellationToken: token, progress: progress);
            rows = []; warnings = result.Warnings;
            foreach (var r in result.Rows)
            {
                token.ThrowIfCancellationRequested();
                double? v, h;
                if (model == PenetrationModel.Facehard)
                {
                    var vertical = McCoyPlusFacehard.SolvePenetrationThicknessForRow(bridge, r, r.FallAngleDegrees, calculator);
                    var horizontal = McCoyPlusFacehard.SolvePenetrationThicknessForRow(bridge, r, 90 - r.FallAngleDegrees, calculator, true);
                    v = vertical.PenetrationInches; h = horizontal.PenetrationInches;
                    if (vertical.Warning != null) warnings.Add(vertical.Warning);
                    if (horizontal.Warning != null) warnings.Add(horizontal.Warning);
                }
                else
                {
                    var vertical = McCoyPlusM79.SolvePenetrationThicknessForRow(m79, r, r.FallAngleDegrees);
                    var horizontal = McCoyPlusM79.SolvePenetrationThicknessForRow(m79, r, 90 - r.FallAngleDegrees, true);
                    v = vertical.PenetrationInches; h = horizontal.PenetrationInches;
                    if (vertical.Warning != null) warnings.Add(vertical.Warning);
                    if (horizontal.Warning != null) warnings.Add(horizontal.Warning);
                }
                rows.Add(new() { Range = r.Range, Time = r.Time, Velocity = r.Velocity, ElevationDegrees = r.ElevationDegrees,
                    FallAngleDegrees = r.FallAngleDegrees, Trajectory = r.Trajectory, PenetrationInches = v, HorizontalPenetrationInches = h });
                progress?.Report(new(BallisticStage.Penetration, rows.Count, result.Rows.Count));
            }
        }
        token.ThrowIfCancellationRequested();
        // An incomplete sweep must never silently replace a complete game table.
        if (targets.Any(t => !rows.Any(r => Math.Abs(r.Range - t) < .5))) throw new InvalidOperationException(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.UnsolvedRanges"));
        if (rows.Any(r => r.PenetrationInches == null || r.HorizontalPenetrationInches == null))
            warnings.Add(ServiceLocator.Get<ILocalizeService>().Get("Shipyard.UnresolvedPenetration"));
        double R(double n) => round ? Math.Round(n, 1, MidpointRounding.AwayFromZero) : n;
        var records = rows.OrderBy(r => r.Range).Select(r => new PenetrationTableRecord
        {
            distanceYards = Math.Abs(r.Range - sample.MaxRange) <= .5 ? StandardRanges.Where(t => t >= sample.MaxRange - .5).DefaultIfEmpty(sample.MaxRange).First() : r.Range,
            rateOfFire = R(RateOfFire(r.Time, delay, battery.maxRateOfFireShootPerMin)),
            rangeBand = Sk5RangeBandRules.FromAngleOfFallDeg(r.FallAngleDegrees),
            verticalPenetrationInchs = R(r.PenetrationInches ?? 0), horizontalPenetrationInchs = R(r.HorizontalPenetrationInches ?? 0)
        }).ToArray();
        return new(sample.Clone(), delay, records, rows, warnings);
    }
    public static void Apply(BatteryRecord battery, BatteryCalculation result)
    {
        battery.rangeYards = result.Sample.MaxRange; battery.shellSizeInch = result.Sample.ProjectileDiameter;
        battery.shellWeightPounds = result.Sample.ProjectileWeight; battery.UpdateDamageRatingDefault();
        battery.penetrationTableRecords = result.Records.ToList();
        battery.metaInfoMcCoyOkun = new() { ballisticSample = result.Sample.Clone(), fallToNextFireSeconds = result.Delay };
    }
}
