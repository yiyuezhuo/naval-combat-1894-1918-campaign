using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using NavalCombat.Application;
using NavalCombat.Application.Persistence;
using NavalCombat.Unity;
using NavalCombatCore;

// Editor script. Use the same harness on both revisions. Only model steps are timed.
public static class EngagementBenchmark
{
    static readonly string[] scenarios = {
        "SJH - Battle of Yalu River", "RJH - Battle of Ulsan", "RJH - Battle of the Yellow Sea",
        "RJH - The Battle of Tsushima", "WWH - Jutland - The Battle Fleets Engage"
    };

    static bool LineShip(ShipLog s) => s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser
        or ShipType.ArmoredCruiser or ShipType.LightCruiser;

    static double Percentile(double[] sorted, double fraction) =>
        sorted.Length == 0 ? 0 : sorted[(int)Math.Round(fraction * (sorted.Length - 1))];

    public static string Run(string label, int seconds, int seed, bool fog, int count)
        => Measure(label, seconds, seed, fog, scenarios.Take(count));

    public static string RunOne(string label, int seconds, int seed, bool fog, int index)
        => Measure(label, seconds, seed, fog, new[] { scenarios[index] });

    static string Measure(string label, int seconds, int seed, bool fog, IEnumerable<string> selection)
    {
        if (UnityEditor.EditorApplication.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var previous = NavalGameState.Instance;
        var rng = RandomUtils.rand;
        try
        {
            NavalHostServices.Configure();
            var dir = Path.Combine(UnityEngine.Application.streamingAssetsPath, "NavalCombat");
            string Read(string file) => File.ReadAllText(Path.Combine(dir, file));
            var folder = Directory.CreateDirectory(Path.Combine("AgentPreview", "Engagement", label));
            var report = new List<string> { $"Seconds {seconds}, seed {seed}, fog {fog}. Distances in yards." };
            foreach (var scenario in selection)
            {
                RandomUtils.SetSeed(seed);
                var session = new BattleSession(new FileScenarioDataSource(dir));
                session.LoadFromXml(Read(scenario + ".scen.xml"), Read("Leaders.xml"), Read("ShipClasses.xml"), Read("NamedShips.xml"));
                var game = session.GameState;
                game.SetFogOfWar(fog);
                session.StartObserverBattle();
                var start = game.scenarioState.dateTime;
                var sides = game.GetOpposeSidePairs().Select(p => (
                    side: (ShipGroup)NavalGameState.FindRoot(p.Item1[0]), ships: p.Item1.ToList(), enemy: p.Item2.ToList())).ToList();
                var timeline = new List<string> { "second,side,leader,class,heading,speed,nearestGunship,range,mission,avoidance,lines,withdrawal" };
                var times = new double[seconds];
                var plans = new List<double>();
                for (int i = 1; i <= seconds; ++i)
                {
                    // Some scenarios start part-way through the planning cycle.
                    var clock = game.scenarioState.weaponSimulationAssignmentClock;
                    bool planning = clock.accumulateSecond + 1 >= clock.intervalSeconds;
                    long before = Stopwatch.GetTimestamp();
                    game.Step(1);
                    times[i - 1] = (Stopwatch.GetTimestamp() - before) * 1000d / Stopwatch.Frequency;
                    if (planning) plans.Add(times[i - 1]);
                    if (i % 120 != 0) continue;
                    foreach (var (side, ships, enemy) in sides)
                    {
                        var active = enemy.Where(s => s.IsOnMap() && LineShip(s) && s.operationalState == ShipOperationalState.Operational).ToList();
                        var c = side.fleetCommand;
                        foreach (var s in ships.Where(s => s.IsOnMap() && LineShip(s) && s.GetControlRoot() == s))
                        {
                            double Range(ShipLog t) => MeasureUtils.ApproximateDistanceYards(s.position, t.position);
                            var nearest = active.OrderBy(Range).FirstOrDefault();
                            var distance = nearest == null ? -1 : Range(nearest);
                            timeline.Add(FormattableString.Invariant($"{i},{side.name.english},{s.namedShip.name.english},{s.shipClass.type},{s.headingDeg:F1},{s.speedKnots:F1},{nearest?.namedShip.name.english},{distance:F0},{s.cruiserOrder?.mission},{s.avoidance?.phase},{c?.lines.Count},{c?.withdrawing}"));
                        }
                    }
                }
                if ((game.scenarioState.dateTime - start).TotalSeconds != seconds ||
                    game.shipLogs.Any(s => !double.IsFinite(s.position.LatDeg) || !double.IsFinite(s.position.LonDeg)))
                    throw new Exception("Invalid clock or position");
                Array.Sort(times);
                report.Add($"{scenario} ({game.shipLogs.Count}) total {times.Sum()/1000:F2}s, mean {times.Average():F2} ms, p95 {Percentile(times,.95):F2}, max {times.Last():F2}, planning {plans.DefaultIfEmpty().Average():F2}, deployed {game.shipLogsOnMap.Count()}");
                foreach (var (side, ships, enemy) in sides)
                {
                    var targets = enemy.Where(LineShip).Select(s => s.objectId).ToHashSet();
                    var shots = ships.Where(LineShip).SelectMany(s => s.batteryStatus.SelectMany(b =>
                        b.mountStatus.SelectMany(m => m.logs).Where(l => l.firingTime >= start)
                            .Select(l => (record:l, heavy:b.GetBatteryRecord().shellSizeInch >= 11.9)))).ToList();
                    double Median(bool heavy) => Percentile(shots.Where(x => !heavy || x.heavy)
                        .Select(x => x.record.distanceYards).OrderBy(d => d).ToArray(), .5);
                    var vsLine = shots.Where(x => targets.Contains(x.record.firingTargetObjectId)).ToList();
                    report.Add($"{side.name.english}: shots {shots.Count}, hits {shots.Count(x => x.record.hit)}, median {Median(false):F0}, vs line {vsLine.Count}, heavy median {Median(true):F0}, heavy vs line {vsLine.Count(x => x.heavy)}/{shots.Count(x => x.heavy)}, cruiser force {side.fleetCommand?.cruiserForce}");
                }
                foreach (var row in game.tempSubjectLogs)
                    if (row.log is ShipLogStringLog t && t.description == "Fleet ordered to withdraw.")
                        report.Add($"Withdraw {t.time:HH:mm:ss} {game.shipLogs.Find(s => s.objectId == row.subjectId)?.namedShip.name.english}");
                File.WriteAllLines(Path.Combine(folder.FullName, scenario + ".csv"), timeline);
                File.WriteAllLines(Path.Combine(folder.FullName, "summary.txt"), report);
            }
            return string.Join("\n", report);
        }
        finally
        {
            NavalGameState.UpdateInstance(previous);
            RandomUtils.rand = rng;
        }
    }
}

