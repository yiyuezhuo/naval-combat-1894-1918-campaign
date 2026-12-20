namespace LandCombat.Core;

/// <summary>Physical scales are in metres; coverages and densities are in [0, 1].</summary>
public sealed record MapGenerationOptions
{
    public double ForestCoverage { get; init; } = .1;
    public double ForestScale { get; init; } = 900;
    public double MountainCoverage { get; init; } = .15;
    public double MountainRelief { get; init; } = 50;
    public bool QuantizeElevation { get; init; } = true;
    public double ElevationStep { get; init; } = 10;
    public double MountainScale { get; init; } = 2200;
    public double Roughness { get; init; } = .3;
    public double RiverDensity { get; init; } = .1;
    public double SettlementDensity { get; init; } = .5;
    public double FarmlandCoverage { get; init; } = .15;
    public bool GenerateRoads { get; init; } = true;
    public bool EnsureConnected { get; init; } = true;

    public IEnumerable<string> Issues()
    {
        foreach (var (name, value) in new[] { (nameof(ForestCoverage), ForestCoverage), (nameof(MountainCoverage), MountainCoverage),
            (nameof(Roughness), Roughness), (nameof(RiverDensity), RiverDensity), (nameof(SettlementDensity), SettlementDensity),
            (nameof(FarmlandCoverage), FarmlandCoverage) })
            if (!double.IsFinite(value) || value is < 0 or > 1) yield return $"{name}: must be between 0 and 1.";
        foreach (var (name, value) in new[] { (nameof(ForestScale), ForestScale), (nameof(MountainScale), MountainScale) })
            if (!double.IsFinite(value) || value is < 300 or > 20000) yield return $"{name}: must be between 300 and 20000 metres.";
        if (!double.IsFinite(MountainRelief) || MountainRelief is < 0 or > 3000) yield return "MountainRelief: must be between 0 and 3000 metres.";
        if (!double.IsFinite(ElevationStep) || ElevationStep is < 1 or > 1000) yield return "ElevationStep: must be between 1 and 1000 metres.";
    }
}
