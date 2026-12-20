using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Linq;
using NavalCombatCore;

namespace Campaign3
{
    internal enum ActionType
    {
        Destroyer = 0,
        Cruiser = 1,
        Battleship = 2,
        Decisive = 3,
        Battlecruiser = 4,
        TorpedoRaid = 5,
        ArmyConvoy, LandingAttackerConvoy, LandingDefenderConvoy,
    }

    [Serializable]
    internal sealed class Sortie
    {
        public int Country,
            Planner,
            Commander;
        public List<int> Ships = new();
        public List<Hull> Auxiliaries = new();
        public NavalOfficerGain PlanningGain;
        public SortieStrength Strength;
    }

    [Serializable]
    internal struct SortieStrength
    {
        public double SeaControlShare, SeaControlFactor, StrategyFactor;
        public bool Recorded => SeaControlFactor > 0;
        public double AdjustBudget(double points) => points * StrategyFactor * SeaControlFactor;
    }

    [Serializable]
    internal sealed class Encounter
    {
        public int Id,
            Region;
        public int LocalStartMinute;
        public int SeaStateBeaufort;
        public VisibilityDescription Visibility;
        public ActionType Type;
        public bool RaidAttackerIsA;
        public int LeaderSeed;
        public int CommandSeed => LeaderSeed != 0 ? LeaderSeed : Math.Max(1, Id);
        public const int RaidDurationMinutes = 60, RaidWakeMinutes = 15;
        public Sortie RaidDefender => RaidAttackerIsA ? B : A;
        public string ActionName => NameOf(Type);
        public static string NameOf(ActionType type) =>
            L(type switch { ActionType.Battleship => "Capital ship action", ActionType.TorpedoRaid => "Night torpedo raid",
                ActionType.ArmyConvoy => "Troop transport interception", ActionType.LandingAttackerConvoy => "Landing convoy interception",
                ActionType.LandingDefenderConvoy => "Defender convoy interception", _ => type + " action" });
        public Sortie A,
            B;
    }

    [Serializable]
    internal sealed class NavalSideReport
    {
        public int Country, Planner, Commander;
        public int Grade;
        public string Outcome;
        public List<NavalShipReport> Ships = new();
        public List<NavalOfficerGain> Gains = new();
        public double Tons => Ships.Sum(s => s.Tons);
    }

    [Serializable]
    internal sealed class NavalShipReport
    {
        public string Name, Type, Port, Condition;
        public int Captain;
        public double Tons;
        public bool Lost;
    }

    // Store XP awarded, rather than subtracting progress bars that reset on promotion.
    [Serializable]
    internal struct NavalOfficerGain
    {
        public int OfficerId, Tactical, Operational, Strategic;
        public double Merit;
        public int Experience => Tactical + Operational + Strategic;

        public NavalOfficerGain(int id, int tactical, int operational, int strategic)
        {
            OfficerId = id;
            Tactical = tactical;
            Operational = operational;
            Strategic = strategic;
            Merit = Officer.MeritFor(Skill.NavalTactical, tactical) + Officer.MeritFor(Skill.NavalOperational, operational)
                + Officer.MeritFor(Skill.NavalStrategic, strategic);
        }

        public static NavalOfficerGain Planning(int id) => new NavalOfficerGain(id, 0, 1, 10);

        public void GrantTo(Officer officer)
        {
            if (Tactical > 0) officer.Earn(Skill.NavalTactical, Tactical);
            if (Operational > 0) officer.Earn(Skill.NavalOperational, Operational);
            if (Strategic > 0) officer.Earn(Skill.NavalStrategic, Strategic);
        }

        public void Include(NavalOfficerGain other)
        {
            Tactical += other.Tactical;
            Operational += other.Operational;
            Strategic += other.Strategic;
            Merit += other.Merit;
        }
    }

    internal struct HullResult
    {
        public int Id, Fired, Hits, Received;
        public int CaptainTacticalTier;
        public bool Sunk, Hit;
        public double Damage;
    }

    internal sealed partial class NationalState
    {
        enum ShipCategory { Torpedo, Cruiser, Capital }

