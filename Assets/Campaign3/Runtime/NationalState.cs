using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Xml.Linq;
using CoreUtils;
using IndexedCharacters;
using NavalCombatCore;
using UnityEngine;
using YYZ;

namespace Campaign3
{
    internal enum StartingShipClasses { PreferHistorical, FullHistorical, Random }

    [Serializable]
    internal sealed class CampaignNotice
    {
        public string Title, Message;
        public List<int> Captives;
        public List<int> JoinedOfficers;
        public List<NavalSideReport> NavalSides;
        public List<LandSideReport> LandSides;
        public List<int> UnlockedDesigns;
    }

    [Serializable]
    internal sealed class ChartPort
    {
        public int Id,
            Owner;
        public string Name;
        public string DisplayName => L(Name);
        public string OpeningPolity, OpeningAdministration;
        public Vector2 Location,
            Entrance;
        public bool Overseas;
        // Owner is the current military controller. Sovereign changes only through a treaty.
        public int OriginalOwner, Sovereign;
        public double FundIncome, ManpowerIncome;
        public double OccupationFactor => Owner != Sovereign ? 0 : Owner == OriginalOwner ? 1 : .25;
        // Older saves accumulated exposure over multiple bombardments. This total is only read on load.
        public int BombardmentDays;
        public int ConsecutiveBombardmentDays;
        public double BombardmentExposure;

        public void ClearBombardment()
        {
            ConsecutiveBombardmentDays = 0;
            BombardmentExposure = 0;
        }

        public string BombardmentDuration => ConsecutiveBombardmentDays switch
        {
            0 => L("Coastal bombardment · Less than 1 day"),
            1 => L("Coastal bombardment · 1 day"),
            _ => F($"Coastal bombardment · {ConsecutiveBombardmentDays} days")
        };
        public double EncounterProgress;
        public int EncounterDurationDays;
        public int EncounterElapsedDays => (int)Math.Round(EncounterProgress * EncounterDurationDays / 100);
        // A region still at 100% had no available pair and will be checked again tomorrow.
        public int EncounterDaysLeft => Math.Max(1, EncounterDurationDays - EncounterElapsedDays);
        [NonSerialized] public Dictionary<(int country, ShipType type), int> ActiveShips;
        [NonSerialized] public bool EncounterPossible;
        [NonSerialized] public bool PlayerEncounterPossible;
        [NonSerialized] public Vector2 RegionCenter;
        public double[] Control,
            Input;

        [NonSerialized]
        public ChartNation Nation;

        [NonSerialized]
        public (int ships, double tons) StationedFleet;
        [NonSerialized] public (int building, int repairing, int unassigned) ShipActivity;

        [NonSerialized]
        public int StationedRegiments;

        [NonSerialized]
        public List<ChartPort> Neighbors;
    }

    [Serializable]
    internal sealed class ChartNation
    {
        public int Overlord = -1;
        public int Id,
            Capital,
            Prestige = 20,
            Boom,
            Slump,
            Target = -1;
        public string Name;
        public string DisplayName => CountryName(Name);
        public string HistoricalKey, HistoricalFlag, OpeningStatus;
        public Color Color,
            Secondary;
        public int FlagPattern;

        [NonSerialized]
        public ChartPort CapitalPort;
        public double Manpower;
        public double BaseIncome,
            Cash,
            LastIncome,
            LastExpenses;
        public List<int> Wars = new(),
            Designs = new();
        public List<int> FavoriteDesigns = new();
        public OperatingCosts Accrued = new();
        public List<DesignSlot> Slots = new();
    }

    internal enum Duty
    {
        Reserve,
        Head,
        Fleet,
        Division,
        Captain,
        Marines,
        Colonel,
        Design,
        Yard,
        Army,
    }

    internal enum Skill
    {
        NavalTactical,
        NavalOperational,
        NavalStrategic,
        LandTactical,
        LandOperational,
        LandStrategic,
        Political,
    }

    [Serializable]
    internal sealed class Officer
    {
        public int Id,
            Country,
            Seat,
            Captor = -1;
        public GlobalString Names;
        public string Name => Names.GetShortName();
        public PictureReference Portrait;
        public List<LeaderTrait> Traits;
        public string Appearance;
        public Duty Duty;
        public const int SkillCount = (int)Skill.Political + 1;
        public int[] Levels = new int[SkillCount];
        public double[] Experience = new double[SkillCount];
        public double Seniority;
        public List<string> History = new();

        public Leader Export() => new()
        {
            objectId = "wc3-person-" + Id,
            name = Names.Clone(),
            portraitReference = Portrait.Clone(),
            traits = new List<LeaderTrait>(Traits),
            umaAppearance = Appearance,
            navalTactical = (LeaderSkillLevel)(Levels[(int)Skill.NavalTactical] + 1),
            navalOperational = (LeaderSkillLevel)(Levels[(int)Skill.NavalOperational] + 1),
            navalStrategic = (LeaderSkillLevel)(Levels[(int)Skill.NavalStrategic] + 1),
            landTactical = (LeaderSkillLevel)(Levels[(int)Skill.LandTactical] + 1),
            landOperational = (LeaderSkillLevel)(Levels[(int)Skill.LandOperational] + 1),
            landStrategic = (LeaderSkillLevel)(Levels[(int)Skill.LandStrategic] + 1),
            political = (LeaderSkillLevel)(Levels[(int)Skill.Political] + 1),
        };

        public void Earn(Skill skill, double amount)
        {
            int i = (int)skill;
            Levels[i] = LevelAfter(skill, amount, out Experience[i]);
            Seniority += MeritFor(skill, amount);
        }

        internal static double MeritFor(Skill skill, double xp) =>
            xp * (skill == Skill.Political ? 3 : 1 + (int)skill % 3);

        internal int LevelAfter(Skill skill, double amount, out double remaining)
        {
            int level = Levels[(int)skill];
            remaining = Experience[(int)skill] + amount;
            while (level < 4 && remaining >= (100 << level))
            {
                remaining -= 100 << level;
                level++;
            }
            return level;
        }
    }

