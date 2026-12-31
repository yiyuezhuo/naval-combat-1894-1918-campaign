using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    enum RaidMark { Objective, Waypoint, Rally, Exit }
    readonly record struct RaidPoint(RaidMark Kind, int Index = 0)
    {
        public string Id => Kind == RaidMark.Waypoint ? $"Waypoint{Index + 1}" : Kind.ToString();
        public string Title => Kind switch
        {
            RaidMark.Objective => L("RaidArea"),
            RaidMark.Waypoint => L("RaidLeg", Index + 1),
            RaidMark.Rally => L("RallyPoint"),
            _ => L("RaidExitPoint")
        };
        public LatLon Get(TorpedoManeuverState state) => Kind switch
        {
            RaidMark.Objective => state.objectivePosition,
            RaidMark.Waypoint => Index < state.missionRoute.Count ? state.missionRoute[Index] : null,
            RaidMark.Rally => state.rallyPosition,
            _ => state.withdrawalPoint
        };
    }

    void RaidRow(VisualElement parent, RaidPoint point)
    {
        var row = DivisionRow(parent, point.Title);
        raidButtons[point] = DivisionButton(row, "set" + point.Id, "", () => StartRaidEdit(point));
        var clear = DivisionButton(row, "clear" + point.Id, "×", () => ApplyRaidPoint(point, null));
        clear.AddToClassList("raid-remove");
        clear.tooltip = L("RemoveRaidPoint", point.Title);
    }

    void RefreshRaidRows(TorpedoManeuverState state, bool expanded)
    {
        while (waypointCount > state.missionRoute.Count)
        {
            raidButtons.Remove(new(RaidMark.Waypoint, --waypointCount));
            waypointRows.RemoveAt(waypointCount);
        }
        while (waypointCount < state.missionRoute.Count)
            RaidRow(waypointRows, new(RaidMark.Waypoint, waypointCount++));
        // The overlay uses the waypoint keys even when the editor is closed.
        if (!expanded) return;
        bool any = false;
        foreach (var pair in raidButtons)
        {
            var button = pair.Value;
            var position = pair.Key.Get(state);
            any |= position != null;
            button.text = position == null ? L("PlaceRaidPoint") : $"{position.LatDeg:F3}°, {position.LonDeg:F3}°";
            button.tooltip = position == null ? L("PlaceRaidHint", pair.Key.Title) :
                PointCoordinates(position) + "\n" + L("DragRaidHint");
            button.parent[2].SetEnabled(position != null);
        }
        repeatRaid.SetValueWithoutNotify(state.repeatAttack);
        clearPoints.SetEnabled(any || state.withdrawalCourseDeg >= 0);
    }

    void ApplyRaidPoint(RaidPoint point, LatLon position)
    {
        CancelRaidEdit();
        var leader = divisionLeader;
        if (leader?.TorpedoPlan is not { mission: TorpedoMission.IndependentAttack } state) return;
        var route = state.missionRoute.ToList();
        if (point.Kind == RaidMark.Waypoint)
        {
            if (position == null) route.RemoveAt(point.Index);
            else if (point.Index == route.Count) route.Add(position);
            else route[point.Index] = position;
        }
        Tactical(() => Session.SetTorpedoMission(leader.objectId, state.mission,
            point.Kind == RaidMark.Objective ? position : state.objectivePosition,
            point.Kind == RaidMark.Rally ? position : state.rallyPosition, route, state.repeatAttack,
            point.Kind == RaidMark.Exit ? position : state.withdrawalPoint,
            point.Kind == RaidMark.Exit || state.withdrawalCourseDeg < 0 ? null : state.withdrawalCourseDeg,
            preservePause: true));
    }

    RaidPoint? raidEdit;
    LatLon raidPreview;
    int raidPointer = -1;
    VisualElement raidNotice, raidLayer;
    Label raidPrompt;
    readonly Dictionary<RaidPoint, Label> raidPins = new();
    readonly List<RaidPoint> stalePins = new();
    Vector2 raidStart, pinOffset;
    Vector2? pinDragOrigin;
    readonly Vector2[] raidArea = new Vector2[48];
    bool areaVisible;
    Vector3 areaCenter;
    Matrix4x4 areaView;
    Rect areaViewport;

    void SetupRaidOverlay()
    {
        raidLayer = new VisualElement { name = "raidLayer", pickingMode = PickingMode.Ignore };
        raidLayer.generateVisualContent += DrawRaid;
        AddBelowHud(raidLayer);
        raidNotice = new VisualElement { name = "raidNotice" };
        raidNotice.AddToClassList("hud-overlay");
        raidNotice.AddToClassList("hidden");
        raidNotice.Add(raidPrompt = new Label());
        DivisionButton(raidNotice, "cancelRaidEdit", L("Cancel"), CancelRaidEdit);
        mapInput.Add(raidNotice);
    }

    void StartRaidEdit(RaidPoint point)
    {
        CancelRaidEdit();
        CloseContext();
        raidEdit = point;
        var hint = point.Kind switch
        {
            RaidMark.Objective => L("ObjectiveHint", TorpedoManeuverState.ObjectiveRadiusYards),
            RaidMark.Waypoint => L("WaypointHint"),
            RaidMark.Rally => L("RallyHint"),
            _ => L("ExitHint")
        };
        raidPrompt.text = L("PlaceRaidHint", point.Title) + "\n" + hint;
        raidNotice.RemoveFromClassList("hidden");
    }

    void CancelRaidEdit()
    {
        int id = raidPointer;
        raidPointer = -1;
        raidPreview = null;
        pinOffset = default;
        pinDragOrigin = null;
        raidEdit = null;
        raidNotice?.AddToClassList("hidden");
        if (id >= 0 && mapInput.HasPointerCapture(id)) mapInput.ReleasePointer(id);
    }

    bool BeginRaidPointer(PointerDownEvent e)
    {
        if (raidEdit.HasValue && e.button == 1)
        {
            CancelRaidEdit();
            e.StopPropagation();
            return true;
        }
        if (e.button != 0 || raidPointer >= 0 || World.OnDeck || Session?.IsObserverMode == true || !divisionPanel.enabledInHierarchy ||
            divisionLeader?.TorpedoPlan?.mission != TorpedoMission.IndependentAttack) return false;
        if (!raidEdit.HasValue)
        {
            foreach (var pin in raidPins)
            {
                if (pin.Value.resolvedStyle.display == DisplayStyle.None ||
                    !pin.Value.worldBound.Contains(e.position)) continue;
                StartRaidEdit(pin.Key);
                pinDragOrigin = (Vector2)e.position;
                pinOffset = pin.Value.worldBound.center - pinDragOrigin.Value;
                break;
            }
        }
        if (!raidEdit.HasValue) return false;
        raidPointer = e.pointerId;
        mapInput.CapturePointer(raidPointer);
        MoveRaidPointer(e);
        e.StopPropagation();
        return true;
    }

    bool MoveRaidPointer(IPointerEvent e)
    {
        if (raidPointer != e.pointerId) return false;
        Vector2 p = e.position;
        if (pinDragOrigin is Vector2 origin)
        {
            if ((p - origin).sqrMagnitude < 16) return true;
            pinDragOrigin = null;
        }
        raidPreview = mapInput.worldBound.Contains(p) && !IsHudTarget(root.panel.Pick(p)) &&
            World.SeaPoint(PanelToScreen(p + pinOffset), out var point) ? point : null;
        return true;
    }

    bool EndRaidPointer(PointerUpEvent e)
    {
        if (!MoveRaidPointer(e)) return false;
        e.StopPropagation();
        activeTouchPointers.Remove(e.pointerId);
        if (raidEdit is RaidPoint point && raidPreview != null && !busy && !modal) ApplyRaidPoint(point, raidPreview);
        else CancelRaidEdit();
        return true;
    }

    bool RaidProjection(Vector3 position, out Vector2 local)
    {
        var p = World.ViewCamera.WorldToScreenPoint(position);
        local = mapInput.WorldToLocal(RuntimePanelUtils.ScreenToPanel(root.panel, new(p.x, Screen.height - p.y)));
        return p.z > 0;
    }

    void UpdateRaidOverlay()
    {
        var leader = divisionLeader;
        if (raidEdit.HasValue && Session.IsObserverMode) CancelRaidEdit();
        bool active = leader != null && leader == SelectedShip && !World.OnDeck &&
            leader.TorpedoPlan?.mission == TorpedoMission.IndependentAttack;
        raidLayer.EnableInClassList("hidden", !active);
        if (!active)
        {
            if (raidEdit.HasValue) CancelRaidEdit();
            return;
        }
        var state = leader.TorpedoPlan;
        bool paused = leader.pausedTorpedoManeuver != null;
        bool changed = paused != lastPaused || state.repeatAttack != lastRepeat ||
            state.mode != lastMode || state.passedExit != lastPassedExit;
        foreach (var pin in raidPins.Keys)
            if (!raidButtons.ContainsKey(pin) && raidEdit != pin) stalePins.Add(pin);
        foreach (var key in stalePins)
        {
            raidPins[key].RemoveFromHierarchy();
            raidPins.Remove(key);
            changed = true;
        }
        stalePins.Clear();
        void UpdatePin(RaidPoint point)
        {
            var pos = raidEdit == point && raidPreview != null ? raidPreview : point.Get(state);
            raidPins.TryGetValue(point, out var label);
            if (pos == null)
            {
                if (label != null) { label.RemoveFromHierarchy(); raidPins.Remove(point); changed = true; }
                return;
            }
            var world = World.Project(pos.LatDeg, pos.LonDeg);
            bool visible = RaidProjection(world, out var p);
            if (label == null)
            {
                label = new Label(point.Kind == RaidMark.Waypoint ? (point.Index + 1).ToString() : point.Title)
                    { name = "pin" + point.Id, pickingMode = PickingMode.Ignore };
                label.AddToClassList("raid-pin");
                label.AddToClassList("raid-" + point.Kind);
                raidPins[point] = label;
                raidLayer.Add(label);
            }
            label.EnableInClassList("raid-drag", raidEdit == point);
            if (label.userData is not Vector2 old || old != p || label.ClassListContains("hidden") == visible)
            {
                label.userData = p;
                label.style.left = p.x;
                label.style.top = p.y;
                label.EnableInClassList("hidden", !visible);
                changed = true;
            }
            if (point.Kind != RaidMark.Objective) return;
            // The 48 perimeter points only change with the camera, viewport or objective.
            var camera = World.ViewCamera;
            var view = camera.projectionMatrix * camera.worldToCameraMatrix;
            if (world == areaCenter && areaView == view && areaViewport == mapInput.worldBound) return;
            areaCenter = world;
            areaView = view;
            areaViewport = mapInput.worldBound;
            bool wasVisible = areaVisible;
            areaVisible = visible;
            for (int i = 0; i < raidArea.Length && areaVisible; i++)
            {
                float a = i * 2 * Mathf.PI / raidArea.Length;
                var offset = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * (TorpedoManeuverState.ObjectiveRadiusYards * .9144f);
                areaVisible = RaidProjection(world + offset, out var edge);
                changed |= raidArea[i] != edge;
                raidArea[i] = edge;
            }
            changed |= wasVisible != areaVisible;
        }
        foreach (var point in raidButtons.Keys) UpdatePin(point);
        if (raidEdit.HasValue && !raidButtons.ContainsKey(raidEdit.Value)) UpdatePin(raidEdit.Value);
        if (!RaidProjection(World.DisplayPosition(leader), out var start)) start = new(float.NaN, 0);
        if (changed || start != raidStart || lastLeg != state.routeIndex)
        {
            raidStart = start;
            lastLeg = state.routeIndex;
            lastPaused = paused;
            lastRepeat = state.repeatAttack;
            lastMode = state.mode;
            lastPassedExit = state.passedExit;
            raidLayer.MarkDirtyRepaint();
        }
    }

    int lastLeg;
    TorpedoManeuver lastMode;
    bool lastPaused, lastRepeat, lastPassedExit;
    void DrawRaid(MeshGenerationContext context)
    {
        if (divisionLeader?.TorpedoPlan is not { } state) return;
        var painter = context.painter2D;
        var cyan = new Color(.38f,.92f,1f);
        var amber = new Color(1f,.79f,.32f);
        Vector2? At(RaidPoint key) => raidPins.TryGetValue(key, out var pin) && !pin.ClassListContains("hidden")
            ? (Vector2)pin.userData : null;
        void Leg(Vector2? from, Vector2? to, Color color)
        {
            if (from is not Vector2 a || to is not Vector2 b || !float.IsFinite(a.x)) return;
            var delta = b - a;
            if (delta.sqrMagnitude < 4) return;
            painter.strokeColor = color;
            painter.lineWidth = 2;
            painter.BeginPath();
            if (lastPaused)
            {
                // A saved route is still editable, but is not the current course.
                int count = Mathf.Clamp(Mathf.CeilToInt(delta.magnitude / 14), 1, 96);
                var step = delta / count;
                for (int i = 0; i < count; i++)
                {
                    painter.MoveTo(a + step * i);
                    painter.LineTo(a + step * (i + .55f));
                }
                painter.Stroke();
                return;
            }
            painter.MoveTo(a);
            painter.LineTo(b);
            if (delta.magnitude > 42)
            {
                var tip = a + delta * .58f;
                var back = delta.normalized * 9;
                var side = new Vector2(-back.y, back.x) * .55f;
                painter.MoveTo(tip - back + side);
                painter.LineTo(tip);
                painter.LineTo(tip - back - side);
            }
            painter.Stroke();
        }
        var objective = At(new(RaidMark.Objective));
        if (objective.HasValue && areaVisible)
        {
            painter.BeginPath();
            painter.MoveTo(raidArea[0]);
            for (int i = 1; i < raidArea.Length; i++) painter.LineTo(raidArea[i]);
            painter.ClosePath();
            painter.fillColor = new Color(1f,.75f,.22f,.07f);
            painter.Fill();
            painter.lineWidth = 1.5f;
            painter.strokeColor = amber;
            painter.Stroke();
        }
        var exit = At(new(RaidMark.Exit));
        if (state.mode == TorpedoManeuver.Withdraw ||
            (state.mode == TorpedoManeuver.BreakAway && state.sortieStarted && !state.repeatAttack))
        {
            if (!state.passedExit) Leg(raidStart, exit, new Color(1,.57f,.48f));
            return;
        }
        var rally = At(new(RaidMark.Rally));
        if (!lastPaused && state.mode is TorpedoManeuver.BreakAway or TorpedoManeuver.Regroup or TorpedoManeuver.Rally)
        {
            if (state.mode != TorpedoManeuver.BreakAway) Leg(raidStart, rally, new Color(.46f,.97f,.69f));
            return;
        }
        Vector2? prev = raidStart;
        int first = lastPaused || state.NextAttackWaypoint != null ? lastLeg : waypointCount;
        for (int i = first; i <= waypointCount; i++)
        {
            var waypoint = At(new(RaidMark.Waypoint, i));
            if (waypoint == null) continue;
            Leg(prev, waypoint, cyan);
            prev = waypoint;
        }
        Leg(prev, objective, cyan);
        if (state.repeatAttack) Leg(objective ?? prev, rally, new Color(.46f,.97f,.69f));
        Leg(objective ?? prev, exit, new Color(1,.57f,.48f));
    }
}
