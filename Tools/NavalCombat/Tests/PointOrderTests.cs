using GeographicLib;
using NavalCombat.Application;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class PointOrderTests
{
    static (BattleSession session, ShipLog lead, ShipLog second, ShipLog third) Setup()
    {
        var session = ScenarioFixture.LoadSession("WWH - Battle of Coronel.scen.xml");
        var ships = session.GameState.shipLogsOnMap.ToDictionary(s => s.namedShip.name.english);
        var lead = ships["Good Hope"];
        session.StartBattle(session.RootGroups.Single(g => g.Walk<ShipLog>().Contains(lead)).objectId);
        return (session, lead, ships["Monmouth"], ships["Glasgow"]);
    }

    static LatLon Point(ShipLog ship, double relativeBearing, double yards)
    {
        Geodesic.WGS84.Direct(ship.position.LatDeg, ship.position.LonDeg, ship.headingDeg + relativeBearing,
            yards * .9144, out var lat, out var lon);
        return new(lat, lon);
    }

    [Fact]
    public void WaypointsTakeTheHelmAndAreFollowedInOrder()
    {
        var (session, lead, ship, _) = Setup();
        session.SetFollowTarget(ship.objectId, lead.objectId);
        var first = Point(ship, 45, 3000);
        var second = Point(ship, 90, 5000);
        var speed = ship.desiredSpeedKnots;
        session.AppendWaypoint(ship.objectId, first);
        Assert.Equal(ControlMode.Independent, ship.controlMode);
        Assert.Null(ship.followedTargetObjectId);
        Assert.False(ship.UsesAutomaticManeuver());
        Assert.Equal(speed, ship.desiredSpeedKnots);
        Assert.Equal(MeasureUtils.MeasurePoint(ship.position, first).BearingDeg, ship.desiredHeadingDeg, 5);
        var heading = ship.desiredHeadingDeg;
        session.AppendWaypoint(ship.objectId, second);
        session.AppendWaypoint(ship.objectId, second.Clone());
        Assert.Equal(heading, ship.desiredHeadingDeg);
        Assert.Equal(2, ship.manualRoute.Count);
        Assert.NotSame(first, ship.manualRoute[0]);
        session.SetDesiredSpeed(ship.objectId, 8);
        ship.StepProcessControl(1);
        Assert.Equal(2, ship.manualRoute.Count);
        ship.position = first.Clone();
        ship.StepProcessControl(1);
        Assert.Equal(second.LatDeg, Assert.Single(ship.manualRoute).LatDeg);
        Assert.InRange(MeasureUtils.GetPositiveAngleDifference(ship.desiredHeadingDeg,
            MeasureUtils.MeasurePoint(first, second).BearingDeg), 0, 1);
        ship.position = second.Clone();
        ship.StepProcessControl(1);
        Assert.Empty(ship.manualRoute);
    }

    [Theory]
    [InlineData("WWH - Battle of Coronel.scen.xml", "Good Hope", 15, 0)]
    [InlineData("WWH - Battle of Coronel.scen.xml", "Good Hope", 15, 4000)]
    [InlineData("RJH - Torpedo Attack, Port Arthur.scen.xml", "Usugumo", 26, 4000)]
    public void AShipSailsTheOutboundLegBeforeTurningOrReturning(string scenario, string name, double speed, double eastYards)
    {
        var session = ScenarioFixture.LoadSession(scenario);
        var ship = session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == name);
        session.StartBattle(session.GetSideId(ship));
        ship.headingDeg = 0;
        ship.speedKnots = ship.desiredSpeedKnots = speed;
        ship.position = new LatLon(-36, -76);
        var outbound = Point(ship, 0, 4000);
        var destination = eastYards == 0 ? ship.position.Clone() : Point(ship, 45, eastYards * Math.Sqrt(2));
        session.AppendWaypoint(ship.objectId, outbound);
        session.AppendWaypoint(ship.objectId, destination);
        ship.StepProcessControl(1);
        Assert.Equal(2, ship.manualRoute.Count);
        double closest = double.MaxValue, totalTurn = 0;
        for (int i = 0; i < 1800 && ship.HasManualRoute(); i++)
        {
            var heading = ship.headingDeg;
            ship.StepProcessTurn(1);
            totalTurn += MeasureUtils.GetPositiveAngleDifference(heading, ship.headingDeg);
            ship.StepProcessControl(1);
            ship.StepProcessSpeed(1);
            ship.StepTryMoveToNewPosition(1);
            closest = Math.Min(closest, MeasureUtils.ApproximateDistanceYards(ship.position, outbound));
        }
        Assert.True(closest < 165, $"Closest approach to outbound waypoint: {closest:0} yd");
        Assert.True(totalTurn < 270, $"Ship circled back, turning {totalTurn:0} degrees");
        Assert.Empty(ship.manualRoute);
        Assert.InRange(MeasureUtils.ApproximateDistanceYards(ship.position, destination), 0, 65);
    }

    [Fact]
    public void WaypointsReplaceAiPursuitAndYieldToDirectCourseOrders()
    {
        var (session, ship, _, _) = Setup();
        var enemy = session.GameState.shipLogsOnMap.First(s => !session.IsPlayerSideMember(s));
        ship.ReplaceRouteFromPath(new[] { enemy.position });
        ship.SetAutomaticOperationalRouteState(enemy, enemy.position);
        var point = Point(ship, 70, 2000);
        session.AppendWaypoint(ship.objectId, point);
        Assert.Null(ship.automaticOperationalRouteTargetObjectId);
        Assert.Equal(point.LonDeg, Assert.Single(ship.manualRoute).LonDeg);
        session.SetDesiredHeading(ship.objectId, 135);
        Assert.Empty(ship.manualRoute);
        session.AppendWaypoint(ship.objectId, point);
        session.IssueIndependentCourseOrder(ship.objectId, point.LatDeg, point.LonDeg);
        Assert.Empty(ship.manualRoute);
    }

    [Fact]
    public void InvalidWaypointsAndUnauthorizedOrdersLeaveTheHelmAlone()
    {
        var (session, lead, ship, _) = Setup();
        var point = Point(ship, 40, 2500);
        session.SetFollowTarget(ship.objectId, lead.objectId);
        Assert.Throws<ArgumentException>(() => session.AppendWaypoint(ship.objectId, new LatLon(91, 0)));
        Assert.Throws<ArgumentException>(() => session.AppendWaypoint(ship.objectId, new LatLon(0, double.NaN)));
        Assert.Equal(lead.objectId, ship.followedTargetObjectId);
        var enemy = session.GameState.shipLogsOnMap.First(s => !session.IsPlayerSideMember(s));
        Assert.Throws<InvalidOperationException>(() => session.AppendWaypoint(enemy.objectId, point));
        session.StartObserverBattle();
        Assert.Throws<InvalidOperationException>(() => session.AppendWaypoint(ship.objectId, point));
        Assert.Empty(ship.manualRoute);
    }

    [Fact]
    public void ManualTorpedoUsesTheSelectedSettingAndLeadWithoutChangingAutomaticOrders()
    {
        var (session, ship, _, _) = Setup();
        var game = session.GameState;
        var target = game.shipLogsOnMap.First(t => !session.IsPlayerSideMember(t));
        var oldTarget = game.shipLogsOnMap.Last(t => !session.IsPlayerSideMember(t));
        var sector = ship.torpedoSectorStatus;
        var mount = sector.mountStatus[1];
        mount.SetFiringTarget(oldTarget);
        session.SetAttackConstraint(ship.objectId, oldTarget.objectId);
        target.position = Point(ship, 90, 1880);
        target.speedKnots = 3;
        target.headingDeg = ship.headingDeg;
        var limit = ship.doctrine.maximumFiringDistanceYardsForTorpedo;
        limit.isInherited = false;
        limit.value = new() { isSpecified = true, value = 500 };
        var before = sector.GetAmmunitionMagazinePlusLoaded();
        using var context = TorpedoAttackContext.Begin();
        var evaluation = TorpedoFireEvaluation.EvaluateManual(ship, target, mount, context)
            .Single(e => e.SpeedKnots == 28 && e.RangeYards == 2000);
        Assert.Equal(TorpedoFireBlock.Doctrine | TorpedoFireBlock.Score, evaluation.Blocks);
        Assert.False(evaluation.CanFire);
        Assert.True(evaluation.CanFireManually);
        Assert.True(Math.Abs(evaluation.Azimuth - 260) > 4);
        var events = new List<TorpedoLaunchedEvent>();
        game.TorpedoLaunched += events.Add;
        session.LaunchTorpedoAtTarget(ship.objectId, target.objectId, mount.objectId, 28, 2000);
        var shot = Assert.Single(game.launchedTorpedos);
        Assert.Equal(shot.objectId, Assert.Single(events).TorpedoId);
        Assert.Same(target, shot.GetDesiredTarget());
        Assert.Equal(oldTarget.objectId, mount.firingTargetObjectId);
        Assert.Equal(oldTarget.objectId, ship.shipLevelFiringTargetObjectId);
        Assert.Equal(28, shot.speedKnots);
        Assert.Equal(2000, shot.maxRangeYards);
        Assert.InRange(shot.headingDeg, evaluation.Azimuth - 1, evaluation.Azimuth + 1);
        Assert.Equal(0, mount.currentLoad);
        Assert.Equal(before - 1, sector.GetAmmunitionMagazinePlusLoaded());
        Assert.Equal(1, sector.salvoShots);
        Assert.Equal(TorpedoFirePolicy.ReassessmentSeconds, sector.salvoReassessmentSeconds);
    }

    [Fact]
    public void ManualTorpedoCanSpendReservesButSharesSalvoWithBearingOnlyAndAutomaticFire()
    {
        var (session, ship, _, _) = Setup();
        var target = session.GameState.shipLogsOnMap.First(t => !session.IsPlayerSideMember(t));
        var sector = ship.torpedoSectorStatus;
        var mount = sector.mountStatus[1];
        sector.ammunition = 0;
        mount.currentLoad = mount.barrels = 2;
        target.position = Point(ship, 90, 1600);
        target.speedKnots = 0;
        session.LaunchBearingOnlyTorpedo(ship.objectId, Point(ship, -90, 900), 0, 0);
        using var context = TorpedoAttackContext.Begin();
        var evaluation = TorpedoFireEvaluation.EvaluateManual(ship, target, mount, context).Single(e => e.SpeedKnots == 28);
        Assert.True(evaluation.Blocks.HasFlag(TorpedoFireBlock.Reserve));
        Assert.True(evaluation.CanFireManually);
        void Fire() => session.LaunchTorpedoAtTarget(ship.objectId, target.objectId, mount.objectId, 28, 2000);
        Fire();
        Assert.Equal(2, sector.salvoShots);
        Assert.Equal(1, mount.currentLoad);
        Assert.Throws<InvalidOperationException>(Fire);
        Assert.Throws<InvalidOperationException>(() => session.LaunchBearingOnlyTorpedo(ship.objectId, target.position, 1, 1));
        target.position = Point(ship, 90, 150);
        mount.SetFiringTarget(target);
        sector.Step(1);
        Assert.Equal(2, session.GameState.launchedTorpedos.Count);
        Assert.Equal(1, mount.currentLoad);
    }

    [Fact]
    public void TargetedLaunchRevalidatesOrdersAndNeverSubstitutesAnotherMountOrSetting()
    {
        var (session, ship, friend, _) = Setup();
        var game = session.GameState;
        var target = game.shipLogsOnMap.First(t => !session.IsPlayerSideMember(t));
        var mount = ship.torpedoSectorStatus.mountStatus[1];
        target.position = Point(ship, 90, 1500);
        target.speedKnots = 0;
        void Reject(ShipLog aim, string id, double speed = 28, double range = 2000) =>
            Assert.Throws<InvalidOperationException>(() => session.LaunchTorpedoAtTarget(ship.objectId, aim.objectId, id, speed, range));
        Reject(friend, mount.objectId);
        Reject(target, friend.torpedoSectorStatus.mountStatus[0].objectId);
        Reject(target, ship.torpedoSectorStatus.mountStatus[0].objectId);
        Reject(target, mount.objectId, 34, 1000);
        Reject(target, mount.objectId, 28, 5000);
        mount.status = MountStatus.Disabled;
        Reject(target, mount.objectId);
        mount.status = MountStatus.Operational;
        mount.currentLoad = 0;
        Reject(target, mount.objectId);
        mount.currentLoad = 1;
        target.position = Point(ship, 90, 3000);
        Reject(target, mount.objectId);
        target.position = Point(ship, 90, 500);
        target.headingDeg = 260;
        target.speedKnots = 40;
        Reject(target, mount.objectId);
        target.speedKnots = 0;
        target.mapState = MapState.Destroyed;
        Reject(target, mount.objectId);
        target.mapState = MapState.Deployed;
        session.StartObserverBattle();
        Reject(target, mount.objectId);
        Assert.Empty(game.launchedTorpedos);
        Assert.Equal(0, ship.torpedoSectorStatus.salvoShots);
        Assert.Equal(1, mount.currentLoad);
    }

    [Fact]
    public void AdvancedOrdersApplyToTheClickedShipAndRejectInvalidChangesAtomically()
    {
        var (session, lead, second, ship) = Setup();
        session.SetFollowTarget(ship.objectId, lead.objectId, 875);
        Assert.Equal(875, ship.followDistanceYards);
        Assert.Equal(lead.objectId, ship.followedTargetObjectId);
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            session.SetRelativeTarget(ship.objectId, second.objectId, (270, double.NaN, true)));
        Assert.Equal(ControlMode.FollowTarget, ship.controlMode);
        Assert.Equal(lead.objectId, ship.followedTargetObjectId);
        session.SetRelativeTarget(ship.objectId, second.objectId, (485, -45, true));
        Assert.Equal(second.objectId, ship.relativeTargetObjectId);
        Assert.Null(ship.followedTargetObjectId);
        Assert.Equal(485, ship.relativeToTargetDistanceYards);
        Assert.Equal(315, ship.relativeToTargetAzimuth);
        Assert.True(ship.relativeToAbsolute);
        Assert.Throws<ArgumentOutOfRangeException>(() => session.SetFollowTarget(ship.objectId, lead.objectId, 0));
        Assert.Equal(ControlMode.RelativeToTarget, ship.controlMode);
        Assert.Equal(second.objectId, ship.relativeTargetObjectId);
        Assert.Equal(875, ship.followDistanceYards);
        Assert.Throws<InvalidOperationException>(() => session.SetFollowTarget(lead.objectId, ship.objectId, 450));
    }

    [Fact]
    public void ShortDoctrineRangeStopsAutomaticFireButAllowsBothManualOrders()
    {
        var (session, ship, _, _) = Setup();
        var game = session.GameState;
        var target = game.shipLogsOnMap.First(t => !session.IsPlayerSideMember(t));
        target.position = Point(ship, 90, 500);
        target.speedKnots = 0;
        var mounts = ship.torpedoSectorStatus.mountStatus;
        var limit = ship.doctrine.maximumFiringDistanceYardsForTorpedo;
        limit.isInherited = false;
        limit.value = new() { isSpecified = true, value = 1 };

        mounts[1].SetFiringTarget(target);
        using (var context = TorpedoAttackContext.Begin())
        {
            var automatic = TorpedoFireEvaluation.Evaluate(ship, target, mounts[1], context);
            Assert.Contains(automatic, e => e.Blocks == TorpedoFireBlock.Doctrine);
            mounts[1].Step(0);
            Assert.Empty(game.launchedTorpedos);
        }

        var tubes = BearingOnlySolution.Evaluate(ship, target.position).Tubes;
        Assert.True(tubes[0].CanFire);
        Assert.Equal(TorpedoFireBlock.Arc, tubes[1].Blocks);
        Assert.All(BearingOnlySolution.Evaluate(ship, Point(ship, 90, 5000)).Tubes, tube =>
        {
            Assert.True(tube.Blocks.HasFlag(TorpedoFireBlock.Range));
            Assert.False(tube.Blocks.HasFlag(TorpedoFireBlock.Doctrine));
        });
        session.LaunchBearingOnlyTorpedo(ship.objectId, target.position, 1, 0);
        target.position = Point(ship, -90, 500);
        session.LaunchTorpedoAtTarget(ship.objectId, target.objectId, mounts[0].objectId, 34, 1000);
        Assert.Collection(game.launchedTorpedos, shot => Assert.Null(shot.GetDesiredTarget()),
            shot => Assert.Same(target, shot.GetDesiredTarget()));
        Assert.Equal(2, ship.torpedoSectorStatus.salvoShots);
    }

    [Fact]
    public void BearingOnlyLaunchUsesFastestReachableSettingWithoutAssigningATarget()
    {
        var (session, ship, _, _) = Setup();
        var point = Point(ship, 90, 1500);
        var status = ship.torpedoSectorStatus;
        var count = status.GetAmmunitionMagazinePlusLoaded();
        var solution = BearingOnlySolution.Evaluate(ship, point);
        Assert.Equal(1500, solution.DistanceYards, 1);
        Assert.Equal(260, solution.BearingDeg, 3);
        Assert.Equal(2, solution.Tubes.Count);
        Assert.True(solution.Tubes[0].CanFire);
        Assert.Equal(1, solution.Tubes[0].MountIndex);
        Assert.True(solution.Tubes[1].Blocks.HasFlag(TorpedoFireBlock.Arc));
        Assert.Equal(count, status.GetAmmunitionMagazinePlusLoaded());
        var events = new List<TorpedoLaunchedEvent>();
        session.GameState.TorpedoLaunched += events.Add;
        session.LaunchBearingOnlyTorpedo(ship.objectId, point, 1, 0);
        var shot = Assert.Single(session.GameState.launchedTorpedos);
        Assert.Equal(shot.objectId, Assert.Single(events).TorpedoId);
        Assert.Null(shot.GetDesiredTarget());
        Assert.Equal(ship.objectId, shot.shooterId);
        Assert.Equal(28, shot.speedKnots);
        Assert.Equal(2000, shot.maxRangeYards);
        Assert.InRange(shot.headingDeg, 259, 261);
        Assert.Equal(1, status.salvoShots);
        Assert.Equal(1, ship.firingTorpedos);
        Assert.Equal(0, status.mountStatus[1].currentLoad);
        Assert.Throws<InvalidOperationException>(() => session.LaunchBearingOnlyTorpedo(ship.objectId, point, 1, 0));
        Assert.Equal(count - 1, status.GetAmmunitionMagazinePlusLoaded());
        Assert.Single(events);
    }

    [Fact]
    public void AllTubesHaveAStatusAndLaunchRechecksEligibility()
    {
        var (session, ship, _, _) = Setup();
        var sector = ship.torpedoSectorStatus;
        var point = Point(ship, 90, 1500);
        var starboard = sector.mountStatus[1];
        starboard.barrels = 3;
        starboard.currentLoad = 2;
        var tubes = BearingOnlySolution.Evaluate(ship, point).Tubes;
        Assert.Equal(4, tubes.Count);
        Assert.Equal(new[] { true, true, false, false }, tubes.Select(t => t.CanFire));
        Assert.True(tubes.Last().Blocks.HasFlag(TorpedoFireBlock.Empty));
        var count = sector.GetAmmunitionMagazinePlusLoaded();
        void Reject() => Assert.Throws<InvalidOperationException>(() =>
            session.LaunchBearingOnlyTorpedo(ship.objectId, point, 1, 1));
        starboard.status = MountStatus.Disabled;
        Reject();
        starboard.status = MountStatus.Operational;
        sector.salvoShots = TorpedoFirePolicy.SalvoLimit;
        Reject();
        sector.ResetFiringPolicy();
        Assert.All(BearingOnlySolution.Evaluate(ship, Point(ship, 90, 5000)).Tubes,
            tube => Assert.True(tube.Blocks.HasFlag(TorpedoFireBlock.Range)));
        Assert.All(BearingOnlySolution.Evaluate(ship, ship.position).Tubes, tube => Assert.False(tube.CanFire));
        session.StartObserverBattle();
        Reject();
        Assert.Equal(count, sector.GetAmmunitionMagazinePlusLoaded());
        Assert.Empty(session.GameState.launchedTorpedos);
    }
}
