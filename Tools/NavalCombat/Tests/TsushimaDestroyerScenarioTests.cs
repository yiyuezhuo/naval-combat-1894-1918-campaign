using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class TsushimaDestroyerScenarioTests
{
    [Fact]
    public void BothDestroyerDivisionsReceiveIndependentOrdersAtFirstDecision()
    {
        var session = ScenarioFixture.LoadSession("RJS - Tsushima Destroyer Test.scen.xml");
        session.StartObserverBattle();
        var game = session.GameState;
        game.SetFogOfWar(false);
        Assert.Equal(18, game.shipLogsOnMap.Count());
        Assert.Equal(2, session.RootGroups.Count);

        ShipLog CheckSide(string fleet, string division, string flagship, string[] names)
        {
            var side = Assert.Single(session.RootGroups, g => g.name.english == fleet);
            var ships = side.Walk<ShipLog>().ToArray();
            Assert.Equal(9, ships.Length);
            var line = ships.Where(s => s.shipClass.type == ShipType.Battleship).ToArray();
            Assert.Equal(4, line.Length);
            Assert.All(line, s => Assert.Equal(flagship, s.GetControlRoot().namedShip.name.english));
            if (fleet == "Pacific Fleet")
                Assert.All(line, s => Assert.Equal("Borodino", s.shipClass.name.english));

            var group = Assert.Single(side.Walk<ShipGroup>(), g => g.name.english == division);
            var boats = group.Walk<ShipLog>().ToArray();
            Assert.Equal(names, boats.Select(s => s.namedShip.name.english).ToArray());
            Assert.All(boats, s =>
            {
                Assert.Equal(ShipType.Destroyer, s.shipClass.type);
                Assert.Same(boats[0], s.GetControlRoot());
                Assert.Contains(s.torpedoSectorStatus.mountStatus, tube => tube.currentLoad > 0);
            });
            return boats[0];
        }

        var japan = CheckSide("Combined Fleet", "1st Destroyer Division", "Mikasa",
            ["Harusame", "Fubuki", "Ariake", "Arare", "Akatsuki II"]);
        var russia = CheckSide("Pacific Fleet", "2nd Destroyer Division", "Kniaz Suvarov",
            ["Blestyashtchi", "Bezuprechni", "Bodri", "Gromki", "Grozni"]);

        var previous = RandomUtils.rand;
        try
        {
            RandomUtils.SetSeed(1905);
            for (int i = 0; i < 60; i++) game.Step(1);
            Assert.NotNull(japan.torpedoManeuver);
            Assert.NotNull(russia.torpedoManeuver);
        }
        finally { RandomUtils.rand = previous; }
    }
}
