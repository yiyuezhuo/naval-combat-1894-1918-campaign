using NavalCombatCore;

namespace NavalCombat.Application;

// Build only the sparse event index when opening a finished game. The firing
// records already contain the rolls, so this never calls the combat resolver.
internal sealed class NavalReplayEvents
{
    internal sealed class Batch
    {
        public readonly List<GunneryShotResolvedEvent> Shots = new();
        public readonly List<TorpedoLaunchedEvent> Launches = new();
        public readonly List<ShipBlastEvent> Blasts = new();
    }

    readonly Dictionary<int, Batch> batches = new();
    readonly Dictionary<string, NavalReplayTrack> tracks;
    readonly DateTime start;

    public NavalReplayEvents(NavalGameState model, Dictionary<string, NavalReplayTrack> tracks)
    {
        this.tracks = tracks;
        start = model.scenarioState.beginDateTime;
        foreach (var track in tracks.Values)
        {
            var ship = track.Ship;
            for (int i = 0; i < ship.batteryStatus.Count; ++i)
            {
                var battery = ship.shipClass?.batteryRecords.ElementAtOrDefault(i);
                foreach (var mount in ship.batteryStatus[i].mountStatus)
                    foreach (var log in mount.logs)
                        AddShot(track, log.firingTargetObjectId, mount.objectId, log.firingTime,
                            battery?.shellSizeInch ?? 0, log.distanceYards, log.hit, log);
            }
            foreach (var rapid in ship.rapidFiringStatus)
            {
                double inches = rapid.GetRapidFireBatteryRecord()?.GetShellSizeInch() ?? 0;
                foreach (var log in rapid.logs)
                    AddShot(track, log.firingTargetObjectId, rapid.objectId, log.firingTime,
                        inches, log.distanceYards, log.hit, null);
            }
            if (ship.explosion is { } blast) At(blast.time).Blasts.Add(blast.Event(ship.objectId));
        }
        foreach (var t in model.launchedTorpedos)
        {
            if (t.launchPosition != null)
                At(t.launchTime).Launches.Add(new(t.launchTime, t.shooterId, t.objectId,
                    t.launchPosition.LatDeg, t.launchPosition.LonDeg));
            if (t.endgameType == LaunchedTorpedoEndgameType.Hit && t.hitTargetObjectId != null)
                At(t.endTime).Blasts.Add(new(t.endTime, t.hitTargetObjectId, null, t.headingDeg,
                    t.position.LatDeg, t.position.LonDeg));
        }
    }

    Batch At(DateTime time)
    {
        int second = (int)Math.Ceiling((time - start).TotalSeconds);
        if (!batches.TryGetValue(second, out var batch)) batches.Add(second, batch = new());
        return batch;
    }

    public Batch Find(int second) => batches.GetValueOrDefault(second);
    public IEnumerable<GunneryShotResolvedEvent> Shots => batches.Values.SelectMany(b => b.Shots);

    void AddShot(NavalReplayTrack from, string id, string weapon, DateTime time, double inches,
        double yards, bool hit, MountFiringRecord gun)
    {
        if (time < start || id == null || !tracks.TryGetValue(id, out var to)) return;
        var p = from.Position(time);
        var q = to.Position(time);
        bool merchant = hit && gun?.DamageSchema == DamageSchema.MerchantVessal;
        At(time).Shots.Add(new GunneryShotResolvedEvent(time, from.Ship.objectId, id, weapon,
            gun == null ? GunneryWeaponKind.RapidFiring : GunneryWeaponKind.Battery, yards,
            inches, hit, p.Lat, p.Lon, q.Lat, q.Lon) {
            Ammunition = gun?.ammunitionType,
            Armor = gun != null && hit && !merchant ? gun.ShellDamageResult == null
                ? ArmorLocation.Ineffective : gun.ArmorLocation : null,
            MerchantLocation = merchant ? gun.HitLocationMerchantVessel : null,
            Penetration = gun?.ShellDamageResult != null ? gun.HitPenDetType : null
        });
    }
}
