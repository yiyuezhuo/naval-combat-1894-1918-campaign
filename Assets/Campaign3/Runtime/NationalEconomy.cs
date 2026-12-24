using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombatCore;

namespace Campaign3
{
    [Serializable]
    internal sealed class DesignSlot
    {
        public int Number;
        public ShipType Type;
        public int DaysWorked;
        public int Secret = -1;
    }

    // JsonUtility reads these pre-v7 field names from the same ordered arrays as NationalState.
    [Serializable]
    internal sealed class LegacyProduction
    {
        [Serializable] public sealed class ShipWork { public double BuildWork; public int Repair; }
        [Serializable] public sealed class RecruitWork { public int BuildMonths; }
        [Serializable] public sealed class DesignWork { public int Months; }
        [Serializable] public sealed class CountryWork { public List<DesignWork> Slots; }
        public List<ShipWork> Hulls;
        public List<RecruitWork> Regiments;
        public List<CountryWork> Nations;

        public void RestoreWork(NationalState state)
        {
            const int days = NationalState.WorkMonthDays;
            for (int i = 0; i < state.Hulls.Count; i++)
            {
                state.Hulls[i].BuildDaysLeft = Hulls[i].BuildWork * days;
                state.Hulls[i].RepairDaysLeft = Hulls[i].Repair * days;
            }
            for (int i = 0; i < state.Regiments.Count; i++)
                state.Regiments[i].RecruitDaysLeft = Regiments[i].BuildMonths * days;
            for (int i = 0; i < state.Nations.Count; i++)
                for (int j = 0; j < state.Nations[i].Slots.Count; j++)
                    state.Nations[i].Slots[j].DaysWorked = Nations[i].Slots[j].Months * days;
        }
    }

    internal enum Incident
    {
        Rescue,
        Raid,
        FriendlyMine,
        EnemyMine,
        Boom,
        Slump,
        Coup,
        Faction,
        Border,
    }

    [Serializable]
    internal sealed class NationalEvent
    {
        public Incident Kind;
        public int Nation,
            Subject,
            Rival;
        public double Cost;
        public string Result;
        public int PriorCommander;
    }

    [Serializable]
    internal class OperatingCosts
    {
        public double ShipUpkeep, Repairs, Shipbuilding, RegimentBuilding, ArmyUpkeep, Research;
        public void Add(OperatingCosts other, double scale = 1)
        {
            ShipUpkeep += other.ShipUpkeep * scale;
            Repairs += other.Repairs * scale;
            Shipbuilding += other.Shipbuilding * scale;
            RegimentBuilding += other.RegimentBuilding * scale;
            ArmyUpkeep += other.ArmyUpkeep * scale;
            Research += other.Research * scale;
        }
    }

    internal sealed class MonthlyBudget : OperatingCosts
    {
        public DateTime Settlement;
        public int Ports, Years;
        public double Base, EventFactor, YardFactor, ArmyFactor, DesignFactor;
        public double ReparationsIn, ReparationsOut, TributeIn, TributeOut;
        public double PortIncome => Base * EventFactor * (1 + .01 * Years);
        public double Income => PortIncome + ReparationsIn + TributeIn;
        public double Expenses => ShipUpkeep + Repairs + Shipbuilding + RegimentBuilding + ArmyUpkeep + Research + ReparationsOut + TributeOut;
        public double Net => Income - Expenses;
    }

    internal sealed partial class NationalState
    {
        public const int DesignSlotLimit = 3;
        internal const double BombardmentThreshold = .15;
        public const int WorkMonthDays = 30, DesignDays = 4 * WorkMonthDays, RecruitDays = 3 * WorkMonthDays;
        public const int RegimentCombatUpkeepMultiplier = 2;
        public static int BaseBuildDays(double tons) => BuildMonths(tons) * WorkMonthDays;
        static int WholeDays(double days) => (int)Math.Ceiling(Math.Max(0, days - 1e-8));
        public int BuildDays(double work, int country) => WholeDays(work * YardFactor(country));
        public int ShipDaysLeft(Hull h) => h.BuildDaysLeft > 0 ? BuildDays(h.BuildDaysLeft, h.Country) : h.RepairDaysLeft;
        public double ShipWorkProgress(Hull h) => h.AwaitingCommission ? 1 : h.BuildDaysLeft > 0
            ? 1 - h.BuildDaysLeft / BaseBuildDays(Tons(h))
            : 1 - (double)h.RepairDaysLeft / Math.Max(1, h.RepairDurationDays);
        public string ShipWorkStatus(Hull h) => h.AwaitingCommission
            ? L("Commissioning held by treaty") : !h.InYard ? F($"Undercrewed · {h.Crew:N0}/{h.Complement:N0}") :
            F($"{(h.BuildDaysLeft > 0 ? L("Building") : L("Repairing"))} · {Math.Floor(100 * ShipWorkProgress(h) + 1e-8):0}% · Due {Date.AddDays(ShipDaysLeft(h)):yyyy-MM-dd}");
        public static int BuildMonths(double tons) =>
            tons switch
            {
                < 300 => 6,
                < 500 => 8,
                < 700 => 10,
                < 1000 => 12,
                < 3000 => 18,
                < 8000 => 24,
                < 14000 => 30,
                _ => 36,
            };

