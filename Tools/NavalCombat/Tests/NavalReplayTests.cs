using CoreUtils;
using NavalCombat.Application;
using NavalCombat.Application.Persistence;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class NavalReplayTests
{
    static FileScenarioDataSource Source() => new(Path.Combine(AppContext.BaseDirectory, "TestData"));

    static NavalReplay Reload(BattleSession battle)
    {
        using var stream = new MemoryStream();
        NavalReplay.FromState(battle.GameState, battle.ScenarioTitle, battle.TimeZoneOffset).Save(stream);
        stream.Position = 0;
        return NavalReplay.Load(stream);
    }

    [Fact]
    public void LogMergesImpactsWithoutDoubleCountingAndReviewStopsAfterEvent()
    {
        var s = ScenarioFixture.LoadSession();
        s.StartObserverBattle();
        var game = s.GameState;
        var start = game.scenarioState.beginDateTime;
        game.scenarioState.dateTime = start.AddSeconds(30);
        var from = s.RootGroups.First().Walk<ShipLog>().First(x => x.IsOnMap());
        var to = s.RootGroups.Last().Walk<ShipLog>().First(x => x.IsOnMap());
        var at = start.AddSeconds(10);
        foreach (var dp in new[] { 542, 606 })
        {
            string id = "torpedo-" + dp;
            game.launchedTorpedos.Add(new LaunchedTorpedo {
                objectId = id, shooterId = from.objectId, hitTargetObjectId = to.objectId,
                endgameType = LaunchedTorpedoEndgameType.Hit, inflictDamagePoint = dp, endTime = at
            });
            to.logs.Add(new ShipLogTorpedoHitLog { time = at, torpedoObjectId = id, damagePoint = dp });
        }
        to.loss = new ShipLoss { time = at.AddSeconds(1), kind = SinkingKind.Structural };
        to.mapState = MapState.Destroyed;
        using var p = new NavalReplayPlayer(Reload(s), Source());
        var log = p.Log;
        p.Seek(9.99);
        Assert.Equal(0, log.MajorCount);
        p.Seek(11);
        Assert.Equal(2, log.MajorCount);
        Assert.Equal(SinkingKind.Structural, log.Major(0).Loss);
        var hit = log.Major(1);
        Assert.Equal(2, hit.Count);
        Assert.Equal(1148, hit.Hits.Sum(x => x.Damage));
        Assert.Equal(from.objectId, hit.Shooter.objectId);
        log.Select(ReplayLogFilter.Major, hit.Shooter);
        Assert.Equal(1, log.Count);
        log.Select(ReplayLogFilter.Events, hit.Target);
        Assert.Equal(2, log.Count);
        p.Rate = SimulationSpeed.Accelerated;
        p.Review(hit);
        Assert.Equal(5, p.Seconds);
        Assert.Equal(0, log.Count);
        Assert.Equal(SimulationSpeed.Realtime, p.PlaybackRate);
        p.Advance(5);
        Assert.Equal(1, log.Count);
        p.Advance(30);
        Assert.Equal(12, p.Seconds);
        Assert.False(p.Playing);
        Assert.Equal(SimulationSpeed.Accelerated, p.PlaybackRate);
        p.Review(hit);
        p.Seek(0);
        Assert.False(p.Reviewing);
        Assert.Throws<ArgumentOutOfRangeException>(() => log[0]);
    }

    [Fact]
    public void LogUsesVisibilityAtImpactEvenAfterContactsChange()
    {
        var s = ScenarioFixture.LoadSession();
        s.StartObserverBattle();
        var g = s.GameState;
        var start = g.scenarioState.beginDateTime;
        g.scenarioState.dateTime = start.AddSeconds(30);
        var fleet = s.RootGroups.First();
        var own = fleet.Walk<ShipLog>().First(x => x.IsOnMap());
        var enemy = s.RootGroups.Last().Walk<ShipLog>().First(x => x.IsOnMap());
        g.contactHistory.Clear();
        g.contactHistory.Add(new() { time = start, visible = true });
        g.contactHistory.Add(new() { time = start.AddSeconds(10), visible = true,
            side = fleet.objectId, target = enemy.objectId, fix = new TimeLoc { time = start.AddSeconds(10) } });
        g.contactHistory.Add(new() { time = start.AddSeconds(20), side = fleet.objectId, target = enemy.objectId });
        own.logs.Add(new ShipLogStringLog { time = start, description = "Unverified third-party information" });
        foreach (var sec in new[] { 5, 15, 25 })
        {
            own.logs.Add(new ShipLogBatteryHitLog { time = start.AddSeconds(sec), shooterId = enemy.objectId, damagePoint = 5 });
            enemy.logs.Add(new ShipLogRapidFiringGunHitLog { time = start.AddSeconds(sec), shooterId = own.objectId, damagePoint = 20 });
        }
        enemy.explosion = new() { time = start.AddSeconds(26), kind = Catastrophe.Magazine };
        using var p = new NavalReplayPlayer(Reload(s), Source());
        p.Seek(30);
        var log = p.Log;
        Assert.Equal(7, log.Count);
        var contact = log[0].Target;
        p.SetViewpoint(0);
        Assert.Equal(4, log.Count);
        Assert.Equal(0, log.MajorCount);
        Assert.Null(log[0].Shooter);
        Assert.Equal(5, Assert.Single(log[0].Hits).Damage);
        log.Select(ReplayLogFilter.Events, contact);
        Assert.Equal(2, log.Count);
        Assert.Empty(log[0].Hits);
        Assert.Same(contact, log[1].Shooter);
        p.Seek(12);
        Assert.Equal(0, log.Count);
        log.Select(ReplayLogFilter.Reports);
        Assert.Equal(0, log.Count);
        p.SetViewpoint(-1);
        Assert.True(log.Count > 0);
        log.Select(ReplayLogFilter.Events);
        Assert.Equal(2, log.Count);
    }

    [Fact]
    public void FinalStateAloneReplaysBothSeatsWithoutAdvancingTheOriginal()
    {
        var s = ScenarioFixture.LoadSession();
        var live = s.GameState;
        var registry = EntityManager.Instance;
        live.SetFogOfWar(true);
        s.StartFleetBattle(s.RootGroups.Select(g => new FleetSeat(g.objectId, FleetController.Agent)).ToArray());
        var ports = s.RootGroups.Select(g => s.GetAgentCommands(g.objectId)).ToArray();
        var original = live.shipLogs[0];
        var start = live.scenarioState.dateTime;
        var initial = original.position.Clone();
        int shots = 0, launches = 0;
        live.GunneryShotResolved += _ => ++shots;
        live.TorpedoLaunched += _ => ++launches;
        for (int i = 0; i < 3; i++)
        {
            var at = live.scenarioState.dateTime;
            ports[0].EndTurn(at);
            s.AdvanceWallClock(20);
            Assert.Equal(start.AddSeconds(120 * i), live.scenarioState.dateTime);
            ports[1].EndTurn(at);
            s.SetSimulationSpeed(SimulationSpeed.Accelerated);
            s.AdvanceWallClock(.125);
            s.AdvanceWallClock(.125);
            Assert.False(s.ResolvingTurn);
        }
        var tape = Reload(s);
        // R2 gives the offline display exclusive use of the entity registry.
        var expectedContacts = ports[1].GetSituation().Contacts.Select(c => c.Track.Id).ToArray();
        Assert.Equal(360, tape.Duration);
        Assert.Equal(start, tape.Start);
        using (var p = new NavalReplayPlayer(tape, Source()))
        {
            int played = 0, fired = 0;
            p.Display.GunneryShotsResolved += (batch, _) => played += batch.Count;
            p.Display.TorpedoesLaunched += (batch, _) => fired += batch.Count;
            var model = p.Display.GameState;
            Assert.NotSame(live, model);
            var ship = model.shipLogs[0];
            Assert.Equal(initial.LatDeg, ship.position.LatDeg);
            Assert.Equal(7, original.timeLocLogs.Count);
            foreach (var point in original.timeLocLogs)
            {
                p.Seek((point.time - start).TotalSeconds);
                Assert.Equal(point.latDeg, ship.position.LatDeg, 8);
                Assert.Equal(point.headingDeg, ship.headingDeg, 6);
                Assert.Equal(point.speedKnots, ship.speedKnots, 6);
            }
            p.Seek(119.5);
            double mid = ship.position.LatDeg;
            p.Seek(310);
            p.Seek(119.5);
            Assert.Equal(mid, ship.position.LatDeg);
            p.Seek(0);
            Assert.Equal(0, played);
            p.Advance(5);
            Assert.Equal(0, p.Seconds);
            p.Rate = SimulationSpeed.Accelerated;
            p.Playing = true;
            p.Advance(2);
            Assert.False(p.Playing);
            Assert.Equal(shots, played);
            p.Log.Select(ReplayLogFilter.Gunnery);
            Assert.Equal(shots, Enumerable.Range(0, p.Log.Count).Sum(i => p.Log[i].Count));
            Assert.Equal(launches, fired);
            Assert.Equal(original.position.LatDeg, ship.position.LatDeg);
            foreach (var pair in live.shipLogs.Zip(model.shipLogs))
            {
                Assert.Equal(pair.First.mapState, pair.Second.mapState);
                Assert.Equal(pair.First.operationalState, pair.Second.operationalState);
                Assert.Equal((float)pair.First.damagePoint, (float)pair.Second.damagePoint);
            }
            p.SetViewpoint(1);
            Assert.True(p.Display.HasPlayerFog);
            Assert.Equal(expectedContacts, p.Display.GetSituation().Contacts.Select(c => c.Track.Id));
            p.Seek(-1);
            Assert.Equal(0, p.Seconds);
            Assert.Equal(initial.LatDeg, ship.position.LatDeg);
        }
        Assert.Same(live, NavalGameState.Instance);
        Assert.Same(registry, EntityManager.Instance);
        Assert.Same(original, registry.Get<ShipLog>(original.objectId));
        Assert.Equal(start.AddSeconds(360), live.scenarioState.dateTime);
        Assert.All(ports, port => Assert.True(port.GetSituation().OrdersOpen));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SeekingReconstructsLostContactsWithoutExposingLaterPositions(bool immediate)
    {
        var s = ScenarioFixture.LoadSession();
        var game = s.GameState;
        var root = s.RootGroups.First();
        var scout = root.Walk<ShipLog>().First(x => x.IsOnMap());
        var target = s.RootGroups.Last().Walk<ShipLog>().First(x => x.IsOnMap());
        foreach (var ship in game.shipLogs.Where(x => x != scout && x != target))
            ship.mapState = MapState.NotDeployed;
        scout.position = new LatLon(35, 130);
        target.position = new LatLon(35, 130.01);
        game.SetFogOfWar(true);
        s.StartBattle(root.objectId);
        target.position = new LatLon(35, 133);
        if (immediate) game.RefreshVisualContacts();
        s.SetSimulationSpeed(SimulationSpeed.Realtime);
        s.AdvanceWallClock(1);
        var tape = Reload(s);
        using var p = new NavalReplayPlayer(tape, Source());
        p.SetViewpoint(0);
        var contact = p.Display.GameState.shipLogs.Single(x => x.objectId == target.objectId);
        p.Seek(.75);
        Assert.Equal(!immediate, p.Display.CanDisplay(contact));
        if (!immediate) Assert.Equal(130.01, contact.position.LonDeg);
        p.Seek(1);
        Assert.False(p.Display.CanDisplay(contact));
        if (immediate) Assert.Empty(p.Display.GetContactMemory());
        else Assert.Equal(130.01, Assert.Single(p.Display.GetContactMemory()).LastKnown.Longitude);
        p.SetViewpoint(-1);
        Assert.True(p.Display.CanDisplay(contact));
        p.SetViewpoint(0);
        p.Seek(0);
        Assert.Empty(p.Display.GetContactMemory());
    }

    [Fact]
    public void LastPartialMinuteAndReversibleSinkingFireAndTorpedoPlayback()
    {
        var s = ScenarioFixture.LoadSession();
        var game = s.GameState;
        var scenario = game.scenarioState;
        scenario.hasEndDateTime = true;
        scenario.endDateTime = scenario.dateTime.AddSeconds(121);
        var ship = game.shipLogsOnMap.First();
        var fire = new ShipboardFireState { objectId = "replay-test-fire", severity = 51 };
        ship.subStates.Add(fire);
        ship.dynamicStatus.engineRoomFloodingHits = 1;
        s.StartObserverBattle();
        ship.subStates.Remove(fire);
        ship.dynamicStatus.engineRoomFloodingHits = 0;
        s.SetSimulationSpeed(SimulationSpeed.Accelerated);
        for (int i = 0; i < 3; ++i) s.AdvanceWallClock(.125);
        Assert.Equal(BattlePhase.Ended, s.Phase);
        game.launchedTorpedos.Add(new LaunchedTorpedo {
            objectId = "replay-test-torpedo", shooterId = ship.objectId, mapState = MapState.Destroyed,
            launchPosition = new(35, 130), position = new(35, 130.02), headingDeg = 72, speedKnots = 34,
            launchTime = scenario.beginDateTime.AddSeconds(10), endTime = scenario.beginDateTime.AddSeconds(110),
            endgameType = LaunchedTorpedoEndgameType.Hit, hitTargetObjectId = ship.objectId
        });
        ship.loss = new ShipLoss { time = scenario.beginDateTime.AddSeconds(112), kind = SinkingKind.Flooding, secondsAlreadySinking = 15 };
        ship.mapState = MapState.Destroyed;
        var tape = Reload(s);
        Assert.Equal(121, tape.Duration);
        using var p = new NavalReplayPlayer(tape, Source());
        var model = p.Display.GameState;
        var proxy = model.shipLogs.Single(x => x.objectId == ship.objectId);
        p.Seek(121);
        Assert.Equal(scenario.endDateTime, model.scenarioState.dateTime);
        Assert.Empty(model.launchedTorpedosOnMap);
        Assert.DoesNotContain(proxy.subStates, x => x.objectId == fire.objectId);
        p.Seek(0);
        Assert.Equal(1, proxy.dynamicStatus.engineRoomFloodingHits);
        Assert.Contains(proxy.subStates, x => x.objectId == fire.objectId && x.severity == 51);
        Assert.Empty(model.launchedTorpedosOnMap);
        int launches = 0, blasts = 0;
        p.Display.TorpedoesLaunched += (batch, _) => launches += batch.Count;
        p.Display.ShipBlast += b => { if (b.TorpedoHeadingDeg == 72) blasts++; };
        p.Seek(60);
        Assert.Equal(130.01, Assert.Single(model.launchedTorpedosOnMap).position.LonDeg, 6);
        Assert.Equal(0, proxy.dynamicStatus.engineRoomFloodingHits);
        p.Seek(101);
        Assert.Equal(ShipOperationalState.FloodingObstruction, proxy.operationalState);
        p.Seek(115);
        Assert.Empty(model.launchedTorpedosOnMap);
        Assert.Equal(MapState.Destroyed, proxy.mapState);
        p.Seek(0);
        Assert.Equal(MapState.Deployed, proxy.mapState);
        Assert.Null(proxy.PendingSinking());
        Assert.Equal(0, launches + blasts);
        p.Rate = SimulationSpeed.Accelerated;
        p.Playing = true;
        p.Advance(1);
        Assert.Equal(1, launches);
        Assert.Equal(1, blasts);
    }

    [Fact]
    public void SingleStateIsSelfContainedAndGunEventsRespectTheirOriginalTime()
    {
        var s = ScenarioFixture.LoadSession();
        s.StartObserverBattle();
        var game = s.GameState;
        var start = game.scenarioState.dateTime;
        var from = game.shipLogsOnMap.First(x => x.batteryStatus.Any(b => b.mountStatus.Count > 0));
        var target = game.shipLogsOnMap.First(x => x != from);
        var mount = from.batteryStatus.SelectMany(x => x.mountStatus).First();
        var shotTime = start.AddSeconds(22);
        mount.logs.Add(new MountFiringRecord { firingTime = shotTime, firingTargetObjectId = target.objectId,
            hit = true, distanceYards = 8000, hitProb = .10, ammunitionType = AmmunitionType.ArmorPiercing });
        target.AddLog(new ShipLogBatteryHitLog { time = shotTime, shooterId = from.objectId, damagePoint = 15 });
        var initialDamage = target.damagePoint;
        target.damagePoint += 15;
        game.scenarioState.dateTime = start.AddSeconds(45);
        var tape = Reload(s);
        mount.logs.Clear();
        target.logs.Clear();
        using var player = new NavalReplayPlayer(tape, Source());
        var display = player.Display;
        var shots = new List<GunneryShotResolvedEvent>();
        display.GunneryShotsResolved += (events, _) => shots.AddRange(events);
        Assert.DoesNotContain(display.GetBattleLogs(), x => x.log.time == shotTime);
        player.Seek(21.25);
        var proxy = display.GameState.shipLogs.Single(x => x.objectId == target.objectId);
        Assert.Equal(initialDamage, proxy.damagePoint);
        Assert.Empty(shots);
        player.Rate = SimulationSpeed.Realtime;
        player.Playing = true;
        player.Advance(1);
        Assert.Equal(initialDamage + 15, proxy.damagePoint);
        var e = Assert.Single(shots);
        Assert.Equal(shotTime, e.ResolutionTime);
        Assert.Equal(8000, e.DistanceYards);
        Assert.Equal(mount.objectId, e.WeaponId);
        Assert.True(e.Hit);
        Assert.Equal((1, 1, 0), player.Activity);
        Assert.Contains(display.GetBattleLogs(), x => x.log.time == shotTime);
        player.Seek(45);
        Assert.Equal((0, 0, 0), player.Activity);
        player.Seek(0);
        Assert.Equal(initialDamage, proxy.damagePoint);
        Assert.Single(shots);
        Assert.DoesNotContain(display.GetBattleLogs(), x => x.log.time == shotTime);
    }

    [Fact]
    public void InvalidAndTruncatedFilesAreRejectedBeforeReplacingTheWorld()
    {
        var s = ScenarioFixture.LoadSession();
        s.StartObserverBattle();
        using var stream = new MemoryStream();
        NavalReplay.FromState(s.GameState).Save(stream);
        stream.SetLength(stream.Length - 5);
        stream.Position = 0;
        Assert.Throws<EndOfStreamException>(() => NavalReplay.Load(stream));
        Assert.Throws<InvalidDataException>(() => NavalReplay.Load(new MemoryStream(new byte[4])));
        Assert.Same(s.GameState, NavalGameState.Instance);
    }
}
