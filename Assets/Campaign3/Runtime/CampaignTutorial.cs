using static Campaign3.CampaignText;
using System;
using System.Linq;
using NavalCombat.Unity;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        public const string TutorialScenario = "Campaign.Incheon";
        CampaignTutorial tutorial;

        void BeginTutorial()
        {
            world = NationalBattle.ReturningLesson;
            NationalBattle.ReturningLesson = null;
            if (world == null)
                world = NationalState.Create(new DateTime(1894, 7, 21), 18940721, 0, 0, true, catalog, chart,
                    Data("Ports"), Data("PortNeighbors"), Owners(), appearance, historicalGeography: true, tutorial: true);
            else
                world.Bind(catalog, chart, Data("PortNeighbors"), Owners(), appearance);
            Begin();
            rival = world.Lesson.Qing;
            SelectPort(world.Lesson.BeforeBattle == null ? world.Lesson.Sasebo : world.Lesson.Incheon, false);
            tutorial = new CampaignTutorial(this);
        }

        sealed class CampaignTutorial
        {
            enum Step
            {
                Fleet = 1, Portrait, Appoint, Akitsushima, AssignShip, ReselectFleet, Move, Play, Pause,
                SecondFleet, MergeFleets, MergeDivisions, Incheon, Flag, Declare,
                Marines, SeaRegions, NeighborLinks, AdjacentPorts, Invade, Prepare,
                Design, Slot, Automatic, Yard, Order, Build,
                NavalForecast, Resume, Contact, Battle, Result, Reselect, Supply, Accelerate,
                Crossing, LandBattle, Landing, War, Points, Negotiate, Terms, Cession, Retry
            }

            readonly NationalCampaign game;
            readonly NationalState state;
            readonly IncheonExercise lesson;
            readonly VisualElement layer, panel, marker, autoMergeMarker, progress;
            readonly Label counter, prompt;
            readonly Button locate, exit, next, cancel;
            Step step;
            bool exiting;
            VisualElement target, autoMerge;
            ChartPort mapPort;

            public CampaignTutorial(NationalCampaign campaign)
            {
                game = campaign;
                state = game.world;
                lesson = state.Lesson;
                layer = new VisualElement { name = "lessonLayer", pickingMode = PickingMode.Ignore };
                game.root.Add(layer);
                marker = new VisualElement { name = "lessonTarget", pickingMode = PickingMode.Ignore };
                layer.Add(marker);
                autoMergeMarker = new VisualElement { name = "lessonAutoMerge", pickingMode = PickingMode.Ignore };
                layer.Add(autoMergeMarker);
                panel = new VisualElement { name = "lessonPanel" };
                layer.Add(panel);
                var nav = Row(panel);
                nav.name = "lessonNav";
                counter = Text(nav, "", "lesson-counter");
                locate = game.Button(nav, NavalText.Instance.Text("Ui.Tutorial.Locate"), Frame);
                exit = game.Button(nav, "×", ToggleExit);
                exit.tooltip = MenuNavigation.ReturnLabel;
                var task = Row(panel);
                task.name = "lessonTask";
                prompt = Text(task, "", "lesson-prompt");
                cancel = game.Button(task, L("Cancel"), ToggleExit);
                next = game.Button(task, "", Continue);
                next.name = "lessonNext";
                next.AddToClassList("primary");
                var track = new VisualElement { name = "lessonTrack" };
                panel.Add(track);
                progress = new VisualElement { pickingMode = PickingMode.Ignore };
                track.Add(progress);
                game.root.RegisterCallback<PointerDownEvent>(OnPress, TrickleDown.TrickleDown);
                game.root.RegisterCallback<NavigationSubmitEvent>(e =>
                {
                    if (!Allows(e.target as VisualElement)) e.StopImmediatePropagation();
                }, TrickleDown.TrickleDown);
                game.details.RegisterCallback<GeometryChangedEvent>(_ => Frame());
                game.atlas.RegisterCallback<GeometryChangedEvent>(_ => Frame());
                Enter(lesson.BeforeBattle == null ? Step.Fleet : state.Battles.Count > 0 ? Step.Battle : Step.Result);
            }

            void Frame()
            {
                game.atlas.FrameExercise(lesson.Sasebo, lesson.Incheon, game.details.worldBound.xMax);
                ScrollToTarget();
            }

            void ToggleExit()
            {
                exiting = !exiting;
                ShowPrompt();
            }

            void Continue()
            {
                if (exiting || step == Step.Cession)
                    MenuNavigation.Return();
                else if (step == Step.Retry)
                {
                    NationalBattle.ReturningLesson = lesson.Retry();
                    MenuNavigation.Open(MenuNavigation.Campaign, scenario: TutorialScenario);
                }
                else if (IsExplanation) Enter(step + 1);
            }

            bool IsExplanation => step is Step.AdjacentPorts or Step.Prepare or Step.Contact or Step.Supply
                or Step.Points or Step.Terms;

            void Enter(Step value)
            {
                step = value;
                target = null;
                mapPort = step switch
                {
                    Step.Move => lesson.Busan,
                    Step.Incheon or Step.Invade => lesson.Incheon,
                    Step.Yard => lesson.Sasebo,
                    _ => null
                };
                if (step == Step.SecondFleet)
                {
                    // Keep Naniwa visible as her division changes fleets.
                    game.expanded.Add(lesson.SecondFleet);
                    game.expanded.Add(lesson.Naniwa.Division);
                    game.Refresh();
                }
                if (step is Step.Appoint or Step.Build) game.modal.Focus();
                if (step == Step.NavalForecast) game.CloseDialog();
                if (step is Step.NavalForecast or Step.LandBattle) game.SelectPort(lesson.Incheon, false);
                if (step is Step.Contact or Step.Battle)
                    game.modal?.Q(className: "battle-actions")?.SetEnabled(step == Step.Battle);
                if (step is Step.Crossing or Step.LandBattle)
                {
                    // Stop on the first day ashore so the player can inspect the battle before it advances.
                    game.running = step == Step.Crossing;
                    state.ClockRate = step == Step.Crossing ? 3 : 12;
                    game.remainder = 0;
                    game.UpdateClock();
                }
                if (step == Step.Retry)
                {
                    game.running = false;
                    game.UpdateClock();
                }
                if (mapPort != null || step is Step.SeaRegions or Step.NavalForecast or Step.LandBattle) Frame();
                ShowPrompt();
                UpdateTarget();
            }

            void ShowPrompt()
            {
                counter.text = L("Landing at Incheon") + "    " + Math.Min((int)step, (int)Step.Cession) + " / " + (int)Step.Cession;
                prompt.text = exiting ? L("Leave the tutorial and return to the main menu?") : L(Instruction());
                progress.style.width = Length.Percent(Mathf.Min(100, 100f * (int)step / (int)Step.Cession));
                locate.style.display = !exiting && game.modal == null && game.forecastPanel == null ? DisplayStyle.Flex : DisplayStyle.None;
                exit.style.display = exiting ? DisplayStyle.None : DisplayStyle.Flex;
                cancel.style.display = exiting ? DisplayStyle.Flex : DisplayStyle.None;
                next.style.display = exiting || IsExplanation || step is Step.Cession or Step.Retry
                    ? DisplayStyle.Flex : DisplayStyle.None;
                next.text = exiting ? L("Exit") : step == Step.Cession ? NavalText.Instance.Text("Ui.Tutorial.Complete")
                    : step == Step.Retry ? L("Retry battle") : L("Continue");
            }

            string Instruction() => step switch
            {
                Step.Fleet => "Select the First Flying Squadron at the bottom of the screen.",
                Step.Portrait => "Click the vacant fleet commander portrait.",
                Step.Appoint => "Appoint Tsuboi Kōzō as fleet commander.",
                Step.Akitsushima => "Select Akitsushima under Unassigned Ships.",
                Step.AssignShip => "Right-click CL Div 1 to add Akitsushima, or right-click a fleet for automatic assignment.",
                Step.ReselectFleet => "Select the First Flying Squadron again.",
                Step.Move => "Right-click Busan to send the squadron there.",
                Step.Play when game.running => "The squadron is sailing from Sasebo to Busan.",
                Step.Play => "Press Space to advance time.",
                Step.Pause => "The squadron has reached Busan. Press Space to pause.",
                Step.SecondFleet => "Select Fleet 2 at Busan.",
                Step.MergeFleets => "Right-click the First Flying Squadron to merge the fleets.",
                Step.MergeDivisions when RightClickTarget => "Right-click CL Div 1 to merge the divisions.",
                Step.MergeDivisions => "Select CL Div 2, or click Auto-merge at port to organize all ships here.",
                Step.Incheon => "Fleets provide sea control in their own and adjacent waters. Click Incheon.",
                Step.Flag => "Click the Qing flag in the port panel on the left.",
                Step.Declare => "Click Declare war.",
                Step.Marines => "Select Marine Force 1 at Busan.",
                Step.SeaRegions => "Click the highlighted button at the top to show sea regions.",
                Step.NeighborLinks => "The waters around each port form a sea region. Ports in adjacent regions are neighbors. Click the button to the right to show port links.",
                Step.AdjacentPorts => "The regions and links show that Busan and Incheon are neighbors. You can now hide both layers.",
                Step.Invade => "Amphibious assaults must start from an adjacent port. Right-click Incheon to prepare one.",
                Step.Prepare => "Landing preparations take 30 days.",
                Step.Design => "Open Naval design.",
                Step.Slot => "Choose an empty design slot.",
                Step.Automatic => "Choose a ship type, then click Automatic design.",
                Step.Yard => "Click Sasebo.",
                Step.Order => "Click Order warship.",
                Step.Build => "Click the wrench beside a class to order a ship.",
                Step.NavalForecast => "Click the naval battle progress box off Incheon on the map.",
                Step.Resume when game.running => "The fleets will meet when encounter progress reaches 100%.",
                Step.Resume => "Press Space to advance time.",
                Step.Contact => "The First Flying Squadron has encountered the Beiyang Fleet.",
                Step.Battle when !string.IsNullOrEmpty(state.BattleXml) => "Resume the naval battle.",
                Step.Battle => "Enter the naval battle or delegate command to resolve it automatically.",
                Step.Result => "The battle result affects local sea control.",
                Step.Reselect => "Select Marine Force 1 again.",
                Step.Supply => "Sea control must exceed 75% at both ports before the troops can sail.",
                Step.Accelerate when game.running => "The troops will sail once preparations and sea control allow.",
                Step.Accelerate => "Click 12× to speed up time.",
                Step.Crossing => "The troops are sailing from Busan to Incheon.",
                Step.LandBattle => "The troops have landed at Incheon. Click the land battle box on the map.",
                Step.Landing when lesson.Incheon.Owner == state.Player => "Our troops have occupied Incheon.",
                Step.Landing when game.running => "Defeat the garrison to occupy Incheon.",
                Step.Landing => "Press Space to continue. Track each regiment's strength and organization.",
                Step.War => "Incheon is occupied. Click the war on the right.",
                Step.Points => "Win naval battles and occupy enemy ports to earn war points.",
                Step.Negotiate => "Click Negotiate peace.",
                Step.Terms => "More war points make the enemy more likely to accept your terms.",
                Step.Cession => "Occupied ports yield no income. Secure them by treaty to receive 25% of their output.",
                Step.Retry => "The assault has stalled. Retry from the naval encounter.",
                _ => throw new ArgumentOutOfRangeException(nameof(step))
            };

            bool Selected(int id) => game.tab == "Fleet" && game.unitId == id && game.selectedUnitIds.Count == 1;

            bool RightClickTarget => step is Step.AssignShip or Step.MergeFleets
                || step == Step.MergeDivisions && Selected(lesson.Naniwa.Division);

            // Check the outcome of real campaign commands. Both naval paths publish the
            // same result notice, including after a tactical scene change.
            bool Completed() => step switch
            {
                Step.Fleet or Step.ReselectFleet => Selected(lesson.Squadron),
                Step.Portrait => game.modal != null,
                Step.Appoint => state.Assigned(Duty.Fleet, lesson.Squadron)?.Id == lesson.Commander,
                Step.Akitsushima => Selected(lesson.Akitsushima.Id),
                Step.AssignShip => lesson.Akitsushima.Division == lesson.Yoshino.Division,
                Step.Move => state.Trips.Any(t => t.Unit == lesson.Squadron && t.Destination == lesson.Busan.Id),
                Step.Play => state.Fleets.Any(f => f.Id == lesson.Squadron && f.Port == lesson.Busan.Id),
                Step.Pause => !game.running,
                Step.SecondFleet => Selected(lesson.SecondFleet),
                Step.MergeFleets => state.FleetOf(lesson.Naniwa) == lesson.Squadron,
                Step.MergeDivisions => lesson.Naniwa.Division == lesson.Yoshino.Division,
                Step.Incheon => game.tab == "Location" && game.selected == lesson.Incheon,
                Step.Flag => game.tab == "Country" && game.viewedNation.Id == lesson.Qing,
                Step.Declare => state.War(lesson.Japan, lesson.Qing),
                Step.Marines or Step.Reselect => game.tab == "Army" && game.unitId == lesson.Marines.Id,
                Step.SeaRegions => game.atlas.RegionsVisible,
                Step.NeighborLinks => game.atlas.NeighborsVisible,
                Step.Invade => lesson.Marines.Target == lesson.Incheon.Id,
                Step.Design => game.tab == "Naval design",
                Step.Slot => game.modal?.Q("automaticDesign") != null,
                Step.Automatic => game.Nation.Slots.Count > 0,
                Step.Yard => game.tab == "Location" && game.selected == lesson.Sasebo,
                Step.Order => game.modal?.Q("shipOrders") != null,
                Step.Build => state.Hulls.Any(h => h.BuildDaysLeft > 0 && h.Port == lesson.Sasebo.Id),
                Step.NavalForecast => game.forecastPort == lesson.Incheon && game.forecastLanding == null,
                Step.Resume => state.Battles.Count > 0,
                Step.Battle => state.Battles.Count == 0,
                Step.Result => state.Notices.Count == 0,
                Step.Accelerate => lesson.Marines.Port < 0,
                Step.Crossing => lesson.Marines.Fighting,
                Step.LandBattle => game.forecastPort == lesson.Incheon && game.forecastLanding != null,
                Step.Landing => lesson.Incheon.Owner == state.Player && state.Notices.Count == 0,
                Step.War => game.modal?.Q("warBalance") != null,
                Step.Negotiate => game.modal?.Q("peaceBalance") != null,
                _ => false
            };

            bool Stalled => step switch
            {
                Step.Result => !game.Blocked && !state.Fleets.Any(f => f.Id == lesson.Squadron),
                // Leave time for damaged ships to repair and rebuild control, but never wait indefinitely.
                Step.Accelerate => lesson.Marines.Port >= 0
                    && state.Day - state.Conflict(lesson.Japan, lesson.Qing).Started > 75,
                Step.Landing => !lesson.Marines.Fighting && lesson.Incheon.Owner != state.Player && !game.Blocked,
                _ => false
            };

            public bool StopAtMilestone() => Completed() || Stalled;

            public bool ShouldAdvance()
            {
                var keys = Keyboard.current;
                if (keys?.escapeKey.wasPressedThisFrame == true) ToggleExit();
                if (!exiting)
                {
                    if (game.modal == null) game.atlas.ReadZoomKeys();
                    if (Stalled) Enter(Step.Retry);
                    else if (Completed()) Enter(step + 1);
                    UpdateTarget();
                    if (keys?.spaceKey.wasPressedThisFrame == true && CanToggle)
                    {
                        game.Toggle();
                        ShowPrompt();
                        return false;
                    }
                }
                Position();
                // Wait for the player's pause at Busan without spending campaign days.
                return !exiting && game.running && step != Step.Pause && game.modal == null;
            }

            bool CanToggle => step == Step.Pause || step == Step.Play && !game.running
                || (step is Step.Resume or Step.Landing && game.forecastPanel != null && !game.Blocked);

            VisualElement FindTarget()
            {
                Button Unit(int id) => game.body.Q<Button>("fleet-unit-" + id);
                var modal = game.modal;
                if (modal?.userData is CampaignNotice || modal?.Q("confirmConvoy") != null)
                    return modal.Q("continueNotice") ?? modal.Q("confirmConvoy");
                return step switch
                {
                    Step.Fleet => game.deck.Q("fleet-card-" + lesson.Squadron),
                    Step.Portrait => game.body.Q("commander-Fleet-" + lesson.Squadron),
                    Step.Appoint => modal?.Q("candidate-" + lesson.Commander),
                    Step.Akitsushima => Unit(lesson.Akitsushima.Id),
                    Step.AssignShip => Unit(lesson.Yoshino.Division),
                    Step.ReselectFleet or Step.MergeFleets => Unit(lesson.Squadron),
                    Step.SecondFleet => Unit(lesson.SecondFleet),
                    Step.MergeDivisions => Unit(RightClickTarget ? lesson.Yoshino.Division : lesson.Naniwa.Division),
                    Step.Play or Step.Pause => CanToggle ? game.pause : null,
                    Step.Flag => game.locationSummary.Q("port-standard"),
                    Step.Declare => game.body.Q("declareWar"),
                    Step.Marines or Step.Reselect => game.deck.Q("marine-card-" + lesson.Marines.Id),
                    Step.SeaRegions => game.tools.Q<Button>("port-regions"),
                    Step.NeighborLinks => game.tools.Q<Button>("port-neighbors"),
                    Step.Prepare or Step.Supply => game.details.Q("invasionOrders"),
                    Step.Design => game.tools.Q("nav-Naval design"),
                    Step.Slot => game.body.Q(className: "design-slot"),
                    Step.Automatic => modal?.Q("automaticDesign") is Button { enabledSelf: true } automatic
                        ? automatic : modal?.Q(className: "design-types"),
                    Step.Order => game.body.Q("orderWarship"),
                    Step.Build => modal?.Q(className: "order-build"),
                    Step.NavalForecast => game.atlas.EncounterCard(lesson.Incheon, land: false),
                    Step.LandBattle => game.atlas.EncounterCard(lesson.Incheon, land: true),
                    Step.Resume or Step.Landing => game.running ? game.forecastProgress : game.pause,
                    Step.Battle => modal?.Q(className: "battle-actions"),
                    Step.Accelerate => game.running ? game.details.Q("invasionOrders")
                        : game.rateButtons.First(pair => pair.rate == 12).button,
                    Step.War => game.warQueue.Q(className: "campaign-summary-row"),
                    Step.Points => modal?.Q("warBalance"),
                    Step.Negotiate => modal?.Q("negotiatePeace"),
                    Step.Terms => modal?.Q("peaceBalance"),
                    Step.Cession => modal?.Q("locatePort-" + lesson.Incheon.Id)?.parent,
                    _ => null
                };
            }

            void UpdateTarget()
            {
                var children = game.root.hierarchy;
                var top = children[children.childCount - 1];
                if (game.errors.Contains(top))
                {
                    if (children[children.childCount - 2] != layer) layer.PlaceBehind(top);
                }
                else if (top != layer) layer.BringToFront();
                var current = FindTarget();
                autoMerge = step == Step.MergeDivisions && !RightClickTarget
                    ? game.unitHeader.Q<Button>("fleet-AutoMerge") : null;
                if (target == current) return;
                target = current;
                ScrollToTarget();
                ShowPrompt();
            }

            void ScrollToTarget()
            {
                var item = target;
                var scroll = item?.GetFirstAncestorOfType<ScrollView>();
                if (scroll != null)
                    item.schedule.Execute(() =>
                    {
                        if (item == target && item.panel != null && scroll.Contains(item))
                            scroll.ScrollTo(item);
                    });
            }

            static bool Hits(VisualElement control, VisualElement element) =>
                control != null && (control == element || control.Contains(element));

            bool Allows(VisualElement element)
            {
                if (element == null) return false;
                if (panel == element || panel.Contains(element) || game.errors.Contains(element)) return true;
                if (exiting || step is Step.Cession or Step.Retry) return false;
                var button = element as Button ?? element.GetFirstAncestorOfType<Button>();
                if (step >= Step.AdjacentPorts && game.modal == null && button?.name is "port-regions" or "port-neighbors")
                    return true;
                if (IsExplanation) return false;
                if (Hits(autoMerge, element) || !RightClickTarget && Hits(target, element)) return true;
                if (CanToggle && element == game.pause) return true;
                return step switch
                {
                    Step.Build => button?.ClassListContains("order-build") == true,
                    Step.Automatic => button?.ClassListContains("design-choice") == true,
                    Step.Slot => button?.ClassListContains("design-slot") == true,
                    _ => false
                };
            }

            void OnPress(PointerDownEvent e)
            {
                var element = e.target as VisualElement;
                if (e.button == 0 && Allows(element)) return;
                // Let the regular fleet tree handle the order, including the fleet shortcut for a lone ship.
                if (!exiting && game.modal == null && e.button == 1 && RightClickTarget)
                {
                    if (Hits(target, element)) return;
                    if (step == Step.AssignShip && Hits(game.body.Q<Button>("fleet-unit-" + lesson.Squadron), element))
                        return;
                }
                e.StopImmediatePropagation();
                if (exiting || game.modal != null) return;
                bool onPort = mapPort != null && (marker.worldBound.Contains(e.position) || game.atlas.OverPortLabel(mapPort, e.position));
                if (e.button is 1 or 2 && Hits(game.atlas, element))
                {
                    bool canOrder = e.button == 1 && onPort && step is Step.Move or Step.Invade;
                    game.atlas.BeginMapGesture(e, canOrder ? mapPort : null);
                }
                if (onPort && e.button == 0 && step is Step.Incheon or Step.Yard) game.SelectPort(mapPort, false);
            }

            void Position()
            {
                bool high = PositionMarker(marker, target, mapPort);
                high |= PositionMarker(autoMergeMarker, autoMerge);
                panel.EnableInClassList("lesson-high", high);
            }

            bool PositionMarker(VisualElement highlight, VisualElement element, ChartPort port = null)
            {
                bool show = !exiting && (element != null || port != null);
                highlight.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
                if (!show) return false;
                bool flag = element == null;
                var bounds = layer.WorldToLocal(flag ? game.atlas.FlagBounds(port) : element.worldBound);
                float pad = flag ? 10 : 3;
                highlight.EnableInClassList("lesson-port", flag);
                highlight.style.left = bounds.xMin - pad;
                highlight.style.top = bounds.yMin - pad;
                highlight.style.width = bounds.width + 2 * pad;
                highlight.style.height = bounds.height + 2 * pad;
                return bounds.xMax > layer.layout.width - panel.layout.width - 32
                    && bounds.yMax > layer.layout.height - panel.layout.height - 32;
            }
        }
    }
}
