namespace LandCombat.Core;

/// <summary>A fixed command post for this battle. Exactly one organization or unit is selected.</summary>
public sealed record PlayerRole(int Side, string? OrganizationId = null, string? UnitId = null)
{
    internal HashSet<string> Resolve(Battle battle)
    {
        if (Side is < 0 or > 1 || (OrganizationId is null) == (UnitId is null))
            throw new ArgumentException("Select one organization or unit on a valid side.");
        if (UnitId is { } id)
        {
            if (!battle.Units.Any(u => u.Id == id && u.Side == Side)) throw new ArgumentException("Invalid player unit.");
            return new(StringComparer.Ordinal) { id };
        }
        if (!battle.Organizations.Any(o => o.Id == OrganizationId && o.Side == Side)) throw new ArgumentException("Invalid player organization.");
        var organizations = battle.Organizations.Where(o => o.Side == Side).ToDictionary(o => o.Id);
        bool Descendant(string id)
        {
            var visited = new HashSet<string>();
            while (visited.Add(id))
            {
                if (id == OrganizationId) return true;
                if (!organizations.TryGetValue(id, out var org) || org.ParentId is null) break;
                id = org.ParentId;
            }
            return false;
        }
        var units = battle.Units.Where(u => u.Side == Side && Descendant(u.ParentId)).Select(u => u.Id).ToHashSet(StringComparer.Ordinal);
        if (units.Count == 0) throw new ArgumentException("The selected command has no units.");
        return units;
    }
}
