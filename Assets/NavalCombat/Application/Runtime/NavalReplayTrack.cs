using NavalCombatCore;

namespace NavalCombat.Application;

// All times are scenario times. Keep the final pose separate from the mutable display.
internal sealed class NavalReplayTrack
{
    public readonly ShipLog Ship;
    public readonly string Side;
    readonly TimeLoc[] points;
    readonly (DateTime Time, double Cumulative)[] impacts;
    readonly ShipLoss loss;
    readonly MapState finalMap;
    readonly DateTime end;
    readonly DateTime? sinkingAt;
    readonly SinkingKind sinkingKind;
    readonly Dictionary<string, List<ContactChange>> sightings = new();
    TimeLoc displayed;
    SinkingState sinking;

    public NavalReplayTrack(ShipLog ship, DateTime end)
    {
        Ship = ship;
        Side = ((IShipGroupMember)ship).GetRootParent()?.objectId;
        loss = ship.loss;
        finalMap = ship.mapState;
        this.end = end;
        var pending = ship.PendingSinking();
        if (loss?.secondsAlreadySinking > 0)
        {
            sinkingAt = loss.time.AddSeconds(-loss.secondsAlreadySinking);
            sinkingKind = loss.kind;
        }
        else if (pending != null)
        {
            sinkingAt = end.AddSeconds(-pending.turnClock.elapsedSeconds);
            sinkingKind = pending.kind;
        }
        var last = loss?.time ?? end;
        points = ship.timeLocLogs.Where(p => p.time < last).OrderBy(p => p.time)
            .Append(ship.TrackPoint(last)).ToArray();
        double total = 0;
        impacts = ship.logs.Where(l => l is ShipLogBatteryHitLog or ShipLogRapidFiringGunHitLog or ShipLogTorpedoHitLog)
            .OrderBy(l => l.time).Select(l => (l.time, total += l switch {
                ShipLogBatteryHitLog hit => hit.damagePoint,
                ShipLogRapidFiringGunHitLog hit => hit.damagePoint,
                ShipLogTorpedoHitLog hit => hit.damagePoint,
                _ => 0d
            })).ToArray();
    }