        static int RepairMonths(double tons, double damage) =>
            damage <= 0 ? 0
            : tons < 1000 || damage < .1 ? 1
            : tons < 4000 || damage < .3 ? 2
            : tons < 8000 || damage < .6 ? 3
            : 4;

        MonthlyBudget PortRevenue(ChartNation n, DateTime settlement)
        {
            var start = Epoch.AddDays(StartDay);
            int years = settlement.Year - start.Year;
            return new MonthlyBudget {
                Settlement = settlement,
                Base = Ports.Where(p => p.Owner == n.Id).Sum(p => p.FundIncome * p.OccupationFactor),
                EventFactor = 1 + (n.Boom > 0 ? .1 : 0) - (n.Slump > 0 ? .1 : 0),
                Ports = Ports.Count(p => p.Owner == n.Id),
                Years = settlement < start.AddYears(years) ? years - 1 : years,
            };
        }

        MonthlyBudget Revenue(ChartNation n, DateTime settlement)
        {
            var b = PortRevenue(n, settlement);
            const double tributeRate = .25;
            if (n.Overlord >= 0)
                b.TributeOut = b.PortIncome * tributeRate;
            foreach (var subject in Nations.Where(subject => subject.Overlord == n.Id))
                b.TributeIn += PortRevenue(subject, settlement).PortIncome * tributeRate;
            foreach (var t in Treaties.Where(t => (t.A == n.Id || t.B == n.Id) && PaymentDue(t, settlement)))
            {
                double amount = PortRevenue(Nations[t.Payer], settlement).PortIncome * t.Percent / 100;
                if (t.Payer == n.Id) b.ReparationsOut += amount;
                else b.ReparationsIn += amount;
            }
            return b;
        }

        public double ManpowerIncome(int country) => Ports.Where(p => p.Owner == country)
            .Sum(p => p.ManpowerIncome * p.OccupationFactor);

        internal static double MonthlyManpowerGain(double reserve, double income) =>
            Math.Clamp(income * 120 - reserve, 0, income);

        internal double BombardmentIntensity(ChartPort port, int country) =>
            Math.Max(0, 1 - LocalControl(port, country) / BombardmentThreshold);

        void ClearEndedBombardment(ChartPort port)
        {
            if ((port.ConsecutiveBombardmentDays > 0 || port.BombardmentExposure > 0) &&
                BombardmentIntensity(port, port.Owner) == 0)
                port.ClearBombardment();
        }

        void RecoverPersonnel()
        {
            var exposure = new Dictionary<(int port, int country), double>();
            double Blockade(int port, int country)
            {
                if (port < 0) return 0;
                if (!exposure.TryGetValue((port, country), out double value))
                    exposure[(port,country)] = value = BombardmentIntensity(Ports[port], country);
                return value;
            }
            foreach (var port in Ports)
            {
                double daily = Blockade(port.Id, port.Owner);
                if (daily <= 0)
                {
                    port.ClearBombardment();
                    continue;
                }
                port.ConsecutiveBombardmentDays++;
                port.BombardmentExposure += daily;
                var landing = Landings.Find(l => l.Port == port.Id);
                if (landing != null)
                    foreach (var unit in landing.Garrisons) ApplyBombardment(unit, daily);
            }
            foreach (var r in Regiments.ToArray())
            {
                double daily = Blockade(r.Port, r.Country);
                if (daily > 0)
                {
                    ApplyBombardment(r, daily);
                    if (r.Men == 0) { Free(Duty.Colonel, r.Id); Regiments.Remove(r); }
                    continue;
                }
                if (r.RecruitDaysLeft != 0 || r.CombatDays != 0 || Engaged(r)) continue;
                r.Organization = Math.Min(100, r.Organization + 3);
                int need = Math.Min(Regiment.Establishment / 100, Regiment.Establishment - r.Men);
                var n = Nations[r.Country];
                if (n.Manpower < need) continue;
                n.Manpower -= need;
                r.Men += need;
            }
            foreach (var h in Hulls.Where(h => h.Crew < h.Complement && h.Port >= 0
                && Ports[h.Port].Owner == h.Country && h.BuildDaysLeft <= 0))
            {
                double allowance = h.Complement * .01 + h.ReplacementFraction;
                int whole = (int)Math.Floor(allowance + 1e-9);
                int need = Math.Min(h.Complement - h.Crew, whole);
                if (Nations[h.Country].Manpower < need) continue;
                h.ReplacementFraction = Math.Max(0, allowance - whole);
                Nations[h.Country].Manpower -= need;
                h.Crew += need;
                if (h.Crew == h.Complement) h.ReplacementFraction = 0;
            }
        }