    [Serializable]
    internal sealed class Hull
    {
        public List<string> History = new();
        public NavalCombatCore.ShipPaintScheme PaintScheme = NavalCombatCore.ShipPaintScheme.Auto;
        public int Id,
            Country,
            Port,
            Division = -1,
            Design;
        public int RepairDaysLeft;
        public int RepairDurationDays;
        public string Name;
        public bool AwaitingCommission;
        public double BuildDaysLeft;
        public double Damage;
        public int Crew, Complement;
        public double ReplacementFraction;
        public int EmbarkedRegiment;
        public double CrewRatio => Complement > 0 ? (double)Crew / Complement : 0;
        public bool InYard => BuildDaysLeft > 0 || RepairDaysLeft > 0;
        public bool UnassignedAtPort => Port >= 0 && Division < 0 && !InYard;
        public bool Ready => !InYard && CrewRatio >= .5;
    }

    [Serializable]
    internal sealed class Division
    {
        public int Fleet = -1;
        public int Id,
            Country,
            Port;
        public ShipType Type;
        public string Name;
        public string DisplayName => FormationName(Name);
    }

    [Serializable]
    internal sealed class Marines
    {
        public string Name;
        public string DisplayName => FormationName(Name);
        public int Id,
            Country,
            Port,
            Target = -1,
            Origin = -1,
            Prepared;
        public bool Fighting;
    }

    [Serializable]
    internal sealed class Regiment
    {
        public string Name;
        public string DisplayName => FormationName(Name);
        public int Id,
            Country,
            Port,
            Corps = -1;
        public int RecruitDaysLeft;
        public int CombatDays;
        public const int Establishment = 3000;
        public int Men = Establishment, LandingDays;
        public double Organization = 100, CasualtyFraction;
        public LandPosition Position;
    }

    [Serializable]
    internal sealed class Transit
    {
        public int InterceptionId;
        public bool InterceptionFought; // Legacy saves through v12 had one flag for the whole route.
        public List<int> InterceptedRegions;
        public int LastSeaRegion = -1;
        public bool WholeFleet, SingleRegiment;
        public int Country,
            Unit,
            Origin,
            Destination,
            Next;
        public bool Army,
            IndependentShip,
            Retreat;
        public List<Vector2> Path;
        public Vector2 Position;

        public bool Advance(double miles, Func<Transit, Vector2, bool> interrupted = null)
        {
            while (Next < Path.Count)
            {
                double leg = WorldSeaChart.Miles(Position, Path[Next]);
                var end = leg > miles ? WorldSeaChart.Along(Position, Path[Next], miles / leg) : Path[Next];
                if (interrupted != null && interrupted(this, end)) return false;
                Position = end;
                if (leg > miles) return false;
                miles -= leg;
                Next++;
            }
            return true;
        }
    }

    internal sealed class Catalog
    {
        public List<WorldShipDesign> Designs = new();
        public WorldShipDesign Transport;
        public List<Leader> People;
        readonly Dictionary<string, Leader> templates;

        public Leader Template(string id) =>
            !string.IsNullOrEmpty(id) && templates.TryGetValue(id, out var person) ? person : null;

        public Catalog(string ships, string officers)
        {
            People = XmlUtils.FromXML<List<Leader>>(officers);
            templates = People.ToDictionary(p => p.objectId);
            var catalog = XElement.Parse(ships);
            var transports = catalog.Elements("ShipClass").Where(node => (string)node.Element("type") == "Transport");
            // Stable catalog ID of Generic IJN Transport; custom catalogs may use another transport.
            var convoyTemplate = transports.FirstOrDefault(node => (string)node.Element("objectId") == "ff0ca4c0-ccae-4e3d-ba90-c2a8137e5752")
                ?? transports.FirstOrDefault();
            if (convoyTemplate != null) Transport = new WorldShipDesign(-1, new XElement(convoyTemplate));
            foreach (var node in catalog.Elements("ShipClass"))
            {
                var design = new WorldShipDesign(Designs.Count, node);
                var spec = design.Specification;
                if (
                    spec.referenceYear > 0
                    && spec.GetPoint() > 0
                    && spec.type
                        is ShipType.Battleship
                            or ShipType.Battlecruiser
                            or ShipType.ArmoredCruiser
                            or ShipType.LightCruiser
                            or ShipType.PatrolGunboat
                            or ShipType.Destroyer
                            or ShipType.TorpedoBoat
                )
                    Designs.Add(design);
            }
        }
    }

    [Serializable]
    internal sealed partial class NationalState
    {
        internal event Action<int, int> WarDeclared, LandingStarted;

        public const int MinNationCount = 2;
        public const int CurrentVersion = 15;
        public static readonly int[] ClockRates = { 1, 3, 12, 24 };
        public int ClockRate = 1;
        public const double StartingIncomeMultiplier = 2.5;
        const int MaxStartingRegiments = 3;
        public int Version = CurrentVersion,
            Player = -1,
            Day,
            StartDay,
            Serial;
        public uint RandomState;
        public bool PreferAppearance;
        public bool LocalShipNames;
        public bool HistoricalGeography;
        public List<ChartNation> Nations = new();
        public List<ChartPort> Ports = new();
        public List<Hull> Hulls = new();
        public List<Division> Divisions = new();
        public List<Fleet> Fleets = new();
        public List<Officer> People = new();
        public List<string> RemainingTemplates = new();
        public OfficerPoolFilter OfficerFilter;
        public List<Transit> Trips = new();
        public List<Marines> Corps = new();
        public List<int> CommandCardOrder = new();
        public List<Regiment> Regiments = new();
        public List<string> Journal = new();
        public List<Hull> RetiredShips = new();
        public List<CampaignNotice> Notices = new();
        public List<Encounter> Battles = new();
        public List<Landing> Landings = new();

        [NonSerialized]
        public List<(ChartPort a, ChartPort b)> PortLinks;

        [NonSerialized]
        internal WorldSeaChart Chart;

        [NonSerialized]
        internal Catalog Library;

        [NonSerialized]
        PortRegionOwners regions;

        [NonSerialized]
        Func<int, HistoricalAppearance.Context, string> appearance;

