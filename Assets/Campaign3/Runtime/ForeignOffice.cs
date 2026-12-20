using static Campaign3.CampaignText;
using System;
using System.Linq;
using UnityEngine.UIElements;

namespace Campaign3
{
    public sealed partial class NationalCampaign
    {
        SliderInt AggressionControl(VisualElement host, int value, Action<int> change = null)
        {
            Text(host,L("AI aggression"),"section-title");
            var slider = new SliderInt(0,100) { name = "aiAggression", value = value, showInputField = true };
            host.Add(slider);
            slider.RegisterValueChangedCallback(e => change?.Invoke(e.newValue));
            return slider;
        }

        string RequestName(Overture kind) => L(kind switch
        {
            Overture.Alliance => "Propose a defensive alliance",
            Overture.Passage => "Request military access",
            Overture.Protection => "Become their vassal",
            _ => "Call to arms"
        });

        void ForeignOffice(ChartNation other)
        {
            int us = world.Player, them = other.Id;
            var panel = OpenDialog(other.DisplayName + " · " + L("Foreign affairs"));
            var list = new ScrollView();
            list.AddToClassList("option-list"); panel.Add(list);
            void Action(string title, Action action, bool enabled = true)
            {
                Button(list,title,() => { action(); CloseDialog(); Refresh(); if (modal == null) ForeignOffice(other); }).SetEnabled(enabled);
            }
            void Relation(int from, int to)
            {
                Text(list,F($"{world.Nations[from].DisplayName} → {world.Nations[to].DisplayName}: {world.Opinion(from,to):+0;-0;0}"),"section-title");
                var d = world.Link(from,to);
                if (d == null) return;
                foreach (var e in d.History.AsEnumerable().Reverse().Take(3))
                    Text(list,F($"{world.Date.AddDays(e.Day - world.Day):yyyy-MM-dd} · {L(e.Reason)} {e.Delta:+0;-0;0}"),"muted");
            }
            Relation(them,us);
            Relation(us,them);
            if (world.Allied(us,them)) Text(list,L("Defensive alliance"),"section-title");
            foreach (var n in new[] { Nation,other })
                if (n.Overlord >= 0) Text(list,F($"{n.DisplayName} is a vassal of {world.Nations[n.Overlord].DisplayName}."));
            foreach (var (guest,host) in new[] { (us,them),(them,us) })
            {
                if (world.MayStation(guest,host))
                    Text(list,F($"{world.Nations[guest].DisplayName} may station forces in the ports of {world.Nations[host].DisplayName}."));
                else if (world.Link(host,guest) is DiplomaticLink d && d.LeaveBy > world.Day)
                    Text(list,F($"{world.Nations[guest].DisplayName} must leave the ports of {world.Nations[host].DisplayName} by {world.Date.AddDays(d.LeaveBy-world.Day):yyyy-MM-dd}."));
            }
            if (!world.War(us,them))
            {
                Action(F($"Send financial aid · {world.AidCost(us):N0}"),() => world.GiveAid(us,them),world.CanAid(us,them));
                int available = (world.Link(us,them)?.LastAid ?? -10000) + 30;
                if (available > world.Day)
                    Text(list,F($"Next aid shipment available on {world.Date.AddDays(available-world.Day):yyyy-MM-dd}."),"muted");
                void Proposal(Overture kind, CampaignWar war = null)
                {
                    var request = new DiplomaticRequest { Kind = kind, From = us, To = them, WarId = war?.Id ?? 0 };
                    if (!world.Eligible(request)) return;
                    string title = RequestName(kind);
                    if (war != null) title += " · " + world.Nations[war.Opponent(us)].DisplayName;
                    title += " · " + (world.Accepts(request) ? L("They will accept.") : L("They will refuse."));
                    Action(title,() => world.Propose(request));
                }
                Proposal(Overture.Alliance);
                if (world.Allied(us,them)) Action(L("Dissolve alliance"),() => world.BreakAlliance(us,them));
                Proposal(Overture.Passage);
                if (!world.SubjectPair(us,them))
                {
                    bool grant = !world.MayStation(them,us);
                    Action(grant ? L("Grant military access") : L("Revoke military access"),() => world.SetPassage(us,them,grant));
                }
                Proposal(Overture.Protection);
                if (other.Overlord == us) Action(L("Release vassal"),() => world.ReleaseSubject(us,them));
                foreach (var w in world.Conflicts.Where(w => w.A == us || w.B == us)) Proposal(Overture.CallToArms,w);
            }
        }

