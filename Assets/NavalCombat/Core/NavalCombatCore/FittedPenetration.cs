namespace NavalCombatCore;

// Fitted SK5 model from the original Unity ShipClassEditor; not a trajectory solver.
public static class FittedPenetration
{
    public static readonly double[] StandardRanges = [2000, 4000, 6000, 8000, 10000, 12000, 15000, 18000, 21000, 24000, 27000, 30000, 33000, 36000];
    public static List<PenetrationTableRecord> Calculate(BatteryRecord battery)
    {
        var rows = new List<PenetrationTableRecord>();
        foreach (var distance in StandardRanges)
        {
            rows.Add(new() { distanceYards=distance,
                rateOfFire=PredictPenetrationRateOfFire(battery,distance),
                rangeBand=PredictPenetrationRangeBand(battery,distance),
                verticalPenetrationInchs=PredictVerticalPenetrationInches(battery,distance),
                horizontalPenetrationInchs=PredictHorizontalPenetrationInches(battery,distance) });
            if (distance >= battery.rangeYards) break;
        }
        return rows;
    }
    static double RoundTenth(double value) => Math.Round(value,1,MidpointRounding.AwayFromZero);
    static double PredictPenetrationRateOfFire(BatteryRecord batteryRecord, double distanceYards)
    {
        const double fixedProcessSeconds = 9.090133d;
        const double equivalentVelocityYardsPerSecond = 371.07068d;
        var cap = 120d / (fixedProcessSeconds + distanceYards / equivalentVelocityYardsPerSecond);
        var inherent = Math.Max(0d, (batteryRecord?.maxRateOfFireShootPerMin ?? 0d) * 2d);
        return RoundTenth(Math.Min(inherent, cap));
    }

    static RangeBand PredictPenetrationRangeBand(BatteryRecord batteryRecord, double distanceYards)
    {
        var rangeYards = batteryRecord?.rangeYards ?? 0d;
        if (rangeYards <= 0d)
            return RangeBand.Short;

        var rel = distanceYards / rangeYards;
        var shellSize = batteryRecord?.shellSizeInch ?? 0d;

        var shortToMedium = 0.56d;
        var mediumToLong = 0.90d;
        var longToExtreme = 1.05d;

        if (rangeYards <= 5900d)
        {
            shortToMedium -= 0.08d;
            mediumToLong -= 0.10d;
        }

        if (shellSize >= 12d)
        {
            shortToMedium += 0.08d;
            mediumToLong += 0.08d;
            longToExtreme += 0.08d;
        }

        if (rel < shortToMedium)
            return RangeBand.Short;
        if (rel < mediumToLong)
            return RangeBand.Medium;
        if (rel < longToExtreme)
            return RangeBand.Long;
        return RangeBand.Extreme;
    }

    static double PredictVerticalPenetrationInches(BatteryRecord batteryRecord, double distanceYards)
    {
        var shellSize = Math.Max(0.1d, batteryRecord?.shellSizeInch ?? 0d);
        var shellWeight = Math.Max(0.1d, batteryRecord?.shellWeightPounds ?? 0d);
        var rangeYards = Math.Max(1d, batteryRecord?.rangeYards ?? 0d);
        var maxRof = batteryRecord?.maxRateOfFireShootPerMin ?? 0d;
        var distanceKyd = distanceYards / 1000d;
        var logShellSize = Math.Log(shellSize);
        var logRange = Math.Log(rangeYards);
        var logValue = -7.19567d
            - 0.596694d * logShellSize
            + 0.702142d * Math.Log(shellWeight)
            + 0.733421d * logRange
            + 0.0331102d * maxRof
            + 0.402345d * distanceKyd
            + 0.00675885d * distanceKyd * distanceKyd
            + 0.0367314d * logShellSize * distanceKyd
            - 0.0718001d * logRange * distanceKyd;

        return RoundTenth(Math.Exp(logValue));
    }

    static double PredictHorizontalPenetrationInches(BatteryRecord batteryRecord, double distanceYards)
    {
        var shellSize = Math.Max(0.1d, batteryRecord?.shellSizeInch ?? 0d);
        var shellWeight = Math.Max(0.1d, batteryRecord?.shellWeightPounds ?? 0d);
        var rangeYards = Math.Max(1d, batteryRecord?.rangeYards ?? 0d);
        var maxRof = batteryRecord?.maxRateOfFireShootPerMin ?? 0d;
        var rel = distanceYards / rangeYards;
        var logValue = -13.5807d
            - 0.404477d * Math.Log(shellSize)
            + 0.492548d * Math.Log(shellWeight)
            + 1.01641d * Math.Log(rangeYards)
            - 0.0211344d * maxRof
            + 3.84280d * rel
            - 1.27663d * rel * rel;

        return RoundTenth(Math.Exp(logValue));
    }

}
