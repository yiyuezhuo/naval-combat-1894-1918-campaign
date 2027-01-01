using NavalCombat.Application;
using NavalCombatCore;
using Newtonsoft.Json.Linq;
using static NavalCombat.Application.FleetController;

namespace NavalCombat.Tests;

public sealed class AgentTurnTests
{
    sealed class Stub(Func<JObject, CancellationToken, Task<string>> respond) : IFleetAgent
    {
        public int Calls;
        public bool Disposed;
        public CancellationToken Token;
        public JObject Request;
        public Task<string> DecideAsync(string input, CancellationToken token)
        {
            Token = token;
            Request = JObject.Parse(input);
            Interlocked.Increment(ref Calls);
            return respond(Request, token);
        }
        public void Dispose() => Disposed = true;
    }

    static BattleSession Setup(FleetController other = BuiltInAI)
    {
        var s = ScenarioFixture.LoadSession();
        s.GameState.SetFogOfWar(true);
        s.StartFleetBattle([new(s.RootGroups.First().objectId, Agent), new(s.RootGroups.Last().objectId, other)]);
        return s;
    }

    static void Pump(AgentTurnRunner runner)
    {
        runner.Tick();
        Assert.True(SpinWait.SpinUntil(() =>
        {
            runner.Tick();
            return runner.State != AgentTurnState.Thinking;
        }, 5000));
    }

    static string Decision(JObject request, string orders) =>
        "{\"requestId\":\"" + request["requestId"] + "\",\"orders\":[" + orders + "]}";

    const string Move = """{"kind":"Course","shipId":"F1","heading":83,"knots":10}""";

