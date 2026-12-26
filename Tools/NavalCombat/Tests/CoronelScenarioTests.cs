using NavalCombat.Application;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class CoronelScenarioTests
{
    [Theory]
    [InlineData("WWH - Battle of Coronel.scen.xml", 110, 0, 0)]
    [InlineData("WWH - Battle of Coronel - Revised Deployment.scen.xml", 80, 1, -2)]
    public void OpeningDeploymentAndTwilight(string file, int bearing, int germanBonus, int britishBonus)
    {
        var session = ScenarioFixture.LoadSession(file);
        session.StartObserverBattle();
        var state = session.GameState.scenarioState;
        var start = new DateTime(1914, 11, 2, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal(start, state.beginDateTime);
        Assert.Equal(start, state.dateTime);
        Assert.Equal(19, session.ToScenarioTime(start).Hour);
        var ships = session.GameState.shipLogsOnMap.ToDictionary(ship => ship.namedShip.name.english);
        Assert.Equal(8, ships.Count);
        var goodHope = ships["Good Hope"];
        var startingPosition = goodHope.position.Clone();
        var scharnhorst = ships["Scharnhorst"];
        var separation = MeasureStats.Measure(goodHope, scharnhorst);
        Assert.InRange(separation.distanceYards, 12299, 12301);
        Assert.Equal(bearing, separation.observerToTargetTrueBearingRelativeToNorthDeg, 3);

        void CheckColumn(double heading, params string[] names)
        {
            for (int i = 0; i < names.Length; i++)
            {
                var ship = ships[names[i]];
                Assert.Equal(heading, ship.headingDeg);
                Assert.Equal(18, ship.speedKnots);
                Assert.Equal(i == 0 ? ControlMode.Independent : ControlMode.FollowTarget, ship.controlMode);
                if (i > 0)
                    Assert.InRange(MeasureStats.Measure(ships[names[i - 1]], ship).distanceYards, 499, 501);
            }
        }
        CheckColumn(170, "Good Hope", "Monmouth", "Glasgow", "Otranto");
        CheckColumn(175, "Scharnhorst", "Gneisenau", "Leipzig", "Dresden");

        int DuskOffset(ShipLog observer, ShipLog target) => NavalUtils.GetDawnDuskFireControlOffset(
            state.GetSunPosition(target.position),
            MeasureStats.MeasureApproximation(observer, target).observerToTargetTrueBearingRelativeToNorthDeg);
        Assert.Equal(germanBonus, DuskOffset(scharnhorst, goodHope));
        Assert.Equal(britishBonus, DuskOffset(goodHope, scharnhorst));
        session.SetSimulationSpeed(SimulationSpeed.Realtime);
        for (int i = 0; i < 164; i++) session.AdvanceWallClock(1);
        Assert.Equal(BattlePhase.Running, session.Phase);
        Assert.Equal(start.AddSeconds(164), state.dateTime);
        Assert.Equal(DayNightLevel.Twilight, state.GetSunPosition(goodHope.position).GetDayNightLevel());

        // Keep the observer fixed when checking the local astronomical transition.
        state.dateTime = start.AddMinutes(35).AddSeconds(44);
        Assert.Equal(DayNightLevel.Twilight, state.GetSunPosition(startingPosition).GetDayNightLevel());
        state.Step(1);
        Assert.Equal(DayNightLevel.Night, state.GetSunPosition(startingPosition).GetDayNightLevel());
        state.dateTime = start.AddMinutes(45);
        Assert.Equal(0, DuskOffset(scharnhorst, goodHope));
        var night = state.GetSunPosition(startingPosition);
        Assert.InRange(night.altitudeDeg, -13.61, -13.58);
        Assert.Equal(NavalUtils.GetSunPosition(state.dateTime, startingPosition).altitudeDeg, night.altitudeDeg);
    }
}
