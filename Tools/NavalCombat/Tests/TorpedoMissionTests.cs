using System.Xml.Serialization;
using GeographicLib;
using NavalCombat.Application;
using NavalCombatCore;
using Mode = NavalCombatCore.TorpedoManeuver;
using Order = NavalCombatCore.TorpedoManeuverOrder;

namespace NavalCombat.Tests;

public sealed class TorpedoMissionTests
{
    const string FirstNight = "SJH - Torpedo Attack Day 1, Weihaiwei.scen.xml";
    const string Flotilla = "RJS - Tsushima Flotilla Test.scen.xml";

    static ShipLog Ship(BattleSession battle, string name) =>
        battle.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == name);

    static LatLon Point(ShipLog origin, double course, double yards)
    {
        Geodesic.WGS84.Direct(origin.position.LatDeg, origin.position.LonDeg, course, yards * .9144,
            out var lat, out var lon);
        return new(lat, lon);
    }

    static TorpedoManeuverState RoundTrip(ShipLog leader)
    {
        var serializer = new XmlSerializer(typeof(TorpedoManeuverState));
        using var text = new StringWriter();
        serializer.Serialize(text, leader.torpedoManeuver);
        return leader.torpedoManeuver = (TorpedoManeuverState)serializer.Deserialize(new StringReader(text.ToString()));
    }

    [Theory]
    [InlineData(FirstNight, 2)]
    [InlineData("SJH - Torpedo Attack Day 2, Weihaiwei.scen.xml", 1)]
    [InlineData("RJH - Torpedo Attack, Port Arthur.scen.xml", 3)]
    public void NightRaidsGiveOneMissionPerAttackingColumn(string file, int count)
    {
        var session = ScenarioFixture.LoadSession(file);
        var leaders = session.GameState.shipLogsOnMap.Where(s => s.torpedoManeuver != null).ToList();
        Assert.Equal(count, leaders.Count);
        Assert.All(leaders, s =>
        {
            Assert.True(s.IsTorpedoCraft() && s.IsManeuverLeader());
            var state = s.torpedoManeuver;
            Assert.Equal(TorpedoMission.IndependentAttack, state.mission);
            Assert.Single(state.missionRoute);
            Assert.Null(state.rallyPosition);
            Assert.NotNull(state.withdrawalPoint);
            Assert.InRange(state.withdrawalCourseDeg, 0, 359.99);
            Assert.True(MeasureUtils.ApproximateDistanceYards(s.position, state.withdrawalPoint) > 500);
            Assert.NotNull(state.objectivePosition);
            Assert.Null(state.orderedTargetId);
            Assert.False(state.playerDirected);
            Assert.False(state.repeatAttack);
        });
    }

    [Fact]
    public void PortArthurColumnsApproachDifferentSectorsAndLaunchAtLocalAlternatives()
    {
        var session = ScenarioFixture.LoadSession("RJH - Torpedo Attack, Port Arthur.scen.xml");
        session.StartObserverBattle();
        var game = session.GameState;
        game.SetFogOfWar(false);
        RandomUtils.SetSeed(12345);
        var leaders = game.shipLogsOnMap.Where(s => s.torpedoManeuver?.mission == TorpedoMission.IndependentAttack).ToList();
        var boats = game.shipLogsOnMap.Where(s => leaders.Contains(s.GetControlRoot())).ToDictionary(s => s.objectId);
        for (int i = 0; i < 500; i++) game.Step(1);
        var primaries = leaders.Select(l => l.torpedoManeuver.targetId).ToHashSet();
        Assert.DoesNotContain(null, primaries);
        Assert.True(primaries.Count >= 2);
        Assert.All(leaders, l => Assert.Equal(Mode.TorpedoAttack, l.torpedoManeuver.mode));

        bool split = false;
        game.TorpedoLaunched += e =>
        {
            if (!boats.TryGetValue(e.ShooterId, out var boat)) return;
            var orders = boat.GetTorpedoOrders();
            var fired = game.launchedTorpedos.Last();
            Assert.Equal(orders.DirectedTorpedoTargetFor(boat.objectId), fired.desiredTargetObjectId);
            if (fired.desiredTargetObjectId != orders.targetId) split = true;
        };
        for (int i = 500; i < 800; i++) game.Step(1);
        foreach (var leader in leaders)
        {
            var aims = leader.torpedoManeuver.boatAims.ToList();
            var restored = RoundTrip(leader);
            Assert.All(aims, a => Assert.Equal(a.targetId, restored.DirectedTorpedoTargetFor(a.boatId)));
        }
        // A deep objective puts the outer cruiser across the approach.
        // Check the separation even when the fixture has collisions disabled.
        var wing = Ship(session, "Shinonome");
        var cruiser = Ship(session, "Novik");
        double closest = double.PositiveInfinity;
        for (int i = 800; i < 1100; i++)
        {
            game.Step(1);
            closest = Math.Min(closest, MeasureUtils.ApproximateDistanceYards(wing.position, cruiser.position));
        }
        Assert.True(closest > (wing.GetLengthFoot() + cruiser.GetLengthFoot()) * MeasureUtils.footToYard / 2);
        Assert.True(split);
        Assert.All(leaders, l => Assert.Empty(l.torpedoManeuver.boatAims));
    }

    [Fact]
    public void SearchBeginsWithoutContactAndNavigationSurvivesSaveAndOrders()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var leader = Ship(session, "TB 21");
        session.StartObserverBattle();
        var game = session.GameState;
        game.SetFogOfWar(true);
        for (int i = 0; i < 125; i++) game.Step(1);
        var state = leader.torpedoManeuver;
        Assert.Equal(Mode.Search, state.mode);
        Assert.Null(state.lastContactPosition);
        Assert.Null(leader.screenTarget);
        Assert.InRange(leader.desiredHeadingDeg, 290, 340);
        leader.position = state.missionRoute[0].Clone();
        game.ReplanTorpedoDivision(leader);
        Assert.Equal(1, state.routeIndex);
        var loaded = RoundTrip(leader);
        Assert.False(loaded.repeatAttack);
        Assert.Equal(1, loaded.routeIndex);
        Assert.Equal(state.objectivePosition.LatDeg, loaded.objectivePosition.LatDeg);
        Assert.Equal(state.withdrawalPoint.LonDeg, loaded.withdrawalPoint.LonDeg);
        Assert.Equal(state.withdrawalCourseDeg, loaded.withdrawalCourseDeg);
    }

    [Fact]
    public void UnsupportedAutomaticDivisionSearchesAndDoesNotTrackAnUnseenShip()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var leader = Ship(session, "TB 21");
        leader.torpedoManeuver = null;
        session.StartObserverBattle();
        var game = session.GameState;
        game.SetFogOfWar(true);
        game.ReplanTorpedoDivision(leader);
        var state = leader.torpedoManeuver;
        Assert.Equal(TorpedoMission.Automatic, state.mission);
        Assert.Equal(TorpedoMission.IndependentAttack, state.EffectiveMission);
        Assert.Equal(Mode.Search, state.mode);
        Assert.Null(state.lastContactPosition);
        Assert.Null(leader.screenTarget);

        state.lastContactPosition = Point(leader, 90, 2200);
        state.lastContactAt = game.scenarioState.dateTime;
        game.ReplanTorpedoDivision(leader);
        Assert.InRange(leader.desiredHeadingDeg, 89, 91);
        game.scenarioState.dateTime = state.lastContactAt.AddMinutes(11);
        game.ReplanTorpedoDivision(leader);
        Assert.Null(state.lastContactPosition);
    }

    [Fact]
    public void ExplicitMissionOverridesScreenUntilPlayerReassignsIt()
    {
        var session = ScenarioFixture.LoadSession(Flotilla);
        var lead = Ship(session, "Otowa");
        var support = Ship(session, "Mikasa");
        session.StartBattle(session.GetSideId(lead));
        foreach (var s in session.GameState.shipLogsOnMap.Where(s => session.GetSideId(s) != session.GetSideId(lead)).ToList())
            s.mapState = MapState.NotDeployed;
        session.SetScreenTarget(lead.objectId, support.objectId);
        var point = Point(lead, 90, 5000);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, point, lead.position, repeatAttack: false);
        point.LatDeg = 0;
        var state = lead.torpedoManeuver;
        Assert.NotEqual(0, state.objectivePosition.LatDeg);
        Assert.Null(lead.screenTarget);
        Assert.Equal(Mode.Search, state.mode);
        Assert.InRange(lead.desiredHeadingDeg, 89, 91);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.BreakAway);
        Assert.Equal(Mode.BreakAway, state.mode);
        session.GameState.scenarioState.dateTime = state.retryAt.AddSeconds(1);
        session.GameState.ReplanTorpedoDivision(lead);
        Assert.Equal(Mode.Search, state.mode);
        Assert.Null(lead.screenTarget);
        Assert.Throws<ArgumentException>(() => session.SetTorpedoMission(lead.objectId,
            TorpedoMission.IndependentAttack, new LatLon(double.NaN, 100)));
        Assert.NotNull(state.objectivePosition);
        session.SetScreenTarget(lead.objectId, support.objectId);
        Assert.Same(support, lead.screenTarget);
        Assert.Equal(TorpedoMission.Screen, state.EffectiveMission);
        session.SetDesiredHeading(lead.objectId, 180);
        Assert.Null(lead.torpedoManeuver);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OneRunWithdrawsWhileRepeatReturnsToSearch(bool repeat)
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var lead = Ship(session, "TB 21");
        var target = Ship(session, "Ting Yuen");
        session.StartBattle(session.GetSideId(lead));
        var game = session.GameState;
        game.SetFogOfWar(false);
        var rally = Point(lead, 180, 4000);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, target.position, rally, repeatAttack: repeat);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, target.objectId);
        var boats = game.shipLogsOnMap.Where(s => s.GetControlRoot() == lead).ToList();
        Assert.True(lead.torpedoManeuver.sortieStarted);
        Assert.True(boats.Select(s => s.desiredHeadingDeg).Distinct().Count() > 1);
        var state = RoundTrip(lead);
        foreach (var s in game.shipLogsOnMap.Where(s => session.GetSideId(s) != session.GetSideId(lead)).ToList())
            s.mapState = MapState.NotDeployed;
        game.Step(1);
        Assert.Equal(Mode.BreakAway, state.mode);
        game.scenarioState.dateTime = state.since.AddMinutes(3);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(repeat ? Mode.Rally : Mode.Withdraw, state.mode);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(6);
        lead.position = rally.Clone();
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(repeat ? Mode.Search : Mode.Withdraw, state.mode);
        Assert.False(state.sortieStarted);
        if (repeat) return;
        Assert.True(lead.desiredSpeedKnots > 4);
        target.mapState = MapState.Deployed;
        target.position = Point(lead, 90, 2000);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(12);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(Mode.Withdraw, state.mode);
        Assert.Null(state.targetId);
    }

    [Fact]
    public void BlockedTurnUsesTheOtherRudderWithoutChangingTheExit()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var game = session.GameState;
        var lead = Ship(session, "TB 21");
        var enemy = Ship(session, "Ting Yuen");
        session.StartBattle(session.GetSideId(lead));
        game.SetFogOfWar(false);
        foreach (var ship in game.shipLogsOnMap.Where(s => s != enemy && session.GetSideId(s) != session.GetSideId(lead)).ToList())
            ship.mapState = MapState.NotDeployed;
        lead.headingDeg = 0;
        lead.speedKnots = 14;
        enemy.speedKnots = 0;
        // Midway through the first minute of the starboard turn the boat
        // sweeps east of the straight approach and north of the exit ray.
        double arc = lead.GetTurnCap(false) * .5;
        double radians = Math.PI * arc / 180;
        double travel = lead.speedKnots * MeasureUtils.navalMileToYard / 60;
        enemy.position = Point(lead, arc / 2, travel * 2 * Math.Sin(radians / 2) / radians);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, withdrawalCourseDeg: 140);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Withdraw);
        Assert.InRange(lead.desiredHeadingDeg, 181, 359);
        Assert.Equal(140, lead.torpedoManeuver.outboundCourseDeg);
        enemy.mapState = MapState.NotDeployed;
        game.ReplanTorpedoDivision(lead);
        Assert.InRange(lead.desiredHeadingDeg, 139, 141);
    }

    [Fact]
    public void TailKeepsEscapeHelmUntilClearThenEasesBackToFollow()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var game = session.GameState;
        var lead = Ship(session, "TB 21");
        var tail = Ship(session, "TB 19");
        var enemy = Ship(session, "Ting Yuen");
        session.StartBattle(session.GetSideId(lead));
        game.SetFogOfWar(false);
        foreach (var ship in game.shipLogsOnMap.Where(s => s != enemy && session.GetSideId(s) != session.GetSideId(lead)).ToList())
            ship.mapState = MapState.NotDeployed;
        var parent = tail.followedTarget;
        enemy.position = Point(lead, 90, 6000);
        tail.position = Point(enemy, 270, 1200);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, withdrawalCourseDeg: 270);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Withdraw);
        var state = RoundTrip(lead);
        Assert.True(state.formationHelm);
        Assert.Same(parent, tail.followedTarget);
        var command = (tail.desiredHeadingDeg, tail.desiredSpeedKnots);
        tail.StepProcessControl(1);
        Assert.Equal(command, (tail.desiredHeadingDeg, tail.desiredSpeedKnots));
        Assert.InRange(tail.desiredHeadingDeg, 245, 295);
        Assert.True(tail.desiredSpeedKnots > 10);

        enemy.mapState = MapState.NotDeployed;
        tail.position = Point(parent, 270, 1300);
        game.ReplanTorpedoDivision(lead);
        Assert.False(state.formationHelm);
        Assert.True(state.rejoinUntil > game.scenarioState.dateTime);
        tail.StepProcessControl(1);
        Assert.InRange(MeasureUtils.GetPositiveAngleDifference(command.desiredHeadingDeg, tail.desiredHeadingDeg), 0, 1.51);
        game.scenarioState.dateTime = state.rejoinUntil;
        tail.StepProcessControl(1);
        Assert.InRange(tail.desiredHeadingDeg, 89, 91);
        Assert.Same(parent, tail.followedTarget);
    }

    [Fact]
    public void ExitIsCrossedAtSpeedAndTheCourseSurvivesSaveContactLossAndPursuit()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var game = session.GameState;
        var lead = Ship(session, "TB 21");
        var target = Ship(session, "Ting Yuen");
        session.StartBattle(session.GetSideId(lead));
        game.SetFogOfWar(false);
        foreach (var ship in game.shipLogsOnMap.Where(s => session.GetSideId(s) != session.GetSideId(lead)).ToList())
            ship.mapState = MapState.NotDeployed;
        var exit = Point(lead, 140, 3200);
        var rally = Point(lead, 290, 1800);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack,
            rallyPosition: rally, withdrawalPoint: exit, withdrawalCourseDeg: 100);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Withdraw);
        Assert.InRange(lead.desiredHeadingDeg, 139, 141);
        Assert.True(lead.desiredSpeedKnots > 10);
        lead.position = exit.Clone();
        game.ReplanTorpedoDivision(lead);
        Assert.True(lead.torpedoManeuver.passedExit);
        Assert.InRange(lead.desiredHeadingDeg, 99, 101);
        var state = RoundTrip(lead);
        lead.position = Point(lead, 100, 5000);
        target.mapState = MapState.Deployed;
        target.position = Point(lead, 280, 2500);
        game.ReplanTorpedoDivision(lead);
        Assert.InRange(lead.desiredHeadingDeg, 99, 101);
        target.mapState = MapState.NotDeployed;
        for (int i = 0; i < 4; i++)
        {
            game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(3);
            game.ReplanTorpedoDivision(lead);
            Assert.True(lead.desiredSpeedKnots > 10);
            Assert.Equal(Mode.Withdraw, state.mode);
            Assert.InRange(lead.desiredHeadingDeg, 99, 101);
        }
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, withdrawalPoint: Point(lead, 210, 3400));
        Assert.Equal(Mode.Withdraw, state.mode);
        Assert.InRange(lead.desiredHeadingDeg, 209, 211);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Automatic);
        Assert.NotEqual(Mode.Withdraw, state.mode);
    }
}