        internal bool ReleaseShip(Hull h) => ReleaseShips(new[] { h });

        internal bool ReleaseShips(IReadOnlyList<Hull> ships)
        {
            if (ships.Count == 0 || ships.Distinct().Count() != ships.Count ||
                ships.Any(h => !Hulls.Contains(h) || h.Port < 0 || Ports[h.Port].Owner != h.Country)) return false;
            foreach (var h in ships)
            {
                Nations[h.Country].Manpower += h.Crew;
                Sink(h);
            }
            CleanDivisions();
            return true;
        }

        internal bool ReleaseRegiment(Regiment r)
        {
            if (!Regiments.Contains(r) || r.Port < 0 || Ports[r.Port].Owner != r.Country || Engaged(r)) return false;
            if (r.Corps >= 0) JoinCorps(r, null);
            Nations[r.Country].Manpower += r.Men;
            Free(Duty.Colonel, r.Id);
            Regiments.Remove(r);
            return true;
        }

        void Recrew(Hull ship, int country)
        {
            Nations[ship.Country].Manpower += ship.Crew;
            ship.Crew = Math.Min(ship.Complement, (int)Nations[country].Manpower);
            Nations[country].Manpower -= ship.Crew;
            ship.ReplacementFraction = 0;
        }

        public double Income(ChartNation n) => Revenue(n, Date).Income;

        public double YardFactor(int id) =>
            Assigned(Duty.Yard, id) == null
                ? 1.10
                : Level(Duty.Yard, id, Skill.NavalStrategic) switch
                {
                    0 => 1.05,
                    2 => .95,
                    3 => .925,
                    4 => .90,
                    _ => 1,
                };

        public double ResearchFactor(int id) =>
            Assigned(Duty.Design, id) == null
                ? 1.15
                : Level(Duty.Design, id, Skill.NavalStrategic) switch
                {
                    0 => 1.10,
                    2 => .90,
                    3 => .80,
                    4 => .70,
                    _ => 1,
                };

        public double ArmyFactor(int id) =>
            Level(Duty.Army, id, Skill.LandStrategic) switch
            {
                0 => 1.2,
                2 => .95,
                3 => .9,
                4 => .85,
                _ => 1,
            };

        public double PrisonerRecruitmentChance(int captor, bool homeSurvives)
        {
            double factor = Level(Duty.Head, captor, Skill.Political) switch
            {
                0 => .5,
                2 => 1.25,
                3 => 1.5,
                4 => 1.75,
                _ => 1,
            };
            return (homeSurvives ? .01 : .10) * factor;
        }

        public Hull BuildShip(int port, int design)
        {
            var p = Ports[port];
            var n = Nations[p.Owner];
            if (
                !n.Designs.Contains(design)
                || !ShipRoom(n.Id, Library.Designs[design].Specification.displacementTons, true)
                || n.Manpower < Library.Designs[design].Specification.complementMen
                || n.Cash
                    < Library.Designs[design].Specification.GetPoint()
                        / BuildMonths(Library.Designs[design].Specification.displacementTons)
            )
                return null;
            var h = AddHull(p, design);
            n.Manpower -= h.Crew;
            h.BuildDaysLeft = BaseBuildDays(Tons(h));
            return h;
        }

        public bool BuildRegiment(int port)
        {
            var nation = Nations[Ports[port].Owner];
            if (!RegimentRoom(nation.Id,1,true) || nation.Cash < 10000d / 3 || nation.Manpower < Regiment.Establishment)
                return false;
            nation.Manpower -= Regiment.Establishment;
            AddRegiment(port, -1, RecruitDays);
            return true;
        }

        List<int> Candidates(ChartNation n, ShipType type, int? year = null) =>
            Library
                .Designs.Where(d =>
                    d.Specification.type == type
                    && InDesignWindow(d.Specification.referenceYear, year ?? Date.Year)
                    && !n.Designs.Contains(d.Id)
                    && !n.Slots.Any(s => s.Secret == d.Id)
                )
                .Select(d => d.Id)
                .ToList();

        public IEnumerable<ShipType> DesignTypes(ChartNation n) =>
            Library
                .Designs.Select(d => d.Specification.type)
                .Distinct()
                .Where(t => Candidates(n, t).Count > n.Slots.Count(s => s.Type == t && s.Secret < 0));

        public bool AddSlot(ChartNation n, ShipType type, int number = 0)
        {
            if (number == 0)
                number = Enumerable.Range(1, DesignSlotLimit).FirstOrDefault(i => !n.Slots.Any(s => s.Number == i));
            if (
                number < 1 || number > DesignSlotLimit || n.Slots.Any(s => s.Number == number)
                || Candidates(n, type).Count <= n.Slots.Count(s => s.Type == type && s.Secret < 0)
            )
                return false;
            n.Slots.Add(new DesignSlot { Number = number, Type = type });
            return true;
        }

