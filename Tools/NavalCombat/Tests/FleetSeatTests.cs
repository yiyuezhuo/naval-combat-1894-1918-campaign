using NavalCombat.Application;
using NavalCombatCore;
using static NavalCombat.Application.FleetController;

namespace NavalCombat.Tests;

public sealed class FleetSeatTests
{
    static BattleSession Start(FleetController first, FleetController second, bool fog = true)
    {
        var s = ScenarioFixture.LoadSession();
        s.GameState.SetFogOfWar(fog);
        s.StartFleetBattle([new(s.RootGroups.First().objectId, first), new(s.RootGroups.Last().objectId, second)]);
        return s;
    }

    static void Finish(BattleSession s)
    {
        for (int i = 0; i < 6 && s.ResolvingTurn; i++) s.AdvanceWallClock(60);
        Assert.False(s.ResolvingTurn);
        Assert.Equal(SimulationSpeed.Paused, s.Speed);
        Assert.Equal(BattlePhase.Running, s.Phase);
    }

    [Fact]
    public void AgentsPlanIndependentlyThenShareOneClockAndSeparateReports()
    {
        var s = Start(Agent, Agent);
        var a = s.GetAgentCommands(s.RootGroups[0].objectId);
        var b = s.GetAgentCommands(s.RootGroups[1].objectId);
        var first = a.GetSituation();
        var second = b.GetSituation();
        var id = first.Friendly.First().Track.Id;
        Assert.True(first.Fog && second.Fog);
        Assert.True(first.OrdersOpen && second.OrdersOpen);
        Assert.Equal(Agent, first.Controller);
        Assert.DoesNotContain(second.Friendly, x => x.Track.Id == id);
        Assert.Throws<InvalidOperationException>(() => b.GetShipDetail(id));
        Assert.False(b.ValidateOrders(first.Time, [new(BattleOrderKind.Course, id, Heading: 100, Knots: 10)]).Single().Valid);
        Assert.Throws<InvalidOperationException>(() => s.IssueIndependentOrder(id, 210, 12));
        Assert.True(a.SubmitOrders(first.Time, [new(BattleOrderKind.Course, id, Heading: 100, Knots: 10)]).Single().Applied);
        a.EndTurn(first.Time);
        Assert.True(a.GetSituation().Ready);
        Assert.False(a.GetSituation().OrdersOpen);
        Assert.True(b.GetSituation().OrdersOpen);
        Assert.Throws<InvalidOperationException>(() => a.EndTurn(first.Time));
        Assert.Throws<InvalidOperationException>(() => a.SubmitOrders(first.Time, []));
        s.RunForMinutes(1);
        s.SetSimulationSpeed(SimulationSpeed.Accelerated);
        s.AdvanceWallClock(60);
        Assert.Equal(first.Time, b.GetSituation().Time);
        b.EndTurn(first.Time);
        Assert.True(s.ResolvingTurn);
        s.AdvanceWallClock(0.5);
        s.TogglePause();
        Assert.True(s.ResolvingTurn);
        Assert.True(b.GetSituation().Resolving);
        Assert.False(b.GetSituation().OrdersOpen);
        Assert.Throws<InvalidOperationException>(() => b.EndTurn(b.GetSituation().Time));
        s.SetSimulationSpeed(SimulationSpeed.Accelerated);
        Finish(s);
        foreach (var port in new[] { a, b })
        {
            var report = port.GetTurnEvents();
            Assert.Equal(first.Time, report.Start);
            Assert.Equal(first.Time.AddMinutes(2), report.End);
            Assert.True(port.GetSituation().OrdersOpen);
            Assert.False(port.GetSituation().Ready);
            var own = port == a ? first : second;
            Assert.All(report.FriendlyChanges, x => Assert.Contains(own.Friendly, f => f.Track.Id == x.Id));
            Assert.Throws<InvalidOperationException>(() => port.EndTurn(first.Time));
        }
        b.EndTurn(b.GetSituation().Time);
        a.EndTurn(a.GetSituation().Time);
        Finish(s);
        Assert.Equal(first.Time.AddMinutes(4), a.GetTurnEvents().End);
        s.ReturnToScenarioSelection();
        Assert.Throws<InvalidOperationException>(() => a.GetSituation());
    }

    [Fact]
    public void HumanHandoffLocksPreviousSeatAndAgentTakeoverRevokesPort()
    {
        var s = Start(Human, Agent);
        var a = s.HumanCommands;
        var id = s.RootGroups.Last().objectId;
        var b = s.GetAgentCommands(id);
        var at = a.GetSituation().Time;
        a.EndTurn(at);
        Assert.False(s.HumanCanPlan);
        Assert.Throws<InvalidOperationException>(() => s.EndTurn(at));
        s.TakeOverAgent(id);
        Assert.True(s.HumanCanPlan);
        Assert.Throws<InvalidOperationException>(() => a.GetSituation());
        Assert.Throws<InvalidOperationException>(() => b.GetSituation());
        Assert.Equal(id, s.HumanCommands.GetSituation().SideId);
        s.EndTurn(at);
        Finish(s);
        Assert.Equal(s.RootGroups.First().objectId, s.PlayerRootGroupId);
        Assert.Equal(at.AddMinutes(2), s.GetTurnEvents().End);
        s.EndTurn(at.AddMinutes(2));
        Assert.Equal(id, s.PlayerRootGroupId);
        Assert.Equal(at.AddMinutes(2), s.GetTurnEvents().End);
    }