        [NonSerialized]
        Dictionary<(int, int), List<Vector2>> routes;
        static readonly DateTime Epoch = new(1894, 1, 1);
        public DateTime Date => Epoch.AddDays(Day);
        public bool Ended =>
            Player >= 0
            && (
                !Alive(Player)
                || Nations.Count(n => Alive(n.Id)) == 1
                || Date >= new DateTime(1918, 12, 31)
            );
        public float PolarLimit => Chart.PolarLimit;

        public ChartPort RegionAt(Vector2 geo) => regions.At(geo);

        public double Roll()
        {
            uint v = RandomState;
            v ^= v << 13;
            v ^= v >> 17;
            v ^= v << 5;
            RandomState = v;
            return v / 4294967296d;
        }

        public int NextInt(int max) => (int)(Roll() * max);

        T Pick<T>(IList<T> values) => values[NextInt(values.Count)];

        public void Log(string text)
        {
            Journal.Add(Date.ToString("yyyy-MM-dd") + "  " + text);
            if (Journal.Count > 200)
                Journal.RemoveAt(0);
        }

        public void Notify(string title, string text, List<int> joinedOfficers = null)
        {
            Log(text);
            Notices.Add(new CampaignNotice { Title = title, Message = Journal[^1], JoinedOfficers = joinedOfficers });
        }

        void NotifyArrivals(string title, List<(int id, string message)> arrivals)
        {
            if (arrivals.Count > 0)
                Notify(title, string.Join("\n", arrivals.Select(a => a.message)), arrivals.Select(a => a.id).ToList());
        }

        public bool Alive(int nation) => Ports.Any(p => p.Sovereign == nation);

        public bool War(int a, int b) => Nations[a].Wars.Contains(b);

        public Officer Assigned(Duty duty, int seat) =>
            People.FirstOrDefault(o => o.Duty == duty && o.Seat == seat && o.Captor < 0);

        public bool Assign(Officer o, Duty duty, int seat)
        {
            if (o == null || o.Captor >= 0 || o.Duty == Duty.Head || duty == Duty.Head)
                return false;
            int owner = duty switch
            {
                Duty.Fleet => Fleets.Find(f => f.Id == seat)?.Country ?? -1,
                Duty.Division => Divisions.Find(d => d.Id == seat)?.Country ?? -1,
                Duty.Marines => Corps.Find(c => c.Id == seat)?.Country ?? -1,
                Duty.Captain => Hulls.Find(h => h.Id == seat)?.Country ?? -1,
                Duty.Colonel => Regiments.Find(r => r.Id == seat)?.Country ?? -1,
                _ => o.Country,
            };
            if (
                owner != o.Country
                || (duty is Duty.Yard or Duty.Design or Duty.Army && seat != owner)
            )
                return false;
            var old = Assigned(duty, seat);
            if (old != null && duty != Duty.Reserve)
                old.Duty = Duty.Reserve;
            o.Duty = duty;
            o.Seat = seat;
            return true;
        }

        public int Level(Duty duty, int seat, Skill skill) =>
            Assigned(duty, seat)?.Levels[(int)skill] ?? 1;

        internal WorldShipDesign ShipDesign(Hull h) => h.Design == -1 ? Library.Transport : Library.Designs[h.Design];
        public ShipClass Spec(Hull h) => ShipDesign(h).Specification;

        public double Tons(Hull h) => Spec(h).displacementTons;

        public void RefreshPortForces()
        {
            foreach (var p in Ports)
            {
                p.StationedFleet = default;
                p.ShipActivity = default;
                p.StationedRegiments = 0;
            }
            foreach (var r in Regiments)
                if (r.Port >= 0 && r.RecruitDaysLeft == 0)
                    Ports[r.Port].StationedRegiments++;
            foreach (var h in Hulls)
            {
                if (h.Port < 0) continue;
                var p = Ports[h.Port];
                if (h.BuildDaysLeft > 0) p.ShipActivity.building++;
                if (h.RepairDaysLeft > 0) p.ShipActivity.repairing++;
                if (h.Division < 0)
                {
                    if (h.UnassignedAtPort) p.ShipActivity.unassigned++;
                    continue;
                }
                p.StationedFleet.ships++;
                p.StationedFleet.tons += Tons(h);
            }
        }

        public double Points(Hull h) => ShipDesign(h).Points;

