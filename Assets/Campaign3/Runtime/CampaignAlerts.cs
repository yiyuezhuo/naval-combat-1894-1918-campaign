using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        VisualElement alerts;
        Button supplyWarning, fleetVacancies, divisionVacancies, unassignedShipAlert, unassignedDivisionAlert;
        readonly List<(Landing landing, NationalState.LandAssessment battle)> unsupplied = new();
        readonly List<(int id, int port, string name)> vacantFleets = new(), vacantDivisions = new();
        readonly List<(int id, int port)> unassignedShips = new(), unassignedDivisions = new();

        void BuildCampaignAlerts()
        {
            alerts = Row(root);
            alerts.pickingMode = PickingMode.Ignore;
            alerts.AddToClassList("campaign-alerts");
            void Position(GeometryChangedEvent _)
            {
                float left = tools.layout.xMax + 8, right = clock.layout.xMin - 8;
                // If there is no room for even one alert, wrap below the resource panel.
                bool below = right - left < 80;
                alerts.style.left = below ? StyleKeyword.Auto : new StyleLength(left);
                alerts.style.right = root.layout.width - right;
                alerts.style.top = below ? tools.layout.yMax + 6 : tools.layout.yMin;
            }
            tools.RegisterCallback<GeometryChangedEvent>(Position);
            clock.RegisterCallback<GeometryChangedEvent>(Position);

            Button Alert<T>(string name, string path, Func<List<T>> targets, Func<T, int> key, Action<T> select)
            {
                var button = Button(alerts, "", null);
                button.clicked += () =>
                {
                    if (Blocked || modal != null) return;
                    var items = targets();
                    if (items.Count == 0) return;
                    // The list is rebuilt as the campaign advances. Follow the last target by ID.
                    int last = button.userData is int id ? items.FindIndex(item => key(item) == id) : -1;
                    var next = items[(last + 1) % items.Count];
                    button.userData = key(next);
                    CloseForecast();
                    select(next);
                };
                button.name = name;
                button.Add(SummaryIcon(path));
                Text(button, "", "alert-count").pickingMode = PickingMode.Ignore;
                icons.AttachTooltip(button, alignRight: true);
                return button;
            }

            Button UnassignedAlert(string name, string path, List<(int id, int port)> units) =>
                Alert(name, path, () => units.GroupBy(u => u.port).OrderByDescending(g => g.Count()).ToList(),
                    group => group.Key, group =>
                    {
                        SelectPort(world.Ports[group.Key], true, "Fleet");
                        ShowUnits(group.Select(u => u.id));
                    });

            supplyWarning = Alert("supplyWarning", "Campaign3/LandingSupply", () => unsupplied,
                item => item.landing.Port, item => ShowBattleForecast(world.Ports[item.landing.Port], item.landing));
            fleetVacancies = Alert("fleetVacancies", "Campaign3/CreateFleet", () => vacantFleets,
                f => f.id, f => SelectNavalFormation(f.id, f.port, true));
            divisionVacancies = Alert("divisionVacancies", "Campaign3/OfficerIcons/personnel", () => vacantDivisions,
                d => d.id, d => SelectNavalFormation(d.id, d.port, true));
            unassignedShipAlert = UnassignedAlert("unassignedShips", "Naval/HudIcons/ship-profile", unassignedShips);
            unassignedDivisionAlert = UnassignedAlert("unassignedDivisions", "Campaign3/CreateDivision", unassignedDivisions);
        }

        string Station(int port) => port < 0 ? L("At sea") : world.Ports[port].DisplayName;

        void UpdateAlert(Button button, int count, string title, string detail = null)
        {
            button.style.display = count == 0 ? DisplayStyle.None : DisplayStyle.Flex;
            if (count == 0)
            {
                button.userData = null;
                return;
            }
            string value = count.ToString("N0", Culture);
            button.Q<Label>().text = value;
            icons.UpdateTooltip(button, title + " · " + value + (detail == null ? "" : "\n" + detail));
        }

        string SupplyDetails()
        {
            if (unsupplied.Count == 0) return null;
            var supply = new List<string>();
            foreach (var (landing, battle) in unsupplied)
            {
                var port = world.Ports[landing.Port];
                if (battle.DepartureControl < .75)
                    supply.Add(F($"{port.DisplayName} · Departure: {string.Join(", ", battle.Invasion.Select(c => world.Ports[c.Origin].DisplayName).Distinct())} ({battle.DepartureControl:P1})"));
                if (battle.TargetControl < .75) supply.Add(F($"{port.DisplayName} · Target ({battle.TargetControl:P1})"));
            }
            supply.Add(L("Restore sea control to 75% or withdraw the marines. Attacker firepower −90%."));
            return string.Join("\n", supply);
        }

        void RefreshCampaignAlerts(IEnumerable<Hull> inService)
        {
            alerts.style.display = world.Ended ? DisplayStyle.None : DisplayStyle.Flex;
            if (world.Ended) return;
            UpdateAlert(supplyWarning, unsupplied.Count, L("Landing supply disrupted"), SupplyDetails());
            int reserve = world.People.Count(o => o.Country == world.Player && o.Captor < 0 && o.Duty == Duty.Reserve);
            vacantFleets.Clear();
            vacantDivisions.Clear();
            unassignedShips.Clear();
            unassignedDivisions.Clear();
            var divisionsOutsideYard = new HashSet<int>();
            foreach (var ship in inService)
            {
                if (ship.UnassignedAtPort) unassignedShips.Add((ship.Id, ship.Port));
                else if (ship.Port >= 0 && ship.Division >= 0 && !ship.InYard) divisionsOutsideYard.Add(ship.Division);
            }
            if (reserve > 0)
                foreach (var fleet in world.Fleets)
                    if (fleet.Country == world.Player && world.Assigned(Duty.Fleet, fleet.Id) == null)
                        vacantFleets.Add((fleet.Id, fleet.Port, fleet.DisplayName));
            foreach (var division in world.Divisions)
            {
                if (division.Country != world.Player) continue;
                if (reserve > 0 && world.Assigned(Duty.Division, division.Id) == null)
                    vacantDivisions.Add((division.Id, division.Port, division.DisplayName));
                if (division.Port >= 0 && division.Fleet < 0 && divisionsOutsideYard.Contains(division.Id))
                    unassignedDivisions.Add((division.Id, division.Port));
            }

            void CommandAlert(Button button, string title, List<(int id, int port, string name)> vacancies)
            {
                string detail = vacancies.Count == 1 ? vacancies[0].name + " · " + Station(vacancies[0].port) + "\n" : "";
                UpdateAlert(button, vacancies.Count, title, detail +
                    F($"Available officers · {reserve}") + "\n" +
                    L("Fleets and divisions without a commander cannot fight or contribute to sea control."));
            }
            CommandAlert(fleetVacancies, L("Fleets without a commander"), vacantFleets);
            CommandAlert(divisionVacancies, L("Divisions without a commander"), vacantDivisions);
            UpdateAlert(unassignedShipAlert, unassignedShips.Count, L("Unassigned Ships"));
            UpdateAlert(unassignedDivisionAlert, unassignedDivisions.Count, L("Unassigned Divisions"));
        }
    }
}
