using CoreUtils;
using GeographicLib;
using NavalCombatCore;

namespace NavalCombat.Application;

public enum BattlePhase
{
    Loading,
    ScenarioSelection,
    Briefing,
    Running,
    Ended,
    Faulted
}

public enum BattleParticipationMode
{
    None,
    FleetCommand,
    RolePlaying,
    Observer
}

public enum BattleEndCause
{
    None,
    Manual,
    TimeLimit,
    FleetMobility,
    Disengagement
}

public enum SimulationSpeed
{
    Paused = 0,
    Realtime = 1,
    Fast = 5,
    VeryFast = 20,
    Maximum = 60,
    Extreme = 120,
    Accelerated = 480
}

public enum DoctrineDomain
{
    Maneuver,
    Fire,
    Searchlight
}

public enum DoctrineSetting
{
    Inherited,
    Manual,
    Automatic
}

// Only changed orders are submitted. True assigns the clicked ship, false clears the target.
public sealed class ManualTargetOrders
{
    public Dictionary<MountStatusRecord, bool> Guns { get; } = new();
    public Dictionary<FireControlSystemStatusRecord, bool> Directors { get; } = new();
    public Dictionary<(RapidFiringStatus Battery, RapidFiringBatteryLocation Side), bool> RapidFire { get; } = new();
    public Dictionary<TorpedoMountStatusRecord, bool> Torpedoes { get; } = new();
    public Dictionary<MountStatusRecord, AmmunitionType> Ammunition { get; } = new();
}

public sealed partial class BattleSession : IBattleCommands
{
    public const string DefaultScenarioId = "RJH - Battle of Ulsan.scen.xml";
    public const string DefaultScenarioTitle = "RJH - Battle of Ulsan";

    readonly IScenarioDataSource scenarioDataSource;
    readonly List<GunneryShotResolvedEvent> pendingGunneryShots = [];
    readonly List<TorpedoLaunchedEvent> pendingTorpedoLaunches = [];
    double accumulatedSimulationSeconds;
    // A renderer only needs the pair bracketing the last step, even in a catch-up frame.
    public event Action BeforeLastStep;
    bool hasStepInterval;
    public double StepFraction => hasStepInterval && Phase == BattlePhase.Running
        ? Math.Clamp(accumulatedSimulationSeconds, 0d, 1d) : 1d;
    int timedSecondsRemaining;

    public BattleSession(IScenarioDataSource scenarioDataSource)
    {
        this.scenarioDataSource = scenarioDataSource ?? throw new ArgumentNullException(nameof(scenarioDataSource));
    }

    public BattlePhase Phase { get; private set; } = BattlePhase.Loading;
    public SimulationSpeed Speed { get; private set; } = SimulationSpeed.Paused;
    public SimulationSpeed? LastNonPausedSpeed { get; private set; }
    public NavalGameState GameState { get; private set; }
    public InitialMapView InitialMapView { get; private set; }
    public TimeSpan TimeZoneOffset { get; private set; }
    public DateTimeOffset ToScenarioTime(DateTime utcTime) =>
        new DateTimeOffset(DateTime.SpecifyKind(utcTime, DateTimeKind.Utc)).ToOffset(TimeZoneOffset);
    public string CurrentScenarioId { get; private set; }
    public string ScenarioTitle { get; private set; } = DefaultScenarioTitle;
    public BattleParticipationMode ParticipationMode { get; private set; }
    public string PlayerRootGroupId { get; private set; }
    public string PlayerCommandObjectId { get; private set; }
    public bool IsObserverMode => Phase is BattlePhase.Running or BattlePhase.Ended
        && ParticipationMode == BattleParticipationMode.Observer;
    public bool IsRolePlayingMode => Phase is BattlePhase.Running or BattlePhase.Ended
        && ParticipationMode == BattleParticipationMode.RolePlaying;
    public string SelectedObjectId { get; set; }
    public string ErrorMessage { get; private set; }
    public string ErrorDetails { get; private set; }
    public string EndReason { get; private set; }
    public BattleEndCause EndCause { get; private set; }
    (BattleEndCause cause, string mobilitySituation) pendingEnd;
    public BattleEndCause PendingEndCause => pendingEnd.cause;
    public bool AwaitingEndDecision => PendingEndCause != BattleEndCause.None;
    readonly List<(ShipLog ship, ShipLog enemy, double yards)> immobileShipLosses = new();
    public IReadOnlyList<(ShipLog ship, ShipLog enemy, double yards)> ImmobileShipLosses => immobileShipLosses;
    public VictoryStatus Victory { get; private set; }
    public event Action Changed;
    public event Action<IReadOnlyList<GunneryShotResolvedEvent>, SimulationSpeed> GunneryShotsResolved;
    public event Action<ShipBlastEvent> ShipBlast;
    public event Action<IReadOnlyList<TorpedoLaunchedEvent>, SimulationSpeed> TorpedoesLaunched;

    public IReadOnlyList<ShipGroup> RootGroups => GameState?.shipGroups?
        .Where(group => group != null && string.IsNullOrWhiteSpace(group.parentObjectId))
        .ToList() ?? [];

    public async Task LoadDefaultScenarioAsync(CancellationToken cancellationToken = default)
    {
        await LoadScenarioCoreAsync(
            DefaultScenarioId,
            () => scenarioDataSource.LoadDefaultAsync(cancellationToken),
            returnToScenarioSelectionOnFailure: false,
            cancellationToken);
    }

    public Task<bool> LoadScenarioAsync(string scenarioId, CancellationToken cancellationToken = default)
    {
        if (scenarioId == null) throw new ArgumentNullException(nameof(scenarioId));
        if (string.IsNullOrWhiteSpace(scenarioId)) throw new ArgumentException("Value cannot be empty or whitespace.", nameof(scenarioId));
        return LoadScenarioCoreAsync(
            scenarioId,
            () => scenarioDataSource.LoadScenarioAsync(scenarioId, cancellationToken),
            returnToScenarioSelectionOnFailure: true,
            cancellationToken);
    }

    public Task<bool> LoadCampaignScenarioAsync(string scenarioId, CancellationToken cancellationToken = default)
    {
        if (scenarioId == null) throw new ArgumentNullException(nameof(scenarioId));
        if (string.IsNullOrWhiteSpace(scenarioId)) throw new ArgumentException("Value cannot be empty or whitespace.", nameof(scenarioId));
        return LoadScenarioCoreAsync(
            scenarioId,
            () => scenarioDataSource.LoadScenarioAsync(scenarioId, cancellationToken),
            returnToScenarioSelectionOnFailure: false,
            cancellationToken);
    }

    public void LoadFromXml(string scenarioXml, string leadersXml, string shipClassesXml, string namedShipsXml)
    {
        var package = ScenarioPackage.LoadPackage(scenarioXml, leadersXml, shipClassesXml, namedShipsXml);
        AttachGameState(package.GameState);
        InitialMapView = package.InitialMapView;
        TimeZoneOffset = package.TimeZoneOffset;
        CurrentScenarioId ??= DefaultScenarioId;
        ScenarioTitle = GetScenarioTitle(CurrentScenarioId);
        ParticipationMode = BattleParticipationMode.None;
        PlayerRootGroupId = null;
        PlayerCommandObjectId = null;
        SelectedObjectId = null;
        Speed = SimulationSpeed.Paused;
        LastNonPausedSpeed = null;
        ErrorMessage = null;
        ErrorDetails = null;
        Phase = BattlePhase.Briefing;
        NotifyChanged();
    }

    public void LoadGeneratedBattle(NavalGameState generated, string title, string scenarioId, TimeSpan timeZoneOffset = default)
    {
        if (!generated.scenarioState.leaderRulesChosen) generated.scenarioState.leaderRules = LeaderRuleMode.Enhanced;
        if (!generated.scenarioState.immobileShipRuleChosen) generated.scenarioState.resolveImmobileShips = true;
        AttachGameState(generated);
        TimeZoneOffset = timeZoneOffset;
        ScenarioTitle = title;
        CurrentScenarioId = scenarioId;
        Phase = BattlePhase.Briefing;
        NotifyChanged();
    }