        static DateTime NextSettlement(DateTime date) => new DateTime(date.Year, date.Month, 1).AddMonths(1);

        public MonthlyBudget Forecast(ChartNation n)
        {
            var settlement = NextSettlement(Date);
            var b = WorkBudget(n, settlement, (settlement - Date).Days, forecast: true);
            b.Add(n.Accrued);
            return b;
        }

        MonthlyBudget WorkBudget(ChartNation n, DateTime settlement, int days, bool forecast)
        {
            var b = Revenue(n, settlement);
            b.YardFactor = YardFactor(n.Id);
            b.ArmyFactor = ArmyFactor(n.Id);
            b.DesignFactor = ResearchFactor(n.Id);
            int calendarDays = (settlement - settlement.AddMonths(-1)).Days;
            foreach (var h in Hulls.Where(h => h.Country == n.Id))
            {
                double points = Points(h);
                double buildTime = h.AwaitingCommission ? 0 : Math.Min(days, h.BuildDaysLeft * b.YardFactor);
                int building = WholeDays(buildTime);
                int repairing = Math.Min(days - building, h.RepairDaysLeft);
                b.Shipbuilding += points * buildTime / BaseBuildDays(Tons(h));
                b.Repairs += points / 50 * 3 * repairing / calendarDays;
                b.ShipUpkeep += points / 50 * (days - building - repairing) / calendarDays;
            }
            foreach (var r in Regiments.Where(r => r.Country == n.Id))
            {
                int recruiting = Math.Min(days, Math.Max(0, r.RecruitDaysLeft - (r.RecruitDaysLeft > 0 && !RegimentRoom(n.Id,1) ? 1 : 0)));
                int serving = days - recruiting;
                b.RegimentBuilding += 10000d * recruiting / RecruitDays;
                bool fighting = forecast
                    ? Landings.Any(l => l.Port == r.Port && (l.Attacker == n.Id || Ports[l.Port].Owner == n.Id))
                    : r.CombatDays > 0;
                b.ArmyUpkeep += 200 * b.ArmyFactor * serving * (fighting ? RegimentCombatUpkeepMultiplier : 1) / calendarDays;
            }
            double slotDays = n.Slots.Where(s => s.Secret >= 0).Sum(s => Math.Min(days, DesignDays - s.DaysWorked));
            foreach (var group in n.Slots.Where(s => s.Secret < 0).GroupBy(s => s.Type))
            {
                int eligible = Candidates(n, group.Key, Date.AddDays(forecast ? 1 : 0).Year).Count;
                slotDays += group.Take(eligible).Sum(s => Math.Min(days, DesignDays - s.DaysWorked));
            }
            b.Research = b.Income * .05 * b.DesignFactor * slotDays / calendarDays;
            return b;
        }

        void AnnounceDesigns(List<int> designs)
        {
            if (designs.Count > 0)
                Notices.Add(new CampaignNotice { Title = "Ship class unlocked", UnlockedDesigns = designs });
        }

        void AdvanceProduction(DateTime previous)
        {
            var settlement = NextSettlement(previous);
            var completed = new List<string>();
            var recruited = new List<string>();
            var unlocked = new List<int>();
            foreach (var n in Nations.Where(n => Alive(n.Id)))
            {
                foreach (var slot in n.Slots.Where(s => s.Secret < 0).ToArray())
                {
                    var pool = Candidates(n, slot.Type);
                    if (pool.Count == 0) n.Slots.Remove(slot);
                    else slot.Secret = Pick(pool);
                }

                var cost = WorkBudget(n, settlement, 1, forecast: false);
                n.Accrued.Add(cost);
                foreach (var h in Hulls.Where(h => h.Country == n.Id && h.InYard))
                {
                    if (h.BuildDaysLeft > 0)
                    {
                        AdvanceShipbuilding(h, 1 / cost.YardFactor, completed);
                    }
                    else if (--h.RepairDaysLeft == 0)
                        h.Damage = 0;
                }
                foreach (var r in Regiments.Where(r => r.Country == n.Id))
                {
                    r.CombatDays = 0;
                    if (r.Port >= 0 && r.RecruitDaysLeft > 0 && (r.RecruitDaysLeft > 1 || RegimentRoom(n.Id,1)) && --r.RecruitDaysLeft == 0)
                    {
                        var c = Corps.FirstOrDefault(c => c.Country == n.Id && c.Port == r.Port && !c.Fighting)
                            ?? CreateCorps(r.Port,n.Id);
                        r.Corps = c.Id;
                        if (r.Country == Player)
                            recruited.Add($"{r.DisplayName} · {Ports[r.Port].DisplayName} · {c.DisplayName}");
                    }
                }
                foreach (var slot in n.Slots.ToArray())
                {
                    if (++slot.DaysWorked < DesignDays) continue;
                    n.Designs.Add(slot.Secret);
                    if (n.Id == Player) unlocked.Add(slot.Secret);
                    n.Slots.Remove(slot);
                    Log(F($"{n.DisplayName} unlocked {Library.Designs[slot.Secret].Specification.name.GetShortName()}"));
                }
            }
            AnnounceDesigns(unlocked);
            AnnounceCompletions(completed);
            if (recruited.Count > 0)
                Notify("Recruitment complete", F($"{recruited.Count} {(recruited.Count == 1 ? L("regiment") : L("regiments"))} entered service.\n") + string.Join("\n", recruited));
        }

