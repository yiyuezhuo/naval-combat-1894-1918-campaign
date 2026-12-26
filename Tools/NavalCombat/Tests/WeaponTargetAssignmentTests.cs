using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class WeaponTargetAssignmentTests
{
    static (ShipLog averof, ShipLog aspis, ShipLog fort) Lemnos()
    {
        var ships = ScenarioFixture.LoadSession("FBH - The Battle of Lemnos.scen.xml").GameState.shipLogsOnMap;
        ShipLog Ship(string name) => ships.Single(s => s.namedShip.name.english == name);
        return (Ship("Georgios Averof"), Ship("Aspis"), Ship("Cape Helles Fort"));
    }

    [Fact]
    public void RapidFireCannotGiveAnOutOfRangeBatteryAnUnderFireBonus()
    {
        var (averof, aspis, fort) = Lemnos();
        var solver = new WeaponTargetAssignmentSolver();
        solver.Solve([averof, aspis], [fort]);

        Assert.Contains(fort, aspis.GetFiringToTargets());
        Assert.Empty(averof.GetFiringToTargets());
        var inspection = solver.CreateInspectionSession([averof, aspis], [fort]);
        Assert.True(inspection.CanStep);
        Assert.Equal(0, inspection.BestRow.tryAddedOverconcentrationScore);
        while (inspection.CanStep)
        {
            Assert.True(inspection.BestRow.tryAddedFirepowerScoreEffective > 0);
            inspection.StepNext();
        }
        Assert.Empty(averof.GetFiringToTargets());
    }

    [Fact]
    public void LockedOutOfRangeBatteryDoesNotCountTowardsConcentration()
    {
        var (averof, aspis, fort) = Lemnos();
        var battery = averof.batteryStatus.First();
        battery.AddSubState(new BatteryTargetChangeBlocker());
        foreach (var mount in battery.mountStatus)
            mount.SetFiringTarget(fort);

        var solver = new WeaponTargetAssignmentSolver();
        var inspection = solver.CreateInspectionSession([averof, aspis], [fort]);
        Assert.True(inspection.CanStep);
        Assert.Equal(0, inspection.BestRow.currentOverConcentrationScore);
        solver.Solve([averof, aspis], [fort]);
        Assert.Empty(averof.GetFiringToTargets());
    }

    [Fact]
    public void AutomaticAssignmentClearsGunsAndDirectorsWhenTargetLeavesRange()
    {
        var (averof, aspis, fort) = Lemnos();
        var battery = averof.batteryStatus.First();
        var farPosition = averof.position;
        averof.position = aspis.position.Clone();
        battery.SetFiringTargetAutomatic(fort);
        Assert.Contains(battery.mountStatus, m => m.GetFiringTarget() == fort);
        Assert.Contains(battery.fireControlSystemStatusRecords, f => f.GetTarget() == fort);

        averof.position = farPosition;
        battery.SetFiringTargetAutomatic(fort);
        Assert.All(battery.mountStatus, m => Assert.Null(m.firingTargetObjectId));
        Assert.All(battery.fireControlSystemStatusRecords, f => Assert.Null(f.targetObjectId));
    }
}
