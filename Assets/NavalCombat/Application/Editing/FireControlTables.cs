using NavalCombatCore;
namespace NavalCombat.Application.Editing;
// Standard tables and interpolation ported from the Unity ShipClassEditor.
public static class FireControlTables
{
    static readonly double[] StandardFireControlSpeedThresholds =
    {
        9f, 18f, 27f, 36f, 45f
    };

    static readonly Dictionary<string, string> StandardFireControlTableData = new()
    {
        { "1Q1", "14,8,8,5,6,4,5,3;9,6,6,3,4,2,3,2;7,4,4,3,3,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1" },
        { "2Q1", "11,6,7,4,5,3,4,2;7,4,4,3,3,2,2,1;6,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1;4,2,3,2,2,1,1,1" },
        { "1R1", "11,7,7,4,5,3,4,2;8,5,5,3,3,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,3,3,2,2,1,1,1" },
        { "2R1", "9,5,5,3,4,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1" },
        { "1S1", "12,7,7,4,5,3,4,3;8,5,5,3,3,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1" },
        { "2S1", "9,6,6,3,4,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;4,2,2,1,2,1,1,1" },
        { "1T1", "10,6,6,4,5,3,4,2;7,4,4,3,3,2,2,1;5,3,3,2,2,1,2,1;4,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1" },
        { "2T1", "8,5,5,3,4,2,3,2;5,3,3,2,2,1,2,1;4,3,3,2,2,1,1,1;3,2,2,1,1,1,1,1;3,2,2,1,1,1,1,1" },
        { "1U1", "9,5,5,3,4,2,3,2;6,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1" },
        { "2U1", "7,4,4,2,3,2,2,1;4,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1;3,2,2,1,1,1,1,1" },
        { "1V1", "13,8,8,5,5,3,4,3;8,5,5,3,4,2,3,2;7,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1" },
        { "1W1", "11,6,7,4,5,3,4,2;7,4,4,3,3,2,2,1;6,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1" },
        { "2W1", "8,5,5,3,4,2,3,2;5,3,3,2,2,1,2,1;4,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1" },
        { "1X1", "11,6,7,4,5,3,4,2;7,4,4,3,3,2,2,1;6,3,3,2,2,1,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1" },
        { "2X1", "8,5,5,3,4,2,3,2;5,3,3,2,2,1,2,1;4,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1" },
        { "1Y1", "9,5,5,3,4,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1" },
        { "2Y1", "7,4,4,3,3,2,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1;3,2,2,1,1,1,1,1" },
        { "1Z1", "7,4,4,3,3,2,2,1;5,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1;3,2,2,1,1,1,1,1" },
        { "2Z1", "6,3,3,2,2,1,2,1;4,2,2,1,2,1,1,1;3,2,2,1,1,1,1,1;2,1,1,1,1,1,1,0;2,1,1,1,1,1,1,0" },
        { "1G2", "21,13,15,10,12,8,10,7;15,9,11,7,9,5,7,5;12,8,9,6,7,4,6,4;10,7,7,5,6,4,5,3;9,6,7,4,5,3,5,3" },
        { "2G2", "16,10,12,7,9,6,8,5;12,7,8,5,7,4,6,4;10,6,7,4,5,3,5,3;8,5,6,4,5,3,4,2;7,5,5,3,4,3,4,2" },
        { "1H2", "23,14,16,10,13,8,11,7;17,11,12,8,10,6,9,5;15,9,11,7,9,5,7,5;13,8,9,6,7,5,6,4;12,8,9,5,7,4,6,4" },
        { "2H2", "17,11,12,8,10,6,8,5;13,8,9,6,7,5,6,4;11,7,8,5,6,4,5,3;10,6,7,4,6,4,5,3;9,6,7,4,5,3,4,3" },
        { "1J2", "19,12,14,9,11,7,9,6;13,8,10,6,8,5,7,4;11,7,8,5,6,4,5,3;9,6,7,4,5,3,5,3;8,5,6,4,5,3,4,3" },
        { "2J2", "15,9,11,7,8,5,7,5;10,7,7,5,6,4,5,3;9,5,6,4,5,3,4,3;7,5,5,3,4,3,4,2;7,4,5,3,4,2,3,2" },
        { "1K2", "18,11,13,8,10,7,9,6;13,8,9,6,7,5,6,4;11,7,8,5,6,4,5,3;9,6,6,4,5,3,4,3;8,5,6,4,5,3,4,3" },
        { "1M2", "16,10,11,7,8,5,7,4;11,7,8,5,6,4,5,3;9,6,6,4,5,3,4,2;8,5,5,3,4,2,3,2;7,5,5,3,4,2,3,2" },
        { "2M2", "13,8,8,5,6,4,5,3;9,6,6,4,4,3,4,2;7,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;6,4,4,2,3,2,2,1" },
        { "1N2", "16,10,12,7,9,6,8,5;11,7,8,5,7,4,6,4;9,6,7,4,5,3,5,3;8,5,6,4,5,3,4,2;7,5,5,3,4,3,4,2" },
        { "2N2", "13,8,9,6,7,5,6,4;9,6,6,4,5,3,4,3;7,5,5,3,4,3,4,2;6,4,4,3,4,2,3,2;6,4,4,3,3,2,3,2" },
        { "1Q2", "14,9,9,6,7,4,6,4;10,6,7,4,5,3,4,3;8,5,5,3,4,3,3,2;7,4,5,3,3,2,3,2;6,4,4,3,3,2,3,2" },
        { "2Q2", "11,7,7,5,5,3,4,3;8,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;5,3,4,2,3,2,2,1;5,3,3,2,2,2,2,1" },
        { "1R2", "11,7,8,5,6,4,5,3;8,5,5,3,4,3,3,2;7,4,4,3,3,2,3,2;6,4,4,2,3,2,2,1;5,3,3,2,3,2,2,1" },
        { "1S2", "12,8,8,5,6,4,5,3;9,5,6,4,4,3,4,2;7,4,5,3,4,2,3,2;6,4,4,2,3,2,2,2;5,3,4,2,3,2,2,1" },
        { "2S2", "9,6,6,4,5,3,4,2;7,4,4,3,3,2,3,2;5,3,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,3,3,2,2,1,2,1" },
        { "1T2", "10,7,7,4,5,3,4,3;7,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;5,3,3,2,3,2,2,1;5,3,3,2,2,1,2,1" },
        { "2T2", "8,5,5,3,4,3,3,2;6,4,4,2,3,2,2,1;5,3,3,2,2,1,2,1;4,3,3,2,2,1,2,1;4,2,2,2,2,1,1,1" },
        { "1V2", "13,8,8,5,6,4,5,3;9,6,6,4,4,3,4,2;7,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;6,4,4,2,3,2,2,1" },
        { "1W2", "11,7,7,4,5,3,4,3;8,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;5,3,3,2,3,2,2,1;5,3,3,2,2,2,2,1" },
        { "2W2", "8,5,6,3,4,3,3,2;6,4,4,2,3,2,2,2;5,3,3,2,2,2,2,1;4,3,3,2,2,1,2,1;4,2,2,2,2,1,2,1" },
        { "1X2", "11,7,7,4,5,3,4,3;8,5,5,3,4,2,3,2;6,4,4,3,3,2,3,2;5,3,3,2,3,2,2,1;5,3,3,2,2,2,2,1" },
        { "2X2", "8,5,6,3,4,3,3,2;6,4,4,2,3,2,2,2;5,3,3,2,2,2,2,1;4,3,3,2,2,1,2,1;4,2,2,2,2,1,2,1" },
        { "2Y2", "7,4,5,3,3,2,3,2;5,3,3,2,2,2,2,1;4,3,3,2,2,1,2,1;3,2,2,1,2,1,1,1;3,2,2,1,2,1,1,1" },
        { "1A3", "29,20,23,16,19,14,17,12;26,18,20,14,17,12,15,10;24,17,18,13,16,11,14,10;22,15,17,12,15,10,13,9;21,15,17,12,14,10,12,9" },
        { "2A3", "22,15,17,12,14,10,13,9;19,13,15,10,13,9,11,8;18,12,14,10,12,8,10,7;16,12,13,9,11,8,10,7;16,11,12,9,10,7,9,7" },
        { "1B3", "28,20,22,15,18,13,16,11;23,16,18,12,15,10,13,9;20,14,16,11,13,9,12,8;18,13,14,10,12,8,11,7;17,12,13,9,11,8,10,7" },
        { "2B3", "21,15,16,12,14,10,12,9;17,12,13,9,11,8,10,7;15,11,12,8,10,7,9,6;14,10,11,8,9,6,8,6;13,9,10,7,9,6,8,5" },
        { "1C3", "26,18,20,14,17,12,15,11;20,14,15,11,13,9,12,8;17,12,13,9,11,8,10,7;15,10,12,8,10,7,9,6;14,10,11,7,9,6,8,6" },
        { "1D3", "26,18,21,14,17,12,16,11;23,16,18,13,15,11,14,9;21,15,17,12,14,10,13,9;20,14,16,11,13,9,12,8;19,13,15,10,13,9,11,8" },
        { "1E3", "25,17,20,14,16,12,15,10;20,14,16,11,13,9,12,8;18,13,14,10,12,8,11,7;16,11,13,9,11,8,10,7;15,11,12,8,10,7,9,6" },
        { "2E3", "19,13,15,10,12,9,11,8;15,11,12,8,10,7,9,6;14,10,11,7,9,6,8,6;12,9,10,7,8,6,7,5;12,8,9,6,8,5,7,5" },
        { "1F3", "23,16,18,13,15,11,14,10;18,12,14,10,12,8,10,7;15,11,12,8,10,7,9,6;13,9,10,7,9,6,8,5;12,9,10,7,8,6,7,5" },
        { "2F3", "18,13,14,10,12,8,11,7;14,10,11,7,9,6,8,6;12,8,9,6,8,5,7,5;10,7,8,6,7,5,6,4;10,7,7,5,6,4,6,4" },
        { "1G3", "21,14,16,11,14,9,12,8;16,11,12,8,11,7,9,6;14,9,11,7,9,6,8,5;12,8,9,6,8,5,7,5;11,7,9,6,7,5,7,4" },
        { "2G3", "16,11,13,9,11,7,10,6;12,8,10,6,8,5,7,5;11,7,8,6,7,5,6,4;9,6,7,5,6,4,5,4;9,6,7,4,6,4,5,3" },
        { "1H3", "23,15,18,12,15,10,13,9;19,12,15,10,12,8,11,7;17,11,13,9,11,7,10,6;15,10,12,8,10,7,9,6;14,9,11,7,9,6,8,6" },
        { "2H3", "17,11,13,9,11,8,10,7;14,9,11,7,9,6,8,5;12,8,10,6,8,5,7,5;11,7,9,6,7,5,7,4;11,7,8,6,7,5,6,4" },
        { "1J3", "19,13,15,10,12,8,11,7;14,10,11,7,9,6,8,6;12,8,10,6,8,5,7,5;11,7,8,6,7,5,6,4;10,7,8,5,7,4,6,4" },
        { "2J3", "15,10,11,8,10,6,9,6;11,7,9,6,7,5,7,4;10,6,7,5,6,4,6,4;8,6,6,4,5,4,5,3;8,5,6,4,5,3,5,3" },
        { "1K3", "18,12,14,10,12,8,11,7;14,9,11,7,9,6,8,5;12,8,9,6,8,5,7,5;10,7,8,5,7,5,6,4;10,6,7,5,6,4,6,4" },
        { "1M3", "16,11,12,8,9,6,8,5;12,8,9,6,7,5,6,4;10,7,8,5,6,4,5,3;9,6,7,4,5,3,4,3;8,6,6,4,5,3,4,3" },
        { "1N3", "16,11,13,8,11,7,9,6;12,8,10,6,8,5,7,5;10,7,8,5,7,5,6,4;9,6,7,5,6,4,5,4;8,6,7,4,6,4,5,3" },
        { "1Q3", "14,9,10,7,8,5,7,5;11,7,8,5,6,4,5,3;9,6,7,4,5,3,4,3;8,5,6,4,5,3,4,3;7,5,5,3,4,3,4,2" },
        { "1S3", "12,8,9,6,7,5,6,4;9,6,7,4,5,4,5,3;8,5,6,4,5,3,4,3;7,5,5,3,4,3,3,2;6,4,5,3,4,2,3,2" },
    };

