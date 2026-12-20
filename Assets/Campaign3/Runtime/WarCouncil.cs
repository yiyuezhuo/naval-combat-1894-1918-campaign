using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombatCore;

namespace Campaign3
{
    internal enum CouncilPhase { Closed, Invitation, Speaking, DecisionRecorded }
    internal enum Motion
    {
        Bonds, Taxes, Donations, Mobilization, Monument, RaisePay, Promotions, Peace, War,
        Exchange, Ransom, DemandRansom, SellShip, BuyShip, Militia, Design, Workers, Persuade, Raid
    }

    [Serializable]
    internal sealed class CouncilProposal
    {
        public Motion Kind;
        public string Speech;
        public int Target, Other, Prestige;
        public double Cash;
    }

    [Serializable]
    internal sealed class WarCouncil
    {
        public int Year, Head, Turn;
        public CouncilPhase Phase;
        public List<int> Delegates = new();
        public List<Motion> Heard = new();
        public List<int> OfferedShips = new();
        public CouncilProposal Proposal;
        public string Result;
    }

    internal sealed partial class NationalState
    {
        public WarCouncil Council = new();
        public bool CouncilPending => Council != null && Council.Phase != CouncilPhase.Closed;

        public void InviteCouncilToday()
        {
            if (Player < 0 || Ended || Date.Month != 1 || Date.Day != 1 || Council?.Year == Date.Year) return;
            Council = new WarCouncil { Year = Date.Year, Phase = CouncilPhase.Invitation };
        }

        static int CouncilWeight(Officer o) => o.Duty switch
        {
            Duty.Head => 0,
            Duty.Army or Duty.Design or Duty.Yard => 3,
            Duty.Fleet or Duty.Marines => 2,
            _ => 1
        };

        List<Officer> CouncilCandidates() => People.Where(o => o.Country == Player && o.Captor < 0 && CouncilWeight(o) > 0).ToList();

        public bool CanConvene => Nations[Player].Prestige >= 5 && Assigned(Duty.Head, Player) != null && CouncilCandidates().Count > 0;

        public void AnswerInvitation(bool convene)
        {
            if (Council.Phase != CouncilPhase.Invitation) return;
            if (!convene) { Council.Phase = CouncilPhase.Closed; Log(L("Annual war council declined.")); return; }
            if (!CanConvene) return;
            var pool = CouncilCandidates();
            Council.Head = Assigned(Duty.Head, Player).Id;
            while (pool.Count > 0 && Council.Delegates.Count < 5)
            {
                int ticket = NextInt(pool.Sum(CouncilWeight));
                var selected = pool.First(o => (ticket -= CouncilWeight(o)) < 0);
                Council.Delegates.Add(selected.Id);
                pool.Remove(selected);
            }
            Nations[Player].Prestige -= 5;
            Log(L("Annual war council convened. Prestige −5."));
            NextCouncilSpeech();
        }

        void NextCouncilSpeech()
        {
            if (Council.Turn < Council.Delegates.Count)
            {
                var options = CouncilOptions();
                if (options.Count > 0)
                {
                    var p = Council.Proposal = Pick(options);
                    Council.Heard.Add(p.Kind);
                    if (p.Kind == Motion.BuyShip) Council.OfferedShips.Add(p.Target);
                    Council.Result = "";
                    Council.Phase = CouncilPhase.Speaking;
                    return;
                }
            }
            Council.Phase = CouncilPhase.Closed;
            Log(L("The annual war council adjourned."));
        }

        public void ContinueCouncil()
        {
            if (Council.Phase != CouncilPhase.DecisionRecorded) return;
            Council.Turn++;
            NextCouncilSpeech();
        }

