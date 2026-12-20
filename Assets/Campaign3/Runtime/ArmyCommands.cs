using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        readonly HashSet<int> collapsedForces = new();

        (List<Marines> forces, List<Regiment> regiments) ArmySelection() =>
            (world.Corps.Where(c => c.Country == world.Player && selectedUnitIds.Contains(c.Id)).ToList(),
             world.Regiments.Where(r => r.Country == world.Player && selectedUnitIds.Contains(r.Id)).ToList());

        void ArmyFormation(VisualElement toolbar)
        {
            var forces = world.Corps.Where(c => c.Country == world.Player &&
                (c.Port == selected.Id || c.Origin == selected.Id)).ToList();
            var troops = world.Regiments.Where(r => r.Country == world.Player && r.RecruitDaysLeft == 0)
                .ToLookup(r => r.Corps);
            var independent = troops[-1].Where(r => r.Port == selected.Id).ToList();
            if (unitId >= 0 && !selectedUnitIds.Contains(unitId))
            {
                ClearUnitSelection();
                selectedUnitIds.Add(unitId);
                selectionAnchor = unitId;
                var regiment = world.Regiments.Find(r => r.Id == unitId);
                collapsedForces.Remove(regiment?.Corps ?? unitId);
            }
            foreach (var landing in world.Landings.Where(l => l.Port == selected.Id))
                Text(body, F($"{world.Nations[landing.Attacker].DisplayName} landing · Day {landing.Days}"), "notice");

            var forceRows = new List<int>();
            var regimentRows = new List<int>();
            void RegimentRow(Regiment r)
            {
                var row = Row(body);
                row.AddToClassList("formation-row");
                if (r.Corps >= 0) row.style.marginLeft = 27;
                RegimentBars(row, r);
                CommandPortrait(row, L("Colonel"), Duty.Colonel, r.Id);
                var node = Button(row, r.DisplayName, null);
                node.AddToClassList("ship-node");
                BindUnit(node, r, r.Id, regimentRows);
            }

            if (forces.Count > 0) Text(body, F($"Marine forces · {forces.Count}"), "section-title");
            foreach (var c in forces)
            {
                var members = troops[c.Id];
                bool open = !collapsedForces.Contains(c.Id);
                var node = Branch(0, F($"{c.DisplayName}   ·   {members.Count()} R"), L("Force commander"),
                    Duty.Marines, c.Id, open, () =>
                    {
                        if (open) collapsedForces.Add(c.Id);
                        else collapsedForces.Remove(c.Id);
                    });
                BindUnit(node, c, c.Id, forceRows);
                OnRightClick(node.parent, () => OrderForce(c));
                if (open)
                    foreach (var r in members) RegimentRow(r);
            }
            if (independent.Count > 0) Text(body, F($"Unassigned regiments · {independent.Count}"), "section-title");
            foreach (var r in independent) RegimentRow(r);
            RetainVisibleUnits(forceRows.Concat(regimentRows));
            ArmyTools(toolbar, independent);
            ShowInvasionPreparations(forces, troops);
        }

        void ShowInvasionPreparations(List<Marines> forces, ILookup<int, Regiment> troops)
        {
            var preparing = forces.Where(c => c.Target >= 0 && c.Port == selected.Id && !c.Fighting
                && (selectedUnitIds.Count == 0 || selectedUnitIds.Contains(c.Id)
                    || troops[c.Id].Any(r => selectedUnitIds.Contains(r.Id)))).ToList();
            if (preparing.Count == 0) return;

            // Keep a single order visible as the tree scrolls. Multiple orders share the tree's scroll area.
            var summary = new VisualElement { name = "invasionOrders" };
            if (preparing.Count == 1) unitHeader.Add(summary);
            else body.Insert(0, summary);
            foreach (var force in preparing)
            {
                var order = new VisualElement();
                order.AddToClassList("invasion-order");
                summary.Add(order);
                if (forces.Count > 1 && (selectedUnitIds.Count != 1 || !selectedUnitIds.Contains(force.Id)))
                    Text(order, force.DisplayName, "option-name");
                ForceOrderSummary(order, force);
            }
        }

        void ShowForce(Marines force)
        {
            collapsedForces.Remove(force.Id);
            ShowUnits(new[] { force.Id });
        }

        void OrderForce(Marines target)
        {
            if (tab != "Army" || target == null || Blocked || modal != null || selectedUnitIds.Count == 0) return;
            if (target.Port != selected.Id || !world.CanOrderForce(target))
            {
                Toast(L("Choose an available marine force in the same port."));
                return;
            }
            var (forces, regiments) = ArmySelection();
            bool changed = false, skipped = false;
            foreach (var source in forces)
            {
                if (source == target) continue;
                if (world.MergeForces(source, target)) changed = true;
                else skipped = true;
            }
            foreach (var r in regiments)
            {
                if (r.Corps == target.Id || selectedUnitIds.Contains(r.Corps)) continue;
                if (!world.CanBoard(r, target)) { skipped = true; continue; }
                world.JoinCorps(r, target);
                changed = true;
            }
            if (changed) ShowForce(target);
            if (skipped) Toast(L("Some units could not join. Check their port and combat status."));
        }

        void ArmyTools(VisualElement row, List<Regiment> independent)
        {
            var (forces, regiments) = ArmySelection();
            int count = forces.Count + regiments.Count;
            var force = count == 1 ? forces.FirstOrDefault() : null;
            var local = forces.Where(c => c.Port == selected.Id && world.CanOrderForce(c)).ToList();
            var ready = regiments.Where(r => r.Port == selected.Id && world.CanReorganize(r)).ToList();
            if (force != null && force.Port == selected.Id && world.CanSplitForce(force, out _))
                UnitTool(row, "SplitForce", L("Split marine force"), () =>
                {
                    var created = world.SplitForce(force);
                    if (created == null) return;
                    collapsedForces.Remove(force.Id);
                    ShowForce(created);
                }, icon: "SplitFleet");
            if (count == 1)
            {
                string detail = L("Detail");
                if (force?.Target >= 0) detail += " · " + ForceStatus(force);
                UnitTool(row, "Detail", detail, () =>
                {
                    if (force != null) ForceDetail(force);
                    else RegimentDetail(regiments[0]);
                });
            }
            if (selected.Owner == world.Player && (count == 0 || ready.Count > 0))
                UnitTool(row, "CreateForce", L("Create marine force"), () =>
                {
                    var created = world.NewCorps(selected.Id);
                    foreach (var r in ready) world.JoinCorps(r, created);
                    ShowForce(created);
                }, icon: "CreateFleet");
            if (force != null && local.Contains(force))
            {
                var available = independent.Where(r => world.CanBoard(r, force)).ToList();
                if (available.Count > 0)
                    UnitTool(row, "AddRegiments", F($"Add regiments ({available.Count})"), () => AddRegiments(force, available));
            }
            var attached = ready.Where(r => r.Corps >= 0).ToList();
            if (attached.Count > 0)
                UnitTool(row, "Detach", L("Detach"), () =>
                {
                    foreach (var r in attached) world.JoinCorps(r, null);
                    ShowUnits(attached.Select(r => r.Id));
                });
            if (local.Any(c => c.Target >= 0))
                UnitTool(row, "CancelLanding", L("Cancel preparation"), () => Change(() =>
                {
                    foreach (var c in local) world.CancelPreparation(c);
                }));
            var empty = local.Where(world.CanDisbandEmptyCorps).ToList();
            var releasable = ready.Where(r => selected.Owner == r.Country).ToList();
            if (empty.Count > 0 || releasable.Count > 0)
                UnitTool(row, "Disband", L("Disband"), () => ConfirmDisband(empty, releasable), icon: "Scrap");
        }

        void IssueArmyOrder(ChartPort port, bool invasion)
        {
            var (forces, regiments) = ArmySelection();
            var failures = new List<string>();
            var moving = new List<Marines>();
            var marching = new List<Regiment>();
            if (invasion && !selected.Neighbors.Contains(port))
            {
                Toast(L("Invasions must start from an adjacent port."));
                return;
            }
            foreach (var c in forces)
            {
                if (c.Port != selected.Id || !world.CanOrderForce(c))
                    failures.Add(c.DisplayName + " · " + L("Units in combat cannot move."));
                else if (invasion && !world.HasTroops(c))
                    failures.Add(c.DisplayName + " · " + L("Add a regiment before preparing an invasion."));
                else if (invasion && world.Assigned(Duty.Marines, c.Id) == null)
                    failures.Add(c.DisplayName + " · " + L("Assign a commander before preparing an invasion."));
                else if (invasion && !world.CanPrepare(c, port.Id))
                    failures.Add(L("Diplomatic restrictions prevent an invasion from this port."));
                else moving.Add(c);
            }
            foreach (var r in regiments)
            {
                if (selectedUnitIds.Contains(r.Corps)) continue;
                if (invasion) failures.Add(L("Select a marine force to invade. Individual regiments cannot invade."));
                else if (r.Port != selected.Id || !world.CanReorganize(r))
                    failures.Add(r.DisplayName + " · " + L("Units in combat cannot move."));
                else marching.Add(r);
            }
            int count = marching.Count + moving.Sum(c => world.Regiments.Count(r => r.Corps == c.Id));
            ConfirmConvoy(selected.Id, port, count, () =>
            {
                int moved = -1;
                foreach (var c in moving)
                {
                    if (invasion ? world.Prepare(c, port.Id) : world.StationCorps(c, port.Id))
                    {
                        if (moved < 0) moved = c.Id;
                    }
                    else failures.Add(c.DisplayName + " · " + L("No sea route to this port."));
                }
                foreach (var r in marching)
                {
                    if (!world.TransferRegiment(r, port.Id)) failures.Add(r.DisplayName + " · " + L("No sea route to this port."));
                    else if (moved < 0) moved = r.Id;
                }
                ReportOrders(port, invasion, moved, failures);
            }, invasion: invasion);
        }

        void ConfirmDisband(List<Marines> empty, List<Regiment> regiments)
        {
            var panel = OpenDialog(L("Confirm disbandment"));
            panel.AddToClassList("scrap-dialog");
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var c in empty) Text(list, c.DisplayName);
            foreach (var r in regiments) Text(list, r.DisplayName + " · " + RegimentStrength(r));
            var actions = Row(panel);
            Button(actions, L("Cancel"), CloseDialog);
            Button(actions, L("Disband"), () =>
            {
                CloseDialog();
                foreach (var r in regiments) world.ReleaseRegiment(r);
                foreach (var c in empty) world.DisbandEmptyCorps(c);
                ShowUnits(Array.Empty<int>());
            }).name = "confirmDisband";
        }

        string ForceStatus(Marines c)
        {
            var state = c.Fighting ? L("In combat") : c.Port < 0 ? L("At sea") : F($"Preparing · {c.Prepared}/30 days");
            return state + " · " + world.Ports[c.Target].DisplayName;
        }

        void ForceOrderSummary(VisualElement parent, Marines force)
        {
            Text(parent, ForceStatus(force), "notice");
            if (force.Origin < 0) return;
            var p = world.Ports[force.Target];
            Text(parent, F($"Sea control · departure {world.Share(force.Origin, force.Country, p.Owner):P1} · target {world.Share(force.Target, force.Country, p.Owner):P1}"), "muted");
        }

        string RegimentStrength(Regiment r) =>
            F($"{r.Men:N0}/{Regiment.Establishment:N0} men · {r.Organization:0.#}% organization");

        VisualElement ArmyDetail(string name, int port, string title, Duty duty, int id)
        {
            var panel = OpenDialog(name, nested: true);
            panel.AddToClassList("fleet-dossier");
            var summary = Row(panel);
            summary.Add(Flag(Nation));
            Text(summary, port >= 0 ? world.Ports[port].DisplayName : L("At sea"), "option-name");
            Post(title, duty, id, host: panel);
            return panel;
        }

        void ForceDetail(Marines force)
        {
            var panel = ArmyDetail(force.DisplayName, force.Port, L("Force commander"), Duty.Marines, force.Id);
            var members = world.Regiments.Where(r => r.Corps == force.Id).ToList();
            string count = members.Count + " " + L(members.Count == 1 ? "regiment" : "regiments");
            Text(panel, F($"{count} · {members.Sum(r => r.Men):N0} men"), "section-title");
            if (force.Target >= 0) ForceOrderSummary(panel, force);
            else if (world.Defending(force)) Text(panel, L("In combat"), "notice");
            var list = new ScrollView();
            list.AddToClassList("option-list");
            panel.Add(list);
            foreach (var r in members)
            {
                var row = Row(list);
                RegimentBars(row, r);
                var button = Button(row, r.DisplayName + " · " + RegimentStrength(r), () => RegimentDetail(r));
                button.AddToClassList("force-member");
                button.userData = r;
            }
        }

        void RegimentDetail(Regiment r)
        {
            var panel = ArmyDetail(r.DisplayName, r.Port, L("Colonel"), Duty.Colonel, r.Id);
            Text(panel, world.Corps.Find(c => c.Id == r.Corps)?.DisplayName ?? L("Unassigned"), "section-title");
            var row = Row(panel);
            RegimentBars(row, r);
            Text(row, RegimentStrength(r));
        }
    }
}
