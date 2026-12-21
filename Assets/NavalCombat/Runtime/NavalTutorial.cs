using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    public const string TutorialScenario = "TT - Naval Basics.scen.xml";
    BattleTutorial tutorial;

    void StopTutorial()
    {
        tutorial?.Remove();
        tutorial = null;
    }

    sealed class BattleTutorial
    {
        enum Step { Zoom, Pan, Orbit, View, Select, Course, Speed, Follow, Links, Attack, Clock, Report, Done }

        readonly NavalGame game;
        readonly ShipLog lead, wing, enemy;
        readonly VisualElement layer, panel, marker, progress, navigation, finish;
        readonly Label counter, prompt;
        readonly Button back, skip, dismiss, locate, resume, home;
        readonly Image mouse;
        readonly VisualElement viewport, speedRow;
        Button suggestedCommand;
        Step step;
        (Vector3 focus, float distance, Vector2 angles) startView;
        bool switched, ordered, running, inspected, alreadyDone;
        bool marked, canLocate;
        string instruction, language;
        BattleSession Session => game.Session;
        NavalWorld World => game.World;
        static string T(string key) => NavalText.Instance.Text("Ui.Tutorial." + key);

        public BattleTutorial(NavalGame game)
        {
            this.game = game;
            // The training scenario lists the two friendly cruisers first, in sailing order.
            var ships = Session.GameState.shipLogs;
            (lead, wing, enemy) = (ships[0], ships[1], ships[2]);
            viewport = game.Q<VisualElement>("viewport");
            speedRow = game.Q<Slider>("speedSlider").parent;
            layer = new VisualElement { name = "tutorialLayer", pickingMode = PickingMode.Ignore };
            game.Q<VisualElement>("battle").Add(layer);
            marker = new VisualElement { name = "tutorialTarget", pickingMode = PickingMode.Ignore };
            marker.Add(new VisualElement { name = "tutorialArrow", pickingMode = PickingMode.Ignore });
            layer.Add(marker);
            panel = new VisualElement { name = "tutorialPanel" };
            panel.AddToClassList("hud-overlay");
            layer.Add(panel);
            navigation = new VisualElement { name = "tutorialNav" };
            panel.Add(navigation);
            counter = new Label { name = "tutorialCount" };
            navigation.Add(counter);
            Button Control(VisualElement parent, string id, System.Action action)
            {
                var button = new Button(action) { name = id };
                parent.Add(button);
                return button;
            }
            locate = Control(navigation, "tutorialLocate", Frame);
            back = Control(navigation, "tutorialBack", () => Enter(step - 1));
            skip = Control(navigation, "tutorialSkip", Next);
            dismiss = Control(navigation, "tutorialDismiss", game.StopTutorial);
            dismiss.text = "×";
            game.tooltips.AttachTooltip(dismiss, above: true, alignRight: true);
            var task = new VisualElement { name = "tutorialTask" };
            panel.Add(task);
            mouse = new Image { pickingMode = PickingMode.Ignore };
            task.Add(mouse);
            prompt = new Label { name = "tutorialPrompt" };
            task.Add(prompt);
            finish = new VisualElement { name = "tutorialFinish" };
            panel.Add(finish);
            home = Control(finish, "tutorialHome", MenuNavigation.Return);
            resume = Control(finish, "tutorialResume", () =>
            {
                game.StopTutorial();
                if (Session.Speed == SimulationSpeed.Paused) Session.TogglePause();
            });
            resume.AddToClassList("primary");
            var track = new VisualElement { name = "tutorialTrack" };
            panel.Add(track);
            progress = new VisualElement { name = "tutorialProgress" };
            track.Add(progress);
            game.Select(null);
            // Space normally starts at 60×. Leave time to see the turn on the first run.
            Session.SetSimulationSpeed(SimulationSpeed.Fast);
            Session.SetSimulationSpeed(SimulationSpeed.Paused);
            Enter(Step.Zoom);
        }

        public void Remove()
        {
            suggestedCommand?.RemoveFromClassList("tutorial-command");
            layer.RemoveFromHierarchy();
        }

        void Frame()
        {
            World.Follow = false;
            World.FrameBattleStart(false, lead);
            if (step == Step.Clock)
            {
                // Keep the firing ships and their target in the same view.
                World.Orbit(new Vector2(-140, 40));
                return;
            }
            World.CenterOn(step == Step.Attack && HasAttacker ? enemy : lead);
            World.Zoom(step == Step.Zoom ? 14 : 8);
            if (step == Step.Zoom) World.Orbit(new Vector2(-195, 175));
        }

        bool HasAttacker => game.SelectedShip == lead || game.SelectedShip == wing;
        bool OrderMet => step switch
        {
            Step.Speed => Math.Abs(lead.desiredSpeedKnots - 12) < .5,
            Step.Follow => wing.controlMode == ControlMode.FollowTarget && wing.followedTargetObjectId == lead.objectId,
            Step.Attack => lead.shipLevelFiringTargetObjectId == enemy.objectId || wing.shipLevelFiringTargetObjectId == enemy.objectId,
            _ => false
        };

        void Enter(Step next)
        {
            step = next;
            switched = ordered = running = inspected = false;
            // Back lets the player review an order without undoing it or skipping forward again.
            alreadyDone = OrderMet;
            game.CloseContext();
            if (step is Step.Zoom or Step.Select or Step.Follow or Step.Attack or Step.Clock) Frame();
            if (step == Step.Select) game.Select(null);
            if (step == Step.Speed && alreadyDone) game.Select(lead);
            if (step == Step.Speed)
            {
                game.shipSection.value = true;
                game.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            }
            if (step == Step.Report)
            {
                if (!HasAttacker) game.Select(lead);
                game.damageSection.value = true;
                game.Q<ScrollView>("inspector").ScrollTo(game.damageSection);
            }
            startView = World.MapView;
            if (Session.Speed != SimulationSpeed.Paused) Session.SetSimulationSpeed(SimulationSpeed.Paused);
            back.SetEnabled(step != Step.Zoom);
            bool done = step == Step.Done;
            finish.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
            skip.style.display = back.style.display = dismiss.style.display = done ? DisplayStyle.None : DisplayStyle.Flex;
            progress.style.width = Length.Percent(100f * Mathf.Min((int)step + 1, (int)Step.Done) / (int)Step.Done);
            Localize();
        }

        void Localize()
        {
            language = NavalText.Instance.Culture;
            instruction = null;
            counter.text = step == Step.Done ? T("Complete") : $"{NavalText.Instance.Text("Ui.Main.Tutorial")}   {1 + (int)step} / {(int)Step.Done}";
            back.text = T("Back");
            skip.text = alreadyDone ? U("Ui.Next") : T("Skip");
            dismiss.tooltip = T("Dismiss");
            locate.text = T("Locate");
            home.text = MenuNavigation.ReturnLabel;
            resume.text = T("Continue");
        }

        void Next() => Enter(step + 1);

        public void CourseOrdered(ShipLog ship)
        {
            if (step == Step.Course && ship == lead)
                ordered = Mathf.Abs(Mathf.DeltaAngle((float)ship.desiredHeadingDeg, CourseBearing)) < 18;
        }

        const float CourseBearing = 40f;
        void Task(string key, string button = null)
        {
            if (key == instruction) return;
            instruction = key;
            prompt.text = T(key);
            mouse.style.display = button == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (button != null) mouse.vectorImage = Resources.Load<VectorImage>("Naval/HudIcons/mouse-" + button);
        }

        void Mark(Rect rect, bool circle)
        {
            if (!(rect.width > 0 && rect.height > 0)) return;
            marked = true;
            marker.EnableInClassList("tutorial-ring", circle);
            marker.style.left = rect.x - 3;
            marker.style.top = rect.y - 3;
            marker.style.width = rect.width + 6;
            marker.style.height = rect.height + 6;
            marker.style.opacity = .83f + .17f * Mathf.Cos(Time.unscaledTime * 4);
        }

        void Highlight(VisualElement element)
        {
            if (element != null) Mark(layer.WorldToLocal(element.worldBound), false);
        }

        void Point(Vector3 position)
        {
            var p = World.ViewCamera.WorldToScreenPoint(position);
            var screen = RuntimePanelUtils.ScreenToPanel(game.root.panel, new Vector2(p.x, Screen.height - p.y));
            canLocate = true;
            if (p.z <= 0 || !viewport.worldBound.Contains(screen) || IsHudTarget(game.root.panel.Pick(screen))) return;
            var center = layer.WorldToLocal(screen);
            Mark(new Rect(center.x - 19, center.y - 19, 38, 38), true);
        }

        bool Selected(ShipLog ship)
        {
            if (game.SelectedShip == ship) return true;
            Task(ship == lead ? "Select" : "SelectWing", "left");
            Point(World.DisplayPosition(ship));
            return false;
        }

        void Order(ShipLog target, string key, string command)
        {
            Task(key, "right");
            if (game.contextMenu?.userData != target)
            {
                suggestedCommand = null;
                Point(World.DisplayPosition(target));
                return;
            }
            // The context menu is drawn above the battle HUD, including the map marker.
            if (suggestedCommand?.parent == game.contextMenu) return;
            suggestedCommand = game.contextMenu.Children().OfType<Button>().FirstOrDefault(b => b.text == command);
            suggestedCommand?.AddToClassList("tutorial-command");
        }

        public void Update()
        {
            if (Session.Phase != BattlePhase.Running) { game.StopTutorial(); return; }
            if (language != NavalText.Instance.Culture) Localize();
            if (game.modal)
            {
                layer.style.display = DisplayStyle.None;
                if (game.pages.TryPeek(out var page))
                    inspected |= (step == Step.Links && page.Body.name == "dynamicUnits")
                        || (step == Step.Report && page.Body.name == "victoryReport");
                return;
            }
            layer.style.display = DisplayStyle.Flex;
            marked = canLocate = false;
            UpdateTask();
            marker.style.display = marked ? DisplayStyle.Flex : DisplayStyle.None;
            locate.style.display = canLocate ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void UpdateTask()
        {
            if (inspected) { Next(); return; }
            if (World.ViewMode == "Bridge")
            {
                Task("Return");
                Highlight(game.Q<Button>("threeD"));
                return;
            }
            if (OrderMet)
            {
                // Dragging past 12 kn on the way to another speed doesn't count.
                if (!alreadyDone && (step != Step.Speed || UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed != true))
                { Next(); return; }
            }
            else if (alreadyDone)
            {
                alreadyDone = false;
                skip.text = T("Skip");
            }
            var view = World.MapView;
            switch (step)
            {
                case Step.Zoom:
                    Task("Zoom", "scroll");
                    if (Mathf.Abs(view.distance - startView.distance) > .01f * startView.distance) Next();
                    break;
                case Step.Pan:
                    Task("Pan", "middle");
                    if (Vector3.Distance(view.focus, startView.focus) > view.distance * .012f) Next();
                    break;
                case Step.Orbit:
                    Task("Orbit", "middle");
                    if (Vector2.Distance(view.angles, startView.angles) > 3) Next();
                    break;
                case Step.View:
                    if (World.ViewMode == "Chart") switched = true;
                    if (switched && World.ViewMode == "3D") { Next(); break; }
                    Task(switched ? "ThreeD" : "Chart");
                    Highlight(game.Q<Button>(switched ? "threeD" : "chart"));
                    break;
                case Step.Select:
                    if (Selected(lead)) Next();
                    break;
                case Step.Course:
                    if (!Selected(lead)) break;
                    if (ordered) { Next(); break; }
                    Task("Course", "right");
                    Point(World.DisplayPosition(lead) + Quaternion.Euler(0, CourseBearing, 0) * Vector3.forward * 540);
                    break;
                case Step.Speed:
                    if (!Selected(lead)) break;
                    Task("Speed");
                    Highlight(game.shipSection.value ? speedRow : game.shipSection);
                    break;
                case Step.Follow:
                    if (Selected(wing)) Order(lead, "Follow", L("Follow"));
                    break;
                case Step.Links:
                    Task("Links");
                    Highlight(game.fleetDynamic);
                    break;
                case Step.Attack:
                    if (!HasAttacker) { Selected(wing); break; }
                    if (instruction == "SelectWing") Frame();
                    Order(enemy, "Attack", U("Core.TheaterPosture.Attack"));
                    break;
                case Step.Clock:
                    if (Session.Speed != SimulationSpeed.Paused) running = true;
                    else if (running) { Next(); break; }
                    bool accelerate = running && Session.Speed < SimulationSpeed.VeryFast;
                    Task(accelerate ? "Faster" : running ? "Pause" : "Play");
                    Highlight(game.Q<Button>(accelerate ? "speed20" : "pause"));
                    break;
                case Step.Report:
                    Task("Report");
                    Highlight(game.Q<Button>("report"));
                    break;
                case Step.Done:
                    Task("Done");
                    break;
            }
        }
    }
}
}
