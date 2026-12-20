using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Campaign3
{
    [Serializable]
    internal sealed class WarFrontier
    {
        public int Port, Sovereign;
        public double Value;
        public bool Capital;
    }

    [Serializable]
    internal sealed class CampaignWar
    {
        public int Id, A, B, Started, LastOffer;
        public List<int> AttackingPartners = new(), DefendingPartners = new(), Called = new();
        public bool OnA(int n) => n == A || AttackingPartners.Contains(n);
        public bool Member(int n) => OnA(n) || n == B || DefendingPartners.Contains(n);
        public IEnumerable<int> Side(bool attacking) => attacking ? AttackingPartners.Prepend(A) : DefendingPartners.Prepend(B);
        public double NavalPoints;
        public List<WarFrontier> Frontier = new();
        public bool Between(int a, int b) => Member(a) && Member(b) && OnA(a) != OnA(b);
        public int Opponent(int country) => OnA(country) ? B : A;
    }

    [Serializable]
    internal sealed class PeaceTerms
    {
        public int Proposer, Beneficiary, Percent, Months, NavyKeep, ArmyKeep;
        public bool Vassalize;
        public List<int> Ports = new();
    }

    [Serializable]
    internal sealed class PeaceTreaty
    {
        public int A, B, Signed, Payer, Percent, Months, NavyKeep, ArmyKeep, NavyLimit, ArmyLimit;
        public List<int> Ceded = new();
        public bool Between(int a, int b) => (A == a && B == b) || (A == b && B == a);
    }

    internal sealed partial class NationalState
    {
        public List<CampaignWar> Conflicts = new();
        public List<PeaceTreaty> Treaties = new();
        public List<PeaceTerms> PeaceOffers = new();
        public int CouncilPeaceTarget = -1;

        internal CampaignWar Conflict(int a, int b) => Conflicts.Find(w => w.Between(a, b));
        internal static DateTime TruceExpiry(int signedDay) => Epoch.AddDays(signedDay).AddYears(2);
        internal DateTime TruceEnd(int a, int b) =>
            Treaties.Where(t => t.Between(a, b)).Select(t => TruceExpiry(t.Signed)).DefaultIfEmpty(Epoch).Max();
        internal bool CanDeclare(int a, int b) =>
            a != b && Alive(a) && Alive(b) && Nations[a].Overlord < 0 && CompatibleEnemy(a,b);

        CampaignWar RecordWar(int a, int b)
        {
            var w = new CampaignWar { Id = ++Serial, A = a, B = b, Started = Day, LastOffer = Day };
            SnapshotFrontier(w,a);
            SnapshotFrontier(w,b);
            Conflicts.Add(w);
            return w;
        }

        void SnapshotFrontier(CampaignWar w, int country)
        {
            foreach (var p in Ports.Where(p => p.Sovereign == country))
                w.Frontier.Add(new WarFrontier {
                    Port = p.Id, Sovereign = p.Sovereign, Capital = Nations[country].Capital == p.Id,
                    Value = Math.Max(1, p.FundIncome + p.ManpowerIncome) * (Nations[p.Sovereign].Capital == p.Id ? 2 : 1)
                });
        }

        internal bool DeclareWar(int a, int b)
        {
            if (!CanDeclare(a, b)) return false;
            var war = RecordWar(a,b);
            StartHostilities(a,b);
            ChangeOpinion(b,a,-50,"Declared war");
            ChangeOpinion(a,b,-20,"At war");
            var message = F($"{Nations[a].DisplayName} declared war on {Nations[b].DisplayName}");
            if (b == Player) Notify("War declared on your country", message);
            else Log(message);
            WarDeclared?.Invoke(a, b);
            CallPartners(war);
            return true;
        }

        void StartHostilities(int a, int b)
        {
            Nations[a].Wars.Add(b);
            Nations[b].Wars.Add(a);
            foreach (var (host, guest) in new[] { (a,b), (b,a) })
            {
                var d = Link(host,guest);
                if (d != null) { d.GrantsPassage = false; d.LeaveBy = -1; }
                EvacuateGuests(host,guest);
            }
            Requests.RemoveAll(r => !Eligible(r));
        }

        double OccupationShare(CampaignWar w, int occupied)
        {
            double total = 0, held = 0;
            foreach (var entry in w.Frontier.Where(e => w.Member(e.Sovereign) && w.OnA(e.Sovereign) == w.OnA(occupied)))
            {
                total += entry.Value;
                var port = Ports[entry.Port];
                if (port.Sovereign == entry.Sovereign && w.Between(port.Owner,port.Sovereign)) held += entry.Value;
            }
            return total > 0 ? held / total : 0;
        }

        internal (double naval, double occupation) WarPoints(CampaignWar w, int country)
        {
            int enemy = w.Opponent(country);
            return (w.OnA(country) ? w.NavalPoints : -w.NavalPoints,
                60 * (OccupationShare(w, enemy) - OccupationShare(w, country)));
        }

        internal double AddNavalPoints(CampaignWar w, int side, int grade, double deployedTons)
        {
            if (w == null || grade == 0) return 0;
            double weight = Math.Abs(grade) switch { 1 => .5, 2 => 1, 3 => 3, 4 => 4.5, _ => 6 };
            double scale = Math.Clamp(deployedTons / 40000, .25, 1.5);
            double before = w.NavalPoints;
            int direction = w.OnA(side) ? 1 : -1;
            w.NavalPoints = Math.Clamp(before + direction * Math.Sign(grade) * weight * scale, -40, 40);
            return direction * (w.NavalPoints - before);
        }

        internal IEnumerable<ChartPort> CessionOptions(CampaignWar w, int beneficiary) =>
            Ports.Where(p => w.Between(p.Owner,p.Sovereign) && w.OnA(p.Owner) == w.OnA(beneficiary));

        internal int PortPrice(CampaignWar w, ChartPort p)
        {
            var home = w.Frontier.Where(e => e.Sovereign == p.Sovereign).ToList();
            double value = home.Find(e => e.Port == p.Id)?.Value ?? Math.Max(1, p.FundIncome + p.ManpowerIncome);
            return 8 + (int)Math.Ceiling(32 * Math.Min(1, value / Math.Max(value, home.Sum(e => e.Value))));
        }

        internal int Price(CampaignWar w, PeaceTerms terms) =>
            terms.Ports.Sum(id => PortPrice(w, Ports[id])) + terms.Percent * terms.Months / 24 + RestrictionPrice(terms);

        bool ValidTerms(CampaignWar w, PeaceTerms terms)
        {
            if (w == null || !Conflicts.Contains(w) || (terms.Proposer != w.A && terms.Proposer != w.B)
                || (terms.Beneficiary != w.A && terms.Beneficiary != w.B)) return false;
            var options = CessionOptions(w, terms.Beneficiary).Select(p => p.Id).ToHashSet();
            return terms.Ports.All(options.Remove) && ValidRestrictions(w,terms) && (terms.Percent == 0 ? terms.Months == 0 :
                (terms.Percent == 10 || terms.Percent == 20) && (terms.Months == 24 || terms.Months == 36)
                && Ports.Any(p => p.Sovereign == w.Opponent(terms.Beneficiary) && !terms.Ports.Contains(p.Id)));
        }

        internal (double score, double duration, double finances, double fleet, double reserves) PeaceFactors(CampaignWar w, int evaluating)
        {
            int other = w.Opponent(evaluating);
            var (sea, land) = WarPoints(w, other);
            double ReadyTons(int country) => Hulls.Where(h => h.Ready && w.Member(h.Country) && w.OnA(h.Country) == w.OnA(country)).Sum(Tons);
            double own = ReadyTons(evaluating), enemy = ReadyTons(other);
            double reserves = Math.Min(0, Nations[evaluating].Manpower - Regiment.Establishment);
            return (sea + land, Math.Clamp((Day - w.Started) / 30d - 6, -6, 14),
                Nations[evaluating].Cash < 0 ? 6 : 0, 6 * (enemy - own) / Math.Max(1, enemy + own), -4 * reserves / Regiment.Establishment);
        }

        internal bool WillAccept(CampaignWar w, PeaceTerms terms, int evaluating)
        {
            if (!ValidTerms(w, terms)) return false;
            if (evaluating == terms.Beneficiary && terms.Ports.Count > 0 &&
                !Ports.Any(p => p.Sovereign == w.Opponent(evaluating) && !terms.Ports.Contains(p.Id))) return true;
            var f = PeaceFactors(w, evaluating);
            int demand = (evaluating == terms.Beneficiary ? -1 : 1) * Price(w, terms);
            return f.score + f.duration + f.finances + f.fleet + f.reserves >= demand;
        }

        internal DateTime FirstPayment(PeaceTreaty t) => NextSettlement(Epoch.AddDays(t.Signed));
        bool PaymentDue(PeaceTreaty t, DateTime settlement) => t.Percent > 0 && settlement >= FirstPayment(t)
            && settlement < FirstPayment(t).AddMonths(t.Months) && Alive(t.A) && Alive(t.B);

        internal double EstimatedPayment(PeaceTerms terms, CampaignWar w)
        {
            int payer = w.Opponent(terms.Beneficiary);
            // All unceded bilateral occupations revert when the treaty is signed.
            double portBase = Ports.Where(p => (p.Owner == p.Sovereign || w.Between(p.Owner,p.Sovereign))
                && (terms.Ports.Contains(p.Id) ? p.Owner : p.Sovereign) == payer)
                .Sum(p => p.FundIncome * (p.OriginalOwner == payer ? 1 : .25));
            var budget = PortRevenue(Nations[payer], NextSettlement(Date));
            return portBase * budget.EventFactor * (1 + .01 * budget.Years) * terms.Percent / 100;
        }

        internal bool SignPeace(CampaignWar w, PeaceTerms terms)
        {
            if (!ValidTerms(w, terms)) return false;
            int payer = w.Opponent(terms.Beneficiary);
            var treaty = new PeaceTreaty { A = w.A, B = w.B, Signed = Day,
                Payer = payer, Percent = terms.Percent, Months = terms.Months,
                NavyKeep = terms.NavyKeep, ArmyKeep = terms.ArmyKeep, NavyLimit = NavyCeiling(payer,terms.NavyKeep),
                ArmyLimit = ArmyCeiling(payer,terms.ArmyKeep), Ceded = new List<int>(terms.Ports) };
            Treaties.Add(treaty);
            foreach (int attacker in w.Side(true))
                foreach (int defender in w.Side(false))
                    if (attacker != w.A || defender != w.B)
                        Treaties.Add(new PeaceTreaty { A = attacker, B = defender, Signed = Day });
            var standDown = Corps.Where(c => c.Target >= 0 && w.Between(c.Country, Ports[c.Target].Owner)).ToList();
            EndHostilities(w);
            var signatories = w.Side(true).Concat(w.Side(false)).ToArray();
            string settlement = DescribeTerms(w, terms);
            foreach (var id in terms.Ports)
            {
                var p = Ports[id];
                ChangeOpinion(p.Sovereign,p.Owner,-12,"Territorial cession");
                p.Sovereign = p.Owner;
            }
            var restored = Ports.Where(p => w.Between(p.Owner, p.Sovereign)).ToList();
            RestorePorts(restored);
            foreach (var corps in standDown.Where(c => Corps.Contains(c) && c.Target >= 0)) StandDown(corps);
            foreach (int n in signatories)
            {
                RelocateCapital(n);
                if (!Alive(n)) EliminateNation(n);
            }
            ApplyPeaceRestrictions(w,terms,treaty);
            if (terms.Percent > 0) ChangeOpinion(payer,terms.Beneficiary,-10,"War reparations");
            string message = F($"{Nations[w.A].DisplayName} made peace with {Nations[w.B].DisplayName}") + "\n"
                + settlement + "\n" + F($"Truce until {TruceExpiry(treaty.Signed):yyyy-MM-dd}");
            DiscardObsoleteOffers();
            if (w.Member(Player)) Notify("Peace treaty signed", message);
            else Log(message);
            return true;
        }

        internal string DescribeTerms(CampaignWar w, PeaceTerms terms)
        {
            var lines = new List<string>();
            int payer = w.Opponent(terms.Beneficiary);
            foreach (var group in terms.Ports.Select(i => Ports[i]).GroupBy(p => p.Owner))
                lines.Add(F($"{Nations[group.Key].DisplayName} receives {string.Join(", ", group.Select(p => p.DisplayName))}"));
            DescribeRestrictions(lines,w,terms);
            if (terms.Percent > 0)
                lines.Add(F($"{Nations[payer].DisplayName} pays {terms.Percent}% of port revenue for {terms.Months} months."));
            return lines.Count == 0 ? L("White peace") : string.Join("\n", lines);
        }

        void RemoveBelligerent(CampaignWar w, int country)
        {
            bool side = w.OnA(country);
            var successors = w.Side(side).Where(n => n != country).ToList();
            if (successors.Count == 0)
            {
                EndHostilities(w);
                return;
            }
            PeaceOffers.RemoveAll(t => w.Between(t.Proposer,Player));
            Requests.RemoveAll(r => r.WarId == w.Id && (r.From == country || r.To == country));
            CancelBattles(e => e.A.Country == country || e.B.Country == country);
            foreach (var l in Landings.Where(l => l.Attacker == country || Ports[l.Port].Owner == country).ToArray())
            {
                ObserveLanding(l,AssessLanding(l));
                FinishLanding(l,null);
                PublishLandResult(l,null);
            }
            foreach (int enemy in w.Side(!side))
            {
                Nations[enemy].Wars.Remove(country);
                Nations[country].Wars.Remove(enemy);
            }
            foreach (var port in Ports) ClearEndedBombardment(port);
            var partners = side ? w.AttackingPartners : w.DefendingPartners;
            if (country == w.A || country == w.B)
            {
                if (side) w.A = successors[0]; else w.B = successors[0];
                partners.Remove(successors[0]);
            }
            else partners.Remove(country);
            w.Frontier.RemoveAll(e => e.Sovereign == country);
        }

        internal void DiscardObsoleteOffers()
        {
            Requests.RemoveAll(r => !Eligible(r));
            PeaceOffers.RemoveAll(t => !ValidTerms(Conflict(Player,t.Proposer),t));
        }

        void EndHostilities(CampaignWar w)
        {
            Conflicts.Remove(w);
            foreach (int a in w.Side(true))
                foreach (int b in w.Side(false))
                {
                    Nations[a].Wars.Remove(b);
                    Nations[b].Wars.Remove(a);
                }
            foreach (var port in Ports) ClearEndedBombardment(port);
            Requests.RemoveAll(r => r.Kind == Overture.CallToArms && r.WarId == w.Id);
            PeaceOffers.RemoveAll(o => w.Between(o.Proposer, Player));
            if (w.Between(Player, CouncilPeaceTarget)) CouncilPeaceTarget = -1;
            CancelBattles(e => w.Between(e.A.Country, e.B.Country));
            foreach (var l in Landings.Where(l => w.Between(l.Attacker, Ports[l.Port].Owner)).ToArray())
            {
                ObserveLanding(l, AssessLanding(l));
                FinishLanding(l, null);
                PublishLandResult(l, null);
            }
        }

        // A treaty handover is peaceful. Set all controllers before finding friendly ports,
        // then repatriate personnel and ships, including incomplete work, together with their formations.
        void RestorePorts(List<ChartPort> restored)
        {
            if (restored.Count == 0) return;
            foreach (var p in restored)
            {
                foreach (var l in Landings.Where(l => l.Port == p.Id).ToArray())
                {
                    ObserveLanding(l, AssessLanding(l));
                    FinishLanding(l, null);
                    PublishLandResult(l, null);
                }
                p.Owner = p.Sovereign;
                p.ClearBombardment();
                p.Nation = Nations[p.Owner];
            }
            foreach (var p in restored)
            {
                foreach (var c in Corps.Where(c => c.Port == p.Id)) ResetOrders(c);
                RelocateGuests(p);
            }
        }

        void RelocateGuests(ChartPort p)
        {
            var guests = Hulls.Where(h => h.Port == p.Id).Select(h => h.Country)
                .Concat(Regiments.Where(r => r.Port == p.Id).Select(r => r.Country))
                .Concat(Corps.Where(c => c.Port == p.Id).Select(c => c.Country)).Distinct().ToArray();
            foreach (int guest in guests.Where(n => !MayStation(n,p.Owner))) EvacuatePort(p,guest);
        }

        void EvacuateGuests(int host, int guest)
        {
            foreach (var port in Ports.Where(p => p.Owner == host)) EvacuatePort(port,guest);
        }

        void EvacuatePort(ChartPort p, int guest)
        {
            if (!Hulls.Any(h => h.Port == p.Id && h.Country == guest)
                && !Corps.Any(c => c.Port == p.Id && c.Country == guest)
                && !Regiments.Any(r => r.Port == p.Id && r.Country == guest)) return;
            int dest = RepatriationPort(p,guest);
            foreach (var c in Corps.Where(c => c.Port == p.Id && c.Country == guest).ToArray())
            {
                ResetOrders(c);
                if (dest < 0) LoseCorps(c); else RepatriateArmy(guest, c.Id, true, p.Id, dest);
            }
            foreach (var r in Regiments.Where(r => r.Port == p.Id && r.Country == guest).ToArray())
            {
                if (dest >= 0) RepatriateArmy(guest, r.Id, false, p.Id, dest);
                else { Free(Duty.Colonel,r.Id); Regiments.Remove(r); }
            }
            foreach (var h in Hulls.Where(h => h.Port == p.Id && h.Country == guest).ToArray())
                if (dest < 0) Sink(h); else h.Port = dest;
            foreach (var d in Divisions.Where(d => d.Port == p.Id && d.Country == guest)) d.Port = dest;
            foreach (var fleet in Fleets.Where(f => f.Port == p.Id && f.Country == guest)) fleet.Port = dest;
            CleanDivisions();
        }

        void ExpireAccess()
        {
            foreach (var d in Relations.Where(d => d.LeaveBy >= 0 && d.LeaveBy <= Day))
            {
                d.LeaveBy = -1;
                if (!MayStation(d.To,d.From)) EvacuateGuests(d.From,d.To);
            }
        }

        int RepatriationPort(ChartPort from, int country) =>
            Ports.Where(p => MayStation(country,p.Owner)).OrderByDescending(p => p.Owner == country)
                .ThenBy(p => WorldSeaChart.Miles(from.Entrance,p.Entrance)).Select(p => p.Id).DefaultIfEmpty(-1).First();

        void RelocateCapital(int country)
        {
            var n = Nations[country];
            var home = Ports.Where(p => p.Sovereign == country).ToList();
            var capital = home.FirstOrDefault(p => p.Id == n.Capital && p.Owner == country)
                ?? home.FirstOrDefault(p => p.Owner == country) ?? home.Find(p => p.Id == n.Capital) ?? home.FirstOrDefault();
            if (capital != null) { n.Capital = capital.Id; n.CapitalPort = capital; }
        }

        void ConsiderPeace()
        {
            foreach (var w in Conflicts.ToArray())
            {
                if (!Conflicts.Contains(w) || (Day - w.LastOffer < 90) || PeaceOffers.Any(o => w.Between(o.Proposer, Player))) continue;
                var (sea, land) = WarPoints(w, w.A);
                int winner = sea + land >= 0 ? w.A : w.B;
                int loser = w.Opponent(winner);
                int proposer = loser == Player ? winner : loser;
                var terms = new PeaceTerms { Proposer = proposer, Beneficiary = winner };
                if (CanSubjugate(w,winner) && sea + land >= 70)
                {
                    terms.Vassalize = true;
                    if (!WillAccept(w,terms,loser)) terms.Vassalize = false;
                }
                if (!terms.Vassalize && sea + land >= 12)
                {
                    terms.NavyKeep = sea + land >= 35 ? 50 : 75;
                    if (!WillAccept(w,terms,loser)) terms.NavyKeep = 0;
                    if (land > 10)
                    {
                        terms.ArmyKeep = 75;
                        if (!WillAccept(w,terms,loser)) terms.ArmyKeep = 0;
                    }
                }
                foreach (var p in CessionOptions(w, winner).OrderByDescending(p => PortPrice(w, p)))
                {
                    terms.Ports.Add(p.Id);
                    if (!WillAccept(w, terms, loser)) terms.Ports.Remove(p.Id);
                }
                if (sea + land != 0)
                {
                    foreach (var (rate, months) in new[] { (20,36), (20,24), (10,36), (10,24) })
                    {
                        terms.Percent = rate; terms.Months = months;
                        if (WillAccept(w, terms, loser)) break;
                        terms.Percent = terms.Months = 0;
                    }
                }
                if (!WillAccept(w, terms, loser) || !WillAccept(w, terms, winner)) continue;
                w.LastOffer = Day;
                if (winner == Player || loser == Player) PeaceOffers.Add(terms);
                else SignPeace(w, terms);
            }
        }
    }
}