    public void ReturnToScenarioSelection()
    {
        ClearFleetSeats();
        ResetCommandTurn();
        Speed = SimulationSpeed.Paused;
        LastNonPausedSpeed = null;
        ParticipationMode = BattleParticipationMode.None;
        PlayerRootGroupId = null;
        PlayerCommandObjectId = null;
        SelectedObjectId = null;
        ErrorMessage = null;
        ErrorDetails = null;
        Phase = BattlePhase.ScenarioSelection;
        NotifyChanged();
    }

    public void StartBattle(string playerRootGroupId,bool initializeDoctrine=true)
    {
        var playerGroup = RootGroups.FirstOrDefault(group => group.objectId == playerRootGroupId)
            ?? throw new ArgumentException("Select a valid player fleet.", nameof(playerRootGroupId));

        ClearFleetSeats();
        ParticipationMode = BattleParticipationMode.FleetCommand;
        PlayerRootGroupId = playerGroup.objectId;
        PlayerCommandObjectId = playerGroup.objectId;
        if (initializeDoctrine) foreach (var root in RootGroups)
        {
            SetDoctrineValue(root.doctrine.maneuverAutomaticType,
                root.objectId == PlayerRootGroupId ? DoctrineSetting.Manual : DoctrineSetting.Automatic);
            SetDoctrineValue(root.doctrine.fireAutomaticType, DoctrineSetting.Automatic);
            SetDoctrineValue(root.doctrine.searchlightAutomaticType, DoctrineSetting.Automatic);
        }

        BeginBattle(playerGroup.objectId, initializeDoctrine);
    }

    public void StartRolePlayingBattle(string commandObjectId, bool initializeRaids = true)
    {
        if (commandObjectId == null) throw new ArgumentNullException(nameof(commandObjectId));
        if (string.IsNullOrWhiteSpace(commandObjectId)) throw new ArgumentException("Value cannot be empty or whitespace.", nameof(commandObjectId));
        var command = EntityManager.Instance.Get<IShipGroupMember>(commandObjectId)
            ?? throw new ArgumentException("Select a valid command or ship.", nameof(commandObjectId));
        var root = command.GetRootParent() as ShipGroup;
        if (root == null || !RootGroups.Any(candidate => candidate.objectId == root.objectId))
            throw new ArgumentException("The selected post does not belong to a scenario fleet.", nameof(commandObjectId));

        ClearFleetSeats();
        ParticipationMode = BattleParticipationMode.RolePlaying;
        PlayerRootGroupId = root.objectId;
        PlayerCommandObjectId = command.objectId;

        foreach (var fleetRoot in RootGroups)
        {
            SetAllAiDoctrine(fleetRoot);
            foreach (var member in fleetRoot.Walk<IShipGroupMember>())
            {
                SetDoctrineValue(member.doctrine.maneuverAutomaticType, DoctrineSetting.Inherited);
                SetDoctrineValue(member.doctrine.fireAutomaticType, DoctrineSetting.Inherited);
                SetDoctrineValue(member.doctrine.searchlightAutomaticType, DoctrineSetting.Inherited);
            }
        }
        SetDoctrineValue(command.doctrine.maneuverAutomaticType, DoctrineSetting.Manual);

        BeginBattle(command.objectId, initializeRaids);
    }

    public void StartObserverBattle(bool initializeRaids = true)
    {
        if (RootGroups.Count == 0)
            throw new InvalidOperationException("The scenario has no fleet to observe.");

        ClearFleetSeats();
        ParticipationMode = BattleParticipationMode.Observer;
        PlayerRootGroupId = null;
        PlayerCommandObjectId = null;
        foreach (var root in RootGroups)
        {
            SetAllAiDoctrine(root);
            foreach (var member in root.Walk<IShipGroupMember>())
            {
                SetAllAiDoctrine(member);
                if (member is ShipLog { pausedTorpedoManeuver: not null } ship) RestoreTorpedoPlan(ship);
            }
        }

        BeginBattle(null, initializeRaids);
    }

    void BeginBattle(string selection, bool initializeRaids)
    {
        ResetCommandTurn();
        bool freshStart = initializeRaids && Phase == BattlePhase.Briefing;
        SelectedObjectId = selection;
        Speed = SimulationSpeed.Paused;
        LastNonPausedSpeed = null;
        GameState.InitializeLeaderEmbarkation();
        GameState.PrepareLeaderInfluence();
        Phase = BattlePhase.Running;
        if (freshStart) StartScenarioRaids();
        // Anchor the existing minute tracks before the first movement step.
        foreach (var ship in GameState.shipLogsOnMap) ship.StepLogging();
        RecordVisibleContacts();
        NotifyChanged();
    }

    // Plan scenario raids before the first movement step, regardless of the
    // remaining time on the tactical clock. Only player commands override doctrine.
    void StartScenarioRaids()
    {
        foreach (var leader in GameState.shipLogsOnMap)
        {
            if (leader.torpedoManeuver?.mission != TorpedoMission.IndependentAttack ||
                !leader.IsManeuverLeader() || !leader.CanBeScreened()) continue;
            var view = ports.TryGetValue(GetSideId(leader) ?? "", out var seat) ? seat.View : this;
            bool player = view.IsPlayerShip(leader) && view.CanOrderTorpedoDivision(leader);
            if (player || leader.UsesAutomaticManeuver())
                ActivateTorpedoDivision(leader, player);
        }
    }

    static void SetAllAiDoctrine(IShipGroupMember member)
    {
        SetDoctrineValue(member.doctrine.maneuverAutomaticType, DoctrineSetting.Automatic);
        SetDoctrineValue(member.doctrine.fireAutomaticType, DoctrineSetting.Automatic);
        SetDoctrineValue(member.doctrine.searchlightAutomaticType, DoctrineSetting.Automatic);
    }

    public void DelegateToAi()
    {
        if (Phase != BattlePhase.Running || AwaitingEndDecision) return;
        if (PlayerCommandObjectId != null)
        {
            var command = EntityManager.Instance.Get<IShipGroupMember>(PlayerCommandObjectId);
            if (command == null) return;
            SetAllAiDoctrine(command);
            if (command is ShipGroup group)
                foreach (var member in group.Walk<IShipGroupMember>())
                {
                    SetDoctrineValue(member.doctrine.maneuverAutomaticType, DoctrineSetting.Inherited);
                    SetDoctrineValue(member.doctrine.fireAutomaticType, DoctrineSetting.Inherited);
                    SetDoctrineValue(member.doctrine.searchlightAutomaticType, DoctrineSetting.Inherited);
                }
        }
        foreach (var ship in GameState.shipLogsOnMap)
            if (ship.pausedTorpedoManeuver != null && IsPlayerShip(ship) && ship.IsManeuverLeader() && CanOrderTorpedoDivision(ship))
                ActivateTorpedoDivision(ship);
        SetSimulationSpeed(SimulationSpeed.Accelerated);
    }

    public void SetSimulationSpeed(SimulationSpeed speed)
    {
        if (Phase != BattlePhase.Running || AwaitingEndDecision)
            return;
        if (UsesFleetTurns && !ResolvingTurn && speed != SimulationSpeed.Paused) return;
        if (!UsesFleetTurns) timedSecondsRemaining = 0;
        if (speed != SimulationSpeed.Paused)
            LastNonPausedSpeed = speed;
        Speed = speed;
        // Preserve the displayed fraction across pause/resume and speed changes.
        accumulatedSimulationSeconds = Math.Min(1d, accumulatedSimulationSeconds);
        NotifyChanged();
    }

    public void RunForMinutes(int minutes)
    {
        if (UsesFleetTurns) return;
        if (minutes < 1 || minutes > 9 || Phase != BattlePhase.Running || AwaitingEndDecision) return;
        SetSimulationSpeed(Speed == SimulationSpeed.Paused
            ? LastNonPausedSpeed ?? SimulationSpeed.Maximum : Speed);
        timedSecondsRemaining = minutes * 60;
    }

