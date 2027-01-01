using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NavalCombat.Application;

// Each instance belongs to a single seat for the lifetime of its connection. Never put live
// simulation objects, scenario XML, another fleet's plans or provider settings on the wire.
sealed class AgentObservation
{
    readonly Dictionary<string, string> aliases = new();
    readonly Dictionary<string, string> ids = new();
    int friendlyCount, enemyCount;

    string Remember(string id, bool own)
    {
        if (aliases.TryGetValue(id, out var key)) return key;
        key = own ? "F" + ++friendlyCount : "E" + ++enemyCount;
        aliases.Add(id, key);
        ids.Add(key, id);
        return key;
    }

    string Key(string id) => id != null && aliases.TryGetValue(id, out var alias) ? alias : null;

    public string Resolve(string alias) => ids.TryGetValue(alias, out var id) ? id :
        throw new InvalidDataException("Unknown ship alias.");

    static double R(double number) => Math.Round(number, 2);

    // Keep large scenario prompts tractable. Ranges are inclusive and never bridge a missing sighting.
    string Sightings(IEnumerable<string> targets)
    {
        var numbers = targets.Select(x => int.Parse(Key(x).Substring(1))).OrderBy(x => x).ToArray();
        var parts = new List<string>();
        for (int i = 0; i < numbers.Length; i++)
        {
            var start = numbers[i];
            while (i + 1 < numbers.Length && numbers[i + 1] == numbers[i] + 1) i++;
            parts.Add(start == numbers[i] ? "E" + start : $"E{start}-E{numbers[i]}");
        }
        return string.Join(",", parts);
    }

    public string Capture(IBattleCommands port, BattleSituation v, string requestId, string fleet,
        string objective, string previousIntent)
    {
        var review = port.GetCommandReview();
        var memory = port.GetContactMemory();
        var stations = port.GetFormation().ToDictionary(x => x.ShipId);
        var weapons = port.GetFleetFireStatus().ToDictionary(x => x.ShipId);
        foreach (var own in v.Friendly) Remember(own.Track.Id, true);
        foreach (var contact in v.Contacts) Remember(contact.Track.Id, false);
        foreach (var lost in memory) Remember(lost.LastKnown.Id, false);
        var friendly = new JArray();
        foreach (var x in v.Friendly)
        {
            var t = x.Track;
            var s = stations[t.Id];
            var w = weapons[t.Id];
            friendly.Add(new JArray(Key(t.Id), t.Name, t.Type, Math.Round(t.Latitude, 5), Math.Round(t.Longitude, 5),
                t.Heading, t.Knots, R(x.DamagePercent), Math.Floor(x.MaxKnots * 100) / 100, x.State, x.Leader, s.Mode, Key(s.ReferenceId),
                s.OrderedYards, s.ActualYards, R(x.OrderedHeading), R(x.OrderedKnots), x.FireDoctrine, Key(x.ConstraintId),
                x.GunRangeYd, Sightings(w.Sightings), new JArray(w.Batteries.Select(b =>
                    new JArray(b.Caliber, b.Rounds, b.Mounts, new JArray(b.Targets.Select(Key))))),
                s.OrderedBearing, s.Absolute, s.TorpedoMode));
        }
        var data = new JObject
        {
            ["protocol"] = "naval.turn.v1", ["requestId"] = requestId, ["fleet"] = fleet,
            ["time"] = v.Time, ["endTime"] = v.EndTime, ["turnSeconds"] = 120,
            ["fog"] = v.Fog, ["visibility"] = v.Visibility, ["seaState"] = v.SeaState,
            ["objective"] = objective, ["previousIntent"] = previousIntent,
            ["friendlyColumns"] = "id,name,type,lat,lon,heading,knots,damagePct,maxKnots,state,leader,control,reference,orderedYd,actualYd,orderedHeading,orderedKnots,fireDoctrine,constraint,maxGunYd,sightings,batteries,orderedBearing,absolute,torpedoMode",
            ["batteryColumns"] = "inches,rounds,operationalMounts,targetIds",
            ["friendly"] = friendly,
            ["contactColumns"] = "id,name,type,lat,lon,heading,knots,damageBand",
            ["contacts"] = new JArray(v.Contacts.Select(x => new JArray(Key(x.Track.Id), x.Track.Name, x.Track.Type,
                Math.Round(x.Track.Latitude, 5), Math.Round(x.Track.Longitude, 5), x.Track.Heading, x.Track.Knots, x.DamageBand))),
            ["lostColumns"] = "id,name,type,ageSeconds,estimatedLat,estimatedLon,lastHeading,lastKnots,lastDamageBand",
            ["lost"] = new JArray(memory.Select(x => new JArray(Key(x.LastKnown.Id), x.LastKnown.Name, x.LastKnown.Type,
                x.AgeSeconds, Math.Round(x.EstimatedLatitude, 5), Math.Round(x.EstimatedLongitude, 5),
                x.LastKnown.Heading, x.LastKnown.Knots, x.LastDamageBand))),
            ["stragglerColumns"] = "id,reference,orderedYd,actualYd",
            ["stragglers"] = new JArray(review.Stragglers.Select(x => new JArray(Key(x.ShipId), Key(x.ReferenceId),
                x.OrderedYards, x.ActualYards))),
            ["concentrationColumns"] = "target,batteries,modifier,shooters",
            ["concentration"] = new JArray(review.Concentration.Select(x => new JArray(Key(x.TargetId), x.Batteries,
                x.Modifier, new JArray(x.ShooterIds.Select(Key)))))
        };
        if (port.GetTurnEvents() is { } r)
        {
            foreach (var change in r.FriendlyChanges) Remember(change.Id, true);
            data["lastTurn"] = new JObject
            {
                ["start"] = r.Start, ["end"] = r.End,
                ["newContacts"] = new JArray(r.NewContacts.Select(Key)),
                ["lostContacts"] = new JArray(r.LostContacts.Select(Key)),
                ["changesColumns"] = "id,beforePct,afterPct,state,mapState,torpedoHits",
                ["changes"] = new JArray(r.FriendlyChanges.Select(x => new JArray(Key(x.Id), R(x.DamageBefore),
                    R(x.DamageAfter), x.State, x.MapState, x.TorpedoHits))),
                ["visibleFireColumns"] = "shooter,target,rounds,hits",
                ["visibleFire"] = new JArray(r.Gunfire.GroupBy(x => (x.ShooterId, x.TargetId)).Select(g =>
                    new JArray(Key(g.Key.ShooterId), Key(g.Key.TargetId), g.Sum(x => x.Rounds), g.Sum(x => x.Hits)))),
                ["torpedoesColumns"] = "shooter,launched",
                ["torpedoes"] = new JArray(r.Torpedoes.Select(x => new JArray(Key(x.ShooterId), x.Count)))
            };
        }
        return data.ToString(Formatting.None);
    }
}
