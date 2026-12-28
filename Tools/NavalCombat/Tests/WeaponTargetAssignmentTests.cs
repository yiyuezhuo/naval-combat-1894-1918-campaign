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

    static (ShipLog ship, BatteryStatus gun, ShipLog a, ShipLog b) SplitBattery(bool main = false)
    {
        var (ship, a, b) = Tsushima();
        var gun = ship.batteryStatus.Single(g => g.GetBatteryRecord().shellSizeInch == (main ? 12 : 6));
        foreach (var other in ship.batteryStatus.Where(g => g != gun)) other.ammunition = new();
        foreach (var rapid in ship.rapidFiringStatus) rapid.ammunition = 0;
        foreach (var tube in ship.torpedoSectorStatus.mountStatus) tube.currentLoad = 0;
        a.position = EastOf(ship, 5500);
        b.position = EastOf(ship, -5500);
        if (main) ship.headingDeg = 90;
        return (ship, gun, a, b);
    }

    [Theory]
    [InlineData(false, 7)]
    [InlineData(true, 1)]
    public void OppositeArcsSplitWithIndependentDirectorsAndStableProgress(bool main, int mountsPerTarget)
    {
        var (ship, gun, a, b) = SplitBattery(main);
        var solver = new WeaponTargetAssignmentSolver();
        solver.Solve([ship], [a, b]);
        foreach (var target in new[] { a, b })
        {
            var bearing = MeasureStats.Measure(ship, target).observerToTargetBearingRelativeToBowDeg;
            var firing = gun.mountStatus.Where(m => m.GetFiringTarget() == target).ToList();
            Assert.Equal(mountsPerTarget, firing.Count);
            Assert.All(firing, m => Assert.True(m.MountRecord.IsInArc(bearing)));
            Assert.Single(gun.fireControlSystemStatusRecords, f => f.GetTarget() == target);
        }

        foreach (var m in gun.mountStatus) m.processSeconds = 37;
        foreach (var f in gun.fireControlSystemStatusRecords) f.Step(120);
        gun.NotifyHitOnTarget(a);
        var directors = gun.fireControlSystemStatusRecords.Select(f => (f.GetTarget(), f.trackingState)).ToArray();
        solver.Solve([ship], [b, a]);
        Assert.All(gun.mountStatus, m => Assert.Equal(37, m.processSeconds));
        Assert.Equal(directors, gun.fireControlSystemStatusRecords.Select(f => (f.GetTarget(), f.trackingState)));

        var inspection = solver.CreateInspectionSession([ship], [a, b]);
        Assert.True(inspection.StepNext());
        var row = Assert.Single(inspection.CurrentRows);
        Assert.Equal(1, row.assignedTargets);
        Assert.Equal(mountsPerTarget, row.remainingMounts);
        Assert.Equal(mountsPerTarget, row.candidateMounts);
        Assert.True(row.isCurrentTarget);
        Assert.Equal(1.2 + 37d / 120, row.currentTargetFireEffectivenessFactor, 8);
        Assert.Equal(0, row.currentOverConcentrationScore);
        Assert.True(inspection.StepNext());
        Assert.Empty(inspection.CurrentRows);
        Assert.All(gun.mountStatus, m => Assert.Equal(37, m.processSeconds));
        Assert.Equal(directors, gun.fireControlSystemStatusRecords.Select(f => (f.GetTarget(), f.trackingState)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void RemainingGunsUseLocalControlWhenDirectorsRunOut(int working)
    {
        var (ship, gun, a, b) = SplitBattery();
        foreach (var f in gun.fireControlSystemStatusRecords.Skip(working))
            f.trackingState = TrackingSystemState.Destroyed;
        var solver = new WeaponTargetAssignmentSolver();
        var inspection = solver.CreateInspectionSession([ship], [a, b]);
        Assert.Equal(working == 0, inspection.BestRow.localControl);
        var before = inspection.CurrentRows.Single(r => r != inspection.BestRow);
        Assert.True(inspection.StepNext());
        var other = Assert.Single(inspection.CurrentRows);
        Assert.True(other.localControl);
        if (working == 1) Assert.True(other.tryAddedFirepowerScoreBase < before.tryAddedFirepowerScoreBase);
        Assert.True(inspection.StepNext());

        using var context = GunneryFireContext.Begin();
        int local = 0;
        foreach (var target in new[] { a, b })
        {
            var mount = gun.mountStatus.First(m => m.GetFiringTarget() == target);
            var rate = mount.GetCurrentHitProbabilityBreakdown(context);
            Assert.True(rate.canFire, rate.blockedReason.ToString());
            Assert.Equal(0, rate.overConcentrationOffset);
            if (rate.trackingLocalControl) local++;
        }
        Assert.Equal(2 - working, local);
    }

    [Fact]
    public void OverlappingArcsRemoveOnlyCommittedMountsAndRepriceOtherTargets()
    {
        var (ship, gun, a, b) = SplitBattery();
        // Two unique mounts and one shared mount. Either target can win first.
        foreach (var m in gun.mountStatus) m.MountRecord.arcOverride = [];
        MountArcRecord east = new() { startDeg = 70, CoverageDeg = 40 };
        MountArcRecord west = new() { startDeg = 250, CoverageDeg = 40 };
        gun.mountStatus[0].MountRecord.arcOverride = [east];
        gun.mountStatus[1].MountRecord.arcOverride = [east, west];
        gun.mountStatus[2].MountRecord.arcOverride = [west];
        var solver = new WeaponTargetAssignmentSolver();
        var inspection = solver.CreateInspectionSession([ship], [a, b]);
        var first = inspection.BestRow;
        var other = inspection.CurrentRows.Single(r => r != first);
        Assert.Equal(3, first.remainingMounts);
        Assert.Equal(2, first.candidateMounts);
        Assert.True(inspection.StepNext());
        var second = Assert.Single(inspection.CurrentRows);
        Assert.Equal(other.targetName, second.targetName);
        Assert.Equal(1, second.candidateMounts);
        Assert.Equal(1, second.remainingMounts);
        Assert.Equal(other.tryAddedFirepowerScoreBase / 2, second.tryAddedFirepowerScoreBase, 8);
        Assert.True(inspection.StepNext());
        Assert.False(inspection.CanStep);
        var expected = gun.mountStatus.Select(m => m.GetFiringTarget()).ToArray();
        Assert.Equal(3, expected.Count(t => t != null));
        Assert.Same(a, expected[0]);
        Assert.Same(b, expected[2]);
        gun.ResetFiringTarget();
        solver.Solve([ship], [a, b]);
        Assert.Equal(expected, gun.mountStatus.Select(m => m.GetFiringTarget()));
    }

    [Fact]
    public void BlockedSplitRetainsOnlyStillViableOrders()
    {
        var (ship, gun, a, b) = SplitBattery();
        var solver = new WeaponTargetAssignmentSolver();
        solver.Solve([ship], [a, b]);
        var targets = gun.mountStatus.Select(m => m.GetFiringTarget()).ToArray();
        gun.AddSubState(new BatteryTargetChangeBlocker());
        solver.Solve([ship], [b, a]);
        Assert.Equal(targets, gun.mountStatus.Select(m => m.GetFiringTarget()));
        a.position = EastOf(ship, 50000);
        solver.Solve([ship], [a, b]);
        Assert.Equal(7, gun.mountStatus.Count(m => m.GetFiringTarget() == b));
        Assert.Equal(7, gun.mountStatus.Count(m => m.GetFiringTarget() == null));
        Assert.DoesNotContain(gun.fireControlSystemStatusRecords, f => f.GetTarget() == a);
    }

    [Fact]
    public void ShipLevelTargetRestrictsAllMountsAndDirectors()
    {
        var (ship, gun, a, b) = SplitBattery();
        var solver = new WeaponTargetAssignmentSolver();
        solver.Solve([ship], [a, b]);
        ship.shipLevelFiringTargetObjectId = a.objectId;
        solver.Solve([ship], [a, b]);
        Assert.Equal(7, gun.mountStatus.Count(m => m.GetFiringTarget() == a));
        Assert.Equal(7, gun.mountStatus.Count(m => m.GetFiringTarget() == null));
        Assert.DoesNotContain(gun.fireControlSystemStatusRecords, f => f.GetTarget() == b);
    }

    [Fact]
    public void RemainingMountsStayIdleWhenAddingFireWouldReduceTotalScore()
    {
        var (ship, battleship, cruiser) = Tsushima();
        battleship.position = EastOf(ship, 5500);
        cruiser.position = EastOf(ship, -5500);
        var secondary = ship.batteryStatus.Single(g => g.GetBatteryRecord().shellSizeInch == 6);
        var solver = new WeaponTargetAssignmentSolver();
        var inspection = solver.CreateInspectionSession([ship], [battleship, cruiser]);
        while (inspection.StepNext()) { }
        var unused = Assert.Single(inspection.CurrentRows);
        Assert.Equal(7, unused.candidateMounts);
        Assert.Equal(1, unused.currentOverConcentrationScore);
        Assert.True(unused.finalGain < 0);

        foreach (var battery in ship.GetBatteries()) battery.ResetFiringTarget();
        solver.Solve([ship], [battleship, cruiser]);
        Assert.Equal(7, secondary.mountStatus.Count(m => m.GetFiringTarget() == cruiser));
        Assert.Equal(7, secondary.mountStatus.Count(m => m.GetFiringTarget() == null));
    }

    [Fact]
    public void SpareDirectorKeepsTrackingUntilAnotherTargetNeedsIt()
    {
        var (ship, gun, a, b) = SplitBattery();
        ((IWTABattery)gun).SetFiringTarget(a);
        foreach (var director in gun.fireControlSystemStatusRecords) director.Step(120);
        var solver = new WeaponTargetAssignmentSolver();
        solver.Solve([ship], [a]);
        Assert.All(gun.fireControlSystemStatusRecords, director =>
        {
            Assert.Same(a, director.GetTarget());
            Assert.Equal(TrackingSystemState.Tracking, director.trackingState);
        });

        solver.Solve([ship], [a, b]);
        var retained = Assert.Single(gun.fireControlSystemStatusRecords, d => d.GetTarget() == a);
        var switched = Assert.Single(gun.fireControlSystemStatusRecords, d => d.GetTarget() == b);
        Assert.Equal(TrackingSystemState.Tracking, retained.trackingState);
        Assert.Equal(TrackingSystemState.BeginTracking, switched.trackingState);
    }

    static double TargetValue(WeaponTargetAssignmentGainRow row) =>
        (1 + row.targetSelfFirepower) * row.targetUrgencyFactor / (1 + row.targetSurvivability);

    [Theory]
    [InlineData(5500, 9, 6, false)]
    [InlineData(3500, 11, 11, true)]
    [InlineData(1500, 14, 14, true)]
    public void ConcentrationUsesEachGunsRangeAdjustedHitTable(int yards, int mainFc, int secondaryFc, bool bothFire)
    {
        var (ship, target, _) = Tsushima();
        target.position = EastOf(ship, yards);
        var main = ship.batteryStatus.Single(g => g.GetBatteryRecord().shellSizeInch == 12);
        var solver = new WeaponTargetAssignmentSolver();
        var inspection = solver.CreateInspectionSession([ship], [target]);
        var first = inspection.BestRow;
        Assert.Equal(1, first.tryAddedOverconcentrationScore);
        Assert.Equal(0, first.existingFirepowerLoss);
        Assert.Equal(first.tryAddedFirepowerScoreBase * TargetValue(first), first.finalGain, 8);
        bool mainFirst = first.batteryName == main.GetBatteryRecord().name.GetShortName();
        double fc1 = mainFirst ? mainFc : secondaryFc;
        double fc2 = mainFirst ? secondaryFc : mainFc;
        Assert.Equal(fc1, first.projectedFireControl);

        Assert.True(inspection.StepNext());
        var second = Assert.Single(inspection.CurrentRows, r => r.tryAddedOverconcentrationScore == 1);
        Assert.Equal(fc2, second.projectedFireControl);
        double P(double fc) => RuleChart.GetHitProbP100(fc);
        var loss = first.tryAddedFirepowerScoreBase * (1 - P(fc1 - 1) / P(fc1));
        var added = second.tryAddedFirepowerScoreBase * P(fc2 - 1) / P(fc2);
        Assert.Equal(loss, second.existingFirepowerLoss, 8);
        Assert.Equal(added, second.tryAddedFirepowerScoreEffective, 8);
        Assert.Equal((added - loss) * TargetValue(second), second.finalGain, 8);
        Assert.Equal(bothFire, second.finalGain > 0);
        foreach (var other in inspection.CurrentRows.Where(r => r.tryAddedOverconcentrationScore == 0))
        {
            Assert.Equal(0, other.existingFirepowerLoss);
            Assert.Equal(other.tryAddedFirepowerScoreBase * TargetValue(other), other.finalGain, 8);
        }

        foreach (var battery in ship.GetBatteries()) battery.ResetFiringTarget();
        solver.Solve([ship], [target]);
        Assert.Equal(bothFire ? 2 : 1, ship.batteryStatus.Count(g => g.mountStatus.Any(m => m.GetFiringTarget() == target)));
    }

    [Fact]
    public void ThirdBatteryRepricesBothLockedGunsIncludingLocalControl()
    {
        var (ship, target, _) = Tsushima();
        target.position = EastOf(ship, 5500);
        var other = NavalGameState.Instance.shipLogsOnMap.Single(s => s.namedShip.name.english == "Shikishima");
        other.position = ship.position.Clone();
        other.headingDeg = ship.headingDeg;
        other.speedKnots = ship.speedKnots;
        var main = ship.batteryStatus.Single(g => g.GetBatteryRecord().shellSizeInch == 12);
        var secondary = ship.batteryStatus.Single(g => g.GetBatteryRecord().shellSizeInch == 6);
        foreach (var fcs in secondary.fireControlSystemStatusRecords)
            fcs.trackingState = TrackingSystemState.Destroyed;
        var solver = new WeaponTargetAssignmentSolver();
        var rows = solver.CreateInspectionSession([ship], [target]).CurrentRows;
        var normal = rows.Single(r => r.batteryName == main.GetBatteryRecord().name.GetShortName());
        var local = rows.Single(r => r.batteryName == secondary.GetBatteryRecord().name.GetShortName());
        Assert.True(local.localControl);
        Assert.Equal(3.5, local.projectedFireControl); // 5 / 2 + 1 for size
        foreach (var gun in new[] { main, secondary })
        {
            ((IWTABattery)gun).SetFiringTarget(target);
            gun.AddSubState(new BatteryTargetChangeBlocker());
        }

        var inspection = solver.CreateInspectionSession([ship, other], [target]);
        var third = inspection.CurrentRows.First(r => r.tryAddedOverconcentrationScore == 1);
        Assert.Equal(2, third.currentOverConcentrationScore);
        double At(WeaponTargetAssignmentGainRow r, int penalty) => r.tryAddedFirepowerScoreBase *
            RuleChart.GetHitProbP100(r.projectedFireControl - penalty) / RuleChart.GetHitProbP100(r.projectedFireControl);
        var current = At(normal, 1) + At(local, 1);
        var after = At(normal, 2) + At(local, 2);
        Assert.Equal(current, third.currentUnderFirepower, 8);
        Assert.Equal(current - after, third.existingFirepowerLoss, 8);
        Assert.Equal(At(third, 2), third.tryAddedFirepowerScoreEffective, 8);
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
    public void RapidFireDoesNotBringOutOfRangeBatteriesIntoTheAssignment()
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
