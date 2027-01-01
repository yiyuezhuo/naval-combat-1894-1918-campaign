using CoreUtils;
using NavalCombatCore;

namespace NavalCombat.Application;

// Player-scoped values only. No live ship, weapon, group or event objects cross this boundary.
public interface IBattleCommands
{
    BattleSituation GetSituation();
    FormationStation[] GetFormation(string rootId = null);
    ShipDetail GetShipDetail(string shipId);
    GunSolution[] GetFireControl(string shipId);
    FleetFireStatus[] GetFleetFireStatus();
    TurnReport GetTurnEvents();
    ContactEstimate[] GetContactMemory();
    CommandReview GetCommandReview();
    FormationResult ValidateFormation(DateTime at, FormationOrder order);
    FormationResult SubmitFormation(DateTime at, FormationOrder order);
    OrderResult[] ValidateOrders(DateTime at, IReadOnlyList<BattleOrder> orders);
    OrderResult[] SubmitOrders(DateTime at, IReadOnlyList<BattleOrder> orders);
    void EndTurn(DateTime at);
}

public sealed record BattleSituation(DateTime Time, DateTime? EndTime, string Phase, bool Paused,
    string PendingDecision, string SideId, string CommandId, bool Fog, string Visibility,
    int SeaState, double PlanningIntervalSeconds, FriendlyShip[] Friendly, Contact[] Contacts)
{
    public FleetController? Controller { get; init; }
    public bool OrdersOpen { get; init; }
    public bool Ready { get; init; }
    public bool Resolving { get; init; }
}
public sealed record Track(string Id, string Name, string Type, double Latitude, double Longitude,
    double Heading, double Knots);
public sealed record FriendlyShip(Track Track, bool UnderCommand, bool Leader, string State,
    double DamagePercent, double MaxKnots, double GunRangeYd, double OrderedHeading, double OrderedKnots,
    string RootId, string FireDoctrine, string ConstraintId);
public sealed record Contact(Track Track, string DamageBand, DateTime? SeenSince, double[] GunCalibersInches);
public sealed record FormationStation(string ShipId, string RootId, string Mode, string ReferenceId,
    double? OrderedYards, double? OrderedBearing, bool Absolute, double? ActualYards, double? ActualBearing,
    string TorpedoOrder, string TorpedoMode);
public sealed record BatteryDetail(int Index, double CaliberInches, double RangeYd, int Rounds,
    int Mounts, int Operable, int WorkingDirectors);
public sealed record FleetFireStatus(string ShipId, string[] Sightings, BatteryReadiness[] Batteries);
public sealed record BatteryReadiness(double Caliber, int Rounds, int Mounts, string[] Targets);
public sealed record Sighting(string Id, double Yards, double RelativeBearing);
public sealed record ShipDetail(FriendlyShip Ship, double DamageControl, int Torpedoes, int LoadedTorpedoes,
    int RapidFireAmmo, BatteryDetail[] Batteries, Sighting[] Sightings);
public sealed record GunSolution(int Battery, int Mount, bool Operational, string TargetId,
    double? Yards, double? RelativeBearing, bool InArc, bool CanFire, string BlockedReason,
    int BatteriesOnTarget, double ConcentrationModifier, double FireControl, double HitProbability);

public sealed partial class BattleSession
{
    void RequirePlayerView()
    {
        if (GameState == null || PlayerRootGroupId == null || IsObserverMode ||
            Phase is not (BattlePhase.Running or BattlePhase.Ended))
            throw new InvalidOperationException("A player battle is required.");
    }

    ShipLog Friendly(string id)
    {
        RequirePlayerView();
        return GameState.shipLogsOnMap.FirstOrDefault(x => x.objectId == id && IsPlayerSideMember(x))
            ?? throw new InvalidOperationException("No deployed friendly ship with that ID.");
    }

    static Track TrackOf(ShipLog x) => new(x.objectId, DisplayNames.Ship(x), x.shipClass.GetAcronym(),
        x.position.LatDeg, x.position.LonDeg, Math.Round(x.headingDeg, 2), Math.Round(x.speedKnots, 2));

    FriendlyShip DescribeFriendly(ShipLog x)
    {
        var target = x.GetShipLevelFiringTarget();
        return new(TrackOf(x), IsPlayerShip(x), x.IsManeuverLeader(), x.operationalState.ToString(),
            Math.Round(x.damagePoint / Math.Max(1d, x.shipClass.damagePoint) * 100, 3), x.GetMaxSpeedKnots(),
            x.batteryStatus.Select(b => (double)b.GetBatteryRecord().rangeYards).DefaultIfEmpty().Max(),
            x.desiredHeadingDeg, x.desiredSpeedKnots, x.GetControlRoot().objectId, x.doctrine.GetFireAutomaticType().ToString(),
            target != null && CanDisplay(target) ? target.objectId : null);
    }

    IEnumerable<ShipLog> Contacts() => GameState.shipLogsOnMap.Where(x => !IsPlayerSideMember(x) && CanDisplay(x));