        public void Bind(
            Catalog library,
            WorldSeaChart chart,
            string links,
            byte[] owners,
            Func<int, HistoricalAppearance.Context, string> generate
        )
        {
            Library = library;
            Chart = chart;
            appearance = generate;
            // Pending encounters in older saves kept their draw order. A suspended battle already has its deployment.
            foreach (var battle in Battles.Skip(string.IsNullOrEmpty(BattleXml) ? 0 : 1))
            {
                foreach (var side in new[] { battle.A, battle.B })
                    side.Ships = ByDivisionLeadTonnage(SortieWarships(side)).Select(h => h.Id).ToList();
            }
            RetiredShips ??= new();
            foreach (var h in Hulls) h.History ??= new();
            if (Version == 1)
            {
                Fleets ??= new();
                foreach (var d in Divisions)
                    d.Fleet = -1;
                AssemblePortFleets(true);
            }
            if (Version < 5)
                ResettleDisplacedOfficers();
            if (Version < 8)
            {
                double previousMultiplier = Version < 6 ? 1.1 : 1.4;
                foreach (var nation in Nations)
                    nation.BaseIncome *= StartingIncomeMultiplier / previousMultiplier;
            }
            if (Version < 7) MigrateDailyWork();
            if (Version == 9)
            {
                // Older saves made occupations permanent. Preserve their existing map as the legal frontier.
                foreach (var p in Ports) p.Sovereign = p.Owner;
                Conflicts = new(); Treaties = new(); PeaceOffers = new(); CouncilPeaceTarget = -1;
                foreach (var n in Nations)
                    foreach (int enemy in n.Wars.Where(id => n.Id < id)) RecordWar(n.Id, enemy);
            }
            if (Version < 11)
            {
                Aggression = DefaultAggression;
                Relations = new(); Requests = new();
                foreach (var n in Nations) n.Overlord = -1;
                foreach (var w in Conflicts)
                {
                    if (w.Id == 0) w.Id = ++Serial;
                    foreach (var entry in w.Frontier) entry.Capital = Nations[entry.Sovereign].Capital == entry.Port;
                    w.AttackingPartners ??= new(); w.DefendingPartners ??= new(); w.Called ??= new();
                }
            }
            if (Version < 13)
                foreach (var trip in Trips.Where(t => t.Army || t.SingleRegiment))
                {
                    trip.LastSeaRegion = trip.Origin;
                    if (!trip.InterceptionFought) continue;
                    var pending = Battles.Find(b => b.Id == trip.InterceptionId);
                    // A resolved legacy battle has no stored location. Keep its old exemption at both ends.
                    trip.InterceptedRegions = pending != null ? new() { pending.Region } : new() { trip.Origin, trip.Destination };
                }
            Notices ??= new();
            if (Version < 14)
            {
                foreach (var nation in Nations)
                    for (int i = 0; i < nation.Slots.Count; i++)
                        nation.Slots[i].Number = i + 1;
                // Older pending reports kept the signed grade only in the prestige field of the summary.
                foreach (var notice in Notices.Where(n => n.NavalSides != null))
                    foreach (var side in notice.NavalSides)
                    {
                        string prestige = side.Outcome?.Split('·').ElementAtOrDefault(1);
                        int.TryParse(prestige?.Trim().Split(' ').Last(), out side.Grade);
                    }
            }
            Version = CurrentVersion;
            FailedConvoys ??= new();
            foreach (var nation in Nations)
                nation.FavoriteDesigns ??= new();
            OfficerFilter ??= OfficerPoolFilter.All(library.People);
            if (!LocalShipNames)
            {
                foreach (var h in Hulls)
                    if (h.Name?.EndsWith(" " + h.Id, StringComparison.Ordinal) == true)
                        h.Name = null;
                LocalShipNames = true;
            }
            foreach (var h in Hulls.Where(h => string.IsNullOrEmpty(h.Name)).OrderBy(h => h.Id))
                h.Name = NewShipName(h, h.Country);
            foreach (var r in Regiments.Where(r => string.IsNullOrEmpty(r.Name)).OrderBy(r => r.Id))
                r.Name = NewRegimentName(r.Country);
            foreach (var c in Corps.Where(c => string.IsNullOrEmpty(c.Name)).OrderBy(c => c.Id))
                c.Name = NewCorpsName(c.Country);
            foreach (var d in Divisions.Where(d => string.IsNullOrEmpty(d.Name)).OrderBy(d => d.Id))
                d.Name = DivisionName(d.Country, d.Type);
            foreach (var person in People)
                person.History ??= new();
            foreach (var landing in Landings)
            {
                landing.SetUpGarrisons(Ports[landing.Port].Owner);
                landing.AttackingOfficers ??= new();
                landing.DefendingOfficers ??= new();
            }
            routes = new();
            PortLinks = new();
            var byName = Ports.ToDictionary(p => p.Name);
            foreach (var p in Ports)
            {
                p.Neighbors = new();
                // Only an uninterrupted legacy run has an exact recoverable exposure.
                if (p.BombardmentDays > 0 && p.BombardmentDays != p.ConsecutiveBombardmentDays)
                    p.BombardmentExposure = 0;
                p.BombardmentDays = 0;
                ClearEndedBombardment(p);
                if (Nations.Count > 0)
                    p.Nation = Nations[p.Owner];
            }
            foreach (var n in Nations)
                n.CapitalPort = Ports[n.Capital];
            foreach (var row in links.Trim().Split('\n').Skip(1))
            {
                var pair = row.Trim().Split(',');
                var a = byName[pair[0]];
                var b = byName[pair[1]];
                PortLinks.Add((a, b));
                a.Neighbors.Add(b);
                b.Neighbors.Add(a);
            }
            regions = new PortRegionOwners(owners, byName, chart.PolarLimit);
        }

        public static NationalState Create(
            DateTime start,
            int seed,
            int countries,
            int overseas,
            bool predefined,
            Catalog lib,
            WorldSeaChart chart,
            string csv,
            string links,
            byte[] owners,
            Func<int, HistoricalAppearance.Context, string> generate,
            OfficerPoolFilter officerFilter = null,
            bool historicalGeography = false,
            bool preferHistoricalOfficers = true,
            StartingShipClasses shipClasses = StartingShipClasses.PreferHistorical,
            bool tutorial = false
        )
        {
            var s = new NationalState
            {
                Day = (start - Epoch).Days,
                StartDay = (start - Epoch).Days,
                RandomState = seed == 0 ? 0x6d2b79f5u : unchecked((uint)seed),
                PreferAppearance = predefined,
                HistoricalGeography = historicalGeography,
                OfficerFilter = officerFilter ?? OfficerPoolFilter.All(lib.People),
            };
            foreach (var line in csv.Trim().Split('\n').Skip(1))
            {
                var f = line.Trim().Split(',');
                float N(int i) => float.Parse(f[i], CultureInfo.InvariantCulture);
                s.Ports.Add(
                    new ChartPort
                    {
                        Id = s.Ports.Count,
                        Name = f[0],
                        Location = new Vector2(N(2), N(1)),
                        Entrance = chart.Approach(new Vector2(N(4), N(3))),
                    }
                );
            }
            if (historicalGeography)
                HistoricalGeographyData.Assign(s, start);
            else
                s.AssignNations(countries, overseas);
            for (int i = 0; i < s.Nations.Count; i++)
                s.Nations[i].Id = i;
            foreach (var p in s.Ports)
            {
                p.OriginalOwner = p.Sovereign = p.Owner = p.Nation.Id;
                p.Control = new double[s.Nations.Count];
                p.Input = new double[s.Nations.Count];
            }
            s.Bind(lib, chart, links, owners, generate);
            if (tutorial)
            {
                s.SetUpIncheon();
                return s;
            }
            s.RemainingTemplates = lib.People.Where(s.OfficerFilter.Includes)
                .OrderBy(_ => s.Roll()).Select(p => p.objectId).ToList();
            s.GenerateStartingShips(start.Year, historicalGeography ? shipClasses : StartingShipClasses.Random);
            s.DistributeStartingShips();
            foreach (var h in s.Hulls)
                s.Group(h);
            s.AssemblePortFleets(false);
            var shipsByCountry = s.Hulls.ToLookup(h => h.Country);
            var allowances = s.Nations.Select(n => shipsByCountry[n.Id].Count() / 3 + 3).ToArray();
            var allotments = s.StartingOfficerAllotments(allowances, s.RemainingTemplates.Count);
            if (historicalGeography && preferHistoricalOfficers)
                s.RecruitDomesticOfficers(allotments);
            foreach (var n in s.Nations)
            {
                var ships = shipsByCountry[n.Id];
                for (int i = 0; i < allotments[n.Id]; i++)
                    s.Recruit(n.Id);
                var head = s
                    .People.Where(o => o.Country == n.Id)
                    .OrderByDescending(o => o.Levels[(int)Skill.Political])
                    .FirstOrDefault();
                if (head != null)
                {
                    head.Duty = Duty.Head;
                    head.Seat = n.Id;
                }
                var corps = s.NewCorps(n.Capital);
                int regiments = Math.Min(MaxStartingRegiments, s.Ports.Count(p => p.Owner == n.Id));
                for (int i = 0; i < regiments; i++)
                    s.AddRegiment(n.Capital, corps.Id, 0);
                s.Staff(n.Id);
                var ports = s.Ports.Where(p => p.Owner == n.Id).ToList();
                n.Manpower = ships.Sum(h => h.Crew) + regiments * Regiment.Establishment;
                n.BaseIncome = (ships.Sum(s.Points) / 50 + regiments * 200 * s.ArmyFactor(n.Id)) * StartingIncomeMultiplier;
                n.Cash = Math.Max(10000, n.BaseIncome * 12);
                foreach (var port in ports)
                {
                    port.FundIncome = n.BaseIncome / ports.Count;
                    port.ManpowerIncome = n.Manpower / 60 / ports.Count;
                }
            }
            s.UpdateControl(true);
            return s;
        }