        static ShipCategory Category(ShipType t) =>
            t switch
            {
                ShipType.Battleship or ShipType.Battlecruiser => ShipCategory.Capital,
                ShipType.Destroyer or ShipType.TorpedoBoat => ShipCategory.Torpedo,
                _ => ShipCategory.Cruiser,
            };

        // BC can lead cruiser actions but never fills a cruiser escort slot.
        static bool IsMain(ShipType ship, ActionType action) => action switch
        {
            ActionType.Destroyer => ship == ShipType.Destroyer,
            ActionType.Cruiser => Category(ship) == ShipCategory.Cruiser || ship == ShipType.Battlecruiser,
            ActionType.Battleship => Category(ship) == ShipCategory.Capital,
            ActionType.Battlecruiser => ship == ShipType.Battlecruiser,
            ActionType.Decisive => true,
            _ => false,
        };

        void GenerateBattles()
        {
            // Monthly repairs, appointments and weekly moves can change today's eligible waters.
            RefreshContributions();
            var due = new List<ChartPort>();
            foreach (var p in Ports)
            {
                if (!p.EncounterPossible) continue;
                int duration = p.EncounterDurationDays;
                p.EncounterProgress = 100d * Math.Min(duration, p.EncounterElapsedDays + 1) / duration;
                if (p.EncounterProgress >= 100) due.Add(p);
            }
            if (due.Count == 0) return;
            var used = new HashSet<int>();
            var atBattle = new HashSet<int>();
            var ready = ReadyShips();
            foreach (var p in due)
            {
                if (!p.EncounterPossible)
                    continue;
                var forces = EncounterShips(p, ready, used, atBattle);
                var pairs = EncounterPairs(forces, p.Id);
                if (pairs.Count == 0)
                    continue;
                p.EncounterProgress = 0;
                p.EncounterDurationDays = 0;
                var (one, two) = Pick(pairs);
                if (two == Player || (one != Player && Roll() < .5))
                    (one, two) = (two, one);
                var battle = RegionalEncounter(p.Id, one, two, forces);
                Battles.Add(battle);
                used.UnionWith(battle.A.Ships);
                used.UnionWith(battle.B.Ships);
                foreach (var side in new[] { battle.A, battle.B })
                {
                    atBattle.Add(side.Commander);
                    foreach (
                        var division in side
                            .Ships.Select(id => Hulls.Find(h => h.Id == id).Division)
                            .Distinct()
                    )
                        atBattle.Add(Assigned(Duty.Division, division).Id);
                }
                if (one != Player)
                {
                    Proxy(battle);
                    RefreshContributions();
                }
                else
                    Log(battle.ActionName + L(" off ") + p.DisplayName);
            }
        }

        ILookup<int, Hull> ReadyShips()
        {
            var local = Divisions
                .Where(Active)
                .GroupBy(d => d.Port)
                .ToDictionary(g => g.Key, g => g.Select(d => d.Id).ToHashSet());
            return Hulls
                .Where(h =>
                    h.Ready
                    && h.Port >= 0
                    && local.TryGetValue(h.Port, out var ids)
                    && ids.Contains(h.Division)
                )
                .ToLookup(h => h.Port);
        }

        internal Dictionary<int, List<Hull>> EncounterShips(ChartPort p, ILookup<int, Hull> ready = null,
            HashSet<int> used = null, HashSet<int> atBattle = null)
        {
            ready ??= ReadyShips();
            var committed = Battles.SelectMany(e => e.A.Ships.Concat(e.B.Ships)).ToHashSet();
            var commanders = Battles.SelectMany(e => new[]{e.A.Commander, e.B.Commander}).ToHashSet();
            foreach (var h in Hulls.Where(h => committed.Contains(h.Id)))
                if (Assigned(Duty.Division,h.Division) is Officer division) commanders.Add(division.Id);
            if (atBattle != null) commanders.UnionWith(atBattle);
            return p.Neighbors.Append(p)
                .SelectMany(q => ready[q.Id])
                .Where(h => h.Ready && !committed.Contains(h.Id) && used?.Contains(h.Id) != true
                    && Assigned(Duty.Division, h.Division) is Officer dc && !commanders.Contains(dc.Id)
                    && Assigned(Duty.Fleet, FleetOf(h)) is Officer fc && !commanders.Contains(fc.Id))
                .GroupBy(h => h.Country)
                .ToDictionary(g => g.Key, g => g.ToList());
        }