        void AdvanceShipbuilding(Hull h, double work, List<string> completed)
        {
            if (!h.AwaitingCommission)
            {
                double remaining = h.BuildDaysLeft - work;
                if (remaining >= 1e-8)
                {
                    h.BuildDaysLeft = remaining;
                    return;
                }
            }
            if (!ShipRoom(h.Country,Tons(h)))
            {
                h.AwaitingCommission = true;
                h.BuildDaysLeft = 1;
                return;
            }
            h.AwaitingCommission = false;
            h.BuildDaysLeft = 0;
            if (h.Country == Player)
                completed.Add($"{h.Name} · {Spec(h).GetAcronym()} · {Ports[h.Port].DisplayName}");
        }

        void AnnounceCompletions(List<string> completed)
        {
            if (completed.Count > 0)
                Notify("Construction complete", F($"{completed.Count} {(completed.Count == 1 ? L("ship") : L("ships"))} entered service.\n") + string.Join("\n", completed));
        }

        void MigrateDailyWork()
        {
            foreach (var h in Hulls)
            {
                if (h.RepairDaysLeft > 0)
                    h.RepairDurationDays = Math.Max(h.RepairDaysLeft, RepairMonths(Tons(h), h.Damage) * WorkMonthDays);
            }
            foreach (var n in Nations)
            {
                // Earlier saves settled from a month-end snapshot and have no daily ledger.
                // Estimate the elapsed part of the open period from its saved units and contracts.
                n.Accrued = new OperatingCosts();
                int elapsed = Math.Min(Date.Day - 1, Day - StartDay);
                if (elapsed <= 0) continue;
                var settlement = NextSettlement(Date);
                var daily = WorkBudget(n, settlement, 1, forecast: false);
                daily.ArmyUpkeep = 0;
                n.Accrued.Add(daily, elapsed);
                foreach (var r in Regiments.Where(r => r.Country == n.Id && r.RecruitDaysLeft == 0))
                    n.Accrued.ArmyUpkeep += 200 * daily.ArmyFactor
                        * (elapsed + (RegimentCombatUpkeepMultiplier - 1) * Math.Min(elapsed, r.CombatDays)) / DateTime.DaysInMonth(Date.Year, Date.Month);
            }
            foreach (var r in Regiments) r.CombatDays = 0;
        }

        void Monthly()
        {
            // Price both ends before any payer's economic modifiers are decremented.
            var budgets = Nations.Where(n => Alive(n.Id)).ToDictionary(n => n, n => Revenue(n, Date));
            foreach (var (n, budget) in budgets)
            {
                budget.Add(n.Accrued);
                n.Accrued = new OperatingCosts();
                n.LastIncome = budget.Income;
                n.LastExpenses = budget.Expenses;
                n.Cash += budget.Net;
                double income = ManpowerIncome(n.Id);
                n.Manpower += MonthlyManpowerGain(n.Manpower, income);
                if (n.Cash < 0)
                    n.Prestige--;
                n.Boom = Math.Max(0, n.Boom - 1);
                n.Slump = Math.Max(0, n.Slump - 1);
                Assigned(Duty.Yard, n.Id)?.Earn(Skill.NavalStrategic, 10);
                Assigned(Duty.Design, n.Id)?.Earn(Skill.NavalStrategic, 10);
                Assigned(Duty.Army, n.Id)?.Earn(Skill.LandStrategic, 10);
                var head = Assigned(Duty.Head, n.Id);
                head?.Earn(Skill.LandStrategic, 1);
                head?.Earn(Skill.NavalStrategic, 1);
                head?.Earn(Skill.Political, 1);
            }
            var joined = new List<(int id, string message)>();
            foreach (var o in People.Where(o => o.Captor >= 0).ToArray())
            {
                if (!Alive(o.Captor))
                {
                    o.Captor = -1;
                    continue;
                }
                if (Roll() < PrisonerRecruitmentChance(o.Captor, Alive(o.Country)))
                {
                    if (o.Captor == Player)
                        joined.Add((o.Id, F($"{o.Name} from {Nations[o.Country].DisplayName} joined your country.")));
                    else
                        Log(o.Name + L(" changed allegiance."));
                    o.Country = o.Captor;
                    o.Captor = -1;
                }
            }
            NotifyArrivals("Prisoners joined your country", joined);
        }

