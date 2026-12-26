using System;
using System.Collections.Generic;
using System.Linq;

namespace NavalCombatCore;

[Flags]
public enum TorpedoFireBlock
{
    None = 0, MountUnavailable = 1, Empty = 2, Doctrine = 4, Unsafe = 8,
    NoSolution = 16, Range = 32, Arc = 64, Surprise = 128,
    Salvo = 256, Score = 512, Reserve = 1024, NoVisualContact = 2048, NoSetting = 4096
}

/// <summary>Read-only evaluation shared by launch execution and inspection.</summary>
public sealed record TorpedoFireEvaluation(
    double SpeedKnots, double RangeYards, double CurrentDistanceYards,
    bool HasSolution, double Azimuth, double InterceptionYards, double ArrivalSeconds,
    double TimeFactor, double RangeFactor, double Score, double Threshold, TorpedoFireBlock Blocks)
{
    public bool CanFire => Blocks == TorpedoFireBlock.None;
    // A player can overrule the AI's range policy and opportunity thresholds only.
    const TorpedoFireBlock Advice = TorpedoFireBlock.Doctrine | TorpedoFireBlock.Score | TorpedoFireBlock.Reserve;
    public TorpedoFireBlock ManualBlocks => Blocks & ~Advice;
    public bool CanFireManually => HasSolution && ManualBlocks == TorpedoFireBlock.None;

    internal static TorpedoFireBlock Readiness(ShipLog shooter, TorpedoMountStatusRecord mount)
    {
        var blocks = TorpedoFireBlock.None;
        if (!mount.IsOperational()) blocks |= TorpedoFireBlock.MountUnavailable;
        if (mount.currentLoad <= 0) blocks |= TorpedoFireBlock.Empty;
        if (!shooter.torpedoSectorStatus.CanLaunch()) blocks |= TorpedoFireBlock.Salvo;
        if (shooter.IsSurpriseRestricted()) blocks |= TorpedoFireBlock.Surprise;
        return blocks;
    }

    public static IReadOnlyList<TorpedoFireEvaluation> Evaluate(
        ShipLog shooter, ShipLog target, TorpedoMountStatusRecord mount, TorpedoAttackContext context)
    {
        var sector = shooter.torpedoSectorStatus;
        var remaining = sector.GetAmmunitionMagazinePlusLoaded();
        var distance = MeasureStats.Approximation.CalculateDistanceKmAndBearingDeg(
            shooter.position.LatDeg, shooter.position.LonDeg, target.position.LatDeg, target.position.LonDeg).Item1
            * 1000 * MeasureUtils.meterToYard;
        if (!NavalGameState.Instance.CanSee(shooter, target))
            return shooter.shipClass.torpedoSector.torpedoSettings.Select(setting => new TorpedoFireEvaluation(
                setting.speedKnots, setting.rangeYards, distance, false, 0, 0, 0, 0, 0, 0,
                TorpedoFirePolicy.Threshold(remaining), TorpedoFireBlock.NoVisualContact)).ToList();
        var common = Readiness(shooter, mount);
        // The doctrine limit governs automatic fire and AI advice, never a bearing-only order.
        if (!shooter.doctrine.GetMaximumFiringDistanceYardsForTorpedo().IsGreaterThanIfSpecified(distance))
            common |= TorpedoFireBlock.Doctrine;
        if (remaining <= 0) common |= TorpedoFireBlock.Empty;
        var results = new List<TorpedoFireEvaluation>();
        foreach (var setting in shooter.shipClass.torpedoSector.torpedoSettings)
        {
            var supplementary = context.GetOrCalculateFireComplexSupplementary(shooter, target, setting.speedKnots);
            var solution = supplementary.interceptionPointSolverResult;
            var blocks = common;
            if (!supplementary.isSafeToFire) blocks |= TorpedoFireBlock.Unsafe;
            else if (!solution.success) blocks |= TorpedoFireBlock.NoSolution;
            var score = 0d;
            var timeFactor = 0d;
            var rangeFactor = 0d;
            if (solution.success)
            {
                if (solution.distanceYards >= setting.rangeYards) blocks |= TorpedoFireBlock.Range;
                if (!mount.MountRecord.IsInArc(MeasureUtils.NormalizeAngle(solution.azimuth - shooter.headingDeg))) blocks |= TorpedoFireBlock.Arc;
                timeFactor = TorpedoFirePolicy.TimeFactor(solution.arrivalSeconds);
                rangeFactor = setting.rangeYards > 0 ? TorpedoFirePolicy.RangeFactor(solution.distanceYards / setting.rangeYards) : 0;
                score = TorpedoFirePolicy.Score(solution.distanceYards, setting.rangeYards, setting.speedKnots);
                if (!TorpedoFirePolicy.ShouldFire(score, remaining))
                    blocks |= remaining <= TorpedoFirePolicy.ReserveCount ? TorpedoFireBlock.Reserve : TorpedoFireBlock.Score;
            }
            results.Add(new(setting.speedKnots, setting.rangeYards, distance, solution.success,
                solution.azimuth, solution.distanceYards, solution.arrivalSeconds,
                timeFactor, rangeFactor, score, TorpedoFirePolicy.Threshold(remaining), blocks));
        }
        return results;
    }

    public static TorpedoFireEvaluation BestEligible(IEnumerable<TorpedoFireEvaluation> evaluations)
        => evaluations.Where(e => e.CanFire).MaxBy(e => e.Score);

    public static IReadOnlyList<TorpedoFireEvaluation> EvaluateManual(
        ShipLog shooter, ShipLog target, TorpedoMountStatusRecord mount, TorpedoAttackContext context)
    {
        return Evaluate(shooter, target, mount, context).Select(e =>
        {
            if (!double.IsFinite(e.SpeedKnots) || e.SpeedKnots <= 0 || !double.IsFinite(e.RangeYards) || e.RangeYards <= 0)
                return e with { Blocks = e.Blocks | TorpedoFireBlock.NoSetting };
            if (!e.CanFireManually || target.speedKnots == 0) return e;
            // The shared AI check covers the current bearing. Also check the actual lead angle.
            var (lat, lon) = MeasureStats.Approximation.CalculateNewPosition(
                shooter.position.LatDeg, shooter.position.LonDeg, e.Azimuth, e.InterceptionYards / MeasureUtils.meterToYard);
            return NavalCombatServices.GetMaskCheckService().IsSafeToFireTorpedoAt(shooter, new LatLon(lat, lon))
                ? e : e with { Blocks = e.Blocks | TorpedoFireBlock.Unsafe };
        }).ToList();
    }

    public static void LaunchManual(ShipLog shooter, ShipLog target, string mountId, double speedKnots, double rangeYards)
    {
        var mount = shooter.torpedoSectorStatus.mountStatus.FirstOrDefault(m => m.objectId == mountId);
        if (mount == null || string.IsNullOrEmpty(mountId))
            throw new InvalidOperationException("This torpedo mount is unavailable.");
        using var gunnery = GunneryFireContext.Begin();
        using var context = TorpedoAttackContext.Begin();
        var solution = EvaluateManual(shooter, target, mount, context)
            .FirstOrDefault(e => e.SpeedKnots == speedKnots && e.RangeYards == rangeYards);
        if (solution?.CanFireManually != true)
            throw new InvalidOperationException("This mount and setting cannot fire at the selected target.");
        mount.Launch(shooter, target, solution.Azimuth, solution.SpeedKnots, solution.RangeYards);
    }
}