        void CancelBattles(Predicate<Encounter> cancel)
        {
            if (Battles.Count == 0) return;
            if (cancel(Battles[0])) BattleXml = null;
            foreach (var battle in Battles.FindAll(cancel))
            {
                foreach (var trip in Trips.Where(t => t.InterceptionId == battle.Id))
                {
                    trip.InterceptionId = 0;
                    trip.InterceptedRegions?.Remove(battle.Region);
                }
                Battles.Remove(battle);
            }
        }

        internal List<(int a, int b)> EncounterPairs(Dictionary<int, List<Hull>> forces, int region = -1)
        {
            var pairs = (from a in forces.Keys from b in forces.Keys where a < b && War(a, b) select (a, b)).ToList();
            var landing = Landings.Find(l => l.Port == region);
            if (landing != null)
            {
                int a = landing.Attacker, b = Ports[region].Owner;
                if (War(a,b) && forces.ContainsKey(a) != forces.ContainsKey(b))
                    pairs.Add((Math.Min(a,b), Math.Max(a,b)));
            }
            return pairs;
        }

        IEnumerable<Hull> ByDivisionLeadTonnage(IEnumerable<Hull> ships) =>
            ships.GroupBy(h => h.Division)
                .OrderByDescending(division => Tons(division.First()))
                .SelectMany(division => division);

        internal Officer Planner(List<Hull> ships) =>
            Assigned(Duty.Fleet, ships.GroupBy(FleetOf)
                .OrderByDescending(g => g.Sum(Tons)).ThenBy(g => g.Key).First().Key);

        static bool RaidShip(ShipType ship, bool attacker) => attacker
            ? ship is ShipType.Destroyer or ShipType.TorpedoBoat
            : ship is ShipType.Battleship or ShipType.Battlecruiser or ShipType.LightCruiser or ShipType.ArmoredCruiser;

        bool CanRaid(List<Hull> attackers, List<Hull> defenders) =>
            attackers.Any(h => RaidShip(Spec(h).type, true)) && defenders.Any(h => RaidShip(Spec(h).type, false));

        static double StrategicStrengthFactor(int advantage)
        {
            var (higher, lower) = Math.Abs(advantage) switch
            {
                1 => (1.05, .95),
                2 => (1.15, .95),
                3 => (1.20, .90),
                4 => (1.25, .85),
                _ => (1d, 1d),
            };
            return advantage >= 0 ? higher : lower;
        }

        static double SeaControlStrengthFactor(double share) => share switch
        {
            >= .90 => 1.15,
            >= .75 => 1.10,
            >= .60 => 1.05,
            _ => 1d,
        };

        internal SortieStrength CalculateSortieStrength(int region, Sortie side, Sortie opponent)
        {
            int Strategy(Sortie s) => People.Find(o => o.Id == s.Planner)?.Levels[(int)Skill.NavalStrategic] ?? 0;
            double share = Share(region, side.Country, opponent.Country);
            return new SortieStrength
            {
                SeaControlShare = share,
                SeaControlFactor = SeaControlStrengthFactor(share),
                StrategyFactor = StrategicStrengthFactor(Strategy(side) - Strategy(opponent)),
            };
        }

        internal List<(ActionType type, int weight)> EncounterOptions(List<Hull> a, List<Hull> b, int region = -1)
        {
            var options = new List<(ActionType type, int weight)>();
            void Offer(ActionType action, int weight)
            {
                if (a.Any(h => IsMain(Spec(h).type, action)) && b.Any(h => IsMain(Spec(h).type, action)))
                    options.Add((action, weight));
            }
            Offer(ActionType.Destroyer, 20);
            // BC on both sides alone must not also unlock the high-weight cruiser action.
            if (a.Concat(b).Any(h => Category(Spec(h).type) == ShipCategory.Cruiser))
                Offer(ActionType.Cruiser, 80);
            const int capitalWeight = 10;
            Offer(ActionType.Battleship, capitalWeight);
            Offer(ActionType.Battlecruiser, capitalWeight);
            options.Add((ActionType.Decisive, 10));
            if (CanRaid(a, b) || CanRaid(b, a)) options.Add((ActionType.TorpedoRaid, 1));
            if (Landings.Any(l => l.Port == region &&
                ((l.Attacker == a[0].Country && Ports[region].Owner == b[0].Country) ||
                 (l.Attacker == b[0].Country && Ports[region].Owner == a[0].Country))))
            {
                options.Add((ActionType.LandingAttackerConvoy, 10));
                options.Add((ActionType.LandingDefenderConvoy, 10));
            }
            return options;
        }

