namespace LandCombat.Core;

public sealed record CombatStatistics(int Kills, int Losses, int InitialStrength)
{
    public double LossRatio => InitialStrength == 0 ? 0 : (double)Losses / InitialStrength;
}

public sealed partial class Battle
{
    public CombatStatistics KillLoss(IEnumerable<LandUnit> members)
    {
        var units = members.Distinct().ToArray();
        var ids = units.Select(u => u.Id).ToHashSet();
        var initial = Baseline.Where(b => ids.Contains(b.Id)).Sum(b => b.Strength);
        return new(units.Sum(u => u.KillsByUnit.Values.Sum()), initial - units.Sum(u => u.Strength), initial);
    }
}
