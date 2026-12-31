using System.Xml.Serialization;
using GeographicLib;
using NavalCombat.Application;
using NavalCombatCore;
using Order = NavalCombatCore.TorpedoManeuverOrder;

namespace NavalCombat.Tests;

public sealed class FlotillaOrderTests
{
    const string Scenario = "RJS - Tsushima Flotilla Test.scen.xml";
    static ShipLog Get(BattleSession session, string name) =>
        session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == name);

    static BattleSession Start()
    {
        var session = ScenarioFixture.LoadSession(Scenario);
        session.StartBattle(session.RootGroups.Single(g => g.name.english == "Combined Fleet").objectId);
        session.GameState.SetFogOfWar(false);
        var boat = Get(session, "Harusame");
        var target = Get(session, "Kniaz Suvarov");
        Move(target, boat, 90, 4500);
        target.headingDeg = target.desiredHeadingDeg = target.speedKnots = target.desiredSpeedKnots = 0;
        return session;
    }

    static void Move(ShipLog ship, ShipLog from, double angle, double yards)
    {
        Geodesic.WGS84.Direct(from.position.LatDeg, from.position.LonDeg, angle, yards * .9144, out var lat, out var lon);
        ship.position = new(lat, lon);
    }

    [Theory]
    [InlineData("RJH - The Battle of Tsushima.scen.xml", "Zhemchug", 2, ControlMode.FollowTarget)]
    [InlineData("WWH - Jutland - The Run to the South.scen.xml", "Fearless", 9, ControlMode.RelativeToTarget)]
    [InlineData("WWH - Jutland - The Battle Fleets Engage.scen.xml", "Castor", 15, ControlMode.FollowTarget)]
    public void RecognizesTheActualFormationAcrossOobGroups(string file, string name, int count, ControlMode mode)
    {
        var session = ScenarioFixture.LoadSession(file);
        var cruiser = Get(session, name);
        session.StartBattle(session.GetSideId(cruiser));
        var boats = session.GameState.shipLogsOnMap.Where(s => s != cruiser && s.GetControlRoot() == cruiser).ToList();
        Assert.Equal(count, boats.Count);
        session.SetTorpedoManeuverOrder(cruiser.objectId, Order.Screen);
        Assert.Equal(TorpedoManeuver.Screen, cruiser.torpedoManeuver.mode);
        Assert.All(boats, s =>
        {
            Assert.Equal(mode, s.controlMode);
            Assert.True(s.IsTorpedoCraft());
            Assert.Same(cruiser, s.GetControlRoot());
        });
        if (name == "Zhemchug")
        {
            Assert.Same(Get(session, "Izumrud"), Get(session, "Bravi").GetControlRoot());
            Assert.Equal(ShipType.Battleship, cruiser.screenTarget.shipClass.type);
        }
    }

    [Fact]
    public void BothCruisersLeadFiveBoatsAndAutoScreenTheLine()
    {
        var session = ScenarioFixture.LoadSession(Scenario);
        session.StartObserverBattle();
        var game = session.GameState;
        Assert.Equal(20, game.shipLogsOnMap.Count());
        for (int i = 0; i < 61; i++) game.Step(1);
        foreach (var name in new[] { "Otowa", "Zhemchug" })
        {
            var cruiser = Get(session, name);
            Assert.Equal(ShipType.LightCruiser, cruiser.shipClass.type);
            Assert.Equal(5, game.shipLogsOnMap.Count(s => s.GetControlRoot() == cruiser && s.IsTorpedoCraft()));
            Assert.Equal(ShipType.Battleship, cruiser.screenTarget.shipClass.type);
            Assert.NotNull(cruiser.torpedoManeuver);
        }
    }

    [Fact]
    public void PrepareHoldsThenSortieReturnsToStandingOrderAndRestoresFormation()
    {
        var session = Start();
        var g = session.GameState;
        var ship = Get(session, "Otowa");
        var boat = Get(session, "Harusame");
        var target = Get(session, "Kniaz Suvarov");
        var bb = Get(session, "Mikasa");
        double clock = g.scenarioState.weaponSimulationAssignmentClock.accumulateSecond;
        session.SetScreenTarget(ship.objectId, bb.objectId);
        session.SetTorpedoManeuverOrder(ship.objectId, Order.PrepareAttack, target.objectId);
        var state = ship.torpedoManeuver;
        Assert.Equal(TorpedoManeuver.PrepareAttack, state.mode);
        Assert.Null(state.sortieLeaderId);
        session.SetTorpedoManeuverOrder(ship.objectId, Order.TorpedoAttack);
        Assert.Equal(clock, g.scenarioState.weaponSimulationAssignmentClock.accumulateSecond);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        Assert.Equal(target.objectId, state.targetId);
        Assert.Same(bb, ship.screenTarget);
        Assert.Null(boat.shipLevelFiringTargetObjectId);
        Assert.Equal(boat.objectId, state.sortieLeaderId);
        var heading = boat.desiredHeadingDeg;
        boat.StepProcessControl(1);
        Assert.Equal(heading, boat.desiredHeadingDeg);
        Assert.Same(ship, boat.followedTarget);
        Move(boat, ship, 90, 4000);
        session.SetTorpedoManeuverOrder(ship.objectId, Order.BreakAway);
        Assert.Equal(TorpedoManeuver.BreakAway, state.mode);
        Assert.True(state.retryAt > g.scenarioState.dateTime);
        session.SetTorpedoManeuverOrder(ship.objectId, Order.Regroup);
        Assert.Equal(TorpedoManeuver.Regroup, state.mode);
        Assert.NotNull(state.sortieLeaderId);
        Assert.True(ship.desiredSpeedKnots <= 12);
        Move(boat, ship, 180, 500);
        g.scenarioState.dateTime = state.retryAt.AddSeconds(1);
        g.ReplanTorpedoDivision(ship);
        Assert.Null(state.sortieLeaderId);
        Assert.Equal(Order.PrepareAttack, state.order);
        Assert.Equal(target.objectId, state.orderedTargetId);
        Assert.Same(ship, boat.followedTarget);
        session.IssueIndependentOrder(ship.objectId, 135, 8);
        Assert.Null(ship.torpedoManeuver);
        Assert.False(ship.UsesAutomaticManeuver());
    }

    [Fact]
    public void RelativeStationsSurviveSortieAndLeaderLoss()
    {
        var session = Start();
        var cruiser = Get(session, "Otowa");
        var one = Get(session, "Harusame");
        var two = Get(session, "Fubuki");
        session.SetRelativeTarget(two.objectId, cruiser.objectId, (550, 225, false));
        session.SetTorpedoManeuverOrder(cruiser.objectId, Order.TorpedoAttack, Get(session, "Kniaz Suvarov").objectId);
        var state = cruiser.torpedoManeuver;
        Assert.Equal(one.objectId, state.sortieLeaderId);
        one.mapState = MapState.Destroyed;
        session.GameState.Step(1);
        Assert.Equal(two.objectId, state.sortieLeaderId);
        Assert.Same(cruiser, two.relativeToTarget);
        Assert.Equal(225, two.relativeToTargetAzimuth);
        Assert.Equal(550, two.relativeToTargetDistanceYards);
        var anchor = cruiser.screenTarget;
        cruiser.mapState = MapState.Destroyed;
        session.GameState.Step(1);
        Assert.Same(state, two.torpedoManeuver);
        Assert.Null(state.sortieLeaderId);
        Assert.Same(anchor, two.screenTarget);
        Assert.Same(two, Get(session, "Ariake").GetControlRoot());
    }

    [Fact]
    public void SalvoWindowSurvivesSaveAndReturnsToScreen()
    {
        var session = Start();
        var cruiser = Get(session, "Otowa");
        var game = session.GameState;
        session.SetTorpedoManeuverOrder(cruiser.objectId, Order.Screen);
        session.SetTorpedoManeuverOrder(cruiser.objectId, Order.TorpedoAttack, Get(session, "Kniaz Suvarov").objectId);
        var state = cruiser.torpedoManeuver;
        Assert.Equal(5, state.committedShips);
        var previous = RandomUtils.rand;
        try
        {
            RandomUtils.SetSeed(12345);
            var target = Get(session, "Kniaz Suvarov");
            foreach (var s in game.shipLogsOnMap.ToList())
            {
                if (session.GetSideId(s) != session.GetSideId(cruiser) && s != target) s.mapState = MapState.NotDeployed;
                foreach (var gun in s.batteryStatus) gun.ammunition = new();
                foreach (var gun in s.rapidFiringStatus) gun.ammunition = 0;
            }
            DateTime? first = null;
            game.TorpedoLaunched += e =>
            {
                if (game.shipLogs.Any(s => s.objectId == e.ShooterId && s.GetControlRoot() == cruiser && s.IsTorpedoCraft()))
                    first ??= game.scenarioState.dateTime;
            };
            for (int i = 0; i < 900 && !first.HasValue; i++) game.Step(1);
            Assert.NotNull(first);
            Assert.Equal(first.Value.AddSeconds(45), state.salvoUntil);
            Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        }
        finally { RandomUtils.rand = previous; }
        var xml = new XmlSerializer(typeof(TorpedoManeuverState));
        using var buffer = new StringWriter();
        xml.Serialize(buffer, state);
        cruiser.torpedoManeuver = state = (TorpedoManeuverState)xml.Deserialize(new StringReader(buffer.ToString()));
        Assert.Equal(Order.Screen, state.standingOrder);
        Assert.NotNull(state.sortieLeaderId);
        var shooter = game.shipLogsOnMap.First(s => state.turningOut.Contains(s.objectId));
        var attackCourse = shooter.desiredHeadingDeg;
        var deadline = state.salvoUntil;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        Assert.Equal(deadline, state.salvoUntil);
        Assert.True(MeasureUtils.GetPositiveAngleDifference(attackCourse, shooter.desiredHeadingDeg) > 45);
        game.scenarioState.dateTime = state.salvoUntil;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, state.mode);
        Assert.True(state.retryAt > game.scenarioState.dateTime);
    }

    [Fact]
    public void PureDestroyerOrdersRespectManualWeaponsAndDirectHelmPauses()
    {
        var session = Start();
        var dd = Get(session, "Harusame");
        var target = Get(session, "Kniaz Suvarov");
        session.SetScreenTarget(dd.objectId, Get(session, "Mikasa").objectId);
        dd.doctrine.fireAutomaticType = new() { isInherited = false, value = AutomaticType.Manual };
        session.SetTorpedoManeuverOrder(dd.objectId, Order.Screen);
        session.SetTorpedoManeuverOrder(dd.objectId, Order.TorpedoAttack, target.objectId);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, dd.torpedoManeuver.mode);
        Assert.Equal(target.objectId, dd.torpedoManeuver.targetId);
        Assert.Null(dd.torpedoManeuver.sortieLeaderId);
        Assert.Equal(AutomaticType.Manual, dd.doctrine.GetFireAutomaticType());
        session.SetScreenTarget(dd.objectId, Get(session, "Fuji").objectId);
        Assert.Equal(target.objectId, dd.torpedoManeuver.targetId);
        session.SetDesiredHeading(dd.objectId, 100);
        Assert.Null(dd.torpedoManeuver);
        Assert.Equal(ControlMode.Independent, dd.controlMode);
        Assert.Equal(100, dd.desiredHeadingDeg);
        Assert.False(dd.UsesAutomaticManeuver());
        Assert.Null(dd.GetTorpedoOrders());
        Assert.Equal(Order.Screen, dd.TorpedoPlan.standingOrder);
        session.SetTorpedoDivisionAi(dd.objectId, true);
        Assert.Same(Get(session, "Fuji"), dd.screenTarget);
        Assert.Equal(Order.Screen, dd.torpedoManeuver.standingOrder);
        Assert.Equal(AutomaticType.Manual, dd.doctrine.GetFireAutomaticType());
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ScreenBoatsSteerIndividuallyFromPreparationThroughBreakAway(bool cruiser, bool relative)
    {
        var session = Start();
        var head = Get(session, "Harusame");
        var controller = cruiser ? Get(session, "Otowa") : head;
        var member = Get(session, "Fubuki");
        var enemy = Get(session, "Kniaz Suvarov");
        session.SetScreenTarget(controller.objectId, Get(session, "Mikasa").objectId);
        if (relative) session.SetRelativeTarget(member.objectId, head.objectId, (600, 225, false));
        Move(member, head, 180, 700);
        var link = (member.controlMode, member.GetControlPredecessorOnMap(), member.relativeToTargetAzimuth);
        foreach (var order in new[] { Order.PrepareAttack, Order.TorpedoAttack, Order.BreakAway })
        {
            session.SetTorpedoManeuverOrder(controller.objectId, order, order == Order.BreakAway ? null : enemy.objectId);
            var state = controller.torpedoManeuver;
            Assert.False(state.independent);
            Assert.Null(state.waves);
            Assert.True(state.formationHelm);
            Assert.Equal(order.ToString(), state.mode.ToString());
            var helm = (member.desiredHeadingDeg, member.desiredSpeedKnots);
            Assert.True(helm.desiredSpeedKnots > 0);
            member.StepProcessControl(1);
            Assert.Equal(helm, (member.desiredHeadingDeg, member.desiredSpeedKnots));
            Assert.Equal(link, (member.controlMode, member.GetControlPredecessorOnMap(), member.relativeToTargetAzimuth));
        }
        session.IssueIndependentOrder(controller.objectId, 250, 9);
        Assert.Null(controller.torpedoManeuver);
        member.desiredHeadingDeg = 90;
        member.StepProcessControl(1);
        Assert.NotEqual(90, member.desiredHeadingDeg);
    }

    [Fact]
    public void CannotForceUnloadedBoatsToAttack()
    {
        var session = Start();
        var cruiser = Get(session, "Otowa");
        foreach (var boat in session.GameState.shipLogsOnMap.Where(s => s.GetControlRoot() == cruiser && s.IsTorpedoCraft()))
            foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        session.SetTorpedoManeuverOrder(cruiser.objectId, Order.Screen);
        Assert.Throws<InvalidOperationException>(() => session.SetTorpedoManeuverOrder(cruiser.objectId, Order.TorpedoAttack, Get(session, "Kniaz Suvarov").objectId));
        Assert.Equal(Order.Screen, cruiser.torpedoManeuver.order);
    }

    [Fact]
    public void ManualTargetDeathEndsAttackAndInvalidOrdersDoNotOverrideRecovery()
    {
        var session = Start();
        var leader = Get(session, "Otowa");
        var enemy = Get(session, "Kniaz Suvarov");
        session.SetTorpedoManeuverOrder(leader.objectId, Order.TorpedoAttack, enemy.objectId);
        enemy.mapState = MapState.Destroyed;
        session.GameState.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, leader.torpedoManeuver.mode);
        Assert.Throws<InvalidOperationException>(() => session.SetTorpedoManeuverOrder(leader.objectId, Order.TorpedoAttack, Get(session, "Mikasa").objectId));
        Assert.Throws<InvalidOperationException>(() => session.SetTorpedoManeuverOrder(Get(session, "Mikasa").objectId, Order.Screen));
        Assert.Throws<InvalidOperationException>(() => session.SetTorpedoManeuverOrder(Get(session, "Harusame").objectId, Order.Screen));
        Assert.Equal(TorpedoManeuver.BreakAway, leader.torpedoManeuver.mode);
    }
}