        void Staff(int country)
        {
            void Fill(Duty duty, int seat, Skill skill)
            {
                if (Assigned(duty, seat) != null)
                    return;
                var officer = People
                    .Where(o => o.Country == country && o.Captor < 0 && o.Duty == Duty.Reserve)
                    .OrderByDescending(o => o.Levels[(int)skill])
                    .ThenByDescending(o => o.Seniority)
                    .FirstOrDefault();
                if (officer != null)
                    Assign(officer, duty, seat);
            }
            foreach (var c in Corps.Where(c => c.Country == country && HasTroops(c)))
                Fill(Duty.Marines, c.Id, Skill.LandOperational);
            foreach (var fleet in Fleets.Where(f => f.Country == country && f.Port >= 0)
                .OrderByDescending(f => Ports[f.Port].Neighbors.Any(q => War(country, q.Owner)))
                .ThenByDescending(f => ShipsOf(f).Sum(Tons)))
            {
                Fill(Duty.Fleet, fleet.Id, Skill.NavalStrategic);
                foreach (var d in Divisions.Where(d => d.Fleet == fleet.Id)
                    .OrderByDescending(d => Hulls.Where(h => h.Division == d.Id).Sum(Tons)))
                    Fill(Duty.Division, d.Id, Skill.NavalOperational);
            }
            Fill(Duty.Yard, country, Skill.NavalStrategic);
            Fill(Duty.Design, country, Skill.NavalStrategic);
            Fill(Duty.Army, country, Skill.LandStrategic);
        }

        void Think(ChartNation n)
        {
            foreach (var ship in Hulls.Where(h => h.Country == n.Id && h.Port >= 0 && h.Ready && h.Division < 0))
                Group(ship);
            // Consolidate uncommanded formations at their new station before staffing.
            foreach (var d in Divisions.Where(d => d.Country == n.Id && d.Port >= 0
                && Assigned(Duty.Division, d.Id) == null).ToArray())
            {
                var members = Hulls.Where(h => h.Division == d.Id).ToArray();
                if (members.Length == 0 || members.Any(h => !h.Ready))
                    continue;
                var into = Divisions.FirstOrDefault(other => other.Port == d.Port
                    && other.Country == n.Id && other.Fleet == d.Fleet && other.Type == d.Type
                    && (other.Id < d.Id || Assigned(Duty.Division, other.Id) != null)
                    && Hulls.Count(h => h.Division == other.Id) + members.Length <= 6);
                if (into != null)
                    foreach (var ship in members)
                        Group(ship, into);
            }
            foreach (var division in Divisions.Where(d => d.Country == n.Id && d.Port >= 0 && d.Fleet < 0))
            {
                var existing = Fleets.FirstOrDefault(f => f.Port == division.Port && f.Country == n.Id);
                if (existing == null)
                    CreateFleet(division);
                else
                    JoinFleet(division, existing);
            }
            var borders = Ports
                .Where(p => MayStation(n.Id,p.Owner))
                .SelectMany(p =>
                    p.Neighbors.Where(q => q.Owner != n.Id && (p.Owner == n.Id || MayLaunch(n.Id,p.Owner,q.Owner))).Select(q => (from: p, to: q))
                )
                .ToList();
            if (borders.Count == 0)
                return;
            if (!borders.Any(x => War(n.Id, x.to.Owner)) && RollAggression())
            {
                var target = borders.Where(x => CanDeclare(n.Id, x.to.Owner) && Opinion(n.Id,x.to.Owner) < 45)
                    .OrderByDescending(x => Share(x.to.Id, n.Id, x.to.Owner) - Opinion(n.Id,x.to.Owner) / 100d + Roll() * .3)
                    .FirstOrDefault();
                if (target.to != null) DeclareWar(n.Id, target.to.Owner);
            }
            var fronts = borders.Where(x => War(n.Id, x.to.Owner)).ToList();
            if (fronts.Count == 0)
                return;
            var threatened = Landings
                .Where(l => Ports[l.Port].Owner == n.Id)
                .OrderByDescending(l => ReliefUrgency(l))
                .ThenByDescending(l => l.Days)
                .FirstOrDefault();
            var front =
                threatened == null
                    ? default
                    : fronts.FirstOrDefault(x =>
                        x.from.Id == threatened.Port && x.to.Owner == threatened.Attacker
                    );
            if (front.to == null)
                front = fronts
                    .Where(x => x.to.Id == n.Target)
                    .OrderByDescending(x => Share(x.from.Id, n.Id, x.to.Owner))
                    .FirstOrDefault();
            if (front.to == null)
                front = fronts
                    .OrderByDescending(x =>
                        Share(x.from.Id, n.Id, x.to.Owner)
                        + Share(x.to.Id, n.Id, x.to.Owner)
                        - .06 * Regiments.Count(r => r.Port == x.to.Id && r.Country == x.to.Owner)
                    )
                    .First();
            if (threatened == null)
                n.Target = front.to.Id;
            var garrison = Fleets
                .Where(d => d.Country == n.Id && d.Port >= 0 && d.Port != front.from.Id)
                .Where(d =>
                    !Ports[d.Port]
                        .Neighbors.Any(p => War(n.Id, p.Owner) && Share(d.Port, n.Id, p.Owner) < .6)
                )
                .OrderByDescending(d =>
                    ShipsOf(d).Sum(Tons)
                    / (100 + WorldSeaChart.Miles(Ports[d.Port].Entrance, front.from.Entrance))
                )
                .FirstOrDefault();
            if (
                garrison != null
                && (
                    Share(front.to.Id, n.Id, front.to.Owner) < .82
                    || Share(front.from.Id, n.Id, front.to.Owner) < .82
                )
            )
                TransferFleet(garrison, front.from.Id);
            Staff(n.Id);
            // An AI-only interception can resolve immediately and remove the departing corps.
            foreach (
                var c in Corps.Where(c =>
                    c.Country == n.Id && c.Port >= 0 && !c.Fighting && HasTroops(c)
                ).ToArray()
            )
            {
                if (threatened != null)
                {
                    if (c.Port != threatened.Port)
                        StationCorps(c, threatened.Port);
                    else
                        ResetOrders(c);
                }
                else if (c.Port != front.from.Id)
                {
                    if (c.Prepared == 0 || c.Target != front.to.Id)
                        StationCorps(c, front.from.Id, staging: true);
                }
                else
                    Prepare(c, front.to.Id);
            }
            var yard = front.from.Owner == n.Id ? front.from : Ports.Where(p => p.Owner == n.Id)
                .OrderBy(p => WorldSeaChart.Miles(p.Entrance,front.from.Entrance)).FirstOrDefault();
            if (
                yard != null && n.Cash > 15000
                && n.LastIncome - n.LastExpenses >= 200 * ArmyFactor(n.Id)
                && !Regiments.Any(r => r.Country == n.Id && r.RecruitDaysLeft > 0)
                && Regiments.Count(r => r.Country == n.Id) < 12
            )
                BuildRegiment(yard.Id);
            if (
                yard != null && n.Cash > Income(n) * 4
                && !Hulls.Any(h => h.Country == n.Id && h.BuildDaysLeft > 0)
                && n.LastIncome > n.LastExpenses
            )
            {
                var options = n
                    .Designs.Where(id => Library.Designs[id].Specification.GetPoint() < n.Cash * .6)
                    .ToList();
                if (options.Count > 0)
                    BuildShip(yard.Id, Pick(options));
            }
            if (n.Slots.Count == 0 && n.Cash > Income(n) * 2 && n.LastExpenses < Income(n) * .95)
            {
                var types = DesignTypes(n).ToList();
                if (types.Count > 0)
                    AddSlot(n, Pick(types));
            }
        }