        List<CouncilProposal> CouncilOptions()
        {
            var n = Nations[Player];
            var options = new List<CouncilProposal>();
            void Offer(Motion kind, string speech, int prestige = 0, double cash = 0, int target = -1, int other = -1)
            {
                int limit = kind == Motion.BuyShip ? 2 : 1;
                if (Council.Heard.Count(m => m == kind) >= limit || (cash < 0 && n.Cash < -cash)
                    || (prestige < 0 && n.Prestige < -prestige)) return;
                options.Add(new CouncilProposal { Kind = kind, Speech = speech, Target = target, Other = other, Cash = cash, Prestige = prestige });
            }

            Offer(Motion.Bonds, L("I propose issuing war bonds. I can raise 1,000–6,000 for the treasury."), -10, 1000 + NextInt(5001));
            Offer(Motion.Taxes, L("I ask for a higher war tax. I expect it to bring in 2,000–12,000."), -20, 2000 + NextInt(10001));
            Offer(Motion.Donations, L("I will appeal for public donations. I expect to collect 1,000–3,000."), -5, 1000 + NextInt(2001));
            Offer(Motion.Mobilization, L("I propose expanding mobilization to raise another 2,000–12,000."), -20, 2000 + NextInt(10001));
            Offer(Motion.Monument, L("I would spend 1,000 on a monument to those who served."), 5, -1000);
            Offer(Motion.RaisePay, L("I ask for a pay increase. It will cost the treasury 500."), 2, -500);
            Offer(Motion.Promotions, L("I recommend promoting two junior officers into our officer corps."), -5);
            var talks = Conflicts.Where(w => w.A == Player || w.B == Player).Select(w => w.Opponent(Player)).ToList();
            if (talks.Count > 0)
            {
                int enemy = Pick(talks);
                Offer(Motion.Peace, F($"I propose making peace with {Nations[enemy].DisplayName}."), -10, target: enemy);
            }
            var neighbors = Ports.Where(p => p.Owner == Player).SelectMany(p => p.Neighbors)
                .Select(p => p.Owner).Distinct().Where(id => CanDeclare(Player, id)).ToList();
            if (neighbors.Count > 0)
            {
                int neighbor = Pick(neighbors);
                Offer(Motion.War, F($"I urge us to declare war on {Nations[neighbor].DisplayName}."), 10, target: neighbor);
            }

            var held = People.Where(o => o.Captor == Player).ToList();
            var abroad = People.Where(o => o.Country == Player && o.Captor >= 0).ToList();
            var exchanges = held.Where(o => abroad.Any(home => home.Captor == o.Country)).ToList();
            if (exchanges.Count > 0)
            {
                var foreign = Pick(exchanges);
                var home = Pick(abroad.Where(o => o.Captor == foreign.Country).ToList());
                Offer(Motion.Exchange, F($"I can bring {home.Name} home from {Nations[foreign.Country].DisplayName} in exchange for {foreign.Name}."),
                    10, target: foreign.Id, other: home.Id);
            }
            if (abroad.Count > 0)
            {
                var home = Pick(abroad);
                Offer(Motion.Ransom, F($"I ask for 2,000 to secure {home.Name}’s release from {Nations[home.Captor].DisplayName}."), cash: -2000, target: home.Id);
            }
            var ransomable = held.Where(o => Alive(o.Country)).ToList();
            if (ransomable.Count > 0)
            {
                var prisoner = Pick(ransomable);
                Offer(Motion.DemandRansom, F($"I would return {prisoner.Name} to {Nations[prisoner.Country].DisplayName} for 2,000."), cash: 2000, target: prisoner.Id);
            }
            if (held.Count > 0)
            {
                var prisoner = Pick(held);
                Offer(Motion.Persuade, F($"I will personally persuade {prisoner.Name} to enter our service."), -5, target: prisoner.Id);
            }

            var ships = Hulls.Where(h => h.BuildDaysLeft <= 0).ToLookup(h => h.Country);
            var own = ships[Player].OrderBy(h => Spec(h).referenceYear).ToList();
            if (own.Count > 0)
            {
                var old = Pick(own.Take((own.Count + 1) / 2).ToList());
                double price = Points(old) / 2;
                Offer(Motion.SellShip, F($"I propose selling {old.Name} ({Spec(old).referenceYear}) for {price:N0}."), cash: price, target: old.Id);
            }
            var sellers = Nations.Where(s => s.Id != Player && Alive(s.Id) && !War(Player, s.Id))
                .Select(s => ships[s.Id].OrderByDescending(h => Spec(h).referenceYear)
                    .Take((ships[s.Id].Count() + 2) / 3).Where(h => ShipRoom(Player,Tons(h)) && Points(h) / 2 <= n.Cash && n.Manpower >= h.Complement && !Council.OfferedShips.Contains(h.Id)).ToList())
                .Where(list => list.Count > 0).ToList();
            if (sellers.Count > 0 && Ports[n.Capital].Owner == Player)
            {
                var ship = Pick(Pick(sellers));
                double price = Points(ship) / 2;
                Offer(Motion.BuyShip, F($"I can buy {ship.Name} ({Spec(ship).referenceYear}) from {Nations[ship.Country].DisplayName} for {price:N0}."),
                    cash: -price, target: ship.Id);
            }
            if (RegimentRoom(Player,2,true) && Ports[n.Capital].Owner == Player && n.Manpower >= 2 * Regiment.Establishment) Offer(Motion.Militia, F($"I will muster two militia regiments at {Ports[n.Capital].DisplayName}."));
            var designs = Library.Designs.Where(d => d.Specification.referenceYear <= Date.Year
                && d.Specification.referenceYear >= Date.Year - 5 && !n.Designs.Contains(d.Id)
                && !n.Slots.Any(slot => slot.Secret == d.Id)).ToList();
            if (designs.Count > 0)
            {
                var design = Pick(designs);
                Offer(Motion.Design, F($"I can obtain the {design.Specification.name.GetShortName()} design ({design.Specification.referenceYear}) for 2,000."), cash: -2000, target: design.Id);
            }
            if (Hulls.Any(h => h.Country == Player && h.BuildDaysLeft > 0))
                Offer(Motion.Workers, L("I will mobilize dockworkers to advance every ship under construction by 30 days."));
            var raiders = own.Where(h => h.Ready && Spec(h).type is ShipType.TorpedoBoat or ShipType.Destroyer).ToList();
            var targets = n.Wars.SelectMany(id => ships[id]).Where(h => Spec(h).type is ShipType.Battleship or ShipType.Battlecruiser or ShipType.ArmoredCruiser).ToList();
            if (raiders.Count > 0 && targets.Count > 0)
            {
                var attacker = Pick(raiders);
                var target = Pick(targets);
                Offer(Motion.Raid, F($"I propose sending {attacker.Name} against {target.Name} ({Nations[target.Country].DisplayName}). The odds are even: we lose our ship or they lose theirs."),
                    target: attacker.Id, other: target.Id);
            }
            return options;
        }