        static bool InDesignWindow(int referenceYear, int year) =>
            referenceYear >= year - 10 && referenceYear <= year;

        internal const int LastTorpedoBoatQuotaYear = 1909;

        // Catalog variants use "Class (year)" or "Class (ship, year)".
        // Keep other qualifiers, such as hull numbers, as part of the name.
        static (Country, ShipType, string) StartingClassKey(WorldShipDesign design)
        {
            var s = design.Specification;
            string name = s.name.english?.Trim() ?? "";
            int open = name.LastIndexOf('(');
            if (open > 0 && name.EndsWith(")", StringComparison.Ordinal))
            {
                int start = Math.Max(open, name.LastIndexOf(',')) + 1;
                string suffix = name.Substring(start, name.Length - start - 1).Trim();
                if (suffix == s.referenceYear.ToString(CultureInfo.InvariantCulture))
                    name = name.Substring(0, open).TrimEnd();
            }
            return (s.country, s.type, name.Length == 0 ? s.objectId : name);
        }

        void GenerateStartingShips(int year, StartingShipClasses mode)
        {
            var eligible = Library.Designs.Where(d => InDesignWindow(d.Specification.referenceYear, year)).ToList();
            var families = eligible.ToDictionary(d => d.Id, StartingClassKey);
            var byCountry = eligible.Where(d => d.Specification.country != Country.General)
                .ToLookup(d => d.Specification.country, d => d.Id);
            var byType = eligible.ToLookup(d => d.Specification.type, d => d.Id);
            var quotas = new[]
            {
                (ShipType.Battleship, 1), (ShipType.ArmoredCruiser, 1),
                (ShipType.LightCruiser, 2), (ShipType.TorpedoBoat, year <= LastTorpedoBoatQuotaYear ? 2 : 0),
                (ShipType.Destroyer, 1)
            };
            ShipType TypeOf(int id) => Library.Designs[id].Specification.type;
            int Variant(List<int> ids) => ids.Count == 1 ? ids[0] : Pick(ids);
            void Unlock(ChartNation nation, IEnumerable<int> pool, int count)
            {
                var candidates = pool.GroupBy(id => families[id]).Select(g => g.ToList()).ToList();
                var used = nation.Designs.Select(id => families[id]).ToHashSet();
                while (count-- > 0 && candidates.Count > 0)
                {
                    var distinct = candidates.Where(g => !used.Contains(families[g[0]])).ToList();
                    var group = Pick(distinct.Count > 0 ? distinct : candidates);
                    int id = Variant(group);
                    nation.Designs.Add(id);
                    used.Add(families[id]);
                    group.Remove(id);
                    if (group.Count == 0) candidates.Remove(group);
                }
            }

            // Keep fleet sizes independent of the class preference for a given seed.
            var stations = Ports.Select(p => (Port: p, Count: 2 + NextInt(4))).ToLookup(x => x.Port.Nation.Id);
            foreach (var n in Nations)
            {
                var domestic = byCountry[HistoricalGeographyData.LibraryCountry(n.HistoricalKey)];
                if (mode == StartingShipClasses.FullHistorical)
                    n.Designs.AddRange(domestic);
                foreach (var (type, quota) in quotas)
                {
                    if (quota == 0) continue; // Full Historical still keeps domestic TBs above.
                    if (mode == StartingShipClasses.PreferHistorical)
                        Unlock(n, domestic.Where(id => TypeOf(id) == type), quota);
                    int minimum = mode == StartingShipClasses.FullHistorical ? 1 : quota;
                    int missing = minimum - n.Designs.Count(id => TypeOf(id) == type);
                    if (missing > 0)
                        Unlock(n, byType[type].Except(n.Designs), missing);
                }
            }

            foreach (var n in Nations)
            {
                var groups = n.Designs.GroupBy(id => Category(TypeOf(id)))
                    .Select(g => (Weight: g.Key == ShipCategory.Cruiser ? 60 : 20,
                        Classes: g.GroupBy(id => families[id]).Select(f => f.ToList()).ToList())).ToList();
                int totalWeight = groups.Sum(g => g.Weight);
                foreach (var (port, count) in stations[n.Id])
                    for (int i = 0; i < count; i++)
                    {
                        int roll = NextInt(totalWeight);
                        var group = groups.First(g => (roll -= g.Weight) < 0);
                        AddHull(port, Variant(Pick(group.Classes)));
                    }
            }
        }