        void Events()
        {
            foreach (var n in Nations.Where(n => Alive(n.Id)))
            {
                if (Roll() >= .10)
                    continue;
                var e = new NationalEvent
                {
                    Nation = n.Id,
                    Kind = (Incident)NextInt(9),
                    Cost = Math.Max(100, Income(n) * .1),
                    Subject = -1,
                    Rival = -1,
                };
                var enemies = n.Wars;
                var officers = People.Where(o => o.Captor < 0 && o.Duty != Duty.Head);
                List<Officer> options = e.Kind switch
                {
                    Incident.Rescue => People
                        .Where(o => o.Country == n.Id && o.Captor >= 0)
                        .ToList(),
                    Incident.Raid => officers.Where(o => enemies.Contains(o.Country)).ToList(),
                    Incident.Faction or Incident.Coup => officers
                        .Where(o => o.Country == n.Id)
                        .OrderByDescending(o => o.Seniority)
                        .Take(4)
                        .ToList(),
                    _ => new(),
                };
                if (
                    e.Kind
                    is Incident.Rescue
                        or Incident.Raid
                        or Incident.Faction
                        or Incident.Coup
                )
                {
                    if (options.Count == 0)
                        continue;
                    e.Subject = Pick(options).Id;
                }
                if (e.Kind is Incident.EnemyMine or Incident.FriendlyMine)
                {
                    if (enemies.Count == 0)
                        continue;
                    var hs = Hulls
                        .Where(h =>
                            h.Ready
                            && (
                                e.Kind == Incident.FriendlyMine
                                    ? h.Country == n.Id
                                    : enemies.Contains(h.Country)
                                        && Divisions.Any(d => d.Id == h.Division && Active(d))
                            )
                        )
                        .ToList();
                    if (hs.Count == 0)
                        continue;
                    e.Subject = Pick(hs).Id;
                }
                if (e.Kind == Incident.Border)
                {
                    var rivals = Ports
                        .Where(p => p.Owner == n.Id)
                        .SelectMany(p => p.Neighbors)
                        .Select(p => p.Owner)
                        .Where(id => CanDeclare(n.Id, id))
                        .Distinct()
                        .ToList();
                    if (rivals.Count == 0)
                        continue;
                    e.Rival = Pick(rivals);
                }
                if (n.Id == Player)
                    PendingEvents.Add(e);
                else
                    ResolveEvent(e, Roll() < .6);
            }
        }