        void IncomingRequest(DiplomaticRequest r)
        {
            var panel = OpenDialog(world.Nations[r.From].DisplayName + " · " + L("Foreign affairs"),dismissible:false);
            modal.userData = r;
            var w = world.Conflicts.Find(w => w.Id == r.WarId);
            var name = world.Nations[r.From].DisplayName;
            string message = r.Kind switch
            {
                Overture.Alliance => F($"{name} proposes a defensive alliance."),
                Overture.Passage => F($"{name} requests permission to station forces in your ports."),
                Overture.Protection => F($"{name} offers to become your vassal."),
                _ => F($"{name} asks you to join its war against {world.Nations[w.Opponent(r.From)].DisplayName}.")
            };
            Text(panel,message,"section-title");
            if (r.Kind == Overture.CallToArms && w.B == r.From && world.Allied(r.From,r.To))
                Text(panel,L("Refusing a defensive call ends the alliance."),"notice");
            void Decide(bool yes) { world.AnswerRequest(r,yes); CloseDialog(); Refresh(); }
            var row = Row(panel);
            Button(row,L("Accept"),() => Decide(true));
            Button(row,L("Reject"),() => Decide(false));
        }

        void ShowLimits(VisualElement parent, int country)
        {
            foreach (var t in world.ArmsTreaties(country))
            {
                var until = NationalState.ArmsLimitExpiry(t.Signed);
                var due = world.Date.AddDays(t.Signed+90-world.Day);
                Text(parent,F($"Disarmament · Compliance by {due:yyyy-MM-dd} · Expires {until:yyyy-MM-dd}"),"section-title");
                if (t.NavyKeep > 0) Text(parent,F($"Fleet tonnage: {world.ActiveTons(country):N0} / {t.NavyLimit:N0} t"));
                if (t.ArmyKeep > 0) Text(parent,F($"Standing regiments: {world.StandingRegiments(country)} / {t.ArmyLimit}"));
            }
        }

        void ArmamentRegister()
        {
            var panel = OpenDialog(L("Review disarmament"));
            var list = new ScrollView(); list.AddToClassList("option-list"); panel.Add(list);
            void Fill()
            {
                list.Clear();
                ShowLimits(list,world.Player);
                var limits = world.ArmsTreaties(world.Player).ToList();
                foreach (var h in world.Hulls.Where(h => limits.Any(t => t.NavyKeep > 0) && h.Country == world.Player && h.BuildDaysLeft <= 0).OrderBy(h => h.Name))
                    Button(list,F($"Retire {h.Name} · {world.Tons(h):N0} t"),() =>
                    {
                        if (world.ReleaseShip(h)) { Fill(); Refresh(); }
                    }).SetEnabled(h.Port >= 0 && world.Ports[h.Port].Owner == world.Player);
                foreach (var r in world.Regiments.Where(r => limits.Any(t => t.ArmyKeep > 0) && r.Country == world.Player && r.RecruitDaysLeft <= 0))
                    Button(list,F($"Disband {r.DisplayName}"),() =>
                    {
                        if (world.ReleaseRegiment(r)) { Fill(); Refresh(); }
                    }).SetEnabled(r.Port >= 0 && world.Ports[r.Port].Owner == world.Player && world.CanReorganize(r));
            }
            Fill();
        }
    }
}
