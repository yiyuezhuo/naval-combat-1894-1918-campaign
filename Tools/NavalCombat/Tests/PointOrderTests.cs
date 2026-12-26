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
