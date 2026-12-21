using static Campaign3.CampaignText;
using System;
using System.Linq;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        string WarBalance(CampaignWar war)
        {
            var (sea, land) = world.WarPoints(war, world.Player);
            return F($"War points {sea + land:+0.#;-0.#;0} · Naval {sea:+0.#;-0.#;0} · Occupation {land:+0.#;-0.#;0}");
        }

        void ShowWar(CampaignWar war)
        {
            CloseForecast();
            var panel = OpenDialog(L("War") + " · " + world.Nations[war.A].DisplayName
                + " " + L("vs") + " " + world.Nations[war.B].DisplayName);
            panel.AddToClassList("war-dialog");
            Text(panel, WarBalance(war), "section-title").name = "warBalance";
            int elapsed = world.Day - war.Started;
            Text(panel, F($"Started {world.Date.AddDays(-elapsed):yyyy-MM-dd} · Day {elapsed + 1}"), "muted");
            var scroll = new ScrollView();
            scroll.AddToClassList("option-list");
            panel.Add(scroll);
            var pair = ForecastPair(scroll);
            bool ours = war.OnA(world.Player);
            foreach (bool attacking in new[] { ours, !ours })
            {
                int leader = attacking ? war.A : war.B;
                var side = ForecastSide(pair, attacking == ours ? world.Player : leader, false);
                Text(side, (attacking ? L("Attacker") : L("Defender")) + " · "
                    + (attacking == ours ? L("Our side") : L("Opposing side")), "battle-strength");
                foreach (int id in war.Side(attacking))
                {
                    var nation = world.Nations[id];
                    var entry = Button(side, "", () => { CloseDialog(); ShowCountry(nation); });
                    entry.AddToClassList("country-link");
                    entry.Add(Flag(nation));
                    var info = new VisualElement();
                    entry.Add(info);
                    Text(info, nation.DisplayName, "option-name");
                    if (id == leader) Text(info, L("War leader"), "muted");
                    var ships = world.Hulls.Where(h => h.Country == id && h.BuildDaysLeft <= 0).ToList();
                    int troops = world.Regiments.Count(r => r.Country == id && r.RecruitDaysLeft <= 0);
                    Text(info, F($"{ships.Count} ships · {ships.Sum(world.Tons):N0} t")
                        + $" · {troops} " + L("regiments"), "muted");
                }
                var ports = world.CessionOptions(war, leader).ToList();
                Text(side, L("Occupied ports") + " · " + ports.Count, "section-title");
                foreach (var port in ports)
                    Button(side, port.DisplayName, () => { CloseDialog(); SelectPort(port, true); });
            }
            PeaceAction(panel, war);
        }

        void PeaceAction(VisualElement parent, CampaignWar war)
        {
            if (war.A == world.Player || war.B == world.Player)
                Button(parent, L("Negotiate peace"), () => PeaceDialog(war)).name = "negotiatePeace";
            else
                Text(parent, F($"Peace negotiations are led by {world.Nations[war.OnA(world.Player) ? war.A : war.B].DisplayName}."), "muted");
        }

        void TreatyActions(VisualElement parent, ChartNation other)
        {
            string status = F($"Their opinion {world.Opinion(other.Id,world.Player):+0;-0;0}");
            if (world.Allied(world.Player,other.Id)) status += " · " + L("Defensive alliance");
            if (other.Overlord >= 0) status += " · " + F($"Vassal of {world.Nations[other.Overlord].DisplayName}");
            if (world.MayStation(world.Player,other.Id)) status += " · " + L("Military access");
            Text(parent,status,"muted");
            Button(parent,L("Foreign affairs"),() => ForeignOffice(other));
            var war = world.Conflict(world.Player, other.Id);
            if (war != null)
            {
                Text(parent, WarBalance(war));
                Text(parent,string.Join(" + ",war.Side(true).Select(n => world.Nations[n].DisplayName)) + " / " +
                    string.Join(" + ",war.Side(false).Select(n => world.Nations[n].DisplayName)), "muted");
                PeaceAction(parent, war);
            }
            else if (world.Alive(other.Id))
            {
                var end = world.TruceEnd(world.Player, other.Id);
                if (world.Date < end) Text(parent, F($"Truce until {end:yyyy-MM-dd}"), "notice");
                var declare = Button(parent, L("Declare war"), () => Change(() => world.DeclareWar(world.Player, other.Id)));
                declare.name = "declareWar";
                declare.SetEnabled(world.CanDeclare(world.Player, other.Id));
            }
            foreach (var t in world.Treaties.Where(t => t.Between(world.Player, other.Id) && t.Percent > 0))
            {
                var last = world.FirstPayment(t).AddMonths(t.Months - 1);
                if (last > world.Date)
                    Text(parent, F($"{world.Nations[t.Payer].DisplayName} pays {t.Percent}% of port revenue through {last:yyyy-MM-dd}."), "muted");
            }
        }

        void PeaceDialog(CampaignWar war, PeaceTerms incoming = null)
        {
            int enemy = war.Opponent(world.Player);
            var panel = OpenDialog(L("Peace negotiations") + " · " + world.Nations[enemy].DisplayName,
                dismissible: incoming == null);
            panel.AddToClassList("peace-dialog");
            var terms = incoming ?? new PeaceTerms { Proposer = world.Player, Beneficiary = world.Player };
            modal.userData = terms;

            // Leave the draft and campaign selection intact while inspecting ports.
            ChartPort preview = null;
            void Locate(ChartPort port)
            {
                bool docked = preview != null;
                preview = port;
                if (docked) atlas.Focus(port, panel.layout.xMax);
                else root.AddToClassList("peace-map");
            }
            panel.RegisterCallback<GeometryChangedEvent>(e =>
            {
                if (preview != null) atlas.Focus(preview, e.newRect.xMax);
            });
            modal.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                if (preview == null) return;
                root.RemoveFromClassList("peace-map");
                atlas.Select(selected);
            });

            var scroll = new ScrollView();
            scroll.AddToClassList("option-list");
            panel.Add(scroll);
            var actions = Row(panel);
            void Finish()
            {
                if (incoming != null) world.PeaceOffers.Remove(incoming);
                CloseDialog();
                Refresh();
            }
            void Render()
            {
                float position = scroll.verticalScroller.value;
                scroll.Clear();
                actions.Clear();
                Text(scroll, WarBalance(war), "section-title").name = "peaceBalance";
                Text(scroll, F($"Truce until {NationalState.TruceExpiry(world.Day):yyyy-MM-dd}"), "muted");
                if (incoming == null)
                {
                    var side = world.Nations[terms.Beneficiary];
                    var debtor = world.Nations[war.Opponent(side.Id)];
                    Text(scroll, F($"Demands by {side.DisplayName} on {debtor.DisplayName}"), "section-title");
                    Button(scroll, terms.Beneficiary == world.Player ? L("Offer concessions instead") : L("Make demands instead"), () =>
                    {
                        terms.Beneficiary = debtor.Id;
                        terms.Ports.Clear();
                        terms.Percent = terms.Months = terms.ArmyKeep = terms.NavyKeep = 0;
                        terms.Vassalize = false;
                        Render();
                    });
                    Text(scroll, L("Cede occupied ports"), "section-title");
                    var ports = world.CessionOptions(war, side.Id).ToList();
                    if (ports.Count == 0) Text(scroll, L("No eligible occupied ports."), "muted");
                    foreach (var p in ports)
                    {
                        var row = Row(scroll);
                        row.AddToClassList("peace-port-row");
                        var toggle = new Toggle(F($"{p.DisplayName} · {world.PortPrice(war, p)} points"));
                        toggle.SetValueWithoutNotify(terms.Ports.Contains(p.Id));
                        row.Add(toggle);
                        LocateButton(row, $"locatePort-{p.Id}", () => Locate(p));
                        toggle.RegisterValueChangedCallback(e =>
                        {
                            if (e.newValue) terms.Ports.Add(p.Id);
                            else terms.Ports.Remove(p.Id);
                            Render();
                        });
                    }
                    Text(scroll, L("Monthly war reparations"), "section-title");
                    bool payerSurvives = world.Ports.Any(p => p.Sovereign == debtor.Id && !terms.Ports.Contains(p.Id));
                    if (!payerSurvives)
                    {
                        terms.Percent = terms.Months = terms.ArmyKeep = terms.NavyKeep = 0;
                        terms.Vassalize = false;
                    }
                    var rates = Row(scroll);
                    foreach (int rate in new[] { 0, 10, 20 })
                    {
                        var choice = Button(rates, rate + "%", () =>
                        {
                            terms.Percent = rate;
                            terms.Months = rate == 0 ? 0 : terms.Months == 0 ? 24 : terms.Months;
                            Render();
                        });
                        choice.EnableInClassList("command-selected", terms.Percent == rate);
                        choice.SetEnabled(payerSurvives);
                    }
                    if (terms.Percent != 0)
                    {
                        var lengths = Row(scroll);
                        foreach (int months in new[] { 24, 36 })
                        {
                            var choice = Button(lengths, F($"{months} months"), () => { terms.Months = months; Render(); });
                            choice.EnableInClassList("command-selected", terms.Months == months);
                        }
                    }
                    void Limit(string label, int selected, bool allowed, Action<int> set)
                    {
                        Text(scroll,label,"section-title");
                        var choices = Row(scroll);
                        foreach (int keep in new[] { 0,75,50 })
                        {
                            var item = Button(choices,keep == 0 ? L("None") : F($"Retain {keep}%"),() => { set(keep); Render(); });
                            item.EnableInClassList("command-selected",keep == selected);
                            item.SetEnabled(allowed);
                        }
                    }
                    Limit(L("Naval disarmament"),terms.NavyKeep,payerSurvives && world.ActiveTons(debtor.Id)>0,v => terms.NavyKeep=v);
                    Limit(L("Army disarmament"),terms.ArmyKeep,payerSurvives && world.StandingRegiments(debtor.Id)>0,v => terms.ArmyKeep=v);
                    var subject = new Toggle(L("Force vassalage · 80 points"));
                    scroll.Add(subject);
                    subject.SetValueWithoutNotify(terms.Vassalize);
                    subject.SetEnabled(payerSurvives && world.CanSubjugate(war,side.Id));
                    subject.RegisterValueChangedCallback(e => { terms.Vassalize = e.newValue; Render(); });
                    if (!subject.enabledSelf) Text(scroll,L("Requires an independent ruler and subject, and occupation of the original wartime capital or a majority of the subject’s ports."),"muted");
                }
                else Text(scroll, L("Incoming peace offer"), "section-title");

                Text(scroll, world.DescribeTerms(war, terms));
                if (terms.Percent > 0)
                    Text(scroll, F($"Estimated monthly payment · {world.EstimatedPayment(terms, war):N0}"), "muted");
                Text(scroll, F($"Total terms cost · {world.Price(war, terms)} points"), "section-title");
                Text(scroll, L("All other ports occupied by either signatory from the other return to their sovereign."), "muted");
                if (incoming == null)
                {
                    var f = world.PeaceFactors(war, enemy);
                    bool accepts = world.WillAccept(war, terms, enemy);
                    Text(scroll, F($"Willingness to concede · War points {f.score:+0.#;-0.#;0} · War duration {f.duration:+0.#;-0.#;0} · Fleet balance {f.fleet:+0.#;-0.#;0} · Treasury {f.finances:+0.#;-0.#;0} · Manpower {f.reserves:+0.#;-0.#;0}"), "muted");
                    Button(actions, L("Send peace offer"), () =>
                    {
                        if (world.WillAccept(war, terms, enemy) && world.SignPeace(war, terms)) Finish();
                    }).SetEnabled(accepts && world.Lesson == null);
                    Text(actions, accepts ? L("They will accept.") : L("They will refuse."), "notice");
                }
                else
                {
                    Button(actions, L("Accept"), () => { if (world.SignPeace(war, terms)) Finish(); });
                    Button(actions, L("Reject"), Finish);
                }
                scroll.schedule.Execute(() => scroll.verticalScroller.value = position);
            }
            Render();
        }
    }
}