    double DamageThrough(DateTime time)
    {
        int lo = 0, hi = impacts.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (impacts[mid].Time <= time) lo = mid + 1;
            else hi = mid;
        }
        return lo == 0 ? 0 : impacts[lo - 1].Cumulative;
    }

    public void AddContact(ContactChange change)
    {
        if (!sightings.TryGetValue(change.side, out var list)) sightings.Add(change.side, list = new());
        list.Add(change);
    }

    // Only interpolate between fixes in the same uninterrupted sighting.
    public readonly record struct Window(TimeLoc Fix, DateTime Until);
    public Window Contact(string side, DateTime time, DateTime fogStart)
    {
        if (side == null || side == Side || !sightings.TryGetValue(side, out var list)) return default;
        for (int i = list.Count - 1; i >= 0; --i)
        {
            var change = list[i];
            if (change.time < fogStart) break;
            if (change.time > time || !change.visible ||
                i + 1 < list.Count && list[i + 1].time == change.time) continue;
            return new(change.fix, i + 1 < list.Count ? list[i + 1].time : DateTime.MaxValue);
        }
        return default;
    }

    public bool Seen(string side, DateTime time, ContactChange fog) =>
        side == null || Side == side || fog?.visible != true || Contact(side, time, fog.time).Until > time;

    public readonly record struct Pose(double Lat, double Lon, double Heading, double Speed);
    public Pose Position(DateTime time, Window window = default) => Sample(time, window, out _);

    Pose Sample(DateTime time, Window window, out TimeLoc a)
    {
        int lo = 0, hi = points.Length;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (points[mid].time <= time) lo = mid + 1;
            else hi = mid;
        }
        a = points[Math.Max(0, lo - 1)];
        if (window.Fix != null && (lo == 0 || a.time < window.Fix.time)) a = window.Fix;
        if (lo == points.Length || time <= a.time)
            return new(a.latDeg, a.lonDeg, a.headingDeg, a.speedKnots);
        if (window.Fix != null && points[lo].time >= window.Until)
        {
            // Continue on the observed course up to the last visible second.
            // Never use a later, hidden fix to bend this part of the track.
            double elapsed = Math.Min((time - a.time).TotalSeconds, Math.Max(0, (window.Until - a.time).TotalSeconds - 1));
            double angle = a.headingDeg * Math.PI / 180;
            double distance = elapsed * a.speedKnots / 216000;
            double lon = a.lonDeg + Math.Sin(angle) * distance / Math.Max(.001, Math.Cos(a.latDeg * Math.PI / 180));
            return new(a.latDeg + Math.Cos(angle) * distance, Math.IEEERemainder(lon, 360), a.headingDeg, a.speedKnots);
        }

        var b = points[lo];
        double seconds = (b.time - a.time).TotalSeconds;
        double u = (time - a.time).TotalSeconds / seconds, v = 1 - u;
        double lonDelta = Math.IEEERemainder(b.lonDeg - a.lonDeg, 360);
        double width = Math.Max(.001, Math.Cos((a.latDeg + b.latDeg) * Math.PI / 360));
        double dy = b.latDeg - a.latDeg, dx = lonDelta * width;
        // Cubic Hermite in the local tangent plane. Bound tangents for ships that
        // stopped or doubled back, and take the short arc at north / the date line.
        double limit = 1.5 * Math.Sqrt(dx * dx + dy * dy);
        double d0 = Math.Clamp(a.speedKnots * seconds / 216000, -limit, limit) * u * v * v;
        double d1 = Math.Clamp(b.speedKnots * seconds / 216000, -limit, limit) * u * u * v;
        double h0 = a.headingDeg * Math.PI / 180, h1 = b.headingDeg * Math.PI / 180;
        double blend = u * u * (3 - 2 * u);
        return new(a.latDeg + blend * dy + d0 * Math.Cos(h0) - d1 * Math.Cos(h1),
            Math.IEEERemainder(a.lonDeg + blend * lonDelta + (d0 * Math.Sin(h0) - d1 * Math.Sin(h1)) / width, 360),
            (a.headingDeg + Math.IEEERemainder(b.headingDeg - a.headingDeg, 360) * u + 360) % 360,
            a.speedKnots * v + b.speedKnots * u);
    }

    public TimeLoc LastFix(Window window)
    {
        Sample(window.Until.AddTicks(-1), window, out var point);
        return point;
    }

    public bool Deployed(DateTime time) => time >= points[0].time && (loss == null || time < loss.time)
        && (time < end || finalMap == MapState.Deployed);

    public void Apply(DateTime time, Window window)
    {
        var p = Sample(time, window, out var point);
        Ship.position.LatDeg = p.Lat;
        Ship.position.LonDeg = p.Lon;
        Ship.headingDeg = p.Heading;
        Ship.speedKnots = p.Speed;
        Ship.loss = loss != null && time >= loss.time ? loss : null;
        Ship.mapState = time >= end ? finalMap : Ship.loss != null ? MapState.Destroyed :
            Deployed(time) ? MapState.Deployed : MapState.NotDeployed;
        Ship.operationalState = point.condition;
        // Apply direct hits between fixes. Secondary effects and repairs reconcile
        // at the next known condition, without replaying any damage rolls.
        Ship.damagePoint = point.damagePoint;
        if (time > point.time && Ship.IsOnMap() && impacts.Length != 0)
            Ship.damagePoint += DamageThrough(time) - DamageThrough(point.time);
        Ship.dynamicStatus.engineRoomFloodingHits = point.engineFloods;
        Ship.dynamicStatus.boilerRoomFloodingHits = point.boilerFloods;
        Ship.searchLightHits.portEnabled = point.portBeam >= 0;
        Ship.searchLightHits.starboardEnabled = point.starboardBeam >= 0;
        Ship.searchLightHits.portDirectionDeg = point.portBeam;
        Ship.searchLightHits.starboardDirectionDeg = point.starboardBeam;
        if (displayed != point)
        {
            Ship.subStates.RemoveAll(s => s is ShipboardFireState or SectorFireState or SinkingState ||
                s.lifeCycle == StateLifeCycle.ShipboardFire);
            sinking = null;
            if (point.fires != null)
                foreach (var fire in point.fires)
                {
                    SubState effect = fire.sector < 0 ? new ShipboardFireState() :
                        new SectorFireState { fireAndSmokeVLocation = (SectorFireState.SectionVLocation)fire.sector };
                    effect.objectId = fire.id;
                    effect.severity = fire.severity;
                    Ship.subStates.Add(effect);
                }
            displayed = point;
        }
        if (sinkingAt is DateTime since && time >= since && Ship.IsOnMap())
        {
            if (sinking == null) Ship.subStates.Add(sinking = new SinkingState { kind = sinkingKind });
            sinking.turnClock.elapsedSeconds = (time - since).TotalSeconds;
            Ship.operationalState = ShipOperationalState.FloodingObstruction;
        }
        else if (sinking != null)
        {
            Ship.subStates.Remove(sinking);
            sinking = null;
        }
    }
}
