using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        VisualElement modal;
        readonly Stack<VisualElement> parentDialogs = new();
        ScrollView deck;
        readonly Dictionary<int, (Button button, Officer officer, Label count, Label strength)>
            cards = new(), portCards = new();
        readonly HashSet<int> expanded = new();
        int treePort = -1, unitId = -1;

        void SelectPort(ChartPort p, bool focus, string destinationTab = "Location", IReadOnlyList<Hull> ships = null)
        {
            ClearUnitSelection();
            unitId = -1;
            selected = p;
            tab = destinationTab;
            if (ships is { Count: > 0 })
            {
                // Expand before Formation prunes invisible rows from the selection.
                var parents = ships.Where(h => h.Division >= 0).Select(h => h.Division).ToHashSet();
                if (parents.Count > 0)
                {
                    ResetFleetTreeIfPortChanged();
                    foreach (var division in world.Divisions.Where(d => parents.Contains(d.Id)))
                        ExpandDivision(division);
                }
                selectedUnitIds.UnionWith(ships.Select(h => h.Id));
                sound.Play(CampaignCue.SelectNavy);
                selectionAnchor = ships[0].Id;
                unitId = ships[^1].Id;
            }
            if (focus) atlas.Focus(p);
            if (body != null) body.scrollOffset = Vector2.zero;
            Refresh();
            if (ships is { Count: > 0 })
            {
                var first = body.Query<Button>(className: "ship-node").Where(b => b.ClassListContains("command-selected")).First();
                first?.schedule.Execute(() => body.ScrollTo(first));
            }
        }

        void LocateButton(VisualElement parent, string name, Action onLocate)
        {
            var locate = Button(parent, "", onLocate);
            locate.name = name;
            locate.tooltip = L("Show on map");
            locate.AddToClassList("battle-icon-button");
            var target = SummaryIcon("Campaign3/Locate");
            target.AddToClassList("battle-icon");
            locate.Add(target);
            icons.AttachTooltip(locate);
        }

        VisualElement OpenDialog(string title, bool nested = false, bool dismissible = true)
        {
            if (nested && modal != null)
            {
                parentDialogs.Push(modal);
                modal.name = "parentCommandDialog";
                modal.style.display = DisplayStyle.None;
            }
            else
            {
                while (modal != null)
                    CloseDialog();
            }
            running = false;
            remainder = 0;
            UpdateClock();
            SetCommandPanelsEnabled(false);
            modal = new VisualElement { name = "commandDialog", focusable = true };
            modal.AddToClassList("modal");
            root.Add(modal);
            var modalCard = new VisualElement();
            modalCard.AddToClassList("dialog");
            modalCard.AddToClassList("command-dialog");
            modal.Add(modalCard);
            var header = Row(modalCard);
            Text(header, title, "dialog-title");
            if (dismissible)
            {
                Button(header, "×", CloseDialog).tooltip = L("Close");
                modal.RegisterCallback<PointerDownEvent>(e =>
                {
                    if (e.target == modal)
                        CloseDialog();
                });
            }
            modal.Focus();
            return modalCard;
        }

        void CloseDialog()
        {
            if (modal == null)
                return;
            bool leavingMenu = modal == campaignMenu;
            modal.RemoveFromHierarchy();
            if (parentDialogs.Count > 0)
            {
                modal = parentDialogs.Pop();
                modal.name = "commandDialog";
                modal.style.display = DisplayStyle.Flex;
                if (modal.userData is Action refreshPost) refreshPost();
                modal.Focus();
                return;
            }
            modal = null;
            SetCommandPanelsEnabled(true);
            if (leavingMenu)
            {
                campaignMenu = null;
                running = resumeAfterMenu && !Blocked;
                UpdateClock();
            }
        }

        void SetCommandPanelsEnabled(bool enabled)
        {
            if (!enabled) EndCardDrag(false);
            clock.SetEnabled(enabled);
            details.SetEnabled(enabled);
            strip.SetEnabled(enabled);
            tools.SetEnabled(enabled);
            alerts.SetEnabled(enabled);
            landBattleQueue.SetEnabled(enabled);
            navalBattleQueue.SetEnabled(enabled);
            shipyardQueue.SetEnabled(enabled);
            warQueue.SetEnabled(enabled);
            atlas.SetEnabled(enabled);
        }

        void Options<T>(
            VisualElement parent,
            string searchLabel,
            IEnumerable<T> options,
            Func<T, string> title,
            Func<T, string> detail,
            Action<T> select
        )
        {
            var items = options.ToList();
            var find = new TextField(searchLabel);
            parent.Add(find);
            var list = new ScrollView();
            list.AddToClassList("option-list");
            parent.Add(list);
            void Fill(string query)
            {
                list.Clear();
                foreach (var item in items)
                {
                    var name = title(item);
                    var info = detail(item);
                    if ((name + " " + info).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var b = Button(list, "", () =>
                    {
                        CloseDialog();
                        Change(() => select(item));
                    });
                    b.AddToClassList("option-row");
                    Text(b, name, "option-name");
                    Text(b, info, "muted");
                }
                if (list.contentContainer.childCount == 0)
                    Text(list, L("No matches."), "muted");
            }
            find.RegisterValueChangedCallback(e => Fill(e.newValue));
            Fill("");
            find.Focus();
        }

        void Portrait(VisualElement host, Officer officer)
        {
            if (officer == null)
            {
                var silhouette = Glyph(host, "vacant-officer");
                silhouette.AddToClassList("officer-image");
                silhouette.AddToClassList("vacant-portrait");
                return;
            }
            var image = new VisualElement { pickingMode = PickingMode.Ignore };
            image.AddToClassList("officer-image");
            host.Add(image);
            BindPortrait(image, officer);
        }

        void BindPortrait(VisualElement image, Officer officer)
        {
            image.userData = officer;
            image.AddToClassList("bound-officer-portrait");
            bool captive = officer.Captor >= 0;
            if (captive) AddPrisonBars(image, false);
            if (loadedPortraits.TryGetValue((officer, captive), out var background))
                image.style.backgroundImage = background;
            else
                photos.Add((image, officer));
        }

        void RefreshPortraits()
        {
            loadedPortraits.Clear();
            photos.Clear();
            root.Query<VisualElement>(className: "bound-officer-portrait").ForEach(image =>
            {
                image.style.backgroundImage = StyleKeyword.None;
                photos.Add((image, (Officer)image.userData));
            });
        }

        static string RankName(int rank) =>
            NavalCombat.Unity.NavalText.Instance.GetEnum((CoreUtils.LeaderSkillLevel)(rank + 1));

        string Posting(Officer o) =>
            o.Duty switch
            {
                Duty.Fleet => world.Fleets.Find(f => f.Id == o.Seat)?.DisplayName ?? L("Fleet"),
                Duty.Division => world.Divisions.Find(d => d.Id == o.Seat)?.DisplayName ?? L("Division"),
                Duty.Captain => world.Hulls.Find(h => h.Id == o.Seat)?.Name + L(" · Captain"),
                Duty.Marines => world.Corps.Find(c => c.Id == o.Seat)?.DisplayName ?? L("Marine Force"),
                Duty.Colonel => world.Regiments.Find(r => r.Id == o.Seat)?.DisplayName ?? L("Regiment"),
                Duty.Army => L("Army headquarters"),
                Duty.Yard => L("Shipyards"),
                Duty.Design => L("Naval design"),
                Duty.Head => L("Head of state"),
                _ => L("Reserve"),
            };

        Button CommandPortrait(VisualElement row, string title, Duty duty, int seat)
        {
            var o = world.Assigned(duty, seat);
            var portrait = Button(row, "", () =>
            {
                if (duty == Duty.Head)
                    ShowOfficers(o);
                else
                    SelectOfficer(title, duty, seat);
            });
            portrait.tooltip = title + " · " + (o?.Name ?? L("Vacant"));
            portrait.AddToClassList("portrait-button");
            Portrait(portrait, o);
            return portrait;
        }

        void Post(string title, Duty duty, int seat, string effect = null, VisualElement host = null)
        {
            var row = Row(host ?? body);
            row.AddToClassList("posting");
            void Draw()
            {
                row.Clear();
                var o = world.Assigned(duty, seat);
                CommandPortrait(row, title, duty, seat).name = "post-" + duty + "-" + seat;
                var summary = new VisualElement();
                row.Add(summary);
                Text(summary, title, "muted");
                Text(summary, o?.Name ?? L("Vacant"), "option-name");
                if (duty == Duty.Marines && o == null && world.Corps.Find(c => c.Id == seat) is Marines force
                    && world.CanOrderForce(force))
                    Text(summary, L("Appoint a commander to invade."), "muted");
            }
            Draw();
            if (host != null) modal.userData = (Action)Draw;
            if (effect != null)
            {
                row.tooltip = effect;
                icons.AttachTooltip(row);
            }
        }

        void SelectOfficer(string title, Duty duty, int seat)
        {
            var current = world.Assigned(duty, seat);
            var panel = OpenDialog(L("Select ") + title.ToLowerInvariant(), nested: true);
            var find = new TextField(L("Search officers"));
            panel.Add(find);
            var filters = Row(panel);
            var serving = new Toggle(L("Include serving")) { value = true };
            filters.Add(serving);
            bool bySkill = true;
            bool land = duty is Duty.Army or Duty.Marines or Duty.Colonel;
            int first = land ? 3 : 0;
            int priority =
                first
                + (
                    duty is Duty.Captain or Duty.Colonel ? 0
                    : duty is Duty.Division or Duty.Marines ? 1
                    : 2
                );
            var list = new ScrollView();
            list.AddToClassList("option-list");
            Button sort = null;
            void Fill()
            {
                list.Clear();
                var available = world.People.Where(o =>
                    o.Country == world.Player
                    && o.Captor < 0
                    && o.Duty != Duty.Head
                    && (serving.value || o.Duty == Duty.Reserve || o == current)
                    && (o.Name + " " + Posting(o)).IndexOf(
                        find.value ?? "",
                        StringComparison.OrdinalIgnoreCase
                    ) >= 0
                );
                var sorted = bySkill
                    ? available
                        .OrderByDescending(o => o.Levels[priority])
                        .ThenByDescending(o => o.Seniority)
                    : available.OrderBy(o => o.Name);
                foreach (var o in sorted)
                {
                    var row = Row(list);
                    row.AddToClassList("candidate-row");
                    var b = Button(row, "", () =>
                    {
                        if (world.Assign(o, duty, seat))
                        {
                            CloseDialog();
                            Toast(title + " · " + o.Name);
                            Refresh();
                        }
                    });
                    b.name = "candidate-" + o.Id;
                    b.AddToClassList("candidate");
                    b.EnableInClassList("command-selected", o == current);
                    Portrait(b, o);
                    var info = new VisualElement();
                    info.AddToClassList("candidate-info");
                    b.Add(info);
                    Text(info, o.Name, "option-name");
                    Text(info, (current == o ? L("Incumbent · ") : "") + Posting(o), "muted");
                    b.tooltip =
                        o.Duty != Duty.Reserve && o != current
                            ? L("Appoint and vacate ") + Posting(o)
                            : L("Appoint ") + o.Name;
                    for (int j = 0; j < 3; j++)
                    {
                        int skill = first + j;
                        int grade = o.Levels[skill];
                        AbilityColumn(b, "grade-" + (grade + 1), AbilityHint(o, skill));
                    }
                    Button(row, L("Detail"), () => OfficerDetail(o)).AddToClassList("candidate-detail");
                }
                if (!sorted.Any())
                    Text(list, L("No eligible officers match."), "muted");
                sort.text = bySkill ? L("Sort by name") : L("Sort by ability");
            }
            sort = Button(filters, "", () =>
            {
                bySkill = !bySkill;
                Fill();
            });
            var legendRow = Row(panel);
            var legend = Row(legendRow);
            legend.AddToClassList("candidate-header");
            Text(legend, land ? L("Land abilities") : L("Naval abilities"), "candidate-info");
            for (int i = first; i < first + 3; i++)
                AbilityColumn(legend, SkillGlyphs[i], L(SkillNames[i]));
            var spacer = new VisualElement();
            spacer.AddToClassList("candidate-detail");
            legendRow.Add(spacer);
            panel.Add(list);
            list.contentContainer.RegisterCallback<GeometryChangedEvent>(e =>
                legendRow.style.width = e.newRect.width);
            if (current != null)
                Button(panel, L("Relieve incumbent"), () =>
                {
                    world.Assign(current, Duty.Reserve, 0);
                    CloseDialog();
                    Refresh();
                });
            find.RegisterValueChangedCallback(_ => Fill());
            serving.RegisterValueChangedCallback(_ => Fill());
            Fill();
            find.Focus();
        }

        void RefreshCommandDeck()
        {
            if (cardSlot != null && !Blocked) return;
            if (Blocked) EndCardDrag(false);
            if (deck == null)
            {
                deck = new ScrollView(ScrollViewMode.Horizontal)
                {
                    verticalScrollerVisibility = ScrollerVisibility.Hidden,
                };
                strip.Add(deck);
                EnableCardDrag(strip);
                strip.parent.RegisterCallback<GeometryChangedEvent>(_ => SizeDeck());
            }
            RenderCommandCards(deck, null);
            SizeDeck();
        }

        // The national deck follows friendly commands at sea as well as in port.
        // In the location panel, each card represents a command physically present there.
        void RenderCommandCards(VisualElement host, ChartPort port)
        {
            bool bottom = port == null;
            var cache = bottom ? cards : portCards;
            var shown = new HashSet<int>();
            var order = new List<int>();
            void Card(int id, string key, string name, Officer chief, string count, string strength, Action select)
            {
                cache.TryGetValue(id, out var card);
                if (card.button == null || card.officer != chief)
                {
                    card.button?.RemoveFromHierarchy();
                    var b = Button(host, "", bottom ? null : select);
                    if (bottom)
                        b.RegisterCallback<ClickEvent>(e =>
                        {
                            if (e.button != 0 || e.clickCount != 2 || unitId != id || Blocked || modal != null) return;
                            var voyage = world.Trips.Find(t => t.Unit == id);
                            if (voyage != null) atlas.FocusPosition(voyage.Position);
                            else atlas.Focus(selected);
                        });
                    if (bottom)
                    {
                        EnableCardDrag(b);
                        bool army = key == "marine";
                        OnRightClick(b, () =>
                        {
                            if (army) OrderForce(world.Corps.Find(c => c.Id == id));
                            else OrderFleet(world.Fleets.Find(f => f.Id == id));
                        });
                        OnUnitClick(b, (range, toggle) =>
                        {
                            if ((range || toggle) && tab == (army ? "Army" : "Fleet") && !Blocked && modal == null)
                            {
                                var local = army
                                    ? world.Corps.Where(c => c.Country == world.Player && c.Port == selected.Id).Select(c => c.Id).ToList()
                                    : world.Fleets.Where(f => f.Country == world.Player && f.Port == selected.Id).Select(f => f.Id).ToList();
                                if (local.Contains(id))
                                {
                                    PickUnit(id, deckOrder.Where(local.Contains).ToList(), range, toggle, true);
                                    return;
                                }
                            }
                            select();
                        });
                    }
                    b.name = (bottom ? "" : "local-") + key + "-card-" + id;
                    b.AddToClassList("fleet-card");
                    if (chief == null) Portrait(b, null);
                    else BindPortrait(b, chief);
                    icons.AttachTooltip(b, above: bottom);
                    card = (b, chief, Text(b, "", "card-count"), Text(b, "", "card-tons"));
                    cache[id] = card;
                }
                order.Add(id);
                shown.Add(id);
                card.count.text = count;
                card.count.style.display = count.Length == 0 ? DisplayStyle.None : DisplayStyle.Flex;
                card.strength.text = strength;
                card.button.tooltip = name + " · " + (chief?.Name ?? L("Vacant command"));
                card.button.EnableInClassList("command-selected", unitId == id || selectedUnitIds.Contains(id));
            }
            foreach (var f in world.Fleets.Where(f => bottom ? f.Country == world.Player : f.Port == port.Id))
            {
                var ships = world.ShipsOf(f).ToList();
                var chief = world.Assigned(Duty.Fleet, f.Id);
                Card(f.Id, "fleet", f.DisplayName, chief, ships.Count + (ships.Count == 1 ? L(" ship") : L(" ships")),
                    F($"{ships.Sum(world.Tons):N0} t"), () =>
                    {
                        if (f.Country == world.Player) SelectNavalFormation(f.Id, f.Port, !bottom);
                        else InspectCommand(f.DisplayName, f.Country, chief, world.Divisions.Where(d => d.Fleet == f.Id)
                            .Select(d => d.DisplayName + " · " + world.Hulls.Count(h => h.Division == d.Id) + L(" ships")));
                    });
            }
            foreach (var c in world.Corps.Where(c => bottom ? c.Country == world.Player : c.Port == port.Id))
            {
                int regiments = world.Regiments.Count(r => r.Corps == c.Id && r.RecruitDaysLeft == 0);
                var chief = world.Assigned(Duty.Marines, c.Id);
                Card(c.Id, "marine", c.DisplayName, chief, "", regiments + L(" R"), () =>
                {
                    if (c.Country == world.Player) SelectMarineForce(c, !bottom);
                    else InspectCommand(c.DisplayName, c.Country, chief, world.Regiments.Where(r => r.Corps == c.Id).Select(r => r.DisplayName));
                });
            }
            foreach (var id in cache.Keys.Where(k => !shown.Contains(k)).ToArray())
            {
                cache[id].button.RemoveFromHierarchy();
                cache.Remove(id);
            }
            if (bottom)
            {
                // Keep the natural order until the first drag, then append new commands.
                if (world.CommandCardOrder is { Count: > 0 } saved)
                {
                    saved.RemoveAll(id => !shown.Contains(id));
                    shown.ExceptWith(saved);
                    saved.AddRange(order.Where(shown.Contains));
                    order = saved;
                }
                deckOrder = order;
            }
            var container = host.contentContainer;
            for (int i = 0; i < order.Count; i++)
            {
                var button = cache[order[i]].button;
                if (container[i] != button) button.PlaceBehind(container[i]);
            }
        }

        void InspectCommand(string name, int country, Officer chief, IEnumerable<string> members)
        {
            var panel = OpenDialog(name);
            Text(panel, world.Nations[country].DisplayName, "section-title");
            Text(panel, chief?.Name ?? L("Vacant command"));
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var member in members) Text(list, member);
        }

        void SelectMarineForce(Marines corps, bool focus)
        {
            if (Blocked || modal != null) return;
            if (corps.Port < 0)
            {
                var trip = world.Trips.Find(t => t.Army && t.Unit == corps.Id);
                if (trip != null) SelectTransit(trip, focus);
                return;
            }
            SelectPort(world.Ports[corps.Port], focus, "Army");
            sound.Play(CampaignCue.SelectArmy);
            collapsedForces.Remove(corps.Id);
            ShowUnits(new[] { corps.Id });
        }

        void SizeDeck()
        {
            float w = root.contentRect.width;
            if (w <= 0)
                return;
            float width = Math.Min(w - 16, Math.Max(64, cards.Count * 62 + 8));
            strip.style.width = width;
            strip.style.left = (w - width) / 2;
        }

        Button Branch(
            int depth,
            string title,
            string role,
            Duty duty,
            int seat,
            bool open,
            Action toggle
        )
        {
            var r = Row(body);
            r.style.marginLeft = depth * 13;
            r.AddToClassList("formation-row");
            var toggleButton = Button(r, "", () => Change(toggle));
            toggleButton.AddToClassList("branch-toggle");
            toggleButton.tooltip = (open ? L("Collapse ") : L("Expand ")) + title;
            Glyph(toggleButton, open ? "minus" : "plus");
            icons.AttachTooltip(toggleButton);
            CommandPortrait(r, role, duty, seat).name = "commander-" + duty + "-" + seat;
            var b = Button(r, title, null);
            b.AddToClassList("formation-node");
            return b;
        }

        string UnitPrefix => tab == "Army" ? "army-" : "fleet-";

        static void OnRightClick(VisualElement target, Action action)
        {
            target.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 1) return;
                evt.StopPropagation();
                action();
            }, TrickleDown.TrickleDown);
        }

        void RefreshFormation()
        {
            Refresh();
            var row = body.Q<Button>(UnitPrefix + "unit-" + unitId);
            row?.schedule.Execute(() => body.ScrollTo(row));
        }

        void ShowUnits(IEnumerable<int> ids)
        {
            ClearUnitSelection();
            selectedUnitIds.UnionWith(ids);
            selectionAnchor = unitId = selectedUnitIds.Count == 0 ? -1 : selectedUnitIds.First();
            RefreshFormation();
        }

        void UnitTool(VisualElement row, string name, string label, Action action, string icon = null)
        {
            var b = Button(row, "", action);
            b.name = UnitPrefix + name;
            b.tooltip = label;
            b.AddToClassList("battle-icon-button");
            var image = SummaryIcon("Campaign3/" + (icon ?? name));
            image.AddToClassList("battle-icon");
            b.Add(image);
            icons.AttachTooltip(b);
        }

        void BindUnit(Button b, object unit, int id, List<int> level)
        {
            level.Add(id);
            b.name = UnitPrefix + "unit-" + id;
            b.userData = unit;
            b.tooltip = L("Shift-click for a range at the same level. Ctrl-click to toggle any unit.");
            b.AddToClassList(tab == "Army" ? "army-unit" : "fleet-unit");
            b.EnableInClassList("command-selected", selectedUnitIds.Contains(id));
            OnUnitClick(b, (range, toggle) => PickUnit(id, level, range, toggle, unit is Fleet or Division or Marines));
        }

        void RetainVisibleUnits(IEnumerable<int> rows)
        {
            // Collapsed or departed units must not become hidden targets of later orders.
            selectedUnitIds.IntersectWith(rows);
            if (!selectedUnitIds.Contains(unitId)) unitId = selectedUnitIds.Count > 0 ? selectedUnitIds.Last() : -1;
        }

        readonly HashSet<int> selectedUnitIds = new();
        int selectionAnchor = -1;
        static readonly EventModifiers[] unitClickModifiers =
        {
            EventModifiers.Shift, EventModifiers.Control, EventModifiers.Control | EventModifiers.Shift,
            EventModifiers.Command, EventModifiers.Command | EventModifiers.Shift
        };

        void ClearUnitSelection()
        {
            selectedUnitIds.Clear();
            selectionAnchor = -1;
        }

        static void OnUnitClick(Button b, Action<bool, bool> pick)
        {
            foreach (var modifier in unitClickModifiers)
                b.clickable.activators.Add(new ManipulatorActivationFilter { button = MouseButton.LeftMouse, modifiers = modifier });
            b.clickable.clickedWithEventInfo += evt =>
            {
                var modifiers = evt is IPointerEvent pointer ? pointer.modifiers
                    : evt is IMouseEvent mouse ? mouse.modifiers : EventModifiers.None;
                var keyboard = Keyboard.current;
                bool range = (modifiers & EventModifiers.Shift) != 0 || keyboard?.shiftKey.isPressed == true;
                bool toggle = (modifiers & (EventModifiers.Control | EventModifiers.Command)) != 0
                    || keyboard?.ctrlKey.isPressed == true || keyboard?.leftMetaKey.isPressed == true || keyboard?.rightMetaKey.isPressed == true;
                pick(range, toggle);
            };
        }

        void PickUnit(int id, List<int> level, bool range, bool toggle, bool branch)
        {
            int anchor = range ? level.IndexOf(selectionAnchor) : -1;
            if (!toggle) selectedUnitIds.Clear();
            if (anchor >= 0)
            {
                int end = level.IndexOf(id);
                for (int i = Math.Min(anchor, end); i <= Math.Max(anchor, end); i++)
                    selectedUnitIds.Add(level[i]);
            }
            else
            {
                if (!toggle || !selectedUnitIds.Remove(id)) selectedUnitIds.Add(id);
                selectionAnchor = id;
            }
            if (branch && selectedUnitIds.Contains(id))
            {
                if (tab == "Army") collapsedForces.Remove(id);
                else expanded.Add(id);
            }
            unitId = selectedUnitIds.Contains(id) ? id : selectedUnitIds.Count > 0 ? selectedUnitIds.Last() : -1;
            if (selectedUnitIds.Contains(id)) sound.Play(tab == "Army" ? CampaignCue.SelectArmy : CampaignCue.SelectNavy);
            Refresh();
        }

        bool ResetFleetTreeIfPortChanged()
        {
            if (treePort == selected.Id) return false;
            treePort = selected.Id;
            expanded.Clear();
            return true;
        }

        void ExpandDivision(Division division)
        {
            expanded.Add(division.Id);
            if (division.Fleet >= 0) expanded.Add(division.Fleet);
        }

        void Formation(VisualElement toolbar)
        {
            var ds = world.Divisions.Where(d => d.Port == selected.Id && d.Country == world.Player).ToList();
            var fleets = world.Fleets.Where(f => f.Port == selected.Id && f.Country == world.Player).ToList();
            var local = world.Hulls.Where(h => h.Country == world.Player && h.Port == selected.Id).ToList();
            var byDivision = local.ToLookup(h => h.Division);
            var independent = byDivision[-1].ToLookup(h => h.BuildDaysLeft > 0);
            if (ResetFleetTreeIfPortChanged() && ds.Count > 0)
                ExpandDivision(ds[0]);
            // Also accept single selections from port registers and returning voyages.
            if (unitId >= 0 && !selectedUnitIds.Contains(unitId))
            {
                ClearUnitSelection();
                selectedUnitIds.Add(unitId);
                selectionAnchor = unitId;
                var h = local.Find(s => s.Id == unitId);
                var d = ds.Find(item => item.Id == (h?.Division ?? unitId));
                if (d != null) ExpandDivision(d);
            }

            // Record visible order by level so expanded children never enter a Shift range.
            var fleetRows = new List<int>();
            var divisionRows = new List<int>();
            var shipRows = new List<int>();
            void ShipRow(Hull h, int indent)
            {
                var r = Row(body);
                r.AddToClassList("formation-row");
                r.style.marginLeft = indent;
                CommandPortrait(r, L("Captain"), Duty.Captain, h.Id);
                var b = Button(r, FleetShipLabel(h), null);
                b.AddToClassList("ship-node");
                BindUnit(b, h, h.Id, shipRows);
                if (h.InYard)
                {
                    bool building = h.BuildDaysLeft > 0;
                    var icon = SummaryIcon(building ? "Campaign3/Shipbuilding" : "Naval/HudIcons/order-wrench");
                    icon.AddToClassList(building ? "building" : "repairing");
                    b.AddToClassList("ship-in-yard");
                    b.Add(icon);
                    b.tooltip = world.ShipWorkStatus(h) + "\n" + b.tooltip;
                    icons.AttachTooltip(b);
                }
            }
            void ToggleBranch(int id)
            {
                if (!expanded.Add(id)) expanded.Remove(id);
            }
            foreach (var f in fleets)
            {
                var node = Branch(0, f.DisplayName, L("Fleet commander"), Duty.Fleet, f.Id, expanded.Contains(f.Id),
                    () => ToggleBranch(f.Id));
                BindUnit(node, f, f.Id, fleetRows);
                OnRightClick(node.parent, () => OrderFleet(f));
                if (expanded.Contains(f.Id))
                    foreach (var d in ds.Where(d => d.Fleet == f.Id)) DivisionRow(d);
            }
            if (ds.Any(d => d.Fleet < 0))
            {
                Text(body, L("Unassigned Divisions"), "section-title");
                foreach (var d in ds.Where(d => d.Fleet < 0)) DivisionRow(d);
            }
            void DivisionRow(Division d)
            {
                var hs = byDivision[d.Id];
                int depth = d.Fleet < 0 ? 0 : 1;
                var node = Branch(depth, d.DisplayName + " · " + hs.Count(), L("Division commander"), Duty.Division, d.Id,
                    expanded.Contains(d.Id), () => ToggleBranch(d.Id));
                BindUnit(node, d, d.Id, divisionRows);
                OnRightClick(node.parent, () => OrderDivision(d));
                if (expanded.Contains(d.Id))
                    foreach (var h in hs) ShipRow(h, (depth + 1) * 13);
            }
            foreach (bool building in new[] { false, true })
            {
                if (!independent.Contains(building)) continue;
                Text(body, building ? L("Under construction") : L("Unassigned Ships"), "section-title");
                foreach (var h in independent[building]) ShipRow(h, 13);
            }

            RetainVisibleUnits(fleetRows.Concat(divisionRows).Concat(shipRows));
            FleetTools(toolbar, CurrentSelection(), ds.Count > 1 || ds.Any(d => d.Fleet < 0) || independent.Contains(false));
        }

        void SelectNavalFormation(int id, int port, bool focus)
        {
            if (Blocked || modal != null) return;
            if (port < 0)
            {
                // Divisions sailing with a fleet share its voyage.
                int fleet = world.Divisions.Find(d => d.Id == id)?.Fleet ?? -1;
                var trip = world.Trips.Find(t => t.Unit == (fleet >= 0 ? fleet : id));
                if (trip != null) SelectTransit(trip, focus, fleet >= 0 ? id : -1);
                return;
            }
            SelectPort(world.Ports[port], focus, "Fleet");
            sound.Play(CampaignCue.SelectNavy);
            unitId = id;
            expanded.Add(id);
            RefreshFormation();
        }

        void SelectTransit(Transit trip, bool focus = true, int division = -1)
        {
            if (Blocked || modal != null || trip.Country != world.Player) return;
            ClearUnitSelection();
            if (division >= 0) selectedUnitIds.Add(division);
            selected = world.Ports[trip.Destination];
            tab = trip.Army || trip.SingleRegiment ? "Army" : "Fleet";
            sound.Play(tab == "Army" ? CampaignCue.SelectArmy : CampaignCue.SelectNavy);
            unitId = trip.Unit;
            if (focus) atlas.FocusPosition(trip.Position);
            Refresh();
            if (division >= 0)
            {
                var row = body.Q<Button>("fleet-unit-" + division);
                row?.schedule.Execute(() => body.ScrollTo(row));
            }
        }

        void ConfirmConvoy(int from, ChartPort to, int count, Action proceed, Transit diversion = null,
            bool invasion = false, bool retreat = false)
        {
            if (count <= 0 || from < 0 || (diversion == null && from == to.Id))
            {
                proceed();
                return;
            }
            var risks = world.ConvoyRisks(world.Player, from, to.Id, diversion).ToList();
            if (!risks.Any(risk => risk.enemy >= 0))
            {
                proceed();
                return;
            }
            var panel = OpenDialog(L("Transport interception risk"));
            panel.AddToClassList("event-dialog");
            var origin = diversion == null ? world.Ports[from].DisplayName : L("At sea");
            Text(panel, $"{origin} → {to.DisplayName}", "section-title").style.whiteSpace = WhiteSpace.Normal;
            Text(panel, F($"Transports: {count} · One regiment is lost per transport sunk."), "muted");
            Text(panel, retreat ? L("Defeat during retreat destroys the entire retreating force.")
                : L("Defeat cancels the move. Survivors return to their departure port."), "notice");
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var (port, control, enemy) in risks)
            {
                bool departure = diversion == null && port.Id == from;
                var phase = departure ? L("Departure") : port == to ? L("Arrival") : L("En route");
                Text(list, F($"{phase} · {port.DisplayName} · Sea control {control:P1}"), "section-title")
                    .style.whiteSpace = WhiteSpace.Normal;
                var detail = enemy < 0 ? L("No enemy ships available to intercept at present.")
                    : departure && !invasion ? F($"{world.Nations[enemy].DisplayName} will intercept immediately on departure.")
                    : F($"{world.Nations[enemy].DisplayName} can currently intercept here.");
                Text(list, detail, enemy < 0 ? "muted" : "notice");
            }
            Text(panel, L("Below 25% sea control, available enemy ships intercept once per region. Conditions may change before you reach it."), "muted");
            var actions = Row(panel);
            Button(actions, L("Cancel"), CloseDialog);
            var confirm = Button(actions, invasion ? L("Prepare invasion") : retreat ? L("Withdraw from battle")
                : diversion != null ? L("Change course") : L("Confirm departure"), () =>
            {
                CloseDialog();
                Change(proceed);
            });
            confirm.name = "confirmConvoy";
            confirm.AddToClassList("primary");
        }

        void OrderPort(ChartPort port)
        {
            if (world.Player < 0 || Blocked || modal != null || unitId < 0) return;
            var trip = world.Trips.Find(t => t.Unit == unitId && t.Country == world.Player);
            bool friendly = world.MayStation(world.Player, port.Owner);
            if (trip != null && selectedUnitIds.Count <= 1)
            {
                void Redirect()
                {
                    if (!world.Redirect(trip, port.Id))
                    {
                        Toast(L("No sea route to this port."));
                        return;
                    }
                    ClearUnitSelection();
                    selected = port;
                    sound.Play(CampaignCue.MoveOrder);
                    Toast(L("Moving to ") + port.DisplayName);
                }
                if (trip.Retreat) Toast(L("Retreating units cannot change course."));
                else if (trip.InterceptionId != 0 && world.Battles.Any(e => e.Id == trip.InterceptionId))
                    Toast(L("Units in combat cannot move."));
                else if (!friendly) Toast(L("No permission to station units at this port."));
                else if (trip.Army || trip.SingleRegiment)
                    ConfirmConvoy(trip.Origin, port, trip.SingleRegiment ? 1 : world.Regiments.Count(r => r.Corps == trip.Unit),
                        Redirect, diversion: trip);
                else Redirect();
            }
            else if (port == selected) Toast(L("Choose a different port."));
            else if (tab == "Army") IssueArmyOrder(port, invasion: !friendly);
            else if (!friendly) Toast(L("No permission to station units at this port."));
            else if (tab == "Fleet") IssueFleetOrder(CurrentSelection(), port);
            if (modal == null) Refresh();
        }

        void ReportOrders(ChartPort port, bool invasion, int movedId, List<string> failures)
        {
            string message = movedId >= 0 ? (invasion ? L("Preparing invasion of ") : L("Moving to ")) + port.DisplayName : "";
            if (failures.Count > 0)
            {
                if (message.Length > 0) message += "\n";
                var reasons = failures.Distinct().ToList();
                message += string.Join("\n", reasons.Take(3));
                if (reasons.Count > 3) message += $"\n… +{reasons.Count - 3}";
            }
            if (message.Length > 0) Toast(message);
            if (movedId >= 0) sound.Play(CampaignCue.MoveOrder);
            if (movedId >= 0 && !invasion)
            {
                ClearUnitSelection();
                unitId = movedId;
                selected = port;
            }
        }
    }
}