        internal Encounter SelectEncounter(int region, List<Hull> a, List<Hull> b, ActionType? forced = null)
        {
            ActionType Draw()
            {
                var options = EncounterOptions(a, b, region);
                int draw = NextInt(options.Sum(o => o.weight));
                return options.First(o => (draw -= o.weight) < 0).type;
            }
            var type = forced ?? Draw();
            Sortie Side(List<Hull> hs)
            {
                var fleet = hs.Where(h => h.Division >= 0).ToList();
                var planner = fleet.Count > 0 ? Planner(fleet) : null;
                var side = new Sortie { Country = hs[0].Country, Planner = planner?.Id ?? -1, Commander = -1 };
                if (planner != null)
                {
                    side.PlanningGain = NavalOfficerGain.Planning(planner.Id);
                    side.PlanningGain.GrantTo(planner);
                }
                return side;
            }
            var bat = new Encounter
            {
                Id = ++Serial,
                Region = region,
                LocalStartMinute = RollBattleStartMinute(type),
                Type = type,
                LeaderSeed = 1 + NextInt(int.MaxValue - 1),
                A = Side(a),
                B = Side(b),
            };
            RollBattleWeather(bat);
            bool raid = type == ActionType.TorpedoRaid;
            if (raid) bat.RaidAttackerIsA = CanRaid(a, b) && (!CanRaid(b, a) || Roll() < .5);
            double ratio = .5 + .6 * Roll();
            double scale = .1 + .9 * Roll();
            IEnumerable<Hull> Pool(List<Hull> hs, ShipCategory group) =>
                hs.Where(h => Category(Spec(h).type) == group);
            List<Hull> Sample(IEnumerable<Hull> pool, double budget)
            {
                var result = new List<Hull>();
                if (budget <= 0)
                    return result;
                foreach (var group in pool.GroupBy(h => h.Division).OrderBy(_ => Roll()))
                {
                    foreach (var h in group)
                    {
                        result.Add(h);
                        budget -= Points(h);
                        if (budget <= 0)
                            return result;
                    }
                }
                return result;
            }
            bool decisive = type is ActionType.Decisive or ActionType.ArmyConvoy or ActionType.LandingAttackerConvoy or ActionType.LandingDefenderConvoy;
            bool capitalAction = type is ActionType.Battleship or ActionType.Battlecruiser;
            List<Hull> Main(List<Hull> ships, bool sideA) => decisive ? ships : ships.Where(h => raid
                ? RaidShip(Spec(h).type, sideA == bat.RaidAttackerIsA) : IsMain(Spec(h).type, type)).ToList();
            var mainA = Main(a, true);
            var mainB = Main(b, false);
            double pointsA = mainA.Sum(Points), pointsB = mainB.Sum(Points);
            double targetA = Math.Min(pointsA, pointsB / ratio) * scale;
            List<Hull> SelectMain(List<Hull> available, double points, double target)
            {
                if (!decisive)
                    return Sample(available, target);
                // Match total strength across sides, then preserve this side's own mix by points.
                double fraction = target / points;
                return available.GroupBy(h => Category(Spec(h).type))
                    .SelectMany(group => Sample(group, group.Sum(Points) * fraction))
                    .ToList();
            }
            bat.A.Strength = CalculateSortieStrength(region, bat.A, bat.B);
            bat.B.Strength = CalculateSortieStrength(region, bat.B, bat.A);
            var selA = SelectMain(mainA, pointsA, Math.Min(pointsA, bat.A.Strength.AdjustBudget(targetA)));
            var selB = SelectMain(mainB, pointsB, Math.Min(pointsB, bat.B.Strength.AdjustBudget(targetA * ratio)));
            if (!decisive && !raid)
            {
                void Escorts(List<Hull> hs, List<Hull> selected)
                {
                    var main = selected.Sum(Points);
                    if (capitalAction)
                        selected.AddRange(Sample(Pool(hs, ShipCategory.Cruiser), main * (.1 + .1 * Roll())));
                    if (type != ActionType.Destroyer)
                        selected.AddRange(Sample(Pool(hs, ShipCategory.Torpedo), main * (.01 + .01 * Roll())));
                }
                Escorts(a, selA);
                Escorts(b, selB);
            }
            void Finalize(Sortie side, List<Hull> selected)
            {
                side.Auxiliaries = selected.Where(h => h.Division < 0).ToList();
                selected = selected.Where(h => h.Division >= 0).ToList();
                side.Ships = ByDivisionLeadTonnage(selected).Select(h => h.Id).ToList();
                if (selected.Count == 0) return;
                bool senior =
                    decisive
                    || capitalAction
                        && selected
                            .Where(h => Category(Spec(h).type) == ShipCategory.Capital)
                            .Select(h => h.Division)
                            .Distinct()
                            .Count() >= 2;
                var group = selected
                    .GroupBy(h => senior ? FleetOf(h) : h.Division)
                    .OrderByDescending(g => g.Sum(Tons))
                    .ThenBy(g => g.Key)
                    .First();
                side.Commander = Assigned(senior ? Duty.Fleet : Duty.Division, group.Key).Id;
            }
            Finalize(bat.A, selA);
            Finalize(bat.B, selB);
            if (type is ActionType.LandingAttackerConvoy or ActionType.LandingDefenderConvoy)
            {
                int country = type == ActionType.LandingDefenderConvoy ? Ports[region].Owner : Landings.First(l => l.Port == region).Attacker;
                var side = bat.A.Country == country ? bat.A : bat.B;
                // An unescorted convoy supplied the budget for the decisive draw.
                if (side.Ships.Count == 0) side.Auxiliaries = (country == a[0].Country ? a : b).ToList();
                else AddTransports(side, region, 6);
            }
            return bat;
        }

