using static Campaign3.CampaignText;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Unity;
using NavalCombatCore;
using UnityEngine;
using UnityEngine.SceneManagement;
using YYZ;

namespace Campaign3
{
    internal sealed partial class NationalState
    {
        public string BattleXml;
        internal ShipPaintScheme PaintFor(Hull ship)
        {
            if (ship.PaintScheme != ShipPaintScheme.Auto) return ship.PaintScheme;
            int fleetId = FleetOf(ship);
            var fleet = Fleets.Find(f => f.Id == fleetId && f.Country == ship.Country);
            if (fleet != null && fleet.PaintScheme != ShipPaintScheme.Auto) return fleet.PaintScheme;
            return DesignPaint(ship.Country, Spec(ship));
        }

        internal Country PaintCountry(int country) => HistoricalGeographyData.LibraryCountry(Nations[country].HistoricalKey);

        internal ShipPaintScheme DesignPaint(int country, ShipClass spec)
        {
            var nation = Nations[country];
            return ShipPaintRules.National(PaintCountry(country), Date.Year, nation.Wars.Count > 0, spec.type);
        }
        public static string SavePath =>
            Path.Combine(Application.persistentDataPath, "CampaignPrototype3-v1.json");

        public void Save()
        {
            // Training sorties and their checkpoints live only for this tutorial session.
            if (Lesson != null) return;
            var path = SavePath;
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(this));
            if (File.Exists(path))
                File.Replace(path + ".tmp", path, null);
            else
                File.Move(path + ".tmp", path);
        }

        public static NationalState Read()
        {
            return DeserializeSave(File.ReadAllText(SavePath));
        }

        internal static NationalState DeserializeSave(string json)
        {
            var state = JsonUtility.FromJson<NationalState>(json);
            if (state == null || state.Version != CurrentVersion || state.Player < 0 || state.Ports.Count == 0)
                throw new InvalidDataException(L("Unsupported campaign save."));
            if (!ClockRates.Contains(state.ClockRate))
                state.ClockRate = 1;
            return state;
        }

        int RollBattleStartMinute(ActionType type) => type == ActionType.TorpedoRaid
            ? (22 * 60 + NextInt(5 * 60 + 1)) % (24 * 60)
            : 7 * 60 + NextInt(9 * 60 + 1);

        void RollBattleWeather(Encounter encounter)
        {
            encounter.SeaStateBeaufort = NextInt(5);
            encounter.Visibility = (5 + NextInt(5)) switch
            {
                5 => VisibilityDescription.Haze,
                6 => VisibilityDescription.LightHaze,
                7 => VisibilityDescription.Clear,
                8 => NextInt(2) == 0 ? VisibilityDescription.VeryClear1 : VisibilityDescription.VeryClear2,
                _ => VisibilityDescription.ExceptionallyClear,
            };
        }

        internal TimeSpan BattleTimeZone(Encounter e) =>
            TimeSpan.FromHours(ScenarioState.GetTimeZoneOffset(Ports[e.Region].Location.x));

        internal static void ApplyCrew(ShipLog ship, double ratio, System.Random random)
        {
            ship.crewDamageControlFactor = ratio;
            if (ratio >= 1) return;
            foreach (var mount in ship.batteryStatus.SelectMany(b => b.mountStatus))
                if (random.NextDouble() >= ratio) mount.status = MountStatus.Disabled;
            int Hits(List<int> levels)
            {
                int hits = 0;
                while (hits < levels.Count && levels[hits] > levels[0] * ratio) hits++;
                return hits;
            }
            for (int i = 0; i < ship.rapidFiringStatus.Count; i++)
            {
                var battery = ship.rapidFiringStatus[i];
                var record = ship.shipClass.rapidFireBatteryRecords[i];
                battery.portMountHits = Hits(record.barrelsLevelPort);
                battery.starboardMountHits = Hits(record.barrelsLevelStarboard);
            }
        }

