namespace LandCombat.Core;

/// <summary>Generation-only sites; authored map tiles, roads and scenario objectives remain authoritative.</summary>
public sealed record MapGenerationResult(MapDocument Map, IReadOnlyList<Hex> TownCentres, IReadOnlyList<Hex> RoadExits)
{
    /// <summary>No towns means retaining the scenario's existing objectives, including blank maps.</summary>
    public List<ObjectiveDocument>? CreateObjectives(string townLabel, string exitLabel)
    {
        if (TownCentres.Count == 0) return null;
        var result = new List<ObjectiveDocument>(); var used = new HashSet<Hex>();
        void Add(IReadOnlyList<Hex> sites, string label)
        {
            for (var i = 0; i < sites.Count; i++) if (used.Add(sites[i]))
                result.Add(new() { Name = $"{label} {i + 1}", X = sites[i].X, Y = sites[i].Y });
        }
        Add(TownCentres, townLabel); Add(RoadExits, exitLabel); return result;
    }
}
