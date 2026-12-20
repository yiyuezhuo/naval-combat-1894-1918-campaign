namespace LandCombat.Core;

public sealed partial class Battle
{
    private readonly record struct PathUnit(LandUnit Unit, Hex Position, UnitState State, Formation Formation,
        int Strength, double Guns, double Suppression, bool Routed, bool VisibleA, bool VisibleB);
    private PathUnit[] pathUnits = [];
    private KeyValuePair<Hex, Tile>[] pathTiles = [];
    private KeyValuePair<Edge, EdgeFeature>[] pathEdges = [];
    private Hex[][] pathContacts = [[], []];
    private (int Round, int Side) pathPhase;
    private readonly Dictionary<(LandUnit, Formation), AiPaths> pathCache = [];

    internal Dictionary<(LandUnit, Formation), AiPaths> NavigationCache(LandUnit unit)
    {
        // Compare exact inputs rather than a hash or action counter: scenarios/tests may edit
        // units and terrain directly, and casualties can change stacking without moving anyone.
        var units = Units.Append(unit).Distinct().Select(u => new PathUnit(u, u.Position, u.State, u.Formation, u.Strength, u.Guns,
            u.Suppression, u.Routed, IsVisible(0, u), IsVisible(1, u))).ToArray();
        var tiles = Map.Tiles.ToArray(); var edges = Map.Edges.ToArray();
        Hex[][] known = [KnownEnemyPositions(0).ToArray(), KnownEnemyPositions(1).ToArray()];
        if (pathPhase != (Round, ActiveSide) || !units.SequenceEqual(pathUnits) || !tiles.SequenceEqual(pathTiles) ||
            !edges.SequenceEqual(pathEdges) || !known[0].SequenceEqual(pathContacts[0]) || !known[1].SequenceEqual(pathContacts[1]))
            pathCache.Clear();
        pathPhase = (Round, ActiveSide); pathUnits = units; pathTiles = tiles; pathEdges = edges; pathContacts = known;
        return pathCache;
    }
}
