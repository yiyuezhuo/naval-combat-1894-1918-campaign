using System.Xml.Serialization;
using NavalCombat.Application;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ScreenTargetTests
{
    const string TestBattle = "RJS - Tsushima Destroyer Test.scen.xml";
    static BattleSession Start(bool observer = false, string file = TestBattle)
    {
        var session = ScenarioFixture.LoadSession(file);
        if (observer) session.StartObserverBattle();
        else session.StartBattle(session.RootGroups.Single(g => g.name.english == "Combined Fleet").objectId);
        session.GameState.SetFogOfWar(false);
        return session;
    }

    static ShipLog Ship(BattleSession session, string name) =>
        session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == name);

    static void Decide(NavalGameState state)
    {
        var clock = state.scenarioState.weaponSimulationAssignmentClock;
        clock.accumulateSecond = clock.intervalSeconds - 1;
        state.Step(1);
    }

    [Fact]
    public void ScreenHasOwnManeuverRootAndLeavesWeaponsAndFlagshipUnderPlayerControl()
    {
        var session = Start();
        var leader = Ship(session, "Harusame");
        var follower = Ship(session, "Fubuki");
        var target = Ship(session, "Mikasa");
        session.IssueIndependentOrder(target.objectId, 170, 8);
        leader.doctrine.fireAutomaticType = new() { isInherited = false, value = AutomaticType.Manual };
        session.SetScreenTarget(leader.objectId, target.objectId);
        Decide(session.GameState);
        Assert.Same(target, leader.screenTarget);
        Assert.Null(leader.automaticScreenGroupId);
        Assert.Equal(ControlMode.ScreenTarget, leader.GetEffectiveControlMode());
        Assert.Same(leader, follower.GetControlRoot());
        Assert.Same(leader, leader.GetControlRoot());
        Assert.NotNull(leader.torpedoManeuver);
        Assert.Equal(AutomaticType.Manual, leader.doctrine.GetFireAutomaticType());
        Assert.Equal(170, target.desiredHeadingDeg);
        Assert.Equal(8, target.desiredSpeedKnots);
        Assert.Equal(AutomaticType.Manual, target.doctrine.GetManeuverAutomaticType());
        session.SetFollowTarget(leader.objectId, target.objectId);
        Assert.Null(leader.screenTargetObjectId);
        Assert.Same(target, follower.GetControlRoot());
        session.SetScreenTarget(leader.objectId, target.objectId);
        session.DetachShip(leader.objectId);
        Decide(session.GameState);
        Assert.Equal(ControlMode.Independent, leader.controlMode);
        Assert.Null(leader.screenTargetObjectId);
    }

    [Fact]
    public void ReleasingScreenTargetKeepsTheStandingOrderAndFireControl()
    {
        var session = Start();
        var leader = Ship(session, "Harusame");
        leader.doctrine.fireAutomaticType = new() { isInherited = false, value = AutomaticType.Manual };
        session.SetScreenTarget(leader.objectId, Ship(session, "Mikasa").objectId);
        session.SetTorpedoManeuverOrder(leader.objectId, TorpedoManeuverOrder.Screen);
        session.UseAutomaticScreenTarget(leader.objectId);
        Decide(session.GameState);
        Assert.True(leader.UsesAutomaticManeuver());
        Assert.NotNull(leader.screenTarget);
        Assert.NotNull(leader.automaticScreenGroupId);
        Assert.Equal(TorpedoManeuverOrder.Screen, leader.torpedoManeuver.standingOrder);
        Assert.Equal(AutomaticType.Manual, leader.doctrine.GetFireAutomaticType());
        Assert.Throws<InvalidOperationException>(() => session.UseAutomaticScreenTarget(Ship(session, "Mikasa").objectId));
    }

    [Fact]
    public void InvalidOrdersAndCyclesLeaveExistingScreenIntact()
    {
        var session = Start();
        var leader = Ship(session, "Harusame");
        var mikasa = Ship(session, "Mikasa");
        session.SetScreenTarget(leader.objectId, mikasa.objectId);
        foreach (string name in new[] { "Harusame", "Fubuki", "Kniaz Suvarov" })
            Assert.Throws<InvalidOperationException>(() => session.SetScreenTarget(leader.objectId, Ship(session, name).objectId));
        Assert.Throws<InvalidOperationException>(() => session.SetFollowTarget(mikasa.objectId, leader.objectId));
        Assert.Throws<InvalidOperationException>(() => session.SetScreenTarget(mikasa.objectId, Ship(session, "Fuji").objectId));
        Assert.Same(mikasa, leader.screenTarget);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AFormationMemberInheritsTheLineAndANewDestroyerInheritsTheScreen(bool sunk)
    {
        var session = Start();
        var game = session.GameState;
        var leader = Ship(session, "Harusame");
        var target = Ship(session, "Mikasa");
        var successor = Ship(session, "Shikishima");
        var next = Ship(session, "Fubuki");
        target.speedKnots = 0;
        session.SetScreenTarget(leader.objectId, target.objectId);
        game.ProcessZeroSpeedFormationAdjustment();
        Assert.Same(target, leader.screenTarget);
        var withdrawal = new TorpedoManeuverState { mode = TorpedoManeuver.BreakAway, retryAt = game.scenarioState.dateTime.AddMinutes(8) };
        leader.torpedoManeuver = withdrawal;
        if (sunk) target.mapState = MapState.Destroyed;
        else target.dynamicStatus.maxSpeedKnotsOffset = 4 - target.shipClass.speedKnots;
        leader.mapState = MapState.Destroyed;
        game.ProcessZeroSpeedFormationAdjustment();
        Assert.Equal(ControlMode.Independent, successor.controlMode);
        Assert.Same(successor, Ship(session, "Fuji").GetControlRoot());
        Assert.Same(successor, next.screenTarget);
        Assert.Same(next, Ship(session, "Ariake").GetControlRoot());
        Assert.Same(withdrawal, next.torpedoManeuver);
        Assert.Null(leader.torpedoManeuver);
        Assert.True(next.UsesAutomaticManeuver());
        Decide(game);
        Assert.Equal(withdrawal.retryAt, next.torpedoManeuver.retryAt);
    }

    [Fact]
    public void AutomaticScreenPromotesBeforePlanningEvenWithTwoConsecutiveLosses()
    {
        var session = Start(true);
        var leader = Ship(session, "Harusame");
        var target = Ship(session, "Mikasa");
        leader.AssignScreen(target, automatic: true);
        target.mapState = MapState.Destroyed;
        Ship(session, "Shikishima").mapState = MapState.Destroyed;
        Ship(session, "Asahi (6.6.1904)").position = leader.position.Clone();
        Decide(session.GameState);
        Assert.Same(Ship(session, "Fuji"), leader.screenTarget);
        Assert.Equal(leader.parentObjectId, leader.automaticScreenGroupId);
    }

    [Fact]
    public void NoContactStillScreensAndLosingLastShipReleasesManualOrder()
    {
        var session = Start();
        var leader = Ship(session, "Harusame");
        var target = Ship(session, "Mikasa");
        session.SetScreenTarget(leader.objectId, target.objectId);
        foreach (var ship in session.GameState.shipLogs.Where(s => session.GetSideId(s) != session.GetSideId(target)))
            ship.mapState = MapState.Destroyed;
        Decide(session.GameState);
        Assert.Same(target, leader.screenTarget);
        Assert.Equal(TorpedoManeuver.Screen, leader.torpedoManeuver.mode);
        Assert.False(leader.HasManualRoute());
        foreach (var ship in session.GameState.shipLogs.Where(s => !s.IsTorpedoCraft()))
            ship.mapState = MapState.Destroyed;
        Decide(session.GameState);
        Assert.Equal(ControlMode.Independent, leader.controlMode);
        Assert.False(leader.UsesAutomaticManeuver());
    }

    [Fact]
    public void ScreenReferenceAndAttackTargetSurviveSaveAsSeparateOrders()
    {
        var session = Start();
        var leader = Ship(session, "Harusame");
        var target = Ship(session, "Mikasa");
        var enemy = Ship(session, "Kniaz Suvarov");
        session.SetScreenTarget(leader.objectId, target.objectId);
        leader.torpedoManeuver = new() { mode = TorpedoManeuver.TorpedoAttack, targetId = enemy.objectId };
        var serializer = new XmlSerializer(typeof(NavalGameState));
        using var output = new StringWriter();
        serializer.Serialize(output, session.GameState);
        var saved = (NavalGameState)serializer.Deserialize(new StringReader(output.ToString()));
        var restored = saved.shipLogs.Single(s => s.objectId == leader.objectId);
        Assert.Equal(ControlMode.ScreenTarget, restored.controlMode);
        Assert.Equal(target.objectId, restored.screenTargetObjectId);
        Assert.Equal(enemy.objectId, restored.torpedoManeuver.targetId);
    }

    [Fact]
    public void AutomaticScreenPrefersLocalOobAndStaysBoundAcrossRangeChanges()
    {
        var session = Start(true);
        var boat = Ship(session, "Harusame");
        var sameGroup = Ship(session, "Mikasa");
        ((IShipGroupMember)sameGroup).AttachTo(((IShipGroupMember)boat).GetParentGroup());
        sameGroup.position = Ship(session, "Kniaz Suvarov").position.Clone();
        Decide(session.GameState);
        Assert.Same(sameGroup, boat.screenTarget);
        Assert.Equal(boat.parentObjectId, boat.automaticScreenGroupId);
        var other = Ship(session, "Shikishima");
        ((IShipGroupMember)other).AttachTo(((IShipGroupMember)boat).GetParentGroup());
        other.position = boat.position.Clone();
        Decide(session.GameState);
        Assert.Same(sameGroup, boat.screenTarget);
    }

    [Fact]
    public void CruiserLedDestroyersRemainFollowersUntilGivenAnExplicitScreenOrder()
    {
        var session = Start(true, "RJH - The Battle of Tsushima.scen.xml");
        var escort = Ship(session, "Byedovi");
        var cruiser = Ship(session, "Zhemchug");
        Decide(session.GameState);
        Assert.Same(cruiser, escort.GetControlRoot());
        Assert.Null(escort.screenTarget);
        Assert.Null(escort.torpedoManeuver);
        session.StartBattle(session.RootGroups.Single(g => g.name.english == "Pacific Fleet").objectId);
        session.SetScreenTarget(escort.objectId, cruiser.objectId);
        Decide(session.GameState);
        Assert.Same(escort, escort.GetControlRoot());
        Assert.Same(cruiser, escort.screenTarget);
        Assert.NotNull(escort.torpedoManeuver);
    }
}