        public void DecideCouncil(bool accept)
        {
            if (Council.Phase != CouncilPhase.Speaking) return;
            var p = Council.Proposal;
            var speaker = People.First(o => o.Id == Council.Delegates[Council.Turn]);
            Council.Result = accept ? ApplyProposal(p) : L("Proposal declined.");
            Council.Phase = CouncilPhase.DecisionRecorded;
            Log(F($"War council · {speaker.Name}: {p.Speech} {Council.Result}"));
        }

        string ApplyProposal(CouncilProposal p)
        {
            var n = Nations[Player];
            n.Cash += p.Cash;
            n.Prestige += p.Prestige;
            string changes = string.Join(" · ", new[] {
                p.Cash == 0 ? null : F($"Treasury {p.Cash:+#,0;-#,0;0}"),
                p.Prestige == 0 ? null : F($"Prestige {p.Prestige:+0;-0;0}")
            }.Where(v => v != null));
            string effect = "";
            Officer Officer(int id) => People.First(o => o.Id == id);
            Hull Ship(int id) => Hulls.First(h => h.Id == id);
            void Release(Officer o) { o.Captor = -1; o.Duty = Duty.Reserve; o.Seat = 0; }
            switch (p.Kind)
            {
                case Motion.Promotions:
                    var recruits = new List<string>();
                    for (int i = 0; i < 2; i++)
                    {
                        int before = People.Count;
                        Recruit(Player);
                        if (People.Count == before) RecruitVolunteer();
                        recruits.Add(People[^1].Name);
                    }
                    effect = L("New officers: ") + string.Join(", ", recruits) + ".";
                    break;
                case Motion.Peace:
                    CouncilPeaceTarget = p.Target;
                    effect = L("Peace talks will open after the council adjourns.");
                    break;
                case Motion.War:
                    effect = DeclareWar(Player, p.Target) ? F($"{n.DisplayName} declared war on {Nations[p.Target].DisplayName}")
                        : L("A declaration of war is unavailable.");
                    break;
                case Motion.Exchange:
                    Release(Officer(p.Target)); Release(Officer(p.Other));
                    effect = F($"{Officer(p.Target).Name} and {Officer(p.Other).Name} returned home.");
                    break;
                case Motion.Ransom:
                case Motion.DemandRansom:
                    var captive = Officer(p.Target);
                    Nations[p.Kind == Motion.Ransom ? captive.Captor : captive.Country].Cash -= p.Cash;
                    Release(captive);
                    effect = F($"{captive.Name} returned home.");
                    break;
                case Motion.Persuade:
                    var convert = Officer(p.Target);
                    Release(convert); convert.Country = Player;
                    effect = F($"{convert.Name} joined our reserve.");
                    break;
                case Motion.SellShip:
                    var sold = Ship(p.Target);
                    Nations[sold.Country].Manpower += sold.Crew;
                    Sink(sold); CleanDivisions();
                    effect = F($"{sold.Name} sold.");
                    break;
                case Motion.BuyShip:
                    var bought = Ship(p.Target);
                    Nations[bought.Country].Cash -= p.Cash;
                    Free(Duty.Captain, bought.Id);
                    Trips.RemoveAll(t => t.IndependentShip && t.Unit == bought.Id);
                    bought.Division = -1;
                    if (Hulls.Any(h => h.Country == Player && h.Name == bought.Name))
                        bought.Name = NewShipName(bought, Player);
                    Recrew(bought, Player);
                    bought.Country = Player; bought.Port = n.Capital;
                    CleanDivisions();
                    effect = F($"{bought.Name} delivered to {Ports[n.Capital].DisplayName}.");
                    break;
                case Motion.Militia:
                    n.Manpower -= 2 * Regiment.Establishment;
                    AddRegiment(n.Capital, -1, 0); AddRegiment(n.Capital, -1, 0);
                    effect = F($"Two regiments assembled at {Ports[n.Capital].DisplayName}.");
                    break;
                case Motion.Design:
                    n.Designs.Add(p.Target);
                    AnnounceDesigns(new List<int> { p.Target });
                    effect = F($"{Library.Designs[p.Target].Specification.name.GetShortName()} is available to build.");
                    break;
                case Motion.Workers:
                    var completed = new List<string>();
                    var building = Hulls.Where(h => h.Country == Player && h.BuildDaysLeft > 0).ToList();
                    foreach (var h in building) AdvanceShipbuilding(h, 30 / YardFactor(Player), completed);
                    AnnounceCompletions(completed);
                    effect = F($"Construction advanced on {building.Count} ships. Completed: {completed.Count}.");
                    break;
                case Motion.Raid:
                    var lost = Ship(Roll() < .5 ? p.Target : p.Other);
                    effect = F($"{lost.Name} ({Nations[lost.Country].DisplayName}) was lost in the raid.");
                    Sink(lost); CleanDivisions();
                    break;
            }
            return string.Join(" ", new[] { effect, changes }.Where(v => v.Length > 0));
        }
    }
}