        public List<NationalEvent> PendingEvents = new();

        public void ResolveEvent(NationalEvent e, bool support)
        {
            if (!string.IsNullOrEmpty(e.Result)) return;
            var n = Nations[e.Nation];
            var o = People.Find(o => o.Id == e.Subject);
            string result;
            switch (e.Kind)
            {
                case Incident.Rescue:
                case Incident.Raid:
                    bool eligible =
                        o != null
                        && (
                            e.Kind == Incident.Rescue
                                ? o.Country == n.Id && o.Captor >= 0
                                : o.Captor < 0 && o.Duty != Duty.Head && War(n.Id, o.Country)
                        );
                    string operation = L(e.Kind.ToString());
                    string target = o?.Name ?? L("the officer");
                    if (!support)
                        result = e.Kind == Incident.Raid ? F($"Raid to capture {target} declined. No funds spent.")
                            : F($"{operation} of {target} declined. No funds spent.");
                    else if (!eligible)
                        result = F($"{operation} called off: {target} is no longer an eligible target. No funds spent.");
                    else if (n.Cash < e.Cost)
                        result = e.Kind == Incident.Raid ? F($"Insufficient funds for the raid to capture {target}. No funds spent.")
                            : F($"{operation} of {target} could not proceed: insufficient funds. No funds spent.");
                    else
                    {
                        n.Cash -= e.Cost;
                        if (Roll() < .5)
                        {
                            o.Duty = Duty.Reserve;
                            o.Captor = e.Kind == Incident.Rescue ? -1 : n.Id;
                            result = e.Kind == Incident.Rescue ? F($"{target} was rescued and returned to reserve.")
                                : F($"{target} was captured by {n.DisplayName}.");
                        }
                        else result = e.Kind == Incident.Rescue ? F($"Rescue failed. {target} remains in captivity.")
                            : F($"Raid failed. {target} evaded capture.");
                        result += F($" Operation cost: {e.Cost:N0}.");
                    }
                    break;
                case Incident.Boom:
                    n.Boom = 12;
                    result = L("An economic boom adds 10% of base income for 12 months.");
                    break;
                case Incident.Slump:
                    n.Slump = 12;
                    result = L("An economic slump reduces base income by 10% for 12 months.");
                    break;
                case Incident.Coup:
                case Incident.Faction:
                    var incumbent = Assigned(Duty.Head, n.Id);
                    e.PriorCommander = incumbent?.Id ?? -1;
                    string choice = support ? L("Support granted.") : L("Support declined.");
                    if (
                        o != null
                        && o.Country == n.Id
                        && o.Captor < 0
                        && Roll()
                            < (
                                support ? .85
                                : e.Kind == Incident.Coup ? .15
                                : 0
                            )
                    )
                    {
                        Free(Duty.Head, n.Id);
                        o.Duty = Duty.Head;
                        o.Seat = n.Id;
                        result = F($"{choice} {o.Name} became head of state") +
                            (incumbent == null ? "." : F($", replacing {incumbent.Name}."));
                    }
                    else result = F($"{choice} {o?.Name ?? L("The candidate")} did not take power. ") +
                        (incumbent == null ? L("The office remains vacant.") : F($"{incumbent.Name} remains head of state."));
                    break;
                case Incident.Border:
                    result = (n.Id == Player || RollAggression()) && DeclareWar(n.Id, e.Rival) ? F($"{n.DisplayName} and {Nations[e.Rival].DisplayName} are now at war.")
                        : L("The border incident ended without a declaration of war.");
                    break;
                default:
                    var h = Hulls.Find(h => h.Id == e.Subject);
                    result = L("The targeted ship was already lost. No further damage occurred.");
                    if (h != null)
                    {
                        e.PriorCommander = Assigned(Duty.Captain, h.Id)?.Id ?? -1;
                        string vessel = $"{h.Name} ({Nations[h.Country].DisplayName})";
                        if (Roll() < .25)
                        {
                            Sink(h);
                            result = F($"{vessel} struck a mine and sank.");
                        }
                        else
                        {
                            Damage(h, .35);
                            result = F($"{vessel} survived the mine strike. Repairs due {Date.AddDays(h.RepairDaysLeft):yyyy-MM-dd} ({h.RepairDaysLeft} days).");
                        }
                        CleanDivisions();
                    }
                    break;
            }
            e.Result = result;
            Log($"{n.DisplayName} · {L(e.Kind.ToString())} · {result}");
        }
    }
}