    [Fact]
    public void OneRequestPerWindowAndPrivateObservationAcrossTwoSeats()
    {
        var s = Setup(Agent);
        var a = s.FleetSeats[0].SideId;
        var b = s.FleetSeats[1].SideId;
        var api = s.GetAgentCommands(a);
        var first = api.GetSituation();
        var pending = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var client = new Stub((_, _) => pending.Task);
        using var runner = new AgentTurnRunner(s, a, client);
        runner.Tick();
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref client.Calls) == 1, 3000));
        for (int i = 0; i < 10; i++) runner.Tick();
        Assert.Equal(1, client.Calls);
        Assert.Equal("naval.turn.v1", (string)client.Request["protocol"]);
        Assert.True((bool)client.Request["fog"]);
        Assert.Equal(first.Friendly.Length, client.Request["friendly"].Count());
        Assert.Equal(first.Contacts.Length, client.Request["contacts"].Count());
        Assert.DoesNotContain(a, client.Request.ToString());
        Assert.DoesNotContain(b, client.Request.ToString());
        Assert.Equal("F1", (string)client.Request["friendly"][0][0]);
        pending.SetResult(Decision(client.Request, Move));
        Pump(runner);
        Assert.True(api.GetSituation().Ready);
        Assert.Equal(83, api.GetSituation().Friendly.First().OrderedHeading);
        Assert.Equal(SimulationSpeed.Paused, s.Speed);
        runner.Tick();
        Assert.Equal(1, client.Calls);
        s.GetAgentCommands(b).EndTurn(first.Time);
        for (int i = 0; i < 4 && s.ResolvingTurn; i++) s.AdvanceWallClock(60);
        Assert.Equal(first.Time.AddMinutes(2), api.GetSituation().Time);
        // Returning the old, previously accepted response at the next timestamp must not commit.
        Pump(runner);
        Assert.Equal(AgentTurnState.Failed, runner.State);
        Assert.Equal(2, client.Calls);
        Assert.NotNull(client.Request["lastTurn"]);
        Assert.True(api.GetSituation().OrdersOpen);
    }

    [Theory]
    [InlineData("""{"kind":"Course","shipId":"E1","heading":2,"knots":3}""")]
    [InlineData("""{"kind":"Follow","shipId":"F2","targetId":"F999"}""")]
    [InlineData("""{"kind":"Course","shipId":"F2","heading":400,"knots":3}""")]
    [InlineData("""{"kind":"Course","shipId":"F2","knots":1,"heading":NaN}""")]
    [InlineData("""{"kind":"Course","shipId":"F2","knots":1,"heading":1,"heading":2}""")]
    [InlineData("""{"kind":"Other","shipId":"F2"}""")]
    [InlineData("""{"kind":"ClearConstraint","shipId":"F1","script":"bad"}""")]
    public void RejectsWholeDecisionThenAllowsExplicitRecovery(string invalid)
    {
        var s = Setup();
        var id = s.FleetSeats[0].SideId;
        var api = s.GetAgentCommands(id);
        double heading = api.GetSituation().Friendly[0].OrderedHeading;
        var client = new Stub((input, _) => Task.FromResult(Decision(input, Move + "," + invalid)));
        using var runner = new AgentTurnRunner(s, id, client);
        Pump(runner);
        Assert.Equal(AgentTurnState.Failed, runner.State);
        Assert.Equal(heading, api.GetSituation().Friendly[0].OrderedHeading);
        Assert.True(api.GetSituation().OrdersOpen);
        runner.Tick();
        Assert.Equal(1, client.Calls);
        runner.KeepOrders();
        Assert.True(s.ResolvingTurn);
    }

    [Fact]
    public void TwoIndependentRequestsUseOneBarrierAndCancelledRequestsCannotCommit()
    {
        var s = Setup(Agent);
        var first = s.FleetSeats.First().SideId;
        var second = s.FleetSeats.Last().SideId;
        var block = new TaskCompletionSource<string>();
        var slow = new Stub((_, _) => block.Task);
        var fast = new Stub((view, _) => Task.FromResult(Decision(view, "")));
        using var a = new AgentTurnRunner(s, first, slow);
        using var b = new AgentTurnRunner(s, second, fast);
        a.Tick();
        Pump(b);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref slow.Calls) == 1, 3000));
        Assert.NotEqual((string)slow.Request["requestId"], (string)fast.Request["requestId"]);
        Assert.NotEqual((string)slow.Request["fleet"], (string)fast.Request["fleet"]);
        Assert.True(s.FleetSeats.Last().Ready);
        Assert.False(s.ResolvingTurn);
        a.CancelPending();
        Assert.True(slow.Token.IsCancellationRequested);
        Assert.Equal(AgentTurnState.Idle, a.State);
        block.SetResult(Decision(slow.Request, Move));
        Assert.True(s.GetAgentCommands(first).GetSituation().OrdersOpen);
        Assert.False(s.ResolvingTurn);
    }

    [Fact]
    public void JutlandJsonDeploysLineAndSteersOnlyTheLeader()
    {
        var s = ScenarioFixture.LoadSession("WWH - Jutland - The Battle Fleets Engage.scen.xml");
        var uk = s.RootGroups.Single(x => x.Walk<ShipLog>().Any(y => y.namedShip.name.english == "Iron Duke"));
        s.GameState.SetFogOfWar(true);
        s.StartFleetBattle(s.RootGroups.Select(x => new FleetSeat(x.objectId, x == uk ? Agent : Human)).ToArray());
        var client = new Stub((input, _) =>
        {
            var leaders = input["friendly"].Where(x => (string)x[2] == "BB" && (bool)x[10]).Take(6).ToArray();
            var reply = new JObject
            {
                ["requestId"] = input["requestId"],
                ["intent"] = "Deploy east.",
                ["formation"] = new JObject
                {
                    ["action"] = "DeployLine",
                    ["shipIds"] = new JArray(leaders.Select(x => x[0])),
                    ["spacingYards"] = 550
                },
                ["orders"] = new JArray(JObject.Parse(Move))
            };
            return Task.FromResult(reply.ToString());
        });
        using var runner = new AgentTurnRunner(s, uk.objectId, client);
        Pump(runner);
        Assert.Equal(AgentTurnState.Committed, runner.State);
        Assert.Equal("Deploy east.", runner.LastIntent);
        var api = s.GetAgentCommands(uk.objectId);
        Assert.Equal(24, api.GetFormation(api.GetSituation().Friendly.First().Track.Id).Length);
        Assert.Equal(83, api.GetSituation().Friendly.First().OrderedHeading);
        Assert.True(s.HumanCanPlan);
    }

    [Fact]
    public void TimeoutCancelsAndLateCompletionCannotReplaceRetry()
    {
        var s = Setup();
        var id = s.FleetSeats[0].SideId;
        int attempt = 0;
        var slow = new TaskCompletionSource<string>();
        var client = new Stub((input, _) => ++attempt == 1 ? slow.Task : Task.FromResult(Decision(input, "")));
        using var runner = new AgentTurnRunner(s, id, client, 1);
        Pump(runner);
        Assert.Equal(AgentTurnState.Failed, runner.State);
        Assert.True(client.Token.IsCancellationRequested);
        var oldReply = Decision(client.Request, Move);
        runner.Retry();
        Pump(runner);
        Assert.True(s.ResolvingTurn);
        var api = s.GetAgentCommands(id);
        var current = api.GetSituation().Friendly[0].OrderedHeading;
        slow.SetResult(oldReply);
        runner.Tick();
        Assert.Equal(current, api.GetSituation().Friendly[0].OrderedHeading);
    }

    [Fact]
    public void TakeoverRevokesPendingJobAndFailureCanKeepOrdersWithoutLeakingErrors()
    {
        var s = Setup(Agent);
        var id = s.FleetSeats[0].SideId;
        var other = s.FleetSeats[1].SideId;
        var slow = new TaskCompletionSource<string>();
        var client = new Stub((_, _) => slow.Task);
        using var a = new AgentTurnRunner(s, id, client);
        using var b = new AgentTurnRunner(s, other, new Stub((_, _) => throw new Exception("secret")),
            policy: AgentFailurePolicy.KeepOrders);
        a.Tick();
        Pump(b);
        Assert.DoesNotContain("secret", b.LastResult);
        Assert.True(s.FleetSeats[1].Ready);
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref client.Calls) == 1, 3000));
        s.TakeOverAgent(id);
        slow.SetResult(Decision(client.Request, Move));
        a.Tick();
        Assert.True(client.Disposed);
        Assert.True(s.HumanCanPlan);
        Assert.False(s.ResolvingTurn);
    }

    [Fact]
    public void HiddenShipsAreAbsentAndChangingVisibilityInvalidatesInflightDecision()
    {
        var s = ScenarioFixture.LoadSession();
        var first = s.RootGroups.First();
        var last = s.RootGroups.Last();
        foreach (var x in first.Walk<ShipLog>()) x.position = new LatLon(35, 130);
        foreach (var x in last.Walk<ShipLog>()) x.position = new LatLon(37, 132);
        s.GameState.SetFogOfWar(true);
        s.StartFleetBattle([new(first.objectId, Agent), new(last.objectId, BuiltInAI)]);
        var client = new Stub((input, _) => Task.FromResult(Decision(input, Move)));
        using var a = new AgentTurnRunner(s, first.objectId, client);
        a.Tick();
        Assert.True(SpinWait.SpinUntil(() => Volatile.Read(ref client.Calls) == 1, 3000));
        Assert.Empty(client.Request["contacts"]);
        Assert.Empty(client.Request["lost"]);
        foreach (var enemy in last.Walk<ShipLog>().Where(x => x.IsOnMap()))
            Assert.DoesNotContain(enemy.namedShip.name.english, client.Request.ToString());
        s.GameState.SetFogOfWar(false);
        Assert.True(SpinWait.SpinUntil(() => { a.Tick(); return a.State == AgentTurnState.Idle; }, 3000));
        Assert.False(s.ResolvingTurn);
    }

    [Theory]
    [InlineData("http://example.org/turn")]
    [InlineData("https://user:secret@example.org/turn")]
    [InlineData("https://example.org/turn?key=secret")]
    [InlineData("file:///example")]
    public void RejectsUnsafeEndpoints(string url) =>
        Assert.Throws<ArgumentException>(() => new HttpFleetAgent(url));
}
