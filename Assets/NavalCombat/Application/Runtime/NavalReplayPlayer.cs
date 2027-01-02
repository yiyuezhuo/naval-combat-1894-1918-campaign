using NavalCombatCore;

namespace NavalCombat.Application;

public sealed partial class BattleSession
{
    NavalReplayPlayer replay;
    public bool IsReplay => replay != null;

    public bool TryReplayMotion(ShipLog ship, double ageSeconds,
        out (double Lat, double Lon, float Heading, float Speed) pose)
    {
        pose = default;
        if (!IsReplay || ageSeconds < 0 || !CanDisplay(ship)) return false;
        var then = GameState.scenarioState.dateTime.AddSeconds(-ageSeconds);
        if (then < replay.Tape.Start || IsContact(ship) && then < VisibleSince(ship)) return false;
        return replay.TryMotion(ship, then, out pose);
    }
    bool replayFog;
    internal readonly Dictionary<ShipLog, DateTime> replayContacts = new();

    public DateTime VisibleSince(ShipLog ship) => IsReplay
        ? replayContacts.GetValueOrDefault(ship, DateTime.MaxValue)
        : GameState.ContactSince(PlayerRootGroupId, ship);

    internal void AttachReplay(NavalGameState model, NavalReplayPlayer player)
    {
        GameState = model;
        ScenarioTitle = player.Tape.Title;
        TimeZoneOffset = player.Tape.Offset;
        replay = player;
        Phase = BattlePhase.Ended;
    }

    internal void ReplayView(string side, bool fog, SimulationSpeed speed)
    {
        PlayerRootGroupId = side;
        ParticipationMode = side == null ? BattleParticipationMode.Observer : BattleParticipationMode.FleetCommand;
        replayFog = fog;
        replayContacts.Clear();
        remembered.Clear();
        Speed = speed;
        LastNonPausedSpeed = speed;
    }

    internal void Remember(ShipLog ship, TimeLoc point)
    {
        remembered[ship.objectId] = new(point.time, point.latDeg, point.lonDeg, point.headingDeg, point.speedKnots,
            DisplayNames.Ship(ship), ship.shipClass.GetAcronym(),
            ShipTypeLossItem.ClassifyDamage(point.damagePoint, ship.shipClass.damagePoint));
    }

    internal void PresentReplay(NavalReplayEvents.Batch batch, Func<string, bool> visible)
    {
        if (batch.Shots.Count != 0)
            GunneryShotsResolved?.Invoke(batch.Shots.Where(s => visible(s.ShooterId) && visible(s.TargetId)).ToArray(), Speed);
        if (batch.Launches.Count != 0)
            TorpedoesLaunched?.Invoke(batch.Launches.Where(t => visible(t.ShooterId)).ToArray(), Speed);
        foreach (var blast in batch.Blasts)
            if (visible(blast.TargetId)) ShipBlast?.Invoke(blast);
    }
}

/// <summary>Interpolates historical fixes in an isolated display. Dispose before returning to combat.</summary>
public sealed class NavalReplayPlayer : IDisposable
{
    readonly NavalGameState.ReplayScope scope;
    readonly ShipGroup[] sides;
    readonly Dictionary<string, NavalReplayTrack> tracks;
    readonly ContactChange[] modes;
    readonly NavalReplayEvents events;
    readonly LaunchedTorpedo[] torpedoes;
    readonly LatLon[] endpoints;
    int side = -1;
    int applied = -1;
    bool closed;
    internal string SideId => side < 0 ? null : sides[side].objectId;

    public NavalReplay Tape { get; }
    public BattleSession Display { get; }
    public NavalReplayLog Log { get; }
    public double Seconds { get; private set; }
    public bool Playing { get; set; }
    public SimulationSpeed Rate { get; set; } = SimulationSpeed.Fast;
    public SimulationSpeed PlaybackRate => Reviewing ? SimulationSpeed.Realtime : Rate;
    double? reviewEnd;
    public bool Reviewing => reviewEnd.HasValue;
    public int Viewpoint => side;
    public (int Rounds, int Hits, int Launches) Activity { get; private set; }

    public NavalReplayPlayer(NavalReplay tape, IScenarioDataSource source)
    {
        Tape = tape;
        Display = new BattleSession(source);
        var model = tape.CreateDisplay();
        scope = new NavalGameState.ReplayScope(model);
        try
        {
            Display.AttachReplay(model, this);
            sides = Display.RootGroups.ToArray();
            tracks = model.shipLogs.ToDictionary(s => s.objectId, s => new NavalReplayTrack(s, model.scenarioState.dateTime));
            modes = model.contactHistory.Where(c => c.side == null).ToArray();
            foreach (var c in model.contactHistory)
                if (c.side != null && tracks.TryGetValue(c.target, out var track)) track.AddContact(c);
            events = new NavalReplayEvents(model, tracks);
            Log = new NavalReplayLog(this, events, tracks);
            torpedoes = model.launchedTorpedos.ToArray();
            endpoints = torpedoes.Select(t => t.position.Clone()).ToArray();
            Seek(0);
        }
        catch { scope.Dispose(); throw; }
    }

    public void Dispose()
    {
        closed = true;
        scope.Dispose();
    }

    public void SetViewpoint(int index)
    {
        if (index < -1 || index >= sides.Length) throw new ArgumentOutOfRangeException(nameof(index));
        side = index;
        applied = -1;
        Log.Select(Log.Filter);
        Seek(Seconds);
    }