    [Fact]
    public void BuiltInFleetDoesNotBlockAndAllAiKeepsObserverControls()
    {
        var s = Start(Agent, BuiltInAI);
        var agent = s.GetAgentCommands(s.RootGroups.First().objectId);
        Assert.Throws<InvalidOperationException>(() => s.GetAgentCommands(s.RootGroups.Last().objectId));
        Assert.Equal(AutomaticType.Automatic, s.RootGroups.Last().doctrine.GetManeuverAutomaticType());
        agent.EndTurn(agent.GetSituation().Time);
        Finish(s);
        var observer = Start(BuiltInAI, BuiltInAI);
        Assert.True(observer.IsObserverMode);
        Assert.False(observer.UsesFleetTurns);
        observer.TogglePause();
        Assert.NotEqual(SimulationSpeed.Paused, observer.Speed);
    }

    [Fact]
    public void LostTrackExtrapolatesFromObservedMotionUntilReacquired()
    {
        var s = ScenarioFixture.LoadSession();
        var own = s.RootGroups.First().Walk<ShipLog>().First(x => x.IsOnMap());
        var enemy = s.RootGroups.Last().Walk<ShipLog>().First(x => x.IsOnMap());
        foreach (var x in s.GameState.shipLogsOnMap.Where(x => x != own && x != enemy))
            x.mapState = MapState.NotDeployed;
        own.position = new LatLon(35, 130);
        enemy.position = new LatLon(35, 130.01);
        enemy.headingDeg = 90;
        enemy.speedKnots = 15;
        s.GameState.SetFogOfWar(true);
        s.StartFleetBattle(s.RootGroups.Select(x => new FleetSeat(x.objectId, Agent)).ToArray());
        var a = s.GetAgentCommands(s.RootGroups.First().objectId);
        var at = a.GetSituation().Time;
        Assert.Empty(a.GetContactMemory());
        enemy.position = new LatLon(37, 132);
        enemy.headingDeg = 285;
        enemy.speedKnots = 2;
        s.GameState.scenarioState.dateTime = at.AddMinutes(2);
        s.GameState.RefreshVisualContacts();
        Assert.Empty(a.GetSituation().Contacts);
        var lost = Assert.Single(a.GetContactMemory());
        Assert.Equal(at, lost.LastSeen);
        Assert.Equal(120, lost.AgeSeconds);
        Assert.Equal(90, lost.LastKnown.Heading);
        Assert.Equal(15, lost.LastKnown.Knots);
        Assert.InRange(lost.EstimatedLongitude, 130.019, 130.021);
        Assert.False(a.ValidateOrders(a.GetSituation().Time,
            [new(BattleOrderKind.AttackConstraint, own.objectId, enemy.objectId)]).Single().Valid);
        enemy.position = own.position.Clone();
        s.GameState.RefreshVisualContacts();
        Assert.Empty(a.GetContactMemory());
        Assert.Equal(285, Assert.Single(a.GetSituation().Contacts).Track.Heading);
    }

    [Fact]
    public void JutlandDeploysSixDivisionsThenDetachesAndRelievesTheLeader()
    {
        var s = ScenarioFixture.LoadSession("WWH - Jutland - The Battle Fleets Engage.scen.xml");
        var uk = s.RootGroups.First(x => x.Walk<ShipLog>().Any(y => y.namedShip.name.english == "Iron Duke"));
        s.StartFleetBattle(s.RootGroups.Select(x => new FleetSeat(x.objectId, x == uk ? Agent : BuiltInAI)).ToArray());
        var api = s.GetAgentCommands(uk.objectId);
        var view = api.GetSituation();
        string Id(string name) => view.Friendly.Single(x => x.Track.Name == name).Track.Id;
        var heads = new[] { "King George V", "Orion", "Iron Duke", "Benbow", "Colossus", "Marlborough" }.Select(Id).ToArray();
        var deploy = new FormationOrder(FormationAction.DeployLine, heads, 550);
        Assert.False(api.SubmitFormation(view.Time, deploy with { ShipIds = [heads[0], heads[0]] }).Valid);
        Assert.Equal(24, api.ValidateFormation(view.Time, deploy).Line.Length);
        Assert.Equal(4, api.GetFormation(heads[0]).Length);
        var line = api.SubmitFormation(view.Time, deploy);
        Assert.True(line.Applied, line.Reason);
        Assert.Equal(24, api.GetFormation(heads[0]).Length);
        Assert.NotEmpty(api.GetCommandReview().Stragglers);
        var detach = api.SubmitFormation(view.Time, new(FormationAction.Detach, [Id("Ajax")], 550));
        Assert.True(detach.Applied, detach.Reason);
        Assert.Equal(23, detach.Line.Length);
        Assert.Equal(heads[0], api.GetFormation().Single(x => x.ShipId == Id("Centurion")).ReferenceId);
        var leader = s.GameState.shipLogsOnMap.Single(x => x.objectId == heads[0]);
        leader.damagePoint = leader.shipClass.damagePoint * 0.6;
        var reform = api.SubmitFormation(view.Time, new(FormationAction.Regroup, [heads[0]], 500, DamageLimitPercent: 50));
        Assert.True(reform.Applied, reform.Reason);
        Assert.Equal(heads[0], Assert.Single(reform.Detached));
        Assert.Equal(Id("Centurion"), reform.Line.First());
        Assert.Equal(22, api.GetFormation(reform.Line[0]).Length);
        Assert.Single(api.GetFormation(heads[0]));
    }
}
