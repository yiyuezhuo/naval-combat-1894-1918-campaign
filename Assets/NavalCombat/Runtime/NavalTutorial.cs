using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity
{
public sealed partial class NavalGame
{
    public const string TutorialScenario = "TT - Naval Basics.scen.xml";
    public const string MediumTutorialScenario = "TT - Naval Formations.scen.xml";
    BattleTutorial tutorial;

    void StopTutorial()
    {
        tutorial?.Remove();
        tutorial = null;
    }

    abstract class BattleTutorial
    {
        protected readonly NavalGame game;
        readonly VisualElement layer, panel, marker, progress, navigation, finish;
        readonly Label counter, prompt;
        readonly Button back, dismiss, locate, resume, home;
        protected readonly Button skip;
        readonly VisualElement mouseIcons, viewport;
        protected Button suggestedCommand;
        protected bool canLocate, alreadyDone;
        bool marked;
        string instruction, language;
        int index, count;
        readonly string title;
        protected BattleSession Session => game.Session;
        protected NavalWorld World => game.World;
        protected static string T(string key, params object[] args) => NavalText.Instance.Text("Ui.Tutorial." + key, args);

        protected BattleTutorial(NavalGame game, string title)
        {
            this.game = game;
            this.title = title;
            viewport = game.mapInput;
            layer = new VisualElement { name = "tutorialLayer", pickingMode = PickingMode.Ignore };
            game.battleScreen.Insert(game.battleScreen.IndexOf(game.officerFooter),layer);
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
            back = Control(navigation, "tutorialBack", () => Enter(index - 1));
            skip = Control(navigation, "tutorialSkip", Skip);
            dismiss = Control(navigation, "tutorialDismiss", game.StopTutorial);
            dismiss.text = "×";
            game.tooltips.AttachTooltip(dismiss, above: true, alignRight: true);
            var task = new VisualElement { name = "tutorialTask" };
            panel.Add(task);
            mouseIcons = new VisualElement { pickingMode = PickingMode.Ignore };
            mouseIcons.AddToClassList("hint-action");
            task.Add(mouseIcons);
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
        }

        protected abstract void Frame();
        protected abstract void Enter(int next);
        protected abstract void UpdateTask();
        protected virtual void Skip() => Next();
        protected void Next() => Enter(index + 1);
        public virtual void CourseOrdered(ShipLog ship) { }

        protected void ShowStep(int current, int total)
        {
            index = current;
            count = total;
            game.CloseContext();
            suggestedCommand?.RemoveFromClassList("tutorial-command");
            suggestedCommand = null;
            if (Session.Speed != SimulationSpeed.Paused) Session.SetSimulationSpeed(SimulationSpeed.Paused);
            back.SetEnabled(index > 0);
            bool done = index == count;
            finish.style.display = done ? DisplayStyle.Flex : DisplayStyle.None;
            skip.style.display = back.style.display = dismiss.style.display = done ? DisplayStyle.None : DisplayStyle.Flex;
            progress.style.width = Length.Percent(100f * Mathf.Min(index + 1, count) / count);
            Localize();
        }

        void Localize()
        {
            language = NavalText.Instance.Culture;
            instruction = null;
            counter.text = index == count ? T("Complete") : $"{T(title)}   {1 + index} / {count}";
            back.text = T("Back");
            skip.text = alreadyDone ? U("Ui.Next") : T("Skip");
            dismiss.tooltip = T("Dismiss");
            locate.text = T("Locate");
            home.text = MenuNavigation.ReturnLabel;
            resume.text = T("Continue");
        }

        public virtual void Remove()
        {
            suggestedCommand?.RemoveFromClassList("tutorial-command");
            layer.RemoveFromHierarchy();
        }

        protected void Task(string key, string button = null, params object[] args)
        {
            if (key == instruction) return;
            instruction = key;
            prompt.text = T(key, args);
            mouseIcons.Clear();
            mouseIcons.style.display = button == null ? DisplayStyle.None : DisplayStyle.Flex;
            if (button != null) game.AddMouseIcons(mouseIcons, button);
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

        protected void Highlight(VisualElement element)
        {
            if (element != null) Mark(layer.WorldToLocal(element.worldBound), false);
        }

        protected void Point(Vector3 position)
        {
            var p = World.ViewCamera.WorldToScreenPoint(position);
            var screen = RuntimePanelUtils.ScreenToPanel(game.root.panel, new Vector2(p.x, Screen.height - p.y));
            canLocate = true;
            if (p.z <= 0 || !viewport.worldBound.Contains(screen) || IsHudTarget(game.root.panel.Pick(screen))) return;
            var center = layer.WorldToLocal(screen);
            Mark(new Rect(center.x - 19, center.y - 19, 38, 38), true);
        }

        public void Update()
        {
            if (Session.Phase != BattlePhase.Running) { game.StopTutorial(); return; }
            if (language != NavalText.Instance.Culture) Localize();
            layer.style.display = game.modal ? DisplayStyle.None : DisplayStyle.Flex;
            if (game.modal) return;
            marked = canLocate = false;
            if (World.ViewMode == "Bridge")
            {
                Task("Return");
                Highlight(game.Q<Button>("threeD"));
            }
            else UpdateTask();
            marker.style.display = marked ? DisplayStyle.Flex : DisplayStyle.None;
            locate.style.display = canLocate ? DisplayStyle.Flex : DisplayStyle.None;
        }
    }

    sealed class BasicBattleTutorial : BattleTutorial
    {
        enum Step { Zoom, Pan, Orbit, View, Select, Course, Speed, Detach, Follow, Clock, Done }

        readonly ShipLog lead, wing;
        readonly VisualElement speedRow;
        Step step;
        (Vector3 focus, float distance, Vector2 angles) startView;
        bool switched, ordered, running, gunneryStarted;
        DateTime? sailingUntil;

        public BasicBattleTutorial(NavalGame game) : base(game, "Title")
        {
            var ships = Session.GameState.shipLogs;
            (lead, wing) = (ships[0], ships[1]);
            speedRow = game.speedSlider.parent;
            game.Select(null);
            // Keep a lucky hit from ending the exercise before both maneuvers have played out.
            foreach (var fleet in Session.RootGroups)
                fleet.doctrine.fireAutomaticType.value = AutomaticType.Manual;
            Enter(0);
        }

        void BeginGunnery()
        {
            if (gunneryStarted) return;
            gunneryStarted = true;
            foreach (var fleet in Session.RootGroups)
                fleet.doctrine.fireAutomaticType.value = AutomaticType.Automatic;
            // Acquire targets on the next simulation tick, including after skipped steps.
            var clock = Session.GameState.scenarioState.weaponSimulationAssignmentClock;
            clock.accumulateSecond = clock.intervalSeconds - 1;
        }

        public override void Remove()
        {
            BeginGunnery();
            base.Remove();
        }

        protected override void Frame()
        {
            World.Follow = false;
            World.FrameBattleStart(false, lead);
            if (step == Step.Clock)
            {
                // Keep the firing ships and their target in the same view.
                World.Orbit(new Vector2(-140, 40));
                return;
            }
            if (step == Step.Zoom)
            {
                World.CenterOn(lead);
                World.Zoom(14);
                World.Orbit(new Vector2(-195, 175));
                return;
            }
            // Keep both ships in frame even as the enemy closes and the formation spreads out.
            float separation = Vector3.Distance(World.DisplayPosition(lead), World.DisplayPosition(wing));
            World.CenterOn(lead, Mathf.Max(1750, separation * 3.2f));
        }

        bool FollowingLead => wing.controlMode == ControlMode.FollowTarget && wing.followedTargetObjectId == lead.objectId;
        bool OrderMet => step switch
        {
            Step.Speed => Math.Abs(lead.desiredSpeedKnots - 12) < .5,
            Step.Detach => wing.controlMode == ControlMode.Independent,
            Step.Follow => FollowingLead,
            _ => false
        };

        protected override void Enter(int next)
        {
            step = (Step)next;
            if (step == Step.Clock) BeginGunnery();
            switched = ordered = running = false;
            sailingUntil = null;
            // Back lets the player review an order without undoing it or skipping forward again.
            alreadyDone = OrderMet;
            if (step is Step.Zoom or Step.Select or Step.Follow or Step.Clock) Frame();
            if (step == Step.Select) game.Select(null);
            if (step == Step.Speed && alreadyDone) game.Select(lead);
            if (step == Step.Speed)
            {
                game.shipSection.value = true;
                game.Q<ScrollView>("inspector").scrollOffset = Vector2.zero;
            }
            startView = World.MapView;
            ShowStep(next, (int)Step.Done);
        }

        public override void CourseOrdered(ShipLog ship)
        {
            if (step == Step.Course && ship == lead)
                ordered = Mathf.Abs(Mathf.DeltaAngle((float)ship.desiredHeadingDeg, CourseBearing)) < 18;
            if (step == Step.Detach && ship == wing) alreadyDone = false;
        }

        const float CourseBearing = 40f;
        bool Selected(ShipLog ship)
        {
            if (game.SelectedShip == ship) return true;
            Task(ship == lead ? "Select" : FollowingLead ? "SelectFollower" : "SelectWing", "left");
            Point(World.DisplayPosition(ship));
            return false;
        }

        void FollowLead()
        {
            Task("Follow", "right");
            if (game.contextMenu?.userData != lead)
            {
                suggestedCommand = null;
                Point(World.DisplayPosition(lead));
                return;
            }
            // The context menu is drawn above the battle HUD, including the map marker.
            if (suggestedCommand?.parent == game.contextMenu) return;
            var command = L("Follow");
            suggestedCommand = game.contextMenu.Children().OfType<Button>().FirstOrDefault(b => b.text == command);
            if (suggestedCommand == null) return;
            suggestedCommand.AddToClassList("tutorial-command");
            if (alreadyDone) suggestedCommand.clicked += () => alreadyDone = false;
        }

        void AdvanceManeuver()
        {
            // Use battle time so pausing, changing speed or opening a dialog preserves the maneuver.
            var now = Session.GameState.scenarioState.dateTime;
            if (!sailingUntil.HasValue)
            {
                // Allow time for the rudder to turn the ship and for the new course to show in her wake.
                var seconds = step switch { Step.Speed => 70, Step.Detach => 90, _ => 145 };
                sailingUntil = now.AddSeconds(seconds);
                if (Session.Speed == SimulationSpeed.Paused) Session.TogglePause();
            }
            if (now >= sailingUntil.Value) { Next(); return; }
            canLocate = true;
            if (Session.Speed == SimulationSpeed.Paused)
            {
                Task("Play");
                Highlight(game.Q<Button>("pause"));
                return;
            }
            Task(step switch { Step.Speed => "InFormation", Step.Detach => "Independent", _ => "Rejoin" });
        }

        protected override void UpdateTask()
        {
            if (OrderMet)
            {
                // Dragging past 12 kn on the way to another speed doesn't count.
                bool draggingSpeed = step == Step.Speed && UnityEngine.InputSystem.Mouse.current?.leftButton.isPressed == true;
                if (!alreadyDone && (sailingUntil.HasValue || !draggingSpeed))
                { AdvanceManeuver(); return; }
            }
            else if (alreadyDone || sailingUntil.HasValue)
            {
                if (sailingUntil.HasValue) Session.SetSimulationSpeed(SimulationSpeed.Paused);
                sailingUntil = null;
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
                    Task(game.RightDragEnabled ? "Pan" : "Pan.Middle", "middle");
                    if (Vector3.Distance(view.focus, startView.focus) > view.distance * .012f) Next();
                    break;
                case Step.Orbit:
                    Task(game.RightDragEnabled ? "Orbit" : "Orbit.Middle", "middle");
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
                case Step.Detach:
                    if (!Selected(wing)) break;
                    Task("Detach", "right");
                    Point(World.DisplayPosition(wing) + new Vector3(490, 0, 110));
                    break;
                case Step.Follow:
                    if (Selected(wing)) FollowLead();
                    break;
                case Step.Clock:
                    if (Session.Speed != SimulationSpeed.Paused) running = true;
                    else if (running) { Next(); break; }
                    Task(running ? "Pause" : "Gunnery");
                    Highlight(game.Q<Button>("pause"));
                    break;
                case Step.Done:
                    Task("Done");
                    break;
            }
        }
    }
}
}