    public void TogglePause()
    {
        if (Phase != BattlePhase.Running)
            return;
        SetSimulationSpeed(Speed == SimulationSpeed.Paused
            ? LastNonPausedSpeed ?? SimulationSpeed.Maximum
            : SimulationSpeed.Paused);
    }

    public bool ConcludeBattle(string reason)
    {
        if (Phase == BattlePhase.Ended)
            return true;
        if (Phase != BattlePhase.Running || GameState == null)
            return false;
        EndBattle(BattleEndCause.Manual, string.IsNullOrWhiteSpace(reason) ? "Action concluded." : reason);
        NotifyChanged();
        return true;
    }

    public void AdvanceWallClock(double wallSeconds)
    {
        if (Phase != BattlePhase.Running || Speed == SimulationSpeed.Paused || GameState == null)
            return;

        accumulatedSimulationSeconds += Math.Max(0, wallSeconds) * (int)Speed;
        var steps = Math.Min(60, (int)Math.Floor(accumulatedSimulationSeconds));
        if (timedSecondsRemaining > 0)
            steps = Math.Min(steps, timedSecondsRemaining);
        if (steps <= 0)
            return;

        accumulatedSimulationSeconds -= steps;
        var advanceSpeed = Speed;
        try
        {
            for (var i = 0; i < steps && Phase == BattlePhase.Running; i++)
            {
                if (i == steps - 1) BeforeLastStep?.Invoke();
                GameState.Step(1d);
                RecordVisibleContacts();
                hasStepInterval = true;
                var condition = GetAutoEndCondition();
                if (condition.cause == BattleEndCause.TimeLimit)
                {
                    EndBattle(condition.cause, "The scenario end time has been reached.");
                    break;
                }
                pendingEnd = condition;
                if (AwaitingEndDecision || (timedSecondsRemaining > 0 && --timedSecondsRemaining == 0))
                {
                    Speed = SimulationSpeed.Paused;
                    accumulatedSimulationSeconds = 0;
                    hasStepInterval = false;
                    break;
                }
            }
        }
        catch (Exception ex)
        {
            Speed = SimulationSpeed.Paused;
            Phase = BattlePhase.Faulted;
            ErrorMessage = $"The naval combat model failed to advance: {ex.Message}";
            ErrorDetails = BuildErrorDetails(ex, "Advance naval combat simulation", CurrentScenarioId);
        }

        PublishPendingGunneryShots(advanceSpeed);
        if (pendingTorpedoLaunches.Count > 0)
        {
            var launches = pendingTorpedoLaunches.ToArray(); pendingTorpedoLaunches.Clear();
            TorpedoesLaunched?.Invoke(launches, advanceSpeed);
        }
        CompleteFleetTurn();
        NotifyChanged();
    }

    public void IssueIndependentOrder(string shipId, double headingDeg, double speedKnots)
    {
        var ship = RequireCommandableShip(shipId);
        if (!double.IsFinite(headingDeg) || !double.IsFinite(speedKnots))
            throw new ArgumentOutOfRangeException(nameof(headingDeg), "Course and speed must be finite values.");

        TakeDirectHelm(ship);
        ship.desiredHeadingDeg = MeasureUtils.NormalizeAngle(headingDeg);
        ship.desiredSpeedKnots = Math.Clamp(speedKnots, ship.GetMinSpeedKnots(), ship.GetMaxSpeedKnots());
        NotifyChanged();
    }

    public void SetDesiredHeading(string shipId, double headingDeg)
    {
        var ship = RequireCommandableShip(shipId);
        if (!double.IsFinite(headingDeg))
            throw new ArgumentOutOfRangeException(nameof(headingDeg), "Course must be a finite value.");
        if (HasDivisionHelm(ship) || HasPlayerRoute(ship)) TakeDirectHelm(ship);
        ship.desiredHeadingDeg = MeasureUtils.NormalizeAngle(headingDeg);
        NotifyChanged();
    }

    public void SetDesiredSpeed(string shipId, double speedKnots)
    {
        var ship = RequireCommandableShip(shipId);
        if (!double.IsFinite(speedKnots))
            throw new ArgumentOutOfRangeException(nameof(speedKnots), "Speed must be a finite value.");
        if (HasDivisionHelm(ship)) TakeDirectHelm(ship);
        ship.desiredSpeedKnots = Math.Clamp(speedKnots, ship.GetMinSpeedKnots(), ship.GetMaxSpeedKnots());
        NotifyChanged();
    }

    public void IssueIndependentCourseOrder(string shipId, double latitudeDeg, double longitudeDeg)
    {
        var ship = RequireCommandableShip(shipId);
        if (!double.IsFinite(latitudeDeg) || latitudeDeg is < -90d or > 90d || !double.IsFinite(longitudeDeg))
            throw new ArgumentOutOfRangeException(nameof(latitudeDeg), "The destination must be a valid geographic position.");

        Geodesic.WGS84.Inverse(
            ship.position.LatDeg,
            ship.position.LonDeg,
            latitudeDeg,
            longitudeDeg,
            out _,
            out var azimuthDeg,
            out _);
        if (!double.IsFinite(azimuthDeg))
            throw new InvalidOperationException("A course cannot be calculated for this map position.");

        TakeDirectHelm(ship);
        ship.desiredHeadingDeg = MeasureUtils.NormalizeAngle(azimuthDeg);
        ship.desiredSpeedKnots = Math.Clamp(
            ship.desiredSpeedKnots,
            ship.GetMinSpeedKnots(),
            ship.GetMaxSpeedKnots());
        NotifyChanged();
    }

    // Automatic pursuit also uses manualRoute. Never put a player's first waypoint behind an AI target.
    static bool HasPlayerRoute(ShipLog ship) => ship.HasManualRoute() && ship.controlMode == ControlMode.Independent
        && ship.automaticOperationalRouteTargetObjectId == null && !ship.UsesAutomaticManeuver();

    public void AppendWaypoint(string shipId, LatLon point)
    {
        if (Phase != BattlePhase.Running)
            throw new InvalidOperationException("No battle is running.");
        var ship = RequireCommandableShip(shipId);
        if (ship.IsSurpriseCommandChangeBlocked())
            throw new InvalidOperationException("This ship cannot currently accept orders.");
        ValidateMapPoint(point);

        if (!HasPlayerRoute(ship))
        {
            TakeDirectHelm(ship);
            // Show the first leg immediately, even while the simulation is paused.
            ship.desiredHeadingDeg = MeasureUtils.MeasurePoint(ship.position, point).BearingDeg;
        }
        ship.AppendRouteSegment(new[] { point });
        NotifyChanged();
    }

    public void DetachShip(string shipId)
    {
        var ship = RequireCommandableShip(shipId);
        TakeManualManeuverControl(ship, ControlMode.Independent);
        NotifyChanged();
    }

    static void ValidateMapPoint(LatLon point)
    {
        if (point == null || !double.IsFinite(point.LatDeg) || Math.Abs(point.LatDeg) > 90 ||
            !double.IsFinite(point.LonDeg) || Math.Abs(point.LonDeg) > 180)
            throw new ArgumentException("Invalid map point.", nameof(point));
    }

    public void LaunchBearingOnlyTorpedo(string shipId, LatLon point, int mountIndex, int tubeIndex)
    {
        if (Phase != BattlePhase.Running)
            throw new InvalidOperationException("No battle is running.");
        var ship = RequireDeployedPlayerShip(shipId);
        ValidateMapPoint(point);
        BearingOnlySolution.Launch(ship, point, mountIndex, tubeIndex);
        NotifyChanged();
    }

    public void LaunchTorpedoAtTarget(string shipId, string targetShipId, string mountId, double speedKnots, double rangeYards)
    {
        if (Phase != BattlePhase.Running)
            throw new InvalidOperationException("No battle is running.");
        var ship = RequireDeployedPlayerShip(shipId);
        var target = RequireAttackTarget(ship, targetShipId);
        TorpedoFireEvaluation.LaunchManual(ship, target, mountId, speedKnots, rangeYards);
        NotifyChanged();
    }

