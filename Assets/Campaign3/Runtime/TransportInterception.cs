using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Campaign3.CampaignText;

namespace Campaign3
{
    internal sealed partial class NationalState
    {
        IEnumerable<Hull> SortieWarships(Sortie side) => side.Ships.Select(id => Hulls.First(h => h.Id == id));

        IEnumerable<Hull> SortieHulls(Sortie side) =>
            SortieWarships(side).Concat(side.Auxiliaries ?? Enumerable.Empty<Hull>());

        internal double LocalControl(ChartPort port, int country)
        {
            var rivals = Nations[country].Wars.Where(enemy => port.Control[enemy] > 0);
            return rivals.Select(enemy => Share(port.Id, country, enemy)).DefaultIfEmpty(1).Min();
        }

        double ApplyBattleControl(Encounter battle, int grade)
        {
            if (grade == 0) return 0;
            var control = Ports[battle.Region].Control;
            int a = battle.A.Country, b = battle.B.Country;
            double total = control[a] + control[b];
            if (total <= 0)
            {
                total = 2 * PortControlTons;
                control[a] = control[b] = total / 2;
            }
            double tons = SortieHulls(battle.A).Concat(SortieHulls(battle.B)).Sum(Tons);
            double change = Math.Clamp(grade / 5d, -1, 1) * .20 * Math.Clamp(tons / 40000, .25, 1);
            double transfer = Math.Clamp(change * total, -control[a], control[b]);
            control[a] += transfer;
            control[b] -= transfer;
            ClearEndedBombardment(Ports[battle.Region]);
            return transfer / total;
        }

        Hull Transport(int country, int port, int index) => new Hull
        {
            Id = ++Serial, Name = F($"Transport {index}"), Design = -1, Country = country, Port = port,
            Complement = Library.Transport.Specification.complementMen, Crew = Library.Transport.Specification.complementMen
        };

        void AddTransports(Sortie side, int region, int count)
        {
            for (int i = 1; i <= count; i++) side.Auxiliaries.Add(Transport(side.Country, region, i));
        }

        internal ActionType LandingConvoyType(int region, int carrier) =>
            carrier == Ports[region].Owner ? ActionType.LandingDefenderConvoy : ActionType.LandingAttackerConvoy;

        Encounter RegionalEncounter(int region, int one, int two, Dictionary<int,List<Hull>> forces)
        {
            if (forces.ContainsKey(one) && forces.ContainsKey(two))
                return SelectEncounter(region, forces[one], forces[two]);
            int carrier = forces.ContainsKey(one) ? two : one;
            var convoy = Enumerable.Range(1, 6).Select(i => Transport(carrier, region, i)).ToList();
            return SelectEncounter(region, forces.GetValueOrDefault(one) ?? convoy,
                forces.GetValueOrDefault(two) ?? convoy, LandingConvoyType(region, carrier));
        }

        const double InterceptionThreshold = .25;

        List<Hull> Raiders(ChartPort port, int country, Dictionary<int, List<Hull>> forces) =>
            Nations[country].Wars.Where(enemy => port.Control[enemy] > 0 &&
                    Share(port.Id, country, enemy) < InterceptionThreshold && forces.ContainsKey(enemy))
                .OrderByDescending(enemy => port.Control[enemy]).Select(enemy => forces[enemy]).FirstOrDefault();

        // Both the preview and daily movement visit intermediate waters in sailing order.
        // Departure and docking check the two endpoint regions separately.
        IEnumerable<(ChartPort port, Vector2 position)> PassageRegions(Transit trip, Vector2 end)
        {
            foreach (var crossing in regions.Crossings(trip.Position, end))
            {
                int id = crossing.port.Id;
                if (trip.LastSeaRegion == id) continue;
                trip.LastSeaRegion = id;
                if (id != trip.Origin && id != trip.Destination) yield return crossing;
            }
        }

