namespace LandCombat.Core;

/// <summary>Resolved planning output, not a command or a reference to the planner's mutable objects.</summary>
public sealed record RecordedAiPlan(int Side, string? OrganizationId, string? UnitId, string Purpose,
    Hex? Target, string? TargetName, int? ZoneId, int Round)
{
    public string Key => UnitId is { } id ? $"unit:{Side}:{id}" : $"group:{Side}:{OrganizationId}";
}

public sealed partial class Battle
{
    private readonly Dictionary<string, RecordedAiPlan> aiPlans = new(StringComparer.Ordinal);
    public IReadOnlyCollection<RecordedAiPlan> AiPlans => aiPlans.Values;

    internal void PublishAiPlans(int side, IEnumerable<RecordedAiPlan> updated, IEnumerable<string>? removed = null)
    {
        if (displayOnly) throw new InvalidOperationException("Only the simulation publishes planning output.");
        var changed = false;
        foreach (var key in removed ?? []) changed |= aiPlans.Remove(key);
        foreach (var plan in updated)
        {
            if (aiPlans.GetValueOrDefault(plan.Key) == plan) continue;
            aiPlans[plan.Key] = plan; changed = true;
        }
        if (changed) RecordBoundary(new("AiPlan", Audience: 1 << side));
    }
}

public sealed partial class LandAi
{
    private void PublishOrders(bool clearPositions = false)
    {
        var plans = orders.Select(p =>
        {
            var zone = Map.Zones.FirstOrDefault(z => z.Id == p.Value.ZoneId);
            return new RecordedAiPlan(Side, p.Key, null, p.Value.Kind.ToString(), p.Value.Objective?.Position,
                p.Value.Objective?.Name ?? zone?.Name, zone?.Id, battle.Round);
        }).ToArray();
        var keys = plans.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var removed = battle.AiPlans.Where(p => p.Side == Side && (p.UnitId is null ? !keys.Contains(p.Key) : clearPositions))
            .Select(p => p.Key).ToArray();
        battle.PublishAiPlans(Side, plans, removed);
    }
    private void PublishPositions(IEnumerable<KeyValuePair<LandUnit, Hex>> positions, string purpose, IEnumerable<LandUnit>? candidates = null)
    {
        var plans = positions.Where(p => controls(p.Key)).Select(p => new RecordedAiPlan(Side, null, p.Key.Id,
            purpose, p.Value, null, null, battle.Round)).ToArray();
        var assigned = plans.Select(p => p.UnitId).ToHashSet();
        var considered = candidates?.Select(u => u.Id).ToHashSet();
        var removed = battle.AiPlans.Where(p => p.Side == Side && p.UnitId is { } id && considered?.Contains(id) == true && !assigned.Contains(id))
            .Select(p => p.Key).ToArray();
        battle.PublishAiPlans(Side, plans, removed);
    }
    private void PublishPosition(LandUnit unit, Hex target, string purpose) => PublishPositions([new(unit, target)], purpose);
}
