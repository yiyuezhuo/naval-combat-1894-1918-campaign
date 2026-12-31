using System.Xml.Serialization;
using CoreUtils;
using GeographicLib;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class TorpedoBoatPlannerTests
{
    static (NavalGameState game, ShipLog boat, ShipLog target) Encounter(double yards = 4200, bool night = true)
    {
        var game = ScenarioFixture.LoadSession("RJH - The Battle of Tsushima.scen.xml").GameState;
        var boat = game.shipLogsOnMap.Single(s => s.namedShip.name.english == "Harusame");
        var target = game.shipLogsOnMap.Single(s => s.namedShip.name.english == "Kniaz Suvarov");
        foreach (var s in game.shipLogsOnMap.ToList())
            if (s != boat && s != target) s.mapState = MapState.NotDeployed;
        game.SetFogOfWar(false);
        if (night) game.scenarioState.dateTime = game.scenarioState.dateTime.AddHours(12);
        boat.controlMode = target.controlMode = ControlMode.Independent;
        boat.doctrine.maneuverAutomaticType = new() { value = AutomaticType.Automatic, isInherited = false };
        boat.doctrine.fireAutomaticType = new() { value = AutomaticType.Automatic, isInherited = false };
        target.doctrine.maneuverAutomaticType = new() { value = AutomaticType.Manual, isInherited = false };
        target.doctrine.fireAutomaticType = new() { value = AutomaticType.Manual, isInherited = false };
        boat.speedKnots = boat.desiredSpeedKnots = 27;
        boat.headingDeg = boat.desiredHeadingDeg = 90;
        target.speedKnots = target.desiredSpeedKnots = target.headingDeg = 0;
        Geodesic.WGS84.Direct(boat.position.LatDeg, boat.position.LonDeg, 90, yards * .9144, out var lat, out var lon);
        target.position = new(lat, lon);
        return (game, boat, target);
    }

    static void DisarmGuns(ShipLog ship)
    {
        foreach (var gun in ship.batteryStatus) gun.ammunition = new();
        foreach (var gun in ship.rapidFiringStatus) gun.ammunition = 0;
    }

    static void Place(ShipLog ship, ShipLog from, double bearing, double yards, double heading = 0, double speed = 0)
    {
        Geodesic.WGS84.Direct(from.position.LatDeg, from.position.LonDeg, bearing, yards * .9144, out var lat, out var lon);
        ship.mapState = MapState.Deployed;
        ship.controlMode = ControlMode.Independent;
        ship.position = new(lat, lon);
        ship.headingDeg = ship.desiredHeadingDeg = heading;
        ship.speedKnots = ship.desiredSpeedKnots = speed;
    }

    static (NavalGameState game, ShipLog boat, ShipLog support, ShipLog enemy, ShipLog raider) ScreenEncounter()
    {
        var (game, boat, enemy) = Encounter(11000, false);
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        var support = game.shipLogs.Single(s => s.namedShip.name.english == "Mikasa");
        var raider = game.shipLogs.First(s => s.shipClass?.type == ShipType.Destroyer &&
            ((IShipGroupMember)s).GetRootParent() == ((IShipGroupMember)enemy).GetRootParent());
        Place(support, boat, 270, 500);
        Place(raider, support, 270, 3700, 270, 15);
        return (game, boat, support, enemy, raider);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScreenAndRegroupUseDisengagedSideDespiteACloserRetiringRaider(bool regroup)
    {
        var (game, boat, _, enemy, raider) = ScreenEncounter();
        if (regroup)
            boat.torpedoManeuver = new() { mode = TorpedoManeuver.Regroup, retryAt = game.scenarioState.dateTime.AddMinutes(4) };
        new LowLevelCoursePlanner().Plan([boat], [raider, enemy], 360);
        Assert.Equal(regroup ? TorpedoManeuver.Regroup : TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        Assert.InRange(boat.torpedoManeuver.threatBearingDeg, 89, 91);
        Assert.InRange(boat.desiredHeadingDeg, 250, 290);
    }

    [Fact]
    public void ScreenUsesGroupBearingAndReversesWhenTheBattleLineChangesSides()
    {
        var (game, boat, support, enemy, _) = ScreenEncounter();
        var wing = game.shipLogs.First(s => s.shipClass?.type == ShipType.Battleship && s != enemy &&
            ((IShipGroupMember)s).GetRootParent() == ((IShipGroupMember)enemy).GetRootParent());
        var planner = new LowLevelCoursePlanner();
        Place(enemy, support, 45, 10000);
        Place(wing, support, 135, 10000);
        planner.Plan([boat], [enemy, wing], 360);
        Assert.InRange(boat.torpedoManeuver.threatBearingDeg, 89, 91);
        Assert.InRange(boat.desiredHeadingDeg, 250, 290);
        Place(enemy, support, 225, 10000);
        Place(wing, support, 315, 10000);
        planner.Plan([boat], [wing, enemy], 360);
        Assert.InRange(boat.torpedoManeuver.threatBearingDeg, 269, 271);
        Assert.InRange(boat.desiredHeadingDeg, 70, 110);
    }

    [Fact]
    public void ScreenInterceptsIncomingBoatButRegroupKeepsWithdrawing()
    {
        var (game, boat, support, enemy, raider) = ScreenEncounter();
        var passing = game.shipLogs.First(s => s.shipClass?.type == ShipType.Destroyer && s != raider &&
            ((IShipGroupMember)s).GetRootParent() == ((IShipGroupMember)enemy).GetRootParent());
        Place(passing, support, 270, 2900, 270, 15);
        Place(raider, support, 90, 4700, 270, 15);
        void Plan() => new LowLevelCoursePlanner().Plan([boat], [passing, enemy, raider], 360);
        Plan();
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        // The 1,800-yard keep-out cost can turn a head-on intercept oblique.
        Assert.InRange(boat.desiredHeadingDeg, 45, 135);
        boat.torpedoManeuver = new() { mode = TorpedoManeuver.Regroup, retryAt = game.scenarioState.dateTime.AddMinutes(4) };
        Plan();
        Assert.InRange(boat.desiredHeadingDeg, 250, 290);
    }

    [Fact]
    public void RegroupKeepsLastKnownDisengagedSideAfterContactIsLost()
    {
        var (game, boat, support, enemy, raider) = ScreenEncounter();
        Place(support, boat, 90, 500);
        new LowLevelCoursePlanner().Plan([boat], [enemy], 360);
        boat.torpedoManeuver.mode = TorpedoManeuver.BreakAway;
        boat.torpedoManeuver.retryAt = game.scenarioState.dateTime.AddMinutes(5);
        boat.desiredHeadingDeg = 90;
        raider.mapState = enemy.mapState = MapState.NotDeployed;
        game.scenarioState.weaponSimulationAssignmentClock.accumulateSecond = 119;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.Regroup, boat.torpedoManeuver.mode);
        Assert.InRange(boat.desiredHeadingDeg, 250, 290);
    }

    [Fact]
    public void ScreeningFormationUsesNearbyBattleLineInsteadOfForwardCruiser()
    {
        var (game, boat, support, enemy, _) = ScreenEncounter();
        var scout = game.shipLogs.First(s => s.shipClass?.type == ShipType.LightCruiser &&
            ((IShipGroupMember)s).GetRootParent() == ((IShipGroupMember)boat).GetRootParent());
        Place(support, boat, 270, 4500);
        Place(scout, boat, 90, 3500);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [enemy], 360);
        Assert.InRange(boat.desiredHeadingDeg, 250, 290);
        support.mapState = MapState.NotDeployed;
        planner.Plan([boat], [enemy], 360);
        Assert.InRange(boat.desiredHeadingDeg, 70, 110);
    }

    [Fact]
    public void DaylightExposureDiscouragesApproachToABattleLine()
    {
        var (game, boat, target) = Encounter(4400, false);
        var line = game.shipLogs.Where(s => s.shipClass?.type == ShipType.Battleship && s != target).Take(3).ToList();
        foreach (var escort in line)
        {
            escort.mapState = MapState.Deployed;
            escort.position = target.position.Clone();
            escort.speedKnots = escort.headingDeg = 0;
            escort.controlMode = ControlMode.Independent;
        }
        line.Add(target);
        new LowLevelCoursePlanner().Plan([boat], line, 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        Assert.True(boat.torpedoManeuver.expectedDamageFraction > 0);
        Assert.True(MeasureUtils.GetPositiveAngleDifference(90, boat.desiredHeadingDeg) >= 90);
    }

    [Fact]
    public void FinalTurnUsesCurrentSpeedAndRudderInsteadOfTheFormationMaximum()
    {
        var (game, boat, target) = Encounter(1850);
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        void Plan() => planner.Plan([boat], [target], 360);
        double Turn() => MeasureUtils.GetPositiveAngleDifference(boat.headingDeg, boat.desiredHeadingDeg);
        boat.shipClass.standardTurnDegPer2Min = 100;
        boat.speedKnots = 8;
        Plan();
        var state = boat.torpedoManeuver;
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        Assert.InRange(Turn(), 0, 1);
        Assert.Equal(game.scenarioState.dateTime.AddSeconds(10), state.nextTurnCheck);

        boat.speedKnots = 27;
        Plan();
        Assert.InRange(Turn(), 25, 100);
        // A tighter turning circle covers less ground before the tubes bear.
        boat.shipClass.standardTurnDegPer2Min = 240;
        Plan();
        Assert.InRange(Turn(), 0, 1);
    }

    [Fact]
    public void UnfiredRunGetsABoundedFinishAndRechecksBetweenGlobalHelmTicks()
    {
        var (game, boat, target) = Encounter(1800);
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        void Plan() => planner.Plan([boat], [target], 360);
        Plan();
        var state = boat.torpedoManeuver;
        var start = state.since;
        game.scenarioState.dateTime = start.AddMinutes(10);
        Plan();
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        Assert.Equal(start, state.since);
        game.scenarioState.dateTime = start.AddMinutes(13).AddSeconds(-2);
        Plan();
        Assert.Equal(start.AddMinutes(13), state.nextTurnCheck);
        game.scenarioState.dateTime = state.nextTurnCheck;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, state.mode);
        Assert.Empty(game.launchedTorpedos);
    }

    [Fact]
    public void DistantUnfiredRunStillExpiresAtTenMinutes()
    {
        var (game, boat, target) = Encounter(5000);
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        var state = boat.torpedoManeuver;
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        game.scenarioState.dateTime = state.since.AddMinutes(10);
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.BreakAway, state.mode);
    }

    [Fact]
    public void LateSalvoUsesItsOwnDeadlineEvenAcrossTheRunLimit()
    {
        var (game, boat, target) = Encounter(1800);
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        var state = boat.torpedoManeuver;
        game.scenarioState.dateTime = state.since.AddMinutes(10);
        state.salvoUntil = game.scenarioState.dateTime.AddSeconds(22);
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        game.scenarioState.dateTime = state.salvoUntil;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, state.mode);
    }

    [Fact]
    public void NightAttackAbortsWhenTubesEmptyAndCooldownSurvivesSerialization()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        void Plan() => new LowLevelCoursePlanner().Plan([boat], [target], 360);
        Plan();
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(target.objectId, boat.torpedoManeuver.targetId);
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(2);
        Plan();
        Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
        Assert.Null(boat.torpedoManeuver.targetId);
        var serializer = new XmlSerializer(typeof(TorpedoManeuverState));
        using var buffer = new StringWriter();
        serializer.Serialize(buffer, boat.torpedoManeuver);
        boat.torpedoManeuver = (TorpedoManeuverState)serializer.Deserialize(new StringReader(buffer.ToString()));
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 1;
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(4);
        Plan();
        Assert.Equal(TorpedoManeuver.Regroup, boat.torpedoManeuver.mode);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(4);
        Plan();
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
    }

    [Fact]
    public void FormationCanUseFollowersTubesWithoutChangingFormation()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        var follower = game.shipLogs.First(s => s != boat && s.shipClass?.type == ShipType.Destroyer);
        follower.mapState = MapState.Deployed;
        follower.controlMode = ControlMode.FollowTarget;
        follower.followedTargetObjectId = boat.objectId;
        follower.position = boat.position.Clone();
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        new LowLevelCoursePlanner().Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        new LowLevelCoursePlanner().Plan([boat, follower], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Same(boat, follower.GetControlRoot());
        Assert.Null(follower.torpedoManeuver);
    }

    [Fact]
    public void LosesTargetAndBreaksAwayInsteadOfChasingOtherContacts()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        planner.Plan([boat], [], 360);
        Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
        Assert.Null(boat.torpedoManeuver.targetId);
    }

    [Fact]
    public void RaidBypassesAnOutlyingPicketUnlessItWasOrderedAsTheTarget()
    {
        var (game, boat, target) = Encounter(5500);
        var picket = game.shipLogs.First(s => s.shipClass?.type == ShipType.Destroyer &&
            NavalGameState.FindRoot(s) == NavalGameState.FindRoot(target));
        Place(picket, boat, 90, 1200);
        var state = boat.torpedoManeuver = new()
            { mission = TorpedoMission.IndependentAttack, objectivePosition = target.position.Clone() };
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [picket], 360);
        Assert.Equal(TorpedoManeuver.Search, state.mode);
        Assert.Null(state.lastContactPosition);
        Assert.Null(state.targetId);
        state.Issue(TorpedoManeuverOrder.TorpedoAttack, picket.objectId, game.scenarioState.dateTime);
        planner.Plan([boat], [target, picket], 360);
        Assert.Equal(picket.objectId, state.DirectedTorpedoTargetFor(boat.objectId));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void AutomaticTubeUsesBoatAimUnlessPlayerNamesAShipOrControlsTheTube(bool pinned, bool manual)
    {
        var (game, boat, primary) = Encounter(300);
        var secondary = game.shipLogs.First(s => s != primary && s.shipClass?.type == ShipType.Battleship &&
            NavalGameState.FindRoot(s) == NavalGameState.FindRoot(primary));
        Place(secondary, boat, 120, 300);
        boat.doctrine.fireAutomaticType.value = manual ? AutomaticType.Manual : AutomaticType.Automatic;
        boat.torpedoManeuver = new()
        {
            mode = TorpedoManeuver.TorpedoAttack, targetId = primary.objectId, committedShips = 2,
            playerDirected = pinned, orderedTargetId = pinned ? primary.objectId : null,
            boatAims = [new() { boatId = boat.objectId, targetId = secondary.objectId }]
        };
        var tube = boat.torpedoSectorStatus.mountStatus.First(t => t.currentLoad > 0);
        tube.MountRecord.arcOverride = [new() { startDeg = 0, CoverageDeg = 360 }];
        if (!manual)
        {
            new WeaponTargetAssignmentSolver().Solve([boat], [primary, secondary]);
            Assert.Same(pinned ? primary : secondary, tube.GetFiringTarget());
        }
        // A helm decision can change between allocation and launch.
        tube.SetFiringTarget(primary);
        using var context = TorpedoAttackContext.Begin();
        tube.Step(0);
        var shot = Assert.Single(game.launchedTorpedos);
        Assert.Equal(pinned || manual ? primary.objectId : secondary.objectId, shot.desiredTargetObjectId);
    }

    [Fact]
    public void SeparateColumnsShareCommitmentsAndDoNotCountTheirOwnRunTwice()
    {
        var (game, boat, target) = Encounter(3800);
        var other = game.shipLogs.First(s => s != target && s.shipClass?.type == ShipType.Battleship &&
            NavalGameState.FindRoot(s) == NavalGameState.FindRoot(target));
        var follower = game.shipLogs.Single(s => s.namedShip.name.english == "Oboro");
        Place(other, boat, 100, 3850);
        Place(follower, boat, 270, 100, 90, 27);
        DisarmGuns(target);
        DisarmGuns(other);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat, follower], [target, other], 360);
        Assert.Equal(target.objectId, boat.torpedoManeuver.targetId);
        Assert.Equal(other.objectId, follower.torpedoManeuver.targetId);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(2);
        planner.Plan([follower, boat], [target, other], 360);
        Assert.Equal(target.objectId, boat.torpedoManeuver.targetId);
        Assert.Equal(other.objectId, follower.torpedoManeuver.targetId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyFriendlyTorpedoesStillInTheWaterAffectRanking(bool friendly)
    {
        var (game, boat, target) = Encounter(3800);
        var other = game.shipLogs.First(s => s != target && s.shipClass?.type == ShipType.Battleship &&
            NavalGameState.FindRoot(s) == NavalGameState.FindRoot(target));
        Place(other, boat, 100, 3850);
        DisarmGuns(target);
        DisarmGuns(other);
        var torpedo = new LaunchedTorpedo
        {
            shooterId = friendly ? boat.objectId : other.objectId, desiredTargetObjectId = target.objectId,
            mapState = MapState.Deployed, position = boat.position.Clone(), maxRangeYards = 5000, speedKnots = 30, headingDeg = 90
        };
        game.launchedTorpedos.Add(torpedo);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target, other], 360);
        Assert.Equal(friendly ? other.objectId : target.objectId, boat.torpedoManeuver.targetId);
        torpedo.mapState = MapState.Destroyed;
        boat.torpedoManeuver = null;
        planner.Plan([boat], [target, other], 360);
        Assert.Equal(target.objectId, boat.torpedoManeuver.targetId);
    }

    [Fact]
    public void DaylightCommitmentDiscouragesAnotherFormationWithoutInterruptingTheFirst()
    {
        var (game, boat, target) = Encounter(4200, false);
        DisarmGuns(target);
        ShipLog Activate(string name)
        {
            var ship = game.shipLogs.Single(s => s.namedShip.name.english == name);
            ship.mapState = MapState.Deployed;
            ship.controlMode = ControlMode.Independent;
            ship.position = boat.position.Clone();
            return ship;
        }
        Place(Activate("Mikasa"), boat, 90, 250);
        var second = Activate("Oboro");
        second.headingDeg = 270;
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat, second], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(TorpedoManeuver.PrepareAttack, second.torpedoManeuver.mode);
        Assert.InRange(boat.desiredHeadingDeg, 45, 135);
        Assert.InRange(second.desiredHeadingDeg, 225, 315);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(2);
        planner.Plan([second, boat], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(TorpedoManeuver.PrepareAttack, second.torpedoManeuver.mode);
    }

    [Fact]
    public void TorpedoProhibitionOrSalvoLimitPreventsAnAttackRun()
    {
        var (_, boat, target) = Encounter();
        DisarmGuns(target);
        var limit = boat.doctrine.maximumFiringDistanceYardsForTorpedo;
        limit.isInherited = false;
        limit.value = new() { isSpecified = true, value = 0 };
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        limit.value.isSpecified = false;
        boat.torpedoSectorStatus.salvoShots = TorpedoFirePolicy.SalvoLimit;
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
    }

    [Fact]
    public void RealSalvoTriggersWithdrawalBeforeNextPlanningTick()
    {
        var (game, boat, target) = Encounter(6000);
        DisarmGuns(target);
        var previous = RandomUtils.rand;
        try
        {
            RandomUtils.SetSeed(12345);
            int shots = 0;
            game.TorpedoLaunched += e => { if (e.ShooterId == boat.objectId) shots++; };
            for (int i = 0; i < 600 && shots == 0; i++) game.Step(1);
            Assert.True(shots > 0);
            Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
            Assert.True(boat.torpedoManeuver.retryAt > game.scenarioState.dateTime);
        }
        finally { RandomUtils.rand = previous; }
    }
}
