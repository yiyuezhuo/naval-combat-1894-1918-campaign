using GeographicLib;
using NavalCombat.Application;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    // Keep undeployed reinforcements out of the command trees and officer bar.
    bool InTutorialRoster(IShipGroupMember unit) => Session.CurrentScenarioId != MediumTutorialScenario ||
        (unit is ShipLog ship ? ship.mapState != MapState.NotDeployed :
            unit is ShipGroup group && group.Walk<ShipLog>().Any(s => s.mapState != MapState.NotDeployed));

    sealed class FormationTutorial : BattleTutorial
    {
        enum Step
        {
            Sail, Absolute, Port, Turn, Reverse, ReturnCourse, Follow, Column,
            Destroyers, Station, ChangeCourse, Observe, Screen, Escort, Attack, Run, Done
        }

        readonly ShipLog[] battleships, destroyers;
        readonly ShipLog enemy;
        ShipLog Mikasa => battleships[0];
        ShipLog Shikishima => battleships[^1];
        ShipLog Leader => destroyers[0];
        Step step, furthest;
        DateTime started;
        double startHeading;
        DateTime? firstLaunch;
        Action restoreFire;
        DateTime Now => Session.GameState.scenarioState.dateTime;
        double Elapsed => (Now - started).TotalSeconds;
        bool TwoMinutes => step is Step.Sail or Step.Destroyers or Step.Escort;
        const double PortCourse = 160, ReturnCourse = 70, EscortCourse = 120;

        public FormationTutorial(NavalGame game) : base(game, "MediumTitle")
        {
            // The scenario lists each division in sailing order. Reinforcements
            // already have their weapons and crews, but no contact or map icon.
            var ships = Session.GameState.shipLogs;
            battleships = ships.Where(s => s.IsOnMap()).ToArray();
            destroyers = ships.Where(s => s.IsTorpedoCraft()).ToArray();
            enemy = ships.Single(s => !Session.IsPlayerSideMember(s));
            Session.TorpedoesLaunched += OnLaunch;
            Session.SetSimulationSpeed(SimulationSpeed.Maximum); // Space resumes at 60x.
            game.Select(Mikasa);
            Enter(0);
        }

        void OnLaunch(IReadOnlyList<TorpedoLaunchedEvent> shots, SimulationSpeed speed)
        {
            if (step == Step.Run && firstLaunch == null &&
                shots.Any(shot => destroyers.Any(s => s.objectId == shot.ShooterId)))
                firstLaunch = Now;
        }

        public override void Remove()
        {
            Session.TorpedoesLaunched -= OnLaunch;
            ReleaseGuns();
            base.Remove();
        }

        void ReleaseGuns()
        {
            restoreFire?.Invoke();
            restoreFire = null;
        }

        static LatLon Offset(ShipLog ship, double bearing, double yards)
        {
            var p = ship.position;
            Geodesic.WGS84.Direct(p.LatDeg, p.LonDeg, bearing, yards * .9144, out var lat, out var lon);
            return new LatLon(lat, lon);
        }

        static void Deploy(ShipLog ship, LatLon position, double course, double knots)
        {
            ship.position = position;
            ship.headingDeg = ship.desiredHeadingDeg = MeasureUtils.NormalizeAngle(course);
            ship.speedKnots = ship.desiredSpeedKnots = knots;
            ship.mapState = MapState.Deployed;
        }

        void BringUpDestroyers()
        {
            var course = Shikishima.headingDeg;
            Deploy(Leader, Offset(Shikishima, course + 90, 1400), course, 17);
            for (int i = 1; i < destroyers.Length; ++i)
            {
                var previous = destroyers[i - 1];
                Deploy(destroyers[i], Offset(previous, course + 180, 200), course, 17);
                Session.SetFollowTarget(destroyers[i].objectId, previous.objectId, 200);
            }
            game.officerCardsDirty = true;
            Session.GameState.RefreshVisualContacts();
        }

        void BringUpEnemy()
        {
            // Hold the battleships' fire until the destroyers have made their run.
            foreach (IShipGroupMember ship in new[] { Shikishima, enemy })
            {
                var fire = ship.GetParentGroup().doctrine.fireAutomaticType;
                var previous = (fire.isInherited, fire.value);
                restoreFire += () => (fire.isInherited, fire.value) = previous;
                (fire.isInherited, fire.value) = (false, AutomaticType.Manual);
            }
            Deploy(enemy, Offset(Leader, Shikishima.headingDeg + 60, 4000), Shikishima.headingDeg - 45, 8);
            // Only the opening drills need to run with a single fleet.
            Session.GameState.scenarioState.disableFirstRemainOneOperationalFleetPrompt = false;
            Session.GameState.RefreshVisualContacts();
        }

        protected override void Enter(int next)
        {
            step = (Step)next;
            alreadyDone = step < furthest;
            ShowStep(next, (int)Step.Done);
            if (alreadyDone) return;
            if (step > furthest)
            {
                furthest = step;
                started = Now;
                switch (step)
                {
                    case Step.Destroyers: BringUpDestroyers(); Frame(); break;
                    case Step.Observe: startHeading = Leader.headingDeg; break;
                    case Step.Attack: BringUpEnemy(); Frame(); break;
                    case Step.Done: ReleaseGuns(); break;
                }
            }
            else if (next == 0)
            {
                started = Now;
                Frame();
            }
        }

        protected override void Frame()
        {
            World.Follow = false;
            if (World.ViewMode == "Bridge") World.SetMode("3D");
            // Each exercise uses one stationary, north-up view. Allow room for
            // the ships to sail into the frame instead of chasing them.
            var bounds = new Bounds(World.DisplayPosition(Shikishima), Vector3.zero);
            foreach (var ship in Session.GameState.shipLogsOnMap)
                bounds.Encapsulate(World.DisplayPosition(ship));
            if (step == Step.Sail)
                bounds.Encapsulate(World.DisplayPosition(Mikasa) + new Vector3(-1400, 0, -1550));
            if (step == Step.Destroyers)
                bounds.Encapsulate(World.DisplayPosition(Shikishima) + Vector3.right * 2200);
            if (step is Step.Port or Step.ReturnCourse or Step.ChangeCourse)
                bounds.Encapsulate(CourseMarker());
            World.FrameExercise(bounds);
        }

        // Limit a catch-up frame at each two-minute checkpoint even at 480x.
        public double LimitAdvance(double seconds)
        {
            if (Session.Speed == SimulationSpeed.Paused) return 0;
            if (alreadyDone) return seconds;
            if (!TwoMinutes) return seconds;
            return Math.Min(seconds, Math.Max(0, 120 - Elapsed) / (int)Session.Speed);
        }

        static double Angle(double a, double b) => MeasureUtils.GetPositiveAngleDifference(a, b);
        ShipLog CourseShip => step == Step.Port ? Mikasa : Shikishima;
        double Course => step switch
        {
            Step.Port => PortCourse,
            Step.ReturnCourse => ReturnCourse,
            _ => EscortCourse
        };
        Vector3 CourseMarker() => World.DisplayPosition(CourseShip) +
            Quaternion.Euler(0, (float)Course, 0) * Vector3.forward * 800;

        bool AbsoluteLine()
        {
            for (int i = 1; i < battleships.Length; ++i)
            {
                var ship = battleships[i];
                if (ship.relativeToTarget != battleships[i - 1] || !ship.relativeToAbsolute ||
                    Angle(ship.relativeToTargetAzimuth, 70) > 12) return false;
            }
            return true;
        }

        bool Reversed(bool follow)
        {
            for (int i = 0; i < battleships.Length - 1; ++i)
            {
                var ship = battleships[i];
                if (ship.GetControlPredecessorOnMap() != battleships[i + 1] ||
                    (follow && ship.controlMode != ControlMode.FollowTarget)) return false;
            }
            return true;
        }

        bool InColumn()
        {
            for (int i = 0; i < battleships.Length - 1; ++i)
            {
                var ship = battleships[i];
                var ahead = MeasureUtils.MeasurePoint(ship.position, battleships[i + 1].position);
                if (Angle(ahead.BearingDeg, Shikishima.headingDeg) > 8 ||
                    Angle(ship.headingDeg, Shikishima.headingDeg) > 8) return false;
            }
            return true;
        }

        bool OnStation()
        {
            if (Leader.relativeToTarget != Shikishima || Leader.relativeToAbsolute) return false;
            var station = MeasureUtils.MeasurePoint(Shikishima.position, Leader.position);
            return Math.Abs(station.DistanceYards - Leader.relativeToTargetDistanceYards) < 5 &&
                Angle(station.BearingDeg, Shikishima.headingDeg + Leader.relativeToTargetAzimuth) < 1;
        }

        bool Met() => step switch
        {
            Step.Sail or Step.Destroyers or Step.Escort => Elapsed >= 120,
            Step.Absolute => AbsoluteLine(),
            Step.Port or Step.ReturnCourse or Step.ChangeCourse => Angle(CourseShip.desiredHeadingDeg, Course) < 10,
            Step.Turn => Elapsed > 10 && battleships.All(s => Angle(s.headingDeg, Mikasa.desiredHeadingDeg) < 3),
            Step.Reverse => Reversed(false),
            Step.Follow => Reversed(true),
            Step.Column => Elapsed > 30 && Angle(Shikishima.headingDeg, Shikishima.desiredHeadingDeg) < 3 && InColumn(),
            Step.Station => OnStation(),
            Step.Observe => Elapsed >= 75 && Angle(Leader.headingDeg, startHeading) >= 15,
            Step.Screen => Leader.screenTarget == Shikishima,
            Step.Attack => Leader.TorpedoPlan?.order == TorpedoManeuverOrder.TorpedoAttack &&
                Leader.TorpedoPlan.orderedTargetId == enemy.objectId,
            // Show the first wakes. A player who cancels the run or disables
            // automatic fire can still finish after observing the approach.
            Step.Run => (firstLaunch.HasValue && Now >= firstLaunch.Value.AddSeconds(8)) || Elapsed >= 600,
            _ => false
        };

        protected override void Skip()
        {
            if (alreadyDone || Met()) { Next(); return; }
            // A later order needs the chain from the preceding exercise. Issue
            // skipped prerequisites through the same commands as the menus.
            switch (step)
            {
                case Step.Absolute:
                    Session.ArrangeRelativeFormation(Mikasa.objectId, new RelativeFormationRequest
                        { mode = RelativeFormationMode.KeepCurrentPosition, absolute = true });
                    break;
                case Step.Port:
                case Step.ReturnCourse:
                case Step.ChangeCourse:
                    var point = Offset(CourseShip, Course, 900);
                    Session.IssueIndependentCourseOrder(CourseShip.objectId, point.LatDeg, point.LonDeg);
                    break;
                case Step.Reverse:
                    Session.ReverseControlChain(Mikasa.objectId);
                    break;
                case Step.Follow:
                    Session.ArrangeFollowFormation(Shikishima.objectId, 500);
                    break;
                case Step.Station:
                    var station = MeasureUtils.MeasurePoint(Shikishima.position, Leader.position);
                    Session.SetRelativeTarget(Leader.objectId, Shikishima.objectId,
                        (station.DistanceYards, station.BearingDeg - Shikishima.headingDeg, false));
                    break;
                case Step.Screen:
                    Session.SetScreenTarget(Leader.objectId, Shikishima.objectId);
                    break;
                case Step.Attack:
                    Enter((int)Step.Done);
                    return;
            }
            Next();
        }

        bool SelectShip(ShipLog ship, string key)
        {
            if (game.SelectedShip == ship) return true;
            Task("Medium." + key, "left");
            Point(World.DisplayPosition(ship));
            return false;
        }

        void Command(ShipLog target, string id)
        {
            Task("Medium." + step, "right");
            var menu = game.contextMenu;
            Button button = null;
            if (menu?.userData == target)
            {
                button = menu.Q<Button>(id);
                if (step == Step.Station && menu.Q("contextAdvancedMenu")?.visible == false)
                    button = menu.Q<Button>("contextAdvanced");
            }
            if (button != suggestedCommand)
            {
                suggestedCommand?.RemoveFromClassList("tutorial-command");
                suggestedCommand = button;
                button?.AddToClassList("tutorial-command");
            }
            if (button == null) Point(World.DisplayPosition(target));
        }

        public void GuideDialog(ShipLog ship, string kind, ShipLog reference, ScrollView body, Button apply)
        {
            if (alreadyDone) return;
            var hint = Text(T("Medium." + step + ".Dialog"));
            hint.name = "tutorialOrderHint";
            void Indicate(VisualElement control, bool ready)
            {
                control.EnableInClassList("tutorial-command", !ready);
                apply.EnableInClassList("tutorial-command", ready);
            }
            if (step == Step.Absolute && ship == Mikasa && kind == "RelativeFormation")
            {
                var absolute = body.Q<Toggle>("orderAbsolute");
                var pattern = body.Q<DropdownField>("formationPattern");
                void UpdateHint()
                {
                    bool keep = pattern.index == 0;
                    pattern.EnableInClassList("tutorial-command", !keep);
                    absolute.EnableInClassList("tutorial-command", keep && !absolute.value);
                    apply.EnableInClassList("tutorial-command", keep && absolute.value);
                }
                absolute.RegisterValueChangedCallback(_ => UpdateHint());
                pattern.RegisterValueChangedCallback(_ => UpdateHint());
                UpdateHint();
            }
            else if (step == Step.Follow && ship == Shikishima && kind == "FollowFormation")
                apply.AddToClassList("tutorial-command");
            else if (step == Step.Station && ship == Leader && reference == Shikishima && kind == "RelativeParameters")
            {
                var fill = body.Q<Button>("orderUseCurrent");
                var absolute = body.Q<Toggle>("orderAbsolute");
                bool filled = false;
                void UpdateHint()
                {
                    absolute.EnableInClassList("tutorial-command", absolute.value);
                    Indicate(fill, filled && !absolute.value);
                }
                fill.clicked += () => { filled = true; UpdateHint(); };
                absolute.RegisterValueChangedCallback(_ => { filled = false; UpdateHint(); });
                UpdateHint();
            }
            else return;
            body.Insert(0, hint);
        }

        protected override void UpdateTask()
        {
            if (alreadyDone || step == Step.Done)
            {
                Task("Medium." + step);
                return;
            }
            if (Met()) { Next(); return; }
            canLocate = true;
            switch (step)
            {
                case Step.Absolute:
                    if (SelectShip(Mikasa, "SelectMikasa")) Command(Mikasa, "contextRelativeFormation");
                    break;
                case Step.Port:
                case Step.ReturnCourse:
                case Step.ChangeCourse:
                    var prompt = step == Step.Port ? "SelectMikasa" :
                        step == Step.ReturnCourse ? "SelectTail" : "SelectShikishima";
                    if (!SelectShip(CourseShip, prompt)) break;
                    Task("Medium." + step, "right");
                    Point(CourseMarker());
                    break;
                case Step.Reverse:
                    if (SelectShip(Mikasa, "SelectMikasa")) Command(Mikasa, "contextReverse");
                    break;
                case Step.Follow:
                    if (SelectShip(Shikishima, "SelectShikishima")) Command(Shikishima, "contextFollowFormation");
                    break;
                case Step.Station:
                    if (SelectShip(Leader, "SelectLeader")) Command(Shikishima, "contextAdvancedRelative");
                    break;
                case Step.Screen:
                    if (SelectShip(Leader, "SelectLeader")) Command(Shikishima, "contextScreen");
                    break;
                case Step.Attack:
                    if (SelectShip(Leader, "SelectLeader")) Command(enemy, "contextOrderDivisionAttack");
                    break;
                default:
                    bool paused = Session.Speed == SimulationSpeed.Paused;
                    Task("Medium." + step + (paused ? "" : ".Playing"));
                    if (paused) Highlight(game.pauseButton);
                    break;
            }
        }
    }
}

public sealed partial class NavalWorld
{
    internal void FrameExercise(Bounds bounds)
    {
        yaw = 0;
        // Leave room for the inspector on the right and the guide below.
        distance = Mathf.Max(2600, 1.9f * Mathf.Max(bounds.size.x / ViewCamera.aspect, bounds.size.z));
        focus = bounds.center + new Vector3(.13f, 0, -.11f) * distance;
    }
}
