using System.Xml.Serialization;
using GeographicLib;
using NavalCombat.Application;
using NavalCombatCore;
using Order = NavalCombatCore.TorpedoManeuverOrder;

namespace NavalCombat.Tests;

public sealed class TorpedoWaveTests
{
    static ShipLog Ship(BattleSession session, string name) =>
        session.GameState.shipLogsOnMap.Single(s => s.namedShip.name.english == name);

    static (BattleSession session, ShipLog controller, ShipLog target, ShipLog[] boats) Start(
        bool night = false, bool relative = false, bool pure = false)
    {
        var session = ScenarioFixture.LoadSession(relative ? "WWH - Jutland - The Run to the South.scen.xml"
            : "WWH - Jutland - The Battle Fleets Engage.scen.xml");
        var controller = Ship(session, relative ? "Fearless" : "Castor");
        session.StartBattle(session.GetSideId(controller));
        var game = session.GameState;
        game.SetFogOfWar(false);
        var boats = game.shipLogsOnMap.Where(s => s.GetControlRoot() == controller && s.IsTorpedoCraft()).ToArray();
        var target = game.shipLogsOnMap.First(s => session.GetSideId(s) != session.GetSideId(controller) &&
            s.shipClass.type is ShipType.Battleship or ShipType.Battlecruiser);
        foreach (var ship in game.shipLogsOnMap.ToList())
            if (!boats.Contains(ship) && ship != controller && ship != target) ship.mapState = MapState.NotDeployed;
        Place(target, controller, 90, 5200);
        target.speedKnots = target.desiredSpeedKnots = target.headingDeg = 0;
        for (int i = 0; i < boats.Length; i++) Place(boats[i], controller, 180, (i + 1) * 230);
        if (pure)
        {
            controller = boats.Single(s => s.GetControlPredecessorOnMap().shipClass.type == ShipType.LightCruiser);
            session.DetachShip(controller.objectId);
        }
        game.scenarioState.dateTime = new DateTime(1916, 12, 1, night ? 0 : 12, 0, 0, DateTimeKind.Utc);
        return (session, controller, target, boats);
    }

    static void Place(ShipLog ship, ShipLog origin, double azimuth, double yards)
    {
        Geodesic.WGS84.Direct(origin.position.LatDeg, origin.position.LonDeg, azimuth, yards * .9144, out var lat, out var lon);
        ship.position = new(lat, lon);
    }

