using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {

        FleetSelection CurrentSelection() => new(world, selected.Id, selectedUnitIds);


        void ShowFleet(Fleet fleet)
        {
            if (fleet == null) return;
            expanded.Add(fleet.Id);
            ShowUnits(new[] { fleet.Id });
        }

        void OrderFleet(Fleet target)
        {
            if (tab != "Fleet" || Blocked || modal != null || target == null || selectedUnitIds.Count == 0) return;
            if (target.Port != selected.Id)
            {
                Toast(L("Select a fleet in the same port."));
                return;
            }
            var selection = CurrentSelection();
            if (selection.Ships.Any(h => !h.Ready && world.FleetOf(h) != target.Id &&
                !selectedUnitIds.Contains(h.Division) && !selectedUnitIds.Contains(world.FleetOf(h))))
                Toast(L("Only ready ships can change divisions."));
            if (!selection.Fleets.Any(f => f != target) && !selection.Divisions.Any(d => d.Fleet != target.Id)
                && !selection.Ships.Any(h => h.Ready && world.FleetOf(h) != target.Id)) return;
            ShowFleet(world.AssignToFleet(selection, target));
        }

        void OrderDivision(Division target)
        {
            if (Blocked || modal != null) return;
            var selection = CurrentSelection();
            if (selection.Divisions.Count == 0 && selection.Ships.Count == 0) return;
            if (world.AssignToDivision(selection, target, out bool skipped))
            {
                expanded.Add(target.Fleet);
                expanded.Add(target.Id);
                ShowUnits(new[] { target.Id });
            }
            if (skipped) Toast(L("Some units could not join. Check ship type, readiness and the six-ship limit."));
        }


        void FleetTools(VisualElement row, FleetSelection selection, bool canConsolidate)
        {
            var fleet = selection.Count == 1 ? selection.Fleets.FirstOrDefault() : null;
            if (canConsolidate)
                UnitTool(row, "AutoMerge", L("Auto-merge at port"),
                    () => ShowFleet(world.ConsolidatePort(selected.Id, world.Player, fleet)));
            var repairs = world.Hulls.Where(h => h.Country == world.Player && h.Port == selected.Id
                && h.Division >= 0 && h.RepairDaysLeft > 0).ToList();
            if (repairs.Count > 0)
                UnitTool(row, "DetachRepairShips", L("Detach all ships under repair at this port"), () =>
                {
                    world.DetachShips(repairs);
                    ShowUnits(repairs.Select(h => h.Id));
                });
            if (fleet != null && world.Divisions.Count(d => d.Fleet == fleet.Id) > 1)
                UnitTool(row, "SplitFleet", L("Split fleet"), () =>
                {
                    expanded.Add(fleet.Id);
                    ShowFleet(world.SplitFleet(fleet));
                });
            if (selection.Count == 0) return;

            if (selection.Count == 1)
                UnitTool(row, "Detail", L("Detail"), () =>
                {
                    if (fleet != null) FleetDetail(fleet);
                    else if (selection.Divisions.Count > 0) DivisionDetail(selection.Divisions[0]);
                    else ShipDetail(selection.Ships[0], editCaptain: true);
                });

            bool readyShips = selection.Ships.Any(h => h.Ready);
            if (readyShips)
                UnitTool(row, "CreateDivision", L("Create Division"), () =>
                {
                    if (selection.Ships.Any(h => !h.Ready)) Toast(L("Only ready ships can change divisions."));
                    var created = world.CreateDivisions(selection);
                    foreach (var d in created)
                    {
                        expanded.Add(d.Fleet);
                        expanded.Add(d.Id);
                    }
                    ShowUnits(created.Select(d => d.Id));
                });
            if (selection.Divisions.Count > 0 || readyShips)
                UnitTool(row, "CreateFleet", L("Create Fleet"), () =>
                {
                    if (selection.Ships.Any(h => !h.Ready && !selectedUnitIds.Contains(h.Division)))
                        Toast(L("Only ready ships can change divisions."));
                    ShowFleet(world.AssignToFleet(selection, null));
                });
            if (selection.Divisions.Any(d => d.Fleet >= 0) || selection.Ships.Any(h => h.Division >= 0))
                UnitTool(row, "Detach", L("Detach"), () =>
                {
                    world.DetachSelection(selection);
                    ShowUnits(selection.Divisions.Select(d => d.Id).Concat(selection.Ships.Select(h => h.Id)));
                });
            if (selected.Owner == world.Player)
                UnitTool(row, "Scrap", L("Scrap"), () => ConfirmScrap(selection));
        }

        void IssueFleetOrder(FleetSelection selection, ChartPort to)
        {
            var orders = new List<(int id, Func<bool> sail)>();
            var repairs = new List<Hull>();
            var failures = new List<string>();
            string Unavailable(Hull h) => h.Name + " · " + world.ShipWorkStatus(h);

            void Plan(int id, string name, IEnumerable<Hull> ships, Func<bool> sail)
            {
                var members = ships.ToList();
                if (!NationalState.CanDepart(members))
                {
                    var blocked = members.FirstOrDefault(h => !h.Ready && h.RepairDaysLeft == 0);
                    failures.Add(blocked != null ? name + " · " + Unavailable(blocked)
                        : name + " · " + L("All ships are under repair."));
                    return;
                }
                repairs.AddRange(members.Where(h => h.RepairDaysLeft > 0));
                orders.Add((id, sail));
            }

            // Plan only the outermost selected units, before any ship changes its parent.
            foreach (var f in selection.Fleets)
                Plan(f.Id, f.DisplayName, world.ShipsOf(f), () => world.TransferFleet(f, to.Id, detachRepairs: true));
            foreach (var d in selection.Divisions)
                if (!selectedUnitIds.Contains(d.Fleet))
                    Plan(d.Id, d.DisplayName, world.Hulls.Where(h => h.Division == d.Id), () => world.Transfer(d, to.Id));
            foreach (var h in selection.Ships)
            {
                if (selectedUnitIds.Contains(h.Division) || selectedUnitIds.Contains(world.FleetOf(h))) continue;
                if (!h.Ready) failures.Add(Unavailable(h));
                else orders.Add((h.Id, () => world.TransferShip(h, to.Id)));
            }
            void Dispatch()
            {
                int moved = -1;
                foreach (var (id, sail) in orders)
                    if (sail()) moved = id;
                    else failures.Add(L("No sea route to this port."));
                ReportOrders(to, false, moved, failures);
            }
            if (repairs.Count == 0)
            {
                Dispatch();
                return;
            }

            var panel = OpenDialog(L("Detach ships under repair?"));
            panel.AddToClassList("scrap-dialog");
            Text(panel, F($"Leave these ships at {selected.DisplayName} for repairs and send the remaining ships to {to.DisplayName}?"), "muted");
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var h in repairs)
                Text(list, h.Name + " · " + world.ShipWorkStatus(h), "register-line");
            var actions = Row(panel);
            Button(actions, L("Cancel"), CloseDialog).name = "cancelRepairDeparture";
            var confirm = Button(actions, L("Detach and move"), () =>
            {
                CloseDialog();
                Change(Dispatch);
            });
            confirm.name = "confirmRepairDeparture";
            confirm.AddToClassList("primary");
        }

        string FleetStrength(List<Hull> ships) =>
            ships.Count + (ships.Count == 1 ? L(" ship") : L(" ships")) + " · " + F($"{ships.Sum(world.Tons):N0} t");

        void ConfirmScrap(FleetSelection selection)
        {
            var ships = world.SelectedShips(selection);
            if (ships.Count == 0) return;
            var panel = OpenDialog(L("Confirm scrapping"));
            panel.AddToClassList("scrap-dialog");
            Text(panel, FleetStrength(ships), "option-name");
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var h in ships)
            {
                var label = Text(list, h.Name + (h.BuildDaysLeft > 0 ? " · " + L("Under construction") : ""));
                label.userData = h;
            }
            var actions = Row(panel);
            Button(actions, L("Cancel"), CloseDialog);
            var confirm = Button(actions, L("Scrap"), () =>
            {
                CloseDialog();
                if (!world.ReleaseShips(ships)) { Toast(L("Ships can only be scrapped in a home port.")); return; }
                ShowUnits(Array.Empty<int>());
            });
            confirm.name = "confirmScrap";
        }

        ScrollView CommandDetail(string name, Duty duty, int seat, List<Hull> ships)
        {
            var panel = OpenDialog(name, nested: true);
            panel.AddToClassList("fleet-dossier");
            var summary = Row(panel);
            summary.Add(Flag(world.Nations[world.Player]));
            string location = ships.Count > 0 && ships[0].Port < 0 ? L("At sea") : selected.DisplayName;
            Text(summary, location + " · " + FleetStrength(ships), "option-name");
            Post(duty == Duty.Fleet ? L("Fleet commander") : L("Division commander"), duty, seat, host: panel);
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            return list;
        }

        void FleetDetail(Fleet fleet)
        {
            var ships = world.ShipsOf(fleet).ToList();
            var list = CommandDetail(fleet.DisplayName, Duty.Fleet, fleet.Id, ships);
            foreach (var d in world.Divisions.Where(d => d.Fleet == fleet.Id))
            {
                var members = ships.Where(h => h.Division == d.Id).ToList();
                Button(list, d.DisplayName + " · " + FleetStrength(members),
                    () => DivisionDetail(d));
            }
        }

        void DivisionDetail(Division div)
        {
            var ships = world.Hulls.Where(h => h.Division == div.Id).ToList();
            var list = CommandDetail(div.DisplayName, Duty.Division, div.Id, ships);
            foreach (var ship in ships)
                Button(list, FleetShipLabel(ship), () => ShipDetail(ship, editCaptain: true));
        }
    }
}