public sealed record BearingOnlyTube(int MountIndex, int TubeIndex, TorpedoFireBlock Blocks)
{
    public bool CanFire => Blocks == TorpedoFireBlock.None;
}

// The point defines a bearing, not a tracked target. No interception or AI opportunity test.
public sealed record BearingOnlySolution(double DistanceYards, double BearingDeg, TorpedoSetting Setting,
    IReadOnlyList<BearingOnlyTube> Tubes)
{
    public static BearingOnlySolution Evaluate(ShipLog shooter, LatLon point)
    {
        var (distance, bearing) = MeasureUtils.MeasurePoint(shooter.position, point);
        var settings = shooter.shipClass.torpedoSector.torpedoSettings
            .Where(s => s.speedKnots > 0 && s.rangeYards > 0 && double.IsFinite(s.speedKnots) && double.IsFinite(s.rangeYards))
            .OrderByDescending(s => s.speedKnots).ToList();
        var setting = settings.FirstOrDefault(s => distance < s.rangeYards);
        var common = TorpedoFireBlock.None;
        if (setting == null) common |= settings.Count == 0 ? TorpedoFireBlock.NoSetting : TorpedoFireBlock.Range;
        if (!double.IsFinite(distance) || !double.IsFinite(bearing) || distance <= 0)
            common |= TorpedoFireBlock.NoSolution;
        else if (!NavalCombatServices.GetMaskCheckService().IsSafeToFireTorpedoAt(shooter, point))
            common |= TorpedoFireBlock.Unsafe;

        var tubes = new List<BearingOnlyTube>();
        var mounts = shooter.torpedoSectorStatus.mountStatus;
        for (int i = 0; i < mounts.Count; i++)
        {
            var mount = mounts[i];
            var blocks = common | TorpedoFireEvaluation.Readiness(shooter, mount);
            if (!mount.MountRecord.IsInArc(MeasureUtils.NormalizeAngle(bearing - shooter.headingDeg)))
                blocks |= TorpedoFireBlock.Arc;
            // Loads are pooled by mount. Number its empty slots first as tubes are expended.
            for (int j = 0; j < mount.barrels; j++)
                tubes.Add(new(i, j, j < mount.barrels - mount.currentLoad ? blocks | TorpedoFireBlock.Empty : blocks));
        }
        return new(distance, bearing, setting, tubes.OrderByDescending(t => t.CanFire).ToArray());
    }

    public static void Launch(ShipLog shooter, LatLon point, int mountIndex, int tubeIndex)
    {
        var solution = Evaluate(shooter, point);
        if (!solution.Tubes.Any(t => t.MountIndex == mountIndex && t.TubeIndex == tubeIndex && t.CanFire))
            throw new InvalidOperationException("This tube cannot fire at the selected point.");
        shooter.torpedoSectorStatus.mountStatus[mountIndex].Launch(shooter, null, solution.BearingDeg,
            solution.Setting.speedKnots, solution.Setting.rangeYards);
    }
}
