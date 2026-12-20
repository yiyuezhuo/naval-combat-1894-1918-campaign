namespace LandCombat.Core;

/// <summary>Shared terrain and occupancy sight rules, without creating or advancing a battle.</summary>
public sealed class SightQuery
{
    public SightTrace Trace(Battlefield map, Hex start, Hex target, bool findNearest = false, Func<Hex, bool>? occupied = null)
    {
        if (!map.Tiles.TryGetValue(start, out var startTile) || !map.Tiles.TryGetValue(target, out var endTile)) return new(false, target, 0);
        if (start == target) return new(true, null, 1);
        var h0 = startTile.Elevation + 5; var h1 = endTile.Elevation + 5;
        SightTrace result = new(true, null, 1); var firstEntry = double.PositiveInfinity;
        foreach (var segment in SightGeometry(start, target))
        {
            var (hex, low, high, edgeOther) = segment;
            if (low >= firstEntry || !map.Tiles.ContainsKey(hex)) continue;
            var lineHeight = Math.Min(h0 + (h1 - h0) * Math.Clamp(low, 0, 1), h0 + (h1 - h0) * Math.Clamp(high, 0, 1));
            bool Blocks(Hex cell)
            {
                if (cell == start || cell == target || !map.Tiles.TryGetValue(cell, out var ground)) return false;
                var obstacle = ground.Elevation + ((occupied?.Invoke(cell) ?? false) ? 5 : 0);
                return ground.Terrain is Terrain.Forest or Terrain.Town || obstacle >= lineHeight - 1e-7;
            }
            if (!Blocks(hex) || edgeOther is { } other && !Blocks(other)) continue;
            var fraction = Math.Clamp((low + high) / 2, 0, 1);
            Edge? edge = edgeOther is { } adjacent ? Edge.Between(hex, adjacent) : null;
            result = new(false, hex, fraction, edge); firstEntry = low;
            if (!findNearest) return result;
        }
        return result;
    }

    private readonly record struct SightCell(Hex Hex, double Low, double High, Hex? EdgeOther);
    private readonly Dictionary<(Hex, Hex), SightCell[]> sightGeometry = [];
    private SightCell[] SightGeometry(Hex start, Hex target)
    {
        if (sightGeometry.TryGetValue((start, target), out var cached)) return cached;
        // Geometry is independent of mutable terrain and unit occupancy. Bound long-battle memory.
        if (sightGeometry.Count >= 65536) sightGeometry.Clear();
        return sightGeometry[(start, target)] = BuildSightGeometry(start, target);
    }
    private static SightCell[] BuildSightGeometry(Hex start, Hex target)
    {
        var count = start.Steps(target) * 3;
        var candidates = new HashSet<Hex>();
        for (var i = 0; i <= count; i++)
        {
            var t = (double)i / count;
            var x = start.WorldX + (target.WorldX - start.WorldX) * t; var y = start.WorldY + (target.WorldY - start.WorldY) * t;
            var nearest = Hex.FromWorld(x, y);
            candidates.Add(nearest);
            // Include neighbours before exact clipping so very short corner crossings are not missed.
            for (var d = 0; d < 6; d++) candidates.Add(nearest.Neighbor(d));
        }
        var result = new List<SightCell>();
        foreach (var hex in candidates.OrderBy(h => h.X).ThenBy(h => h.Y))
        {
            if (hex == start || hex == target) continue;
            var low = 0d; var high = 1d; var intersects = true; Hex? edgeOther = null;
            foreach (var d in Hex.Directions)
            {
                var nx = d.X / Hex.MetersPerHex; var ny = d.Y / Hex.MetersPerHex;
                var origin = (start.WorldX - hex.WorldX) * nx + (start.WorldY - hex.WorldY) * ny;
                var slope = (target.WorldX - start.WorldX) * nx + (target.WorldY - start.WorldY) * ny;
                if (Math.Abs(slope) < 1e-8)
                {
                    if (origin > 75 + 1e-7) intersects = false;
                    if (Math.Abs(origin - 75) <= 1e-7) edgeOther = Hex.FromWorld(hex.WorldX + d.X, hex.WorldY + d.Y);
                }
                else if (slope > 0) high = Math.Min(high, (75 - origin) / slope);
                else low = Math.Max(low, (75 - origin) / slope);
            }
            // A zero-length corner touch never crosses a cell interior.
            if (!intersects || high - low <= 1e-8 || high < 0 || low > 1) continue;
            result.Add(new(hex, low, high, edgeOther));
        }
        return result.ToArray();
    }

}