    public void SetFollowTarget(string shipId, string targetShipId, double? distanceYards = null)
    {
        var ship = RequireCommandableShip(shipId);
        var target = RequireFriendlyControlTarget(ship, targetShipId);
        EnsureControlRelationshipIsValid(ship, target);
        if (distanceYards.HasValue) ValidatePositiveDistance(distanceYards.Value, "Follow distance");
        TakeManualManeuverControl(ship, ControlMode.FollowTarget);
        ship.followedTargetObjectId = target.objectId;
        if (distanceYards.HasValue) ship.followDistanceYards = distanceYards.Value;
        NotifyChanged();
    }

    public bool CanOrderTorpedoDivision(ShipLog leader)
    {
        if (leader == null || !leader.CanBeScreened() ||
            !(leader.IsTorpedoCraft() || leader.shipClass.type == ShipType.LightCruiser)) return false;
        var members = leader.IsManeuverLeader()
            ? GameState.shipLogsOnMap.Where(s => s.GetControlRoot() == leader).ToList()
            : CollectFormationTree(leader);
        return leader.CanLeadTorpedoDivision(members) && members.All(s => IsPlayerShip(s));
    }

    public void SetTorpedoDivisionAi(string shipId, bool enabled)
    {
        var leader = RequireCommandableShip(shipId);
        if (!leader.IsManeuverLeader() || !CanOrderTorpedoDivision(leader) || leader.IsSurpriseRestricted())
            throw new InvalidOperationException("Select a mobile destroyer division leader.");
        if (enabled) ActivateTorpedoDivision(leader);
        else TakeDirectHelm(leader);
        NotifyChanged();
    }

    void ActivateTorpedoDivision(ShipLog leader, bool playerDirected = true)
    {
        leader.ClearManualRoute();
        leader.ClearAutomaticOperationalRouteState();
        var plan = RestoreTorpedoPlan(leader);
        plan.playerDirected = playerDirected;
        if (leader.IsSurpriseRestricted()) plan.needsPlan = true;
        else GameState.ReplanTorpedoDivision(leader);
    }

    static TorpedoManeuverState RestoreTorpedoPlan(ShipLog leader)
    {
        var plan = leader.torpedoManeuver ??= leader.pausedTorpedoManeuver ?? new();
        leader.pausedTorpedoManeuver = null;
        if (plan.pausedScreenTargetId != null)
        {
            var target = EntityManager.Instance.GetOnMapShipLog(plan.pausedScreenTargetId);
            plan.pausedScreenTargetId = null;
            if (target != null && target.CanBeScreened() && leader.CheckGiveControlTo(target) == ShipLog.CheckGiveControlToResult.Ok)
                leader.AssignScreen(target, automatic: false);
        }
        return plan;
    }

    public void SetTorpedoMission(string shipId, TorpedoMission mission, LatLon objectivePosition = null,
        LatLon rallyPosition = null, IEnumerable<LatLon> route = null, bool repeatAttack = true,
        LatLon withdrawalPoint = null, double? withdrawalCourseDeg = null, bool preservePause = false)
    {
        var leader = RequireCommandableShip(shipId);
        if (!Enum.IsDefined(typeof(TorpedoMission), mission) || !leader.IsManeuverLeader() ||
            !CanOrderTorpedoDivision(leader) || leader.IsSurpriseRestricted())
            throw new InvalidOperationException("Select a mobile destroyer or torpedo boat division leader.");
        static LatLon CopyPoint(LatLon p)
        {
            ValidateMapPoint(p);
            return p.Clone();
        }
        var objective = objectivePosition == null ? null : CopyPoint(objectivePosition);
        var rally = rallyPosition == null ? null : CopyPoint(rallyPosition);
        var exit = withdrawalPoint == null ? null : CopyPoint(withdrawalPoint);
        if (withdrawalCourseDeg is double course && !double.IsFinite(course))
            throw new ArgumentException("Choose a valid withdrawal course.");
        var bearing = withdrawalCourseDeg.HasValue ? MeasureUtils.NormalizeAngle(withdrawalCourseDeg.Value) : -1;
        var waypoints = route?.Select(CopyPoint).ToList() ?? new List<LatLon>();
        bool paused = preservePause && leader.pausedTorpedoManeuver?.mission == mission;
        var state = paused ? leader.pausedTorpedoManeuver : RestoreTorpedoPlan(leader);
        bool redirect = state.mode == TorpedoManeuver.Withdraw && mission == TorpedoMission.IndependentAttack &&
            (state.withdrawalPoint?.LatDeg != exit?.LatDeg || state.withdrawalPoint?.LonDeg != exit?.LonDeg ||
             state.withdrawalCourseDeg != bearing);
        bool restart = !paused && !redirect && (state.mission != mission || state.mode == TorpedoManeuver.Withdraw || !state.playerDirected);
        if (!paused)
        {
            if (mission == TorpedoMission.IndependentAttack) leader.ClearScreen();
            leader.ClearAutomaticOperationalRouteState();
            leader.ClearManualRoute();
        }
        state.mission = mission;
        state.repeatAttack = repeatAttack;
        if (restart || state.objectivePosition?.LatDeg != objective?.LatDeg ||
            state.objectivePosition?.LonDeg != objective?.LonDeg)
        {
            state.searchLeg = state.routeIndex = 0;
            state.lastContactPosition = null;
        }
        else
        {
            int keep = 0;
            while (keep < state.routeIndex && keep < waypoints.Count && keep < state.missionRoute.Count &&
                state.missionRoute[keep].LatDeg == waypoints[keep].LatDeg &&
                state.missionRoute[keep].LonDeg == waypoints[keep].LonDeg) keep++;
            state.routeIndex = keep;
        }
        state.missionRoute = waypoints;
        state.objectivePosition = objective;
        state.rallyPosition = rally;
        state.withdrawalPoint = exit;
        state.withdrawalCourseDeg = bearing;
        if (redirect) state.Issue(TorpedoManeuverOrder.Withdraw, null, GameState.scenarioState.dateTime);
        if (restart)
        {
            state.independent = mission == TorpedoMission.IndependentAttack;
            state.Issue(TorpedoManeuverOrder.Automatic, null, GameState.scenarioState.dateTime);
        }
        if (!paused) GameState.ReplanTorpedoDivision(leader);
        NotifyChanged();
    }

    public void SetTorpedoManeuverOrder(string shipId, TorpedoManeuverOrder order, string targetShipId = null)
    {
        var leader = RequireCommandableShip(shipId);
        if (!Enum.IsDefined(typeof(TorpedoManeuverOrder), order) || !leader.IsManeuverLeader() ||
            !CanOrderTorpedoDivision(leader) || leader.IsSurpriseRestricted())
            throw new InvalidOperationException("Select the leader of a destroyer or torpedo boat division.");
        if (order == TorpedoManeuverOrder.TorpedoAttack && targetShipId == null &&
            leader.TorpedoPlan?.order == TorpedoManeuverOrder.PrepareAttack)
            targetShipId = leader.TorpedoPlan.orderedTargetId;
        var boats = CollectFormationTree(leader).Where(s => s.IsTorpedoCraft() && s.CanBeScreened()).ToList();
        if (targetShipId != null)
        {
            var target = EntityManager.Instance.Get<ShipLog>(targetShipId);
            if (order is not (TorpedoManeuverOrder.PrepareAttack or TorpedoManeuverOrder.TorpedoAttack) ||
                target == null || target.mapState != MapState.Deployed || target.IsLandBattery() ||
                target.operationalState != ShipOperationalState.Operational || GetSideId(target) == GetSideId(leader) ||
                !boats.Any(s => GameState.CanSee(s, target)))
                throw new InvalidOperationException("Choose an enemy ship visible to the destroyer division.");
        }
        if (order == TorpedoManeuverOrder.TorpedoAttack &&
            !boats.Any(s => !s.IsSurpriseRestricted() && s.torpedoSectorStatus.CanLaunch() &&
                s.torpedoSectorStatus.mountStatus.Any(t => t.IsOperational() && t.currentLoad > 0 && t.MountRecord != null)))
            throw new InvalidOperationException("No destroyer has a ready torpedo tube.");

        leader.ClearManualRoute();
        leader.ClearAutomaticOperationalRouteState();
        var state = RestoreTorpedoPlan(leader);
        if (order == TorpedoManeuverOrder.Withdraw) leader.ClearScreen();
        state.Issue(order, targetShipId, GameState.scenarioState.dateTime);
        GameState.ReplanTorpedoDivision(leader);
        NotifyChanged();
    }