        public void Proxy(Encounter battle)
        {
            if (!Battles.Contains(battle))
                return;
            double Power(Sortie s) =>
                SortieHulls(s).Where(h => h.Design != -1).Sum(h => Points(h) * h.CrewRatio)
                * (1 + .05 * (People.Find(o => o.Id == s.Commander)?.Levels[1] ?? 0))
                * (.7 + .6 * Roll());
            double pa = Power(battle.A),
                pb = Power(battle.B);
            if (battle.Type == ActionType.TorpedoRaid)
            {
                // Proxy battles abstract contact at the start of the engagement.
                double available = 1d - (double)Encounter.RaidWakeMinutes / Encounter.RaidDurationMinutes;
                if (battle.RaidAttackerIsA) pb *= available;
                else pa *= available;
            }
            var results = new List<HullResult>();
            void Fight(Sortie s, double own, double enemy)
            {
                double pressure = enemy / (own + enemy);
                bool enhanced = NavalCombat.Unity.NavalGame.PreferredLeaderRules(true) == LeaderRuleMode.Enhanced;
                var chief = People.Find(o => o.Id == s.Commander);
                CoreUtils.LeaderSkillLevel Rating(Officer o, Skill skill) => o == null ? CoreUtils.LeaderSkillLevel.Unknown
                    : (CoreUtils.LeaderSkillLevel)(o.Levels[(int)skill] + 1);
                int TacticalTier(Hull h)
                {
                    if (!enhanced) return 0;
                    var captain = Assigned(Duty.Captain, h.Id);
                    var division = Assigned(Duty.Division, h.Division);
                    var commandShift = chief == division ? 0 : BattleLeaderRules.Influence(
                        battle.CommandSeed, "d" + h.Division, Rating(chief, Skill.NavalOperational));
                    var divisionSkill = BattleLeaderRules.Adjust(Rating(division, Skill.NavalOperational),
                        commandShift);
                    var captainSkill = captain == null ? BattleLeaderRules.AnonymousCaptainSkill : Rating(captain, Skill.NavalTactical);
                    var tactical = BattleLeaderRules.Adjust(captainSkill,
                        BattleLeaderRules.Influence(battle.CommandSeed, "h" + h.Id, divisionSkill));
                    return BattleLeaderRules.Tier(tactical);
                }
                foreach (var h in SortieHulls(s))
                {
                    double damage =
                        Roll() < pressure * .85
                            ? Math.Min(1, Math.Pow(Roll(), 1.3) * pressure * 2.2)
                            : 0;
                    results.Add(
                        new HullResult
                        {
                            Id = h.Id,
                            CaptainTacticalTier = TacticalTier(h),
                            Hit = h.Design != -1 && own > 0 && Roll() < .25 + .65 * (1 - pressure),
                            Damage = damage,
                            Sunk = damage >= .92 || Roll() < .035 * pressure,
                        }
                    );
                }
            }
            Fight(battle.A, pa, pb);
            Fight(battle.B, pb, pa);
            double Loss(Sortie s) =>
                SortieHulls(s).Sum(h => { var r = results.Find(x => x.Id == h.Id); return Points(h) * (r.Sunk ? 1 : r.Damage); });
            double margin = (Loss(battle.B) - Loss(battle.A)) / (pa + pb);
            int grade = Math.Clamp((int)Math.Round(margin * 12), -5, 5);
            Resolve(battle, results, grade);
        }