        void RecruitDomesticOfficers(int[] vacancies)
        {
            // Finish all domestic draws before any nation takes a random officer from the rest.
            var pools = RemainingTemplates.Select(Library.Template).ToLookup(p => p.historicalCountry);
            var recruited = new HashSet<string>();
            foreach (var group in Nations.GroupBy(n => HistoricalGeographyData.LibraryCountry(n.HistoricalKey)))
            {
                if (group.Key == Country.General || !pools.Contains(group.Key)) continue;
                // Rival governments draw proportionally from the same shuffled national pool.
                var pool = new Stack<Leader>(pools[group.Key]);
                var countries = group.ToList();
                var counts = StartingOfficerAllotments(countries.Select(n => vacancies[n.Id]).ToArray(), pool.Count);
                for (int i = 0; i < countries.Count; i++)
                {
                    int id = countries[i].Id;
                    vacancies[id] -= counts[i];
                    for (int j = 0; j < counts[i]; j++)
                    {
                        var person = pool.Pop();
                        AddOfficer(id, person);
                        recruited.Add(person.objectId);
                    }
                }
            }
            RemainingTemplates.RemoveAll(recruited.Contains);
        }

        int[] StartingOfficerAllotments(int[] allowances, int available)
        {
            int total = allowances.Sum();
            if (available >= total) return allowances;

            // Largest remainder apportionment. The world seed breaks ties between equal remainders.
            var shares = allowances.Select(posts => posts * (long)available).ToArray();
            var counts = shares.Select(share => (int)(share / total)).ToArray();
            int extra = available - counts.Sum();
            if (extra > 0)
                foreach (int nation in Enumerable.Range(0, counts.Length)
                    .OrderByDescending(i => shares[i] % total).ThenBy(_ => Roll()).Take(extra))
                    counts[nation]++;
            return counts;
        }

        void DistributeStartingShips()
        {
            const int maxRounds = 6;
            var tonnage = Hulls.ToDictionary(h => h.Id, Tons);
            var stationed = new double[Ports.Count];
            foreach (var h in Hulls)
                stationed[h.Port] += tonnage[h.Id];
            var byCountry = Hulls.OrderByDescending(h => tonnage[h.Id]).ToLookup(h => h.Country);
            var borders = Ports.Where(p => p.Neighbors.Any(q => q.Owner != p.Owner)).ToLookup(p => p.Owner);
            var target = new double[Ports.Count];

            for (int round = 0; round < maxRounds; round++)
            {
                bool moved = false;
                foreach (var n in Nations)
                {
                    var fronts = borders[n.Id];
                    if (!fronts.Any())
                        continue;
                    double totalWeight = 0;
                    foreach (var p in fronts)
                    {
                        // Even an empty foreign port contributes its own control tonnage.
                        target[p.Id] = p.Neighbors.Where(q => q.Owner != n.Id)
                            .Sum(q => PortControlTons + stationed[q.Id]);
                        totalWeight += target[p.Id];
                    }
                    var ships = byCountry[n.Id];
                    double scale = ships.Sum(h => tonnage[h.Id]) / totalWeight;
                    foreach (var p in fronts)
                        target[p.Id] *= scale;

                    // Empty interior stations first. On the frontier, move only if the
                    // transfer reduces the sum of squared deviations from the targets.
                    foreach (var h in ships.OrderBy(h => target[h.Port] > 0).ToArray())
                    {
                        int from = h.Port;
                        double tons = tonnage[h.Id];
                        double surplus = stationed[from] - target[from];
                        if (target[from] > 0 && surplus <= 0)
                            continue;
                        var to = fronts.OrderByDescending(p => target[p.Id] - stationed[p.Id])
                            .ThenBy(p => WorldSeaChart.Miles(Ports[from].Entrance, p.Entrance)).First();
                        if (from == to.Id || (target[from] > 0 && surplus + target[to.Id] - stationed[to.Id] <= tons + 1e-6))
                            continue;
                        stationed[from] -= tons;
                        stationed[to.Id] += tons;
                        h.Port = to.Id;
                        moved = true;
                    }
                }
                if (!moved)
                    break;
            }
        }

        Officer Recruit(int nation)
        {
            while (RemainingTemplates.Count > 0)
            {
                var id = RemainingTemplates[^1];
                RemainingTemplates.RemoveAt(RemainingTemplates.Count - 1);
                var template = Library.Template(id);
                if (template == null) continue;
                return AddOfficer(nation, template);
            }
            return null;
        }

        public Officer RecruitVolunteer() => AddOfficer(Player, null);

        Officer AddOfficer(int nation, Leader leader)
        {
            var officer = new Officer
            {
                Id = ++Serial,
                Country = nation,
                Names = leader?.name.Clone() ?? new GlobalString { english = VolunteerName() },
                Portrait = leader?.portraitReference?.Clone() ?? new PictureReference(),
                Traits = leader == null ? new() : new(leader.traits),
                Appearance = PreferAppearance && !string.IsNullOrWhiteSpace(leader?.umaAppearance)
                    ? leader.umaAppearance : appearance(NextInt(int.MaxValue), new HistoricalAppearance.Context(Date.Year,
                        HistoricalGeography ? HistoricalGeographyData.LibraryCountry(Nations[nation].HistoricalKey)
                            : leader?.historicalCountry ?? Country.General, leader?.backgrounds)),
            };
            const LeaderSkillLevel unknown = LeaderSkillLevel.Unknown;
            FillRatings(officer.Levels, (int)Skill.NavalTactical, leader?.navalTactical ?? unknown,
                leader?.navalOperational ?? unknown, leader?.navalStrategic ?? unknown);
            FillRatings(officer.Levels, (int)Skill.LandTactical, leader?.landTactical ?? unknown,
                leader?.landOperational ?? unknown, leader?.landStrategic ?? unknown);
            var political = leader?.political ?? unknown;
            officer.Levels[(int)Skill.Political] = political == unknown ? RollPrior() : (int)political - 1;
            People.Add(officer);
            return officer;
        }

        int RollPrior()
        {
            double roll = Roll();
            return roll < .30 ? 0 : roll < .80 ? 1 : roll < .95 ? 2 : roll < .99 ? 3 : 4;
        }

