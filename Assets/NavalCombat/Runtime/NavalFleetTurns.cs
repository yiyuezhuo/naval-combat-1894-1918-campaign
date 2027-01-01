using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    Button turnSummary, commitTurn;
    VisualElement handoff;
    string displayedFleet;
    bool? turnPlanning;
    static readonly List<string> ControllerLabels = new() { "Human", "Built-in AI", "Agent" };

    void OpenFleetSeats()
    {
        if (Session?.Phase != BattlePhase.Briefing) return;
        var body = new ScrollView();
        var choices = new Dictionary<string, DropdownField>();
        var forms = new Dictionary<string, AgentFields>();
        body.Add(Text("All human and agent fleets plan at the same pause. The battle runs for two minutes after everyone commits."));
        var selected = selectedPost?.GetRootParent()?.objectId;
        foreach (var fleet in Session.RootGroups)
        {
            body.Add(Text(fleet.GetMemberName(), "section-title"));
            var field = new DropdownField(ControllerLabels, fleet.objectId == selected ? 0 : 1)
                { name = "controller-" + fleet.objectId };
            choices.Add(fleet.objectId, field);
            body.Add(field);
            var form = new AgentFields { name = "agent-" + fleet.objectId };
            forms.Add(fleet.objectId, form);
            form.style.display = DisplayStyle.None;
            field.RegisterValueChangedCallback(_ =>
                form.style.display = field.index == (int)FleetController.Agent ? DisplayStyle.Flex : DisplayStyle.None);
            body.Add(form);
        }
        var fog = new Toggle { text = "Fog of war", name = "turnFog", value = fogOfWar };
        body.Add(fog);
        body.Add(Text("In-process seats wait for a local controller. Open Fleet to reconnect or take command. Battles with only built-in AI use observer mode."));
        var page = PushDialog("Fleet seats · WEGO", body, size:"medium");
        ActionButton(page.Actions, "Start battle", () =>
        {
            var settings = choices.Select(x => new FleetSeat(x.Key, (FleetController)x.Value.index)).ToArray();
            var clients = new Dictionary<string, HttpFleetAgent>();
            try
            {
                foreach (var seat in settings.Where(x => x.Controller == FleetController.Agent))
                    clients[seat.SideId] = forms[seat.SideId].CreateClient();
                ClearDialogs();
                StartFleetTurns(settings, fog.value);
                foreach (var side in clients.Keys.ToArray())
                {
                    forms[side].Apply(this, side, clients[side]);
                    clients.Remove(side);
                }
            }
            finally
            {
                foreach (var client in clients.Values) client?.Dispose();
            }
        }).name = "startFleetTurns";
    }

    public void StartFleetTurns(IReadOnlyList<FleetSeat> seats, bool fog)
    {
        if (host != null || Session?.Phase != BattlePhase.Briefing)
            throw new InvalidOperationException("Fleet seats require a standalone scenario briefing.");
        fogOfWar = fog;
        Session.GameState.SetFogOfWar(fog);
        Session.StartFleetBattle(seats);
        EnterBattle();
    }

    string FleetName(string id) => Session.RootGroups.First(x => x.objectId == id).GetMemberName();

    void SetupFleetTurnControls(VisualElement parent)
    {
        turnSummary = ActionButton(parent, "Fleet", OpenTurnSummary);
        turnSummary.name = "turnSummary";
        commitTurn = ActionButton(parent, "End turn · 2 min", () =>
        {
            CloseContext();
            FinishOrderEdit();
            CancelRaidEdit();
            Session.EndTurn(Session.GameState.scenarioState.dateTime);
            RefreshFleetTurnControls();
        });
        commitTurn.name = "commitTurn";
        turnSummary.style.display = commitTurn.style.display = DisplayStyle.None;
    }

    bool RefreshFleetTurnControls()
    {
        bool planning = Session.UsesFleetTurns && !Session.ResolvingTurn && Session.Phase == BattlePhase.Running;
        if (turnPlanning != planning)
        {
            turnPlanning = planning;
            turnSummary.style.display = commitTurn.style.display = planning ? DisplayStyle.Flex : DisplayStyle.None;
            pauseButton.style.display = planning ? DisplayStyle.None : DisplayStyle.Flex;
            foreach (var speed in speedButtons) speed.style.display = pauseButton.style.display;
        }
        if (!planning) return false;
        bool human = Session.HumanCanPlan;
        if (commitTurn.enabledSelf != human || string.IsNullOrEmpty(commitTurn.tooltip))
        {
            commitTurn.SetEnabled(human);
            commitTurn.EnableInClassList("command-selected", human);
            commitTurn.text = human ? "End turn · 2 min" : "Waiting for agent";
            commitTurn.tooltip = human ? "Commit this fleet's orders" : "Open Fleet to take over a waiting agent.";
        }
        if (displayedFleet == Session.PlayerRootGroupId) return false;

        // Hide both the old map and the incoming player's view until they accept the handoff.
        ClearDialogs();
        CancelMapGestures();
        Select(null);
        ClearOfficerCards();
        ClearWreckMarkers();
        battleTableRows.Clear();
        RefreshHudLog();
        displayedFleet = Session.PlayerRootGroupId;
        handoff = new VisualElement { name = "passFleet", focusable = true };
        handoff.style.position = Position.Absolute;
        handoff.style.top = handoff.style.bottom = handoff.style.left = handoff.style.right = 0;
        handoff.style.backgroundColor = (Color)new Color32(13, 19, 28, 255);
        handoff.style.justifyContent = Justify.Center;
        handoff.style.alignItems = Align.Center;
        handoff.Add(Text("Pass control to " + FleetName(displayedFleet), "title"));
        var accept = ActionButton(handoff, "Show fleet", () =>
        {
            World.Attach(Session);
            var flagship = Session.GetInitialSelectedShip();
            Select(flagship);
            World.FrameBattleStart(false, flagship);
            RefreshBattleTable();
            handoff.RemoveFromHierarchy();
            handoff = null;
        });
        accept.name = "acceptFleet";
        root.Add(handoff);
        accept.Focus();
        return true;
    }

    void OpenTurnSummary()
    {
        if (!Session.UsesFleetTurns || Session.ResolvingTurn) return;
        var body = new ScrollView { name = "turnReport" };
        var page = PushDialog("Fleet · " + FleetName(Session.PlayerRootGroupId), body, size:"medium");
        AgentPauseButton(page.Actions);
        foreach (var seat in Session.FleetSeats)
        {
            var status = seat.Controller == FleetController.BuiltInAI ? "" : seat.Ready ? " · Ready" : " · Planning";
            body.Add(Text(FleetName(seat.SideId) + "   /   " + ControllerLabels[(int)seat.Controller] + status));
            if (seat.Controller == FleetController.Agent) AgentActions(body, seat);
            if (seat.Controller == FleetController.Agent && !seat.Ready)
                ActionButton(body, "Take command of " + FleetName(seat.SideId), () =>
                {
                    ClearDialogs();
                    Session.TakeOverAgent(seat.SideId);
                    DisconnectAgent(seat.SideId);
                    RefreshFleetTurnControls();
                    RefreshSelection(true);
                });
        }
        var v = Session.GetSituation();
        var names = v.Friendly.Select(x => x.Track).Concat(v.Contacts.Select(x => x.Track)).ToDictionary(x => x.Id, x => x.Name);
        string Name(string id) => names.TryGetValue(id, out var name) ? name : "Lost contact";
        var report = Session.GetTurnEvents();
        if (report != null)
        {
            var own = report.Gunfire.Where(x => v.Friendly.Any(y => y.Track.Id == x.ShooterId) ||
                report.FriendlyChanges.Any(y => y.Id == x.ShooterId)).ToArray();
            body.Add(Text("Last interval · " + (report.End - report.Start).TotalSeconds + " s", "section-title"));
            body.Add(Text($"Visible outgoing rounds {own.Sum(x=>x.Rounds)}   /   Hits {own.Sum(x=>x.Hits)}   /   New contacts {report.NewContacts.Length}   /   Lost {report.LostContacts.Length}"));
        }
        var review = Session.GetCommandReview();
        body.Add(Text("Ships behind station · " + review.Stragglers.Length, "section-title"));
        foreach (var x in review.Stragglers)
            body.Add(Text($"{Name(x.ShipId)} → {Name(x.ReferenceId)}    {x.ActualYards:N0} / {x.OrderedYards:N0} yd    Max {x.MaxKnots:0.#} kn"));
        body.Add(Text("Concentrated fire · " + review.Concentration.Length, "section-title"));
        foreach (var x in review.Concentration)
            body.Add(Text($"{Name(x.TargetId)}    {x.Batteries} batteries    {x.Modifier:+0;-0;0}    {string.Join(", ", x.ShooterIds.Select(Name))}"));
        var memory = Session.GetContactMemory();
        body.Add(Text("Lost contacts · " + memory.Length, "section-title"));
        if (memory.Length > 0) body.Add(Text("Estimates assume unchanged course and speed. Lost contacts cannot be targeted."));
        foreach (var x in memory)
            body.Add(Text($"{x.LastKnown.Name}    Last seen {Session.ToScenarioTime(x.LastSeen):HH:mm:ss}    {x.LastKnown.Heading:0}° / {x.LastKnown.Knots:0.#} kn    Estimated {x.EstimatedLatitude:F4}, {x.EstimatedLongitude:F4}"));
        if (Session.HumanCanPlan)
            ActionButton(page.Actions, "Formation orders", () => OpenFormationOrders(v));
    }

    void OpenFormationOrders(BattleSituation v)
    {
        var body = new ScrollView();
        var page = PushDialog("Formation orders", body, size:"medium");
        var action = new DropdownField("Order", new List<string> { "Deploy line", "Detach and close up", "Regroup" }, 0);
        var spacing = new FloatField("Spacing (yd)") { value = 500 };
        var minimum = new FloatField("Minimum speed (kn)") { value = 12 };
        var damage = new FloatField("Damage limit (%)") { value = 50 };
        var prompt = Text("");
        var selectionOrder = Text("");
        var list = new VisualElement();
        var picked = new List<Track>();
        body.Add(action); body.Add(spacing); body.Add(minimum); body.Add(damage);
        body.Add(prompt); body.Add(selectionOrder); body.Add(list);
        var result = Text("");
        result.style.flexShrink = 1;
        page.Actions.Add(result);
        void Populate()
        {
            picked.Clear(); list.Clear(); selectionOrder.text = result.text = "";
            minimum.style.display = damage.style.display = action.index == 2 ? DisplayStyle.Flex : DisplayStyle.None;
            prompt.text = action.index switch
            {
                0 => "Select division leaders in sailing order. All ships in each division will follow in one line.",
                1 => "Select ships from one formation to detach. The remaining ships will close up.",
                _ => "Select one division leader. Ships below the speed minimum or at the damage limit will detach."
            };
            foreach (var ship in v.Friendly.Where(x => x.UnderCommand && x.State == "Operational" && (action.index == 1 || x.Leader)))
            {
                var t = ship.Track;
                var check = new Toggle { text = $"{t.Type}   {t.Name}    Max {ship.MaxKnots:0.#} kn    Damage {ship.DamagePercent:0.#}%" };
                check.RegisterValueChangedCallback(e =>
                {
                    if (e.newValue) picked.Add(t); else picked.Remove(t);
                    selectionOrder.text = string.Join(" → ", picked.Select(x => x.Name));
                    result.text = "";
                });
                list.Add(check);
            }
        }
        action.RegisterValueChangedCallback(_ => Populate());
        Populate();
        ActionButton(page.Actions, "Apply", () =>
        {
            if (action.index == 2 && picked.Count != 1) { result.text = "Select one division."; return; }
            var order = new FormationOrder((FormationAction)action.index, picked.Select(x => x.Id).ToArray(),
                spacing.value, action.index == 2 ? minimum.value : null, action.index == 2 ? damage.value : null);
            var applied = Session.HumanCommands.SubmitFormation(v.Time, order);
            if (!applied.Applied) { result.text = applied.Reason; return; }
            ClearDialogs();
            RefreshSelection(true);
            NotifyUser($"Line formed · {applied.Line.Length} ships · {applied.Detached.Length} detached");
        });
    }
}
}
