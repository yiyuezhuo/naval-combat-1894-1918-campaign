using GeographicLib;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class WeaponTargetAssignmentTests
{
    static LatLon EastOf(ShipLog ship, double yards)
    {
        Geodesic.WGS84.Direct(ship.position.LatDeg, ship.position.LonDeg, 90,
            yards * .9144, out var lat, out var lon);
        return new(lat, lon);
    }

    static (ShipLog mikasa, ShipLog suvarov, ShipLog zhemchug) Tsushima()
    {
        var ships = ScenarioFixture.LoadSession("RJH - The Battle of Tsushima.scen.xml").GameState.shipLogsOnMap;
        ShipLog Ship(string name) => ships.Single(s => s.namedShip.name.english == name);
        var mikasa = Ship("Mikasa");
        var suvarov = Ship("Kniaz Suvarov");
        var zhemchug = Ship("Zhemchug");
        foreach (var ship in new[] { mikasa, suvarov, zhemchug })
        {
            ship.speedKnots = 12;
            ship.headingDeg = 0;
        }
        suvarov.position = EastOf(mikasa, 6500);
        zhemchug.position = suvarov.position.Clone();
        return (mikasa, suvarov, zhemchug);
    }

    [Fact]
    public void ArmorAndReturnFireSeparateMainAndSecondaryTargetsAtEqualRange()
    {
        var (mikasa, battleship, cruiser) = Tsushima();
        var solver = new WeaponTargetAssignmentSolver();
        var main = mikasa.batteryStatus.Single(b => b.GetBatteryRecord().shellSizeInch == 12);
        var secondary = mikasa.batteryStatus.Single(b => b.GetBatteryRecord().shellSizeInch == 6);
        solver.Solve([mikasa], [cruiser, battleship]);
        Assert.Same(battleship, ((IWTABattery)main).GetCurrentFiringTarget());
        Assert.Same(cruiser, ((IWTABattery)secondary).GetCurrentFiringTarget());
        Assert.Equal(battleship.shipClass.damagePoint, ((IWTAObject)battleship).EvaluateSurvivability());
    }

    [Fact]
    public void ReturnFireDependsOnEachShipsOwnRangeArcAndAmmunition()
    {
        var (near, far, enemy) = Tsushima();
        far.position = EastOf(enemy, 12500);
        // Isolate conventional gun arcs from the cruiser's independent rapid fire.
        foreach (var rapid in enemy.rapidFiringStatus) rapid.ammunition = 0;
        var solver = new WeaponTargetAssignmentSolver();
        double Threat(ShipLog shooter)
        {
            var rows = solver.CreateInspectionSession([near, far], [enemy]).CurrentRows;
            return rows.First(r => r.shooterName == shooter.namedShip.name.GetShortName()).targetShortTermThreat;
        }
        Assert.True(Threat(near) > 0);
        Assert.Equal(0, Threat(far));
        foreach (var gun in enemy.batteryStatus.SelectMany(b => b.mountStatus))
            gun.MountRecord.arcOverride = [new MountArcRecord { startDeg = 60, CoverageDeg = 60 }];
        Assert.Equal(0, Threat(near));
        enemy.headingDeg = 180;
        Assert.True(Threat(near) > 0);
        foreach (var battery in enemy.batteryStatus) battery.ammunition = new();
        Assert.Equal(0, Threat(near));
    }

    [Fact]
    public void ShortRangeUrgencyRequiresLoadedTubesBearingOnTheShooter()
    {
        var (ship, _, enemy) = Tsushima();
        enemy.position = EastOf(ship, 900);
        var sector = enemy.torpedoSectorStatus;
        foreach (var mount in sector.mountStatus) mount.currentLoad = 0;
        var tube = sector.mountStatus.First();
        enemy.shipClass.torpedoSector.torpedoSettings = [new() { speedKnots = 30, rangeYards = 1000 }];
        tube.MountRecord.arcOverride = [new MountArcRecord { startDeg = 240, CoverageDeg = 60 }];
        var solver = new WeaponTargetAssignmentSolver();
        double Urgency() => solver.CreateInspectionSession([ship], [enemy]).CurrentRows.First().targetUrgencyFactor;
        Assert.Equal(1, Urgency());
        tube.currentLoad = 1;
        Assert.Equal(WeaponTargetAssignmentSolver.torpedoThreatTargetUrgencyFactor, Urgency());
        enemy.headingDeg = 180;
        Assert.Equal(1, Urgency());
        enemy.headingDeg = 0;
        enemy.position = EastOf(ship, 1200);
        Assert.Equal(1, Urgency());
    }

    [Fact]
    public void ManualShellSelectionAndFallbackConstrainProjectionWithoutSpendingRounds()
    {
        var (ship, target, _) = Tsushima();
        var main = ship.batteryStatus.Single(b => b.GetBatteryRecord().shellSizeInch == 12);
        ship.doctrine.ammunitionSwitchAutomaticType = new() { isInherited = false, value = AutomaticType.Manual };
        ship.doctrine.ammunitionFallbackable = new() { isInherited = false, value = false };
        main.ammunition = new() { common = 20 };
        foreach (var mount in main.mountStatus) mount.ammunitionType = AmmunitionType.ArmorPiercing;
        var solver = new WeaponTargetAssignmentSolver();
        bool Eligible() => solver.CreateInspectionSession([ship], [target]).CurrentRows
            .Any(r => r.batteryName == main.GetBatteryRecord().name.GetShortName());
        Assert.False(Eligible());
        ship.doctrine.ammunitionFallbackable.value = true;
        Assert.True(Eligible());
        Assert.Equal(20, main.ammunition.common);
        Assert.All(main.mountStatus, m => Assert.Equal(AmmunitionType.ArmorPiercing, m.ammunitionType));
    }

    [Fact]
    public void RangePrefilterPreservesMarginalShotsAcrossTheDateLine()
    {
        var (ship, target, _) = Tsushima();
        ship.position = new LatLon(0, 179.99);
        ship.headingDeg = 90;
        var main = ship.batteryStatus.Single(b => b.GetBatteryRecord().shellSizeInch == 12);
        var gun = main.GetBatteryRecord();
        // Make the main guns the only possible candidate, just inside the range
        // cutoff in a direction where the spherical approximation overestimates.
        ship.torpedoSectorStatus.mountStatus.ForEach(m => m.currentLoad = 0);
        foreach (var battery in ship.batteryStatus.Where(b => b != main)) battery.ammunition = new();
        foreach (var rapid in ship.rapidFiringStatus) rapid.ammunition = 0;
        void Place(double yards)
        {
            Geodesic.WGS84.Direct(ship.position.LatDeg, ship.position.LonDeg, 10, yards * .9144, out var lat, out var lon);
            target.position = new(lat, lon);
            target.headingDeg = 100;
            Assert.True(lon < 0);
        }
        var solver = new WeaponTargetAssignmentSolver();
        Place(gun.rangeYards - 1);
        Assert.True(MeasureStats.Approximation.HaversineDistanceYards(ship, target) > gun.rangeYards);
        solver.Solve([ship], [target]);
        Assert.Same(target, ((IWTABattery)main).GetCurrentFiringTarget());
        Place(gun.rangeYards + 1);
        solver.Solve([ship], [target]);
        Assert.Null(((IWTABattery)main).GetCurrentFiringTarget());
    }

    [Fact]
    public void ReverseAspectUsesRelativeBearingEvenWhenObserverIsHeadingEast()
    {
        var (ship, other, _) = Tsushima();
        ship.headingDeg = 90;
        Assert.Equal(TargetAspect.Narrow, MeasureStats.Measure(ship, other).observerPresentAspectFromTarget);
        ship.headingDeg = 0;
        Assert.Equal(TargetAspect.Broad, MeasureStats.Measure(ship, other).observerPresentAspectFromTarget);
    }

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
