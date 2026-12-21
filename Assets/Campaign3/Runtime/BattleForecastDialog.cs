using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        VisualElement forecastPanel;
        ScrollView forecastScroll;
        Label forecastProgress;
        ChartPort forecastPort;
        Landing forecastLanding;
        int forecastRival;
        bool forecastRefreshDeferred;
        ScrollView landBattleQueue, navalBattleQueue, warQueue;
        readonly Dictionary<Landing, string> landStrength = new();

        string StrengthRatio(NationalState.LandAssessment battle)
        {
            if (battle == null) return "—";
            var (friendly, enemy) = battle.AvailableStrength(world.Player);
            if (friendly + enemy == 0) return "—";
            int share = (int)Math.Round(100 * friendly / (friendly + enemy), MidpointRounding.AwayFromZero);
            return $"{share}% : {100 - share}%";
        }

        void RefreshWarQueue()
        {
            var rows = warQueue.contentContainer;
            var wars = world.Conflicts.Where(w => w.Member(world.Player)).ToList();
            foreach (var old in rows.Children().Where(r => !wars.Contains((CampaignWar)r.userData)).ToArray())
                old.RemoveFromHierarchy();
            foreach (var w in wars)
            {
                var row = rows.Children().OfType<Button>().FirstOrDefault(b => b.userData == w);
                if (row == null)
                {
                    row = Button(warQueue,"",() => ShowWar(w));
                    row.AddToClassList("campaign-summary-row");
                    row.userData = w;
                    var flags = new VisualElement { name = "enemyFlags", pickingMode = PickingMode.Ignore };
                    flags.AddToClassList("war-flags");
                    row.Add(flags);
                    Text(row,"","sidebar-value");
                    icons.AttachTooltip(row,alignRight:true);
                }
                var enemies = w.Side(!w.OnA(world.Player)).ToList();
                var holder = row.Q("enemyFlags");
                if (!holder.Children().Select(f => (int)f.userData).SequenceEqual(enemies))
                {
                    holder.Clear();
                    foreach (int enemy in enemies)
                    {
                        var flag = Flag(world.Nations[enemy]);
                        flag.userData = enemy;
                        holder.Add(flag);
                    }
                }
                var (sea, land) = world.WarPoints(w,world.Player);
                row.Q<Label>().text = (sea + land).ToString("+0.#;-0.#;0", Culture);
                row.tooltip = string.Join(", ",enemies.Select(n => world.Nations[n].DisplayName)) + "\n" + WarBalance(w);
            }
            warQueue.parent.style.display = rows.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void RefreshNavalBattleQueue(List<NationalState.NavalPreview> previews)
        {
            var rows = navalBattleQueue.contentContainer;
            var byPort = rows.Children().ToDictionary(row => (ChartPort)row.userData);
            int index = 0;
            foreach (var preview in previews.OrderBy(p => p.Port.EncounterDaysLeft))
            {
                var port = preview.Port;
                if (!byPort.TryGetValue(port, out var row))
                {
                    row = Button(navalBattleQueue, "", () => ShowBattleForecast(port, null));
                    row.userData = port;
                    row.AddToClassList("naval-summary");
                    var title = Row(row);
                    title.Add(SummaryIcon("Naval/HudIcons/national-fleet"));
                    Text(title, port.DisplayName, "sidebar-name");
                    Text(title, "", "sidebar-value");
                    var balance = Row(row);
                    balance.Add(SummaryIcon("Campaign3/SeaControl"));
                    Text(balance, "", "naval-control");
                    Text(balance, "", "naval-friendly");
                    Text(balance, L("vs"), "muted");
                    Text(balance, "", "naval-enemy");
                    icons.AttachTooltip(row, alignRight:true);
                }
                if (rows[index] != row) row.PlaceBehind(rows[index]);
                index++;
                var ours = preview.Forces[0];
                double enemies = preview.Forces.Skip(1).Sum(f => f.tons);
                int days = port.EncounterDaysLeft;
                row.Q<Label>(className:"sidebar-value").text = days == 1 ? L("1 day left") : F($"{days} days left");
                row.Q<Label>(className:"naval-control").text = ours.share.ToString("0.#%", Culture);
                row.Q<Label>(className:"naval-friendly").text = CompactTons(ours.tons);
                row.Q<Label>(className:"naval-enemy").text = CompactTons(enemies);
                row.tooltip = port.DisplayName + " · " + F($"Expected encounter · {world.Date.AddDays(days):yyyy-MM-dd}")
                    + "\n" + L("Sea control and tonnage (ours vs all opponents)") + "\n" + preview.Description;
            }
            while (rows.childCount > index) rows.RemoveAt(rows.childCount - 1);
            navalBattleQueue.parent.style.display = index > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void RefreshLandBattleQueue()
        {
            landStrength.Clear();
            unsupplied.Clear();
            var rows = landBattleQueue.contentContainer;
            for (int i = rows.childCount - 1; i >= 0; i--)
            {
                var landing = (Landing)rows[i].userData;
                if (!world.Landings.Contains(landing) || (landing.Attacker != world.Player && world.Ports[landing.Port].Owner != world.Player))
                    rows.RemoveAt(i);
            }
            foreach (var landing in world.Landings)
            {
                var port = world.Ports[landing.Port];
                bool attacking = landing.Attacker == world.Player;
                if (!attacking && port.Owner != world.Player) continue;
                var row = rows.Children().OfType<Button>().FirstOrDefault(b => b.userData == landing);
                if (row == null)
                {
                    row = Button(landBattleQueue, "", () => ShowBattleForecast(port, landing));
                    row.userData = landing;
                    row.AddToClassList("campaign-summary-row");
                    row.Add(SummaryIcon(attacking ? "Campaign3/LandAttack" : "Campaign3/LandDefense"));
                    Text(row, "", "sidebar-name");
                    Text(row, "", "sidebar-value");
                    icons.AttachTooltip(row,alignRight:true);
                }
                var battle = world.AssessLanding(landing);
                if (attacking && battle != null && !battle.Supplied)
                    unsupplied.Add((landing, battle));
                string ratio = StrengthRatio(battle);
                landStrength.Add(landing, ratio);
                row.Q<Label>(className:"sidebar-name").text = port.DisplayName;
                row.Q<Label>(className:"sidebar-value").text = ratio;
                var enemy = world.Nations[attacking ? port.Owner : landing.Attacker];
                row.tooltip = port.DisplayName + " · " + F($"Day {landing.Days}") + "\n"
                    + (attacking ? F($"Attacking · {enemy.DisplayName}") : F($"Defending · {enemy.DisplayName}"))
                    + "\n" + L("Frontline and reserve firepower (ours : theirs)") + " · " + ratio;
            }
            landBattleQueue.parent.style.display = rows.childCount > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        void ShowBattleForecast(ChartPort port, Landing landing)
        {
            if (modal != null || Blocked || world.Player < 0) return;
            bool opening = forecastPanel == null || forecastPort != port || forecastLanding != landing;
            CloseForecast();
            forecastPort = port;
            forecastLanding = landing;
            forecastRival = -1;
            forecastPanel = new VisualElement { name = "battleForecast" };
            foreach (var style in new[] { "dialog", "command-dialog", "naval-dialog", "forecast-dialog" })
                forecastPanel.AddToClassList(style);
            root.Add(forecastPanel);
            var header = Row(forecastPanel);
            Text(header, (landing == null ? L("Naval forecast") : L("Land battle")) + " · " + port.DisplayName, "dialog-title");
            LocateButton(header, "locateBattle", () =>
            {
                CloseForecast();
                atlas.FocusPosition(landing == null ? port.RegionCenter : port.Location);
            });
            var close = Button(header, "×", CloseForecast);
            close.tooltip = L("Close");
            EnableForecastDrag(forecastPanel, header);
            forecastProgress = Text(forecastPanel, "", "muted");
            forecastScroll = new ScrollView();
            forecastScroll.AddToClassList("option-list");
            forecastPanel.Add(forecastScroll);
            RefreshForecast();
            if (opening && forecastPanel != null)
                sound.Play(landing == null ? CampaignCue.NavalBattle : CampaignCue.LandBattle);
        }

        static void EnableForecastDrag(VisualElement window, VisualElement header)
        {
            int pointer = -1;
            Vector2 grabOffset = default;
            header.RegisterCallback<PointerDownEvent>(e =>
            {
                if (pointer >= 0 || e.button != 0 || e.target is Button) return;
                pointer = e.pointerId;
                grabOffset = window.WorldToLocal(e.position);
                header.CapturePointer(pointer);
                e.StopPropagation();
            });
            header.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (pointer != e.pointerId) return;
                var bounds = window.parent.contentRect;
                var desired = window.parent.WorldToLocal(e.position) - grabOffset - bounds.position;
                var travel = bounds.size - window.layout.size;
                // Anchor within the available travel so resizing the viewport keeps the whole window visible.
                float x = travel.x > 0 ? Mathf.Clamp01(desired.x / travel.x) * 100 : 50;
                float y = travel.y > 0 ? Mathf.Clamp01(desired.y / travel.y) * 100 : 50;
                window.style.left = Length.Percent(x);
                window.style.top = Length.Percent(y);
                window.style.translate = new Translate(Length.Percent(-x), Length.Percent(-y));
                e.StopPropagation();
            });
            void Release(int id)
            {
                if (id != pointer) return;
                pointer = -1;
                header.ReleasePointer(id);
            }
            header.RegisterCallback<PointerUpEvent>(e => Release(e.pointerId));
            header.RegisterCallback<PointerCancelEvent>(e => Release(e.pointerId));
            header.RegisterCallback<PointerCaptureOutEvent>(e => { if (pointer == e.pointerId) pointer = -1; });
        }

        void CloseForecast()
        {
            forecastPanel?.RemoveFromHierarchy();
            forecastPanel = null;
            forecastScroll = null;
            forecastProgress = null;
            forecastPort = null;
            forecastLanding = null;
            forecastRefreshDeferred = false;
        }

        void RefreshForecast()
        {
            if (forecastPanel == null) return;
            if (world.Ended || (forecastLanding != null && !world.Landings.Contains(forecastLanding)))
            {
                CloseForecast();
                return;
            }
            // Keep a pressed ship, officer or rival button alive until it receives its click.
            for (int id = 0; id < PointerId.maxPointers; id++)
            {
                if (forecastScroll.panel.GetCapturingElement(id) is VisualElement control && forecastScroll.Contains(control))
                {
                    forecastRefreshDeferred = true;
                    return;
                }
            }
            forecastRefreshDeferred = false;
            if (forecastLanding == null) NavalForecast(forecastPort);
            else LandForecast(forecastPort, forecastLanding);
        }

        static VisualElement ForecastPair(VisualElement parent)
        {
            var row = Row(parent);
            row.AddToClassList("battle-pair");
            return row;
        }

        VisualElement ForecastSide(VisualElement row, int country, bool header = true)
        {
            var cell = new VisualElement();
            cell.AddToClassList("battle-side");
            if (country != world.Player) cell.AddToClassList("battle-opponent");
            row.Add(cell);
            if (header)
            {
                var nation = world.Nations[country];
                var title = Row(cell);
                title.Add(Flag(nation));
                Text(title, nation.DisplayName, "option-name");
            }
            return cell;
        }

        static void Chance(VisualElement parent, string name, double chance)
        {
            var box = new VisualElement();
            box.AddToClassList("forecast-chance");
            parent.Add(box);
            Text(box, name, "muted");
            Text(box, chance.ToString("P1", Culture), chance > 0 ? "option-name" : "muted");
            var track = new VisualElement();
            track.AddToClassList("forecast-meter");
            box.Add(track);
            var fill = new VisualElement();
            fill.style.width = Length.Percent((float)(100 * chance));
            track.Add(fill);
        }

        void NavalForecast(ChartPort port)
        {
            var forces = world.EncounterShips(port);
            var pairs = world.EncounterPairs(forces, port.Id);
            int player = world.Player;
            var rivals = pairs.Where(p => p.a == player || p.b == player)
                .Select(p => p.a == player ? p.b : p.a).ToList();
            if (rivals.Count == 0) { CloseForecast(); return; }
            forecastProgress.text = F($"Encounter {port.EncounterProgress:0.0}% · {port.EncounterElapsedDays}/{port.EncounterDurationDays} days")
                + " · " + F($"Expected encounter · {world.Date.AddDays(port.EncounterDaysLeft):yyyy-MM-dd}");
            var scroll = forecastScroll;
            scroll.Clear();
            var choices = Row(scroll);
            choices.style.flexWrap = Wrap.Wrap;
            var content = new VisualElement();
            scroll.Add(content);
            if (rivals.Count > 1)
                foreach (int id in rivals)
                    Button(choices, world.Nations[id].DisplayName, () => Draw(id)).userData = id;
            Draw(rivals.Contains(forecastRival) ? forecastRival : rivals[0]);

            void Draw(int enemy)
            {
                forecastRival = enemy;
                foreach (var item in choices.Children())
                    item.EnableInClassList("command-selected", (int)item.userData == enemy);
                content.Clear();
                var sides = new[] { player, enemy };
                var row = ForecastPair(content);
                double Tonnage(int id) => forces.TryGetValue(id, out var ships) ? ships.Sum(world.Tons) : 6 * world.Library.Transport.Specification.displacementTons;
                double total = sides.Sum(Tonnage);
                foreach (int id in sides)
                {
                    var ships = forces.GetValueOrDefault(id);
                    double tons = Tonnage(id);
                    var cell = ForecastSide(row, id);
                    Text(cell, F($"{ships?.Count ?? 6} ships   ·   {tons:N0} t   ·   {tons / total:P1}"), "battle-strength");
                    double share = world.Share(port.Id, id, id == player ? enemy : player);
                    Text(cell, F($"Sea control {port.Control[id]:N0} · {share:P1}"), "muted");
                    if (ships != null)
                    {
                        var planner = world.Planner(ships);
                        OfficerLink(cell, planner, L("Planning") + " · " + Posting(planner));
                    }
                }
                Text(content, L("Battle type for this pair"), "section-title");
                if (pairs.Count > 1)
                    Text(content, F($"Pair chance {1d / pairs.Count:P1} · {rivals.Count} of {pairs.Count} possible pairs involve your country."), "muted");
                var odds = ForecastPair(content);
                if (world.Lesson != null)
                    Chance(odds, Encounter.NameOf(IncheonExercise.ContactType), 1);
                else
                {
                    var options = forces.ContainsKey(player) && forces.ContainsKey(enemy)
                        ? world.EncounterOptions(forces[player], forces[enemy], port.Id)
                        : new List<(ActionType type,int weight)> { (world.LandingConvoyType(port.Id, forces.ContainsKey(player) ? enemy : player), 20) };
                    double weights = options.Sum(o => o.weight);
                    foreach (var (type, weight) in options)
                        Chance(odds, Encounter.NameOf(type), weight / weights);
                }
                Text(content, L("Eligible ships"), "section-title");
                Text(content, world.Lesson != null
                    ? L("All ships listed below will take part in this battle.")
                    : L("Planning uses the largest active fleet by tonnage. Ships and command are drawn at battle start. Other battles that day may limit availability."), "muted");
                var lists = ForecastPair(content);
                foreach (int id in sides)
                {
                    var cell = ForecastSide(lists, id, false);
                    if (!forces.ContainsKey(id)) { Text(cell, L("6 unescorted transports")); continue; }
                    foreach (var group in forces[id].GroupBy(h => h.Division))
                    {
                        var div = world.Divisions.Find(d => d.Id == group.Key);
                        var fleet = world.Fleets.Find(f => f.Id == div.Fleet);
                        Text(cell, $"{world.Ports[div.Port].DisplayName} · {fleet.DisplayName} · {div.DisplayName}", "battle-strength");
                        foreach (var ship in group)
                        {
                            var line = Button(cell, "", () => ShipDetail(ship));
                            line.AddToClassList("forecast-ship");
                            Text(line, ShipClass.GetAcronymFor(world.Spec(ship).type), "battle-type");
                            Text(line, ship.Name, "battle-ship-info");
                            Text(line, F($"{world.Tons(ship):N0} t"), "battle-tons");
                        }
                    }
                }
            }
        }

        void LandForecast(ChartPort port, Landing landing)
        {
            var battle = world.AssessLanding(landing);
            if (battle == null) { CloseForecast(); return; }
            forecastProgress.text = F($"Day {landing.Days} · Sea control needs 75% at both ports");
            var scroll = forecastScroll;
            scroll.Clear();
            Text(scroll, L("Frontline and reserve firepower (ours : theirs)") + " · " + StrengthRatio(battle), "section-title");
            Text(scroll, F($"Attacker sea control · best departure {battle.DepartureControl:P1} · {port.DisplayName} {battle.TargetControl:P1}"));
            if (!battle.Supplied)
                Text(scroll, L("Landing paused · attacker firepower reduced by 90%"), "notice");
            if (world.LandingFireFactor(landing) < 1)
                Text(scroll, F($"Transport losses · landing firepower −{1-world.LandingFireFactor(landing):P0}"), "notice");
            var lists = ForecastPair(scroll);
            foreach (var side in new[] { battle.Attack, battle.Defense }.OrderByDescending(s => s.Country == world.Player))
            {
                var cell = ForecastSide(lists, side.Country);
                string role = side == battle.Attack ? L("Attacker") : L("Defender");
                int front = side.Troops.Count(t => t.unit.Position == LandPosition.Frontline);
                Text(cell, F($"{role} · Frontline {front}/{side.Width}"), "battle-strength");
                OfficerLink(cell, side.Commander, L("Command"));
                foreach (var position in new[] { LandPosition.Frontline, LandPosition.Reserve, LandPosition.Landing, LandPosition.Withdrawn })
                {
                    var troops = side.Troops.Where(t => t.unit.Position == position).ToList();
                    if (troops.Count == 0) continue;
                    Text(cell, F($"{(position == LandPosition.Reserve ? L("Battle reserve") : L(position.ToString()))} · {troops.Count}"), "section-title");
                    foreach (var t in troops)
                    {
                        var r = t.unit;
                        string label = r.DisplayName;
                        if (position == LandPosition.Landing) label += F($" · {r.LandingDays} days left");
                        var row = Row(cell);
                        RegimentBars(row, r);
                        Text(row, label, "option-name");
                        Text(cell, F($"{r.Men:N0} men · {r.Organization:0.#}% organization"), "muted");
                        double fire = t.fire * (side == battle.Attack && !battle.Supplied ? .1 : 1);
                        Text(cell, F($"{t.colonel?.Name ?? L("Vacant")} · Firepower {fire:0.##}"), "muted");
                    }
                }
            }
            if (landing.Attacker == world.Player || port.Owner == world.Player)
                Button(scroll, L("Withdraw from battle"), () =>
                {
                    void Withdraw() => world.Retreat(landing, world.Player);
                    int refuge = world.Nearest(port.Id, world.Player);
                    if (refuge < 0) { Change(Withdraw); return; }
                    int count = world.Regiments.Count(r => r.Country == world.Player && r.Port == port.Id && r.RecruitDaysLeft == 0);
                    ConfirmConvoy(port.Id, world.Ports[refuge], count, Withdraw, retreat: true);
                    if (modal == null) Refresh();
                });
        }
    }
}
