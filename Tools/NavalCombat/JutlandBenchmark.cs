using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using NavalCombat.Application;
using NavalCombat.Application.Persistence;
using NavalCombat.Unity;
using NavalCombatCore;

// Run in the Unity Editor with script run. Keep this entry independent of the new AI for baseline comparisons.
public static class JutlandBenchmark
{
    public static BattleSession Load(int seed, bool fog)
    {
        if (UnityEditor.EditorApplication.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        NavalHostServices.Configure();
        RandomUtils.SetSeed(seed);
        var dir = Path.Combine(UnityEngine.Application.streamingAssetsPath, "NavalCombat");
        string Read(string file) => File.ReadAllText(Path.Combine(dir, file));
        var session = new BattleSession(new FileScenarioDataSource(dir));
        session.LoadFromXml(Read("WWH - Jutland - The Battle Fleets Engage.scen.xml"), Read("Leaders.xml"),
            Read("ShipClasses.xml"), Read("NamedShips.xml"));
        session.GameState.SetFogOfWar(fog);
        session.StartObserverBattle();
        return session;
    }

    public static string Run(int seconds, int seed, bool fog)
    {
        var previous = NavalGameState.Instance;
        var random = RandomUtils.rand;
        try
        {
            var session = Load(seed, fog);
            var game = session.GameState;
            var begin = game.scenarioState.dateTime;
            var report = new List<string> { $"Ships={game.shipLogs.Count}, seconds={seconds}, seed={seed}, fog={fog}" };
            var lines = game.shipGroups.Where(g => g.name.english.EndsWith(" Division") || g.name.english == "German Fleet Flagship")
                .GroupBy(g => g.name.english.Split(' ')[0])
                .Select(side => side.Select(g => g.GetChildren().OfType<ShipLog>().First()).ToList()).ToList();
            var samples = new List<string> { "second,side,division,ship,latitude,longitude,heading,speed,withOriginalLead" };
            var orders = new List<string> { "second,side,lossPercent,openingAssessments,adverseAssessments,disengaging,withdrawing,lines" };
            void Sample(int second)
            {
                foreach (var side in session.RootGroups)
                {
                    var c = side.fleetCommand;
                    if (c?.recent.LastOrDefault() is not { } last) continue;
                    double loss = 100 * (1 - last.strength / c.initialStrength);
                    orders.Add(FormattableString.Invariant($"{second},{side.name.english},{loss:F2},{c.openingAssessments},{c.adverseAssessments},{c.disengagingSince.HasValue},{c.withdrawing},{c.lines.Count}"));
                }
                foreach (var heads in lines)
                    for (int j = 0; j < heads.Count; ++j)
                    {
                        var group = ((IShipGroupMember)heads[j]).GetParentGroup();
                        foreach (var s in group.GetChildren().OfType<ShipLog>().Where(s => s.IsOnMap()))
                            samples.Add(FormattableString.Invariant($"{second},{group.name.english.Split(' ')[0]},{j},{s.namedShip.name.english},{s.position.LatDeg},{s.position.LonDeg},{s.headingDeg},{s.speedKnots},{s.GetControlRoot() == heads[j]}"));
                    }
            }
            Sample(0);
            var times = new double[seconds];
            var timer = new Stopwatch();
            for (int i = 1; i <= seconds; ++i)
            {
                timer.Restart();
                game.Step(1);
                timer.Stop();
                times[i - 1] = timer.Elapsed.TotalMilliseconds;
                if (i % 60 == 0 || i == seconds) Sample(i);
                if (i % 240 != 0 && i != seconds && i != 600) continue;
                foreach (var heads in lines)
                {
                    var live = heads.Where(s => s.IsOnMap()).ToList();
                    if (live.Count == 0) continue;
                    double spread = live.Max(a => live.Max(b => MeasureUtils.GetPositiveAngleDifference(a.headingDeg, b.headingDeg)));
                    report.Add($"{i}s {live[0].namedShip.name.english} spread={spread:F0} " +
                        string.Join(" ", live.Select(s => $"{s.headingDeg:F0}/{s.speedKnots:F1}")));
                }
            }
            if ((game.scenarioState.dateTime - begin).TotalSeconds != seconds ||
                game.shipLogs.Any(s => !double.IsFinite(s.position.LatDeg) || !double.IsFinite(s.position.LonDeg)))
                throw new Exception("Invalid time or position");
            var output = Directory.CreateDirectory("AgentPreview/JutlandFleet/Assessment");
            File.WriteAllLines(Path.Combine(output.FullName, $"track-{seconds}-{seed}-{fog}.csv"), samples);
            File.WriteAllLines(Path.Combine(output.FullName, $"orders-{seconds}-{seed}-{fog}.csv"), orders);
            foreach (var row in game.tempSubjectLogs.OrderBy(l => l.log.time))
                if (row.log is ShipLogStringLog text && text.description is
                    "Fleet ordered to withdraw." or "Deploying into line of battle." or
                    "Fleet temporarily opening the range." or "Fleet resuming battle manoeuvres." or
                    "Leaving the battle line due to damage." or "Unable to keep station. Falling astern." or
                    "Rejoined the division.")
                {
                    var ship = game.shipLogs.FirstOrDefault(s => s.objectId == row.subjectId);
                    report.Add($"{text.time:HH:mm:ss} {ship?.namedShip.name.english}: {text.description}");
                }
            var sorted = times.OrderBy(t => t).ToArray();
            report.Add($"Total {times.Sum():F0} ms, mean {times.Average():F2} ms, p95 {sorted[(int)(.95 * (seconds-1))]:F2} ms, " +
                $"max {sorted.Last():F2} ms, planning steps {times.Where((t,i) => (i+1)%120 == 0).DefaultIfEmpty().Average():F2} ms, " +
                $"{1000/times.Average():F1}x, {game.shipLogsOnMap.Count()} on map");
            return string.Join("\n", report);
        }
        finally
        {
            NavalGameState.UpdateInstance(previous);
            RandomUtils.rand = random;
        }
    }
}
