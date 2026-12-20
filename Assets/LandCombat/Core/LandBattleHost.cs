namespace LandCombat.Core;

public interface ILandBattleHost
{
    ScenarioPackage Package { get; }
    IReadOnlyList<LandTurnEntry> Orders { get; }
    void Checkpoint(List<LandTurnEntry> orders);
    void Finish(Battle battle);
    void ReturnToPort();
}

// A one-shot handoff shared by the campaign and the independently launchable land scene.
public static class LandBattleLaunch
{
    public static ILandBattleHost? Pending { get; set; }
    public static ILandBattleHost? Take() { var host=Pending; Pending=null; return host; }
}

public sealed class LandTurnEntry
{
    public string? command;
    public int side, steps;
    public bool complete;
    internal LandTurnEntry Copy() => (LandTurnEntry)MemberwiseClone();
}

// Only completed AI yields enter the journal. Replaying them recreates the AI iterator,
// command rolls, observation state and both random streams without serializing System.Random.
public sealed class LandOrderJournal
{
    readonly Battle battle;
    readonly LandAi[] ai;
    readonly List<LandTurnEntry> entries = new();
    IEnumerator<AiStep>? iterator;
    LandTurnEntry? active;

    public LandOrderJournal(Battle battle, LandAi[] ai) { this.battle=battle; this.ai=ai; }

    public List<LandTurnEntry> Snapshot()
    {
        lock(entries) return entries.Select(e=>e.Copy()).ToList();
    }

    public CommandOutcome Execute(BattleCommand command)
    {
        var result=battle.Execute(command);
        // A rejected order can still have reached the simulation. Reproduce the exact input sequence.
        entries.Add(new LandTurnEntry { command=DocumentStore.Serialize(command), side=command.Side, complete=true });
        return result;
    }

    public void Restore(IEnumerable<LandTurnEntry> history, CancellationToken token)
    {
        foreach(var item in history)
        {
            var e=item.Copy();
            if(e.command!=null) battle.Execute(DocumentStore.Read<BattleCommand>(e.command));
            else
            {
                iterator=ai[e.side].PlayPhase(cancellation:token).GetEnumerator();
                for(int i=0;i<e.steps;i++)
                    if(!iterator.MoveNext()) throw new InvalidDataException("Expedition AI history ended early.");
                if(e.complete)
                {
                    if(iterator.MoveNext()) throw new InvalidDataException("Expedition AI history is inconsistent.");
                    iterator.Dispose(); iterator=null; e.complete=true;
                }
                else if(battle.ActiveSide!=e.side || battle.Finished){iterator.Dispose();iterator=null;}
                else active=e;
            }
            entries.Add(e);
        }
    }

    public void RunPhase(int side, CancellationToken token)
    {
        if(active==null)
        {
            active=new LandTurnEntry { side=side };
            lock(entries) entries.Add(active);
            iterator=ai[side].PlayPhase(cancellation:token).GetEnumerator();
        }
        while(iterator!.MoveNext())
        {
            lock(entries) active.steps++;
            token.ThrowIfCancellationRequested();
        }
        lock(entries) active.complete=true;
        iterator.Dispose(); iterator=null; active=null;
    }
}