        internal static int CrewLoss(int crew, double damage, bool sunk, int tacticalTier = 0)
        {
            double fraction = .2 * Math.Clamp(damage, 0, .5) + .4 * Math.Clamp(damage - .5, 0, .5);
            return sunk ? crew : (int)Math.Round(crew * fraction * (1 - .05 * tacticalTier), MidpointRounding.AwayFromZero);
        }

        void Damage(Hull h, double fraction)
        {
            int days = RepairMonths(Tons(h), fraction) * WorkMonthDays;
            if (days > 0)
            {
                h.Damage = Math.Max(h.Damage, fraction);
                if (days > h.RepairDaysLeft)
                    h.RepairDurationDays = h.RepairDaysLeft = days;
            }
        }

        void Sink(Hull h)
        {
            Free(Duty.Captain, h.Id);
            Trips.RemoveAll(t => t.IndependentShip && t.Unit == h.Id);
            if (Hulls.Remove(h) && h.History.Count > 0) RetiredShips.Add(h);
        }

        // Snapshot before sinking or detaching ships so saved results show the original forces.
        static string OutcomeLabel(VictoryLevel outcome) =>
            NavalCombat.Unity.NavalText.Instance.GetEnum(outcome);

        internal NavalSideReport DescribeSortie(Sortie side, List<HullResult> results = null, int score = 0)
        {
            var summary = new NavalSideReport
            {
                Country = side.Country, Planner = side.Planner, Commander = side.Commander
            };
            if (results != null)
            {
                summary.Grade = score;
                var outcome = (VictoryLevel)((int)VictoryLevel.Draw + score);
                string label = OutcomeLabel(outcome);
                summary.Outcome = F($"{label} · Prestige {score:+0;-0;0}");
            }
            foreach (var h in SortieHulls(side))
            {
                var ship = new NavalShipReport
                {
                    Name = h.Name, Type = ShipClass.GetAcronymFor(Spec(h).type),
                    Captain = Assigned(Duty.Captain, h.Id)?.Id ?? 0,
                    Port = h.Port >= 0 ? Ports[h.Port].DisplayName : L("At sea"), Tons = Tons(h)
                };
                if (results != null)
                {
                    var result = results.Find(r => r.Id == h.Id);
                    ship.Lost = result.Sunk;
                    ship.Condition = result.Sunk ? L("Sunk")
                        : result.Damage > 0 ? F($"Damaged ({result.Damage:P0})") : L("Undamaged");
                    int losses = CrewLoss(h.Crew, result.Damage, result.Sunk, result.CaptainTacticalTier);
                    if (losses > 0) ship.Condition += F($" · {losses:N0} crew lost");
                }
                summary.Ships.Add(ship);
            }
            return summary;
        }

