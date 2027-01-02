using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NavalCombat.Application;
using NavalCombat.Application.Persistence;
using NavalCombat.Unity;
using NavalCombatCore;

// Directed Editor cases on disposable in-memory scenarios. The original XML is never edited.
public static class EngagementChecks
{
    public static string Run()
    {
        if (UnityEditor.EditorApplication.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var previous = NavalGameState.Instance;
        var rng = RandomUtils.rand;
        try
        {
            NavalHostServices.Configure();
            var dir = Path.Combine(UnityEngine.Application.streamingAssetsPath, "NavalCombat");
            string Read(string file) => File.ReadAllText(Path.Combine(dir, file));
            NavalGameState Load(string scenario = "RJH - Battle of Ulsan")
            {
                RandomUtils.SetSeed(1916);
                var session = new BattleSession(new FileScenarioDataSource(dir));
                session.LoadFromXml(Read(scenario + ".scen.xml"), Read("Leaders.xml"), Read("ShipClasses.xml"), Read("NamedShips.xml"));
                session.GameState.SetFogOfWar(false);
                session.StartObserverBattle();
                return session.GameState;
            }
            var game = Load("SJH - Battle of Yalu River");
            var results = new List<string>();
            void Check(bool ok, string name)
            {
                if (!ok) throw new InvalidOperationException(name);
                results.Add(name);
            }
            ShipLog Ship(string name) => game.shipLogs.Single(s => s.namedShip.name.english == name);
            ShipGroup Side(ShipLog s) => (ShipGroup)NavalGameState.FindRoot(s);
            void Plan()
            {
                game.scenarioState.dateTime = game.scenarioState.dateTime.AddSeconds(119);
                game.scenarioState.weaponSimulationAssignmentClock.accumulateSecond = 119;
                game.Step(1);
            }

            // Read the internal policy without exposing Editor-only hooks in the model.
            var policy = typeof(ShipLog).Assembly.GetType("NavalCombatCore.GunEngagement", true);
            var focus = policy.GetMethod("Focus", BindingFlags.Static | BindingFlags.NonPublic);
            (double reach, double preferred) Range(ShipLog s, ShipLog t)
            {
                var plan = Activator.CreateInstance(policy, new object[] { new[] { s }, t });
                return ((double)policy.GetField("reach").GetValue(plan), (double)policy.GetField("preferred").GetValue(plan));
            }
            var ding = Ship("Ting Yuen");
            var yoshino = Ship("Yoshino");
            var auxiliary = Ship("Saikyo Maru");
            auxiliary.position = ding.position.Clone();
            Check(focus.Invoke(null, new object[] { ding, new[] { auxiliary, yoshino } }) == yoshino,
                "A nearby auxiliary does not define distance to a visible fighting division");
            Check(focus.Invoke(null, new object[] { ding, new[] { auxiliary } }) == auxiliary,
                "A lone auxiliary remains a valid opponent");
            var shortGun = Range(ding, yoshino);
            var longGun = Range(yoshino, ding);
            results.Add($"Dingyuan {shortGun.preferred:F0}/{shortGun.reach:F0}, Yoshino {longGun.preferred:F0}/{longGun.reach:F0} yards");
            Check(shortGun.preferred > 0 && shortGun.preferred < shortGun.reach && shortGun.reach <= 7905,
                "Dingyuan closes within usable gun range");
            Check(longGun.preferred > shortGun.preferred && longGun.reach > shortGun.reach,
                "Yoshino seeks longer range");
            var originalRanges = ding.shipClass.batteryRecords.Select(b => b.rangeYards).ToArray();
            foreach (var b in ding.shipClass.batteryRecords) b.rangeYards *= 2;
            Check(Range(yoshino, ding).preferred < longGun.preferred,
                "The same guns close against an opponent with greater reach");
            for (int i = 0; i < originalRanges.Length; ++i) ding.shipClass.batteryRecords[i].rangeYards = originalRanges[i];
            foreach (var limit in new[] { ding.doctrine.maximumFiringDistanceYardsFor200mmPlus,
                ding.doctrine.maximumFiringDistanceYardsFor100mmTo200mm, ding.doctrine.maximumFiringDistanceYardsFor100mmLess })
            {
                limit.isInherited = false;
                limit.value = new UnspecifiableFloat { isSpecified = true, value = 3200 };
            }
            var capped = Range(ding, yoshino).reach;
            Check(capped > 0 && capped <= 3200.000001, "Doctrine caps the firing curves");
            foreach (var b in ding.batteryStatus) b.ammunition = new BatteryAmmunitionRecord();
            foreach (var b in ding.rapidFiringStatus) b.ammunition = 0;
            Check(Range(ding, yoshino).reach == 0, "Empty guns and short-range tubes contribute no fictitious gun reach");

            game = Load();
            var van = Ship("Idzumo");
            var rossiya = Ship("Rossiya");
            var torpedoReach = policy.GetMethod("TorpedoReach", BindingFlags.Static | BindingFlags.NonPublic);
            double Reach(ShipLog s) => (double)torpedoReach.Invoke(null, new object[] { s });
            Check(Reach(Ship("Tsushima")) == 0 && Reach(rossiya) <= 1000 && Reach(van) > Reach(rossiya),
                "Ship-specific torpedo speeds and ranges bound the warning zone");
            var gunPlanner = new LowLevelCoursePlanner();
            var (records, _, _) = gunPlanner.Setup(new[] { van, rossiya });
            var own = records[0];
            var enemy = records[1];
            // At the same projected fix, a ship with an empty tube or an
            // impossible intercept must receive no torpedo attack bonus.
            var duel = Activator.CreateInstance(policy, new object[] { new[] { van }, rossiya });
            var hulls = (System.Collections.IList)policy.GetField("hulls", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(duel);
            var hull = hulls[0];
            double GunPower(double distance, double heading) =>
                (double)hull.GetType().GetMethod("Guns").Invoke(hull, new object[] { distance, heading });
            Check(GunPower(4000, 90) + GunPower(4000, 270) > 0 && GunPower(15000, 90) == 0,
                "A projected broadside cannot score beyond the actual battery range");
            double Opportunity(double distance, double relative) =>
                (double)hull.GetType().GetMethod("TubeOpportunity").Invoke(hull,
                    new object[] { own, enemy, distance, own.headingDeg + relative });
            enemy.speedKnots = 0;
            var angles = Enumerable.Range(0, 36).Select(i => i * 10d).ToArray();
            Check(angles.All(a => Opportunity(5000, a) == 0) && angles.Any(a => Opportunity(300, a) > 0),
                "The projected torpedo bonus requires a reachable intercept with an eligible arc");
            foreach (var tube in van.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
            duel = Activator.CreateInstance(policy, new object[] { new[] { van }, rossiya });
            hull = ((System.Collections.IList)policy.GetField("hulls", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(duel))[0];
            Check(angles.All(a => Opportunity(300, a) == 0), "Empty tubes provide no launch bonus");

            game = Load();
            van = Ship("Idzumo");
            var lights = game.shipLogs.Where(s => s.shipClass.type == ShipType.LightCruiser).ToList();
            Plan();
            var fleet = Side(van).fleetCommand;
            Check(fleet.cruiserForce && van.cruiserOrder == null && lights.All(s => s.cruiserOrder?.supportId == van.objectId),
                "Three light cruiser patrols support the Japanese armored division");
            Check(Ship("Rossiya").cruiserOrder == null && Ship("Rurik").GetControlRoot() == Ship("Rossiya"),
                "A single armored division remains independent with its follow chain");
            lights[0].doctrine.maneuverAutomaticType.isInherited = false;
            lights[0].doctrine.maneuverAutomaticType.value = AutomaticType.Manual;
            lights[0].desiredHeadingDeg = 35;
            game.Step(1);
            Check(lights[0].cruiserOrder == null && lights[0].desiredHeadingDeg == 35, "A manual cruiser gives up its patrol immediately");
            var manual = lights[1];
            manual.doctrine.maneuverAutomaticType.isInherited = false;
            manual.doctrine.maneuverAutomaticType.value = AutomaticType.Manual;
            var waypoint = new LatLon(35, 130);
            manual.ReplaceRouteFromPath(new[] { waypoint });
            Plan();
            Check(manual.cruiserOrder == null && manual.HasManualRoute() &&
                manual.manualRoute.Last().LatDeg == waypoint.LatDeg, "A new player waypoint survives patrol cancellation");
            fleet.withdrawing = true;
            fleet.exit = new LatLon(36, 130);
            Plan();
            Check(lights.All(s => s.cruiserOrder == null), "Withdrawal clears cruiser-only patrols");

            game = Load();
            var second = Ship("Tokiwa");
            second.controlMode = ControlMode.Independent;
            second.followedTargetObjectId = null;
            Plan();
            Check(Side(second).fleetCommand.lines.Any(line => line.leaderIds.Contains(second.objectId) &&
                line.leaderIds.Contains(Ship("Idzumo").objectId)), "Two compatible CA divisions share a battle line");

            game = Load();
            van = Ship("Idzumo");
            foreach (var s in game.shipLogs.Where(s => Side(s) == Side(van) && s.shipClass.type == ShipType.ArmoredCruiser))
                s.mapState = MapState.NotDeployed;
            lights = game.shipLogs.Where(s => s.shipClass.type == ShipType.LightCruiser).ToList();
            Plan();
            var core = lights.Single(s => s.cruiserOrder == null);
            Check(lights.Where(s => s != core).All(s => s.cruiserOrder?.supportId == core.objectId),
                "A light cruiser force keeps exactly one combat core");
            foreach (var s in lights.Where(s => s != core)) s.mapState = MapState.NotDeployed;
            Plan();
            Check(core.cruiserOrder == null, "A lone cruiser never patrols itself");
            return string.Join("\n", results);
        }
        finally
        {
            NavalGameState.UpdateInstance(previous);
            RandomUtils.rand = rng;
        }
    }
}
