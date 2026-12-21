using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        void SeaControl(VisualElement parent)
        {
            var opponents = world
                .Nations.Where(n => n.Id != world.Player && world.Alive(n.Id))
                .ToList();
            if (opponents.Count == 0)
                return;
            if (!opponents.Any(n => n.Id == rival))
                rival = opponents[0].Id;
            Text(parent, L("Sea Control"), "section-title").AddToClassList("sea-control-heading");
            Button(parent, L("Compare with ") + world.Nations[rival].DisplayName, () =>
                Options(
                    OpenDialog(L("Compare sea control")),
                    L("Find country"),
                    opponents,
                    n => n.DisplayName,
                    n => F($"{world.Share(selected.Id, world.Player, n.Id):P1} friendly control"),
                    n => rival = n.Id
                )
            );
            Text(
                parent,
                F($"{Nation.DisplayName}   {world.Share(selected.Id, world.Player, rival):P1}   ·   {selected.Input[world.Player]:N0} t/day"),
                "section-title"
            );
            Text(
                parent,
                F($"{world.Nations[rival].DisplayName}   {world.Share(selected.Id, rival, world.Player):P1}   ·   {selected.Input[rival]:N0} t/day"),
                "muted"
            );
            if (selected.Owner == world.Player || selected.Owner == rival)
                Text(parent, F($"{selected.DisplayName} port   ·   2,500 t/day"), "muted");
            foreach (var p in selected.Neighbors.Append(selected))
            {
                if (p.Owner != rival && p.Owner != world.Player) continue;
                foreach (var fleet in world.Fleets.Where(f => f.Port == p.Id))
                {
                    var active = world.Divisions.Where(d => d.Fleet == fleet.Id && world.Active(d)).Select(d => d.Id).ToHashSet();
                    double tons = world.Hulls.Where(h => h.Ready && active.Contains(h.Division)).Sum(world.Tons);
                    if (tons > 0) Text(parent, F($"{p.DisplayName} · {fleet.DisplayName} · {tons:N0} t/day"), "muted");
                }
            }
        }

        VisualElement locationSummary, locationCommands, locationActions, locationForces;

        bool CanViewFleet => world.MayStation(world.Player, selected.Owner)
            || world.Hulls.Any(h => h.Country == world.Player && h.Port == selected.Id);

        void LocationPanel(NationalState.NavalPreview preview)
        {
            if (locationCommands == null)
            {
                locationSummary = new VisualElement();
                body.Add(locationSummary);
                locationCommands = Row(body);
                locationCommands.AddToClassList("port-command-cards");
                locationActions = new VisualElement();
                body.Add(locationActions);
            }
            locationSummary.Clear();
            locationActions.Clear();
            Text(locationSummary, selected.DisplayName, "heading");
            var owner = Row(locationSummary);
            InteractiveFlag(owner, selected.Nation, "port-standard");
            Text(owner, selected.Nation.DisplayName, "option-name");
            if (selected.Sovereign != selected.Owner)
                Text(locationSummary, F($"Occupied by {selected.Nation.DisplayName} · Sovereignty: {world.Nations[selected.Sovereign].DisplayName}"), "notice");
            Text(locationSummary, F($"Monthly port income · {selected.FundIncome * selected.OccupationFactor:N0} funds · {selected.ManpowerIncome * selected.OccupationFactor:N1} manpower · {selected.OccupationFactor:P0} yield"), "muted");
            double severity = world.BombardmentIntensity(selected, selected.Owner);
            if (severity > 0)
            {
                Text(locationSummary, selected.BombardmentDuration, "muted");
                Text(locationSummary, F($"Garrison recovery halted · daily strength −{severity*.001:P2}, organization −{severity*.005:P2}"), "notice");
            }
            if (!string.IsNullOrEmpty(selected.OpeningAdministration))
                Text(locationSummary, F($"At campaign start · {L(selected.OpeningPolity)} · {L(selected.OpeningAdministration)}"), "muted");
            if (preview != null)
            {
                Button(locationSummary, F($"Naval encounter · {selected.EncounterProgress:0.#}% of {selected.EncounterDurationDays} days"),
                    () => ShowBattleForecast(selected, null));
                locationSummary.Add(locationForces);
                locationForces.tooltip = preview.Description;
                atlas.UpdateForces(locationForces, preview);
            }
            foreach (var landing in world.Landings.Where(l => l.Port == selected.Id &&
                (l.Attacker == world.Player || selected.Owner == world.Player)))
            {
                int enemy = landing.Attacker == world.Player ? selected.Owner : landing.Attacker;
                var button = Button(locationSummary,
                    $"{L("Land battle")} · {world.Nations[enemy].DisplayName} · {F($"Day {landing.Days}")}",
                    () => ShowBattleForecast(selected, landing));
                button.style.whiteSpace = WhiteSpace.Normal;
                button.style.height = StyleKeyword.Auto;
            }
            var fleet = selected.StationedFleet;
            Text(locationSummary, F($"Fleet · {fleet.ships} ships · {fleet.tons:N0} t"));
            int unassigned = selected.ShipActivity.unassigned;
            if (unassigned > 0)
                Text(locationSummary, F($"Unassigned ships · {unassigned}"), "muted");
            Text(locationSummary, F($"Army · {selected.StationedRegiments} regiments"));
            RenderCommandCards(locationCommands, selected);
            locationCommands.style.display = portCards.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            var links = Row(locationActions);
            if (CanViewFleet)
                Button(links, L("View fleet"), () => OpenPanel("Fleet"));
            if (world.MayStation(world.Player,selected.Owner) || world.Corps.Any(c => c.Country == world.Player && c.Port == selected.Id) || world.Regiments.Any(r => r.Port == selected.Id && r.Country == world.Player))
                Button(links, L("View army"), () => OpenPanel("Army"));
            if (selected.Owner == world.Player)
                PortConstruction(locationActions);
            SeaControl(locationActions);
        }

        VisualElement unitHeader;
        Label unitHint;

        void UnitPanel(bool army)
        {
            body.AddToClassList("fleet-panel");
            unitHeader = new VisualElement();
            unitHeader.AddToClassList("fleet-header");
            details.Insert(0, unitHeader);
            var heading = Row(unitHeader);
            bool sailing = ShowSelectedVoyage(heading);
            if (!sailing) Text(heading, selected.DisplayName + (army ? L(" · Marines") : ""), "heading");
            UnitTool(heading, "Port", L("Location overview"), () => OpenPanel("Location"));
            if (sailing) return;

            var nation = Row(unitHeader);
            nation.Add(Flag(selected.Nation));
            Text(nation, selected.Nation.DisplayName, "section-title");
            if (army)
            {
                ArmyFormation(UnitToolbar());
                unitHint = Text(details, L("Right-click a friendly port to move or an adjacent foreign port to prepare an invasion. Right-click a marine force to merge or reassign."), "fleet-hint");
            }
            else if (CanViewFleet)
            {
                Formation(UnitToolbar());
                unitHint = Text(details, L("Right-click a port to move. Right-click a fleet or division to merge or reassign."), "fleet-hint");
            }
            else Text(body, L("No ships."), "muted");
            InboundUnits(army);
        }

        VisualElement UnitToolbar()
        {
            var row = Row(unitHeader);
            row.AddToClassList("fleet-tools");
            return row;
        }

        void InboundUnits(bool army)
        {
            foreach (var t in world.Trips.Where(t => t.Country == world.Player && t.Destination == selected.Id
                && (t.Army || t.SingleRegiment) == army))
            {
                var b = Button(body, F($"Inbound · {world.UnitName(t)} from {world.Ports[t.Origin].DisplayName}"), () => SelectTransit(t));
                b.EnableInClassList("command-selected", unitId == t.Unit);
            }
        }

        bool ShowSelectedVoyage(VisualElement heading)
        {
            if (selectedUnitIds.Count > 1) return false;
            var t = world.Trips.Find(trip => trip.Unit == unitId && trip.Country == world.Player);
            if (t == null) return false;
            Text(heading, world.UnitName(t), "heading");
            var toolbar = UnitToolbar();
            if (t.Army && world.Corps.Find(c => c.Id == t.Unit) is Marines force)
                UnitTool(toolbar, "Detail", L("Detail"), () => ForceDetail(force));
            else if (t.SingleRegiment && world.Regiments.Find(r => r.Id == t.Unit) is Regiment regiment)
                UnitTool(toolbar, "Detail", L("Detail"), () => RegimentDetail(regiment));
            else if (t.WholeFleet && world.Fleets.Find(f => f.Id == t.Unit) is Fleet fleet)
                UnitTool(toolbar, "Detail", L("Detail"), () => FleetDetail(fleet));
            else if (t.IndependentShip && world.Hulls.Find(h => h.Id == t.Unit) is Hull single)
                UnitTool(toolbar, "Detail", L("Detail"), () => ShipDetail(single, editCaptain: true));
            else if (world.Divisions.Find(d => d.Id == t.Unit) is Division div)
                UnitTool(toolbar, "Detail", L("Detail"), () => DivisionDetail(div));
            Text(body, $"{world.Ports[t.Origin].DisplayName} → {world.Ports[t.Destination].DisplayName}", "section-title");
            if (t.WholeFleet)
                foreach (var d in world.Divisions.Where(d => d.Fleet == t.Unit))
                {
                    string title = F($"{d.DisplayName} · {world.Hulls.Count(h => h.Division == d.Id)} ships");
                    if (selectedUnitIds.Contains(d.Id))
                    {
                        var row = Button(body, title, () => DivisionDetail(d));
                        row.name = "fleet-unit-" + d.Id;
                        row.AddToClassList("command-selected");
                    }
                    else Text(body, title);
                    foreach (var ship in world.Hulls.Where(h => h.Division == d.Id))
                        Button(body, FleetShipLabel(ship), () => ShipDetail(ship, editCaptain: true));
                }
            else if (t.Army || t.SingleRegiment)
                foreach (var r in world.Regiments.Where(r => t.SingleRegiment ? r.Id == t.Unit : r.Corps == t.Unit))
                {
                    var row = Row(body);
                    RegimentBars(row, r);
                    Button(row, r.DisplayName, () => RegimentDetail(r)).AddToClassList("ship-node");
                }
            else if (!t.SingleRegiment && !t.IndependentShip)
                foreach (var h in world.Hulls.Where(h => h.Division == t.Unit))
                    Button(body, FleetShipLabel(h), () => ShipDetail(h, editCaptain: true));
            if (!t.Retreat)
                unitHint = Text(details, L("Right-click a friendly port to change course."), "fleet-hint");
            return true;
        }


        void AddRegiments(Marines force, List<Regiment> available)
        {
            var panel = OpenDialog(L("Add regiments · ") + force.DisplayName);
            panel.AddToClassList("regiment-dialog");
            var all = new Toggle { text = L("Select all") };
            panel.Add(all);
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            var choices = new Dictionary<Regiment, Toggle>();
            var confirm = Button(panel, "", () =>
            {
                foreach (var pair in choices)
                    if (pair.Value.value) world.JoinCorps(pair.Key, force);
                collapsedForces.Remove(force.Id);
                CloseDialog();
                Refresh();
            });
            void UpdateCount()
            {
                int count = choices.Values.Count(t => t.value);
                confirm.text = F($"Add selected ({count})");
                confirm.SetEnabled(count > 0);
                all.SetValueWithoutNotify(count == choices.Count);
            }
            foreach (var r in available)
            {
                var colonel = world.Assigned(Duty.Colonel, r.Id);
                var toggle = new Toggle { text = r.DisplayName + (colonel == null ? "" : " · " + colonel.Name) };
                list.Add(toggle);
                choices.Add(r, toggle);
                toggle.RegisterValueChangedCallback(_ => UpdateCount());
            }
            all.RegisterValueChangedCallback(e =>
            {
                foreach (var toggle in choices.Values) toggle.SetValueWithoutNotify(e.newValue);
                UpdateCount();
            });
            UpdateCount();
        }

        void RegimentBars(VisualElement parent, Regiment r)
        {
            var bars = Row(parent);
            bars.AddToClassList("regiment-bars");
            bars.tooltip = F($"Organization {r.Organization:0.#}% · Strength {r.Men:N0}/{Regiment.Establishment:N0}");
            icons.AttachTooltip(bars);
            void Bar(string kind, double percent)
            {
                var track = new VisualElement { pickingMode = PickingMode.Ignore };
                track.AddToClassList("regiment-bar");
                bars.Add(track);
                var fill = new VisualElement { pickingMode = PickingMode.Ignore };
                fill.AddToClassList(kind);
                fill.style.height = Length.Percent((float)Math.Clamp(percent, 0, 100));
                track.Add(fill);
            }
            Bar("organization-fill", r.Organization);
            Bar("strength-fill", 100d * r.Men / Regiment.Establishment);
        }


        void Treasury(MonthlyBudget b)
        {
            Text(body, L("National treasury"), "heading");

            void Hint(VisualElement target, string tip)
            {
                target.tooltip = tip;
                icons.AttachTooltip(target);
            }

            Label Line(VisualElement parent, string name, string value, string css)
            {
                var row = Row(parent);
                row.AddToClassList("budget-row");
                row.AddToClassList(css);
                Text(row, name, "budget-name");
                return Text(row, value, "budget-value");
            }

            void Item(string name, double amount, string formula)
            {
                var value = Line(body, name, amount.ToString("N0", Culture), "budget-item");
                value.parent.EnableInClassList("budget-zero", amount == 0);
                Hint(value.parent, formula);
            }

            var summary = new VisualElement();
            summary.AddToClassList("budget-summary");
            body.Add(summary);
            var figures = Row(summary);
            Label Figure(string label, string value, string css)
            {
                var column = new VisualElement();
                column.AddToClassList("budget-figure");
                column.AddToClassList(css);
                figures.Add(column);
                Text(column, label, "muted");
                return Text(column, value, "budget-amount");
            }
            Figure(L("Cash"), Nation.Cash.ToString("N0", Culture), "budget-cash");
            SetSignColor(Figure(L("Projected net"), b.Net.ToString("+#,0;−#,0;0", Culture), "budget-net"), b.Net);
            Line(summary, L("Projected balance"), (Nation.Cash + b.Net).ToString("N0", Culture), "budget-balance");
            Hint(summary, L("Projected net = income − expenses\nProjected balance = cash + projected net") + "\n"
                + L("Forecast assumes current ports, orders and ongoing land battles continue."));

            string yieldRule = L("Occupied ports yield no funds or manpower. Ceded foreign ports yield 25%.");
            string tribute = L("Vassals pay 25% of their port revenue to their overlord.");
            string reparations = L("Each treaty sets a percentage of the payer’s port revenue.");
            Line(body, L("Income"), b.Income.ToString("+#,0;−#,0;0", Culture), "budget-total").AddToClassList("amount-positive");
            Item(L("Port revenue"), b.PortIncome,
                F($"Port revenue {b.Base:N0} × {b.EventFactor:0.00} economy × {1 + .01 * b.Years:0.00} growth") + "\n" + yieldRule);
            if (world.Nations.Any(n => n.Overlord == Nation.Id))
                Item(L("Tribute from vassals"), b.TributeIn, tribute);
            if (b.ReparationsIn > 0)
                Item(L("War reparations"), b.ReparationsIn, reparations);

            Line(body, L("Expenses"), (-b.Expenses).ToString("+#,0;−#,0;0", Culture), "budget-total");
            var costs = new List<(string name, double amount, string formula)>
            {
                (L("Ship upkeep"), b.ShipUpkeep, L("Ship points ÷ 50, prorated for days outside construction and repair.")),
                (L("Repairs"), b.Repairs, L("Ship points ÷ 50 × 3, prorated for days under repair.")),
                (L("Shipbuilding"), b.Shipbuilding, L("Ship points ÷ standard build days per day worked. The final day is prorated.")),
                (L("Raising regiments"), b.RegimentBuilding, F($"10,000 ÷ {NationalState.RecruitDays} per regiment per training day")),
                (L("Army upkeep"), b.ArmyUpkeep, F($"200 per regiment × {b.ArmyFactor:0.##} headquarters factor. Combat days cost {NationalState.RegimentCombatUpkeepMultiplier}×, prorated over the month.")),
                (L("Naval design"), b.Research, F($"5% of monthly income × {b.DesignFactor:0.##} per active slot, prorated by funded days.")),
            };
            if (Nation.Overlord >= 0)
                costs.Add((F($"Tribute to {world.Nations[Nation.Overlord].DisplayName}"), b.TributeOut, tribute));
            if (b.ReparationsOut > 0)
                costs.Add((L("War reparations"), b.ReparationsOut, reparations));
            foreach (var cost in costs.OrderByDescending(c => c.amount))
                Item(cost.name, cost.amount, cost.formula);

            double recruits = world.ManpowerIncome(Nation.Id);
            double capacity = 120 * recruits;
            double gain = NationalState.MonthlyManpowerGain(Nation.Manpower, recruits);
            var reserve = new VisualElement();
            reserve.AddToClassList("budget-reserve");
            body.Add(reserve);
            Line(reserve, L("Reserve manpower"), $"{Nation.Manpower:N0} / {capacity:N0}", "budget-strength");
            var meter = new VisualElement();
            meter.AddToClassList("budget-meter");
            reserve.Add(meter);
            var fill = new VisualElement();
            fill.style.width = Length.Percent(capacity > 0 ? (float)Math.Clamp(100 * Nation.Manpower / capacity, 0, 100) : 0);
            meter.Add(fill);
            SetSignColor(Line(reserve, L("Monthly gain"), gain.ToString("+#,0.0;−#,0.0;0", Culture), "budget-gain"), gain);
            Hint(reserve, F($"Ports provide {recruits:N1} manpower per month. Reserves stop growing at 120 months of output.") + "\n" + yieldRule);
        }

        static void SetSignColor(Label label, double value)
        {
            if (value != 0) label.AddToClassList(value > 0 ? "amount-positive" : "amount-negative");
        }

        void DesignPanel(MonthlyBudget b)
        {
            Text(body, L("Naval design"), "heading");
            Text(body, F($"Cost per slot · {b.DesignFactor * .05:0.##%} of monthly income"));
            Text(body, F($"Expenses · {b.Research:N0}"), "muted");
            Text(body, F($"Design slots   {Nation.Slots.Count}/{NationalState.DesignSlotLimit}"), "section-title");
            foreach (int number in Enumerable.Range(1, NationalState.DesignSlotLimit))
            {
                var project = Nation.Slots.Find(s => s.Number == number);
                if (project == null)
                {
                    var empty = Button(body, "", () => ChooseDesign(number));
                    empty.name = "designSlot-" + number;
                    empty.AddToClassList("design-slot");
                    var caption = new VisualElement();
                    empty.Add(caption);
                    Text(caption, F($"Design slot {number}"), "option-name");
                    Text(caption, L("Choose ship type"), "muted");
                    Text(empty, "+", "design-add");
                    continue;
                }
                var slot = new VisualElement { name = "designSlot-" + number, userData = project };
                slot.AddToClassList("design-slot");
                body.Add(slot);
                var header = Row(slot);
                Text(header, F($"Design {number} · {ShipClass.GetAcronymFor(project.Type)}"), "option-name");
                Act(header, L("Abandon design"), () => Nation.Slots.Remove(project));
                var due = world.Date.AddDays(NationalState.DesignDays - project.DaysWorked);
                Text(slot, F($"{project.DaysWorked}/{NationalState.DesignDays} days · Due {due:yyyy-MM-dd}"), "muted");
                slot.Add(new ProgressBar { highValue = NationalState.DesignDays, value = project.DaysWorked });
            }
        }

        void ChooseDesign(int number)
        {
            var panel = OpenDialog(F($"Design slot {number}"));
            panel.AddToClassList("design-dialog");
            var types = world.DesignTypes(Nation).ToList();
            if (types.Count == 0)
            {
                Text(panel, L("No eligible designs remain."), "muted");
                return;
            }
            Text(panel, F($"Fund a design slot · {NationalState.DesignDays} days"), "muted");
            Text(panel, L("Choose ship type"), "section-title");
            var options = Row(panel);
            options.AddToClassList("design-types");
            ShipType? chosen = null;
            var actions = Row(panel);
            actions.AddToClassList("design-actions");
            Button Method(string label, string hint, Action action)
            {
                // Keep the hover target enabled even when the method itself is unavailable.
                var target = new VisualElement { tooltip = hint };
                actions.Add(target);
                var button = Button(target, label, action);
                button.tooltip = hint;
                button.SetEnabled(false);
                icons.AttachTooltip(target);
                return button;
            }
            var automatic = Method(L("Automatic design"),
                L("Randomly selects a historical ship class of this type from the current year or the preceding 10 years."), () =>
                {
                    if (!chosen.HasValue) return;
                    if (!world.AddSlot(Nation, chosen.Value, number)) Toast(L("No eligible designs remain."));
                    CloseDialog();
                    Refresh();
                });
            automatic.name = "automaticDesign";
            var manual = Method(L("Manual design"), L("Coming soon"), null);
            manual.name = "manualDesign";
            manual.pickingMode = PickingMode.Ignore;
            foreach (var type in types)
            {
                var choice = Button(options, ShipClass.GetAcronymFor(type), () =>
                {
                    chosen = type;
                    foreach (var item in options.Children())
                        item.EnableInClassList("command-selected", Equals(item.userData, type));
                    automatic.SetEnabled(true);
                    automatic.AddToClassList("primary");
                });
                choice.AddToClassList("design-choice");
                choice.userData = type;
                choice.tooltip = NavalText.Instance.GetEnum(type);
                icons.AttachTooltip(choice, above: true);
            }
        }

        void PortConstruction(VisualElement parent)
        {
            Text(parent, L("Construction"), "section-title");
            if (Nation.Designs.Count > 0)
                Button(parent, L("Order warship"), () => ShipOrders(selected)).name = "orderWarship";
            Act(parent, F($"Raise regiment · 10,000 · {NationalState.RecruitDays} days"), () =>
            {
                if (!world.BuildRegiment(selected.Id))
                    Toast(!world.RegimentRoom(world.Player,1,true) ? L("The army treaty limit prevents recruitment.") : L("Insufficient funds or reserve manpower."));
            });
            foreach (var h in world.Hulls.Where(h => h.Port == selected.Id && h.InYard))
                Text(parent, $"{h.Name} · {world.ShipWorkStatus(h)}").userData = h;
            foreach (
                var r in world.Regiments.Where(r => r.Port == selected.Id && r.RecruitDaysLeft > 0)
            )
            {
                var recruitment = new VisualElement { userData = r };
                parent.Add(recruitment);
                Text(recruitment, r.RecruitDaysLeft == 1 && !world.RegimentRoom(r.Country,1) ? r.DisplayName + " · " + L("Deployment held by treaty") : F($"{r.DisplayName} · {r.RecruitDaysLeft} days left · Due {world.Date.AddDays(r.RecruitDaysLeft):yyyy-MM-dd}"));
                Act(recruitment, L("Cancel recruitment"), () => world.ReleaseRegiment(r));
            }
        }

        void Government()
        {
            Text(body, Nation.DisplayName, "heading");
            int id = Nation.Id;
            Post(L("Head of state"), Duty.Head, id,
                F($"Political ability determines the monthly chance that each prisoner joins your country.\nHome country survives: {world.PrisonerRecruitmentChance(id, true):0.##%}\nHome country eliminated: {world.PrisonerRecruitmentChance(id, false):0.##%}"));
            double yard = world.YardFactor(id);
            Post(L("Shipyards"), Duty.Yard, id,
                F($"Naval strategy affects ship construction time and total cost.\nCurrent time and cost: {yard:0.##%} of base\nCompletion dates use the current shipyard rate."));
            double design = world.ResearchFactor(id);
            Post(L("Naval design"), Duty.Design, id,
                F($"Naval strategy affects the monthly cost of funded design slots.\nCurrent cost per slot: {design * .05:0.##%} of income ({design:0.##%} of base cost)"));
            Post(L("Army headquarters"), Duty.Army, id,
                F($"Land strategy affects regiment upkeep, including combat days.\nCurrent upkeep: {world.ArmyFactor(id):0.##%} of base"));
        }

        ChartNation viewedNation;

        VisualElement Flag(ChartNation n)
        {
            var flag = new VisualElement { pickingMode = PickingMode.Ignore };
            flag.AddToClassList("national-flag");
            flag.generateVisualContent += ctx => CampaignAtlas.DrawFlag(ctx, flag.contentRect, n);
            return flag;
        }

        void ShowCountry(ChartNation n)
        {
            viewedNation = n;
            OpenPanel("Country");
        }

        void InteractiveFlag(VisualElement host, ChartNation n, string css)
        {
            var flag = Flag(n);
            flag.name = css;
            flag.AddToClassList(css);
            flag.pickingMode = PickingMode.Position;
            flag.focusable = true;
            flag.tooltip = n.DisplayName;
            flag.AddManipulator(new Clickable(() => ShowCountry(n)));
            flag.RegisterCallback<NavigationSubmitEvent>(e => { ShowCountry(n); e.StopPropagation(); });
            host.Add(flag);
            icons.AttachTooltip(flag);
        }

        Button CountryButton(VisualElement host, ChartNation n, Action<ChartNation> select = null)
        {
            var b = Button(host, "", () => (select ?? ShowCountry)(n));
            b.name = "country-" + n.Id;
            b.tooltip = n.DisplayName;
            b.AddToClassList("country-link");
            b.Add(Flag(n));
            Text(b, n.DisplayName, "option-name");
            return b;
        }

        VisualElement OfficerLink(VisualElement parent, Officer officer, string role)
        {
            var row = Row(parent);
            row.AddToClassList("posting");
            var picture = Button(row, "", () => OfficerDetail(officer));
            picture.AddToClassList("portrait-button");
            picture.SetEnabled(officer != null);
            picture.tooltip = officer == null ? L("Vacant") : L("View officer details");
            Portrait(picture, officer);
            var info = new VisualElement();
            info.style.flexShrink = 1;
            row.Add(info);
            Text(info, role, "muted");
            Text(info, officer?.Name ?? L("Vacant"), "option-name");
            return info;
        }

        void CountryPanel(MonthlyBudget playerBudget)
        {
            var n = viewedNation ?? Nation;
            body.Add(Flag(n));
            Text(body, n.DisplayName, "heading");
            if (!string.IsNullOrEmpty(n.OpeningStatus))
                Text(body, L("At campaign start · ") + L(n.OpeningStatus), "muted");
            OfficerLink(body, world.Assigned(Duty.Head, n.Id), L("Head of state"));
            Text(body, F($"Capital · {n.CapitalPort.DisplayName}"));
            var ships = world.Hulls.Where(h => h.Country == n.Id && h.BuildDaysLeft <= 0).ToList();
            Text(body, F($"{ships.Count} ships · {ships.Sum(world.Tons):N0} t"), "section-title");
            var forces = Row(body);
            forces.AddToClassList("country-metrics");
            ResourceValue(forces, L("Ports"), "Campaign3/Port").text = world.Ports.Count(p => p.Owner == n.Id).ToString("N0");
            ResourceValue(forces, L("Fleets"), "Naval/HudIcons/national-fleet").text = world.Fleets.Count(f => f.Country == n.Id).ToString("N0");
            ResourceValue(forces, L("Regiments"), "Naval/HudIcons/national-rifle").text =
                world.Regiments.Count(r => r.Country == n.Id && r.RecruitDaysLeft == 0).ToString("N0");
            var funds = Row(body);
            funds.AddToClassList("country-metrics");
            ResourceValue(funds, L("Prestige"), "Campaign3/OfficerIcons/seniority").text = n.Prestige.ToString("N0");
            ResourceValue(funds, L("Treasury"), "Naval/HudIcons/national-coins").text = n.Cash.ToString("N0");
            var budget = n == Nation ? playerBudget : world.Forecast(n);
            Text(body, F($"Next settlement · {budget.Settlement:yyyy-MM-dd}"), "muted");
            Text(body, F($"Income   {budget.Income:N0}\nExpenses   {budget.Expenses:N0}\nExpected change   {budget.Net:+#,0;−#,0;0}"));
            Button(body, L("View officers"), () => ShowOfficers(country: n)).name = "countryOfficers";
            Button(body, L("View ships"), () => ShowShipRegister(n)).name = "countryShips";
            if (n != Nation)
            {
                bool war = world.War(n.Id, world.Player);
                Text(body, war ? L("At war with your country") : L("At peace with your country"));
                TreatyActions(body, n);
            }
            ShowLimits(body,n.Id);
            if (n.Wars.Count == 0)
                Text(body, L("No current wars"), "muted");
            else
            {
                Text(body, L("At war with"), "section-title");
                foreach (var enemy in n.Wars.Select(id => world.Nations[id]).OrderBy(enemy => enemy.DisplayName))
                    CountryButton(body, enemy);
            }
            CountryAgreements(n);
            Button(body, L("Diplomacy"), () => OpenPanel("Diplomacy"));
        }

        void CountryAgreements(ChartNation nation)
        {
            var others = world.Nations.Where(n => n != nation && world.Alive(n.Id)).OrderBy(n => n.DisplayName);
            void Group(string title, Func<ChartNation, bool> include)
            {
                var partners = others.Where(include).ToArray();
                if (partners.Length == 0) return;
                Text(body, L(title), "section-title");
                foreach (var partner in partners) CountryButton(body, partner);
            }
            Group("Defensive allies", n => world.Allied(nation.Id, n.Id));
            Group("Overlord", n => nation.Overlord == n.Id);
            Group("Vassals", n => n.Overlord == nation.Id);
            Group("May station forces in", n => world.MayStation(nation.Id, n.Id));
            Group("Grants port access to", n => world.MayStation(n.Id, nation.Id));
        }

        void ShowShipRegister(ChartNation nation)
        {
            var panel = OpenDialog(L("Ship register · ") + nation.DisplayName);
            var ships = world.Hulls.Where(h => h.Country == nation.Id).OrderBy(h => h.Name).ToList();
            int building = ships.Count(h => h.BuildDaysLeft > 0);
            Text(panel, F($"{ships.Count} ships · {ships.Count - building} in service · {building} under construction"), "section-title");
            var search = new TextField(L("Search ships"));
            panel.Add(search);
            var list = new ScrollView { name = "countryShipList" };
            list.AddToClassList("option-list");
            panel.Add(list);

            var entries = ships.Concat(world.RetiredShips.Where(h => h.Country == nation.Id).OrderBy(h => h.Name)).Select(h =>
            {
                var design = catalog.Designs[h.Design].Specification;
                string spec = F($"{ShipClass.GetAcronymFor(design.type)} · {design.name.GetShortName()} class · {world.Tons(h):N0} t");
                if (world.RetiredShips.Contains(h)) return (ship: h, spec, posting: L("Out of service"));
                var posting = ShipPosting(h);
                return (ship: h, spec, posting: posting.location + " · " + (h.Ready ? posting.formation : posting.status));
            }).ToList();

            void Fill(string query)
            {
                list.Clear();
                foreach (var entry in entries)
                {
                    if ((entry.ship.Name + " " + entry.spec + " " + entry.posting).IndexOf(query, StringComparison.OrdinalIgnoreCase) < 0)
                        continue;
                    var row = Button(list, "", () => ShipDetail(entry.ship));
                    row.AddToClassList("ship-register-entry");
                    row.AddToClassList("option-row");
                    Text(row, entry.ship.Name, "option-name");
                    Text(row, entry.spec);
                    Text(row, entry.posting, "muted");
                }
                if (list.contentContainer.childCount == 0)
                    Text(list, ships.Count == 0 ? L("No ships.") : L("No ships match."), "muted");
            }
            search.RegisterValueChangedCallback(e => Fill(e.newValue));
            Fill("");
            search.Focus();
        }

        void Diplomacy()
        {
            Text(body, L("Foreign relations"), "heading");
            if (world.ArmsTreaties(world.Player).Any())
                Button(body, L("Review disarmament"), ArmamentRegister);

            var header = Row(body);
            header.AddToClassList("relations-header");
            Text(header, L("Country"), "relations-country");
            Text(header, L("Relation"), "relations-status");
            Text(header, L("Opinion"), "relations-opinion");

            (int rank, string title, string css) Relation(ChartNation n)
            {
                if (world.War(world.Player, n.Id)) return (0, L("At war"), "amount-negative");
                if (world.Date < world.TruceEnd(world.Player, n.Id)) return (1, L("Truce"), "relations-truce");
                if (world.Allied(world.Player, n.Id)) return (2, L("Alliance"), "relations-ally");
                if (n.Overlord == world.Player) return (2, L("Vassal"), "relations-ally");
                if (Nation.Overlord == n.Id) return (2, L("Overlord"), "relations-ally");
                return (3, L("Peace"), "relations-peace");
            }

            var countries = world.Nations.Where(n => n != Nation && world.Alive(n.Id))
                .Select(n => (nation: n, relation: Relation(n))).OrderBy(pair => pair.relation.rank);
            foreach (var (nation, relation) in countries)
            {
                var row = CountryButton(body, nation);
                row.AddToClassList("relations-row");
                Text(row, relation.title, "relations-status").AddToClassList(relation.css);
                int opinion = world.Opinion(nation.Id, world.Player);
                SetSignColor(Text(row, opinion.ToString("+0;−0;0", Culture), "relations-opinion"), opinion);
                Text(row, "›", "relations-arrow");
            }
        }

        void BattleDialog(Encounter e)
        {
            sound.Play(CampaignCue.NavalBattle);
            var panel = OpenDialog(e.ActionName, dismissible: false);
            modal.userData = e;
            if (e.Type == ActionType.TorpedoRaid)
                Text(panel, F($"Raiders: {world.Nations[(e.RaidAttackerIsA ? e.A : e.B).Country].DisplayName} · Local time {e.LocalStartMinute / 60:00}:{e.LocalStartMinute % 60:00} · {Encounter.RaidDurationMinutes} minutes"));
            ShowBattleSides(panel, F($"Waters off {world.Ports[e.Region].DisplayName} · {world.Date:dd MMM yyyy}"),
                new[] { world.DescribeSortie(e.A), world.DescribeSortie(e.B) }, encounter: e);
            var actions = Row(panel);
            actions.AddToClassList("battle-actions");
            Button(
                actions,
                string.IsNullOrEmpty(world.BattleXml)
                    ? L("Enter naval battle")
                    : L("Resume naval battle"),
                () =>
                {
                    world.Save();
                    NavalGame.LaunchBattle(new NationalBattle(world, e));
                }
            );
            if (string.IsNullOrEmpty(world.BattleXml))
                Act(actions, L("Delegate battle"), () => world.Proxy(e));
        }

        void ShowCaptives(VisualElement parent, List<int> ids, int country = -1)
        {
            if (ids == null) return;
            var officers = world.People.Where(o => ids.Contains(o.Id) && (country < 0 || o.Country == country)).ToList();
            if (officers.Count == 0) return;
            Text(parent, L("Captured officers"), "section-title");
            foreach (var officer in officers)
                OfficerLink(parent, officer, officer.Captor < 0 ? L("Released") : L("Captured by ") + world.Nations[officer.Captor].DisplayName);
        }

        void BattleVerdict(VisualElement panel, string label, int outcome)
        {
            var verdict = Text(panel.Q<Label>(className: "dialog-title").parent, label, "battle-verdict");
            verdict.EnableInClassList("victory", outcome > 0);
            verdict.EnableInClassList("defeat", outcome < 0);
        }

        void ShowLandResult(VisualElement panel, CampaignNotice notice)
        {
            panel.AddToClassList("naval-dialog");
            var player = notice.LandSides.Find(s => s.Country == world.Player);
            if (player != null)
            {
                if (player.Outcome != 0)
                    sound.Play(player.Outcome > 0 ? CampaignCue.LandVictory : CampaignCue.LandDefeat);
                string result = player.Outcome == 0 ? "No decision" : player.Outcome > 0 ? "Victory" : "Defeat";
                BattleVerdict(panel, L(result), player.Outcome);
            }
            Text(panel, notice.Message, "muted");
            var header = ForecastPair(panel);
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            var columns = ForecastPair(list);
            foreach (var side in notice.LandSides.OrderByDescending(s => s.Country == world.Player))
            {
                var cell = ForecastSide(header, side.Country);
                Text(cell, L(side.Attacking ? "Attacker" : "Defender"), "option-name");
                Text(cell, F($"{side.Units.Count} regiments · {side.InitiallyPresent:N0} men committed"), "battle-strength");
                Text(cell, F($"Personnel lost · {side.Lost:N0}"), "option-name");
                var column = ForecastSide(columns, side.Country, false);
                OfficerLink(column, world.People.Find(o => o.Id == side.Commander), L("Command"));
                foreach (var unit in side.Units)
                {
                    string name = unit.Name == "Port garrison" ? L(unit.Name) : FormationName(unit.Name);
                    Text(column, unit.Remaining == 0 ? F($"{name} · Annihilated") : name, "option-name");
                    Text(column, F($"{unit.Remaining:N0}/{unit.InitialMen:N0} men · {unit.InitialMen - unit.Remaining:N0} lost"), "muted");
                }
            }
        }

        void ShowBattleSides(VisualElement panel, string location, IList<NavalSideReport> reports, List<int> captives = null, Encounter encounter = null)
        {
            panel.AddToClassList("naval-dialog");
            if (encounter == null && reports.FirstOrDefault(s => s.Country == world.Player) is NavalSideReport player)
            {
                var level = (VictoryLevel)((int)VictoryLevel.Draw + player.Grade);
                BattleVerdict(panel, NavalText.Instance.GetEnum(level), player.Grade);
            }
            Text(panel, location, "muted");
            if (encounter != null && (!encounter.A.Strength.Recorded || !encounter.B.Strength.Recorded))
                Text(panel, L("Original sortie modifiers unavailable. Estimates use current sea control and naval strategy."), "muted");
            var sides = reports.OrderByDescending(s => s.Country == world.Player).ToArray();
            double total = sides.Sum(s => s.Tons);
            double Share(NavalSideReport side) => total > 0 ? side.Tons / total : .5;

            void Pair(VisualElement parent, Action<VisualElement, NavalSideReport> draw)
            {
                var row = Row(parent);
                row.AddToClassList("battle-pair");
                foreach (var side in sides)
                {
                    var cell = new VisualElement();
                    cell.AddToClassList("battle-side");
                    if (side.Country != world.Player) cell.AddToClassList("battle-opponent");
                    row.Add(cell);
                    draw(cell, side);
                }
            }

            Pair(panel, (cell, side) =>
            {
                var nation = world.Nations[side.Country];
                var title = Row(cell);
                title.Add(Flag(nation));
                Text(title, nation.DisplayName, "option-name");
                Text(cell, F($"{side.Ships.Count} ships   ·   {side.Tons:N0} t   ·   {Share(side):P1}"), "battle-strength");
                if (encounter != null)
                {
                    bool isSideA = side.Country == encounter.A.Country;
                    var sortie = isSideA ? encounter.A : encounter.B;
                    var strength = sortie.Strength.Recorded ? sortie.Strength
                        : world.CalculateSortieStrength(encounter.Region, sortie, isSideA ? encounter.B : encounter.A);
                    Text(cell, F($"Sea control {strength.SeaControlShare:P1} · sortie budget {strength.SeaControlFactor - 1:+0%;-0%;0%}"), "muted");
                    Text(cell, F($"Naval strategy difference · sortie budget {strength.StrategyFactor - 1:+0%;-0%;0%}"), "muted");
                }
                if (!string.IsNullOrEmpty(side.Outcome))
                    Text(cell, side.Outcome, "option-name");
            });
            var bar = new VisualElement { tooltip = L("Share of total tonnage at the start of the battle") };
            bar.AddToClassList("tonnage-bar");
            var playerShare = new VisualElement();
            playerShare.style.width = Length.Percent((float)(100 * Share(sides[0])));
            bar.Add(playerShare);
            panel.Add(bar);
            icons.AttachTooltip(bar);

            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            void Gains(VisualElement host, NavalSideReport side, int id)
            {
                var gain = side.Gains?.Find(g => g.OfficerId == id) ?? default;
                if (gain.OfficerId <= 0) return;
                var metrics = Row(host);
                metrics.AddToClassList("battle-gain");
                var detail = new List<string> { F($"XP +{gain.Experience} · Merit +{gain.Merit:0.#}") };
                void SkillGain(int amount, Skill skill)
                {
                    if (amount > 0) detail.Add(L(SkillNames[(int)skill]) + " +" + amount);
                }
                SkillGain(gain.Tactical, Skill.NavalTactical);
                SkillGain(gain.Operational, Skill.NavalOperational);
                SkillGain(gain.Strategic, Skill.NavalStrategic);
                OfficerMetric(metrics, "experience", $"+{gain.Experience}", string.Join("\n", detail));
                OfficerMetric(metrics, "seniority", $"+{gain.Merit:0.#}", L("Seniority"));
            }
            void Participant(VisualElement host, NavalSideReport side, int id, string role)
            {
                var person = world.People.Find(o => o.Id == id);
                var info = OfficerLink(host, person, role);
                if (person != null) Gains(info, side, id);
            }
            Pair(list, (cell, side) =>
            {
                var officers = Row(cell);
                officers.AddToClassList("battle-officers");
                bool combined = side.Planner == side.Commander;
                Participant(officers, side, side.Planner, combined ? L("Planning & command") : L("Planning"));
                if (!combined)
                    Participant(officers, side, side.Commander, L("Command"));
                if (side.Gains != null)
                    foreach (var gain in side.Gains.Where(g => g.OfficerId != side.Planner && g.OfficerId != side.Commander
                        && !side.Ships.Any(s => s.Captain == g.OfficerId)))
                        Participant(officers, side, gain.OfficerId, L("Division commander"));
                ShowCaptives(cell, captives, side.Country);
            });
            Pair(list, (cell, side) =>
            {
                foreach (var ship in side.Ships)
                {
                    var row = Row(cell);
                    row.AddToClassList("battle-ship");
                    var captain = ship.Captain > 0 ? world.People.Find(o => o.Id == ship.Captain) : null;
                    if (captain != null)
                    {
                        var portrait = Button(row, "", () => OfficerDetail(captain));
                        portrait.AddToClassList("portrait-button");
                        Portrait(portrait, captain);
                        portrait.tooltip = captain.Name;
                        icons.AttachTooltip(portrait);
                    }
                    Text(row, ship.Type, "battle-type");
                    var info = new VisualElement();
                    info.AddToClassList("battle-ship-info");
                    row.Add(info);
                    Text(info, ship.Name, "option-name");
                    var status = Text(info, string.IsNullOrEmpty(ship.Condition) ? L(ship.Port) : L(ship.Condition), "muted");
                    status.EnableInClassList("battle-loss", ship.Lost);
                    if (captain != null) Gains(row, side, captain.Id);
                    Text(row, F($"{ship.Tons:N0} t"), "battle-tons");
                }
            });
        }

        void EventDialog(NationalEvent e)
        {
            var panel = OpenDialog(L(e.Kind.ToString()), dismissible: false);
            panel.AddToClassList("event-dialog");
            modal.userData = e;
            var content = new ScrollView();
            panel.Add(content);
            var person = world.People.Find(o => o.Id == e.Subject);
            var head = world.Assigned(Duty.Head, e.Nation);
            var ship = world.Hulls.Find(h => h.Id == e.Subject);
            bool resolved = !string.IsNullOrEmpty(e.Result);
            var prior = resolved ? world.People.Find(o => o.Id == e.PriorCommander) : null;
            string message = resolved ? e.Result : e.Kind switch
            {
                Incident.Rescue => F($"Attempt to rescue {person?.Name ?? L("the officer")} from captivity?"),
                Incident.Abduction => F($"Attempt to capture {person?.Name ?? L("the officer")}?"),
                Incident.Faction => F($"Back {person?.Name ?? L("the candidate")} for head of state?"),
                Incident.Coup => (person?.Name ?? L("A challenger")) + L(" is challenging the head of state."),
                Incident.Border => F($"A border clash has brought your country to war with {world.Nations[e.Rival].DisplayName}."),
                Incident.Boom => L("Monthly income rises by 10% for 12 months."),
                Incident.Slump => L("Monthly income falls by 10% for 12 months."),
                _ => F($"A mine has struck {ship?.Name ?? L("a vessel")}."),
            };
            var description = Text(content, message, "event-message");
            var people = Row(content);
            void Participant(Officer officer, string role)
            {
                if (officer == null) return;
                var entry = new VisualElement();
                entry.AddToClassList("event-person");
                people.Add(entry);
                Portrait(entry, officer);
                Text(entry, role, "muted");
                Text(entry, officer.Name, "option-name");
            }
            switch (e.Kind)
            {
                case Incident.Coup:
                case Incident.Faction:
                    Participant(person, e.Kind == Incident.Coup ? L("Challenger") : L("Candidate"));
                    Participant(resolved ? prior : head, L("Incumbent at the time"));
                    break;
                case Incident.Rescue: Participant(person, L("Captive officer")); break;
                case Incident.Abduction: Participant(person, L("Target officer")); break;
                case Incident.Border:
                    Participant(head, world.Nations[e.Nation].DisplayName);
                    Participant(world.Assigned(Duty.Head, e.Rival), world.Nations[e.Rival].DisplayName);
                    break;
                case Incident.FriendlyMine:
                case Incident.EnemyMine:
                    Participant(resolved ? prior : ship == null ? null : world.Assigned(Duty.Captain, ship.Id), L("Captain"));
                    break;
            }
            var actions = Row(panel);
            void ShowResult()
            {
                panel.Q<Label>(className: "dialog-title").text = L(e.Kind.ToString()) + L(" · Outcome");
                description.text = e.Result;
                actions.Clear();
                var next = Button(actions, L("Continue"), () =>
                {
                    if (modal?.userData == e) Change(() => world.PendingEvents.Remove(e));
                });
                next.Focus();
            }
            if (resolved)
            {
                ShowResult();
                return;
            }
            void Choice(string title, bool support) => Button(actions, title, () =>
            {
                if (modal?.userData != e || !string.IsNullOrEmpty(e.Result)) return;
                world.ResolveEvent(e, support);
                ShowResult();
                Refresh();
            });
            if (
                e.Kind is Incident.Rescue or Incident.Abduction or Incident.Coup or Incident.Faction
            )
            {
                string yes = e.Kind is Incident.Rescue or Incident.Abduction
                    ? F($"Authorize · {e.Cost:N0}")
                    : L("Support");
                Choice(yes, true);
                Choice(L("Decline"), false);
            }
            else
                Choice(L("Acknowledge"), true);
        }
    }
}
