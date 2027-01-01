using CoreUtils;
using NavalCombatCore;

namespace NavalCombat.Application;

public sealed record TurnReport(DateTime Start, DateTime End, string Phase, string[] NewContacts,
    string[] LostContacts, ShipChange[] FriendlyChanges, ShotSummary[] Gunfire, LaunchSummary[] Torpedoes);
public sealed record ShipChange(string Id, double DamageBefore, double DamageAfter, string State,
    string MapState, int TorpedoHits);
public sealed record ShotSummary(string ShooterId, string TargetId, double Inches, int Rounds, int Hits);
public sealed record LaunchSummary(string ShooterId, int Count);

public sealed partial class BattleSession
{
    TurnReport lastReport;
    BattleSituation turnStart;
    readonly Dictionary<string, int> logOffsets = new();
    readonly Dictionary<(string Shooter, string Target, double Inches), (int Rounds, int Hits)> shots = new();
    readonly Dictionary<string, int> launches = new();

    public TurnReport GetTurnEvents()
    {
        RequirePlayerView();
        return UsesFleetTurns ? ports[PlayerRootGroupId].View.lastReport : lastReport;
    }

    public void EndTurn(DateTime at)
    {
        if (UsesFleetTurns)
        {
            HumanCommands.EndTurn(at);
            return;
        }
        RequireCommandWindow(at);
        BeginTurnCapture();
        Changed += CompleteCommandTurn;
        RunForMinutes(2);
    }

    void BeginTurnCapture()
    {
        ResetCommandTurn();
        turnStart = GetSituation();
        foreach (var x in GameState.shipLogsOnMap.Where(IsPlayerSideMember))
            logOffsets[x.objectId] = x.logs.Count;
        GameState.GunneryShotResolved += CollectShot;
        GameState.TorpedoLaunched += CollectLaunch;
    }

    void ResetCommandTurn()
    {
        if (GameState != null)
        {
            GameState.GunneryShotResolved -= CollectShot;
            GameState.TorpedoLaunched -= CollectLaunch;
        }
        Changed -= CompleteCommandTurn;
        shots.Clear();
        launches.Clear();
        logOffsets.Clear();
        turnStart = null;
        lastReport = null;
    }

    // Filter at emission for each seat, independently of the displayed player's event stream.
    // Do not expose the underlying damage rolls, hidden attackers or running torpedo tracks.
    void CollectShot(GunneryShotResolvedEvent shot)
    {
        if (shot == null || !CanPresentShot(shot)) return;
        var key = (shot.ShooterId, shot.TargetId, shot.ShellDiameterInch);
        shots.TryGetValue(key, out var tally);
        shots[key] = (tally.Rounds + 1, tally.Hits + (shot.Hit ? 1 : 0));
    }

    void CollectLaunch(TorpedoLaunchedEvent launch)
    {
        if (!CanDisplay(EntityManager.Instance.Get<ShipLog>(launch.ShooterId))) return;
        launches.TryGetValue(launch.ShooterId, out var count);
        launches[launch.ShooterId] = count + 1;
    }

    void CompleteCommandTurn()
    {
        if (turnStart == null || Phase == BattlePhase.Running && Speed != SimulationSpeed.Paused) return;
        if (Phase is not (BattlePhase.Running or BattlePhase.Ended))
        {
            ResetCommandTurn();
            return;
        }
        var before = turnStart.Contacts.Select(x => x.Track.Id).ToArray();
        var after = Contacts().Select(x => x.objectId).ToArray();
        var changes = new List<ShipChange>();
        foreach (var ship in turnStart.Friendly)
        {
            var id = ship.Track.Id;
            var x = EntityManager.Instance.Get<ShipLog>(id);
            if (x == null) continue;
            var current = DescribeFriendly(x);
            int hits = x.logs.Skip(logOffsets[id]).OfType<ShipLogTorpedoHitLog>().Count();
            if (hits != 0 || ship.DamagePercent != current.DamagePercent || ship.State != current.State || !x.IsOnMap())
                changes.Add(new(id, ship.DamagePercent, current.DamagePercent, current.State, x.mapState.ToString(), hits));
        }
        var report = new TurnReport(turnStart.Time, GameState.scenarioState.dateTime, Phase.ToString(),
            after.Except(before).ToArray(), before.Except(after).ToArray(), changes.ToArray(),
            shots.Select(k => new ShotSummary(k.Key.Shooter, k.Key.Target, k.Key.Inches, k.Value.Rounds, k.Value.Hits)).ToArray(),
            launches.Select(k => new LaunchSummary(k.Key, k.Value)).ToArray());
        ResetCommandTurn();
        lastReport = report;
    }
}