        void FillRatings(int[] levels, int offset, LeaderSkillLevel tactical, LeaderSkillLevel operational, LeaderSkillLevel strategic)
        {
            // The campaign stores ratings from 0 to 4. Unknown becomes -1.
            int t = (int)tactical - 1, o = (int)operational - 1, s = (int)strategic - 1;
            int StepFrom(int rank) => Math.Clamp(rank + NextInt(3) - 1, 0, 4);
            if (t < 0 && o < 0 && s < 0)
                t = RollPrior();
            if (o < 0 && t >= 0 && s >= 0)
            {
                int low = Math.Max(0, Math.Max(t, s) - 1);
                int high = Math.Min(4, Math.Min(t, s) + 1);
                // Incompatible observations: use the nearest middle grade(s).
                if (low > high) { low = (t + s) / 2; high = (t + s + 1) / 2; }
                o = low + NextInt(high - low + 1);
            }
            if (o < 0) o = StepFrom(t >= 0 ? t : s);
            levels[offset] = t < 0 ? StepFrom(o) : t;
            levels[offset + 1] = o;
            levels[offset + 2] = s < 0 ? StepFrom(o) : s;
        }

        static readonly string[] GivenNames = { "Morgan", "Rowan", "Alexis", "Francis", "Marian", "Camille",
            "Ellis", "Robin", "Ariel", "Claude", "Sidney", "August", "Emery", "Jules", "Laurence", "Ellery" };
        static readonly string[] FamilyRoots = { "Ash", "Bell", "Black", "Bram", "Briar", "Brook", "Fair",
            "Green", "Hart", "Hazel", "Kirk", "Lark", "Oak", "Raven", "Thorn", "West", "Whit", "Wood" };
        static readonly string[] FamilyEndings = { "bridge", "brook", "burn", "by", "croft", "dale", "field",
            "ford", "hall", "hurst", "land", "ley", "mere", "mont", "shaw", "stone", "well", "wick", "worth" };

        string VolunteerName()
        {
            var used = People.Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            string name;
            for (int attempt = 0; ; attempt++)
            {
                name = Pick(GivenNames) + " " + Pick(FamilyRoots) + Pick(FamilyEndings);
                if (!used.Contains(name)) return name;
                if (attempt == 15) return NumberedName(name, used);
            }
        }

        Hull AddHull(ChartPort p, int design)
        {
            var h = new Hull
            {
                Id = ++Serial,
                Country = p.Owner,
                Port = p.Id,
                Design = design,
            };
            h.Crew = h.Complement = Spec(h).complementMen;
            h.Name = NewShipName(h, h.Country);
            Hulls.Add(h);
            return h;
        }

        string NewShipName(Hull ship, int country) => NumberedName(Spec(ship).name.GetShortName(),
            Hulls.Where(h => h.Country == country).Select(h => h.Name));
        string NewCorpsName(int country) => NumberedName("Marine Force",
            Corps.Where(c => c.Country == country).Select(c => c.Name));
        string NewRegimentName(int country) => NumberedName("Regiment",
            Regiments.Where(r => r.Country == country).Select(r => r.Name));
        string DivisionName(int country, ShipType type) => NumberedName(ShipClass.GetAcronymFor(type) + " Div",
            Divisions.Where(d => d.Country == country).Select(d => d.Name));

        static string NumberedName(string stem, IEnumerable<string> existing)
        {
            string prefix = stem + " ";
            var used = existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
            int number = 1;
            while (used.Contains(prefix + number))
                number++;
            return prefix + number;
        }

        public Division Group(Hull h, Division into = null, bool newDivision = false)
        {
            if (!h.Ready || h.Port < 0)
                return null;
            return AssignDivisionAtPort(h, into, newDivision);
        }

        Division AssignDivisionAtPort(Hull h, Division into = null, bool newDivision = false)
        {
            var type = Spec(h).type;
            bool Fits(Division d) =>
                d.Country == h.Country
                && d.Port == h.Port
                && d.Type == type
                && DivisionSize(d) < DivisionCapacity;
            if (into != null && !Fits(into))
                return null;
            into ??= newDivision ? null : Divisions.FirstOrDefault(Fits);
            into ??= NewDivision(h, -1);
            bool wasGrouped = h.Division >= 0;
            h.Division = into.Id;
            if (wasGrouped)
                CleanDivisions();
            return into;
        }

        Division NewDivision(Hull ship, int fleet)
        {
            var type = Spec(ship).type;
            var division = new Division
            {
                Id = ++Serial, Country = ship.Country, Port = ship.Port, Fleet = fleet,
                Type = type, Name = DivisionName(ship.Country, type)
            };
            Divisions.Add(division);
            return division;
        }

        public void Detach(Hull h)
        {
            if (h.Port < 0 || h.Division < 0)
                return;
            h.Division = -1;
            CleanDivisions();
        }

        void CleanDivisions()
        {
            foreach (var d in Divisions.Where(d => !Hulls.Any(h => h.Division == d.Id)).ToArray())
            {
                var o = Assigned(Duty.Division, d.Id);
                if (o != null)
                    o.Duty = Duty.Reserve;
                Trips.RemoveAll(t => !t.Army && t.Unit == d.Id);
                Divisions.Remove(d);
            }
            RemoveEmptyFleets();
        }

        public Marines NewCorps(int port) => CreateCorps(port, Ports[port].Owner);

        Marines CreateCorps(int port, int country)
        {
            var c = new Marines
            {
                Id = ++Serial,
                Country = country,
                Name = NewCorpsName(country),
                Port = port,
            };
            Corps.Add(c);
            return c;
        }

        void AddRegiment(int port, int corps, int buildDays)
        {
            int country = Ports[port].Owner;
            Regiments.Add(new Regiment { Id = ++Serial, Name = NewRegimentName(country),
                Port = port, Country = country, Corps = corps, RecruitDaysLeft = buildDays });
        }

        public double Share(int port, int a, int b)
        {
            var v = Ports[port].Control;
            double sum = v[a] + v[b];
            return sum == 0 ? 0 : v[a] / sum;
        }

        internal bool Active(Division d) =>
            d.Port >= 0
            && d.Fleet >= 0 && Assigned(Duty.Fleet, d.Fleet) != null
            && Assigned(Duty.Division, d.Id) != null;

        const double PortControlTons = 2500;