        internal NavalGameState Tactical(Encounter e)
        {
            var game = new NavalGameState
            {
                shipClassesBuiltin = true,
                namedShipsBuiltin = true,
                leadersBuiltin = true,
            };
            game.scenarioState.Moonlight = MoonlightMode.Automatic;
            bool raid = e.Type == ActionType.TorpedoRaid;
            game.scenarioState.resolveImmobileShips = NavalGame.PreferredImmobileShipRule(true);
            game.scenarioState.immobileShipRuleChosen = true;
            game.scenarioState.sinkOnStructuralDamage = NavalGame.StructuralDamageSinking;
            game.scenarioState.structuralDamageRuleChosen = true;
            game.scenarioState.leaderRules = NavalGame.PreferredLeaderRules(true);
            game.scenarioState.leaderInfluenceSeed = e.CommandSeed;
            if (e.LocalStartMinute == 0 && !raid) // Midnight is valid for a raid.
                e.LocalStartMinute = RollBattleStartMinute(e.Type);
            // Older pending encounters deserialize visibility as zero (DenseFog), outside codes 5–9.
            if (e.Visibility == VisibilityDescription.DenseFog)
                RollBattleWeather(e);
            game.scenarioState.seaStateBeaufort = e.SeaStateBeaufort;
            game.scenarioState.visibility = e.Visibility;
            var localStart = Date.Date.AddMinutes(e.LocalStartMinute);
            game.scenarioState.dateTime = new DateTimeOffset(localStart, BattleTimeZone(e)).UtcDateTime;
            game.scenarioState.beginDateTime = game.scenarioState.dateTime;
            game.scenarioState.hasEndDateTime = true;
            game.scenarioState.endDateTime = game.scenarioState.dateTime.AddMinutes(raid ? Encounter.RaidDurationMinutes : 180);
            if (raid)
            {
                game.scenarioState.surpriseAttack = true;
                game.scenarioState.awakeDistanceYards = 3000;
            }
            var designs = new Dictionary<int, ShipClass>();
            var leaders = new Dictionary<int, Leader>();
            string LeaderId(Officer o)
            {
                if (o == null)
                    return null;
                if (!leaders.TryGetValue(o.Id, out var l))
                {
                    l = o.Export();
                    leaders.Add(o.Id, l);
                    game.leaders.Add(l);
                }
                return l.objectId;
            }
            void Side(Sortie s, string id)
            {
                var chief = People.Find(o => o.Id == s.Commander);
                var root = new ShipGroup
                {
                    objectId = id,
                    name = new GlobalString { english = Nations[s.Country].Name },
                    type = GroupType.Fleet,
                };
                root.leaderReference.referenceObjectId = LeaderId(chief);
                if (raid && s == e.RaidDefender)
                {
                    root.doctrine.awakeCountdownMinutes.isInherited = false;
                    root.doctrine.awakeCountdownMinutes.value = Encounter.RaidWakeMinutes;
                    root.doctrine.awaking.isInherited = false;
                    root.doctrine.awaking.value = false;
                }
                game.shipGroups.Add(root);
                var ships = SortieHulls(s).ToList();
                void Appoint(Officer o, ShipGroup group, Hull hull)
                {
                    if (o != null)
                        game.leaderAppointments.Add(
                            new LeaderAppointment
                            {
                                leaderObjectId = LeaderId(o),
                                commandObjectId = group.objectId,
                                shipObjectId = "h" + hull.Id,
                                post = LeaderPost.Commander,
                            }
                        );
                }
                if (chief != null) Appoint(
                    chief,
                    root,
                    ships.FirstOrDefault(h =>
                        chief.Duty == Duty.Fleet ? FleetOf(h) == chief.Seat : h.Division == chief.Seat
                    ) ?? ships.First()
                );
                foreach (var division in ships.GroupBy(h => h.Division))
                {
                    var o = Assigned(Duty.Division, division.Key);
                    var group = new ShipGroup
                    {
                        objectId = division.Key < 0 ? "aux-" + id : "d" + division.Key,
                        parentObjectId = id,
                        type = GroupType.Division,
                        name = new GlobalString
                        {
                            english = division.Key < 0 ? "Detached ships" : Divisions.Find(d => d.Id == division.Key).Name,
                        },
                    };
                    group.leaderReference.referenceObjectId = LeaderId(o);
                    root.childrenObjectIds.Add(group.objectId);
                    game.shipGroups.Add(group);
                    Appoint(o, group, division.First());
                    foreach (var h in division)
                    {
                        if (!designs.TryGetValue(h.Design, out var spec))
                        {
                            spec = ShipDesign(h).ToShipClass();
                            game.shipClasses.Add(spec);
                            designs.Add(h.Design, spec);
                        }
                        var named = new NamedShip
                        {
                            objectId = "n" + h.Id,
                            name = new GlobalString { english = h.Name },
                            shipClassObjectId = spec.objectId,
                        };
                        named.defaultLeaderReference.referenceObjectId = LeaderId(
                            Assigned(Duty.Captain, h.Id)
                        );
                        game.namedShips.Add(named);
                        var ship = new ShipLog
                        {
                            objectId = "h" + h.Id,
                            namedShipObjectId = named.objectId,
                            paintScheme = PaintFor(h),
                            paintCountry = PaintCountry(h.Country),
                            parentObjectId = group.objectId,
                            mapState = MapState.Deployed,
                        };
                        game.shipLogs.Add(ship);
                        group.childrenObjectIds.Add(ship.objectId);
                    }
                }
            }
            Side(e.A, "player");
            Side(e.B, "enemy");
            var previous = NavalGameState.Instance;
            try
            {
                NavalGameState.UpdateInstance(game);
                var deployed = SortieHulls(e.A).Concat(SortieHulls(e.B)).ToDictionary(h => "h" + h.Id);
                foreach (var h in game.shipLogs)
                {
                    h.ResetDamageExpenditureState(new ResetDamageExpenditureStateContext());
                    var hull = deployed[h.objectId];
                    ApplyCrew(h, hull.CrewRatio, new System.Random(unchecked(e.Id * 397 ^ hull.Id)));
                }
                NavalGameState.UpdateInstance(game);
                var pos = Ports[e.Region].Entrance;
                var deploy = new AutoDeployment { initialAnchor = new LatLon(pos.y, pos.x) };
                AutoDeployment.ControlSide Layout(string id) =>
                    new()
                    {
                        controlGroups = game
                            .shipGroups.Where(g => g.parentObjectId == id)
                            .Select(g => new AutoDeployment.ControlGroup
                            {
                                controlShipLogs = g
                                    .childrenObjectIds.Select(i =>
                                        AutoDeployment.ControlShipLog.Create(
                                            game.shipLogs.Single(h => h.objectId == i)
                                        )
                                    )
                                    .ToList(),
                            })
                            .ToList(),
                    };
                deploy.controlSide0 = Layout("player");
                deploy.controlSide1 = Layout("enemy");
                if (deploy.SearchValidPositions() == null)
                    throw new InvalidOperationException(L("No navigable battle deployment."));
                deploy.Apply();
                if (raid)
                {
                    foreach (int id in e.RaidDefender.Ships)
                    {
                        var ship = game.shipLogs.Single(h => h.objectId == "h" + id);
                        ship.speedKnots = ship.desiredSpeedKnots = ship.desiredSpeedKnotsForBoilerRoom = 0;
                        ship.surpriseAttackInitialCommandCaptured = false;
                        ship.CaptureSurpriseAttackInitialCommandIfMissing();
                    }
                }
                game.InitializeLeaderEmbarkation();
                game.PrepareLeaderInfluence();
                VictoryStatus.CaptureInitialBaselineIfMissing(game);
                return game;
            }
            catch
            {
                NavalGameState.UpdateInstance(previous);
                throw;
            }
        }
    }

    internal sealed class NationalBattle : INavalBattleHost
    {
        readonly NationalState world;
        readonly Encounter encounter;
        public static bool Returning;
        internal static NationalState ReturningLesson;

        public NationalBattle(NationalState s, Encounter e)
        {
            world = s;
            encounter = e;
        }

        public bool Resuming => !string.IsNullOrEmpty(world.BattleXml);
        public string SuspendLabel => world.Lesson == null ? L("Save and return to campaign")
            : L("Suspend battle and return to tutorial");

        public void Load(BattleSession session)
        {
            var game = Resuming
                ? XmlUtils.FromXML<NavalGameState>(world.BattleXml)
                : world.Tactical(encounter);
            if (Resuming)
            {
                NavalGameState.UpdateInstance(game);
                var ships = world.Hulls.ToDictionary(h => "n" + h.Id);
                foreach (var named in game.namedShips)
                    if (ships.TryGetValue(named.objectId, out var ship))
                        named.name.english = ship.Name;
                // Rebind ownership for display. Older saves also lack the scheme snapshot.
                foreach (var log in game.shipLogs)
                    if (ships.TryGetValue(log.namedShipObjectId, out var hull))
                    {
                        log.paintCountry = world.PaintCountry(hull.Country);
                        if (log.paintScheme == ShipPaintScheme.Auto) log.paintScheme = world.PaintFor(hull);
                    }
            }
            session.LoadGeneratedBattle(
                game,
                encounter.ActionName + " · " + world.Ports[encounter.Region].DisplayName,
                "wc3-" + encounter.Id,
                world.BattleTimeZone(encounter)
            );
        }

        public void Checkpoint(BattleSession session)
        {
            if (session?.Phase != BattlePhase.Running || !world.Battles.Contains(encounter))
                return;
            world.BattleXml = XmlUtils.ToXML(session.GameState);
            world.Save();
        }

        public void Suspend(BattleSession session)
        {
            Checkpoint(session);
            ReturnToHost();
        }

        public void ReturnToHost()
        {
            Returning = world.Lesson == null;
            ReturningLesson = Returning ? null : world;
            SceneManager.LoadScene("CampaignPrototype3");
        }

        public void Finish(BattleSession session)
        {
            if (!world.Battles.Contains(encounter))
                return;
            var results = CollectHullResults(session, out var aboard);
            int grade = (int)session.Victory.sideVictoryStatuses.Single(v => v.sideObjectId == "player").victoryLevel
                - (int)VictoryLevel.Draw;
            world.Resolve(encounter, results, grade, aboard);
            world.BattleXml = null;
            world.Save();
        }

        static List<HullResult> CollectHullResults(BattleSession session, out Dictionary<int, int> aboard)
        {
            var game = session.GameState;
            var results = new List<HullResult>();
            aboard = new Dictionary<int, int>();
            foreach (var h in game.shipLogs)
            {
                int id = int.Parse(h.objectId.Substring(1));
                foreach (var appointment in h.embarkedLeaders)
                    aboard[int.Parse(appointment.leaderObjectId.Substring("wc3-person-".Length))] =
                        id;
                var shots = h.batteryStatus.SelectMany(b => b.mountStatus).SelectMany(m => m.logs).Select(l => l.hit)
                    .Concat(h.rapidFiringStatus.SelectMany(b => b.logs).Select(l => l.hit))
                    .Concat(game.launchedTorpedos.Where(t => t.shooterId == h.objectId)
                        .Select(t => t.endgameType == LaunchedTorpedoEndgameType.Hit)).ToList();
                results.Add(
                    new HullResult
                    {
                        Id = id,
                        Sunk = h.mapState == MapState.Destroyed,
                        CaptainTacticalTier = h.EnhancedTacticalTier(),
                        Damage =
                            (h.damagePoint + h.pendingDamagePoint)
                            / Math.Max(1d, h.shipClass.damagePoint),
                        Hit = shots.Contains(true),
                        Fired = shots.Count,
                        Hits = shots.Count(hit => hit),
                        Received = h.logs.Count(l => l is ShipLogBatteryHitLog or ShipLogRapidFiringGunHitLog or ShipLogTorpedoHitLog),
                    }
                );
            }
            return results;
        }
    }
}
