using GeographicLib;
using NavalCombatCore;

namespace NavalCombat.Application;

public sealed record ContactEstimate(Track LastKnown, DateTime LastSeen, double EstimatedLatitude,
    double EstimatedLongitude, double AgeSeconds, string LastDamageBand);
public sealed record FormationGap(string ShipId, string ReferenceId, double OrderedYards, double ActualYards,
    double MaxKnots, double LeaderKnots);
public sealed record ConcentratedFire(string TargetId, int Batteries, int Modifier, string[] ShooterIds);
public sealed record CommandReview(DateTime Time, FormationGap[] Stragglers, ConcentratedFire[] Concentration);

public sealed partial class BattleSession
{
    // Only observed values are retained. Never use a live enemy reference to extrapolate a lost track.
    readonly record struct Observation(DateTime Seen, double Lat, double Lon, double Heading, double Speed,
        string Name, string Type, ObservedDamage Damage);
    readonly Dictionary<string, Observation> remembered = new();

    void RecordVisibleContacts()
    {
        if (UsesFleetTurns)
        {
            foreach (var p in ports.Values) p.View.RecordVisibleContacts();
            return;
        }
        if (!HasPlayerFog)
        {
            remembered.Clear();
            return;
        }
        var now = GameState.scenarioState.dateTime;
        foreach (var x in GameState.shipLogsOnMapOrDestroyed)
        {
            if (IsPlayerSideMember(x) || !CanDisplay(x)) continue;
            if (!x.IsOnMap())
            {
                remembered.Remove(x.objectId);
                continue;
            }
            var seen = remembered.TryGetValue(x.objectId, out var last);
            remembered[x.objectId] = new(now, x.position.LatDeg, x.position.LonDeg, Math.Round(x.headingDeg, 2),
                Math.Round(x.speedKnots, 2), seen ? last.Name : DisplayNames.Ship(x),
                seen ? last.Type : x.shipClass.GetAcronym(), ShipTypeLossItem.ClassifyDamage(x));
        }
    }

    public ContactEstimate[] GetContactMemory()
    {
        RequirePlayerView();
        if (UsesFleetTurns) return ports[PlayerRootGroupId].View.GetContactMemory();
        RecordVisibleContacts();
        var now = GameState.scenarioState.dateTime;
        var visible = Contacts().Select(x => x.objectId).ToHashSet();
        return remembered.Where(pair => !visible.Contains(pair.Key)).Select(pair =>
        {
            var o = pair.Value;
            var age = Math.Max(0, (now - o.Seen).TotalSeconds);
            Geodesic.WGS84.Direct(o.Lat, o.Lon, o.Heading, o.Speed * 1852 * age / 3600, out double lat, out double lon);
            return new ContactEstimate(new Track(pair.Key, o.Name, o.Type, o.Lat, o.Lon, o.Heading, o.Speed),
                o.Seen, lat, lon, age, o.Damage.ToString());
        }).OrderBy(x => x.AgeSeconds).ToArray();
    }

    public CommandReview GetCommandReview()
    {
        RequirePlayerView();
        var own = GameState.shipLogsOnMap.Where(IsPlayerSideMember).ToDictionary(x => x.objectId);
        var gaps = new List<FormationGap>();
        foreach (var station in GetFormation())
        {
            if (station.OrderedYards is not double ordered || station.ActualYards is not double actual ||
                actual <= ordered + Math.Max(250, ordered * 0.5) || !own.TryGetValue(station.ReferenceId, out var leader)) continue;
            gaps.Add(new(station.ShipId, station.ReferenceId, ordered, actual,
                own[station.ShipId].GetMaxSpeedKnots(), leader.speedKnots));
        }
        using var context = GunneryFireContext.Begin();
        var fire = new List<ConcentratedFire>();
        foreach (var target in Contacts())
        {
            if (!context.shipLogSupplementaryMap.TryGetValue(target, out var allocation)) continue;
            var shooters = allocation.shipLogsFiredAtMe.Where(s => IsPlayerSideMember(s) && GameState.CanSee(s, target)).ToArray();
            var batteries = shooters.Sum(s => s.batteryStatus.Count(b => allocation.batteriesFiredAtMe.Contains(b)));
            int penalty = RuleChart.GetOverConcentrationOffset(batteries);
            if (penalty < 0) fire.Add(new(target.objectId, batteries, penalty, shooters.Select(s => s.objectId).ToArray()));
        }
        return new(GameState.scenarioState.dateTime, gaps.OrderByDescending(x => x.ActualYards - x.OrderedYards).ToArray(),
            fire.OrderBy(x => x.Modifier).ToArray());
    }
}