        public void RefreshContributions()
        {
            foreach (var p in Ports)
            {
                Array.Clear(p.Input, 0, p.Input.Length);
                p.Input[p.Owner] = PortControlTons;
                (p.ActiveShips ??= new()).Clear();
            }
            var ready = Hulls.Where(h => h.Division >= 0 && h.Ready).ToLookup(h => h.Division);
            foreach (var d in Divisions.Where(Active))
            {
                var p = Ports[d.Port];
                var ships = ready[d.Id];
                var count = ships.Count();
                if (count == 0) continue;
                double tons = ships.Sum(Tons);
                void AddForce(ChartPort region)
                {
                    var key = (d.Country, d.Type);
                    region.Input[d.Country] += tons;
                    region.ActiveShips.TryGetValue(key, out int previous);
                    region.ActiveShips[key] = previous + count;
                }
                AddForce(p);
                foreach (var n in p.Neighbors)
                    AddForce(n);
            }
            foreach (var p in Ports)
            {
                bool HasShips(int country) => p.Input[country] > (p.Owner == country ? PortControlTons : 0);
                var landing = Landings.Find(l => l.Port == p.Id);
                bool CanFight(ChartNation n) => HasShips(n.Id) && n.Wars.Any(HasShips)
                    || landing != null && (n.Id == landing.Attacker || n.Id == p.Owner)
                        && War(landing.Attacker,p.Owner) && (HasShips(landing.Attacker) || HasShips(p.Owner));
                p.PlayerEncounterPossible = Player >= 0 && CanFight(Nations[Player]);
                if (Lesson == null)
                    p.EncounterPossible = p.PlayerEncounterPossible || Nations.Any(CanFight);
                else
                {
                    // The lesson has just one scheduled contact. Keep the map and queue in sync.
                    p.PlayerEncounterPossible &= p == Lesson.Incheon && Lesson.BeforeBattle == null;
                    p.EncounterPossible = p.PlayerEncounterPossible;
                    if (p.EncounterPossible) p.EncounterDurationDays = IncheonExercise.ContactDays;
                }
                if (!p.EncounterPossible)
                {
                    p.EncounterProgress = 0;
                    p.EncounterDurationDays = 0;
                }
                else if (p.EncounterDurationDays == 0)
                    p.EncounterDurationDays = 50 + NextInt(101);
            }
        }

        internal sealed class NavalPreview
        {
            public ChartPort Port;
            public readonly List<(ChartNation nation, double tons, double control, double share, string ships)> Forces = new();
            public string Description;
        }

        internal NavalPreview PreviewEncounter(ChartPort p)
        {
            var preview = new NavalPreview { Port = p };
            var fleets = p.ActiveShips.Keys.Select(k => k.country).ToHashSet();
            // An unescorted landing convoy can face its opponent even without a fleet.
            var landing = Landings.Find(l => l.Port == p.Id);
            bool Rival(int enemy) => fleets.Contains(Player) && fleets.Contains(enemy)
                || landing != null && (landing.Attacker == Player && p.Owner == enemy
                    || landing.Attacker == enemy && p.Owner == Player);
            var sides = Nations[Player].Wars.Where(Rival).Prepend(Player).ToList();
            double totalControl = sides.Sum(id => p.Control[id]);
            var details = new List<string>(sides.Count);
            foreach (int country in sides)
            {
                bool convoy = !fleets.Contains(country);
                string ships = convoy ? "6" + ShipClass.GetAcronymFor(ShipType.Transport)
                    : string.Join(" ", p.ActiveShips.Where(kv => kv.Key.country == country)
                        .OrderBy(kv => kv.Key.type)
                        .Select(kv => $"{kv.Value}{ShipClass.GetAcronymFor(kv.Key.type)}"));
                double tons = convoy ? 6 * Library.Transport.Specification.displacementTons
                    : p.Input[country] - (country == p.Owner ? PortControlTons : 0);
                double share = totalControl > 0 ? p.Control[country] / totalControl : 0;
                preview.Forces.Add((Nations[country], tons, p.Control[country], share, ships));
                string composition = convoy ? L("6 unescorted transports") : ships;
                details.Add(F($"{Nations[country].DisplayName} · {tons:N0} t · Control {p.Control[country]:N0} ({share:P1})\n{composition}"));
            }
            preview.Description = string.Join("\n", details);
            return preview;
        }

        static double NextControl(ChartPort p, int country) => p.Control[country] * .98 + p.Input[country];

        void UpdateControl(bool initial = false)
        {
            RefreshContributions();
            foreach (var p in Ports)
                for (int i = 0; i < Nations.Count; i++)
                    p.Control[i] = initial ? p.Input[i] / .02 : NextControl(p, i);
        }

        public void AdvanceDay()
        {
            if (Ended || Player < 0 || CouncilPending || Requests.Count > 0 || PeaceOffers.Count > 0 || Battles.Count > 0 || PendingEvents.Count > 0 || Notices.Count > 0)
                return;
            var previous = Date;
            Day++;
            FailedConvoys.RemoveAll(f => f.RetryDay <= Day);
            ExpireAccess();
            MoveUnits();
            UpdateControl();
            AdvanceLand();
            RecoverPersonnel();
            EnforceArmsLimits();
            AdvanceProduction(previous);
            if (Ended)
                return;
            if (Date.Month != previous.Month) Monthly();
            if (Lesson != null)
            {
                // Run movement, control, combat and the economy, without unrelated AI orders or events.
                AdvanceExercise();
                return;
            }
            if (Date.Month != previous.Month)
            {
                ConsiderPeace();
                MonthlyDiplomacy();
                Events();
            }
            if (Date.Year != previous.Year)
                foreach (var n in Nations.Where(n => Alive(n.Id)).OrderBy(_ => Roll()).ToArray())
                {
                    var recruit = Recruit(n.Id);
                    if (recruit != null && n.Id == Player)
                        Notify("New officer", F($"{recruit.Name} entered service."), new List<int> { recruit.Id });
                }
            if (Day % 7 == 0 && !Ended)
                foreach (var n in Nations.Where(n => n.Id != Player && Alive(n.Id)))
                    Think(n);
            GenerateBattles();
            InviteCouncilToday();
        }
    }
}
