using CoreUtils;
using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;
using Order = NavalCombatCore.TorpedoManeuverOrder;
using Mode = NavalCombatCore.TorpedoManeuver;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    VisualElement divisionPanel, divisionMain, divisionDetails, quickOrders;
    Button missionButton, screenButton, standingButton, clearPoints, ordersButton;
    VisualElement raidRows, waypointRows, scoreBar;
    Label missionSummary, targetArrow;
    bool divisionExpanded;
    Toggle divisionAi, repeatRaid;
    Label standingCaption, maneuverValue, targetValue, scoreValue, cooldownValue;
    ShipLog divisionLeader;
    readonly Dictionary<Order, Button> divisionActions = new();
    readonly Dictionary<RaidPoint, Button> raidButtons = new();
    int waypointCount;

    static VisualElement DivisionRow(VisualElement parent, string title = null)
    {
        var row = new VisualElement();
        row.AddToClassList("division-row");
        if (title != null)
        {
            var caption = new Label(title);
            caption.AddToClassList("division-caption");
            row.Add(caption);
        }
        parent.Add(row);
        return row;
    }

    static Button DivisionButton(VisualElement parent, string id, string title, Action click)
    {
        var button = new Button(click) { name = id, text = title };
        button.AddToClassList("division-button");
        parent.Add(button);
        return button;
    }

    string divisionCulture;
    void LocalizeDivisionOrders()
    {
        if (divisionPanel == null || divisionCulture == NavalText.Instance.Culture) return;
        CancelRaidEdit();
        divisionPanel.RemoveFromHierarchy();
        raidLayer.RemoveFromHierarchy();
        raidNotice.RemoveFromHierarchy();
        raidPins.Clear();
        raidButtons.Clear();
        waypointCount = 0;
        SetupDivisionOrders();
        if (Session != null) RefreshDivisionOrders(SelectedShip);
    }

    void SetupDivisionOrders()
    {
        divisionCulture = NavalText.Instance.Culture;
        divisionPanel = new VisualElement { name = "divisionPanel" };
        divisionPanel.AddToClassList("hud-section");
        divisionPanel.AddToClassList("hidden");
        shipInspector.Insert(1, divisionPanel);
        divisionPanel.Add(divisionMain = new VisualElement { name = "divisionMain" });
        var header = DivisionRow(divisionMain);
        header.Add(missionSummary = new Label { name = "divisionSummary" });
        screenButton = DivisionButton(header, "screenTarget", "", () =>
        {
            if (divisionLeader?.TorpedoPlan?.mission == TorpedoMission.IndependentAttack) ToggleDivisionDetails();
            else OpenScreenPicker();
        });
        divisionAi = new Toggle { name = "divisionAi", text = L("DivisionAi"), tooltip = L("DivisionAiHint") };
        header.Add(divisionAi);
        divisionAi.RegisterValueChangedCallback(e =>
        {
            var leader = divisionLeader;
            if (leader != null) Tactical(() => Session.SetTorpedoDivisionAi(leader.objectId, e.newValue));
        });
        var readout = DivisionRow(divisionMain);
        readout.name = "divisionReadout";
        readout.Add(maneuverValue = new Label { name = "divisionState", tooltip = L("DivisionManeuver") });
        readout.Add(targetArrow = new Label("→") { name = "divisionArrow" });
        readout.Add(targetValue = new Label { name = "divisionAttackTarget" });
        quickOrders = DivisionRow(divisionMain);
        divisionPanel.Add(divisionDetails = new VisualElement { name = "divisionDetails" });
        missionButton = DivisionButton(DivisionRow(divisionDetails, L("Duty")), "divisionMission", "", OpenMissionPicker);
        var standing = DivisionRow(divisionDetails, L("StandingOrder"));
        standingCaption = standing.Q<Label>();
        standingButton = DivisionButton(standing, "standingOrder", "", OpenStandingPicker);

        foreach (var picker in new[] { missionButton, screenButton, standingButton })
        {
            var arrow = new Label("▾") { pickingMode = PickingMode.Ignore };
            arrow.AddToClassList("division-arrow");
            picker.Add(arrow);
        }

        Label Fact(string caption, string id)
        {
            var label = new Label { name = id };
            label.AddToClassList("division-value");
            DivisionRow(divisionDetails, L(caption)).Add(label);
            return label;
        }
        cooldownValue = Fact("DivisionCooldown", "divisionCooldown");
        scoreValue = Fact("SortieScore", "divisionScore");
        var track = new VisualElement { name = "divisionScoreTrack", pickingMode = PickingMode.Ignore };
        track.Add(scoreBar = new VisualElement { name = "divisionScoreFill" });
        scoreValue.parent.Insert(1, track);
        scoreValue.parent.tooltip = L("SortieScoreHint", TorpedoManeuverState.AttackStartScore, TorpedoManeuverState.AttackContinueScore);

        void AddOrders(VisualElement row, params Order[] orders)
        {
            foreach (var order in orders)
            {
                var button = DivisionButton(row, "issue" + order, NavalCombatStrings.EnumLabel(order), () =>
                {
                    var leader = divisionLeader;
                    if (leader != null) Tactical(() => IssueDivisionOrder(leader, order));
                });
                divisionActions[order] = button;
            }
        }
        AddOrders(quickOrders, Order.TorpedoAttack, Order.BreakAway);
        ordersButton = DivisionButton(quickOrders, "divisionOrders", "", ToggleDivisionDetails);
        ordersButton.tooltip = L("DestroyerOrders");
        AddOrders(DivisionRow(divisionDetails), Order.Regroup, Order.Withdraw);
        divisionActions[Order.TorpedoAttack].tooltip = L("LaunchHint");

        raidRows = new VisualElement { name = "raidRows" };
        divisionDetails.Add(raidRows);
        raidRows.tooltip = L("RaidPointHint");
        RaidRow(raidRows, new(RaidMark.Objective));
        var row = DivisionRow(raidRows, L("RaidLegs"));
        DivisionButton(row, "addWaypoint", L("AddRaidLeg"), () => StartRaidEdit(new(RaidMark.Waypoint, waypointCount)));
        waypointRows = new VisualElement { name = "waypointRows" };
        raidRows.Add(waypointRows);
        RaidRow(raidRows, new(RaidMark.Rally));
        RaidRow(raidRows, new(RaidMark.Exit));
        row = DivisionRow(raidRows);
        row.Add(repeatRaid = new Toggle { name = "repeatRaid", text = L("RepeatAttack") });
        repeatRaid.RegisterValueChangedCallback(e =>
        {
            var leader = divisionLeader;
            if (leader != null) Tactical(() => ChangeDivisionMission(leader, TorpedoMission.IndependentAttack, repeat: e.newValue));
        });
        clearPoints = DivisionButton(row, "clearRaidPoints", L("ClearRaidPoints"), () =>
        {
            CancelRaidEdit();
            if (divisionLeader != null) Tactical(() => ChangeDivisionMission(divisionLeader, TorpedoMission.IndependentAttack, clear: true));
        });
        SetupRaidOverlay();
    }

    void ToggleDivisionDetails()
    {
        divisionExpanded = !divisionExpanded;
        if (!divisionExpanded) CancelRaidEdit();
        RefreshDivisionOrders(divisionLeader);
    }

    void OpenMissionPicker()
    {
        var leader = divisionLeader;
        if (leader == null) return;
        var menu = new GenericDropdownMenu();
        foreach (TorpedoMission mission in Enum.GetValues(typeof(TorpedoMission)))
            menu.AddItem(NavalCombatStrings.EnumLabel(mission),
                (leader.TorpedoPlan?.mission ?? TorpedoMission.Automatic) == mission,
                () => Tactical(() => ChangeDivisionMission(leader, mission)));
        menu.DropDown(missionButton.worldBound, missionButton, DropdownMenuSizeMode.Fixed);
    }

    static string StandingLabel(Order order) => order switch
    {
        Order.Automatic => L("AutoDecision"),
        Order.Screen => L("HoldScreen"),
        _ => NavalCombatStrings.EnumLabel(order)
    };

    void OpenStandingPicker()
    {
        var leader = divisionLeader;
        if (leader == null) return;
        var menu = new GenericDropdownMenu();
        foreach (var order in new[] { Order.Automatic, Order.Screen, Order.PrepareAttack })
        {
            if (order == Order.Screen && leader.TorpedoPlan?.mission == TorpedoMission.IndependentAttack)
                continue;
            menu.AddItem(StandingLabel(order), (leader.TorpedoPlan?.standingOrder ?? Order.Automatic) == order,
                () => Tactical(() => IssueDivisionOrder(leader, order)));
        }
        menu.DropDown(standingButton.worldBound, standingButton, DropdownMenuSizeMode.Fixed);
    }

    static ShipLog ScreenAssignment(ShipLog leader) => leader.screenTarget ??
        EntityManager.Instance.GetOnMapShipLog(leader.pausedTorpedoManeuver?.pausedScreenTargetId);

    void OpenScreenPicker()
    {
        var leader = divisionLeader;
        if (leader == null) return;
        var menu = new GenericDropdownMenu();
        var assignment = ScreenAssignment(leader);
        bool auto = assignment == null || leader.automaticScreenGroupId != null;
        menu.AddItem(L("AutoGuard"), auto, () => Tactical(() => Session.UseAutomaticScreenTarget(leader.objectId)));
        menu.AddSeparator("");
        foreach (var ship in Session.GameState.shipLogsOnMap.Where(s => s != leader && Session.IsPlayerSideMember(s)
            && s.CanBeScreened() && leader.CheckGiveControlTo(s) == ShipLog.CheckGiveControlToResult.Ok)
            .OrderBy(s => MeasureUtils.ApproximateDistanceSquaredYards(leader.position, s.position)))
        {
            menu.AddItem(ship.GetMemberName(), !auto && ship == assignment,
                () => Tactical(() => Session.SetScreenTarget(leader.objectId, ship.objectId)));
        }
        menu.DropDown(screenButton.worldBound, screenButton, DropdownMenuSizeMode.Content);
    }

    void RefreshDivisionOrders(ShipLog ship)
    {
        bool observer = Session?.IsObserverMode == true;
        bool show = ship != null && ship.IsManeuverLeader() && (observer
            ? ship.CanBeScreened() && ship.TorpedoPlan != null
            : CanManeuver(ship) && Session.CanOrderTorpedoDivision(ship));
        divisionPanel.EnableInClassList("hidden", !show);
        divisionLeader = show ? ship : null;
        if (!show) return;

        bool automatic = ship.UsesAutomaticManeuver();
        var plan = ship.TorpedoPlan;
        var state = automatic ? ship.torpedoManeuver : null;
        var mission = plan?.mission ?? TorpedoMission.Automatic;
        bool raid = mission == TorpedoMission.IndependentAttack;
        bool expanded = divisionExpanded && !observer;
        divisionMain.EnableInClassList("manual-helm", !automatic);
        divisionAi.EnableInClassList("hidden", observer);
        divisionAi.SetValueWithoutNotify(automatic);
        quickOrders.EnableInClassList("hidden", observer);
        ordersButton.text = L("DivisionOrders") + (expanded ? " ▴" : " ▾");
        divisionDetails.EnableInClassList("hidden", !expanded);
        divisionPanel.SetEnabled(observer || !ship.IsSurpriseRestricted());

        string missionName = mission == TorpedoMission.Automatic && state != null
            ? L("AutoGuardName", NavalCombatStrings.EnumLabel(state.EffectiveMission))
            : NavalCombatStrings.EnumLabel(mission);
        var summary = missionName;
        if (raid && plan.NextAttackWaypoint != null)
            summary = L("RaidProgress", missionName, plan.routeIndex + 1, plan.missionRoute.Count);
        else if (!raid && ScreenAssignment(ship) is { } screen)
        {
            string name = screen.GetMemberName();
            if (ship.automaticScreenGroupId != null) name = L("AutoScreenTarget", name);
            summary = NavalCombatStrings.EnumLabel(TorpedoMission.Screen) + " · " + name;
        }
        screenButton.EnableInClassList("hidden", observer || !automatic);
        screenButton.text = missionSummary.text = summary;
        missionSummary.EnableInClassList("hidden", !observer);
        screenButton.tooltip = missionSummary.tooltip = L("DivisionMission") + " · " + missionName + "\n" + summary;
        maneuverValue.text = !automatic ? NavalCombatStrings.EnumLabel(AutomaticType.Manual)
            : state == null ? "—" : NavalCombatStrings.EnumLabel(state.mode);
        var active = state?.waves?.FirstOrDefault(w => w.Detached && w.orders.mode == Mode.TorpedoAttack)?.orders ?? state;
        var target = EntityManager.Instance.GetOnMapShipLog(active?.targetId ?? active?.orderedTargetId);
        bool hasTarget = target != null && Session.CanDisplay(target);
        targetValue.text = hasTarget ? target.GetMemberName() : "";
        targetValue.tooltip = L("DivisionTarget") + " · " + targetValue.text;
        targetArrow.EnableInClassList("hidden", !hasTarget);
        targetValue.EnableInClassList("hidden", !hasTarget);
        foreach (var action in divisionActions)
        {
            action.Value.EnableInClassList("hidden", !automatic);
            action.Value.EnableInClassList("command-selected", state?.order == action.Key);
        }

        // Map pins remain visible and independent of the details disclosure.
        if (raid) RefreshRaidRows(plan, expanded);
        if (!expanded) return;
        missionButton.text = missionName;
        missionButton.tooltip = L("DivisionMission") + " · " + missionName;
        standingCaption.text = L(automatic ? "StandingOrder" : "WhenAiEnabled");
        var standing = plan?.standingOrder ?? Order.Automatic;
        standingButton.text = StandingLabel(standing);
        standingButton.tooltip = standing == Order.PrepareAttack ? L("StageHint") : standingButton.text;
        raidRows.EnableInClassList("hidden", !raid);
        var remaining = (state?.retryAt ?? default) - Session.GameState.scenarioState.dateTime;
        cooldownValue.parent.EnableInClassList("hidden", remaining <= TimeSpan.Zero);
        if (remaining > TimeSpan.Zero) cooldownValue.text = remaining.ToString(@"mm\:ss");
        scoreValue.parent.EnableInClassList("hidden", state?.hasAttackScore != true);
        if (state?.hasAttackScore == true)
        {
            int threshold = state.mode == Mode.TorpedoAttack
                ? TorpedoManeuverState.AttackContinueScore : TorpedoManeuverState.AttackStartScore;
            scoreValue.text = $"{state.attackScore:0} / {threshold}";
            scoreBar.style.width = Length.Percent(Mathf.Clamp01((float)state.attackScore / threshold) * 100);
        }
    }
}
