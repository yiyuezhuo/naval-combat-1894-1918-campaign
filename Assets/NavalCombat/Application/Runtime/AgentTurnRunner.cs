using System.Diagnostics;
using Newtonsoft.Json;

namespace NavalCombat.Application;

public enum AgentFailurePolicy { Wait, KeepOrders }
public enum AgentTurnState { Idle, Thinking, Committed, Failed, Stopped }

// Pump on the simulation thread. Only the provider's detached JSON work goes to the thread pool.
public sealed class AgentTurnRunner : IDisposable
{
    readonly BattleSession host;
    readonly IBattleCommands port;
    readonly IFleetAgent provider;
    readonly AgentObservation observation = new();
    readonly string fleet, objective;
    readonly TimeSpan timeout;
    readonly AgentFailurePolicy policy;
    readonly Stopwatch elapsed = new();
    CancellationTokenSource cancel;
    Task<(string json, string error)> pending;
    DateTime at;
    string requestId;
    bool fog;

    public string SideId { get; }
    public AgentTurnState State { get; private set; }
    public string LastResult { get; private set; }
    public string LastIssue { get; private set; }
    public string LastIntent { get; private set; }
    public double ElapsedSeconds => elapsed.Elapsed.TotalSeconds;

    public AgentTurnRunner(BattleSession host, string sideId, IFleetAgent provider, int timeoutSeconds = 60,
        AgentFailurePolicy policy = AgentFailurePolicy.Wait, string objective = null)
    {
        if (timeoutSeconds is < 1 or > 600) throw new ArgumentOutOfRangeException(nameof(timeoutSeconds));
        this.host = host ?? throw new ArgumentNullException(nameof(host));
        this.provider = provider ?? throw new ArgumentNullException(nameof(provider));
        this.policy = policy;
        this.objective = objective?.Trim();
        timeout = TimeSpan.FromSeconds(timeoutSeconds);
        SideId = sideId;
        port = host.GetAgentCommands(sideId);
        fleet = host.RootGroups.First(x => x.objectId == sideId).GetMemberName();
    }

    bool Active(out bool ready)
    {
        ready = false;
        return State != AgentTurnState.Stopped && host.Phase == BattlePhase.Running &&
            host.IsCurrentAgent(SideId, port, out ready);
    }

    public void Tick()
    {
        if (!Active(out var ready)) { Dispose(); return; }
        if (ready || host.ResolvingTurn || host.AwaitingEndDecision)
        {
            CancelRequest();
            State = AgentTurnState.Committed;
            return;
        }
        if (State == AgentTurnState.Failed) return;
        if (pending == null)
        {
            var view = port.GetSituation();
            if (!view.OrdersOpen) return;
            at = view.Time;
            fog = view.Fog;
            requestId = Guid.NewGuid().ToString("N").Substring(0, 12);
            var snapshot = observation.Capture(port, view, requestId, fleet, objective, LastIntent);
            cancel = new CancellationTokenSource(timeout);
            var token = cancel.Token;
            elapsed.Restart();
            State = AgentTurnState.Thinking;
            pending = Task.Run(() => Request(provider, snapshot, token));
            return;
        }
        if (!pending.IsCompleted && elapsed.Elapsed < timeout) return;
        var current = port.GetSituation();
        if (!current.OrdersOpen || current.Time != at || current.Fog != fog)
        {
            CancelRequest();
            State = AgentTurnState.Idle;
            return;
        }
        if (!pending.IsCompleted)
        {
            CancelRequest();
            Fail("Decision timed out.");
            return;
        }
        var (json, error) = pending.GetAwaiter().GetResult();
        CancelRequest();
        if (error != null) { Fail(error); return; }

        AgentDecision decision;
        try
        {
            decision = AgentDecision.Parse(json, requestId, observation.Resolve);
        }
        catch (InvalidDataException e) { Fail(e.Message, "Invalid command response."); return; }
        catch (Exception e) when (e is JsonException or ArgumentException or FormatException or OverflowException or InvalidCastException)
        {
            Fail("Invalid decision JSON.");
            return;
        }
        var reason = decision.Validate(port, at);
        if (reason != null) { Fail(reason, "Order validation failed."); return; }
        if (decision.Formation != null && !port.SubmitFormation(at, decision.Formation).Applied)
        {
            Fail("Formation was rejected.");
            return;
        }
        if (port.SubmitOrders(at, decision.Orders).Any(x => !x.Applied))
        {
            // A partial application requires a fresh observation and explicit recovery.
            LastIssue = LastResult = "Submission interrupted. Inspect applied orders before retrying.";
            State = AgentTurnState.Failed;
            return;
        }
        LastIssue = null;
        LastIntent = decision.Intent;
        LastResult = $"{at:HH:mm:ss} · Orders {decision.Orders.Length}" +
            (decision.Formation == null ? "" : " · " + decision.Formation.Action);
        Commit();
    }

    static async Task<(string json, string error)> Request(IFleetAgent provider, string snapshot, CancellationToken token)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            var result = await provider.DecideAsync(snapshot, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(result) || result.Length > 262144) return (null, "Invalid response size.");
            return (result, null);
        }
        catch (Exception) when (token.IsCancellationRequested) { return (null, "Decision timed out."); }
        catch (AgentConnectionException e) { return (null, e.Message); }
        catch (JsonException) { return (null, "Invalid model response."); }
        catch (Exception) { return (null, "Connection failed. Check the agent endpoint."); }
    }

    void Fail(string reason, string publicIssue = null)
    {
        LastIssue = publicIssue ?? reason;
        LastResult = reason;
        State = AgentTurnState.Failed;
        if (policy == AgentFailurePolicy.KeepOrders) KeepOrders();
    }

    void Commit()
    {
        State = AgentTurnState.Committed;
        port.EndTurn(at);
    }

    public void Retry()
    {
        if (!Active(out var ready) || ready || State != AgentTurnState.Failed)
            throw new InvalidOperationException("No failed request.");
        LastIssue = null;
        LastResult = null;
        State = AgentTurnState.Idle;
    }

    public void CancelPending()
    {
        if (State != AgentTurnState.Thinking) return;
        CancelRequest();
        State = AgentTurnState.Idle;
    }

    public void KeepOrders()
    {
        if (!Active(out _) || State is not (AgentTurnState.Failed or AgentTurnState.Thinking))
            throw new InvalidOperationException("No outstanding request.");
        var view = port.GetSituation();
        if (!view.OrdersOpen || view.Time != at) throw new InvalidOperationException("The command window has closed.");
        CancelRequest();
        LastResult = (State == AgentTurnState.Failed ? LastResult + " " : "") + "Kept existing orders.";
        Commit();
    }

    void CancelRequest()
    {
        if (cancel == null) return;
        elapsed.Stop();
        if (!pending.IsCompleted) cancel.Cancel();
        cancel.Dispose();
        cancel = null;
        pending = null;
    }

    public void Dispose()
    {
        if (State == AgentTurnState.Stopped) return;
        State = AgentTurnState.Stopped;
        CancelRequest();
        provider.Dispose();
    }
}