        internal IEnumerable<(ChartPort port, double control, int enemy)> ConvoyRisks(
            int country, int from, int to, Transit diversion = null)
        {
            foreach (var risk in ConvoyForces(country, from, to, diversion))
                yield return (risk.port, risk.control, risk.raiders?[0].Country ?? -1);
        }

        IEnumerable<(ChartPort port, double control, List<Hull> raiders, List<Hull> escorts)> ConvoyForces(
            int country, int from, int to, Transit diversion = null)
        {
            if (Nations[country].Wars.Count == 0) yield break;
            var position = diversion?.Position ?? Ports[from].Entrance;
            var path = diversion == null ? Route(from, to) : Chart.Route(position, Ports[to].Entrance);
            if (path == null || path.Count == 0) yield break;
            IEnumerable<ChartPort> RouteRegions()
            {
                if (diversion == null) yield return Ports[from];
                var preview = new Transit { Origin = from, Destination = to, Position = position,
                    LastSeaRegion = diversion?.LastSeaRegion ?? from };
                foreach (var end in path)
                {
                    foreach (var (port, _) in PassageRegions(preview, end)) yield return port;
                    preview.Position = end;
                }
                yield return Ports[to];
            }
            ILookup<int, Hull> ready = null;
            foreach (var port in RouteRegions().Distinct())
            {
                if (diversion?.InterceptedRegions?.Contains(port.Id) == true) continue;
                double control = LocalControl(port, country);
                if (control >= InterceptionThreshold) continue;
                var forces = EncounterShips(port, ready ??= ReadyShips());
                yield return (port, control, Raiders(port, country, forces), forces.GetValueOrDefault(country));
            }
        }

        [Serializable]
        internal sealed class FailedConvoy
        {
            public int Country, From, To, Region, RetryDay, Urgency;
            public double Control;
        }

        public List<FailedConvoy> FailedConvoys = new();
        const int ConvoyRetryDays = 21;

        int ReliefUrgency(Landing landing)
        {
            if (landing == null) return 0;
            var port = Ports[landing.Port];
            bool capital = Nations[port.Owner].Capital == port.Id;
            bool important = port.Neighbors.Count >= 4 || Fleets.Any(f => f.Country == port.Owner && f.Port == port.Id);
            int urgency = capital ? 3 : important ? 2 : 1;
            var battle = AssessLanding(landing);
            if (battle == null) return urgency;
            var (defense, attack) = battle.AvailableStrength(port.Owner);
            bool collapsing = defense < .75 * attack || battle.Defense.Troops.All(t =>
                t.unit.Men <= 0 || t.unit.Position == LandPosition.Withdrawn || t.unit.Organization <= 25);
            return collapsing ? urgency + 1 : urgency;
        }

        int ReliefUrgency(int country, int to) => Ports[to].Owner == country
            ? ReliefUrgency(Landings.Find(l => l.Port == to)) : 0;

        void RememberConvoyFailure(Transit trip, int region)
        {
            if (trip.Country == Player || trip.Retreat) return;
            FailedConvoys.RemoveAll(f => f.Country == trip.Country && f.From == trip.Origin && f.To == trip.Destination);
            FailedConvoys.Add(new FailedConvoy
            {
                Country = trip.Country, From = trip.Origin, To = trip.Destination, Region = region,
                RetryDay = Day + ConvoyRetryDays, Control = LocalControl(Ports[region], trip.Country),
                Urgency = ReliefUrgency(trip.Country, trip.Destination)
            });
        }

        // Estimate available strength without drawing an encounter, advancing the RNG or awarding command XP.
        double RaiderShare(int region, List<Hull> raiders, List<Hull> escorts)
        {
            if (escorts == null || escorts.Count == 0) return 1;
            Sortie Side(List<Hull> ships) => new() { Country = ships[0].Country, Planner = Planner(ships)?.Id ?? -1 };
            var attacker = Side(raiders);
            var defender = Side(escorts);
            double Power(List<Hull> ships, Sortie side, Sortie other) =>
                CalculateSortieStrength(region, side, other).AdjustBudget(ships.Sum(h => Points(h) * h.CrewRatio));
            double enemy = Power(raiders, attacker, defender), friendly = Power(escorts, defender, attacker);
            return enemy + friendly > 0 ? enemy / (enemy + friendly) : 1;
        }

