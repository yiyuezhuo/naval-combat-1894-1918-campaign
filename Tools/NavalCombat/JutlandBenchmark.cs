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
        => Measure(seconds, seed, fog, "Assessment");

    public static string Measure(int seconds, int seed, bool fog, string variant)
    {
        var previous = NavalGameState.Instance;
        var random = RandomUtils.rand;
        try
        {
            var session = Load(seed, fog);
            var game = session.GameState;
            var begin = game.scenarioState.dateTime;
            var report = new List<string> { $"Ships={game.shipLogs.Count}, seconds={seconds}, seed={seed}, fog={fog}" };
            // A repeatable closing screen on the van's track. Only the in-memory
            // copy is changed. Both benchmark revisions run the same three helms.
            if (variant.EndsWith("Crossing", StringComparison.Ordinal))
            {
                ShipLog Ship(string name) => game.shipLogs.Single(s => s.namedShip.name.english == name);
                var van = Ship("King George V");
                // Isolate geometry from gunnery and disappearing contacts.
                // The held-course control uses the historical benchmark's
                // 135-degree, 19-knot orders for the six abreast columns.
                if (variant is "HeldCrossing" or "DrillCrossing")
                {
                    foreach (var s in game.shipLogs)
                    {
                        s.doctrine.fireAutomaticType.isInherited = false;
                        s.doctrine.fireAutomaticType.value = AutomaticType.Manual;
                    }
                    if (variant == "HeldCrossing")
                        foreach (var head in new[] { "King George V", "Orion", "Iron Duke", "Benbow", "Colossus", "Marlborough" }.Select(Ship))
                        {
                            head.doctrine.maneuverAutomaticType.isInherited = false;
                            head.doctrine.maneuverAutomaticType.value = AutomaticType.Manual;
                            head.desiredHeadingDeg = 135;
                            head.desiredSpeedKnots = 19;
                        }
                }
                int offset = -1;
                foreach (var name in new[] { "Wiesbaden", "Regensburg", "Rostock" })
                {
                    var cl = Ship(name);
                    var fix = MeasureStats.Approximation.CalculateNewPosition(van.position.LatDeg, van.position.LonDeg,
                        van.headingDeg + 6 * offset++, 8500 * .9144);
                    cl.position = new LatLon(fix.newLat, fix.newLon);
                    cl.headingDeg = cl.desiredHeadingDeg = MeasureUtils.NormalizeAngle(van.headingDeg + 180);
                    cl.speedKnots = cl.desiredSpeedKnots = 23;
                    cl.doctrine.maneuverAutomaticType.isInherited = false;
                    cl.doctrine.maneuverAutomaticType.value = AutomaticType.Manual;
                }
            }
            var lines = game.shipGroups.Where(g => g.name.english.EndsWith(" Division") || g.name.english == "German Fleet Flagship")
                .GroupBy(g => g.name.english.Split(' ')[0])
                .Select(side => side.Select(g => g.GetChildren().OfType<ShipLog>().First()).ToList()).ToList();
            var samples = new List<string> { "second,side,division,ship,latitude,longitude,heading,speed,withOriginalLead" };
            var orders = new List<string> { "second,side,lossPercent,openingAssessments,adverseAssessments,disengaging,withdrawing,lines" };
            var proximity = new List<string> { "second,side,bb,nearestCruiser,nearestBoat,bbWithin5000Cruiser,bbWithin6000Boat,bbWithin16000Capital,cruisers,cruisersWithin12000Support" };
            // Optional columns let this same harness run against the old assemblies.
            var patrol = typeof(ShipLog).GetField("cruiserOrder");
            var mission = patrol?.FieldType.GetField("mission");
            var avoiding = typeof(ShipLog).GetField("avoidance");
            var phase = avoiding?.FieldType.GetField("phase");
            var duties = new List<string> { "second,side,ship,order,heading,speed" };
            int closeCruisers = 0, closeBoats = 0, contact = 0, screened = 0, cruisers = 0, battleships = 0;
            void SampleRanges(int second)
            {
                // Ground truth, including unseen contacts. Nothing here feeds back into the AI.
                foreach (var (friendly, enemy) in game.GetOpposeSidePairs())
                {
                    bool Active(ShipLog s) => s.operationalState == ShipOperationalState.Operational;
                    bool Cruiser(ShipLog s) => s.shipClass.type is ShipType.LightCruiser or ShipType.ArmoredCruiser;
                    bool Capital(ShipLog s) => s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser;
                    var foes = enemy.Where(Active).ToList();
                    var ca = foes.Where(Cruiser).ToList();
                    var dd = foes.Where(s => s.IsTorpedoCraft()).ToList();
                    var line = foes.Where(Capital).ToList();
                    var own = friendly.Where(Active).Where(Capital).ToList();
                    double Range(ShipLog s, List<ShipLog> targets)
                    {
                        double min = double.PositiveInfinity;
                        foreach (var t in targets) min = Math.Min(min, MeasureUtils.ApproximateDistanceSquaredYards(s.position, t.position));
                        return Math.Sqrt(min);
                    }
                    int c = 0, d = 0, b = 0, n = 0;
                    double minC = double.PositiveInfinity, minD = double.PositiveInfinity;
                    foreach (var s in own.Where(s => s.shipClass.type == ShipType.Battleship))
                    {
                        n++;
                        double x = Range(s, ca), y = Range(s, dd);
                        minC = Math.Min(minC, x);
                        minD = Math.Min(minD, y);
                        if (x < 5000) c++;
                        if (y < 6000) d++;
                        if (Range(s, line) < 16000) b++;
                    }
                    var escorts = friendly.Where(Active).Where(Cruiser).ToList();
                    int supported = escorts.Count(s => Range(s, own) < 12000);
                    battleships += n; closeCruisers += c; closeBoats += d; contact += b;
                    screened += supported; cruisers += escorts.Count;
                    var side = (ShipGroup)NavalGameState.FindRoot(friendly[0]);
                    foreach (var ship in friendly)
                    {
                        var task = patrol?.GetValue(ship);
                        var turn = avoiding?.GetValue(ship);
                        if (task == null && turn == null) continue;
                        var duty = task != null ? mission.GetValue(task) : phase.GetValue(turn);
                        duties.Add(FormattableString.Invariant($"{second},{side.name.english},{ship.namedShip.name.english},{duty},{ship.headingDeg:F1},{ship.speedKnots:F1}"));
                    }
                    proximity.Add(FormattableString.Invariant($"{second},{side.name.english},{n},{minC:F0},{minD:F0},{c},{d},{b},{escorts.Count},{supported}"));
                }
            }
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
                if (i % 15 == 0) SampleRanges(i);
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
            var output = Directory.CreateDirectory(Path.Combine("AgentPreview/JutlandFleet", variant));
            File.WriteAllLines(Path.Combine(output.FullName, $"duties-{seconds}-{seed}-{fog}.csv"), duties);
            File.WriteAllLines(Path.Combine(output.FullName, $"ranges-{seconds}-{seed}-{fog}.csv"), proximity);
            report.Add($"BB observations {battleships}, near CA/CL {closeCruisers}, near DD/TB {closeBoats}, capital contact {contact}, cruisers near support {screened}/{cruisers}");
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
