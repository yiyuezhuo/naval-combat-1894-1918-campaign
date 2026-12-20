namespace LandCombat.Core;

public sealed class OrganizationTemplateDocument
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string EnglishName { get; set; } = "";
    public UnitSize Size { get; set; } = UnitSize.Battalion;
    public List<OrganizationTemplateMember> Members { get; set; } = [];
    public string Notes { get; set; } = "";
    public List<string> Sources { get; set; } = [];
    public override string ToString() => $"{Id} · {Name} · {EnglishName}";
}

public sealed class OrganizationTemplateMember
{
    public string? UnitTemplateId { get; set; }
    public string? OrganizationTemplateId { get; set; }
    public int Count { get; set; } = 1;
    public int StartIndex { get; set; } = 1;
    public string Name { get; set; } = "{parent} 第{index}部隊";
    public string EnglishName { get; set; } = "{parent}, Unit {index}";
    public override string ToString() => $"{OrganizationTemplateId ?? UnitTemplateId} × {Count} · {Name}";
}

public sealed record OrganizationExpansion(OrganizationDocument Root, IReadOnlyList<OrganizationDocument> Organizations,
    IReadOnlyList<UnitDocument> Units)
{
    public void AppendTo(ScenarioDocument scenario)
    {
        var ids = scenario.Organizations.Select(o => o.Id).Concat(scenario.Units.Select(u => u.Id)).ToHashSet();
        if (Organizations.Select(o => o.Id).Concat(Units.Select(u => u.Id)).Any(id => !ids.Add(id)))
            throw new InvalidDataException("Insertion IDs already exist. Refresh the preview.");
        scenario.Organizations.AddRange(Organizations); scenario.Units.AddRange(Units);
    }
}

public static class OrganizationTemplates
{
    // Prevent cyclic or accidentally enormous compositions from freezing the editor.
    public const int MaximumNodes = 10000;
    public static List<string> Issues(EquipmentDocument equipment)
    {
        var errors = new List<string>();
        var templates = equipment.OrganizationTemplates;
        if (templates is null || templates.Any(t => t is null)) return ["organizationTemplates: null list or record."];
        foreach (var group in templates.GroupBy(t => t.Id))
            if (string.IsNullOrWhiteSpace(group.Key) || group.Count() > 1) errors.Add("organizationTemplates: empty or duplicate ID: " + group.Key);
        var byId = templates.Where(t => !string.IsNullOrWhiteSpace(t.Id)).GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var units = equipment.Templates.Select(t => t.Id).ToHashSet();
        foreach (var template in templates)
        {
            var path = $"organizationTemplates[{template.Id}]";
            if (string.IsNullOrWhiteSpace(template.Name) || !Enum.IsDefined(template.Size.GetType(), template.Size)) errors.Add(path + ": invalid name or size.");
            try { ScenarioNames.ValidateExpression(template.Name); ScenarioNames.ValidateExpression(template.EnglishName); }
            catch (InvalidDataException ex) { errors.Add(path + ": " + ex.Message); }
            if (template.Members is null || template.Members.Any(m => m is null)) { errors.Add(path + ": null members."); continue; }
            foreach (var member in template.Members)
            {
                bool unit = !string.IsNullOrEmpty(member.UnitTemplateId), organization = !string.IsNullOrEmpty(member.OrganizationTemplateId);
                if (unit == organization || unit && !units.Contains(member.UnitTemplateId!) || organization && !byId.ContainsKey(member.OrganizationTemplateId!))
                    errors.Add(path + ": each member must reference exactly one existing unit or organization template.");
                if (member.Count is < 1 or > MaximumNodes || member.StartIndex < 0 || (long)member.StartIndex + member.Count - 1 > int.MaxValue)
                    errors.Add(path + ": invalid count or starting index.");
                if (string.IsNullOrWhiteSpace(member.Name)) errors.Add(path + ": member name is required.");
                try { ScenarioNames.ValidateExpression(member.Name, true); ScenarioNames.ValidateExpression(member.EnglishName, true); }
                catch (InvalidDataException ex) { errors.Add(path + ": " + ex.Message); }
            }
        }
        if (errors.Count > 0) return errors;
        var sizes = new Dictionary<string, long>(); var visiting = new HashSet<string>();
        long Size(string id)
        {
            if (sizes.TryGetValue(id, out var size)) return size;
            if (visiting.Count >= 128 || !visiting.Add(id)) throw new InvalidDataException("Template cycle or excessive depth: " + id);
            try
            {
                long count = 1;
                foreach (var member in byId[id].Members)
                {
                    count += member.Count * (member.OrganizationTemplateId is { Length: > 0 } child ? Size(child) : 1);
                    if (count > MaximumNodes) throw new InvalidDataException($"{id}: expanded composition exceeds {MaximumNodes} nodes.");
                }
                return sizes[id] = count;
            }
            finally { visiting.Remove(id); }
        }
        foreach (var id in byId.Keys)
            try { Size(id); } catch (InvalidDataException ex) { errors.Add(ex.Message); }
        return errors;
    }