        bool CanRiskTransport(Marines corps, int to, bool staging)
        {
            int country = corps.Country;
            if (country == Player) return true;
            int urgency = ReliefUrgency(country, to);
            var failure = FailedConvoys.Find(f => f.Country == country && f.From == corps.Port && f.To == to && f.RetryDay > Day);
            if (failure != null && urgency <= failure.Urgency)
            {
                double control = LocalControl(Ports[failure.Region], country);
                if (control < InterceptionThreshold && control < failure.Control + .10) return false;
            }

            // Risk is cumulative across hostile regions, not a probability. Larger convoys stake more regiments.
            double tolerance = urgency switch
            {
                4 => 1.08, 3 => .96, 2 => .76, 1 => .60,
                _ => staging ? .35 : .20
            };
            int count = Regiments.Count(r => r.Corps == corps.Id);
            double exposure = 1 + .05 * Math.Clamp(count - 1, 0, 8);
            double risk = 0;
            foreach (var (port, control, raiders, escorts) in ConvoyForces(country, corps.Port, to))
            {
                if (raiders == null) continue;
                risk += (1 - control) * RaiderShare(port.Id, raiders, escorts) * exposure;
                if (risk > tolerance) return false;
            }
            return true;
        }

        bool CheckPassage(Transit trip, Vector2 end)
        {
            foreach (var (port, position) in PassageRegions(trip, end))
                if (CheckInterception(trip, port, position)) return true;
            return false;
        }

        bool CheckInterception(Transit trip, ChartPort port, Vector2? position = null)
        {
            int region = port.Id;
            if (trip.InterceptionId != 0 || trip.InterceptedRegions?.Contains(region) == true ||
                LocalControl(port, trip.Country) >= InterceptionThreshold) return false;
            var forces = EncounterShips(port);
            var raiders = Raiders(port, trip.Country, forces);
            if (raiders == null) return false;
            var troops = Regiments.Where(r => trip.SingleRegiment ? r.Id == trip.Unit : r.Corps == trip.Unit)
                .OrderBy(r => r.Id).ToList();
            if (troops.Count == 0) return false;
            var transports = troops.Select((r, i) =>
            {
                var ship = Transport(trip.Country, region, i + 1);
                ship.EmbarkedRegiment = r.Id;
                return ship;
            }).ToList();
            var convoy = forces.GetValueOrDefault(trip.Country) ?? transports;
            var battle = raiders[0].Country == Player
                ? SelectEncounter(region, raiders, convoy, ActionType.ArmyConvoy)
                : SelectEncounter(region, convoy, raiders, ActionType.ArmyConvoy);
            (battle.A.Country == trip.Country ? battle.A : battle.B).Auxiliaries = transports;
            if (position.HasValue) trip.Position = position.Value;
            trip.InterceptionId = battle.Id;
            (trip.InterceptedRegions ??= new()).Add(region);
            Battles.Add(battle);
            if (battle.A.Country != Player && battle.B.Country != Player) Proxy(battle);
            return true;
        }

