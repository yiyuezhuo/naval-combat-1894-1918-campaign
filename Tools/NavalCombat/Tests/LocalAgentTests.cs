using System.Net.Http.Headers;
using System.Text;
using NavalCombat.Application;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace NavalCombat.Tests;

public sealed class LocalAgentTests : IDisposable
{
    readonly BattleSession session = ScenarioFixture.LoadSession();
    readonly LocalAgentServer server;
    readonly HttpClient http = new(new HttpClientHandler { UseProxy = false, AllowAutoRedirect = false });
    readonly string a, b, tokenA, tokenB;

    public LocalAgentTests()
    {
        session.GameState.SetFogOfWar(true);
        a = session.RootGroups.First().objectId;
        b = session.RootGroups.Last().objectId;
        session.StartFleetBattle([new(a, FleetController.Agent), new(b, FleetController.Agent)]);
        server = new(session);
        server.Connect(a);
        server.Connect(b);
        tokenA = Token(a);
        tokenB = Token(b);
    }

    public void Dispose() { server.Dispose(); http.Dispose(); }
    string Token(string side) => (string)JObject.Parse(server.ConnectionJson(side))["token"];

    async Task<HttpResponseMessage> Call(string token, string path, object body = null)
    {
        using var req = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, server.BaseUrl + "/" + path);
        if (token != null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body != null) req.Content = new StringContent(body as string ?? JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
        return await http.SendAsync(req);
    }

    JToken Result(Task<HttpResponseMessage> task, int status = 200, bool paused = false)
    {
        Assert.True(SpinWait.SpinUntil(() => { server.Pump(paused); return task.IsCompleted; }, 5000));
        using var response = task.GetAwaiter().GetResult();
        Assert.Equal(status, (int)response.StatusCode);
        return JToken.Parse(response.Content.ReadAsStringAsync().GetAwaiter().GetResult());
    }

    [Fact]
    public void OnlyOwnFleetAndVisibleContactsAreAvailable()
    {
        Assert.NotEqual(tokenA, tokenB);
        Result(Call(null, "situation"), 401);
        Result(Call(tokenB, "situation?side=" + a), 404);
        var snapshot = Result(Call(tokenA, "snapshot"));
        var own = session.GetAgentCommands(a).GetSituation();
        var enemy = session.GetAgentCommands(b).GetSituation();
        Assert.Equal(a, (string)snapshot["situation"]["sideId"]);
        Assert.True((bool)snapshot["situation"]["fog"]);
        Assert.Equal(own.Contacts.Select(x => x.Track.Id), snapshot["situation"]["contacts"].Select(x => (string)x["track"]["id"]));
        Assert.Equal(b, (string)Result(Call(tokenB, "situation"))["sideId"]);
        var id = own.Friendly.First().Track.Id;
        foreach (string path in new[] { "ships/", "fire-control/" })
        {
            Result(Call(tokenA, path + id));
            Result(Call(tokenB, path + id), 409);
        }
        var bad = new { at = own.Time, orders = new[] { new { kind = "Course", shipId = enemy.Friendly.First().Track.Id, heading = 47 } } };
        Assert.False((bool)Result(Call(tokenA, "orders", bad))[0]["valid"]);
        server.Connect(a);
        Result(Call(tokenA, "situation"), 401);
        Result(Call(Token(a), "situation"));
        session.TakeOverAgent(a);
        Result(Call(Token(a), "situation"), 401);
    }

    [Fact]
    public void FormationValidationAndFinalSnapshotStayInsideTheSeat()
    {
        var view = session.GetAgentCommands(a).GetSituation();
        var id = view.Friendly[0].Track.Id;
        var plan = new { at = view.Time, formation = new { action = "Regroup", shipIds = new[] { id },
            spacingYards = 550, minimumKnots = 1 } };
        Assert.False((bool)Result(Call(tokenA, "formation/validate", plan))["applied"]);
        Assert.True((bool)Result(Call(tokenA, "formation", plan))["applied"]);
        Result(Call(tokenA, "end-turn", new { at = view.Time }));
        var pending = Call(tokenA, "wait-for-turn");
        session.ConcludeBattle("Finished");
        Assert.Equal("Ended", (string)Result(pending, paused:true)["phase"]);
        Assert.False((bool)Result(Call(tokenB, "snapshot"))["situation"]["ordersOpen"]);
        Result(Call(tokenB, "end-turn", new { at = view.Time }), 409);
    }

    [Fact]
    public void StrictRequestsAndSharedCommitBarrier()
    {
        var port = session.GetAgentCommands(a);
        var at = port.GetSituation().Time;
        string shipId = port.GetSituation().Friendly.First().Track.Id;
        var move = new { at, orders = new[] { new { kind = "Course", shipId, heading = 83, knots = 10 } } };
        Result(Call(tokenA, "end-turn", new { at, sideId = b }), 400);
        Result(Call(tokenA, "orders", new { at, orders = new[] { new { kind = "Course", shipId, heading = "83" } } }), 400);
        Result(Call(tokenA, "formation", new { at }), 400);
        Result(Call(tokenA, "orders", move), 409, paused:true);
        Assert.False((bool)Result(Call(tokenA, "orders/validate", move))[0]["applied"]);
        Assert.True((bool)Result(Call(tokenA, "orders", move))[0]["applied"]);
        Assert.Equal(83, port.GetSituation().Friendly.First().OrderedHeading);
        Result(Call(tokenA, "end-turn", new { at }));
        Result(Call(tokenA, "end-turn", new { at }), 409);
        Assert.False(session.ResolvingTurn);
        var next = Call(tokenA, "wait-for-turn");
        Result(Call(tokenB, "wait-for-turn"));
        Assert.False(next.IsCompleted);
        Result(Call(tokenB, "end-turn", new { at }));
        Assert.True(session.ResolvingTurn);
        for (int i = 0; i < 4 && session.ResolvingTurn; i++) session.AdvanceWallClock(60);
        Assert.Equal(at.AddMinutes(2), (DateTime)Result(next)["time"]);
        Assert.NotNull(Result(Call(tokenA, "turn-events"))["gunfire"]);
        Result(Call(tokenA, "orders", move), 409);
        Assert.True(port.GetSituation().OrdersOpen);
    }
}