    public void UseAutomaticScreenTarget(string shipId)
    {
        var leader = RequireCommandableShip(shipId);
        if (!leader.IsManeuverLeader() || !CanOrderTorpedoDivision(leader) || leader.IsSurpriseRestricted())
            throw new InvalidOperationException("Select a mobile destroyer division leader.");
        if (leader.pausedTorpedoManeuver != null) leader.pausedTorpedoManeuver.pausedScreenTargetId = null;
        leader.ClearScreen();
        ActivateTorpedoDivision(leader);
        NotifyChanged();
    }

    public void SetScreenTarget(string shipId, string targetShipId)
    {
        var ship = RequireCommandableShip(shipId);
        var target = RequireFriendlyControlTarget(ship, targetShipId);
        EnsureControlRelationshipIsValid(ship, target);
        if (!CanOrderTorpedoDivision(ship) || !target.CanBeScreened())
            throw new InvalidOperationException("Screening requires a mobile destroyer division and a mobile friendly ship.");
        if (!ship.IsManeuverLeader()) CancelTorpedoManeuver(ship);
        else if (ship.pausedTorpedoManeuver != null) RestoreTorpedoPlan(ship);
        if (ship.torpedoManeuver is { } raid &&
            (raid.EffectiveMission == TorpedoMission.IndependentAttack || raid.mode == TorpedoManeuver.Withdraw))
        {
            raid.mission = TorpedoMission.Screen;
            raid.Issue(TorpedoManeuverOrder.Automatic, null, GameState.scenarioState.dateTime);
        }
        ship.AssignScreen(target, automatic: false);
        SetManualManeuverDoctrine(ship);
        if (ship.torpedoManeuver != null) GameState.ReplanTorpedoDivision(ship);
        NotifyChanged();
    }

    public void SetRelativeTarget(string shipId, string targetShipId,
        (double DistanceYards, double AzimuthDeg, bool Absolute)? station = null)
    {
        var ship = RequireCommandableShip(shipId);
        var target = RequireFriendlyControlTarget(ship, targetShipId);
        EnsureControlRelationshipIsValid(ship, target);
        if (station is { } order)
            AssignRelativeStation(ship, order.DistanceYards, order.AzimuthDeg, order.Absolute);
        TakeManualManeuverControl(ship, ControlMode.RelativeToTarget);
        ship.relativeTargetObjectId = target.objectId;
        NotifyChanged();
    }

    public void SetFollowParameters(string shipId, double distanceYards)
    {
        var ship = RequireCommandableShip(shipId);
        if (ship.GetEffectiveControlMode() != ControlMode.FollowTarget)
            throw new InvalidOperationException("The selected ship is not following another ship.");
        ValidatePositiveDistance(distanceYards, "Follow distance");
        ship.followDistanceYards = distanceYards;
        SetManualManeuverDoctrine(ship);
        NotifyChanged();
    }

    public void SetRelativeParameters(
        string shipId,
        double distanceYards,
        double azimuthDeg,
        bool absolute)
    {
        var ship = RequireCommandableShip(shipId);
        if (ship.GetEffectiveControlMode() != ControlMode.RelativeToTarget)
            throw new InvalidOperationException("The selected ship is not relative to another ship.");
        AssignRelativeStation(ship, distanceYards, azimuthDeg, absolute);
        SetManualManeuverDoctrine(ship);
        NotifyChanged();
    }

    static void AssignRelativeStation(ShipLog ship, double distanceYards, double azimuthDeg, bool absolute)
    {
        ValidatePositiveDistance(distanceYards, "Relative distance");
        if (!double.IsFinite(azimuthDeg))
            throw new ArgumentOutOfRangeException(nameof(azimuthDeg), "Relative bearing must be finite.");
        ship.relativeToTargetDistanceYards = distanceYards;
        ship.relativeToTargetAzimuth = MeasureUtils.NormalizeAngle(azimuthDeg);
        ship.relativeToAbsolute = absolute;
    }

    public void ReverseControlChain(string shipId)
    {
        var ship = RequireCommandableShip(shipId);
        var members = CollectFormationTree(ship);
        EnsureFormationTreeIsCommandable(members);
        if (!GameState.TryReverseControlChain(ship, out var message))
            throw new InvalidOperationException(message);
        foreach (var member in members)
            SetManualManeuverDoctrine(member);
        NotifyChanged();
    }

    public void ArrangeRelativeFormation(string shipId, RelativeFormationRequest request)
    {
        var ship = RequireCommandableShip(shipId);
        if (request == null) throw new ArgumentNullException(nameof(request));
        ValidatePositiveDistance(request.distanceYards, "Relative formation distance");
        if (!double.IsFinite(request.angleDeg))
            throw new ArgumentOutOfRangeException(nameof(request), "Relative formation bearing must be finite.");

        var normalizedRequest = new RelativeFormationRequest
        {
            mode = request.mode,
            angleDeg = MeasureUtils.NormalizeAngle(request.angleDeg),
            distanceYards = request.distanceYards,
            isSymmetric = request.isSymmetric,
            absolute = request.absolute,
        };
        var members = CollectFormationTree(ship);
        EnsureFormationTreeIsCommandable(members);
        GameState.ApplyRelativeFormation(ship, normalizedRequest);
        foreach (var member in members)
            SetManualManeuverDoctrine(member);
        NotifyChanged();
    }

    public void ArrangeFollowFormation(string shipId, double distanceYards)
    {
        var ship = RequireCommandableShip(shipId);
        ValidatePositiveDistance(distanceYards, "Follow formation distance");
        var members = CollectFormationTree(ship);
        EnsureFormationTreeIsCommandable(members);
        GameState.ApplyFollowFormation(ship, distanceYards);
        foreach (var member in members)
            SetManualManeuverDoctrine(member);
        NotifyChanged();
    }

    ShipLog RequireAttackTarget(ShipLog ship, string targetShipId)
    {
        var target = EntityManager.Instance.Get<ShipLog>(targetShipId)
            ?? throw new ArgumentException("The target ship does not exist.", nameof(targetShipId));
        if (target.mapState != MapState.Deployed || target.operationalState != ShipOperationalState.Operational)
            throw new InvalidOperationException("The target ship is not currently available for attack.");
        if (GetSideId(target) == GetSideId(ship))
            throw new InvalidOperationException("A friendly ship cannot be selected as an attack target.");
        if (!GameState.CanSee(ship, target)) throw new InvalidOperationException("No visual contact from the firing ship.");
        return target;
    }

    public void SetAttackConstraint(string shipId, string targetShipId)
    {
        var ship = RequireDeployedPlayerShip(shipId);
        var target = RequireAttackTarget(ship, targetShipId);
        ship.shipLevelFiringTargetObjectId = target.objectId;
        NotifyChanged();
    }

