using NavalCombatCore;

namespace NavalCombat.Application;

public enum ReplayLogFilter { Events, Major, Gunnery, Reports }
public enum ReplayLogKind { Battery, Rapid, Torpedo, Explosion, Loss, Condition, Salvo, Report }

public sealed record ReplayHit(double Damage, ArmorLocation? Armor = null,
    HitLocationMerchantVessel? Merchant = null, HitPenDetType? Penetration = null);

public sealed record ReplayLogEntry(DateTime Time, ReplayLogKind Kind, ShipLog Target, ShipLog Shooter = null)
{
    public bool Major => Kind is ReplayLogKind.Torpedo or ReplayLogKind.Explosion or ReplayLogKind.Loss;
    public int Count { get; init; } = 1;
    public IReadOnlyList<ReplayHit> Hits { get; init; } = Array.Empty<ReplayHit>();
    public SinkingKind? Loss { get; init; }
    public Catastrophe? Explosion { get; init; }
    public ShipOperationalState? Condition { get; init; }
    public string Report { get; init; }
    public int RoundsHit { get; init; }
    public double Inches { get; init; }
    public double Yards { get; init; }
    public bool Rapid { get; init; }
}

/// <summary>Indexes final-state evidence once. Only the elapsed, visible prefix is exposed.</summary>
public sealed class NavalReplayLog
{
    readonly NavalReplayPlayer player;
    readonly NavalReplayEvents events;
    readonly Dictionary<string, NavalReplayTrack> tracks;
    readonly List<ReplayLogEntry> actions = new(), reports = new();
    readonly List<ReplayLogEntry> rows = new(), major = new();
    ReplayLogEntry[] salvos;
    public int Count { get; private set; }
    public int MajorCount { get; private set; }
    public ReplayLogFilter Filter { get; private set; }
    public ShipLog Ship { get; private set; }

    // Both indexes start at the most recent event.
    public ReplayLogEntry this[int index] => rows[Count - 1 - Check(index, Count)];
    public ReplayLogEntry Major(int index) => major[MajorCount - 1 - Check(index, MajorCount)];
    static int Check(int index, int count) => (uint)index < (uint)count ? index : throw new ArgumentOutOfRangeException(nameof(index));

    internal NavalReplayLog(NavalReplayPlayer player, NavalReplayEvents events,
        Dictionary<string, NavalReplayTrack> tracks)
    {
        this.player = player;
        this.events = events;
        this.tracks = tracks;
        var hits = new Dictionary<(DateTime, ReplayLogKind, ShipLog, ShipLog), List<ReplayHit>>();
        var torpedoes = player.Display.GameState.launchedTorpedos.Where(t => t.objectId != null)
            .ToDictionary(t => t.objectId);
        var recorded = new HashSet<string>();
        foreach (var track in tracks.Values)
        {
            var ship = track.Ship;
            foreach (var log in ship.logs)
            {
                switch (log)
                {
                    case ShipLogBatteryHitLog b:
                        bool merchant = b.damageSchema == DamageSchema.MerchantVessal;
                        AddHit(b.time, ReplayLogKind.Battery, ship, b.shooterId,
                            new(b.damagePoint, merchant ? null : b.ArmorLocation,
                                merchant ? b.HitLocationMerchantVessel : null,
                                !merchant && b.ArmorLocation == ArmorLocation.Ineffective ? null : b.hitPenDetType));
                        break;
                    case ShipLogRapidFiringGunHitLog r:
                        AddHit(r.time, ReplayLogKind.Rapid, ship, r.shooterId, new(r.damagePoint));
                        break;
                    case ShipLogTorpedoHitLog t:
                        var id = t.torpedoObjectId;
                        if (id != null) recorded.Add(id);
                        AddHit(t.time, ReplayLogKind.Torpedo, ship,
                            id == null ? null : torpedoes.GetValueOrDefault(id)?.shooterId, new(t.damagePoint));
                        break;
                    case ShipLogStringLog s when !string.IsNullOrWhiteSpace(s.description):
                        reports.Add(new(s.time, ReplayLogKind.Report, ship) { Report = s.description });
                        break;
                }
            }
            if (ship.explosion is { } blast)
                actions.Add(new(blast.time, ReplayLogKind.Explosion, ship) { Explosion = blast.kind });
            if (ship.loss is { } loss)
                actions.Add(new(loss.time, ReplayLogKind.Loss, ship) { Loss = loss.kind });
            ShipOperationalState? previous = null;
            foreach (var point in ship.timeLocLogs)
            {
                if (previous != null && previous != point.condition)
                    actions.Add(new(point.time, ReplayLogKind.Condition, ship) { Condition = point.condition });
                previous = point.condition;
            }
        }
        foreach (var t in torpedoes.Values)
            if (!recorded.Contains(t.objectId) && t.endgameType == LaunchedTorpedoEndgameType.Hit
                && Find(t.hitTargetObjectId) is { } target)
                AddHit(t.endTime, ReplayLogKind.Torpedo, target, t.shooterId, new(t.inflictDamagePoint));
        foreach (var ((time, kind, target, shooter), parts) in hits)
            actions.Add(new(time, kind, target, shooter) { Hits = parts, Count = parts.Count });
        // Preserve distinct events at the same instant, with loss above explosion above hit.
        actions = actions.OrderBy(e => e.Time).ThenBy(e => e.Kind).ToList();
        reports.Sort((a, b) => a.Time.CompareTo(b.Time));
        Select(ReplayLogFilter.Events);

        void AddHit(DateTime time, ReplayLogKind kind, ShipLog target, string shooter, ReplayHit hit)
        {
            var key = (time, kind, target, Find(shooter));
            if (!hits.TryGetValue(key, out var parts)) hits[key] = parts = new();
            parts.Add(hit);
        }
    }