        // Treaty returns normally take effect immediately. Only put the returning
        // units in transit if a third belligerent can actually intercept them.
        void RepatriateArmy(int country, int unit, bool corps, int from, int destination)
        {
            var trip = new Transit { Country = country, Unit = unit, Army = corps, SingleRegiment = !corps,
                Origin = from, Destination = destination, Retreat = true, Position = Ports[from].Entrance };
            int station = destination;
            if (from != destination && ConvoyRisks(country, from, destination).Any(risk => risk.enemy >= 0))
            {
                trip.Path = Route(from, destination);
                Trips.Add(trip);
                CheckInterception(trip, Ports[from]);
                if (!Trips.Contains(trip)) return; // AI retreat destroyed during immediate settlement.
                station = -1;
            }
            if (corps) Corps.First(c => c.Id == unit).Port = station;
            foreach (var r in Regiments.Where(r => corps ? r.Corps == unit : r.Id == unit))
            {
                r.Port = station;
                r.Position = LandPosition.Reserve;
                r.LandingDays = 0;
            }
        }

        string ResolveConvoy(Encounter battle, List<HullResult> results, int grade)
        {
            if (battle.Type is not (ActionType.ArmyConvoy or ActionType.LandingAttackerConvoy or ActionType.LandingDefenderConvoy)) return null;
            var side = battle.A.Auxiliaries.Count > 0 ? battle.A : battle.B;
            var lost = side.Auxiliaries.Where(h => results.Any(r => r.Id == h.Id && r.Sunk)).ToList();
            string summary = F($"Transports lost: {lost.Count} of {side.Auxiliaries.Count}");
            if (battle.Type == ActionType.LandingAttackerConvoy)
            {
                var landing = Landings.Find(l => l.Port == battle.Region && l.Attacker == side.Country);
                if (landing != null && lost.Count > 0)
                {
                    landing.TransportLossExpiries ??= new();
                    landing.TransportLossExpiries.AddRange(Enumerable.Repeat(Day + 60, lost.Count));
                    summary += " · " + F($"Landing firepower −{lost.Count * 10}% for 60 days");
                }
            }
            if (battle.Type != ActionType.ArmyConvoy) return summary;
            var trip = Trips.Find(t => t.InterceptionId == battle.Id);
            if (trip == null) return summary;
            trip.InterceptionId = 0;
            foreach (var ship in lost)
            {
                var unit = Regiments.Find(r => r.Id == ship.EmbarkedRegiment);
                if (unit == null) continue;
                Free(Duty.Colonel, unit.Id);
                Regiments.Remove(unit);
            }
            var corps = trip.Army ? Corps.Find(c => c.Id == trip.Unit) : null;
            bool defeated = (battle.A == side ? grade : -grade) < 0;
            if (defeated || lost.Count == side.Auxiliaries.Count) RememberConvoyFailure(trip, battle.Region);
            if (lost.Count == side.Auxiliaries.Count || defeated && trip.Retreat)
            {
                if (corps != null) LoseCorps(corps);
                else if (Regiments.Find(r => r.Id == trip.Unit) is Regiment single)
                {
                    Free(Duty.Colonel, single.Id);
                    Regiments.Remove(single);
                }
                Trips.Remove(trip);
                return summary + " · " + L("Transported force destroyed");
            }
            if (!defeated) return summary;
            Trips.Remove(trip);
            if (corps != null) { ResetOrders(corps); corps.Port = trip.Origin; }
            foreach (var unit in Regiments.Where(r => trip.SingleRegiment ? r.Id == trip.Unit : r.Corps == trip.Unit))
                unit.Port = trip.Origin;
            return summary + " · " + F($"Movement failed: returned to {Ports[trip.Origin].DisplayName}");
        }

        internal double LandingFireFactor(Landing landing) =>
            Math.Max(0, 1 - .1 * (landing.TransportLossExpiries?.Count(expiry => Day <= expiry) ?? 0));

        static void ApplyBombardment(Regiment r, double exposure)
        {
            r.Organization = Math.Max(0, r.Organization - .5 * exposure);
            r.CasualtyFraction += Regiment.Establishment * .001 * exposure;
            int lost = (int)Math.Floor(r.CasualtyFraction + 1e-9);
            r.CasualtyFraction = Math.Max(0, r.CasualtyFraction - lost);
            r.Men = Math.Max(0, r.Men - lost);
        }
    }
}