    public BattleSituation GetSituation()
    {
        RequirePlayerView();
        var t = GameState.scenarioState;
        ports.TryGetValue(PlayerRootGroupId, out var seat);
        return new(t.dateTime, t.hasEndDateTime ? t.endDateTime : null, Phase.ToString(), Speed == SimulationSpeed.Paused,
            PendingEndCause.ToString(), PlayerRootGroupId, PlayerCommandObjectId, HasPlayerFog,
            t.visibility.ToString(), t.seaStateBeaufort, t.weaponSimulationAssignmentClock.intervalSeconds,
            GameState.shipLogsOnMap.Where(IsPlayerSideMember).Select(DescribeFriendly).ToArray(),
            Contacts().Select(x => new Contact(TrackOf(x), ShipTypeLossItem.ClassifyDamage(x).ToString(),
                HasPlayerFog ? GameState.ContactSince(PlayerRootGroupId, x) : null,
                x.shipClass.batteryRecords.Select(b => (double)b.shellSizeInch).Distinct().ToArray())).ToArray())
        {
            Controller = seat?.Controller,
            OrdersOpen = Phase == BattlePhase.Running && Speed == SimulationSpeed.Paused && !AwaitingEndDecision &&
                (!UsesFleetTurns || HumanCanPlan),
            Ready = seat?.Ready ?? false,
            Resolving = ResolvingTurn
        };
    }

    public FormationStation[] GetFormation(string rootId = null)
    {
        RequirePlayerView();
        var root = rootId == null ? null : Friendly(rootId).GetControlRoot();
        return GameState.shipLogsOnMap.Where(x => IsPlayerSideMember(x) && (root == null || x.GetControlRoot() == root))
            .Select(x =>
            {
                var mode = x.GetEffectiveControlMode();
                var leader = mode == ControlMode.ScreenTarget ? x.screenTarget : x.GetControlPredecessorOnMap();
                var relative = mode == ControlMode.RelativeToTarget;
                var absolute = relative && x.relativeToAbsolute;
                double? distance = null, bearing = null;
                if (leader != null)
                {
                    var m = MeasureStats.Measure(leader, x);
                    distance = Math.Round(m.distanceYards);
                    bearing = Math.Round(MeasureUtils.NormalizeAngle(m.observerToTargetBearingRelativeToBowDeg
                        + (absolute ? leader.headingDeg : 0)), 2);
                }
                return new FormationStation(x.objectId, x.GetControlRoot().objectId, mode.ToString(), leader?.objectId,
                    relative ? x.relativeToTargetDistanceYards : mode == ControlMode.FollowTarget ? x.followDistanceYards : null,
                    relative ? x.relativeToTargetAzimuth : null, absolute, distance, bearing,
                    x.TorpedoPlan?.order.ToString(), x.TorpedoPlan?.mode.ToString());
            }).ToArray();
    }

    public ShipDetail GetShipDetail(string shipId)
    {
        var x = Friendly(shipId);
        return new(DescribeFriendly(x), x.EffectiveDamageControlRating,
            x.torpedoSectorStatus.GetAmmunitionMagazinePlusLoaded(), x.torpedoSectorStatus.mountStatus.Sum(m => m.currentLoad),
            x.rapidFiringStatus.Sum(b => b.ammunition),
            x.batteryStatus.Select((b, i) => new BatteryDetail(i, b.GetBatteryRecord().shellSizeInch, b.GetBatteryRecord().rangeYards,
                b.ammunition.GetTotalValue(), b.mountStatus.Count, b.mountStatus.Count(m => m.IsOperational()),
                b.fireControlSystemStatusRecords.Count(d => d.IsOperational()))).ToArray(),
            Contacts().Where(y => GameState.CanSee(x, y)).Select(y =>
            {
                var m = MeasureStats.Measure(x, y);
                return new Sighting(y.objectId, Math.Round(m.distanceYards), Math.Round(m.observerToTargetBearingRelativeToBowDeg, 2));
            }).OrderBy(y => y.Yards).ToArray());
    }

    // A single fleet pass avoids calculating thousands of geodesics and per-mount hit probabilities.
    public FleetFireStatus[] GetFleetFireStatus()
    {
        RequirePlayerView();
        var contacts = Contacts().ToArray();
        return GameState.shipLogsOnMap.Where(IsPlayerSideMember).Select(x =>
            new FleetFireStatus(x.objectId, contacts.Where(y => GameState.CanSee(x, y)).Select(y => y.objectId).ToArray(),
                x.batteryStatus.Select(b => new BatteryReadiness(b.GetBatteryRecord().shellSizeInch,
                    b.ammunition.GetTotalValue(), b.mountStatus.Count(m => m.IsOperational()),
                    b.mountStatus.Select(m => m.GetFiringTarget()).Where(y => y != null && CanDisplay(y) && GameState.CanSee(x, y))
                        .Select(y => y.objectId).Distinct().ToArray())).ToArray())).ToArray();
    }

    public GunSolution[] GetFireControl(string shipId)
    {
        var x = Friendly(shipId);
        using var ctx = GunneryFireContext.Begin();
        return x.batteryStatus.SelectMany((b, i) => b.mountStatus.Select((m, j) =>
        {
            var target = m.GetFiringTarget();
            if (target == null || !CanDisplay(target) || !GameState.CanSee(x, target))
                return new GunSolution(i, j, m.IsOperational(), null, null, null, false, false, "NoTarget", 0, 0, 0, 0);
            var z = m.GetCurrentHitProbabilityBreakdown(ctx);
            var stats = MeasureStats.Measure(x, target);
            var bearing = stats.observerToTargetBearingRelativeToBowDeg;
            return new GunSolution(i, j, m.IsOperational(), target.objectId, Math.Round(stats.distanceYards),
                Math.Round(bearing, 2), m.MountRecord.IsInArc(bearing), z.canFire, z.blockedReason.ToString(),
                ctx.shipLogSupplementaryMap[target].batteriesFiredAtMe.Count, z.overConcentrationOffset,
                z.finalFireControlScore, z.finalHitProbability);
        })).ToArray();
    }
}
