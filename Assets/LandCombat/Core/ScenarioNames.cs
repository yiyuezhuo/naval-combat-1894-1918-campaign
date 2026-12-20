using System.Globalization;
using System.Text.RegularExpressions;

namespace LandCombat.Core;

public sealed record ResolvedName(string Name, string EnglishName);

/// <summary>Resolves document expressions only; runtime units receive ordinary names.</summary>
public sealed class ScenarioNames(ScenarioDocument scenario)
{
    private readonly Dictionary<string, OrganizationDocument> organizations = scenario.Organizations
        .Where(o => o is not null && o.Id is not null).GroupBy(o => o.Id).ToDictionary(g => g.Key, g => g.First());
    private readonly Dictionary<string, ResolvedName> cache = [];
    private readonly HashSet<string> visiting = [];

    public static void ValidateExpression(string text, bool allowIndex = false)
    {
        var remainder = Regex.Replace(text ?? "", @"\{(parent|index)\}", match =>
            match.Value == "{index}" && !allowIndex ? match.Value : "");
        if (remainder.Contains('{') || remainder.Contains('}'))
            throw new InvalidDataException("Unknown or malformed name placeholder: " + text);
    }

    public static string Number(string text, int index)
    {
        ValidateExpression(text, true);
        return (text ?? "").Replace("{index}", index.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    public ResolvedName Resolve(object record) => record switch
    {
        OrganizationDocument organization => OrganizationName(organization),
        UnitDocument unit => Resolve(unit.Name, unit.EnglishName, unit.ParentId),
        _ => throw new ArgumentException("Expected an organization or unit", nameof(record))
    };

    private ResolvedName OrganizationName(OrganizationDocument organization)
    {
        if (organization.Id is null) throw new InvalidDataException("Organization ID is required.");
        if (cache.TryGetValue(organization.Id, out var found)) return found;
        if (visiting.Count >= 256 || !visiting.Add(organization.Id))
            throw new InvalidDataException("Organization name cycle or excessive depth: " + organization.Id);
        try { return cache[organization.Id] = Resolve(organization.Name, organization.EnglishName, organization.ParentId); }
        finally { visiting.Remove(organization.Id); }
    }

    private ResolvedName Resolve(string name, string english, string? parentId)
    {
        ValidateExpression(name); ValidateExpression(english);
        var parent = string.IsNullOrEmpty(parentId) ? new ResolvedName("", "")
            : organizations.TryGetValue(parentId, out var organization) ? OrganizationName(organization)
            : throw new InvalidDataException("Missing name parent: " + parentId);
        var resolved = new ResolvedName((name ?? "").Replace("{parent}", parent.Name, StringComparison.Ordinal),
            (english ?? "").Replace("{parent}", string.IsNullOrWhiteSpace(parent.EnglishName) ? parent.Name : parent.EnglishName, StringComparison.Ordinal));
        if (string.IsNullOrWhiteSpace(resolved.Name)) throw new InvalidDataException("Resolved name is empty: " + name);
        return resolved;
    }
}