    public static bool TryGetStandardFireControlTableRecords(BatteryRecord batteryRecord, out string fullCode, out List<FireControlTableRecord> records)
    {
        fullCode = BuildFireControlFullCode(batteryRecord);
        records = null;
        if (string.IsNullOrEmpty(fullCode) || !StandardFireControlTableData.TryGetValue(fullCode, out var tableData))
            return false;

        records = ParseStandardFireControlTable(tableData);
        return true;
    }

    readonly struct FireControlCodeParts
    {
        public readonly int prefix;
        public readonly int letterRank;
        public readonly int suffix;

        public FireControlCodeParts(int prefix, char letter, int suffix)
        {
            this.prefix = prefix;
            letterRank = char.ToUpperInvariant(letter) - 'A';
            this.suffix = suffix;
        }
    }

    public static bool TryGetInterpolatedFireControlTableRecords(BatteryRecord batteryRecord, out string fullCode, out List<FireControlTableRecord> records)
    {
        fullCode = BuildFireControlFullCode(batteryRecord);
        records = null;
        if (!TryParseFireControlFullCode(fullCode, out var targetCode))
            return false;

        var upperTables = new List<List<FireControlTableRecord>>();
        var lowerTables = new List<List<FireControlTableRecord>>();
        foreach (var (standardCode, tableData) in StandardFireControlTableData)
        {
            if (!TryParseFireControlFullCode(standardCode, out var standardCodeParts))
                continue;

            var standardRecords = ParseStandardFireControlTable(tableData);
            if (IsUpperFireControlCode(standardCodeParts, targetCode))
                upperTables.Add(standardRecords);
            if (IsLowerFireControlCode(standardCodeParts, targetCode))
                lowerTables.Add(standardRecords);
        }

        if (upperTables.Count == 0 || lowerTables.Count == 0)
            return false;

        records = BuildInterpolatedFireControlTableRecords(upperTables, lowerTables);
        return true;
    }

