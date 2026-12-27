using NavalCombat.Application;
using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class ManualTargetTests
{
    static (BattleSession session, ShipLog actor, ShipLog enemy) Ulsan()
    {
        var session = ScenarioFixture.LoadSession();
        var ships = session.GameState.shipLogsOnMap.ToDictionary(s => s.namedShip.name.english);
        var actor = ships["Rossiya"];
        session.StartBattle(session.RootGroups.Single(g => g.Walk<ShipLog>().Contains(actor)).objectId);
        return (session, actor, ships["Idzumo"]);
    }

    [Fact]
    public void AssignmentsAreIndependentAndDoNotChangeDoctrineOrLaunchWeapons()
    {
        var (session, actor, enemy) = Ulsan();
        var other = session.GameState.shipLogsOnMap.First(s => !session.IsPlayerSideMember(s) && s != enemy);
        session.SetAttackConstraint(actor.objectId, other.objectId);
        var battery = actor.batteryStatus[0];
        var gun = battery.mountStatus[0];
        var untouched = battery.mountStatus[1];
        untouched.SetFiringTarget(other);
        untouched.processSeconds = 12;
        var director = battery.fireControlSystemStatusRecords[0];
        var rapid = actor.rapidFiringStatus[0];
        var side = NavalUtils.GetBatterySide(MeasureStats.MeasureApproximation(actor, enemy).observerToTargetBearingRelativeToBowDeg);
        var tube = actor.torpedoSectorStatus.mountStatus[0];
        var rounds = battery.ammunition.GetTotalValue();
        var torpedoes = actor.torpedoSectorStatus.GetAmmunitionMagazinePlusLoaded();
        var orders = new ManualTargetOrders();
        orders.Guns[gun] = orders.Directors[director] = orders.RapidFire[(rapid, side)] = orders.Torpedoes[tube] = true;
        orders.Ammunition[gun] = AmmunitionType.Common;
        session.SetManualTargets(actor.objectId, enemy.objectId, orders);

        Assert.Same(enemy, gun.GetFiringTarget());
        Assert.Equal(AmmunitionType.Common, gun.ammunitionType);
        Assert.Same(enemy, director.GetTarget());
        Assert.Equal(TrackingSystemState.BeginTracking, director.trackingState);
        var allocation = Assert.Single(rapid.targettingRecords);
        Assert.Same(enemy, allocation.GetTarget());
        Assert.Equal(rapid.GetAvailableBarrels(side), allocation.allocated);
        Assert.Same(enemy, tube.GetFiringTarget());
        Assert.Equal(rounds, battery.ammunition.GetTotalValue());
        Assert.Equal(torpedoes, actor.torpedoSectorStatus.GetAmmunitionMagazinePlusLoaded());
        Assert.Empty(session.GameState.launchedTorpedos);
        Assert.Equal(AutomaticType.Automatic, actor.doctrine.GetFireAutomaticType());
        Assert.Equal(AutomaticType.Automatic, actor.doctrine.GetAmmunitionSwitchAutomaticType());
        Assert.Equal(other.objectId, actor.shipLevelFiringTargetObjectId);

        gun.processSeconds = director.trackingSeconds = allocation.processingSeconds = 5;
        session.SetManualTargets(actor.objectId, enemy.objectId, orders);
        Assert.Equal(5, gun.processSeconds);
        Assert.Equal(5, director.trackingSeconds);
        Assert.Equal(5, allocation.processingSeconds);
        orders.Guns[gun] = orders.Directors[director] = orders.RapidFire[(rapid, side)] = orders.Torpedoes[tube] = false;
        session.SetManualTargets(actor.objectId, enemy.objectId, orders);
        Assert.Null(gun.GetFiringTarget());
        Assert.Null(director.GetTarget());
        Assert.Empty(rapid.targettingRecords);
        Assert.Null(tube.GetFiringTarget());
        Assert.Same(other, untouched.GetFiringTarget());
        Assert.Equal(12, untouched.processSeconds);
    }

    [Fact]
    public void InvalidOrDamagedStationsCannotPartiallyApplyAnOrder()
    {
        var (session, actor, enemy) = Ulsan();
        var battery = actor.batteryStatus[0];
        var gun = battery.mountStatus[0];
        var director = battery.fireControlSystemStatusRecords[0];
        var orders = new ManualTargetOrders();
        orders.Guns[gun] = true;
        void Apply() => session.SetManualTargets(actor.objectId, enemy.objectId, orders);
        Assert.Throws<InvalidOperationException>(() => session.SetManualTargets(actor.objectId, actor.objectId, orders));
        orders.Torpedoes[enemy.torpedoSectorStatus.mountStatus[0]] = true;
        Assert.Throws<InvalidOperationException>(Apply);
        orders.Torpedoes.Clear();
        orders.Ammunition[gun] = AmmunitionType.HighExplosive;
        Assert.Throws<InvalidOperationException>(Apply);
        orders.Ammunition.Clear();
        director.trackingState = TrackingSystemState.Destroyed;
        orders.Directors[director] = true;
        Assert.Throws<InvalidOperationException>(Apply);
        Assert.Equal(TrackingSystemState.Destroyed, director.trackingState);
        orders.Directors.Clear();
        battery.AddSubState(new BatteryTargetChangeBlocker());
        Assert.Throws<InvalidOperationException>(Apply);
        Assert.Null(gun.GetFiringTarget());
        Assert.Equal(AmmunitionType.ArmorPiercing, gun.ammunitionType);
    }

    [Fact]
    public void OnlyMountsBearingOnTargetCanFireAndAutomaticAmmoDoesNotRetarget()
    {
        var (session, actor, enemy) = Ulsan();
        actor.doctrine.fireAutomaticType.isInherited = actor.doctrine.ammunitionSwitchAutomaticType.isInherited = false;
        actor.doctrine.fireAutomaticType.value = actor.doctrine.ammunitionSwitchAutomaticType.value = AutomaticType.Manual;
        var guns = actor.batteryStatus[0].mountStatus;
        var bearing = MeasureStats.MeasureApproximation(actor, enemy).observerToTargetBearingRelativeToBowDeg;
        var bearingGun = guns.First(m => m.MountRecord.IsInArc(bearing));
        var maskedGun = guns.First(m => !m.MountRecord.IsInArc(bearing));
        var rapid = actor.rapidFiringStatus[0];
        var orders = new ManualTargetOrders();
        orders.Guns[bearingGun] = orders.Guns[maskedGun] = true;
        orders.Ammunition[bearingGun] = AmmunitionType.Common;
        orders.RapidFire[(rapid, NavalUtils.GetBatterySide(bearing))] = true;
        session.SetManualTargets(actor.objectId, enemy.objectId, orders);
        session.GameState.Step(1);
        Assert.True(bearingGun.processSeconds > 0);
        Assert.Equal(0, maskedGun.processSeconds);
        Assert.Equal(AmmunitionType.Common, bearingGun.ammunitionType);
        var allocation = Assert.Single(rapid.targettingRecords);
        var before = allocation.processingSeconds;
        actor.headingDeg = MeasureUtils.NormalizeAngle(actor.headingDeg + 180);
        actor.doctrine.ammunitionSwitchAutomaticType.value = AutomaticType.Automatic;
        using var context = GunneryFireContext.Begin();
        rapid.Step(1);
        Assert.Equal(before, allocation.processingSeconds);
        Assert.Equal(RapidFiringStatus.BreakdownBlockedReason.OutOfArc,
            rapid.GetCurrentHitProbabilityBreakdown(allocation, context).blockedReason);
        bearingGun.Step(1);
        Assert.Equal(AmmunitionType.ArmorPiercing, bearingGun.ammunitionType);
        Assert.Same(enemy, bearingGun.GetFiringTarget());
    }
}
