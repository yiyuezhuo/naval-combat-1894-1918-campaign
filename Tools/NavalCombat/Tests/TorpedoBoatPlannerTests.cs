using System.Xml.Serialization;
using CoreUtils;
using GeographicLib;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class TorpedoBoatPlannerTests
{
    static (NavalGameState game, ShipLog boat, ShipLog target) Encounter(double yards = 4200, bool night = true)
    {
        var game = ScenarioFixture.LoadSession("RJH - The Battle of Tsushima.scen.xml").GameState;
        var boat = game.shipLogsOnMap.Single(s => s.namedShip.name.english == "Harusame");
        var target = game.shipLogsOnMap.Single(s => s.namedShip.name.english == "Kniaz Suvarov");
        foreach (var s in game.shipLogsOnMap.ToList())
            if (s != boat && s != target) s.mapState = MapState.NotDeployed;
        game.SetFogOfWar(false);
        if (night) game.scenarioState.dateTime = game.scenarioState.dateTime.AddHours(12);
        boat.controlMode = target.controlMode = ControlMode.Independent;
        boat.doctrine.maneuverAutomaticType = new() { value = AutomaticType.Automatic, isInherited = false };
        boat.doctrine.fireAutomaticType = new() { value = AutomaticType.Automatic, isInherited = false };
        target.doctrine.maneuverAutomaticType = new() { value = AutomaticType.Manual, isInherited = false };
        target.doctrine.fireAutomaticType = new() { value = AutomaticType.Manual, isInherited = false };
        boat.speedKnots = boat.desiredSpeedKnots = 27;
        boat.headingDeg = boat.desiredHeadingDeg = 90;
        target.speedKnots = target.desiredSpeedKnots = target.headingDeg = 0;
        Geodesic.WGS84.Direct(boat.position.LatDeg, boat.position.LonDeg, 90, yards * .9144, out var lat, out var lon);
        target.position = new(lat, lon);
        return (game, boat, target);
    }

    static void DisarmGuns(ShipLog ship)
    {
        foreach (var gun in ship.batteryStatus) gun.ammunition = new();
        foreach (var gun in ship.rapidFiringStatus) gun.ammunition = 0;
    }

    [Fact]
    public void DaylightExposureDiscouragesApproachToABattleLine()
    {
        var (game, boat, target) = Encounter(4400, false);
        var line = game.shipLogs.Where(s => s.shipClass?.type == ShipType.Battleship && s != target).Take(3).ToList();
        foreach (var escort in line)
        {
            escort.mapState = MapState.Deployed;
            escort.position = target.position.Clone();
            escort.speedKnots = escort.headingDeg = 0;
            escort.controlMode = ControlMode.Independent;
        }
        line.Add(target);
        new LowLevelCoursePlanner().Plan([boat], line, 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        Assert.True(boat.torpedoManeuver.expectedDamageFraction > 0);
        Assert.True(MeasureUtils.GetPositiveAngleDifference(90, boat.desiredHeadingDeg) >= 90);
    }

    [Fact]
    public void NightAttackAbortsWhenTubesEmptyAndCooldownSurvivesSerialization()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        void Plan() => new LowLevelCoursePlanner().Plan([boat], [target], 360);
        Plan();
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(target.objectId, boat.torpedoManeuver.targetId);
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(2);
        Plan();
        Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
        Assert.Null(boat.torpedoManeuver.targetId);
        var serializer = new XmlSerializer(typeof(TorpedoManeuverState));
        using var buffer = new StringWriter();
        serializer.Serialize(buffer, boat.torpedoManeuver);
        boat.torpedoManeuver = (TorpedoManeuverState)serializer.Deserialize(new StringReader(buffer.ToString()));
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 1;
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(4);
        Plan();
        Assert.Equal(TorpedoManeuver.Regroup, boat.torpedoManeuver.mode);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(4);
        Plan();
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
    }

    [Fact]
    public void FormationCanUseFollowersTubesWithoutChangingFormation()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        var follower = game.shipLogs.First(s => s != boat && s.shipClass?.type == ShipType.Destroyer);
        follower.mapState = MapState.Deployed;
        follower.controlMode = ControlMode.FollowTarget;
        follower.followedTargetObjectId = boat.objectId;
        follower.position = boat.position.Clone();
        foreach (var tube in boat.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        new LowLevelCoursePlanner().Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        new LowLevelCoursePlanner().Plan([boat, follower], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Same(boat, follower.GetControlRoot());
        Assert.Null(follower.torpedoManeuver);
    }

    [Fact]
    public void LosesTargetAndBreaksAwayInsteadOfChasingOtherContacts()
    {
        var (game, boat, target) = Encounter();
        DisarmGuns(target);
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        planner.Plan([boat], [], 360);
        Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
        Assert.Null(boat.torpedoManeuver.targetId);
    }

    [Fact]
    public void DaylightCommitmentDiscouragesAnotherFormationWithoutInterruptingTheFirst()
    {
        var (game, boat, target) = Encounter(4200, false);
        DisarmGuns(target);
        ShipLog Activate(string name)
        {
            var ship = game.shipLogs.Single(s => s.namedShip.name.english == name);
            ship.mapState = MapState.Deployed;
            ship.controlMode = ControlMode.Independent;
            ship.position = boat.position.Clone();
            return ship;
        }
        Activate("Mikasa");
        var second = Activate("Oboro");
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat, second], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(TorpedoManeuver.PrepareAttack, second.torpedoManeuver.mode);
        game.scenarioState.dateTime = game.scenarioState.dateTime.AddMinutes(2);
        planner.Plan([second, boat], [target], 360);
        Assert.Equal(TorpedoManeuver.TorpedoAttack, boat.torpedoManeuver.mode);
        Assert.Equal(TorpedoManeuver.PrepareAttack, second.torpedoManeuver.mode);
    }

    [Fact]
    public void TorpedoProhibitionOrSalvoLimitPreventsAnAttackRun()
    {
        var (_, boat, target) = Encounter();
        DisarmGuns(target);
        var limit = boat.doctrine.maximumFiringDistanceYardsForTorpedo;
        limit.isInherited = false;
        limit.value = new() { isSpecified = true, value = 0 };
        var planner = new LowLevelCoursePlanner();
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
        limit.value.isSpecified = false;
        boat.torpedoSectorStatus.salvoShots = TorpedoFirePolicy.SalvoLimit;
        planner.Plan([boat], [target], 360);
        Assert.Equal(TorpedoManeuver.Screen, boat.torpedoManeuver.mode);
    }

    [Fact]
    public void RealSalvoTriggersWithdrawalBeforeNextPlanningTick()
    {
        var (game, boat, target) = Encounter(6000);
        DisarmGuns(target);
        var previous = RandomUtils.rand;
        try
        {
            RandomUtils.SetSeed(12345);
            int shots = 0;
            game.TorpedoLaunched += e => { if (e.ShooterId == boat.objectId) shots++; };
            for (int i = 0; i < 600 && shots == 0; i++) game.Step(1);
            Assert.True(shots > 0);
            Assert.Equal(TorpedoManeuver.BreakAway, boat.torpedoManeuver.mode);
            Assert.True(boat.torpedoManeuver.retryAt > game.scenarioState.dateTime);
        }
        finally { RandomUtils.rand = previous; }
    }
}