    [Theory]
    [InlineData(false, false, 15, 3)]
    [InlineData(true, false, 9, 2)]
    [InlineData(false, true, 15, 3)]
    public void AttackUsesBalancedWavesWithoutRewritingFormation(bool relative, bool pure, int count, int batches)
    {
        var (session, lead, enemy, ships) = Start(relative: relative, pure: pure);
        if (pure) session.SetScreenTarget(lead.objectId, Ship(session, "Castor").objectId);
        var links = ships.Select(s => (s.controlMode, s.followedTargetObjectId, s.relativeTargetObjectId)).ToArray();
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, enemy.objectId);
        var state = lead.torpedoManeuver;
        Assert.Equal(batches, state.waves.Count);
        Assert.Equal(count, state.waves.SelectMany(w => w.shipIds).Distinct().Count());
        Assert.All(state.waves, w => Assert.InRange(w.shipIds.Count, 4, 5));
        var wave = Assert.Single(state.waves, w => w.Detached);
        Assert.Equal(count, ships.Length);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, wave.orders.mode);
        Assert.All(state.waves.Skip(1), w => Assert.False(w.departed));
        Assert.Equal(TorpedoManeuver.PrepareAttack, state.waves[1].orders.mode);
        if (batches > 2) Assert.Equal(TorpedoManeuver.Screen, state.waves[2].orders.mode);
        var courses = ships.Select(s => s.desiredHeadingDeg).ToArray();
        Assert.True(ships.Where(s => wave.shipIds.Contains(s.objectId)).Select(s => s.desiredHeadingDeg).Distinct().Count() > 1);
        foreach (var boat in ships) boat.StepProcessControl(1);
        Assert.Equal(courses, ships.Select(s => s.desiredHeadingDeg));
        Assert.Equal(links, ships.Select(s => (s.controlMode, s.followedTargetObjectId, s.relativeTargetObjectId)));
        session.GameState.scenarioState.dateTime = state.nextWaveAt.AddSeconds(1);
        session.GameState.ReplanTorpedoDivision(lead);
        Assert.Single(state.waves, w => w.Detached);
        Assert.Same(wave.orders, ships.First(s => wave.shipIds.Contains(s.objectId)).GetTorpedoOrders());
    }

    [Fact]
    public void WavesWaitForTheCruisersWaypointBeforeDeparting()
    {
        var (session, lead, enemy, boats) = Start(night: true);
        var point = boats[4].position.Clone();
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack,
            enemy.position, route: new[] { point });
        var state = lead.torpedoManeuver;
        Assert.Equal(TorpedoManeuver.PrepareAttack, state.mode);
        Assert.False(state.HasDetachedWaves);
        Assert.Equal(0, state.routeIndex);
        Assert.InRange(lead.desiredHeadingDeg, 179, 181);
        lead.position = point.Clone();
        session.GameState.ReplanTorpedoDivision(lead);
        Assert.Equal(1, state.routeIndex);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.mode);
        Assert.Single(state.waves, wave => wave.Detached);
    }

    [Fact]
    public void NightDelaySalvoAndRecoveryAreIndependentAfterSaving()
    {
        var (session, lead, enemy, ships) = Start(night: true);
        var game = session.GameState;
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Screen);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, enemy.objectId);
        var state = lead.torpedoManeuver;
        Assert.Equal(game.scenarioState.dateTime.AddSeconds(60), state.nextWaveAt);
        var xml = new XmlSerializer(typeof(TorpedoManeuverState));
        using var text = new StringWriter();
        xml.Serialize(text, state);
        lead.torpedoManeuver = state = (TorpedoManeuverState)xml.Deserialize(new StringReader(text.ToString()));
        Assert.Single(state.waves, w => w.Detached);
        game.scenarioState.dateTime = state.nextWaveAt;
        game.Step(1);
        Assert.Equal(2, state.waves.Count(w => w.Detached));
        var first = state.waves[0];
        var second = state.waves[1];
        first.orders.salvoUntil = game.scenarioState.dateTime;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, first.orders.mode);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, second.orders.mode);
        Assert.False(state.waves[2].departed);
        foreach (var boat in ships) Place(boat, lead, 90, 4200);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Regroup);
        Assert.DoesNotContain(state.waves, w => w.orders.mode == TorpedoManeuver.TorpedoAttack);
        foreach (var boat in ships) Place(boat, lead, 180, 400);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(10);
        game.ReplanTorpedoDivision(lead);
        Assert.Null(state.waves);
        Assert.Equal(Order.Screen, state.order);
        Assert.All(ships, s => Assert.Same(lead, s.GetControlRoot()));
    }

    [Fact]
    public void PreparationKeepsTheFormationAndContactLossCancelsTheQueue()
    {
        var (session, lead, enemy, boats) = Start();
        session.SetTorpedoManeuverOrder(lead.objectId, Order.PrepareAttack, enemy.objectId);
        var state = lead.torpedoManeuver;
        Assert.Null(state.waves);
        Assert.All(boats, s => Assert.Same(state, s.GetTorpedoOrders()));

        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, enemy.objectId);
        var first = Assert.Single(state.waves, w => w.Detached);
        foreach (var boat in boats.Where(s => first.shipIds.Contains(s.objectId)))
            Place(boat, lead, 90, 3600);
        enemy.mapState = MapState.Destroyed;
        session.GameState.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, first.orders.mode);
        session.GameState.scenarioState.dateTime = state.nextWaveAt;
        session.GameState.ReplanTorpedoDivision(lead);
        Assert.Same(first, Assert.Single(state.waves, w => w.Detached));
        Assert.All(state.waves.Skip(1), w => Assert.True(w.recovered && !w.departed));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IndependentMissionCountsTheWholeSortieAndRestagesAfterCooldown(bool repeat)
    {
        var (session, lead, target, boats) = Start(night: true);
        var game = session.GameState;
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack,
            target.position, lead.position, repeatAttack: repeat);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, target.objectId);
        var state = lead.torpedoManeuver;
        var first = Assert.Single(state.waves, wave => wave.Detached);
        first.orders.salvoUntil = state.nextWaveAt;
        game.scenarioState.dateTime = state.nextWaveAt;
        game.Step(1);
        Assert.Equal(TorpedoManeuver.BreakAway, first.orders.mode);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.waves[1].orders.mode);
        Assert.True(state.sortieStarted);
        foreach (var boat in boats) Place(boat, lead, 180, 400);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Regroup);
        Assert.Null(state.waves);
        game.scenarioState.dateTime = state.retryAt.AddSeconds(1);
        game.ReplanTorpedoDivision(lead);
        if (!repeat)
        {
            Assert.Equal(TorpedoManeuver.Withdraw, state.mode);
            Assert.Null(state.waves);
            return;
        }
        Assert.Equal(3, state.waves.Count);
        Assert.Single(state.waves, wave => wave.Detached);
        Assert.Equal(TorpedoManeuver.PrepareAttack, state.waves[1].orders.mode);
    }

    [Fact]
    public void DepartingWavesKeepMovingWhileNextWaveAttacksAndWithdrawalRecallsEveryone()
    {
        var (session, lead, target, boats) = Start(night: true);
        var game = session.GameState;
        session.SetTorpedoMission(lead.objectId, TorpedoMission.IndependentAttack,
            target.position, repeatAttack: false, withdrawalCourseDeg: 270);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, target.objectId);
        var state = lead.torpedoManeuver;
        var first = state.waves[0];
        var firstLeader = boats.Single(s => s.objectId == first.shipIds[0]);
        first.orders.salvoUntil = state.nextWaveAt;
        game.scenarioState.dateTime = state.nextWaveAt;
        game.Step(1);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(3);
        game.ReplanTorpedoDivision(lead);
        Assert.Equal(TorpedoManeuver.Withdraw, first.orders.mode);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, state.waves[1].orders.mode);
        Assert.InRange(firstLeader.desiredHeadingDeg, 269, 271);
        Assert.True(firstLeader.desiredSpeedKnots > 10);
        session.SetTorpedoManeuverOrder(lead.objectId, Order.Withdraw);
        Assert.Null(state.waves);
        Assert.Null(state.sortieLeaderId);
        Assert.Equal(TorpedoManeuver.Withdraw, state.mode);
        Assert.InRange(lead.desiredHeadingDeg, 269, 271);
        Assert.True(lead.desiredSpeedKnots > 10);
        Assert.All(boats, boat => Assert.Same(lead, boat.GetControlRoot()));
    }

    [Fact]
    public void LosingWaveLeaderDoesNotRedistributeTheOtherWaves()
    {
        var (session, lead, target, boats) = Start();
        session.SetTorpedoManeuverOrder(lead.objectId, Order.TorpedoAttack, target.objectId);
        var state = lead.torpedoManeuver;
        var original = state.waves[0].shipIds.ToList();
        var reserve = state.waves[1].shipIds.ToList();
        boats.Single(s => s.objectId == original[0]).mapState = MapState.Destroyed;
        session.GameState.Step(1);
        Assert.Equal(original.Skip(1), state.waves[0].shipIds);
        Assert.Equal(reserve, state.waves[1].shipIds);
        Assert.Equal(original[1], state.sortieLeaderId);
    }
}
