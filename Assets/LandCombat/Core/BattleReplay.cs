namespace LandCombat.Core;

public sealed record UnitCondition(UnitState State, Hex Position, int Facing, Formation Formation, int Strength,
    double Suppression, double Morale, double Fatigue, bool Routed, double Minutes, bool Fired, bool Moved,
    bool Attacked, bool ActedBeforeFiring);
public sealed record KillCredit(string TargetId, int Count);
public sealed record RecordedUnit(string Id, UnitCondition Condition, KillCredit[] Kills);
public sealed record RecordedPhase(DateTime Time, int Round, int Side, bool Finished, bool Fog, bool FriendlyAiActive = false);
public sealed record RecordedView(string[] Visible, Contact[] Contacts);
public sealed record RecordedViewDelta(int Side, string[] VisibleAdded, string[] VisibleRemoved,
    Contact[] ContactsUpdated, string[] ContactsRemoved);
public sealed record RecordedCommandRoll(string UnitId, double Normal, double Disconnected);
public sealed record RecordedAssault(string UnitId, Hex Target);
public sealed record RecordedObjective(int Index, int? Owner);
public sealed record BattleState(RecordedPhase Phase, RecordedUnit[] Units, RecordedObjective[] Objectives,
    RecordedView[] Views, RecordedCommandRoll[] CommandRolls, RecordedAssault[] Assaults, BattleEvent[] Log)
{
    public RecordedAiPlan[] Plans { get; init; } = [];
}
public sealed record BattleDelta(RecordedPhase Phase, RecordedUnit[] Units, RecordedObjective[] Objectives,
    RecordedViewDelta[] Views, RecordedCommandRoll[] CommandRolls, string[] RemovedCommandRolls,
    RecordedAssault[] Assaults, BattleEvent[] AddedLog)
{
    public RecordedAiPlan[] Plans { get; init; } = [];
    public string[] RemovedPlans { get; init; } = [];
}
public sealed record BattleRecord(long Sequence, BattleCue Cue, BattleDelta Delta);

public sealed partial class Battle
{
    public BattleState CaptureState() => CaptureStateFromLog(0);
    internal BattleState CaptureStateFromLog(int logStart) => new(new(Time, Round, ActiveSide, Finished, FogOfWar, FriendlyAiActive),
        Units.Select(u => new RecordedUnit(u.Id, new(u.State, u.Position, u.Facing, u.Formation, u.Strength,
            u.Suppression, u.Morale, u.Fatigue, u.Routed, u.Minutes, u.Fired, u.Moved, u.Attacked, u.ActedBeforeFiring),
            u.KillsByUnit.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new KillCredit(k.Key, k.Value)).ToArray())).ToArray(),
        Objectives.Select((o, i) => new RecordedObjective(i, o.Owner)).ToArray(),
        Enumerable.Range(0, 2).Select(side => new RecordedView(visible[side].Order(StringComparer.Ordinal).ToArray(),
            contacts[side].Values.OrderBy(c => c.UnitId, StringComparer.Ordinal).ToArray())).ToArray(),
        commandRolls.OrderBy(p => p.Key.Id, StringComparer.Ordinal).Select(p => new RecordedCommandRoll(p.Key.Id, p.Value.Normal, p.Value.Disconnected)).ToArray(),
        assaults.Select(p => new RecordedAssault(p.Key.Id, p.Value)).ToArray(), Events.Skip(logStart).ToArray())
        { Plans = aiPlans.Values.OrderBy(p => p.Key, StringComparer.Ordinal).ToArray() };

    public void RestoreState(BattleState state)
    {
        if (!displayOnly) throw new InvalidOperationException("Playback state belongs to a display, not the simulation.");
        Events.Clear(); aiPlans.Clear();
        for (var side = 0; side < 2; side++) { visible[side].Clear(); contacts[side].Clear(); }
        commandRolls.Clear();
        ApplyDelta(new(state.Phase, state.Units, state.Objectives,
            state.Views.Select((v, side) => new RecordedViewDelta(side, v.Visible, [], v.Contacts, [])).ToArray(),
            state.CommandRolls, [], state.Assaults, state.Log) { Plans = state.Plans });
    }

    public void ApplyDelta(BattleDelta delta)
    {
        if (!displayOnly) throw new InvalidOperationException("Playback cannot mutate the simulation.");
        var phase = delta.Phase;
        Time = phase.Time; Round = phase.Round; ActiveSide = phase.Side; Finished = phase.Finished; FogOfWar = phase.Fog; FriendlyAiActive = phase.FriendlyAiActive;
        var byId = Units.ToDictionary(u => u.Id);
        foreach (var record in delta.Units) byId[record.Id].ApplyRecorded(record);
        foreach (var objective in delta.Objectives) Objectives[objective.Index].Owner = objective.Owner;
        foreach (var view in delta.Views)
        {
            visible[view.Side].ExceptWith(view.VisibleRemoved); visible[view.Side].UnionWith(view.VisibleAdded);
            foreach (var id in view.ContactsRemoved) contacts[view.Side].Remove(id);
            foreach (var contact in view.ContactsUpdated) contacts[view.Side][contact.UnitId] = contact;
        }
        foreach (var id in delta.RemovedCommandRolls) commandRolls.Remove(byId[id]);
        foreach (var roll in delta.CommandRolls) commandRolls[byId[roll.UnitId]] = (roll.Normal, roll.Disconnected);
        assaults.Clear(); foreach (var assault in delta.Assaults) assaults.Add(byId[assault.UnitId], assault.Target);
        Events.AddRange(delta.AddedLog);
        foreach (var key in delta.RemovedPlans) aiPlans.Remove(key);
        foreach (var plan in delta.Plans) aiPlans[plan.Key] = plan;
        observationCache.Clear(); observationUnits = []; observationTiles = []; observationOccupation = null;
        pathCache.Clear(); pathUnits = [];
    }
}

