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

    const string PortArthur = "RJH - Torpedo Attack, Port Arthur.scen.xml";

    [Theory]
    [InlineData(PortArthur, 3)]
    [InlineData(FirstNight, 2)]
    [InlineData("SJH - Torpedo Attack Day 2, Weihaiwei.scen.xml", 1)]
    public void PlayerNightRaidsStartWithOrdersWithoutAnExtraClick(string scenario, int count)
    {
        var session = ScenarioFixture.LoadSession(scenario);
        var game = session.GameState;
        var leaders = game.shipLogsOnMap.Where(s => s.torpedoManeuver != null).ToList();
        game.SetFogOfWar(true);
        session.StartBattle(session.GetSideId(leaders.First()));
        Assert.Equal(count, leaders.Count);
        Assert.All(leaders, lead =>
        {
            Assert.True(lead.UsesAutomaticManeuver(), lead.GetMemberName());
            Assert.True(lead.torpedoManeuver.playerDirected);
            Assert.True(lead.torpedoManeuver.independent);
            Assert.Equal(TorpedoMission.IndependentAttack, lead.torpedoManeuver.mission);
            Assert.False(lead.torpedoManeuver.repeatAttack);
            Assert.NotEqual(Mode.Screen, lead.torpedoManeuver.mode);
        });
        var from = leaders.Select(l => l.position.Clone()).ToArray();
        for (int i = 0; i < 30; i++) game.Step(1);
        for (int i = 0; i < leaders.Count; i++)
            Assert.True(MeasureUtils.ApproximateDistanceYards(from[i], leaders[i].position) > 10);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AllParticipationModesPlanEveryRaidBeforeTheFirstStep(bool fog)
    {
        (string name, Mode mode, string target, double heading, double speed)[] Opening(BattleParticipationMode mode, bool defending = false)
        {
            var session = ScenarioFixture.LoadSession(PortArthur);
            var game = session.GameState;
            var lead = Ship(session, "Shirakumo");
            var side = session.GetSideId(lead);
            game.SetFogOfWar(fog);
            if (mode == BattleParticipationMode.Observer) session.StartObserverBattle();
            else if (mode == BattleParticipationMode.RolePlaying) session.StartRolePlayingBattle(lead.parentObjectId);
            else session.StartBattle(defending ? session.RootGroups.Single(r => r.objectId != side).objectId : side);
            var leaders = game.shipLogsOnMap.Where(s => s.torpedoManeuver?.mission == TorpedoMission.IndependentAttack).ToArray();
            Assert.Equal(3, leaders.Length);
            return leaders.Select(s =>
            {
                var state = s.torpedoManeuver;
                Assert.True(state.independent);
                Assert.NotEqual(Mode.Screen, state.mode);
                Assert.Equal(session.IsPlayerShip(s), state.playerDirected);
                return (s.namedShip.name.english, state.mode, state.targetId, s.desiredHeadingDeg, s.desiredSpeedKnots);
            }).ToArray();
        }
        var expected = Opening(BattleParticipationMode.FleetCommand);
        Assert.Equal(expected, Opening(BattleParticipationMode.Observer));
        Assert.Equal(expected, Opening(BattleParticipationMode.FleetCommand, true));
        Assert.Equal(expected, Opening(BattleParticipationMode.RolePlaying));
    }

    [Fact]
    public void ResumingDoesNotReplanAnActiveRaid()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var lead = Ship(session, "Shirakumo");
        lead.desiredHeadingDeg = 123;
        lead.desiredSpeedKnots = 7;
        var plan = lead.torpedoManeuver;
        plan.routeIndex = 1;
        plan.mode = Mode.Regroup;
        session.StartObserverBattle(initializeRaids: false);
        Assert.Same(plan, lead.torpedoManeuver);
        Assert.Equal(1, plan.routeIndex);
        Assert.Equal(Mode.Regroup, plan.mode);
        Assert.Equal(123, lead.desiredHeadingDeg);
        Assert.Equal(7, lead.desiredSpeedKnots);
    }

    [Fact]
    public void HelmWaypointsLeaveThePausedAttackRouteIntact()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var lead = Ship(session, "Usugumo");
        session.StartBattle(session.GetSideId(lead));
        var plan = lead.torpedoManeuver;
        var attackPoint = plan.missionRoute.Single();
        session.AppendWaypoint(lead.objectId, Point(lead, 0, 2000));
        session.AppendWaypoint(lead.objectId, Point(lead, 90, 3000));
        Assert.Equal(2, lead.manualRoute.Count);
        Assert.Same(plan, lead.pausedTorpedoManeuver);
        Assert.Null(lead.torpedoManeuver);
        Assert.Same(attackPoint, Assert.Single(plan.missionRoute));
        session.SetTorpedoDivisionAi(lead.objectId, true);
        Assert.Empty(lead.manualRoute);
        Assert.Same(plan, lead.torpedoManeuver);
        Assert.Same(attackPoint, Assert.Single(plan.missionRoute));
    }

    [Fact]
    public void DirectHelmParksTheRouteAcrossTicksAndResumesWithoutRestarting()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var lead = Ship(session, "Usugumo");
        var game = session.GameState;
        session.StartBattle(session.GetSideId(lead));
        var id = lead.objectId;
        var state = lead.torpedoManeuver;
        var first = state.missionRoute.Single();
        var second = Point(lead, 90, 4000);
        var exit = state.withdrawalPoint;
        var area = state.objectivePosition;
        state.missionRoute.Add(second);
        state.routeIndex = 1;
        session.SetDesiredSpeed(id, 12);
        session.SetDesiredHeading(id, 133);
        Assert.False(lead.UsesAutomaticManeuver());
        Assert.Null(lead.GetTorpedoOrders());
        Assert.Same(state, lead.pausedTorpedoManeuver);
        for (int i = 0; i < 15; i++) game.Step(1);
        Assert.Equal(133, lead.desiredHeadingDeg);
        Assert.Equal(12, lead.desiredSpeedKnots);
        Assert.True(Ship(session, "Shirakumo").UsesAutomaticManeuver());
        session.SetTorpedoDivisionAi(id, true);
        Assert.Same(state, lead.torpedoManeuver);
        Assert.Null(lead.pausedTorpedoManeuver);
        Assert.True(lead.UsesAutomaticManeuver());
        Assert.Equal(1, state.routeIndex);
        Assert.Same(first, state.missionRoute[0]);
        Assert.Same(second, state.missionRoute[1]);
        Assert.Same(area, state.objectivePosition);
        Assert.Same(exit, state.withdrawalPoint);
        Assert.False(state.repeatAttack);
        Assert.NotEqual(133, lead.desiredHeadingDeg);
        session.IssueIndependentCourseOrder(id, first.LatDeg, first.LonDeg);
        Assert.Same(state, lead.pausedTorpedoManeuver);
        session.SetTorpedoMission(id, state.mission, area, lead.position, state.missionRoute, false,
            exit, state.withdrawalCourseDeg, preservePause: true);
        Assert.False(lead.UsesAutomaticManeuver());
        Assert.NotNull(state.rallyPosition);
        session.SetTorpedoDivisionAi(id, true);
        Assert.Equal(1, lead.torpedoManeuver.routeIndex);
    }

    [Fact]
    public void RoleCommandActivatesRaidAndResumeRespectsAnExplicitPause()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var lead = Ship(session, "Usugumo");
        session.StartRolePlayingBattle(lead.parentObjectId);
        Assert.True(lead.UsesAutomaticManeuver());
        Assert.True(lead.torpedoManeuver.playerDirected);
        Assert.False(Ship(session, "Shirakumo").torpedoManeuver.playerDirected);
        session.SetTorpedoDivisionAi(lead.objectId, false);
        var serializer = new XmlSerializer(typeof(ShipLog));
        using var text = new StringWriter();
        serializer.Serialize(text, lead);
        var loaded = (ShipLog)serializer.Deserialize(new StringReader(text.ToString()));
        Assert.NotNull(loaded.pausedTorpedoManeuver.objectivePosition);
        Assert.Single(loaded.pausedTorpedoManeuver.missionRoute);
        Assert.Null(loaded.torpedoManeuver);
        session.StartBattle(session.GetSideId(lead), initializeDoctrine: false);
        Assert.False(lead.UsesAutomaticManeuver());
        session.DelegateToAi();
        Assert.True(lead.UsesAutomaticManeuver());
        Assert.Equal(TorpedoMission.IndependentAttack, lead.torpedoManeuver.mission);
    }

    [Fact]
    public void ManualPauseFollowsTheNewLeaderAndExplicitOrdersReenableTheDivision()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var lead = Ship(session, "Usugumo");
        var game = session.GameState;
        session.StartBattle(session.GetSideId(lead));
        var next = game.shipLogsOnMap.First(s => s.GetControlPredecessorOnMap() == lead);
        session.SetTorpedoDivisionAi(lead.objectId, false);
        var plan = lead.pausedTorpedoManeuver;
        lead.mapState = MapState.Destroyed;
        game.ProcessZeroSpeedFormationAdjustment();
        Assert.Same(plan, next.pausedTorpedoManeuver);
        Assert.False(next.UsesAutomaticManeuver());
        Assert.Null(lead.TorpedoPlan);
        session.SetTorpedoManeuverOrder(next.objectId, Order.Automatic);
        Assert.Same(plan, next.torpedoManeuver);
        Assert.True(next.UsesAutomaticManeuver());
        Assert.NotNull(next.torpedoManeuver.objectivePosition);
    }

    [Fact]
    public void SightedTargetWaitsForBothWaypointsAcrossFogChangesAndSave()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var game = session.GameState;
        var lead = Ship(session, "Shirakumo");
        var target = Ship(session, "Poltava");
        game.SetFogOfWar(true);
        session.StartBattle(session.GetSideId(lead));
        foreach (var ship in game.shipLogsOnMap.Where(s => s != lead && s != target).ToList())
            ship.mapState = MapState.NotDeployed;
        target.position = Point(lead, 0, 3500);
        var first = Point(lead, 90, 1600);
        var last = Point(lead, 45, 2000);
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack, target.position,
            route: new[] { first, last }, repeatAttack: false);
        var plan = lead.torpedoManeuver;
        Assert.Equal(Mode.Search, plan.mode);
        Assert.InRange(lead.desiredHeadingDeg, 89, 91);

        game.SetFogOfWar(false);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(Mode.PrepareAttack, plan.mode);
        Assert.Equal(target.objectId, plan.targetId);
        Assert.InRange(lead.desiredHeadingDeg, 89, 91);
        Assert.False(plan.sortieStarted);
        // Crossing the circle between helm decisions advances just one leg.
        lead.position = Point(lead, 90, 1200);
        game.Step(1);
        Assert.Equal(1, plan.routeIndex);
        Assert.Equal(Mode.PrepareAttack, plan.mode);
        plan = RoundTrip(lead);
        Assert.Same(plan.missionRoute[1], plan.NextAttackWaypoint);
        lead.position = last.Clone();
        game.Step(1);
        Assert.Equal(2, plan.routeIndex);
        Assert.Null(plan.NextAttackWaypoint);
        Assert.Equal(Mode.TorpedoAttack, plan.mode);
        Assert.True(plan.sortieStarted);
    }

    [Fact]
    public void EarlyAutomaticAttackRequiresAnExcellentShotInArcRightNow()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var game = session.GameState;
        var lead = Ship(session, "Shirakumo");
        var target = Ship(session, "Poltava");
        game.SetFogOfWar(false);
        session.StartBattle(session.GetSideId(lead));
        foreach (var ship in game.shipLogsOnMap.Where(s => s != lead && s != target).ToList())
            ship.mapState = MapState.NotDeployed;
        lead.headingDeg = 0;
        target.position = Point(lead, 90, 1200);
        target.speedKnots = 0;
        var plan = lead.torpedoManeuver;
        game.ReplanTorpedoDivision(lead);
        // This shot passes the normal threshold but cannot cancel the leg.
        using (var context = TorpedoAttackContext.Begin())
        {
            var best = TorpedoFireEvaluation.BestEligible(lead.torpedoSectorStatus.mountStatus.SelectMany(
                m => TorpedoFireEvaluation.Evaluate(lead, target, m, context)));
            Assert.NotNull(best);
            Assert.True(best.Score < TorpedoFirePolicy.ReserveThreshold);
        }
        Assert.Equal(Mode.PrepareAttack, plan.mode);
        target.position = Point(lead, 0, 500);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(Mode.PrepareAttack, plan.mode);
        Assert.NotNull(plan.NextAttackWaypoint);

        target.position = Point(lead, 90, 500);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(Mode.TorpedoAttack, plan.mode);
        Assert.Equal(0, plan.routeIndex);
        Assert.Null(plan.NextAttackWaypoint);
        game.Step(1);
        Assert.Contains(game.launchedTorpedos, t => t.shooterId == lead.objectId && t.desiredTargetObjectId == target.objectId);
    }

    [Fact]
    public void SearchAvoidsAPicketOnTheLegWithoutAbandoningIt()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var game = session.GameState;
        var lead = Ship(session, "Shirakumo");
        var picket = Ship(session, "Rastoropni");
        game.SetFogOfWar(false);
        session.StartBattle(session.GetSideId(lead));
        foreach (var ship in game.shipLogsOnMap.Where(s => s != picket && session.GetSideId(s) != session.GetSideId(lead)).ToList())
            ship.mapState = MapState.NotDeployed;

        lead.headingDeg = 0;
        lead.speedKnots = 16;
        picket.position = Point(lead, 0, 900);
        picket.speedKnots = 0;
        game.ReplanTorpedoDivision(lead);
        var plan = lead.torpedoManeuver;
        Assert.Equal(Mode.Search, plan.mode);
        Assert.Null(plan.targetId);
        Assert.Equal(0, plan.routeIndex);
        Assert.InRange(MeasureUtils.GetPositiveAngleDifference(0, lead.desiredHeadingDeg), 4, 46);

        picket.mapState = MapState.NotDeployed;
        game.ReplanTorpedoDivision(lead);
        Assert.Same(plan.missionRoute[0], plan.NextAttackWaypoint);
        Assert.InRange(MeasureUtils.GetPositiveAngleDifference(0, lead.desiredHeadingDeg), 0, 1);
    }

    [Fact]
    public void StandingPreparationKeepsTheLegButExplicitAttackAndWithdrawalOverrideIt()
    {
        var session = ScenarioFixture.LoadSession(PortArthur);
        var game = session.GameState;
        var lead = Ship(session, "Shirakumo");
        var target = Ship(session, "Poltava");
        game.SetFogOfWar(false);
        session.StartBattle(session.GetSideId(lead));
        session.SetTorpedoManeuverOrder(lead.objectId, Order.PrepareAttack, target.objectId);
        var plan = lead.torpedoManeuver;
        Assert.Same(plan.missionRoute[0], plan.NextAttackWaypoint);
        Assert.Equal(Mode.PrepareAttack, plan.mode);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack);
        Assert.Equal(Mode.TorpedoAttack, plan.mode);
        Assert.Equal(target.objectId, plan.targetId);
        Assert.Null(plan.NextAttackWaypoint);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.BreakAway);
        Assert.Equal(Mode.BreakAway, plan.mode);
        Assert.Null(plan.NextAttackWaypoint);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Withdraw);
        lead.position = plan.missionRoute[0].Clone();
        game.ReplanTorpedoDivision(lead);
        Assert.Null(plan.NextAttackWaypoint);
        Assert.Equal(0, plan.routeIndex);
        Assert.Equal(Mode.Withdraw, plan.mode);
    }

    [Fact]
    public void PortArthurColumnsApproachDifferentSectorsAndLaunchAtLocalAlternatives()
    {
        var session = ScenarioFixture.LoadSession("RJH - Torpedo Attack, Port Arthur.scen.xml");
        var game = session.GameState;
        game.SetFogOfWar(false);
        session.StartObserverBattle();
        RandomUtils.SetSeed(12345);
        var leaders = game.shipLogsOnMap.Where(s => s.torpedoManeuver?.mission == TorpedoMission.IndependentAttack).ToList();
        var boats = game.shipLogsOnMap.Where(s => leaders.Contains(s.GetControlRoot())).ToDictionary(s => s.objectId);
        var primaries = new Dictionary<ShipLog, string>();
        var closestWaypoint = leaders.ToDictionary(s => s, _ => double.PositiveInfinity);

        var firingColumns = new HashSet<ShipLog>();
        bool split = false;
        game.TorpedoLaunched += e =>
        {
            if (!boats.TryGetValue(e.ShooterId, out var boat)) return;
            firingColumns.Add(boat.GetControlRoot());
            var orders = boat.GetTorpedoOrders();
            var fired = game.launchedTorpedos.Last();
            Assert.Equal(orders.DirectedTorpedoTargetFor(boat.objectId), fired.desiredTargetObjectId);
            if (fired.desiredTargetObjectId != orders.targetId) split = true;
        };
        // A deep objective puts the outer cruiser across the approach.
        // Check the separation even when the fixture has collisions disabled.
        var wing = Ship(session, "Shinonome");
        var cruiser = Ship(session, "Novik");
        double closest = double.PositiveInfinity;
        // Columns now start their runs at different points in time. Check
        // each transition, not a common clock time or the return passage.
        for (int i = 0; i < 1800; i++)
        {
            foreach (var leader in leaders)
            {
                if (primaries.ContainsKey(leader)) continue;
                var plan = leader.torpedoManeuver;
                closestWaypoint[leader] = Math.Min(closestWaypoint[leader],
                    MeasureUtils.ApproximateDistanceYards(leader.position, plan.missionRoute[0]));
                if (plan.mode != Mode.TorpedoAttack) continue;
                Assert.Equal(1, plan.routeIndex);
                Assert.True(closestWaypoint[leader] <= 450, leader.GetMemberName());
                Assert.NotNull(plan.targetId);
                primaries.Add(leader, plan.targetId);
                Assert.NotEmpty(plan.boatAims);
                var restored = RoundTrip(leader);
                Assert.All(plan.boatAims, a => Assert.Equal(a.targetId, restored.DirectedTorpedoTargetFor(a.boatId)));
            }
            game.Step(1);
            closest = Math.Min(closest, MeasureUtils.ApproximateDistanceYards(wing.position, cruiser.position));
            if (leaders.All(l => l.torpedoManeuver.mode is Mode.BreakAway or Mode.Withdraw)) break;
        }
        Assert.Equal(3, primaries.Count);
        Assert.True(primaries.Values.Distinct().Count() >= 2);
        Assert.True(closest > (wing.GetLengthFoot() + cruiser.GetLengthFoot()) * MeasureUtils.footToYard / 2);
        Assert.True(split);
        // All three columns, including Shirakumo on the outside, must
        // obtain a real launch rather than merely entering attack mode.
        Assert.All(leaders, l => Assert.Contains(l, firingColumns));
        Assert.All(leaders, l => Assert.Empty(l.torpedoManeuver.boatAims));
    }

    [Fact]
    public void SearchBeginsWithoutContactAndNavigationSurvivesSaveAndOrders()
    {
        var session = ScenarioFixture.LoadSession(FirstNight);
        var leader = Ship(session, "TB 21");
        var game = session.GameState;
        game.SetFogOfWar(true);
        session.StartObserverBattle();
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
