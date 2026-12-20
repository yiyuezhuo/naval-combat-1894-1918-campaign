namespace LandCombat.Core;

public enum OrderPlacement { Before, Inside, After }

/// <summary>Presentation order only; never reorders simulation containers.</summary>
public static class OrderOfBattleOrder
{
    public static IEnumerable<object> Records(ScenarioDocument scenario) => scenario.Organizations.Cast<object>().Concat(scenario.Units).OrderBy(Order);
    public static string Parent(object record) => record is OrganizationDocument o ? o.ParentId ?? "" : ((UnitDocument)record).ParentId;
    public static int Order(object record) => record is OrganizationDocument o ? o.SortOrder : ((UnitDocument)record).SortOrder;
    private static int Side(object record) => record is OrganizationDocument o ? o.Side : ((UnitDocument)record).Side;
    public static void SetOrder(object record, int order) { if (record is OrganizationDocument o) o.SortOrder = order; else ((UnitDocument)record).SortOrder = order; }
    public static bool CanMove(ScenarioDocument scenario, object source, object target, OrderPlacement placement)
    {
        if (ReferenceEquals(source, target) || !Records(scenario).Contains(source) || !Records(scenario).Contains(target) || Side(source) != Side(target)) return false;
        if (placement == OrderPlacement.Inside && target is not OrganizationDocument) return false;
        var parent = placement == OrderPlacement.Inside ? ((OrganizationDocument)target).Id : Parent(target);
        var visited = new HashSet<string>();
        while (parent.Length > 0)
        {
            if (!visited.Add(parent) || source is OrganizationDocument org && org.Id == parent) return false;
            var ancestor = scenario.Organizations.FirstOrDefault(o => o.Id == parent);
            if (ancestor is null) break;
            parent = ancestor.ParentId ?? "";
        }
        return true;
    }
    public static void Move(ScenarioDocument scenario, object source, object target, OrderPlacement placement)
    {
        if (!CanMove(scenario, source, target, placement)) return;
        var parent = placement == OrderPlacement.Inside ? ((OrganizationDocument)target).Id : Parent(target);
        var siblings = Records(scenario).Where(r => Parent(r) == parent && !ReferenceEquals(r, source)).ToList();
        var index = placement == OrderPlacement.Inside ? siblings.Count : siblings.IndexOf(target) + (placement == OrderPlacement.After ? 1 : 0);
        siblings.Insert(index, source);
        if (source is OrganizationDocument org) org.ParentId = parent.Length == 0 ? null : parent; else ((UnitDocument)source).ParentId = parent;
        for (var i = 0; i < siblings.Count; i++) SetOrder(siblings[i], i);
    }
}
