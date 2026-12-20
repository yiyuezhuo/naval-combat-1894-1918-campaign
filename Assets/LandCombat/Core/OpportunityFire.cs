namespace LandCombat.Core;

public sealed record OpportunityShot(Hex From, Hex To, int Casualties);

public sealed partial class Battle
{
    public event Action<OpportunityShot>? OpportunityFired;

    private void OpportunityFire(LandUnit target)
    {
        var fired = new HashSet<LandUnit>();
        var probabilityScale = 1d;
        while (!Finished && target.State == UnitState.OnMap)
        {
            var passed = OnMapUnits.Where(u => u.Side != target.Side && !fired.Contains(u) && PreviewOpportunityFire(u, target).Allowed)
                .Where(u => random.NextDouble() < probabilityScale / Math.Max(1, u.Position.Steps(target.Position))).ToArray();
            if (passed.Length == 0) break;
            var shooter = passed[random.Next(passed.Length)];
            fired.Add(shooter);
            ResolveFire(shooter, target, PreviewOpportunityFire(shooter, target), true);
            probabilityScale *= .5;
        }
    }
}