    public void SetManualTargets(string shipId, string targetShipId, ManualTargetOrders orders)
    {
        if (Phase != BattlePhase.Running)
            throw new InvalidOperationException("No battle is running.");
        var ship = RequireDeployedPlayerShip(shipId);
        var target = RequireAttackTarget(ship, targetShipId);
        var facing = NavalUtils.GetBatterySide(MeasureStats.MeasureApproximation(ship, target).observerToTargetBearingRelativeToBowDeg);

        // Validate the complete edit before changing any tracking or loading progress.
        foreach (var gun in orders.Guns.Keys.Concat(orders.Ammunition.Keys).Distinct())
        {
            var battery = ship.batteryStatus.FirstOrDefault(b => b.mountStatus.Contains(gun));
            if (battery == null || !gun.IsOperational() || (orders.Guns.ContainsKey(gun) && battery.IsChangeTargetBlocked()))
                throw new InvalidOperationException("The selected gun mount is unavailable.");
            if (orders.Ammunition.TryGetValue(gun, out var type) && battery.ammunition.GetValue(type) <= 0)
                throw new InvalidOperationException("The selected ammunition is unavailable.");
        }
        foreach (var director in orders.Directors.Keys)
            if (!ship.batteryStatus.Any(b => b.fireControlSystemStatusRecords.Contains(director) && !b.IsChangeTargetBlocked())
                || !director.IsOperational())
                throw new InvalidOperationException("The selected fire control position is unavailable.");
        foreach (var ((battery, side), assign) in orders.RapidFire)
            if (!ship.rapidFiringStatus.Contains(battery) || !battery.GetSideBatteries().Any(b => b.side == side)
                || (assign && side != facing))
                throw new InvalidOperationException("The selected rapid-fire guns cannot engage this target.");
        foreach (var mount in orders.Torpedoes.Keys)
            if (!ship.torpedoSectorStatus.mountStatus.Contains(mount) || !mount.IsOperational())
                throw new InvalidOperationException("The selected torpedo mount is unavailable.");

        foreach (var (gun, assign) in orders.Guns) gun.SetFiringTarget(assign ? target : null);
        foreach (var (director, assign) in orders.Directors) director.SetTrackingTarget(assign ? target : null);
        foreach (var ((battery, side), assign) in orders.RapidFire)
        {
            var guns = new RapidFiringBatteryStatusOneSide { original = battery, side = side };
            if (assign) guns.SetFiringTargetAutomatic(target);
            else guns.ResetFiringTarget();
        }
        foreach (var (mount, assign) in orders.Torpedoes) mount.SetFiringTarget(assign ? target : null);
        foreach (var (gun, type) in orders.Ammunition) gun.ammunitionType = type;
        NotifyChanged();
    }

    public void CancelAttackConstraint(string shipId)
    {
        var ship = RequireDeployedPlayerShip(shipId);
        ship.shipLevelFiringTargetObjectId = null;
        NotifyChanged();
    }

    public void ReturnManeuverControlToDoctrine(string shipId)
    {
        var ship = RequirePlayerShip(shipId);
        ship.doctrine.maneuverAutomaticType.isInherited = true;
        if (ship.pausedTorpedoManeuver != null && ship.UsesAutomaticManeuver() &&
            ship.IsManeuverLeader() && CanOrderTorpedoDivision(ship)) ActivateTorpedoDivision(ship);
        NotifyChanged();
    }