    public static OrganizationExpansion Expand(ScenarioDocument scenario, EquipmentDocument equipment, string templateId,
        string? parentId, int side, string name, string englishName)
    {
        DocumentValidation.ThrowIfInvalid(DocumentValidation.Equipment(equipment));
        if (side is < 0 or > 1) throw new InvalidDataException("Invalid side.");
        if (!string.IsNullOrEmpty(parentId)) side = scenario.Organizations.FirstOrDefault(o => o.Id == parentId)?.Side
            ?? throw new InvalidDataException("Missing insertion parent.");
        var definitions = equipment.OrganizationTemplates.ToDictionary(t => t.Id);
        if (!definitions.TryGetValue(templateId, out var definition)) throw new InvalidDataException("Missing organization template: " + templateId);
        var unitTemplates = equipment.Templates.ToDictionary(t => t.Id);
        var ids = scenario.Organizations.Select(o => o.Id).Concat(scenario.Units.Select(u => u.Id)).ToHashSet();
        var organizations = new List<OrganizationDocument>(); var units = new List<UnitDocument>();
        var nextIds = new Dictionary<string, int>();
        string Id(string prefix)
        {
            var next = nextIds.GetValueOrDefault(prefix, 1);
            string id;
            do { id = $"{prefix}-{next++}"; } while (!ids.Add(id));
            nextIds[prefix] = next; return id;
        }
        OrganizationDocument Add(OrganizationTemplateDocument template, string? parent, string localName, string localEnglish, int order)
        {
            var organization = new OrganizationDocument { Id = Id(template.Id), ParentId = parent, Side = side, Size = template.Size,
                Name = localName, EnglishName = localEnglish, SortOrder = order };
            organizations.Add(organization);
            int childOrder = 0;
            foreach (var member in template.Members)
                for (int i = 0; i < member.Count; i++)
                {
                    var childName = ScenarioNames.Number(member.Name, member.StartIndex + i);
                    var childEnglish = ScenarioNames.Number(member.EnglishName, member.StartIndex + i);
                    if (member.OrganizationTemplateId is { Length: > 0 } nested)
                        Add(definitions[nested], organization.Id, childName, childEnglish, childOrder++);
                    else
                    {
                        var unit = unitTemplates[member.UnitTemplateId!];
                        units.Add(new() { Id = Id(unit.Id), ParentId = organization.Id, Side = side, TemplateId = unit.Id,
                            Name = childName, EnglishName = childEnglish, SortOrder = childOrder++, State = UnitState.OffMap,
                            Strength = unit.BaseStrength, Facing = side == 0 ? 0 : 3 });
                    }
                }
            return organization;
        }
        var root = Add(definition, string.IsNullOrEmpty(parentId) ? null : parentId, name, englishName,
            OrderOfBattleOrder.Records(scenario).Where(r => OrderOfBattleOrder.Parent(r) == (parentId ?? ""))
                .Select(OrderOfBattleOrder.Order).DefaultIfEmpty(-1).Max() + 1);
        var context = new ScenarioDocument { Organizations = [.. scenario.Organizations, .. organizations], Units = units };
        var names = new ScenarioNames(context);
        foreach (var record in organizations.Cast<object>().Concat(units)) names.Resolve(record);
        return new(root, organizations, units);
    }
}
