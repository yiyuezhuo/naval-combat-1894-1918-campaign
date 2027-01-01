using NavalCombat.Application;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    readonly Dictionary<string, AgentTurnRunner> agents = new();
    LocalAgentServer localAgents;
    bool agentsPaused;

    // Credentials are scoped to this connection. Do not put them in PlayerPrefs, save games or logs.
    sealed class AgentFields : VisualElement
    {
        readonly DropdownField mode = new("Connection",
            new List<string> { "In-process", "HTTP controller", "Chat Completions", "Local API" }, 0) { name = "agentConnection" };
        readonly VisualElement connection = new();
        readonly TextField url = new("POST endpoint") { name = "agentUrl", value = "http://127.0.0.1:8765/turn" };
        readonly TextField model = new("Model") { name = "agentModel" };
        readonly TextField key = new("Bearer token (optional)") { name = "agentKey", isPasswordField = true };
        readonly TextField objective = new("Objective (optional)") { name = "agentObjective", maxLength = 500 };
        readonly IntegerField seconds = new("Timeout (seconds)") { name = "agentTimeout", value = 60 };
        readonly DropdownField failure = new("On failure",
            new List<string> { "Wait for retry", "Keep orders and commit" }, 0) { name = "agentFailure" };

        public AgentFields()
        {
            Add(mode);
            var local = Text("A client on this PC can read and command this fleet. Open Fleet after setup to copy its private connection. Close Fleet to resume requests.");
            local.style.display = DisplayStyle.None;
            Add(local);
            Add(connection);
            connection.Add(url);
            connection.Add(model);
            connection.Add(key);
            connection.Add(objective);
            connection.Add(seconds);
            connection.Add(failure);
            connection.Add(Text("Sends this fleet's view to the endpoint each turn. Model calls may incur charges. Tokens last for this connection only."));
            connection.style.display = DisplayStyle.None;
            mode.RegisterValueChangedCallback(_ =>
            {
                key.value = "";
                bool chat = mode.index == 2;
                local.style.display = mode.index == 3 ? DisplayStyle.Flex : DisplayStyle.None;
                connection.style.display = mode.index is 1 or 2 ? DisplayStyle.Flex : DisplayStyle.None;
                model.style.display = chat ? DisplayStyle.Flex : DisplayStyle.None;
                url.value = chat ? "http://127.0.0.1:8080/v1/chat/completions" : "http://127.0.0.1:8765/turn";
            });
        }

        public HttpFleetAgent CreateClient()
        {
            if (mode.index is 0 or 3) return null;
            if (seconds.value is < 1 or > 600) throw new ArgumentException("Choose a timeout from 1 to 600 seconds.");
            if (mode.index == 2 && string.IsNullOrWhiteSpace(model.value)) throw new ArgumentException("Enter a model name.");
            return new HttpFleetAgent(url.value.Trim(), mode.index == 2 ? model.value : null, key.value);
        }

        public void Apply(NavalGame game, string side, IFleetAgent client)
        {
            key.value = "";
            if (mode.index == 3) { game.ConnectLocalAgent(side); return; }
            game.ConnectAgent(side, client, seconds.value, (AgentFailurePolicy)failure.index, objective.value);
        }
    }

    public void ConnectAgent(string side, IFleetAgent provider, int timeoutSeconds = 60,
        AgentFailurePolicy policy = AgentFailurePolicy.Wait, string objective = null)
    {
        var next = provider == null ? null : new AgentTurnRunner(Session, side, provider, timeoutSeconds, policy, objective);
        DisconnectAgent(side);
        if (next != null) agents.Add(side, next);
        else if (agents.Count == 0 && !Session.HumanCanPlan) commitTurn.text = "Waiting for agent";
    }

    public void ConnectLocalAgent(string side)
    {
        Session.GetAgentCommands(side);
        localAgents ??= new LocalAgentServer(Session);
        localAgents.Connect(side);
        if (agents.TryGetValue(side, out var previous)) previous.Dispose();
        agents.Remove(side);
    }

    public string LocalAgentConnection(string side) => localAgents?.ConnectionJson(side)
        ?? throw new InvalidOperationException("Local API is not running.");

    void DisconnectAgent(string side)
    {
        if (agents.TryGetValue(side, out var previous)) previous.Dispose();
        agents.Remove(side);
        localAgents?.Disconnect(side);
        if (localAgents?.Count == 0) { localAgents.Dispose(); localAgents = null; }
        if (agents.Count == 0 && localAgents == null) agentsPaused = false;
    }

    void StopAgents()
    {
        foreach (var runner in agents.Values) runner.Dispose();
        agents.Clear();
        localAgents?.Dispose();
        localAgents = null;
        agentsPaused = false;
    }

    void AgentPauseButton(VisualElement parent)
    {
        if (agents.Count == 0 && localAgents == null || Session.Phase != BattlePhase.Running) return;
        ActionButton(parent, agentsPaused ? "Resume agent requests" : "Pause agent requests", () =>
        {
            agentsPaused = !agentsPaused;
            if (agentsPaused)
                foreach (var agent in agents.Values) agent.CancelPending();
            ClearDialogs(resume:true);
        }).name = "toggleAgents";
    }

    void TickAgents()
    {
        if (agents.Count == 0 && localAgents == null) return;
        if (!Session.UsesFleetTurns) { StopAgents(); return; }
        // Keep the last report available to clients until the battle is closed.
        localAgents?.Pump(agentsPaused || modal || handoff != null);
        if (Session.Phase != BattlePhase.Running)
        {
            foreach (var runner in agents.Values) runner.Dispose();
            agents.Clear();
            return;
        }
        // No new requests or order application behind dialogs, the hotseat curtain or a paused resolution.
        if (modal || handoff != null || Session.ResolvingTurn || Session.AwaitingEndDecision) return;
        if (!agentsPaused)
            foreach (var runner in agents.Values) runner.Tick();
        if (!Session.HumanCanPlan && !Session.ResolvingTurn)
        {
            var status = agentsPaused ? "Agents paused" :
                agents.Values.Any(x => x.State == AgentTurnState.Failed) ? "Agent error · Fleet" :
                agents.Values.Any(x => x.State == AgentTurnState.Thinking) ? "Agent thinking…" : "Waiting for agent";
            if (commitTurn.text != status) commitTurn.text = status;
        }
    }

    void EditAgent(string side)
    {
        var form = new AgentFields();
        var body = new ScrollView();
        body.Add(Text("Replace the current connection. Choose In-process to stop automatic requests."));
        body.Add(form);
        var page = PushDialog("Agent · " + FleetName(side), body, size: "medium");
        ActionButton(page.Actions, "Apply connection", () =>
        {
            form.Apply(this, side, form.CreateClient());
            ClearDialogs();
        }).name = "applyAgent";
    }

    void AgentActions(VisualElement body, FleetSeatStatus seat)
    {
        var side = seat.SideId;
        if (localAgents?.Connected(side) == true)
        {
            var status = Text("Local API · " + localAgents.BaseUrl);
            body.Add(status);
            ActionButton(body, "Copy private connection", () =>
            {
                UnityEngine.GUIUtility.systemCopyBuffer = LocalAgentConnection(side);
                status.text = "Copied URL and token. Share only with this fleet's controller.";
            }).name = "copyAgent-" + side;
            ActionButton(body, "Replace token", () =>
            {
                localAgents.Connect(side);
                status.text = "Old token revoked. Copy the new connection.";
            }).name = "rotateAgent-" + side;
        }
        if (agents.TryGetValue(side, out var runner))
        {
            var status = agentsPaused ? "Requests paused" : runner.State.ToString();
            if (runner.State == AgentTurnState.Thinking) status += $" · {runner.ElapsedSeconds:0} s";
            if (runner.LastResult != null && side == Session.PlayerRootGroupId)
                status += " · " + runner.LastResult;
            else if (runner.LastIssue != null) status += " · " + runner.LastIssue;
            var label = Text(status);
            label.enableRichText = false;
            body.Add(label);
            if (side == Session.PlayerRootGroupId && !string.IsNullOrEmpty(runner.LastIntent))
            {
                var intent = Text("Last intent · " + runner.LastIntent);
                intent.enableRichText = false;
                body.Add(intent);
            }
            if (!seat.Ready && runner.State == AgentTurnState.Failed)
                ActionButton(body, "Retry", () => { ClearDialogs(); runner.Retry(); }).name = "retryAgent";
            if (!seat.Ready && runner.State is AgentTurnState.Failed or AgentTurnState.Thinking)
                ActionButton(body, "Keep orders this turn", () => { ClearDialogs(); runner.KeepOrders(); }).name = "holdAgent";
        }
        if (!seat.Ready) ActionButton(body, "Change connection", () => EditAgent(side)).name = "editAgent";
    }
}
}