    static bool TryParseFireControlFullCode(string fullCode, out FireControlCodeParts codeParts)
    {
        codeParts = default;
        if (string.IsNullOrEmpty(fullCode) || fullCode.Length != 3)
            return false;

        var letter = char.ToUpperInvariant(fullCode[1]);
        if (!int.TryParse(fullCode.Substring(0, 1), out var prefix)
            || letter < 'A'
            || letter > 'Z'
            || !int.TryParse(fullCode.Substring(2, 1), out var suffix))
            return false;

        codeParts = new FireControlCodeParts(prefix, letter, suffix);
        return true;
    }

    static bool IsUpperFireControlCode(FireControlCodeParts candidate, FireControlCodeParts target)
    {
        return candidate.prefix <= target.prefix
            && candidate.letterRank <= target.letterRank
            && candidate.suffix >= target.suffix;
    }

    static bool IsLowerFireControlCode(FireControlCodeParts candidate, FireControlCodeParts target)
    {
        return candidate.prefix >= target.prefix
            && candidate.letterRank >= target.letterRank
            && candidate.suffix <= target.suffix;
    }

    static List<FireControlTableRecord> BuildInterpolatedFireControlTableRecords(
        IReadOnlyList<List<FireControlTableRecord>> upperTables,
        IReadOnlyList<List<FireControlTableRecord>> lowerTables)
    {
        return StandardFireControlSpeedThresholds
            .Select((speedThresholdKnot, rowIndex) => new FireControlTableRecord
            {
                speedThresholdKnot = speedThresholdKnot,
                shortBroad = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.shortBroad),
                shortNarrow = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.shortNarrow),
                mediumBroad = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.mediumBroad),
                mediumNarrow = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.mediumNarrow),
                longBroad = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.longBroad),
                longNarrow = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.longNarrow),
                extremeBroad = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.extremeBroad),
                extremeNarrow = InterpolateFireControlCell(upperTables, lowerTables, rowIndex, record => record.extremeNarrow),
            })
            .ToList();
    }

    static double InterpolateFireControlCell(
        IReadOnlyList<List<FireControlTableRecord>> upperTables,
        IReadOnlyList<List<FireControlTableRecord>> lowerTables,
        int rowIndex,
        Func<FireControlTableRecord, double> selector)
    {
        var upperValue = upperTables
            .Where(table => table.Count > rowIndex)
            .Select(table => selector(table[rowIndex]))
            .Min();
        var lowerValue = lowerTables
            .Where(table => table.Count > rowIndex)
            .Select(table => selector(table[rowIndex]))
            .Max();
        return RoundFireControlValue((upperValue + lowerValue) / 2f);
    }

    readonly struct LatentFireControlBase
    {
        public readonly double min;
        public readonly double max;
        public readonly double mid;

        public LatentFireControlBase(double min, double max, double mid)
        {
            this.min = min;
            this.max = max;
            this.mid = mid;
        }
    }

    readonly struct LatentFireControlMultipliers
    {
        public readonly double medium;
        public readonly double longRange;
        public readonly double extreme;
        public readonly double speed18;
        public readonly double speed27;
        public readonly double speed36;
        public readonly double speed45;
        public readonly double narrow;

        public LatentFireControlMultipliers(
            double medium,
            double longRange,
            double extreme,
            double speed18,
            double speed27,
            double speed36,
            double speed45,
            double narrow)
        {
            this.medium = medium;
            this.longRange = longRange;
            this.extreme = extreme;
            this.speed18 = speed18;
            this.speed27 = speed27;
            this.speed36 = speed36;
            this.speed45 = speed45;
            this.narrow = narrow;
        }

        public double GetRangeMultiplier(RangeBand rangeBand) => rangeBand switch
        {
            RangeBand.Short => 1f,
            RangeBand.Medium => medium,
            RangeBand.Long => longRange,
            RangeBand.Extreme => extreme,
            _ => 1f
        };

        public double GetSpeedMultiplier(double speedThresholdKnot)
        {
            if (speedThresholdKnot <= 9.001f)
                return 1f;
            if (speedThresholdKnot <= 18.001f)
                return speed18;
            if (speedThresholdKnot <= 27.001f)
                return speed27;
            if (speedThresholdKnot <= 36.001f)
                return speed36;
            return speed45;
        }

        public double GetAspectMultiplier(TargetAspect targetAspect) =>
            targetAspect == TargetAspect.Narrow ? narrow : 1f;
    }

    static readonly Dictionary<(FireControlSystemRole role, FCSCode code), LatentFireControlBase> LatentFireControlBases = new()
    {
        { (FireControlSystemRole.Primary, FCSCode.A), new(28.78f, 29.41f, 29.10f) },
        { (FireControlSystemRole.Secondary, FCSCode.A), new(21.50f, 22.02f, 21.76f) },
        { (FireControlSystemRole.Primary, FCSCode.B), new(27.50f, 28.50f, 28.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.B), new(20.74f, 21.50f, 21.12f) },
        { (FireControlSystemRole.Primary, FCSCode.C), new(25.50f, 26.50f, 26.00f) },
        { (FireControlSystemRole.Primary, FCSCode.D), new(25.50f, 26.50f, 26.00f) },
        { (FireControlSystemRole.Primary, FCSCode.E), new(24.70f, 25.11f, 24.90f) },
        { (FireControlSystemRole.Secondary, FCSCode.E), new(18.50f, 19.02f, 18.76f) },
        { (FireControlSystemRole.Primary, FCSCode.F), new(22.59f, 23.50f, 23.05f) },
        { (FireControlSystemRole.Secondary, FCSCode.F), new(17.50f, 18.50f, 18.00f) },
        { (FireControlSystemRole.Primary, FCSCode.G), new(20.52f, 21.49f, 21.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.G), new(16.06f, 16.50f, 16.28f) },
        { (FireControlSystemRole.Primary, FCSCode.H), new(22.50f, 23.32f, 22.91f) },
        { (FireControlSystemRole.Secondary, FCSCode.H), new(16.71f, 17.46f, 17.09f) },
        { (FireControlSystemRole.Primary, FCSCode.J), new(18.50f, 19.50f, 19.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.J), new(14.50f, 15.13f, 14.82f) },
        { (FireControlSystemRole.Primary, FCSCode.K), new(17.61f, 18.50f, 18.06f) },
        { (FireControlSystemRole.Primary, FCSCode.M), new(15.61f, 16.50f, 16.06f) },
        { (FireControlSystemRole.Secondary, FCSCode.M), new(12.50f, 13.03f, 12.77f) },
        { (FireControlSystemRole.Primary, FCSCode.N), new(15.50f, 16.50f, 16.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.N), new(12.50f, 13.27f, 12.88f) },
        { (FireControlSystemRole.Primary, FCSCode.Q), new(13.50f, 14.17f, 13.83f) },
        { (FireControlSystemRole.Secondary, FCSCode.Q), new(10.50f, 11.06f, 10.78f) },
        { (FireControlSystemRole.Primary, FCSCode.R), new(10.83f, 11.50f, 11.17f) },
        { (FireControlSystemRole.Secondary, FCSCode.R), new(8.50f, 9.33f, 8.91f) },
        { (FireControlSystemRole.Primary, FCSCode.S), new(11.59f, 12.50f, 12.05f) },
        { (FireControlSystemRole.Secondary, FCSCode.S), new(8.87f, 9.50f, 9.19f) },
        { (FireControlSystemRole.Primary, FCSCode.T), new(9.97f, 10.50f, 10.23f) },
        { (FireControlSystemRole.Secondary, FCSCode.T), new(7.62f, 8.50f, 8.06f) },
        { (FireControlSystemRole.Primary, FCSCode.U), new(8.50f, 9.50f, 9.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.U), new(6.50f, 7.50f, 7.00f) },
        { (FireControlSystemRole.Primary, FCSCode.V), new(12.50f, 13.36f, 12.93f) },
        { (FireControlSystemRole.Primary, FCSCode.W), new(10.50f, 11.21f, 10.86f) },
        { (FireControlSystemRole.Secondary, FCSCode.W), new(8.09f, 8.50f, 8.29f) },
        { (FireControlSystemRole.Primary, FCSCode.X), new(10.50f, 11.21f, 10.86f) },
        { (FireControlSystemRole.Secondary, FCSCode.X), new(8.09f, 8.50f, 8.29f) },
        { (FireControlSystemRole.Primary, FCSCode.Y), new(8.50f, 9.50f, 9.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.Y), new(6.50f, 7.50f, 7.00f) },
        { (FireControlSystemRole.Primary, FCSCode.Z), new(6.50f, 7.50f, 7.00f) },
        { (FireControlSystemRole.Secondary, FCSCode.Z), new(5.50f, 6.06f, 5.78f) },
    };

    static readonly LatentFireControlMultipliers PredreadnoughtLatentFireControlMultipliers =
        new(0.6043f, 0.4343f, 0.3467f, 0.6661f, 0.5100f, 0.4202f, 0.3765f, 0.5990f);

    static readonly Dictionary<(FireControlSystemEra era, FCSCode code), LatentFireControlMultipliers> LatentFireControlMultiplierTable = new()
    {
        { (FireControlSystemEra.WorldWarI, FCSCode.G), new(0.7181f, 0.5637f, 0.4929f, 0.7181f, 0.5928f, 0.4929f, 0.4460f, 0.6331f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.H), new(0.7088f, 0.5742f, 0.4984f, 0.7585f, 0.6603f, 0.5714f, 0.5378f, 0.6222f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.J), new(0.7342f, 0.5709f, 0.4975f, 0.6992f, 0.5837f, 0.4936f, 0.4394f, 0.6331f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.K), new(0.7178f, 0.5647f, 0.4897f, 0.7178f, 0.6073f, 0.4897f, 0.4571f, 0.6381f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.M), new(0.6661f, 0.4991f, 0.4170f, 0.6971f, 0.5692f, 0.4873f, 0.4478f, 0.6387f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.N), new(0.7285f, 0.5826f, 0.4991f, 0.7117f, 0.5692f, 0.4968f, 0.4450f, 0.6261f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.Q), new(0.6700f, 0.4892f, 0.4066f, 0.7310f, 0.5873f, 0.4987f, 0.4364f, 0.6421f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.R), new(0.6722f, 0.5084f, 0.4229f, 0.6928f, 0.5826f, 0.5169f, 0.4290f, 0.6288f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.S), new(0.6643f, 0.5015f, 0.4115f, 0.7310f, 0.5928f, 0.5146f, 0.4450f, 0.6235f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.T), new(0.6667f, 0.5111f, 0.4066f, 0.7183f, 0.6199f, 0.4965f, 0.4835f, 0.6557f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.V), new(0.6400f, 0.4933f, 0.4123f, 0.7035f, 0.5692f, 0.4873f, 0.4659f, 0.6400f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.W), new(0.6807f, 0.4892f, 0.4066f, 0.7308f, 0.5873f, 0.4892f, 0.4416f, 0.6182f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.X), new(0.6807f, 0.4892f, 0.4066f, 0.7308f, 0.5873f, 0.4892f, 0.4416f, 0.6182f) },
        { (FireControlSystemEra.WorldWarI, FCSCode.Y), new(0.6889f, 0.4835f, 0.4359f, 0.6889f, 0.5795f, 0.4835f, 0.4835f, 0.6462f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.A), new(0.7773f, 0.6594f, 0.5879f, 0.8857f, 0.8094f, 0.7555f, 0.7283f, 0.7056f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.B), new(0.7805f, 0.6512f, 0.5838f, 0.8207f, 0.7212f, 0.6545f, 0.6140f, 0.7056f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.C), new(0.7684f, 0.6545f, 0.5844f, 0.7684f, 0.6545f, 0.5844f, 0.5404f, 0.6959f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.D), new(0.7979f, 0.6637f, 0.6033f, 0.8757f, 0.8084f, 0.7699f, 0.7281f, 0.6906f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.E), new(0.7954f, 0.6549f, 0.5987f, 0.8007f, 0.7203f, 0.6549f, 0.6163f, 0.7056f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.F), new(0.7747f, 0.6569f, 0.5872f, 0.7612f, 0.6553f, 0.5742f, 0.5345f, 0.6971f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.G), new(0.7824f, 0.6700f, 0.5928f, 0.7568f, 0.6582f, 0.5569f, 0.5378f, 0.6656f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.H), new(0.7848f, 0.6463f, 0.5826f, 0.8247f, 0.7306f, 0.6593f, 0.6222f, 0.6639f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.J), new(0.7747f, 0.6474f, 0.5921f, 0.7615f, 0.6443f, 0.5587f, 0.5438f, 0.6697f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.K), new(0.7596f, 0.6529f, 0.5986f, 0.7696f, 0.6627f, 0.5600f, 0.5345f, 0.6697f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.M), new(0.7604f, 0.5712f, 0.4920f, 0.7517f, 0.6387f, 0.5600f, 0.5110f, 0.6697f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.N), new(0.8178f, 0.6931f, 0.5712f, 0.7551f, 0.6282f, 0.5576f, 0.5149f, 0.6635f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.Q), new(0.7310f, 0.5742f, 0.4952f, 0.7851f, 0.6557f, 0.5795f, 0.5111f, 0.6557f) },
        { (FireControlSystemEra.WorldWarII, FCSCode.S), new(0.7592f, 0.5928f, 0.5061f, 0.7592f, 0.6696f, 0.5782f, 0.5195f, 0.6643f) },
    };

    public static string BuildFireControlFullCode(BatteryRecord batteryRecord)
    {
        var fcs = batteryRecord?.fireControlType;
        if (fcs == null || fcs.code == FCSCode.Custom)
            return null;

        var rolePrefix = fcs.role switch
        {
            FireControlSystemRole.Primary => "1",
            FireControlSystemRole.Secondary => "2",
            _ => null
        };
        var eraSuffix = fcs.era switch
        {
            FireControlSystemEra.Predreadnought => "1",
            FireControlSystemEra.WorldWarI => "2",
            FireControlSystemEra.WorldWarII => "3",
            _ => null
        };

        return rolePrefix == null || eraSuffix == null ? null : $"{rolePrefix}{fcs.code}{eraSuffix}";
    }

    static bool TryGetLatentFireControlTableRecords(
        BatteryRecord batteryRecord,
        out string fullCode,
        out LatentFireControlBase latentBase,
        out LatentFireControlMultipliers multipliers,
        out List<FireControlTableRecord> records)
    {
        fullCode = BuildFireControlFullCode(batteryRecord);
        latentBase = default;
        multipliers = default;
        records = null;

        var fcs = batteryRecord?.fireControlType;
        if (fcs == null || fcs.code == FCSCode.Custom)
            return false;

        if (!LatentFireControlBases.TryGetValue((fcs.role, fcs.code), out latentBase))
            return false;

        if (!TryGetLatentFireControlMultipliers(fcs.era, fcs.code, out multipliers))
            return false;

        records = BuildLatentFireControlTableRecords(latentBase.mid, multipliers);
        return true;
    }

    static bool TryGetLatentFireControlMultipliers(FireControlSystemEra era, FCSCode code, out LatentFireControlMultipliers multipliers)
    {
        if (era == FireControlSystemEra.Predreadnought)
        {
            multipliers = PredreadnoughtLatentFireControlMultipliers;
            return true;
        }

        return LatentFireControlMultiplierTable.TryGetValue((era, code), out multipliers);
    }

    static List<FireControlTableRecord> BuildLatentFireControlTableRecords(double latentBase, LatentFireControlMultipliers multipliers)
    {
        return StandardFireControlSpeedThresholds
            .Select(speedThresholdKnot => new FireControlTableRecord
            {
                speedThresholdKnot = speedThresholdKnot,
                shortBroad = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Short, TargetAspect.Broad),
                shortNarrow = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Short, TargetAspect.Narrow),
                mediumBroad = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Medium, TargetAspect.Broad),
                mediumNarrow = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Medium, TargetAspect.Narrow),
                longBroad = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Long, TargetAspect.Broad),
                longNarrow = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Long, TargetAspect.Narrow),
                extremeBroad = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Extreme, TargetAspect.Broad),
                extremeNarrow = PredictLatentFireControlValue(latentBase, multipliers, speedThresholdKnot, RangeBand.Extreme, TargetAspect.Narrow),
            })
            .ToList();
    }

    static double PredictLatentFireControlValue(
        double latentBase,
        LatentFireControlMultipliers multipliers,
        double speedThresholdKnot,
        RangeBand rangeBand,
        TargetAspect targetAspect)
    {
        return latentBase
            * multipliers.GetRangeMultiplier(rangeBand)
            * multipliers.GetSpeedMultiplier(speedThresholdKnot)
            * multipliers.GetAspectMultiplier(targetAspect);
    }

    static List<FireControlTableRecord> RoundFireControlTableRecords(IReadOnlyList<FireControlTableRecord> records)
    {
        return records
            .Select(record => new FireControlTableRecord
            {
                speedThresholdKnot = record.speedThresholdKnot,
                shortBroad = RoundFireControlValue(record.shortBroad),
                shortNarrow = RoundFireControlValue(record.shortNarrow),
                mediumBroad = RoundFireControlValue(record.mediumBroad),
                mediumNarrow = RoundFireControlValue(record.mediumNarrow),
                longBroad = RoundFireControlValue(record.longBroad),
                longNarrow = RoundFireControlValue(record.longNarrow),
                extremeBroad = RoundFireControlValue(record.extremeBroad),
                extremeNarrow = RoundFireControlValue(record.extremeNarrow),
            })
            .ToList();
    }

    static double RoundFireControlValue(double value) => Math.Floor(value + 0.5f);

    static List<FireControlTableRecord> ParseStandardFireControlTable(string tableData)
    {
        var rows = tableData.Split(';');
        var records = new List<FireControlTableRecord>(rows.Length);
        for (var i = 0; i < rows.Length && i < StandardFireControlSpeedThresholds.Length; i++)
        {
            var cells = rows[i].Split(',').Select(int.Parse).ToArray();
            records.Add(new FireControlTableRecord
            {
                speedThresholdKnot = StandardFireControlSpeedThresholds[i],
                shortBroad = cells[0],
                shortNarrow = cells[1],
                mediumBroad = cells[2],
                mediumNarrow = cells[3],
                longBroad = cells[4],
                longNarrow = cells[5],
                extremeBroad = cells[6],
                extremeNarrow = cells[7],
            });
        }
        return records;
    }

    public static bool ResetFireControlTableFromStandardCode(BatteryRecord batteryRecord)
    {
        if (!TryGetStandardFireControlTableRecords(batteryRecord, out _, out var standardRecords))
            return false;

        batteryRecord.fireControlTableRecords = standardRecords;
        batteryRecord.customFireControlTable = false;
        return true;
    }

    public static bool SyncFireControlTableFromFireControlCode(BatteryRecord batteryRecord)
    {
        if (TryGetStandardFireControlTableRecords(batteryRecord, out _, out var standardRecords))
        {
            batteryRecord.fireControlTableRecords = standardRecords;
            batteryRecord.customFireControlTable = false;
            return true;
        }

        if (TryGetInterpolatedFireControlTableRecords(batteryRecord, out _, out var interpolatedRecords))
        {
            batteryRecord.fireControlTableRecords = interpolatedRecords;
            batteryRecord.customFireControlTable = true;
            return true;
        }

        return false;
    }


}