        public void Resolve(
            Encounter battle,
            List<HullResult> results,
            int grade,
            Dictionary<int, int> berths = null
        )
        {
            if (!Battles.Remove(battle))
                return;
            var report = new List<string>();
            bool playerBattle = battle.A.Country == Player || battle.B.Country == Player;
            var captives = new List<int>();
            var sides = playerBattle ? new List<NavalSideReport>
            {
                DescribeSortie(battle.A, results, grade), DescribeSortie(battle.B, results, -grade)
            } : null;
            int Side(Sortie side, Sortie enemy, int score, NavalSideReport sideReport)
            {
                int totalCrewLost = 0;
                if (sideReport != null && side.Planner > 0)
                    // Pending encounters in older saves already granted the planning XP.
                    sideReport.Gains.Add(side.PlanningGain.OfficerId == side.Planner
                        ? side.PlanningGain : NavalOfficerGain.Planning(side.Planner));
                var ships = SortieWarships(side).ToList();
                var effective = new Dictionary<int, (int ship, bool captain, bool hit)>();
                foreach (var h in ships)
                {
                    var result = results.Find(r => r.Id == h.Id);
                    var skipper = Assigned(Duty.Captain, h.Id);
                    if (skipper != null)
                        effective[skipper.Id] = (h.Id, true, result.Hit);
                }
                foreach (var d in ships.GroupBy(h => h.Division))
                {
                    var o = Assigned(Duty.Division, d.Key);
                    if (o != null)
                        effective[o.Id] = (
                            d.First().Id,
                            false,
                            d.Any(h => results.Any(r => r.Id == h.Id && r.Hit))
                        );
                }
                var chief = People.Find(o => o.Id == side.Commander);
                if (chief != null && ships.Count > 0)
                {
                    var flag = ships.FirstOrDefault(h => chief.Duty == Duty.Fleet
                        ? FleetOf(h) == chief.Seat : h.Division == chief.Seat) ?? ships[0];
                    effective[chief.Id] = (flag.Id, false, results.Any(r => side.Ships.Contains(r.Id) && r.Hit));
                }
                string action = F($"{Date:yyyy-MM-dd} · {battle.ActionName} off {Ports[battle.Region].DisplayName} vs {Nations[enemy.Country].DisplayName} · {OutcomeLabel((VictoryLevel)((int)VictoryLevel.Draw + score))}");
                if (!effective.ContainsKey(side.Planner))
                    People.Find(o => o.Id == side.Planner)?.History.Add(action + L("\nPlanned the operation."));
                foreach (var (id, role) in effective)
                {
                    var o = People.Find(o => o.Id == id);
                    var gain = new NavalOfficerGain(id, role.hit ? (role.captain ? 10 : 1) : 0,
                        role.hit ? (role.captain ? 1 : 10) : 0, role.hit && !role.captain ? 1 : 0);
                    gain.GrantTo(o);
                    if (sideReport != null)
                    {
                        int index = sideReport.Gains.FindIndex(g => g.OfficerId == id);
                        if (index < 0) sideReport.Gains.Add(gain);
                        else
                        {
                            gain.Include(sideReport.Gains[index]);
                            sideReport.Gains[index] = gain;
                        }
                    }
                    int ship =
                        berths != null && berths.TryGetValue(id, out var actual)
                            ? actual
                            : role.ship;
                    var command = id == chief?.Id ? ships : ships.Where(h => role.captain ? h.Id == role.ship : h.Division == o.Seat).ToList();
                    var returns = command.Select(h => results.Find(r => r.Id == h.Id)).ToList();
                    string post = id == chief?.Id ? L("Fleet commander") : role.captain ? L("Captain") : L("Division commander");
                    string summary = F($"{action}\n{post} aboard {ships.Find(h => h.Id == ship)?.Name ?? Hulls.Find(h => h.Id == role.ship)?.Name} · ")
                        + string.Join(", ", command.Zip(returns, (h, r) => h.Name + (r.Sunk ? L(" (sunk)")
                            : F($" ({r.Damage:P0} damage)"))));
                    if (berths != null)
                        summary += F($"\nShots fired: {returns.Sum(r => r.Fired)} · Hits scored: {returns.Sum(r => r.Hits)} · Hits received: {returns.Sum(r => r.Received)}");
                    if (
                        results.Any(r => r.Id == ship && r.Sunk)
                        && Roll() < (score < 0 ? .10 : .01)
                    )
                    {
                        o.Duty = Duty.Reserve;
                        o.Captor = enemy.Country;
                        captives.Add(o.Id);
                        report.Add(o.Name + L(" captured"));
                        summary += L(" · Captured");
                    }
                    o.History.Add(summary);
                }
                foreach (var h in ships)
                {
                    var r = results.Find(x => x.Id == h.Id);
                    int lostCrew = CrewLoss(h.Crew, r.Damage, r.Sunk, r.CaptainTacticalTier);
                    string condition = r.Sunk ? L("Sunk")
                        : r.Damage > 0 ? F($"Damaged ({r.Damage:P0})") : L("Undamaged");
                    string entry = action + "\n" + condition + " · " + F($"Personnel lost · {lostCrew:N0}");
                    if (berths != null)
                        entry += F($"\nShots fired: {r.Fired} · Hits scored: {r.Hits} · Hits received: {r.Received}");
                    h.History.Add(entry);
                    totalCrewLost += lostCrew;
                    h.Crew -= lostCrew;
                    if (lostCrew > 0) report.Add(F($"{h.Name} · {lostCrew:N0} crew lost"));
                    if (r.Sunk)
                    {
                        Sink(h);
                        report.Add(h.Name + L(" sunk"));
                    }
                    else if (r.Damage > 0)
                    {
                        Damage(h, r.Damage);
                        report.Add(h.Name + L(" damaged"));
                    }
                }
                Nations[side.Country].Prestige += score;
                foreach (var transport in side.Auxiliaries ?? Enumerable.Empty<Hull>())
                {
                    var result = results.Find(r => r.Id == transport.Id);
                    totalCrewLost += CrewLoss(transport.Crew, result.Damage, result.Sunk, result.CaptainTacticalTier);
                }
                return totalCrewLost;
            }
            var deployed = battle.A.Ships.Concat(battle.B.Ships).ToHashSet();
            double controlChange = ApplyBattleControl(battle, grade);
            string convoyResult = ResolveConvoy(battle, results, grade);
            double pointChange = AddNavalPoints(Conflict(battle.A.Country, battle.B.Country), battle.A.Country, grade,
                Hulls.Where(h => deployed.Contains(h.Id)).Sum(Tons));
            string points(double v) => F($"War points · {v:+0.##;-0.##;0}");
            int lossesA = Side(battle.A, battle.B, grade, sides?[0]);
            int lossesB = Side(battle.B, battle.A, -grade, sides?[1]);
            string totalLosses = F($"Total crew lost · {lossesA + lossesB:N0}");
            CleanDivisions();
            string account =
                battle.ActionName
                + L(" off ")
                + Ports[battle.Region].DisplayName
                + " · "
                + Nations[battle.A.Country].DisplayName
                + L(" vs ")
                + Nations[battle.B.Country].DisplayName
                + " · "
                + OutcomeLabel((VictoryLevel)((int)VictoryLevel.Draw + grade))
                + L(" · Prestige ")
                + grade.ToString("+0;-0;0");
            string message = account + " · " + points(pointChange) + "\n" + totalLosses;
            string effects = F($"Local sea control change · {Nations[battle.A.Country].DisplayName} {controlChange:+0.#%;-0.#%;0%} / {Nations[battle.B.Country].DisplayName} {-controlChange:+0.#%;-0.#%;0%}");
            if (!string.IsNullOrEmpty(convoyResult)) effects += "\n" + convoyResult;
            message += "\n" + effects;
            if (report.Count > 0) message += "\n" + string.Join(", ", report);
            Log(message);
            if (playerBattle)
            {
                sides[0].Outcome += " · " + points(pointChange) + "\n" + F($"Crew lost · {lossesA:N0}");
                sides[1].Outcome += " · " + points(-pointChange) + "\n" + F($"Crew lost · {lossesB:N0}");
                Notices.Add(new CampaignNotice
                {
                    Title = "Naval battle result",
                    Message = F($"{battle.ActionName} off {Ports[battle.Region].DisplayName} · {Date:dd MMM yyyy}") + "\n" + totalLosses + "\n" + effects,
                    NavalSides = sides,
                    Captives = captives
                });
            }
        }
    }
}
