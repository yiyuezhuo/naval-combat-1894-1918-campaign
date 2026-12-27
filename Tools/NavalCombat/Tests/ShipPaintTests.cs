using CoreUtils;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ShipPaintTests
{
    [Theory]
    [InlineData("FBH - The Battle of Cape Helles.scen.xml", 0)]
    [InlineData("FBH - The Battle of Lemnos.scen.xml", 2)]
    public void AegeanBattleColours(string file, int destroyersPerSide)
    {
        var session = ScenarioFixture.LoadSession(file);
        var state = session.GameState;
        int year = session.ToScenarioTime(state.scenarioState.beginDateTime).Year;
        var counts = state.shipLogs.GroupBy(ship => ShipPaintRules.Battle(ship, year))
            .ToDictionary(group => group.Key, group => group.Count());
        Assert.Equal(4, counts[ShipPaintScheme.GreekGrey]);
        Assert.Equal(4, counts[ShipPaintScheme.OttomanKhaki]);
        Assert.Equal(destroyersPerSide, counts.GetValueOrDefault(ShipPaintScheme.GreekTorpedoBlack));
        Assert.Equal(destroyersPerSide, counts.GetValueOrDefault(ShipPaintScheme.OttomanTorpedoBlack));
        Assert.All(state.shipLogs.Where(ship => ship.shipClass.type == ShipType.LandBattery),
            fort => Assert.Equal(ShipPaintScheme.NeutralGrey, ShipPaintRules.Battle(fort, year)));
        Assert.Equal(4, counts[ShipPaintScheme.NeutralGrey]);
    }

    [Fact]
    public void OperatingNavySuppliesDefaultUnlessOverridden()
    {
        var state = ScenarioFixture.LoadSession("FBH - The Battle of Lemnos.scen.xml").GameState;
        var ship = state.shipLogs.Single(s => s.shipClass.type == ShipType.ArmoredCruiser);
        ship.paintCountry = Country.Turkey;
        Assert.Equal(ShipPaintScheme.OttomanKhaki, ShipPaintRules.Battle(ship, 1913));
        var group = ((IShipGroupMember)ship).GetParentGroup();
        group.paintScheme = ShipPaintScheme.GreekGrey;
        Assert.Equal(ShipPaintScheme.GreekGrey, ShipPaintRules.Battle(ship, 1913));
        ship.paintScheme = ShipPaintScheme.NeutralGrey;
        Assert.Equal(ShipPaintScheme.NeutralGrey, ShipPaintRules.Battle(ship, 1913));
    }
}
