using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    VisualElement replayPanel, replayMap;
    Label replayClock, replayInfo, replayElapsed;
    Button replayEvents;
    DropdownField replayRate;
    ReplayJournal journal;
    Slider replaySlider;
    Button replayPlay, replayChart, replayModels, replayFollow;
    ShipLog replaySelection;
    readonly Dictionary<ShipLog, Label> replayLabels = new();
    readonly List<Rect> replayTaken = new();

    void BuildReplayControls()
    {
        replayPanel = new VisualElement { name = "replayPanel" };
        var parent = dialogLayer.parent;
        parent.Insert(parent.IndexOf(dialogLayer), replayPanel);

        VisualElement Bar()
        {
            var bar = new VisualElement();
            bar.AddToClassList("toolbar");
            bar.AddToClassList("replay-bar");
            replayPanel.Add(bar);
            return bar;
        }
        var top = Bar();
        var badge = new Label(Message("REPLAY", "リプレイ", "回放", "回放")) { name = "replayBadge" };
        top.Add(badge);
        var title = new Label(Replay.Tape.Title) { name = "replayTitle", tooltip = Replay.Tape.Title };
        top.Add(title);
        var views = new List<string> { Message("All fleets", "全艦隊", "全知视角", "全知視角") };
        views.AddRange(Replay.Display.RootGroups.Select(group => group.GetMemberName()));
        var view = new DropdownField(views, 0) { name = "replayView" };
        view.RegisterValueChangedCallback(_ =>
        {
            Replay.SetViewpoint(view.index - 1);
            SelectReplayShip(null);
            journal.Reset();
            ResetReplayEffects();
            World.Fit();
        });
        top.Add(view);
        replayChart = ActionButton(top, "2D", () => World.SetMode("Chart"));
        replayModels = ActionButton(top, "3D", () => World.SetMode("3D"));
        replayChart.name = "replayChart";
        replayModels.name = "replayModels";
        ActionButton(top, Message("Fit", "全景", "全景", "全景"), () => { World.Follow = false; World.Fit(); });
        ActionButton(top, Message("Exit replay", "終了", "退出回放", "退出回放"), ExitReplay).name = "exitReplay";

        var body = new VisualElement { name = "replayBody" };
        body.AddToClassList("columns");
        replayPanel.Add(body);
        replayMap = new VisualElement { name = "replayMap", focusable = true };
        body.Add(replayMap);
        BindReplayMap();
        foreach (var ship in Replay.Display.GameState.shipLogs.OrderByDescending(s => s.shipClass?.displacementTons ?? 0))
        {
            var label = new Label(ship.GetMemberName()) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("ship-label");
            replayMap.Add(label);
            replayLabels.Add(ship, label);
        }

        var info = Bar();
        replayInfo = new Label { name = "replayInfo" };
        info.Add(replayInfo);
        replayEvents = ActionButton(info, "", () => journal.Toggle());
        replayEvents.name = "replayEvents";
        replayFollow = ActionButton(info, Message("Follow", "追尾", "跟随镜头", "跟隨鏡頭"), () =>
        {
            World.Follow = !World.Follow;
            if (World.Follow && replaySelection != null) World.CenterOn(replaySelection, 900);
        });
        replayFollow.name = "replayFollow";
        var controls = Bar();
        controls.name = "replayControls";
        replayClock = new Label { name = "replayClock" };
        controls.Add(replayClock);
        ActionButton(controls, "−2 min", () => SeekReplay(Replay.Seconds - 120)).name = "replayBack";
        replayPlay = ActionButton(controls, "", ToggleReplay);
        replayPlay.name = "replayPlay";
        replayPlay.AddToClassList("primary");
        ActionButton(controls, "+2 min", () => SeekReplay(Replay.Seconds + 120)).name = "replayNext";
        replaySlider = new Slider(0, Replay.Tape.Duration) { name = "replaySlider" };
        replaySlider.RegisterValueChangedCallback(e => SeekReplay(e.newValue));
        var timeline = new VisualElement { name = "replayTimeline" };
        controls.Add(timeline);
        journal = new ReplayJournal(this, body, timeline);
        timeline.Add(replaySlider);
        replayElapsed = new Label { name = "replayElapsed" };
        controls.Add(replayElapsed);
        var rates = new[] { SimulationSpeed.Realtime, SimulationSpeed.Fast, SimulationSpeed.VeryFast,
            SimulationSpeed.Maximum, SimulationSpeed.Extreme, SimulationSpeed.Accelerated };
        replayRate = new DropdownField(rates.Select(r => $"{(int)r}×").ToList(), 1) { name = "replayRate" };
        replayRate.RegisterValueChangedCallback(_ => Replay.Rate = rates[replayRate.index]);
        controls.Add(replayRate);
        replayMap.Focus();
    }

    void BindReplayMap()
    {
        int pointer = -1;
        Vector2 last = default, down = default;
        bool moved = false, orbit = false;
        replayMap.RegisterCallback<WheelEvent>(e => { ZoomMap(e.delta.y); e.StopPropagation(); });
        replayMap.RegisterCallback<PointerDownEvent>(e =>
        {
            if (pointer != -1) return;
            pointer = e.pointerId;
            moved = false;
            last = down = e.position;
            orbit = e.shiftKey || e.button == 1;
            replayMap.Focus();
            replayMap.CapturePointer(pointer);
        });
        replayMap.RegisterCallback<PointerMoveEvent>(e =>
        {
            if (pointer != e.pointerId) return;
            Vector2 point = e.position;
            moved |= (point - down).sqrMagnitude > 9;
            if (!moved) return;
            var delta = point - last;
            last = point;
            delta.y *= -1;
            if (orbit && World.ViewMode == "3D") World.Orbit(delta);
            else World.Pan(delta);
        });
        replayMap.RegisterCallback<PointerUpEvent>(e =>
        {
            if (pointer != e.pointerId) return;
            replayMap.ReleasePointer(pointer);
            pointer = -1;
            if (!moved)
            {
                var ship = World.Pick(PanelToScreen(e.position), 12);
                SelectReplayShip(ship);
                journal.MapPick(ship);
                if (e.clickCount == 2 && ship != null) World.CenterOn(ship, 900);
            }
        });
        replayMap.RegisterCallback<PointerCaptureOutEvent>(_ => pointer = -1);
    }

    void SelectReplayShip(ShipLog ship)
    {
        replaySelection = ship;
        World.SelectedId = ship?.objectId;
        World.Follow = false;
    }

    void ResetReplayEffects()
    {
        World.ResetReplayMotion();
        audioPlayer.StopEffects();
    }

    void SeekReplay(double seconds)
    {
        try
        {
            Replay.Seek(seconds);
            journal.Reset();
            ResetReplayEffects();
            SyncReplay();
        }
        catch (Exception ex) { ExitReplay(); ReplayError(ex.Message); }
    }

    void ToggleReplay()
    {
        if (Replay.Seconds >= Replay.Tape.Duration) SeekReplay(0);
        if (Replay != null) Replay.Playing = !Replay.Playing;
    }

    void UpdateReplay()
    {
        var keys = Keyboard.current;
        if (keys?.escapeKey.wasPressedThisFrame == true) { ExitReplay(); return; }
        if (keys != null)
        {
            if (keys.spaceKey.wasPressedThisFrame) ToggleReplay();
            if (keys.leftArrowKey.wasPressedThisFrame) SeekReplay(Replay.Seconds - 1);
            if (keys.rightArrowKey.wasPressedThisFrame) SeekReplay(Replay.Seconds + 1);
            if (Replay == null) return;
            ReadMapNavigation(keys);
        }
        try
        {
            audioPlayer.SetPresentationState(Replay.Playing, false, World);
            // Loading the first 3D models can consume the entire short review in one frame.
            float elapsed = Time.unscaledDeltaTime;
            Replay.Advance(Replay.Reviewing ? Mathf.Min(elapsed, .25f) : elapsed);
            SyncReplay();
        }
        catch (Exception ex) { ExitReplay(); ReplayError(ex.Message); }
    }

    void SyncReplay()
    {
        var display = Replay.Display;
        var now = display.GameState.scenarioState.dateTime;
        replayClock.text = display.ToScenarioTime(now).ToString("HH:mm:ss");
        replaySlider.SetValueWithoutNotify((float)Replay.Seconds);
        replayElapsed.text = $"{TimeSpan.FromSeconds((int)Replay.Seconds):c} / {TimeSpan.FromSeconds(Replay.Tape.Duration):c}";
        var activity = Replay.Activity;
        replayEvents.text = $"{Message("Last 10 s","直近10秒","近 10 秒","近 10 秒")}   {Message("Hits","命中","命中","命中")} {activity.Hits}/{activity.Rounds}   ·   {Message("Torpedoes","魚雷","鱼雷发射","魚雷發射")} {activity.Launches}     {journal.ToggleText}";
        replayRate.SetValueWithoutNotify($"{(int)Replay.PlaybackRate}×");
        replayRate.SetEnabled(!Replay.Reviewing);
        replayPlay.text = Replay.Playing ? Message("Pause","一時停止","暂停","暫停") : Message("Play","再生","播放","播放");
        replayChart.EnableInClassList("command-selected", World.ViewMode == "Chart");
        replayModels.EnableInClassList("command-selected", World.ViewMode == "3D");
        if (replaySelection != null && (!replaySelection.IsOnMap() || !display.CanDisplay(replaySelection)))
            SelectReplayShip(null);
        replayFollow.SetEnabled(replaySelection != null);
        replayFollow.EnableInClassList("command-selected", World.Follow);
        journal.Sync();
        var s = replaySelection;
        if (s == null)
            replayInfo.text = Message("Select a ship · Drag to pan · Right drag to orbit in 3D · Wheel to zoom · Space to play",
                "艦を選択 · ドラッグで移動 · 右ドラッグで3D回転 · ホイールで拡大縮小 · スペースで再生",
                "点击选舰 · 拖动平移 · 3D 右键拖动旋转 · 滚轮缩放 · 空格播放",
                "點擊選艦 · 拖動平移 · 3D 右鍵拖動旋轉 · 滾輪縮放 · 空格播放");
        else
        {
            string summary = $"{s.GetMemberName()}   ·   {s.headingDeg:000}°   ·   {s.speedKnots:0.0} kn   ·   ";
            replayInfo.text = summary + (display.IsContact(s)
                ? NavalText.Instance.GetEnum(ShipTypeLossItem.ClassifyDamage(s))
                : $"{NavalText.Instance.GetEnum(s.operationalState)}   ·   {Message("Damage","損傷","损伤","損傷")} {s.damagePoint / Math.Max(1, s.shipClass.damagePoint):P1}   ·   " +
                  $"{Message("Flooded spaces","浸水区画","进水舱室","進水艙室")} {s.dynamicStatus.engineRoomFloodingHits + s.dynamicStatus.boilerRoomFloodingHits}");
        }
    }

    void LayoutReplayLabels()
    {
        replayTaken.Clear();
        journal.DrawFocus();
        var target = journal.Focus?.Target;
        var shooter = journal.Focus?.Shooter;
        if (target != null) Place(target, replayLabels[target]);
        if (shooter != null && shooter != target) Place(shooter, replayLabels[shooter]);
        if (replaySelection != null && replaySelection != target && replaySelection != shooter)
            Place(replaySelection, replayLabels[replaySelection]);
        foreach (var (ship,label) in replayLabels)
            if (ship != replaySelection && ship != target && ship != shooter) Place(ship,label);

        void Place(ShipLog ship, Label label)
        {
            if (!ship.IsOnMap() || !Replay.Display.CanDisplay(ship))
            {
                label.style.display = DisplayStyle.None;
                return;
            }
            var p = World.ViewCamera.WorldToScreenPoint(World.DisplayPosition(ship));
            var at = replayMap.WorldToLocal(RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(p.x, Screen.height-p.y)));
            bool highlight = ship == shooter || ship == target;
            var box = new Rect(at.x + (highlight ? 17 : 8), at.y - 10, Math.Min(150, label.text.Length * 9 + 16), 21);
            if (highlight && (box.xMax > replayMap.layout.width || replayTaken.Count != 0 && replayTaken[0].Overlaps(box)))
            {
                box.x = at.x - 17 - box.width;
                if (box.x < 0 || replayTaken.Count != 0 && replayTaken[0].Overlaps(box))
                {
                    box.x = Mathf.Clamp(at.x - box.width / 2, 0, Mathf.Max(0, replayMap.layout.width - box.width));
                    box.y = at.y > 40 ? at.y - 38 : at.y + 17;
                }
            }
            bool show = p.z > 0 && box.xMin >= 0 && box.yMin >= 0 &&
                box.xMax <= replayMap.layout.width && box.yMax <= replayMap.layout.height;
            if (show) foreach (var other in replayTaken) if (other.Overlaps(box)) { show = false; break; }
            label.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            replayTaken.Add(box);
            label.EnableInClassList("friendly", World.IsBlueSide(ship));
            label.EnableInClassList("replay-highlight", highlight);
            label.style.left = box.x;
            label.style.top = box.y;
        }
    }
}
