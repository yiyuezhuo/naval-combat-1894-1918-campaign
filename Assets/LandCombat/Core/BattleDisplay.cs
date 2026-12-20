namespace LandCombat.Core;

public sealed partial class Battle
{
    private readonly bool displayOnly;

    /// <summary>Detached query model, not a playable clone. Call only while owning the source battle.</summary>
    public Battle CaptureDisplay() => new(this);

    private Battle(Battle source)
    {
        displayOnly = true;
        random = new(0); commandRandom = new(0);
        Map = new();
        foreach (var pair in source.Map.Tiles) Map.Tiles.Add(pair.Key, pair.Value);
        foreach (var pair in source.Map.Edges) Map.Edges.Add(pair.Key, pair.Value);
        Units = source.Units.Select(u => u.DisplayCopy()).ToList();
        Organizations = source.Organizations.ToArray(); Baseline = source.Baseline.ToArray();
        Objectives = source.Objectives.Select(o => new Objective(o.Name, o.Position, o.Points, o.Owner)).ToList();
        SideNames = source.SideNames.ToArray(); SideEnglishNames = source.SideEnglishNames.ToArray();
        EndTime = source.EndTime; TotalRounds = source.TotalRounds;
        UpdateDisplay(source);
    }

    /// <summary>Update a UI-owned display in place, preserving unit references held by inspectors and animations.</summary>
    public void UpdateDisplay(Battle source)
    {
        if (!displayOnly || ReferenceEquals(this, source)) throw new InvalidOperationException("Only a detached display can receive updates.");
        Time = source.Time; Round = source.Round; ActiveSide = source.ActiveSide;
        FriendlyAiActive = source.FriendlyAiActive; Finished = source.Finished; FogOfWar = source.FogOfWar;
        var byId = Units.ToDictionary(u => u.Id);
        foreach (var unit in source.Units) byId[unit.Id].UpdateDisplay(unit);
        for (var i = 0; i < Objectives.Count; i++) Objectives[i].Owner = source.Objectives[i].Owner;
        Events.Clear(); Events.AddRange(source.Events);
        aiPlans.Clear(); foreach (var plan in source.aiPlans) aiPlans.Add(plan.Key, plan.Value);
        for (var side = 0; side < 2; side++)
        {
            visible[side].Clear(); visible[side].UnionWith(source.visible[side]);
            contacts[side].Clear(); foreach (var pair in source.contacts[side]) contacts[side].Add(pair.Key, pair.Value);
        }
        commandRolls.Clear(); foreach (var pair in source.commandRolls) commandRolls.Add(byId[pair.Key.Id], pair.Value);
        assaults.Clear(); foreach (var pair in source.assaults) assaults.Add(byId[pair.Key.Id], pair.Value);
        observationCache.Clear(); observationUnits = []; observationTiles = []; observationOccupation = null;
        pathCache.Clear(); pathUnits = [];
    }
}