/// <summary>Append-only, local authoritative history. Not a fog-filtered network payload.</summary>
public sealed class BattleHistory
{
    private sealed record Checkpoint(BattleState State, int LogCount);
    private readonly List<BattleRecord> records = [];
    private readonly SortedDictionary<int, Checkpoint> checkpoints = [];
    // This display owns the shared, append-only history log; checkpoints retain only its prefix length.
    private readonly Battle checkpointDisplay;
    public int Count => records.Count;
    public int Position { get; private set; }
    public const int CheckpointInterval = 64;
    public BattleHistory(Battle initial)
    {
        checkpointDisplay = initial.CaptureDisplay();
        checkpoints.Add(0, CaptureCheckpoint());
    }
    private Checkpoint CaptureCheckpoint() => new(
        checkpointDisplay.CaptureStateFromLog(checkpointDisplay.Events.Count), checkpointDisplay.Events.Count);
    public BattleRecord this[int index] => records[index];
    public void Append(BattleRecord record)
    {
        if (record.Sequence != records.Count + 1L) throw new InvalidOperationException("History requires contiguous, unique sequence numbers.");
        records.Add(record); checkpointDisplay.ApplyDelta(record.Delta);
        if (records.Count % CheckpointInterval == 0) checkpoints.Add(records.Count, CaptureCheckpoint());
    }
    public BattleRecord? Advance(Battle display)
    {
        if (Position == records.Count) return null;
        var record = records[Position++]; display.ApplyDelta(record.Delta); return record;
    }
    public void Seek(Battle display, int position)
    {
        if (position < 0 || position > Count) throw new ArgumentOutOfRangeException(nameof(position));
        var checkpoint = checkpoints.Last(c => c.Key <= position);
        display.RestoreState(checkpoint.Value.State);
        display.Events.AddRange(checkpointDisplay.Events.Take(checkpoint.Value.LogCount));
        Position = checkpoint.Key;
        while (Position < position) Advance(display);
    }
}

public sealed class BattleRecorder : IDisposable
{
    private readonly Battle battle;
    private readonly Action<BattleRecord> publish;
    private BattleState previous;
    private int logCount;
    public long Sequence { get; private set; }
    public BattleRecorder(Battle battle, Action<BattleRecord> publish)
    {
        this.battle = battle; this.publish = publish; previous = battle.CaptureState(); logCount = battle.Events.Count;
        battle.ReplayBoundary += Record;
    }
    private void Record(BattleCue cue)
    {
        var state = battle.CaptureStateFromLog(logCount); var prior = previous.Units.ToDictionary(u => u.Id);
        var changes = state.Units.Where(u => !prior.TryGetValue(u.Id, out var old) || old.Condition != u.Condition || !old.Kills.SequenceEqual(u.Kills)).ToArray();
        var views = new List<RecordedViewDelta>();
        for (var side = 0; side < state.Views.Length; side++)
        {
            var before = previous.Views[side]; var after = state.Views[side];
            var oldContacts = before.Contacts.ToDictionary(c => c.UnitId);
            var currentContacts = after.Contacts.Select(c => c.UnitId).ToHashSet(StringComparer.Ordinal);
            var added = after.Visible.Except(before.Visible, StringComparer.Ordinal).ToArray();
            var removed = before.Visible.Except(after.Visible, StringComparer.Ordinal).ToArray();
            // Record equality includes observation time and every reported detail, not just location.
            var updated = after.Contacts.Where(c => !oldContacts.TryGetValue(c.UnitId, out var old) || old != c).ToArray();
            var forgotten = before.Contacts.Where(c => !currentContacts.Contains(c.UnitId)).Select(c => c.UnitId).ToArray();
            if (added.Length + removed.Length + updated.Length + forgotten.Length > 0)
                views.Add(new(side, added, removed, updated, forgotten));
        }
        var oldRolls = previous.CommandRolls.ToDictionary(r => r.UnitId);
        var currentRolls = state.CommandRolls.Select(r => r.UnitId).ToHashSet(StringComparer.Ordinal);
        var rolls = state.CommandRolls.Where(r => !oldRolls.TryGetValue(r.UnitId, out var old) || old != r).ToArray();
        var removedRolls = previous.CommandRolls.Where(r => !currentRolls.Contains(r.UnitId)).Select(r => r.UnitId).ToArray();
        var oldPlans = previous.Plans.ToDictionary(p => p.Key);
        var planKeys = state.Plans.Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        var delta = new BattleDelta(state.Phase, changes, state.Objectives.Where((o, i) => o != previous.Objectives[i]).ToArray(),
            views.ToArray(), rolls, removedRolls, state.Assaults, state.Log)
        {
            Plans = state.Plans.Where(p => oldPlans.GetValueOrDefault(p.Key) != p).ToArray(),
            RemovedPlans = previous.Plans.Where(p => !planKeys.Contains(p.Key)).Select(p => p.Key).ToArray()
        };
        previous = state; logCount += state.Log.Length;
        publish(new(++Sequence, cue, delta));
    }
    public void Dispose() => battle.ReplayBoundary -= Record;
}
