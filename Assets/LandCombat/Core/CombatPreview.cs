namespace LandCombat.Core;

public sealed record ImpactState(int Strength, double Suppression, double Morale, double Fatigue);
public sealed record WeightedImpact(ImpactState State, double Probability);
public sealed partial class Battle
{
    private const double fireLossLow = 6;
    private const double fireLossHigh = 60;
    private const double refHexMeter = 40;
    private const double refBaseStrengthPerHex = 10;

    public static double FireLossLow => fireLossLow;
    public static double FireLossHigh => fireLossHigh;
    public double DensityMultiplier(Hex targetHex) => FireDensityMultiplier(targetHex);
    public double TrenchFireMultiplier(Hex targetHex) => Map.HasTrench(targetHex) ? .4 : 1;

    private double FireDensityMultiplier(Hex targetHex)
    {
        var currentHexStrength = OnMapUnits.Where(u => u.Position == targetHex).Sum(u => u.Strength);
        // Squad Battles reference: use the linear hex-width ratio, not an area ratio.
        var equivalentReferenceHexes = Hex.MetersPerHex / refHexMeter;
        return currentHexStrength / equivalentReferenceHexes / refBaseStrengthPerHex;
    }
    private static double FireLoss(double lethality, double roll, double densityMultiplier) =>
        lethality * (fireLossLow + roll * (fireLossHigh - fireLossLow)) / 10000 * densityMultiplier;

    public IReadOnlyList<Hex> PreviewMovePath(LandUnit unit, Hex destination)
    {
        if (!IsActive(unit) || IsAssaulting(unit)) return [];
        var paths = FindPaths(unit, unit.Minutes, true);
        if (!paths.Costs.ContainsKey(destination)) return [];
        var path = new List<Hex> { destination };
        while (path[^1] != unit.Position) path.Add(paths.Previous[path[^1]]);
        path.Reverse(); return path;
    }

    // Shared with live fire. Destroyed units have no subsequent condition state.
    private ImpactState ResolveImpact(LandUnit target, double l, int casualties, double conditionScale = 1, double? commandDamage = null)
    {
        var strength = Math.Max(0, target.Strength - casualties);
        if (strength == 0) return new(0, target.Suppression, target.Morale, target.Fatigue);
        var m = QualityMultipliers(target.Template.Quality);
        var command = commandDamage ?? TacticalCommand(target).Damage;
        return new(strength, Math.Clamp(target.Suppression + l * conditionScale * 50 / strength * m.Item1 * command, 0, 1),
            Math.Clamp(target.Morale - l * conditionScale * 10 / strength * m.Item2 * command, 0, 1), Math.Clamp(target.Fatigue + l * conditionScale * 5 / strength * m.Item3, 0, 1));
    }

    private void ApplyImpact(LandUnit unit, double loss, int casualties, double conditionScale = 1, double? commandDamage = null)
    {
        var impact = ResolveImpact(unit, loss, casualties, conditionScale, commandDamage);
        unit.Attacked = true; unit.Strength = impact.Strength;
        if (unit.Strength == 0) { unit.State = UnitState.Destroyed; unit.Minutes = 0; }
        else { unit.Suppression = impact.Suppression; unit.Morale = impact.Morale; unit.Fatigue = impact.Fatigue; UpdateRout(unit); }
    }

    public static (double Suppression, double Morale, double Fatigue) QualityMultipliers(Quality quality) => quality switch
        {
            Quality.Abysmal => (2d, 1.7, 1.4), Quality.Inferior => (1.5, 1.5, 1.3),
            Quality.BelowAverage => (1.25, 1.3, 1.2), Quality.Superior => (.9, .8, .8), Quality.Elite => (.8, .5, .7), _ => (1d, 1d, 1d)
    };

    public IReadOnlyList<WeightedImpact> PreviewImpactDistribution(LandUnit attacker, LandUnit target)
    {
        var preview = PreviewFire(attacker, target);
        if (!preview.Allowed) return [];
        // Deterministic midpoint quadrature over the continuous damage roll; the rounding
        // Bernoulli branches are weighted exactly. Never consume the battle RNG or mutate units.
        const int samples = 4096;
        var result = new List<WeightedImpact>(samples * 2);
        var densityMultiplier = FireDensityMultiplier(target.Position);
        for (var i = 0; i < samples; i++)
        {
            var l = FireLoss(preview.Lethality, (i + .5) / samples, densityMultiplier);
            var floor = Math.Floor(l); var fraction = l - floor;
            var lower = (int)Math.Min(target.Strength, floor);
            result.Add(new(ResolveImpact(target, l, lower), (1 - fraction) / samples));
            if (fraction > 0) result.Add(new(ResolveImpact(target, l, Math.Min(target.Strength, lower + 1)), fraction / samples));
        }
        return result;
    }
}
