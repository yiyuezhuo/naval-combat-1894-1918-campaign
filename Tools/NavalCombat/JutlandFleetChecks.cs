using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Application.Persistence;
using NavalCombat.Unity;
using NavalCombatCore;
using YYZ;

// Directed Jutland cases. No changes to the authored scenario, player settings or simulation clock interval.
public static class JutlandFleetChecks
{
    public static string Run()
    {
        if (UnityEditor.EditorApplication.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var previous = NavalGameState.Instance;
        var random = RandomUtils.rand;
        try
        {
            NavalHostServices.Configure();
            var dir = Path.Combine(UnityEngine.Application.streamingAssetsPath, "NavalCombat");
            string Read(string file) => File.ReadAllText(Path.Combine(dir, file));
            var results = new List<string>();
            void Check(bool pass, string label)
            {
                if (!pass) throw new InvalidOperationException(label);
                results.Add(label);
            }
            NavalGameState Load(bool observer = true)
            {
                RandomUtils.SetSeed(1916);
                var session = new BattleSession(new FileScenarioDataSource(dir));
                session.LoadFromXml(Read("WWH - Jutland - The Battle Fleets Engage.scen.xml"), Read("Leaders.xml"),
                    Read("ShipClasses.xml"), Read("NamedShips.xml"));
                if (observer) session.StartObserverBattle();
                else session.StartBattle(session.RootGroups.First().objectId);
                return session.GameState;
            }
            var game = Load();
            ShipLog Ship(string name) => game.shipLogs.Single(s => s.namedShip.name.english == name);
            ShipGroup Fleet(string name) => (ShipGroup)NavalGameState.FindRoot(Ship(name));
            void Advance(int seconds)
            {
                for (int i = 0; i < seconds; ++i) game.Step(1);
            }
            void Hit(string name, double fraction)
            {
                var s = Ship(name);
                s.damagePoint = fraction * s.shipClass.damagePoint;
            }
            // Directed assessments advance the decision clock without simulating
            // the intervening fire. The benchmark exercises the full timeline.
            void Plan()
            {
                game.scenarioState.dateTime = game.scenarioState.dateTime.AddSeconds(119);
                game.scenarioState.weaponSimulationAssignmentClock.accumulateSecond = 119;
                game.Step(1);
            }
            var probe = new NavalCombat.Avalonia.Services.PlanarShipCollisionService();
            var observer = Ship("King George V");
            var neighbor = Ship("Ajax");
            var saved = neighbor.position;
            var close = MeasureStats.Approximation.CalculateNewPosition(observer.position.LatDeg,
                observer.position.LonDeg, observer.headingDeg, 130);
            neighbor.position = new LatLon(close.newLat, close.newLon);
            var rays = game.shipLogsOnMap.ToList();
            var expected = rays.Select(s => probe.CollideCheck(s, 180)?.collided).ToList();
            game.scenarioState.doingStep = true;
            var actual = rays.Select(s => probe.CollideCheck(s, 180)?.collided).ToList();
            game.scenarioState.doingStep = false;
            neighbor.position = saved;
            Check(expected.SequenceEqual(actual) && actual.Contains(neighbor), "Movement prefilter agrees with exhaustive hull probes");
            game.Step(1);
            var british = Fleet("Iron Duke").fleetCommand;
            var german = Fleet("König").fleetCommand;
            Check(british.lines.Any(l => l.leaderIds.Count == 6) && german.lines.Any(l =>
                l.leaderIds.Count == 7 && l.leaderIds[2] == Ship("Friedrich der Grosse").objectId), "Six British and seven German main-body commands");
            Check(!british.withdrawing && !german.withdrawing, "No withdrawal from pre-existing damage");
            var leader = Ship("King George V");
            var slow = Ship("Monarch");
            slow.dynamicStatus.maxSpeedKnotsOffset = 11 - slow.shipClass.speedKnots;
            Hit("King George V", .55);
            Hit("Ajax", .70);
            Advance(16);
            Check(leader.lineDeparture?.reason == DepartureReason.Disengaging && leader.GetMaxSpeedKnots() > 4 &&
                Ship("Ajax").lineDeparture?.reason == DepartureReason.EmergencyWithdrawal, "Mobile and emergency casualties leave");
            Check(Ship("Centurion").IsManeuverLeader() && Ship("Erin").followedTarget == Ship("Centurion") &&
                british.lines.Any(l => l.leaderIds.Contains(Ship("Centurion").objectId)), "Consecutive casualties and succession");
            Check(slow.lineDeparture == null, "Station-keeping grace period");
            Advance(140);
            Check(slow.lineDeparture?.reason == DepartureReason.Straggling && Ship("Conqueror").followedTarget == Ship("Orion") &&
                Ship("Orion").desiredSpeedKnots > 11, "Persistent propulsion loss bypasses the straggler");
            Check(!leader.HasManualRoute() && MeasureUtils.GetPositiveAngleDifference(leader.desiredHeadingDeg,
                leader.lineDeparture.withdrawalCourse) < 1, "Withdrawal survives the combat planning tick");
            var departed = leader.lineDeparture.leftAt;
            Hit("King George V", .72);

            slow.dynamicStatus.maxSpeedKnotsOffset = 0;
            var tail = Ship("Thunderer");
            var p = MeasureStats.Approximation.CalculateNewPosition(tail.position.LatDeg, tail.position.LonDeg, tail.headingDeg + 180, 650);
            slow.position = new LatLon(p.newLat, p.newLon);
            slow.headingDeg = slow.desiredHeadingDeg = tail.headingDeg;
            slow.speedKnots = tail.speedKnots;
            slow.lineDeparture.leftAt = game.scenarioState.dateTime.AddMinutes(-3);
            Advance(16);
            Check(slow.lineDeparture == null && slow.followedTarget == tail, "Repaired straggler rejoins at the tail");
            Check(leader.lineDeparture.reason == DepartureReason.EmergencyWithdrawal && leader.lineDeparture.leftAt == departed,
                "Escalating damage does not restart the clearing turn");
            var restored = XmlUtils.FromXML<FleetCommand>(XmlUtils.ToXML(british));
            Check(restored.lines.First().leaderIds.SequenceEqual(british.lines.First().leaderIds) &&
                restored.initialStrength == british.initialStrength, "Line order and opening strength round-trip");

            game = Load(false);
            Hit("Ajax", .6);
            game.Step(1);
            Check(Ship("Ajax").lineDeparture == null && Ship("Ajax").followedTarget == Ship("King George V") &&
                Fleet("Iron Duke").fleetCommand.lines.Count == 0, "Manual fleet keeps its formation");
            Ship("Ajax").dynamicStatus.maxSpeedKnotsOffset = 4 - Ship("Ajax").shipClass.speedKnots;
            game.Step(1);
            Check(Ship("Ajax").IsManeuverLeader() && Ship("Centurion").followedTarget == Ship("King George V"),
                "Four-knot rule still applies to manual ships");

            game = Load();
            var benbow = Ship("Benbow");
            var ctx = new DamageEffectContext { subject = benbow, hitPenDetType = HitPenDetType.PenetrateWithDetonate };
            DamageEffectChart.AddNewDamageEffect(ctx, "102");
            Check(benbow.batteryStatus.First().mountStatus.Count(m => m.status == MountStatus.Disabled) == 1,
                "Numeric DE 102 disables a primary mount");
            ctx.subject = Ship("Iron Duke");
            ctx.hitPenDetType = HitPenDetType.NoPenetration;
            ctx.ammunitionType = AmmunitionType.HighExplosive;
            DamageEffectChart.AddNewDamageEffect(ctx, "DE102");
            Check(ctx.subject.batteryStatus.First().mountStatus.Count(m => !m.IsOperational()) == 1 &&
                ctx.subject.subStates.OfType<ShipboardFireState>().Any(f => f.severity == 30),
                "Legacy DE102 resolves a non-penetrating HE hit and fire");
            ctx.subject = Ship("Marlborough");
            ctx.hitPenDetType = HitPenDetType.PassThrough;
            ctx.addtionalDamageEffectProbility = 1;
            DamageEffectChart.RollForAdditionalDamageEffect(ctx, new[] { 100d }, new[] { "102" });
            Check(ctx.subject.batteryStatus.First().mountStatus.Any(m => m.status == MountStatus.Disabled),
                "An additional damage roll can resolve numeric 102");

            ShipGroup PrepareLosses()
            {
                game = Load();
                game.Step(1);
                var fleet = Fleet("König");
                foreach (var s in fleet.Walk<ShipLog>().Where(s => s.shipClass.type == ShipType.Battleship &&
                    !s.IsManeuverLeader()).Take(10))
                    s.damagePoint = .56 * s.shipClass.damagePoint;
                return fleet;
            }
            void BritishRange(double meters)
            {
                var origin = Ship("König").position;
                int n = 0;
                foreach (var s in Fleet("Iron Duke").Walk<ShipLog>().Where(s =>
                    s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser))
                {
                    var fix = MeasureStats.Approximation.CalculateNewPosition(origin.LatDeg, origin.LonDeg,
                        45 + 2 * n++, meters);
                    s.position = new LatLon(fix.newLat, fix.newLon);
                    s.speedKnots = 20;
                }
            }
            var side = PrepareLosses();
            var command = side.fleetCommand;
            BritishRange(70000);
            Plan();
            Plan();
            Check(!command.withdrawing && command.disengagingSince == null && command.adverseAssessments == 0 &&
                command.recent.Last().strength < .7 * command.initialStrength,
                "Overlapping loss indicators alone cannot order retreat");
            BritishRange(14000);
            Plan();
            Check(!command.withdrawing && command.adverseAssessments == 1, "One adverse assessment alone is insufficient");
            var battleLine = command.lines.OrderByDescending(l => l.leaderIds.Count).First();
            var course = battleLine.course;
            Plan();
            Check(command.disengagingSince.HasValue && !command.withdrawing && command.lines.Contains(battleLine) &&
                MeasureUtils.GetPositiveAngleDifference(battleLine.course, course) > 0,
                "Temporary disengagement steers the van and retains the line");
            BritishRange(14700);
            Plan();
            var pending = XmlUtils.FromXML<FleetCommand>(XmlUtils.ToXML(command));
            Check(pending.disengagingSince.HasValue && pending.disengagingSince == command.disengagingSince &&
                pending.openingAssessments == 1 && pending.lastContacts.Count > 0,
                "Temporary orders and observed tracks round-trip");
            side.fleetCommand = command = pending;
            BritishRange(15400);
            var main = command.lines.OrderByDescending(l => l.leaderIds.Count).First();
            var van = game.shipLogs.Single(s => s.objectId == main.leaderIds.First());
            var target = Fleet("Iron Duke").Walk<ShipLog>().Where(s => s.shipClass.type == ShipType.Battleship)
                .OrderBy(s => MeasureUtils.ApproximateDistanceYards(van.position, s.position)).First();
            var bearing = MeasureStats.Approximation.CalculateInitialBearing(van.position.LatDeg, van.position.LonDeg,
                target.position.LatDeg, target.position.LonDeg);
            main.course = MeasureUtils.NormalizeAngle(bearing + 55);
            Plan();
            Check(!command.withdrawing && command.disengagingSince == null && command.openingAssessments == 2 &&
                command.adverseAssessments == 0 && command.lines.Count > 0,
                "Sustained visible enemy separation cancels the temporary order");
            Check(MeasureUtils.GetPositiveAngleDifference(van.desiredHeadingDeg, MeasureUtils.NormalizeAngle(bearing)) < 55,
                "The van closes on a retiring target beyond broadside range");
            foreach (var s in side.Walk<ShipLog>().Where(s => s.shipClass.type == ShipType.Battleship).Take(20))
                s.damagePoint = .70 * s.shipClass.damagePoint;
            BritishRange(16100);
            Plan();
            Check(command.withdrawing && command.disengagingSince == null, "Emergency losses override enemy separation");

            side = PrepareLosses();
            command = side.fleetCommand;
            side.fleetWithdrawalPoint = new LatLon(58.3, 5.5);
            BritishRange(14000);
            var konig = Ship("König");
            var flank = MeasureStats.Approximation.CalculateNewPosition(konig.position.LatDeg, konig.position.LonDeg, 260, 8000);
            Ship("Benbow").position = new LatLon(flank.newLat, flank.newLon);
            Plan();
            Check(MeasureUtils.GetPositiveAngleDifference(command.threatBearing, 79) < 15,
                "An isolated nearer flanker cannot dictate the fleet's escape bearing");
            Plan();
            for (int step = 0; step < 2; ++step)
            {
                foreach (var s in side.Walk<ShipLog>())
                {
                    var moved = MeasureStats.Approximation.CalculateNewPosition(s.position.LatDeg,
                        s.position.LonDeg, 255, 800);
                    s.position = new LatLon(moved.newLat, moved.newLon);
                }
                Plan();
            }
            Check(command.disengagingSince.HasValue && !command.withdrawing && command.openingAssessments == 0,
                "Friendly movement alone cannot indicate enemy retreat or shorten the delay");
            Plan();
            Check(command.withdrawing && command.lines.Count == 0 && command.exit.LatDeg == 58.3, "Sustained losses order fleet withdrawal");
            var active = Ship("König");
            Check(!active.HasManualRoute() && MeasureUtils.GetPositiveAngleDifference(active.desiredHeadingDeg,
                command.exitCourse) < 1, "Division follows the fleet exit");
            foreach (var s in Fleet("Iron Duke").Walk<ShipLog>()) s.position.LatDeg -= 2;
            game.SetFogOfWar(true);
            Plan();
            Check(command.withdrawing && !active.HasManualRoute() &&
                MeasureUtils.GetPositiveAngleDifference(active.desiredHeadingDeg, command.exitCourse) < 1,
                "No pursuit on loss of contact");
            var order = XmlUtils.FromXML<FleetCommand>(XmlUtils.ToXML(command));
            Check(order.withdrawing && order.exit.LatDeg == 58.3 && order.exitCourse == command.exitCourse,
                "Withdrawal point and course round-trip");
            side = PrepareLosses();
            command = side.fleetCommand;
            BritishRange(14000);
            Plan();
            Plan();
            Check(command.disengagingSince.HasValue, "Pressure starts a reversible manoeuvre");
            game.SetFogOfWar(true);
            foreach (var s in Fleet("Iron Duke").Walk<ShipLog>()) s.position.LatDeg -= 2;
            game.RefreshVisualContacts();
            Plan();
            Check(!command.disengagingSince.HasValue && !command.withdrawing && command.openingAssessments == 0 &&
                command.lastContacts.Count == 0 && command.adverseAssessments == 0,
                "Lost contacts remove pressure without revealing an enemy turn");
            game = Load();
            game.SetFogOfWar(true);
            foreach (var s in Fleet("König").Walk<ShipLog>()) s.position.LatDeg -= 2;
            game.RefreshVisualContacts();
            var independent = ((IShipGroupMember)Ship("Marlborough")).GetParentGroup();
            independent.battleLineId = "Independent";
            game.Step(1);
            var line = Fleet("Iron Duke").fleetCommand.lines.Single(l => l.leaderIds.Contains(Ship("Iron Duke").objectId));
            Check(line.phase == LinePhase.Cruising && !line.leaderIds.Contains(Ship("Marlborough").objectId),
                "Hidden fleet cannot trigger deployment and independent orders are respected");
            return string.Join("\n", results);
        }
        finally
        {
            NavalGameState.UpdateInstance(previous);
            RandomUtils.rand = random;
        }
    }
}