    internal ContactChange Mode(DateTime time)
    {
        for (int i = modes.Length - 1; i >= 0; i--)
            if (modes[i].time <= time) return modes[i];
        return null;
    }

    internal bool TryMotion(ShipLog ship, DateTime time,
        out (double Lat, double Lon, float Heading, float Speed) pose)
    {
        pose = default;
        var track = tracks[ship.objectId];
        if (!track.Deployed(time)) return false;
        var mode = Mode(time);
        var window = default(NavalReplayTrack.Window);
        if (SideId != null && track.Side != SideId && mode?.visible == true)
        {
            window = track.Contact(SideId, time, mode.time);
            if (window.Until <= time) return false;
        }
        var p = track.Position(time, window);
        pose = (p.Lat, p.Lon, (float)p.Heading, (float)p.Speed);
        return true;
    }

    public void Seek(double seconds)
    {
        reviewEnd = null;
        Apply(seconds);
    }

    public void Review(ReplayLogEntry entry)
    {
        double at = (entry.Time - Tape.Start).TotalSeconds;
        reviewEnd = Math.Min(Tape.Duration, at + 2);
        Apply(Math.Max(0, at - 5));
        Playing = Seconds < reviewEnd.Value;
    }

    void Apply(double seconds)
    {
        if (closed) throw new ObjectDisposedException(nameof(NavalReplayPlayer));
        if (double.IsNaN(seconds)) throw new ArgumentOutOfRangeException(nameof(seconds));
        Seconds = Math.Clamp(seconds, 0, Tape.Duration);
        var time = Tape.Start.AddTicks((long)(Seconds * TimeSpan.TicksPerSecond));
        Display.GameState.scenarioState.dateTime = time;
        var mode = Mode(time);
        bool refresh = applied != (int)Seconds || Display.Speed != PlaybackRate;
        if (refresh) Display.ReplayView(SideId, mode?.visible == true, PlaybackRate);
        Log.Seek(time);
        foreach (var track in tracks.Values)
        {
            var window = default(NavalReplayTrack.Window);
            if (Display.HasPlayerFog && track.Side != SideId)
            {
                window = track.Contact(SideId, time, mode.time);
                if (window.Fix != null)
                {
                    if (time < window.Until)
                    {
                        if (refresh) Display.replayContacts[track.Ship] = window.Fix.time;
                    }
                    else
                    {
                        if (refresh) Display.Remember(track.Ship, track.LastFix(window));
                        window = default;
                    }
                }
            }
            track.Apply(time, window);
        }
        ApplyTorpedoes(time);
        if (refresh) UpdateActivity();
        applied = (int)Seconds;
        if (Seconds >= Tape.Duration) Playing = false;
    }

    public void Advance(double wallSeconds)
    {
        if (!Playing || closed) return;
        int before = (int)Seconds;
        Apply(Math.Min(reviewEnd ?? Tape.Duration, Seconds + Math.Max(0, wallSeconds) * (int)PlaybackRate));
        for (int n = before + 1; n <= (int)Seconds; ++n)
        {
            if (events.Find(n) is not { } batch) continue;
            var time = Tape.Start.AddSeconds(n);
            var mode = Mode(time);
            Display.PresentReplay(batch, id => Visible(id, time, mode));
        }
        if (Seconds >= reviewEnd)
        {
            Playing = false;
            reviewEnd = null;
        }
    }

    bool Visible(string id, DateTime time, ContactChange mode) =>
        tracks.TryGetValue(id, out var track) && track.Seen(SideId, time, mode);

    void UpdateActivity()
    {
        int rounds = 0, hits = 0, launches = 0;
        for (int n = Math.Max(0, (int)Seconds - 9); n <= (int)Seconds; ++n)
        {
            if (events.Find(n) is not { } batch) continue;
            var time = Tape.Start.AddSeconds(n);
            var mode = Mode(time);
            foreach (var shot in batch.Shots)
            {
                if (!Visible(shot.ShooterId, time, mode) || !Visible(shot.TargetId, time, mode)) continue;
                ++rounds;
                if (shot.Hit) ++hits;
            }
            foreach (var launch in batch.Launches)
                if (Visible(launch.ShooterId, time, mode)) ++launches;
        }
        Activity = (rounds, hits, launches);
    }

    void ApplyTorpedoes(DateTime time)
    {
        for (int i = 0; i < torpedoes.Length; i++)
        {
            var t = torpedoes[i];
            if (t.launchPosition == null) continue;
            if (time < t.launchTime) { t.mapState = MapState.NotDeployed; continue; }
            if (t.endTime != default && time >= t.endTime)
            {
                t.mapState = MapState.Destroyed;
                t.position.LatDeg = endpoints[i].LatDeg;
                t.position.LonDeg = endpoints[i].LonDeg;
                continue;
            }
            var end = t.endTime == default ? Tape.Start.AddSeconds(Tape.Duration) : t.endTime;
            double span = (end - t.launchTime).TotalSeconds;
            double u = span <= 0 ? 1 : Math.Clamp((time - t.launchTime).TotalSeconds / span, 0, 1);
            var a = t.launchPosition;
            var b = endpoints[i];
            t.mapState = MapState.Deployed;
            t.position.LatDeg = a.LatDeg + (b.LatDeg - a.LatDeg) * u;
            t.position.LonDeg = Math.IEEERemainder(a.LonDeg + Math.IEEERemainder(b.LonDeg - a.LonDeg, 360) * u, 360);
        }
    }
}