    ShipLog Find(string id) => id == null ? null : tracks.GetValueOrDefault(id)?.Ship;

    // Don't pay the cost of grouping all gun records until analysis is requested.
    ReplayLogEntry[] Salvos() => salvos ??= events.Shots.GroupBy(s =>
        (s.ResolutionTime, s.ShooterId, s.TargetId, s.WeaponKind, s.ShellDiameterInch))
        .Select(g => new ReplayLogEntry(g.Key.ResolutionTime, ReplayLogKind.Salvo,
            Find(g.Key.TargetId), Find(g.Key.ShooterId)) {
            Count = g.Count(), RoundsHit = g.Count(s => s.Hit), Inches = g.Key.ShellDiameterInch,
            Yards = g.Average(s => s.DistanceYards), Rapid = g.Key.WeaponKind == GunneryWeaponKind.RapidFiring
        }).OrderBy(e => e.Time).ToArray();

    public void Select(ReplayLogFilter filter, ShipLog ship = null)
    {
        Filter = filter;
        Ship = ship;
        rows.Clear();
        major.Clear();
        foreach (var action in actions)
        {
            if (filter != ReplayLogFilter.Events && !action.Major) continue;
            var e = Visible(action);
            if (e == null) continue;
            if (e.Major) major.Add(e);
            if (filter is ReplayLogFilter.Events or ReplayLogFilter.Major) rows.Add(e);
        }
        if (filter is ReplayLogFilter.Reports or ReplayLogFilter.Gunnery)
        {
            IEnumerable<ReplayLogEntry> source = filter == ReplayLogFilter.Reports ? reports : Salvos();
            foreach (var entry in source)
                if (Visible(entry) is { } e) rows.Add(e);
        }
        Seek(player.Tape.Start.AddSeconds(player.Seconds));
    }

    ReplayLogEntry Visible(ReplayLogEntry e)
    {
        if (e.Time < player.Tape.Start) return null;
        var side = player.SideId;
        if (side != null && player.Mode(e.Time) is { visible: true } fog)
        {
            // Free text can name an unobserved third party. Never parse it for intelligence.
            if (e.Kind == ReplayLogKind.Report) return null;
            var target = tracks[e.Target.objectId];
            if (!target.Seen(side, e.Time, fog)) return null;
            if (e.Shooter != null)
            {
                var from = tracks[e.Shooter.objectId];
                if (e.Kind == ReplayLogKind.Salvo && from.Side != side) return null;
                if (!from.Seen(side, e.Time, fog)) e = e with { Shooter = null };
            }
            if (target.Side != side)
            {
                if (e.Kind == ReplayLogKind.Condition) return null;
                e = e with { Hits = Array.Empty<ReplayHit>(), Explosion = null, Loss = null };
            }
        }
        // Filter after redaction so a ship query cannot identify a hidden attacker.
        return Ship == null || e.Target == Ship || e.Shooter == Ship ? e : null;
    }

    internal void Seek(DateTime now)
    {
        Count = Through(rows);
        MajorCount = Through(major);
        int Through(List<ReplayLogEntry> entries)
        {
            int lo = 0, hi = entries.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (entries[mid].Time <= now) lo = mid + 1;
                else hi = mid;
            }
            return lo;
        }
    }
}
