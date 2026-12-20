using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Campaign3
{
    internal enum Overture { Alliance, Passage, Protection, CallToArms }

    [Serializable]
    internal sealed class RelationChange
    {
        public int Day, Delta;
        public string Reason;
    }

    [Serializable]
    internal sealed class DiplomaticLink
    {
        public int From, To, Opinion, LeaveBy = -1, LastAid = -10000, LastProposal = -10000;
        public bool Allied, GrantsPassage;
        public List<RelationChange> History = new();
    }

    [Serializable]
    internal sealed class DiplomaticRequest
    {
        public Overture Kind;
        public int From, To, WarId;
    }

    internal sealed partial class NationalState
    {
        public const int DefaultAggression = 0;
        public int Aggression = DefaultAggression;
        public List<DiplomaticLink> Relations = new();
        public List<DiplomaticRequest> Requests = new();

        internal DiplomaticLink Link(int from, int to) => Relations.Find(d => d.From == from && d.To == to);
        DiplomaticLink WriteLink(int from, int to)
        {
            var d = Link(from, to);
            if (d == null) Relations.Add(d = new DiplomaticLink { From = from, To = to });
            return d;
        }
        internal int Opinion(int from, int to) => Link(from, to)?.Opinion ?? 0;
        void ChangeOpinion(int from, int to, int delta, string reason)
        {
            var d = WriteLink(from, to);
            int next = Math.Clamp(d.Opinion + delta, -100, 100);
            if (next == d.Opinion) return;
            d.History.Add(new RelationChange { Day = Day, Delta = next - d.Opinion, Reason = reason });
            if (d.History.Count > 6) d.History.RemoveAt(0);
            d.Opinion = next;
        }
        internal bool Allied(int a, int b) => Link(a,b)?.Allied == true;
        internal bool SubjectPair(int a, int b) => Nations[a].Overlord == b || Nations[b].Overlord == a;
        bool SameRealm(int a, int b) => SubjectPair(a,b) || (Nations[a].Overlord >= 0 && Nations[a].Overlord == Nations[b].Overlord);

        internal bool MayStation(int guest, int host) => guest == host || (!War(guest,host)
            && (Nations[guest].Overlord == host || Nations[host].Overlord == guest || Link(host,guest)?.GrantsPassage == true));
        internal bool MayLaunch(int attacker, int host, int target) => War(attacker,target) && MayStation(attacker,host);
        internal double AidCost(int from) => Math.Max(100, Math.Round(PortRevenue(Nations[from], Date).Income * .15));
        internal bool CanAid(int from, int to) => !War(from,to) && Nations[from].Cash >= AidCost(from)
            && Day - (Link(from,to)?.LastAid ?? -10000) >= 30;
        internal bool GiveAid(int from, int to)
        {
            if (from == to || !Alive(from) || !Alive(to) || !CanAid(from,to)) return false;
            double funds = AidCost(from);
            Nations[from].Cash -= funds;
            Nations[to].Cash += funds;
            WriteLink(from,to).LastAid = Day;
            ChangeOpinion(to,from,12,"Financial aid");
            Log(F($"{Nations[from].DisplayName} sent {funds:N0} in aid to {Nations[to].DisplayName}."));
            return true;
        }

        void DiplomaticNews(int a, int b, string message)
        {
            if (a == Player || b == Player) Notify("Foreign affairs", message);
            else Log(message);
        }

        internal void SetPassage(int host, int guest, bool grant)
        {
            if (host == guest || War(host,guest) || SubjectPair(host,guest) || !Alive(host) || !Alive(guest)) return;
            var d = WriteLink(host,guest);
            if (d.GrantsPassage == grant) return;
            d.GrantsPassage = grant;
            d.LeaveBy = grant ? -1 : Day + 30;
            ChangeOpinion(guest,host,grant ? 5 : -8,grant ? "Military access granted" : "Military access revoked");
            DiplomaticNews(host,guest, grant ? F($"{Nations[host].DisplayName} granted port access to {Nations[guest].DisplayName}.")
                : F($"{Nations[guest].DisplayName} must leave the ports of {Nations[host].DisplayName} by {Epoch.AddDays(d.LeaveBy):yyyy-MM-dd}."));
        }

        void Alliance(int a, int b, bool form)
        {
            WriteLink(a,b).Allied = WriteLink(b,a).Allied = form;
            DiplomaticNews(a,b,form ? F($"{Nations[a].DisplayName} and {Nations[b].DisplayName} formed a defensive alliance.")
                : F($"The alliance between {Nations[a].DisplayName} and {Nations[b].DisplayName} ended."));
        }
        internal void BreakAlliance(int from, int to)
        {
            if (!Allied(from,to)) return;
            Alliance(from,to,false);
            ChangeOpinion(to,from,-20,"Alliance dissolved");
        }

        internal bool CanProtect(int ruler, int subject) => ruler != subject && Nations[ruler].Overlord < 0
            && Nations[subject].Overlord < 0 && !Nations.Any(n => n.Overlord == subject);
        void Protect(int ruler, int subject, bool forced)
        {
            foreach (var n in Nations.Where(n => Allied(subject,n.Id)).ToArray()) Alliance(subject,n.Id,false);
            Nations[subject].Overlord = ruler;
            ChangeOpinion(subject,ruler,forced ? -40 : 20,forced ? "Forced vassalage" : "Accepted protection");
            foreach (var w in Conflicts.Where(w => w.Member(subject) && !w.OnA(subject)).ToArray())
                if (CanJoin(w,subject,ruler)) JoinConflict(w,subject,ruler);
            DiplomaticNews(ruler,subject,F($"{Nations[subject].DisplayName} became a vassal of {Nations[ruler].DisplayName}."));
        }
        internal void ReleaseSubject(int ruler, int subject)
        {
            if (Nations[subject].Overlord != ruler) return;
            Nations[subject].Overlord = -1;
            foreach (var d in new[] { WriteLink(ruler,subject), WriteLink(subject,ruler) })
                if (!d.GrantsPassage) d.LeaveBy = Day + 30;
            ChangeOpinion(subject,ruler,20,"Independence restored");
            DiplomaticNews(ruler,subject,F($"{Nations[subject].DisplayName} regained independence."));
        }

        bool CompatibleEnemy(int a, int b) => !War(a,b) && !Allied(a,b) && !SameRealm(a,b)
            && !Conflicts.Any(w => w.Member(a) && w.Member(b)) && Date >= TruceEnd(a,b);

        internal bool CanJoin(CampaignWar w, int sponsor, int guest) =>
            w != null && w.Member(sponsor) && Alive(guest) && !w.Member(guest)
            && w.Side(w.OnA(sponsor)).All(partner => !War(guest,partner))
            && w.Side(!w.OnA(sponsor)).All(enemy => CompatibleEnemy(guest,enemy));

        internal bool Eligible(DiplomaticRequest r)
        {
            if (r.From == r.To || !Alive(r.From) || !Alive(r.To) || War(r.From,r.To)) return false;
            switch (r.Kind)
            {
                case Overture.Alliance: return !Allied(r.From,r.To) && Nations[r.From].Overlord < 0 && Nations[r.To].Overlord < 0;
                case Overture.Passage: return !MayStation(r.From,r.To);
                case Overture.Protection: return CanProtect(r.To,r.From);
                default:
                    var w = Conflicts.Find(x => x.Id == r.WarId);
                    return w != null && (r.From == w.A || r.From == w.B)
                        && (Allied(r.From,r.To) || SubjectPair(r.From,r.To)) && !w.Called.Contains(r.To)
                        && CanJoin(w,r.From,r.To);
            }
        }

        internal bool Accepts(DiplomaticRequest r)
        {
            int goodwill = Opinion(r.To,r.From);
            bool common = Nations[r.To].Wars.Intersect(Nations[r.From].Wars).Any();
            return r.Kind switch
            {
                Overture.Alliance => goodwill + (common ? 40 : 0) >= 30,
                Overture.Passage => goodwill + (common ? 25 : 0) + (Allied(r.From,r.To) ? 30 : 0) >= 10,
                Overture.Protection => goodwill >= 0 && Ports.Count(p => p.Sovereign == r.To) >= Ports.Count(p => p.Sovereign == r.From),
                _ => Nations[r.To].Overlord == r.From || (Conflicts.Find(w => w.Id == r.WarId)?.B == r.From
                    ? goodwill >= -20 : goodwill >= 35)
            };
        }
        internal bool Propose(DiplomaticRequest r)
        {
            if (!Eligible(r) || Requests.Any(x => x.Kind == r.Kind && x.From == r.From && x.To == r.To && x.WarId == r.WarId)) return false;
            WriteLink(r.From,r.To).LastProposal = Day;
            if (r.To == Player) Requests.Add(r);
            else AnswerRequest(r,Accepts(r));
            return true;
        }
        internal void AnswerRequest(DiplomaticRequest r, bool accept)
        {
            Requests.Remove(r);
            if (!Eligible(r)) return;
            var w = Conflicts.Find(x => x.Id == r.WarId);
            if (r.Kind == Overture.CallToArms) w.Called.Add(r.To);
            if (!accept)
            {
                if (r.Kind == Overture.CallToArms && w.B == r.From && Allied(r.From,r.To))
                {
                    Alliance(r.From,r.To,false);
                    ChangeOpinion(r.From,r.To,-40,"Defensive call refused");
                }
                if (r.From == Player) Notify("Foreign affairs", F($"{Nations[r.To].DisplayName} declined the proposal."));
                return;
            }
            switch (r.Kind)
            {
                case Overture.Alliance:
                    Alliance(r.From,r.To,true);
                    ChangeOpinion(r.To,r.From,10,"Defensive alliance");
                    ChangeOpinion(r.From,r.To,10,"Defensive alliance");
                    break;
                case Overture.Passage: SetPassage(r.To,r.From,true); break;
                case Overture.Protection: Protect(r.To,r.From,false); break;
                case Overture.CallToArms: JoinConflict(w,r.From,r.To); break;
            }
        }

        void JoinConflict(CampaignWar w, int sponsor, int guest)
        {
            var enemies = w.Side(!w.OnA(sponsor)).ToArray();
            (w.OnA(sponsor) ? w.AttackingPartners : w.DefendingPartners).Add(guest);
            SnapshotFrontier(w,guest);
            foreach (int enemy in enemies) StartHostilities(guest,enemy);
            ChangeOpinion(sponsor,guest,20,"Answered call to arms");
            var message = F($"{Nations[guest].DisplayName} entered the war on the side of {Nations[sponsor].DisplayName}.");
            if (w.Member(Player)) Notify("Foreign affairs",message); else Log(message);
        }

        void CallPartners(CampaignWar w)
        {
            void ExplainTruce(int guest)
            {
                if (w.Member(guest)) return;
                var end = w.Side(true).Select(enemy => TruceEnd(enemy,guest)).Max();
                if (end > Date) DiplomaticNews(w.B,guest,
                    F($"{Nations[guest].DisplayName} is exempt from the defensive call under a truce until {end:yyyy-MM-dd}."));
            }
            int ruler = Nations[w.B].Overlord;
            if (ruler >= 0)
            {
                if (CanJoin(w,w.B,ruler)) JoinConflict(w,w.B,ruler);
                else ExplainTruce(ruler);
            }
            foreach (var n in Nations.Where(n => n.Id != ruler && (Allied(w.B,n.Id) || n.Overlord == w.B)).ToArray())
                if (!Propose(new DiplomaticRequest { Kind = Overture.CallToArms, From = w.B, To = n.Id, WarId = w.Id }))
                    ExplainTruce(n.Id);
            if (w.A != Player)
                foreach (var n in Nations.Where(n => Allied(w.A,n.Id) || n.Overlord == w.A).ToArray())
                    Propose(new DiplomaticRequest { Kind = Overture.CallToArms, From = w.A, To = n.Id, WarId = w.Id });
        }

        internal bool RollAggression() => Aggression > 0 && (Aggression >= 100 || Roll() * 100 < Aggression);

        void MonthlyDiplomacy()
        {
            foreach (var n in Nations.Where(n => n.Id != Player && Alive(n.Id)))
            {
                if (Roll() >= .25) continue;
                var neighbors = Ports.Where(p => p.Owner == n.Id).SelectMany(p => p.Neighbors).Select(p => p.Owner)
                    .Distinct().Where(other => other != n.Id && !War(n.Id,other) && !SameRealm(n.Id,other)
                        && Day - (Link(n.Id,other)?.LastProposal ?? -10000) >= 180).ToArray();
                if (neighbors.Length == 0) continue;
                int other = neighbors.OrderByDescending(id => Opinion(n.Id,id) + Roll() * 25).First();
                var r = new DiplomaticRequest { From = n.Id, To = other };
                bool small = Ports.Count(p => p.Sovereign == n.Id) * 3 <= Ports.Count(p => p.Sovereign == other);
                var choices = small && n.Wars.Count > 0 && Opinion(n.Id,other) >= 25
                    ? new[] { Overture.Protection, Overture.Alliance, Overture.Passage }
                    : new[] { Overture.Alliance, Overture.Passage };
                bool offered = false;
                foreach (var kind in choices)
                {
                    r.Kind = kind;
                    if (!Eligible(r) || !Accepts(r)) continue;
                    offered = Propose(r);
                    if (offered) break;
                }
                if (!offered && Opinion(other,n.Id) < 40 && n.Cash > 3 * AidCost(n.Id))
                    GiveAid(n.Id,other);
            }
        }
    }
}
