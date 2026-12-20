namespace LandCombat.Core;

public sealed record WeightedStatistics(double Mean, double StandardDeviation, IReadOnlyList<double> Quantiles)
{
    public static WeightedStatistics? Calculate(IEnumerable<(double Value, double Weight)> values)
    {
        var ordered = values.Where(x => x.Weight > 0).OrderBy(x => x.Value).ToArray();
        var total = ordered.Sum(x => x.Weight);
        if (total == 0) return null;
        var mean = ordered.Sum(x => x.Value * x.Weight) / total;
        var variance = ordered.Sum(x => Math.Pow(x.Value - mean, 2) * x.Weight) / total;
        var quantiles = new[] { .05, .25, .5, .75, .95 }.Select(p =>
        {
            var cumulative = 0d;
            foreach (var x in ordered) { cumulative += x.Weight; if (cumulative >= p * total) return x.Value; }
            return ordered[^1].Value;
        }).ToArray();
        return new(mean, Math.Sqrt(variance), quantiles);
    }
}
