using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Campaign3
{
    internal enum LandPosition { Reserve, Landing, Frontline, Withdrawn }

    [Serializable]
    internal sealed class LandRegimentReport
    {
        public int Id, InitialMen, Remaining;
        public string Name;
    }

    [Serializable]
    internal sealed class LandSideReport
    {
        public int Country, Commander = -1, Outcome;
        public bool Attacking;
        public List<LandRegimentReport> Units = new();
        public int InitiallyPresent => Units.Sum(u => u.InitialMen);
        public int Lost => Units.Sum(u => u.InitialMen - u.Remaining);
    }

    [Serializable]
    internal sealed class Landing
    {
        public int Port,
            Attacker;
        public int Days;
        public List<int> TransportLossExpiries = new();
        public Regiment Garrison = new() { Name = "Port garrison 1" };
        public Regiment SecondGarrison = new() { Id = -2, Name = "Port garrison 2" };
        public IEnumerable<Regiment> Garrisons
        {
            get { yield return Garrison; yield return SecondGarrison; }
        }

        public void SetUpGarrisons(int owner)
        {
            Garrison.Name = "Port garrison 1";
            if (SecondGarrison == null || SecondGarrison.Id != -2)
                SecondGarrison = new Regiment { Id = -2, Name = "Port garrison 2" };
            foreach (var regiment in Garrisons)
            {
                regiment.Port = Port;
                regiment.Country = owner;
            }
            var oldReport = Sides?.SelectMany(s => s.Units).FirstOrDefault(u => u.Id == Garrison.Id && u.Name == "Port garrison");
            if (oldReport != null) oldReport.Name = Garrison.Name;
        }
        public List<int> AttackingOfficers = new(), DefendingOfficers = new();
        public List<LandSideReport> Sides = new();
        public bool PartialRecord;
    }

    internal sealed partial class NationalState
    {
        List<Vector2> Route(int from, int to)
        {
            if (!routes.TryGetValue((from, to), out var path))
                routes[(from, to)] = path = Chart.Route(Ports[from].Entrance, Ports[to].Entrance);
            return path;
        }

        internal bool Defending(Marines corps) => corps.Port >= 0 && Ports[corps.Port].Owner == corps.Country
            && Landings.Any(l => l.Port == corps.Port);

        bool Engaged(Regiment r) => r.RecruitDaysLeft == 0 && Landings.Any(l => l.Port == r.Port &&
            (l.Attacker == r.Country || Ports[l.Port].Owner == r.Country));

        bool StartTrip(Transit trip, Vector2? at = null)
        {
            var path = at.HasValue ? Chart.Route(at.Value, Ports[trip.Destination].Entrance)
                : Route(trip.Origin, trip.Destination);
            if (path == null || path.Count == 0)
                return false;
            trip.Position = at ?? Ports[trip.Origin].Entrance;
            trip.Path = path;
            Trips.Add(trip);
            return true;
        }

        bool Sail(int country, int id, bool army, int from, int to, bool retreat = false, Vector2? at = null)
        {
            var trip = new Transit { Country = country, Unit = id, Army = army,
                Origin = from, Destination = to, Retreat = retreat };
            if (!StartTrip(trip, at))
                return false;
            if (army)
            {
                Corps.Find(c => c.Id == id).Port = -1;
                foreach (var r in Regiments.Where(r => r.Corps == id))
                    r.Port = -1;
                if (!at.HasValue) CheckInterception(trip, Ports[from]);
            }
            else
            {
                var division = Divisions.Find(d => d.Id == id);
                division.Port = division.Fleet = -1;
                RemoveEmptyFleets();
                foreach (var h in Hulls.Where(h => h.Division == id))
                {
                    if (h.RepairDaysLeft > 0) h.Division = -1;
                    else h.Port = -1;
                }
            }
            return true;
        }

        public bool Transfer(Division d, int to) =>
            d.Port >= 0
            && d.Port != to
            && MayStation(d.Country,Ports[to].Owner)
            && CanDepart(Hulls.Where(h => h.Division == d.Id))
            && Sail(d.Country, d.Id, false, d.Port, to);

        public bool TransferShip(Hull ship, int to)
        {
            if (!ship.Ready || ship.Port < 0 || ship.Port == to || !MayStation(ship.Country,Ports[to].Owner))
                return false;
            if (!StartTrip(new Transit { Country = ship.Country, Unit = ship.Id, IndependentShip = true,
                Origin = ship.Port, Destination = to }))
                return false;
            Detach(ship);
            ship.Port = -1;
            return true;
        }

        public bool StationCorps(Marines c, int to, bool staging = false)
        {
            if (
                c.Port < 0
                || c.Fighting || Defending(c)
                || !MayStation(c.Country,Ports[to].Owner)
                || c.Port == to
                || !CanRiskTransport(c, to, staging)
            )
                return false;
            if (!Sail(c.Country, c.Id, true, c.Port, to))
                return false;
            ResetOrders(c);
            return true;
        }

        internal bool HasTroops(Marines c) =>
            Regiments.Any(r => r.Corps == c.Id && r.RecruitDaysLeft == 0);

        internal bool CanPrepareAt(int country, int host, int target) => country != target
            && (host == country ? (War(country,target) || CanDeclare(country,target)) : MayLaunch(country,host,target));

        internal bool CanPrepare(Marines c, int to) => c.Port >= 0 && !c.Fighting && !Defending(c)
            && HasTroops(c) && Assigned(Duty.Marines, c.Id) != null
            && Ports[c.Port].Neighbors.Contains(Ports[to])
            && CanPrepareAt(c.Country, Ports[c.Port].Owner, Ports[to].Owner);

        public bool Prepare(Marines c, int to)
        {
            if (!CanPrepare(c, to)) return false;
            if (c.Target != to)
            {
                c.Target = to;
                c.Origin = c.Port;
                c.Prepared = 0;
            }
            return true;
        }

        public bool CanReorganize(Regiment r) =>
            r.Port >= 0
            && r.RecruitDaysLeft == 0
            && !Engaged(r);

        public bool CanBoard(Regiment r, Marines c) =>
            CanReorganize(r) && r.Country == c.Country && r.Port == c.Port && !c.Fighting;

        internal bool CanOrderForce(Marines force) =>
            force.Country == Player && force.Port >= 0 && !force.Fighting && !Defending(force);

        internal bool CanSplitForce(Marines force, out List<Regiment> members)
        {
            members = null;
            if (force == null || !Corps.Contains(force) || !CanOrderForce(force)) return false;
            members = Regiments.Where(r => r.Corps == force.Id).ToList();
            return members.Count >= 2 && members.All(r => CanBoard(r, force));
        }

        internal Marines SplitForce(Marines force)
        {
            if (!CanSplitForce(force, out var members)) return null;
            var created = CreateCorps(force.Port, force.Country);
            // Keep the first regiment, the commander and any invasion preparations in the original force.
            for (int i = (members.Count + 1) / 2; i < members.Count; i++)
                JoinCorps(members[i], created);
            return created;
        }

        internal bool MergeForces(Marines source, Marines target)
        {
            if (source == target || source.Port != target.Port || !CanOrderForce(source) || !CanOrderForce(target)
                || !Corps.Contains(source) || !Corps.Contains(target)) return false;
            var members = Regiments.Where(r => r.Corps == source.Id).ToList();
            if (members.Any(r => !CanBoard(r, target))) return false;
            if (Assigned(Duty.Marines, target.Id) == null && Assigned(Duty.Marines, source.Id) is Officer officer)
                officer.Seat = target.Id;
            foreach (var r in members) JoinCorps(r, target);
            return DisbandEmptyCorps(source);
        }

        internal void CancelPreparation(Marines force)
        {
            if (CanOrderForce(force) && force.Target >= 0) ResetOrders(force);
        }

        public void JoinCorps(Regiment r, Marines destination)
        {
            if (destination == null ? !CanReorganize(r) : !CanBoard(r, destination)) return;
            var previous = Corps.Find(c => c.Id == r.Corps);
            r.Corps = destination?.Id ?? -1;
            if (previous != null && previous.Target >= 0 && !HasTroops(previous))
                ResetOrders(previous);
        }

        static void ResetOrders(Marines c)
        {
            c.Prepared = 0;
            c.Origin = -1;
            c.Target = -1;
            c.Fighting = false;
        }

        void StandDown(Marines corps)
        {
            var trip = Trips.Find(t => t.Army && t.Unit == corps.Id);
            int from = corps.Port >= 0 ? corps.Port : trip?.Destination ?? corps.Origin;
            if (trip?.InterceptionId > 0) CancelBattles(e => e.Id == trip.InterceptionId);
            if (trip != null) Trips.Remove(trip);
            ResetOrders(corps);
            int destination = from >= 0 && Ports[from].Owner == corps.Country ? from :
                from >= 0 ? RepatriationPort(Ports[from], corps.Country) : -1;
            if (destination < 0) { LoseCorps(corps); return; }
            RepatriateArmy(corps.Country, corps.Id, true, from, destination);
        }

        internal bool CanDisbandEmptyCorps(Marines c) => c != null && c.Country == Player && c.Port >= 0
            && Corps.Contains(c) && !Regiments.Any(r => r.Corps == c.Id);

        internal bool DisbandEmptyCorps(Marines c)
        {
            if (!CanDisbandEmptyCorps(c)) return false;
            LoseCorps(c);
            return true;
        }

        void LoseCorps(Marines c)
        {
            foreach (var r in Regiments.Where(r => r.Corps == c.Id).ToArray())
            {
                Free(Duty.Colonel, r.Id);
                Regiments.Remove(r);
            }
            Free(Duty.Marines, c.Id);
            Corps.Remove(c);
            var convoy = Trips.Find(t => t.Army && t.Unit == c.Id);
            if (convoy?.InterceptionId > 0) CancelBattles(e => e.Id == convoy.InterceptionId);
            Trips.RemoveAll(t => t.Army && t.Unit == c.Id);
        }

        void Free(Duty duty, int seat)
        {
            var o = Assigned(duty, seat);
            if (o != null)
                o.Duty = Duty.Reserve;
        }

        void Withdraw(Marines c)
        {
            foreach (var unit in Regiments.Where(r => r.Corps == c.Id))
            {
                unit.Position = LandPosition.Reserve;
                unit.LandingDays = 0;
            }
            var trip = Trips.Find(t => t.Army && t.Unit == c.Id);
            var returnPort = c.Fighting && c.Port >= 0 ? Nearest(c.Port, c.Country) : c.Origin;
            if (c.Port == returnPort && c.Port >= 0)
            {
                ResetOrders(c);
                return;
            }
            if (returnPort < 0 || !MayStation(c.Country,Ports[returnPort].Owner))
            {
                LoseCorps(c);
                return;
            }
            var pos = trip?.Position;
            if (trip != null)
                Trips.Remove(trip);
            var from = c.Port >= 0 ? c.Port : returnPort;
            ResetOrders(c);
            if (!Sail(c.Country, c.Id, true, from, returnPort, true, pos))
                LoseCorps(c);
        }

        internal int Nearest(int from, int country)
        {
            double best = double.PositiveInfinity;
            int result = -1;
            foreach (
                var p in Ports
                    .Where(p => p.Owner == country)
                    .OrderBy(p => WorldSeaChart.Miles(Ports[from].Entrance, p.Entrance))
            )
            {
                if (WorldSeaChart.Miles(Ports[from].Entrance, p.Entrance) >= best)
                    break;
                var path = Route(from, p.Id);
                if (path == null)
                    continue;
                var at = Ports[from].Entrance;
                double distance = 0;
                foreach (var point in path)
                {
                    distance += WorldSeaChart.Miles(at, point);
                    at = point;
                }
                if (distance < best)
                {
                    best = distance;
                    result = p.Id;
                }
            }
            return result;
        }

        void MoveUnits()
        {
            foreach (var t in Trips.ToArray())
            {
                if (!Trips.Contains(t) || t.InterceptionId != 0 && Battles.Any(e => e.Id == t.InterceptionId)) continue;
                bool convoy = t.Army || t.SingleRegiment;
                if (!t.Advance(120, convoy ? CheckPassage : null))
                    continue;
                var p = Ports[t.Destination];
                if (convoy && CheckInterception(t, p) && (!Trips.Contains(t) || t.InterceptionId != 0)) continue;
                var arrivingCorps = t.Army ? Corps.Find(c => c.Id == t.Unit) : null;
                bool canLand = arrivingCorps != null && arrivingCorps.Target == p.Id && War(t.Country, p.Owner)
                    && Assigned(Duty.Marines, arrivingCorps.Id) != null;
                // A second invader waits offshore until the port's current battle ends.
                if (canLand && Landings.Any(l => l.Port == p.Id && l.Attacker != t.Country)) continue;
                Trips.Remove(t);
                if (t.WholeFleet)
                    ArriveFleet(Fleets.Find(f => f.Id == t.Unit), p);
                else if (t.SingleRegiment)
                {
                    var r = Regiments.Find(x => x.Id == t.Unit);
                    r.Port = p.Id;
                    if (!MayStation(r.Country,p.Owner))
                    {
                        int refuge = Nearest(p.Id, r.Country);
                        if (refuge < 0 || !TransferRegiment(r, refuge, retreat: true))
                        {
                            Free(Duty.Colonel, r.Id);
                            Regiments.Remove(r);
                        }
                    }
                }
                else if (t.Army)
                {
                    var c = arrivingCorps;
                    c.Port = p.Id;
                    foreach (var r in Regiments.Where(r => r.Corps == c.Id))
                        r.Port = p.Id;
                    if (MayStation(c.Country,p.Owner))
                    {
                        ResetOrders(c);
                        continue;
                    }
                    if (canLand)
                    {
                        c.Fighting = true;
                        foreach (var r in Regiments.Where(r => r.Corps == c.Id))
                        {
                            r.Position = LandPosition.Landing;
                            r.LandingDays = 3;
                        }
                        if (!Landings.Any(l => l.Port == p.Id))
                        {
                            var landing = new Landing { Port = p.Id, Attacker = c.Country };
                            landing.SetUpGarrisons(p.Owner);
                            // Arrivals precede the day's recovery tick.
                            ClearEndedBombardment(p);
                            foreach (var g in landing.Garrisons) ApplyBombardment(g, p.BombardmentExposure);
                            Landings.Add(landing);
                            LandingStarted?.Invoke(c.Country, p.Owner);
                            if (p.Owner == Player)
                                Notify("Enemy landing", F($"{Nations[c.Country].DisplayName} is landing troops at {p.DisplayName}."));
                        }
                    }
                    else
                    {
                        int to = Nearest(p.Id, c.Country);
                        ResetOrders(c);
                        if (to < 0 || !Sail(c.Country, c.Id, true, p.Id, to, true))
                            LoseCorps(c);
                    }
                }
                else if (t.IndependentShip)
                {
                    var ship = Hulls.Find(h => h.Id == t.Unit);
                    ship.Port = p.Id;
                    if (!MayStation(ship.Country,p.Owner))
                    {
                        int refuge = Nearest(p.Id, ship.Country);
                        if (refuge < 0 || !TransferShip(ship, refuge))
                            Sink(ship);
                    }
                }
                else
                {
                    var d = Divisions.Find(x => x.Id == t.Unit);
                    d.Port = p.Id;
                    foreach (var h in Hulls.Where(h => h.Division == d.Id))
                        h.Port = p.Id;
                    if (!MayStation(d.Country,p.Owner))
                    {
                        int to = Nearest(p.Id, d.Country);
                        if (to < 0 || !Transfer(d, to))
                        {
                            foreach (var h in Hulls.Where(h => h.Division == d.Id).ToArray())
                                Sink(h);
                            CleanDivisions();
                        }
                    }
                }
            }
        }

        static readonly double[] FireBonus = { .10, .25, .50, 1, 2 };

        internal sealed class ArmyAssessment
        {
            public int Country, Width = 5;
            public List<Officer> Commanders;
            public Officer Commander => Commanders.FirstOrDefault();
            public int Rank => Commander?.Levels[(int)Skill.LandOperational] ?? -1;
            public readonly List<(Regiment unit, Officer colonel, double fire, double protection)> Troops = new();
            public double AvailableFirepower => Troops.Where(t => t.unit.Men > 0 && t.unit.Organization > 0
                && (t.unit.Position == LandPosition.Frontline || t.unit.Position == LandPosition.Reserve)).Sum(t => t.fire);
            public bool Broken => Troops.All(t => t.unit.Men <= 0 || t.unit.Organization <= 0
                || t.unit.Position == LandPosition.Withdrawn);
        }

        internal sealed class LandAssessment
        {
            public ArmyAssessment Attack, Defense;
            public List<Marines> Invasion;
            public double TargetControl, DepartureControl;
            public (double friendly, double enemy) AvailableStrength(int country)
            {
                double attack = Attack.AvailableFirepower * (Supplied ? 1 : .1);
                double defense = Defense.AvailableFirepower;
                return country == Attack.Country ? (attack,defense) : (defense,attack);
            }
            public bool Supplied => TargetControl >= .75 && DepartureControl >= .75;
        }

        ArmyAssessment AssessArmy(int port, int country, List<Marines> forces, Landing landing = null, double fireFactor = 1)
        {
            var side = new ArmyAssessment
            {
                Country = country,
                Commanders = forces.Where(c => Regiments.Any(r => r.Corps == c.Id && r.Men > 0
                        && r.Position != LandPosition.Withdrawn && r.RecruitDaysLeft == 0))
                    .Select(c => Assigned(Duty.Marines, c.Id)).Where(o => o != null)
                    .OrderByDescending(o => o.Levels[(int)Skill.LandOperational]).ThenByDescending(o => o.Seniority).ToList()
            };
            var troops = Regiments.Where(r => r.Port == port && r.Country == country && r.RecruitDaysLeft == 0);
            if (landing != null) troops = troops.Concat(landing.Garrisons.Where(r => r.Men > 0));
            foreach (var r in troops)
            {
                var colonel = landing != null && (r == landing.Garrison || r == landing.SecondGarrison) ? null : Assigned(Duty.Colonel, r.Id);
                int rank = colonel?.Levels[(int)Skill.LandTactical] ?? -1;
                double fire = 1 + (rank < 0 ? 0 : FireBonus[rank]) + (side.Rank < 0 ? 0 : FireBonus[side.Rank] * .1);
                double reduction = .05 * (rank + 1) + .005 * (side.Rank + 1);
                side.Troops.Add((r, colonel, fire * r.Men / Regiment.Establishment * fireFactor, reduction));
            }
            return side;
        }

        internal LandAssessment AssessLanding(Landing l)
        {
            var p = Ports[l.Port];
            var invasion = Corps.Where(c => c.Fighting && c.Port == p.Id && c.Country == l.Attacker).ToList();
            if (invasion.Count == 0) return null;
            var attack = AssessArmy(p.Id, l.Attacker, invasion, fireFactor: LandingFireFactor(l));
            var defense = AssessArmy(p.Id, p.Owner, Corps.Where(c => c.Port == p.Id && c.Country == p.Owner).ToList(), l);
            int gap = attack.Rank - defense.Rank;
            attack.Width -= Math.Max(0, -gap / 2);
            defense.Width -= Math.Max(0, gap / 2);
            double Control(ChartPort q) => Share(q.Id, l.Attacker, p.Owner);
            return new LandAssessment
            {
                Attack = attack, Defense = defense, Invasion = invasion,
                TargetControl = Control(p),
                DepartureControl = invasion.Select(c => Ports[c.Origin])
                    .Where(q => MayLaunch(l.Attacker,q.Owner,p.Owner)).Select(Control).DefaultIfEmpty(0).Max()
            };
        }

        static void FillFront(ArmyAssessment side)
        {
            int occupied = 0;
            foreach (var t in side.Troops.OrderByDescending(t => t.unit.Position == LandPosition.Frontline)
                .ThenByDescending(t => t.fire).ThenBy(t => t.unit.Id))
            {
                if (t.unit.Organization <= 0) t.unit.Position = LandPosition.Withdrawn;
                if (t.unit.Position is LandPosition.Withdrawn or LandPosition.Landing) continue;
                t.unit.Position = occupied++ < side.Width ? LandPosition.Frontline : LandPosition.Reserve;
            }
        }

        // Project the same daily control decay and port/neighbor tonnage used by UpdateControl.
        bool CanRestoreSupply(Landing landing, LandAssessment battle)
        {
            const int horizon = 7;
            var target = Ports[landing.Port];
            int attacker = landing.Attacker, defender = target.Owner;
            bool Covers(int station, ChartPort sea) => station >= 0 &&
                (station == sea.Id || Ports[station].Neighbors.Contains(sea));
            int TravelDays(Vector2 start, IEnumerable<Vector2> path)
            {
                double miles = 0;
                foreach (var next in path)
                {
                    miles += WorldSeaChart.Miles(start, next);
                    start = next;
                }
                return Math.Max(1, (int)Math.Ceiling(miles / 120));
            }
            double Contribution(Fleet f) => Assigned(Duty.Fleet, f.Id) == null ? 0 :
                ShipsOf(f).Where(h => h.Ready && Assigned(Duty.Division, h.Division) != null).Sum(Tons);
            var traffic = new List<(int country, int from, int to, int eta, double tons)>();
            foreach (var trip in Trips.Where(t => t.WholeFleet && (t.Country == attacker || t.Country == defender)
                && MayStation(t.Country,Ports[t.Destination].Owner)))
            {
                var fleet = Fleets.Find(f => f.Id == trip.Unit);
                if (fleet != null) traffic.Add((trip.Country, -1, trip.Destination,
                    TravelDays(trip.Position, trip.Path.Skip(trip.Next)), Contribution(fleet)));
            }
            foreach (var origin in battle.Invasion.Select(c => Ports[c.Origin]).Distinct().Where(p => MayLaunch(attacker,p.Owner,defender)))
            {
                int initialCount = traffic.Count;
                // Zero shortfall on any one day means both waters meet the threshold together.
                double Shortfall(int deadline)
                {
                    double deficit = 0;
                    var seas = new[] { origin, target };
                    var own = seas.Select(p => p.Control[attacker]).ToArray();
                    var enemy = seas.Select(p => p.Control[defender]).ToArray();
                    for (int day = 1; day <= deadline; day++)
                    {
                        deficit = 0;
                        for (int i = 0; i < seas.Length; i++)
                        {
                            var sea = seas[i];
                            double a = sea.Input[attacker], b = sea.Input[defender];
                            foreach (var move in traffic)
                            {
                                double delta = Covers(move.from, sea) ? -move.tons : 0;
                                if (day >= move.eta && Covers(move.to, sea)) delta += move.tons;
                                if (move.country == attacker) a += delta;
                                else b += delta;
                            }
                            own[i] = .98 * own[i] + a;
                            enemy[i] = .98 * enemy[i] + b;
                            deficit += own[i] + enemy[i] <= 0 ? 1 : Math.Max(0, 3 * enemy[i] - own[i]);
                        }
                    }
                    return deficit;
                }
                if (Enumerable.Range(1, horizon).Any(day => Shortfall(day) == 0)) return true;
                var stations = Ports.Where(p => MayStation(attacker,p.Owner) && (Covers(p.Id, origin) || Covers(p.Id, target))).ToList();
                var options = new List<(Fleet fleet, int to, int eta, double tons)>();
                foreach (var fleet in Fleets.Where(f => f.Country == attacker && f.Port >= 0 &&
                    !(Covers(f.Port, origin) && Covers(f.Port, target)) && CanDepart(ShipsOf(f))))
                {
                    double tons = Contribution(fleet);
                    if (tons <= 0) continue;
                    foreach (var station in stations.Where(p => p.Id != fleet.Port))
                    {
                        var start = Ports[fleet.Port].Entrance;
                        if (WorldSeaChart.Miles(start, station.Entrance) > horizon * 120) continue;
                        var path = Route(fleet.Port, station.Id);
                        if (path == null || path.Count == 0) continue;
                        int eta = TravelDays(start, path);
                        if (eta <= horizon) options.Add((fleet, station.Id, eta, tons));
                    }
                }
                for (int deadline = horizon; deadline > 0; deadline--)
                {
                    var orders = new List<(Fleet fleet, int station)>();
                    var available = options.Where(x => x.eta <= deadline).ToList();
                    if (available.Count == 0) continue;
                    double shortfall = Shortfall(deadline);
                    while (shortfall > 0)
                    {
                        int best = -1;
                        for (int i = 0; i < available.Count; i++)
                        {
                            var move = available[i];
                            traffic.Add((attacker, move.fleet.Port, move.to, move.eta, move.tons));
                            double remaining = Shortfall(deadline);
                            traffic.RemoveAt(traffic.Count - 1);
                            if (remaining >= shortfall) continue;
                            shortfall = remaining;
                            best = i;
                            if (remaining == 0) break;
                        }
                        if (best < 0) break;
                        var chosen = available[best];
                        orders.Add((chosen.fleet, chosen.to));
                        traffic.Add((attacker, chosen.fleet.Port, chosen.to, chosen.eta, chosen.tons));
                        available.RemoveAll(x => x.fleet == chosen.fleet);
                    }
                    if (shortfall == 0)
                    {
                        foreach (var order in orders) TransferFleet(order.fleet, order.station);
                        RefreshContributions();
                        return true;
                    }
                    traffic.RemoveRange(initialCount, traffic.Count - initialCount);
                }
            }
            return false;
        }

        void FightDay(Landing landing, LandAssessment battle)
        {
            landing.Days++;
            FillFront(battle.Attack);
            FillFront(battle.Defense);
            var hits = new Dictionary<Regiment, double>();
            void Attack(ArmyAssessment side, ArmyAssessment enemy, double factor, List<int> participants)
            {
                foreach (var o in side.Commanders)
                {
                    if (!participants.Contains(o.Id)) participants.Add(o.Id);
                    o.Earn(Skill.LandOperational, 1);
                    o.Earn(Skill.LandStrategic, .1);
                    o.Earn(Skill.LandTactical, .1);
                }
                var targets = enemy.Troops.Where(t => t.unit.Position == LandPosition.Frontline).ToList();
                foreach (var t in side.Troops)
                {
                    t.unit.CombatDays++;
                    if (t.unit.Position != LandPosition.Frontline || targets.Count == 0) continue;
                    var target = Pick(targets);
                    hits.TryGetValue(target.unit, out double previous);
                    hits[target.unit] = previous + t.fire * factor * (1 - target.protection);
                    if (t.colonel == null) continue;
                    if (!participants.Contains(t.colonel.Id)) participants.Add(t.colonel.Id);
                    t.colonel.Earn(Skill.LandTactical, 1);
                    t.colonel.Earn(Skill.LandOperational, .1);
                }
            }
            Attack(battle.Attack, battle.Defense, battle.Supplied ? 1 : .1, landing.AttackingOfficers);
            Attack(battle.Defense, battle.Attack, 1, landing.DefendingOfficers);
            foreach (var entry in hits)
            {
                var r = entry.Key;
                r.Organization = Math.Max(0, r.Organization - entry.Value);
                r.CasualtyFraction += entry.Value * (.001 * Regiment.Establishment);
                int lost = (int)Math.Floor(r.CasualtyFraction + 1e-9);
                r.CasualtyFraction = Math.Max(0, r.CasualtyFraction - lost);
                r.Men = Math.Max(0, r.Men - lost);
                if (r.Men == 0 && r != landing.Garrison && r != landing.SecondGarrison)
                {
                    Free(Duty.Colonel, r.Id);
                    Regiments.Remove(r);
                }
                if (r.Organization == 0 || r.Men == 0) r.Position = LandPosition.Withdrawn;
            }
            if (battle.Supplied)
                foreach (var t in battle.Attack.Troops.Where(t => t.unit.Position == LandPosition.Landing))
                    if (--t.unit.LandingDays == 0) t.unit.Position = LandPosition.Reserve;
            if (battle.Attack.Broken) Retreat(landing, landing.Attacker);
            else if (battle.Defense.Broken) Retreat(landing, battle.Defense.Country);
        }

        public void Retreat(Landing landing, int country)
        {
            if (!Landings.Contains(landing)) return;
            var p = Ports[landing.Port];
            if (country != p.Owner && country != landing.Attacker) return;
            bool attackersWon = country == p.Owner;
            ObserveLanding(landing, AssessLanding(landing));
            FinishLanding(landing, attackersWon);
            var war = Conflict(landing.Attacker, p.Owner);
            double before = war == null ? 0 : WarPoints(war, landing.Attacker).occupation;
            if (attackersWon) Capture(p, landing.Attacker);
            else
            {
                foreach (var c in Corps.Where(c => c.Fighting && c.Port == p.Id && c.Country == country).ToArray())
                    Withdraw(c);
                Log(F($"{Nations[country].DisplayName} withdrew from {p.DisplayName}"));
            }
            double change = war == null ? 0 : WarPoints(war, landing.Attacker).occupation - before;
            PublishLandResult(landing, attackersWon, change);
        }

        void ObserveLanding(Landing landing, LandAssessment battle)
        {
            if (battle == null) return;
            landing.Sides ??= new List<LandSideReport>();
            if (landing.Sides.Count == 0)
            {
                // A battle already underway in an earlier save has no entry strengths.
                landing.PartialRecord = landing.Days > 0;
                landing.Sides.Add(new LandSideReport { Country = battle.Attack.Country, Attacking = true });
                landing.Sides.Add(new LandSideReport { Country = battle.Defense.Country });
            }
            void Observe(ArmyAssessment army, LandSideReport side)
            {
                if (army.Commander != null) side.Commander = army.Commander.Id;
                foreach (var troop in army.Troops)
                {
                    var r = troop.unit;
                    if (side.Units.Any(u => u.Id == r.Id)) continue;
                    side.Units.Add(new LandRegimentReport { Id = r.Id, Name = r.Name, InitialMen = r.Men });
                }
            }
            Observe(battle.Attack, landing.Sides[0]);
            Observe(battle.Defense, landing.Sides[1]);
        }

        void PublishLandResult(Landing landing, bool? attackersWon, double occupationChange = 0)
        {
            if (landing.Sides?.Count != 2) return;
            var port = Ports[landing.Port];
            foreach (var side in landing.Sides)
            {
                side.Outcome = !attackersWon.HasValue ? 0 : side.Attacking == attackersWon.Value ? 1 : -1;
                foreach (var unit in side.Units)
                {
                    // Count units lost during evacuation too. The temporary garrison disbands after battle.
                    var r = landing.Garrisons.FirstOrDefault(g => g.Id == unit.Id) ?? Regiments.Find(r => r.Id == unit.Id);
                    unit.Remaining = r?.Men ?? 0;
                }
            }
            string result = attackersWon == true ? F($"{Nations[landing.Attacker].DisplayName} captured {port.DisplayName}")
                : attackersWon == false ? F($"{port.Nation.DisplayName} held {port.DisplayName}")
                : F($"Fighting ended at {port.DisplayName}");
            string summary = F($"{result} · {landing.Days} days");
            if (occupationChange != 0)
                summary += "\n" + F($"Occupation points · {Nations[landing.Attacker].DisplayName} {occupationChange:+0.#;-0.#;0}");
            int losses = landing.Sides.Sum(side => side.Lost);
            summary += "\n" + F($"Total land losses · {losses:N0} men");
            if (landing.PartialRecord) summary += "\n" + L("Losses counted from the first recorded day.");
            Log(summary);
            if (landing.Sides.Any(side => side.Country == Player))
                Notices.Add(new CampaignNotice { Title = "Land battle result", Message = Journal[^1], LandSides = landing.Sides });
        }

        void FinishLanding(Landing landing, bool? attackersWon)
        {
            var port = Ports[landing.Port];
            void Record(List<int> officers, bool attacking)
            {
                string result = !attackersWon.HasValue ? L("Withdrawn") : attackersWon.Value == attacking ? L("Victory") : L("Defeat");
                string opponent = Nations[attacking ? port.Owner : landing.Attacker].DisplayName;
                foreach (var id in officers)
                    People.Find(o => o.Id == id)?.History.Add(
                        F($"{Date:yyyy-MM-dd} · {(attacking ? L("Assault on") : L("Defense of"))} {port.DisplayName} vs {opponent} · {result}"));
            }
            Record(landing.AttackingOfficers, true);
            Record(landing.DefendingOfficers, false);
            foreach (var r in Regiments.Where(r => r.Port == port.Id && (r.Country == port.Owner || r.Country == landing.Attacker)))
            {
                r.Position = LandPosition.Reserve;
                r.LandingDays = 0;
            }
            Landings.Remove(landing);
        }

        void AdvanceLand()
        {
            foreach (
                var c in Corps.Where(c => c.Port >= 0 && c.Target >= 0 && !c.Fighting && !Defending(c)).ToArray()
            )
            {
                var p = Ports[c.Target];
                if (c.Country == p.Owner)
                {
                    ResetOrders(c);
                    continue;
                }
                if (Assigned(Duty.Marines, c.Id) == null || !HasTroops(c))
                    continue;
                c.Prepared = Math.Min(30, c.Prepared + 1);
                if (
                    c.Prepared == 30
                    && MayLaunch(c.Country,Ports[c.Port].Owner,p.Owner)
                    && Share(c.Port, c.Country, p.Owner) > .75
                    && Share(c.Target, c.Country, p.Owner) > .75
                    && CanRiskTransport(c, c.Target, staging: true)
                )
                    Sail(c.Country, c.Id, true, c.Port, c.Target);
            }
            foreach (var l in Landings.ToArray())
            {
                if (!Landings.Contains(l))
                    continue;
                var p = Ports[l.Port];
                var balance = AssessLanding(l);
                if (balance == null)
                {
                    FinishLanding(l, null);
                    PublishLandResult(l, null);
                    continue;
                }
                ObserveLanding(l, balance);
                if (!balance.Supplied && l.Attacker != Player && !CanRestoreSupply(l, balance))
                {
                    Retreat(l, l.Attacker);
                    continue;
                }
                FightDay(l, balance);
            }
        }

        void Capture(ChartPort p, int victor)
        {
            int loser = p.Owner;
            p.Owner = victor;
            p.ClearBombardment();
            p.Nation = Nations[victor];
            int refuge = Nearest(p.Id, loser);
            foreach (
                var h in Hulls
                    .Where(h => h.Port == p.Id && h.Country == loser && !h.Ready)
                    .ToArray()
            )
            {
                Free(Duty.Captain, h.Id);
                if (Hulls.Any(other => other.Country == victor && other.Name == h.Name))
                    h.Name = NewShipName(h, victor);
                Recrew(h, victor);
                h.Country = victor;
                h.Division = -1;
            }
            CleanDivisions();
            foreach (var f in Fleets.Where(f => f.Country == loser && f.Port == p.Id).ToArray())
                ArriveFleet(f, p);
            foreach (var d in Divisions.Where(d => d.Port == p.Id && d.Country == loser).ToArray())
            {
                if (refuge < 0 || !Sail(loser, d.Id, false, p.Id, refuge, true))
                    foreach (var h in Hulls.Where(h => h.Division == d.Id).ToArray())
                        Sink(h);
            }
            foreach (var ship in Hulls.Where(h => h.Port == p.Id && h.Country == loser && h.Division < 0).ToArray())
                if (refuge < 0 || !TransferShip(ship, refuge))
                    Sink(ship);
            foreach (
                var r in Regiments.Where(r =>
                    r.Port == p.Id && r.Country == loser && r.RecruitDaysLeft > 0
                )
            )
            {
                if (Regiments.Any(other => other.Country == victor && other.Name == r.Name))
                    r.Name = NewRegimentName(victor);
                r.Country = victor;
                r.Corps = -1;
            }
            var reserves = Regiments
                .Where(r => r.Port == p.Id && r.Country == loser && r.Corps < 0)
                .ToList();
            if (reserves.Count > 0)
            {
                var evac = CreateCorps(p.Id, loser);
                foreach (var r in reserves)
                    r.Corps = evac.Id;
            }
            foreach (var c in Corps.Where(c => c.Port == p.Id).ToArray())
            {
                if (c.Country == victor)
                {
                    ResetOrders(c);
                    continue;
                }
                if (c.Country != loser) continue;
                ResetOrders(c);
                if (refuge < 0 || !Sail(loser, c.Id, true, p.Id, refuge, true))
                    LoseCorps(c);
            }
            CleanDivisions();
            Log(F($"{Nations[victor].DisplayName} captured {p.DisplayName}"));
            RelocateGuests(p);
            RelocateCapital(loser);
            if (p.Sovereign != victor && !War(p.Sovereign, victor))
                RestorePorts(new List<ChartPort> { p });
        }

        void EliminateNation(int loser)
        {
            var attackers = Corps.Where(c => c.Country != loser && c.Target >= 0 && Ports[c.Target].Owner == loser).ToArray();
            foreach (var war in Conflicts.Where(w => w.Member(loser)).ToArray()) RemoveBelligerent(war,loser);
            foreach (var n in Nations.Where(n => n.Overlord == loser)) n.Overlord = -1;
            Nations[loser].Overlord = -1;
            Relations.RemoveAll(r => r.From == loser || r.To == loser);
            Requests.RemoveAll(r => !Eligible(r));
            RestorePorts(Ports.Where(p => p.Owner == loser).ToList());
            foreach (var corps in attackers.Where(Corps.Contains)) StandDown(corps);
            foreach (var h in Hulls.Where(h => h.Country == loser).ToArray())
                Sink(h);
            foreach (var c in Corps.Where(c => c.Country == loser).ToArray())
                LoseCorps(c);
            Regiments.RemoveAll(r => r.Country == loser);
            ResettleDisplacedOfficers(loser);
            foreach (var prisoner in People.Where(o => o.Captor == loser))
                prisoner.Captor = -1;
            Trips.RemoveAll(t => t.Country == loser);
            CleanDivisions();
            Log(Nations[loser].DisplayName + L(" was eliminated."));
        }

        void ResettleDisplacedOfficers(int? defeated = null)
        {
            var survivors = Ports.Select(p => p.Sovereign).Distinct().ToList();
            if (survivors.Count == 0) return;
            var joined = new List<(int id, string message)>();
            foreach (var o in People.Where(o => o.Captor < 0
                && (defeated.HasValue ? o.Country == defeated.Value : !survivors.Contains(o.Country))))
            {
                int former = o.Country;
                o.Country = Pick(survivors);
                o.Duty = Duty.Reserve;
                o.Seat = 0;
                if (o.Country == Player) joined.Add((o.Id, F($"{o.Name} from {Nations[former].DisplayName} joined your country.")));
            }
            NotifyArrivals("Displaced officers joined your country", joined);
        }
    }
}