    public void SetGroupDoctrine(string groupId, DoctrineDomain domain, DoctrineSetting setting)
    {
        var group = EntityManager.Instance.Get<ShipGroup>(groupId)
            ?? throw new ArgumentException("The ship group does not exist.", nameof(groupId));
        if (!IsPlayerMember(group))
            throw new InvalidOperationException("Enemy ship-group doctrine is read-only.");

        switch (domain)
        {
            case DoctrineDomain.Maneuver:
                SetDoctrineValue(group.doctrine.maneuverAutomaticType, setting);
                break;
            case DoctrineDomain.Fire:
                SetDoctrineValue(group.doctrine.fireAutomaticType, setting);
                break;
            case DoctrineDomain.Searchlight:
                SetDoctrineValue(group.doctrine.searchlightAutomaticType, setting);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(domain));
        }
        NotifyChanged();
    }

    public DoctrineSetting GetGroupDoctrineSetting(ShipGroup group, DoctrineDomain domain)
    {
        var value = domain switch
        {
            DoctrineDomain.Maneuver => group.doctrine.maneuverAutomaticType,
            DoctrineDomain.Fire => group.doctrine.fireAutomaticType,
            DoctrineDomain.Searchlight => group.doctrine.searchlightAutomaticType,
            _ => throw new ArgumentOutOfRangeException(nameof(domain))
        };
        return value.isInherited
            ? DoctrineSetting.Inherited
            : value.value == AutomaticType.Automatic ? DoctrineSetting.Automatic : DoctrineSetting.Manual;
    }

    public AutomaticType GetEffectiveDoctrine(Doctrine doctrine, DoctrineDomain domain) => domain switch
    {
        DoctrineDomain.Maneuver => doctrine.GetManeuverAutomaticType(),
        DoctrineDomain.Fire => doctrine.GetFireAutomaticType(),
        DoctrineDomain.Searchlight => doctrine.GetSearchlightAutomaticType(),
        _ => throw new ArgumentOutOfRangeException(nameof(domain))
    };

    public bool IsPlayerMember(IShipGroupMember member)
    {
        if (UsesFleetTurns && !HumanCanPlan) return false;
        if (!IsPlayerSideMember(member) || PlayerCommandObjectId == null)
            return false;
        if (ParticipationMode == BattleParticipationMode.FleetCommand)
            return true;
        if (ParticipationMode != BattleParticipationMode.RolePlaying)
            return false;

        for (IShipGroupMember current = member; current != null; current = current.GetParentGroup())
        {
            if (current.objectId == PlayerCommandObjectId)
                return true;
        }
        return false;
    }

    // Replays also use Ended, but their fleet views follow the recorded visibility.
    public bool HasPlayerFog => PlayerRootGroupId != null && !IsObserverMode &&
        (IsReplay ? replayFog : Phase != BattlePhase.Ended && GameState?.FogOfWarEnabled == true);
    public bool CanInspect(IShipGroupMember member) => !HasPlayerFog || IsPlayerSideMember(member);
    public bool CanDisplay(ShipLog ship) => !HasPlayerFog || ship != null &&
        (IsPlayerSideMember(ship) || (IsReplay ? replayContacts.ContainsKey(ship) : GameState.SideHasContact(PlayerRootGroupId, ship)));
    public bool IsContact(ShipLog ship) => HasPlayerFog && ship != null && !IsPlayerSideMember(ship);

    public bool CanPresentShot(GunneryShotResolvedEvent shot) => !HasPlayerFog ||
        (CanDisplay(EntityManager.Instance.Get<ShipLog>(shot.ShooterId)) &&
         CanDisplay(EntityManager.Instance.Get<ShipLog>(shot.TargetId)));

    public bool IsPlayerShip(ShipLog ship) => IsPlayerMember(ship);

    public ShipLog GetInitialSelectedShip(string observerCommandObjectId = null)
    {
        var candidates = GameState.shipLogs.Where(IsPlayerShip).ToList();
        if (candidates.Count == 0) candidates = GameState.shipLogsOnMap.ToList();
        var commandId = IsObserverMode ? observerCommandObjectId : PlayerCommandObjectId;
        var command = EntityManager.Instance.Get<ShipGroup>(commandId);
        if (command != null)
        {
            var flagship = candidates
                .Where(ship => GameState.shipLogsOnMap.Contains(ship))
                .SelectMany(ship => ship.embarkedLeaders
                    .Where(entry => entry.commandObjectId == commandId && entry.post == LeaderPost.Commander)
                    .Select(entry => new { ship, entry }))
                .OrderByDescending(candidate => candidate.entry.leaderObjectId == command.leader?.objectId)
                .ThenBy(candidate => candidate.entry.GetDisplayPriority())
                .ThenBy(candidate => candidate.ship.objectId, StringComparer.Ordinal)
                .Select(candidate => candidate.ship).FirstOrDefault();
            if (flagship != null) return flagship;
        }
        return candidates.OrderByDescending(ship => ship.GetEffectiveControlMode() == ControlMode.Independent)
            .ThenByDescending(ship => ship.shipClass.displacementTons).FirstOrDefault();
    }
    public bool IsPlayerSideMember(IShipGroupMember member) => member != null
        && PlayerRootGroupId != null
        && member.GetRootParent()?.objectId == PlayerRootGroupId;
    public string GetSideId(IShipGroupMember member) => member?.GetRootParent()?.objectId;
    public IEnumerable<ShipLog> GetShipsForGroup(ShipGroup group) => group?.Walk<ShipLog>() ?? [];

    public IEnumerable<(ShipLog ship, ShipLogLog log)> GetBattleLogs(int limit = 80)
    {
        if (GameState?.shipLogs == null)
            yield break;
        foreach (var entry in GameState.shipLogs
            .Where(ship => ship != null && CanInspect(ship))
            .SelectMany(ship => ship.logs.Where(log => !IsReplay || log.time <= GameState.scenarioState.dateTime).Select(log => (ship, log)))
            .OrderByDescending(entry => entry.log.time)
            .Take(limit))
        {
            yield return entry;
        }
    }

    public Task RestartAsync() => RestartAsync(CancellationToken.None);

    public async Task RestartAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(CurrentScenarioId)
            || string.Equals(CurrentScenarioId, DefaultScenarioId, StringComparison.OrdinalIgnoreCase))
        {
            await LoadDefaultScenarioAsync(cancellationToken);
            return;
        }
        await LoadScenarioAsync(CurrentScenarioId, cancellationToken);
    }

    bool HasDivisionHelm(ShipLog ship) =>
        ship.IsManeuverLeader() && (ship.torpedoManeuver != null || ship.controlMode == ControlMode.ScreenTarget ||
            (ship.UsesAutomaticManeuver() && CanOrderTorpedoDivision(ship)));

    static void TakeDirectHelm(ShipLog ship)
    {
        var plan = ship.TorpedoPlan;
        if (ship.controlMode == ControlMode.ScreenTarget && ship.automaticScreenGroupId == null)
            (plan ??= new()).pausedScreenTargetId = ship.screenTargetObjectId;
        TakeManualManeuverControl(ship, ControlMode.Independent);
        ship.pausedTorpedoManeuver = plan;
    }

    static void CancelTorpedoManeuver(ShipLog ship)
    {
        var root = ship.GetControlRoot();
        if (root != ship && root.torpedoManeuver?.sortieLeaderId == ship.objectId)
            root.torpedoManeuver = null;
        ship.torpedoManeuver = ship.pausedTorpedoManeuver = null;
    }

    static void TakeManualManeuverControl(ShipLog ship, ControlMode controlMode)
    {
        CancelTorpedoManeuver(ship);
        ship.ClearScreen();
        ship.controlMode = controlMode;
        ship.followedTargetObjectId = null;
        ship.relativeTargetObjectId = null;
        ship.ClearManualRoute();
        ship.ClearAutomaticOperationalRouteState();
        SetManualManeuverDoctrine(ship);
    }

    static void SetManualManeuverDoctrine(ShipLog ship)
    {
        ship.doctrine.maneuverAutomaticType.isInherited = false;
        ship.doctrine.maneuverAutomaticType.value = AutomaticType.Manual;
    }

    static void ValidatePositiveDistance(double distanceYards, string label)
    {
        if (!double.IsFinite(distanceYards) || distanceYards <= 0d)
            throw new ArgumentOutOfRangeException(nameof(distanceYards), $"{label} must be greater than 0 yards.");
    }

    ShipLog RequireDeployedPlayerShip(string shipId)
    {
        var ship = RequirePlayerShip(shipId);
        if (ship.mapState != MapState.Deployed || ship.operationalState != ShipOperationalState.Operational)
            throw new InvalidOperationException("This ship cannot currently accept orders.");
        return ship;
    }

    ShipLog RequireFriendlyControlTarget(ShipLog ship, string targetShipId)
    {
        var target = EntityManager.Instance.Get<ShipLog>(targetShipId)
            ?? throw new ArgumentException("The reference ship does not exist.", nameof(targetShipId));
        if (!IsPlayerSideMember(target) || GetSideId(target) != GetSideId(ship))
            throw new InvalidOperationException("The reference ship must belong to the same friendly fleet.");
        if (target.mapState != MapState.Deployed
            || target.operationalState != ShipOperationalState.Operational
            || target.IsLandBattery())
        {
            throw new InvalidOperationException("The reference ship cannot currently control another ship.");
        }
        return target;
    }

    static void EnsureControlRelationshipIsValid(ShipLog ship, ShipLog target)
    {
        switch (ship.CheckGiveControlTo(target))
        {
            case ShipLog.CheckGiveControlToResult.Ok:
                return;
            case ShipLog.CheckGiveControlToResult.LoopingDetected:
                throw new InvalidOperationException("Invalid control relationship: a control loop would be created.");
            case ShipLog.CheckGiveControlToResult.DifferentGroupRootParent:
                throw new InvalidOperationException("Invalid control relationship: ships belong to different fleet commands.");
            default:
                throw new InvalidOperationException("The requested control relationship is invalid.");
        }
    }

    List<ShipLog> CollectFormationTree(ShipLog anchor)
    {
        var ships = GameState.shipLogsOnMap.Where(ship => ship != null).ToList();
        var result = new List<ShipLog>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Queue<ShipLog>();
        queue.Enqueue(anchor);
        visited.Add(anchor.objectId);
        while (queue.Count > 0)
        {
            var parent = queue.Dequeue();
            result.Add(parent);
            foreach (var child in ships.Where(candidate => candidate.GetControlPredecessor() == parent))
            {
                if (visited.Add(child.objectId))
                    queue.Enqueue(child);
            }
        }
        return result;
    }

    void EnsureFormationTreeIsCommandable(IEnumerable<ShipLog> members)
    {
        var outsideCommand = members.FirstOrDefault(member => !IsPlayerShip(member));
        if (outsideCommand != null)
        {
            throw new InvalidOperationException(
                $"The formation includes {outsideCommand.GetMemberName()}, which is outside the player's command.");
        }
    }

    ShipLog RequirePlayerShip(string shipId)
    {
        var ship = EntityManager.Instance.Get<ShipLog>(shipId)
            ?? throw new ArgumentException("The ship does not exist.", nameof(shipId));
        if (!IsPlayerShip(ship))
            throw new InvalidOperationException("Orders cannot be issued to an enemy ship.");
        return ship;
    }

    ShipLog RequireCommandableShip(string shipId)
    {
        var ship = RequireDeployedPlayerShip(shipId);
        if (ship.IsLandBattery())
            throw new InvalidOperationException("A land battery cannot accept movement orders.");
        return ship;
    }

    static void SetDoctrineValue(Inheriable<AutomaticType> value, DoctrineSetting setting)
    {
        if (setting == DoctrineSetting.Inherited)
        {
            value.isInherited = true;
            return;
        }

        value.isInherited = false;
        value.value = setting == DoctrineSetting.Automatic ? AutomaticType.Automatic : AutomaticType.Manual;
    }

    (BattleEndCause cause, string mobilitySituation) GetAutoEndCondition()
    {
        var state = GameState.scenarioState;
        if (state.hasEndDateTime && state.dateTime >= state.endDateTime)
            return (BattleEndCause.TimeLimit, null);

        var operationalRoots = GetOperationalRootGroups();
        if (operationalRoots.Count <= 1)
        {
            state.firstDisengaged = false;
            if (state.disableFirstRemainOneOperationalFleetPrompt) return default;
            var remaining = operationalRoots.FirstOrDefault()?.First();
            var key = remaining == null ? "none" : "fleet:" + (((IShipGroupMember)remaining).GetRootParent()?.objectId ?? remaining.objectId);
            return state.acknowledgedMobilitySituation == key ? default : (BattleEndCause.FleetMobility, key);
        }

        state.acknowledgedMobilitySituation = null;
        var members = operationalRoots
            .Select(ships => ((IShipGroupMember)ships[0]).GetRootParent())
            .Where(member => member != null)
            .ToList();
        if (!GameState.AreOperationalRootGroupsDisengaged(members))
            state.firstDisengaged = false;
        else if (!state.firstDisengaged)
            return (BattleEndCause.Disengagement, null);
        return default;
    }

    List<List<ShipLog>> GetOperationalRootGroups()
    {
        var roots = RootGroups;
        if (roots.Count == 0)
        {
            return GameState.shipLogs
                .Where(IsOperationalShip)
                .GroupBy(ship => ((IShipGroupMember)ship).GetRootParent()?.objectId ?? ship.objectId)
                .Select(group => group.ToList())
                .ToList();
        }

        return roots
            .Select(root => root.Walk<ShipLog>().Where(IsOperationalShip).ToList())
            .Where(ships => ships.Count > 0)
            .ToList();
    }

    static bool IsOperationalShip(ShipLog ship) => ship?.CountsAsOperationalFleetMember() == true;

    public void ResolveEndDecision(bool conclude)
    {
        if (!AwaitingEndDecision) return;
        var (cause, mobilitySituation) = pendingEnd;
        pendingEnd = default;
        if (conclude)
        {
            EndBattle(cause, cause == BattleEndCause.Disengagement
                ? "The opposing fleets have disengaged."
                : "Fewer than two operational fleets remain.");
            NotifyChanged();
            return;
        }

        if (cause == BattleEndCause.Disengagement)
            GameState.scenarioState.firstDisengaged = true;
        else
            GameState.scenarioState.acknowledgedMobilitySituation = mobilitySituation;
        if (UsesFleetTurns) NotifyChanged();
        else SetSimulationSpeed(LastNonPausedSpeed ?? SimulationSpeed.Realtime);
    }

    static bool IsArmed(ShipClass design) =>
        design.batteryRecords.Any(b => b.mountLocationRecords.Any(m => m.barrels > 0))
        || design.rapidFireBatteryRecords.Any(b => b.barrelsLevelPort.FirstOrDefault() > 0 || b.barrelsLevelStarboard.FirstOrDefault() > 0)
        || design.torpedoSector.mountLocationRecords.Any(m => m.barrels > 0);

    void ResolveImmobileShips()
    {
        var deployed = GameState.shipLogs.Where(s => s.mapState == MapState.Deployed && !s.IsLandBattery())
            .Select(s => (ship: s, fleet: ((IShipGroupMember)s).GetRootParent()?.objectId, mobility: s.GetBattleMobility()))
            .Where(s => s.fleet != null).ToList();
        var armed = deployed.Where(s => s.mobility == BattleMobility.Mobile && IsArmed(s.ship.shipClass)).ToList();
        foreach (var target in deployed.Where(s => s.mobility == BattleMobility.Immobile))
        {
            var nearby = armed.Select(a => (a.ship, a.fleet, yards: MeasureStats.Approximation.HaversineDistanceYards(target.ship.position, a.ship.position)))
                .Where(a => a.yards <= 36_000).ToList();
            if (nearby.Count == 0 || nearby.Any(a => a.fleet == target.fleet)) continue;
            var enemy = nearby.OrderBy(a => a.yards).First();
            target.ship.mapState = MapState.Destroyed;
            immobileShipLosses.Add((target.ship, enemy.ship, enemy.yards));
        }
    }

    void EndBattle(BattleEndCause cause, string reason)
    {
        Speed = SimulationSpeed.Paused;
        EndCause = cause;
        EndReason = reason;
        pendingEnd = default;
        if (GameState.scenarioState.resolveImmobileShips) ResolveImmobileShips();
        Victory = VictoryStatus.Generate(GameState);
        Phase = BattlePhase.Ended;
        CompleteFleetTurn();
    }

    void NotifyChanged() => Changed?.Invoke();

    void AttachGameState(NavalGameState gameState)
    {
        ClearFleetSeats();
        ResetCommandTurn();
        accumulatedSimulationSeconds = 0;
        hasStepInterval = false;
        timedSecondsRemaining = 0;
        if (GameState != null)
        {
            GameState.GunneryShotResolved -= OnGunneryShotResolved;
            GameState.ShipBlast -= OnShipBlast;
            GameState.TorpedoLaunched -= OnTorpedoLaunched;
        }

        pendingEnd = default;
        immobileShipLosses.Clear();
        pendingGunneryShots.Clear(); pendingTorpedoLaunches.Clear();
        EndCause = BattleEndCause.None;
        EndReason = null;
        Victory = null;
        GameState = gameState;
        if (GameState != null)
        {
            GameState.GunneryShotResolved += OnGunneryShotResolved;
            GameState.ShipBlast += OnShipBlast;
            GameState.TorpedoLaunched += OnTorpedoLaunched;
        }
    }

    void OnTorpedoLaunched(TorpedoLaunchedEvent launched)
    {
        if (!HasPlayerFog || CanDisplay(EntityManager.Instance.Get<ShipLog>(launched.ShooterId))) pendingTorpedoLaunches.Add(launched);
    }

    void OnShipBlast(ShipBlastEvent blast)
    {
        if (!HasPlayerFog || CanDisplay(EntityManager.Instance.Get<ShipLog>(blast.TargetId)))
            ShipBlast?.Invoke(blast);
    }

    void OnGunneryShotResolved(GunneryShotResolvedEvent resolvedEvent)
    {
        if (resolvedEvent != null && CanPresentShot(resolvedEvent))
            pendingGunneryShots.Add(resolvedEvent);
        else if (resolvedEvent?.Outcome != null && resolvedEvent.Outcome.Explosion != Catastrophe.None)
            OnShipBlast(new ShipBlastEvent(resolvedEvent.ResolutionTime, resolvedEvent.TargetId, resolvedEvent.Outcome));
    }

    void PublishPendingGunneryShots(SimulationSpeed advanceSpeed)
    {
        if (pendingGunneryShots.Count == 0)
            return;

        var batch = pendingGunneryShots.ToArray();
        pendingGunneryShots.Clear();
        GunneryShotsResolved?.Invoke(batch, advanceSpeed);
    }

    async Task<bool> LoadScenarioCoreAsync(
        string scenarioId,
        Func<Task<ScenarioXmlBundle>> loadBundle,
        bool returnToScenarioSelectionOnFailure,
        CancellationToken cancellationToken)
    {
        Phase = BattlePhase.Loading;
        ErrorMessage = null;
        ErrorDetails = null;
        NotifyChanged();

        try
        {
            var bundle = await loadBundle();
            cancellationToken.ThrowIfCancellationRequested();
            CurrentScenarioId = scenarioId;
            ScenarioTitle = GetScenarioTitle(scenarioId);
            LoadFromXml(bundle.ScenarioXml, bundle.LeadersXml, bundle.ShipClassesXml, bundle.NamedShipsXml);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            Phase = returnToScenarioSelectionOnFailure
                ? BattlePhase.ScenarioSelection
                : BattlePhase.Faulted;
            ErrorMessage = ex.Message;
            ErrorDetails = BuildErrorDetails(ex, "Load naval combat scenario", scenarioId);
            NotifyChanged();
            return false;
        }
    }

    string BuildErrorDetails(Exception exception, string operation, string scenarioId)
    {
        var lines = new List<string>
        {
            "NAVAL COMBAT ERROR REPORT",
            $"Timestamp (UTC): {DateTimeOffset.UtcNow:O}",
            $"Operation: {operation}",
            $"Scenario: {scenarioId ?? CurrentScenarioId ?? "(unknown)"}",
            $"Phase: {Phase}",
            $"Participation mode: {ParticipationMode}",
            $"Player root group: {PlayerRootGroupId ?? "(none)"}",
            $"Player command: {PlayerCommandObjectId ?? "(none)"}",
            $"Simulation speed: {Speed}",
            $"Runtime: {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription}",
            $"Operating system: {System.Runtime.InteropServices.RuntimeInformation.OSDescription}",
            $"Process architecture: {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}",
            "",
            "EXCEPTION",
            exception.ToString()
        };
        return string.Join(Environment.NewLine, lines);
    }

    static string GetScenarioTitle(string scenarioId)
    {
        var fileName = Path.GetFileName(scenarioId);
        const string suffix = ".scen.xml";
        return fileName.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            ? fileName[..^suffix.Length]
            : Path.GetFileNameWithoutExtension(fileName);
    }
}
