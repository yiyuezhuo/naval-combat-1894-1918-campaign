using NavalCombatCore;

namespace NavalCombat.Tests;

public sealed class DamageControlAndStructuralLossTests
{
    [Theory]
    [InlineData(ShipOperationalState.AbandonShip)]
    [InlineData(ShipOperationalState.FloodingObstruction)]
    public void LossOfCrewCancelsExistingAllocationsAndPreventsUnassistedRepairs(ShipOperationalState state)
    {
        var ship = ScenarioFixture.LoadSession().GameState.shipLogsOnMap.First(s => s.batteryStatus.Count > 0);
        ship.shipClass.damageControlRatingUnmodified = 10;
        var mount = ship.batteryStatus[0].mountStatus[0];
        var damage = new SubState { lifeCycle = StateLifeCycle.SeverityBased, severity = 10 };
        damage.BeginAt(mount);
        var fire = new ShipboardFireState { lifeCycle = StateLifeCycle.ShipboardFire, severity = 20 };
        fire.BeginAt(ship);
        ship.DamageControlAssetAllocation();
        Assert.True(damage.damageControlApplied);
        Assert.True(fire.damageControlApplied);

        ship.operationalState = state;
        ship.DamageControlAssetAllocation();
        Assert.Equal(0, ship.EffectiveDamageControlRating);
        Assert.False(damage.damageControllable);
        Assert.False(damage.damageControlApplied);
        Assert.False(fire.damageControlApplied);
        damage.severity = -100; // Guarantees a successful repair if the unassisted roll still runs.
        damage.OnClockTick(mount, 120);
        Assert.Contains(damage, mount.subStates);
        var before = ship.damagePoint + ship.pendingDamagePoint;
        fire.OnClockTick(ship, 120);
        Assert.True(ship.damagePoint + ship.pendingDamagePoint > before);
    }

    [Fact]
    public void SinkingStillCompletesWithoutDamageControl()
    {
        var ship = ScenarioFixture.LoadSession().GameState.shipLogsOnMap.First();
        ship.operationalState = ShipOperationalState.FloodingObstruction;
        new SinkingState { lifeCycle = StateLifeCycle.DieRollPassed, dieRollThreshold = 100 }.BeginAt(ship);
        ship.StepDamageResolution(120);
        Assert.Equal(MapState.Destroyed, ship.mapState);
    }

    [Fact]
    public void AllocationEvaluatesEachCandidateOnceAndGivesTheWorstFiresPriority()
    {
        var ship = ScenarioFixture.LoadSession().GameState.shipLogs.First();
        ship.shipClass.damageControlRatingUnmodified = 2;
        ship.damageControlRatingHits = 0;
        ship.crewDamageControlFactor = 1;
        var fires = Enumerable.Range(1, 64).Select(i => new CountingFire
        {
            lifeCycle = StateLifeCycle.ShipboardFire, severity = i
        }).ToList();
        foreach (var fire in fires) fire.BeginAt(ship);
        var damage = new SubState { lifeCycle = StateLifeCycle.SeverityBased, severity = 1 };
        damage.BeginAt(ship);

        ship.DamageControlAssetAllocation();

        Assert.All(fires, fire => Assert.Equal(1, fire.PriorityCalls));
        Assert.Equal(new[] { 63d, 64d }, fires.Where(f => f.damageControlApplied).Select(f => f.severity));
        Assert.False(damage.damageControlApplied);
        new DamageControlModifier { isFightingFireBlocked = true }.BeginAt(ship);
        ship.DamageControlAssetAllocation();
        Assert.All(fires, fire => Assert.Equal(1, fire.PriorityCalls));
        Assert.All(fires, fire => Assert.False(fire.damageControlApplied));
        Assert.True(damage.damageControlApplied);
    }

    sealed class CountingFire : ShipboardFireState
    {
        public int PriorityCalls;
        public override double GetDamageControlPriorityCoef() { PriorityCalls++; return 1; }
    }

    [Theory]
    [InlineData(true, 999.99, false)]
    [InlineData(true, 1000, false)]
    [InlineData(true, 1000.01, true)]
    [InlineData(false, 1000.01, false)]
    public void StructuralLossUsesStrictThresholdAndBattleSetting(bool enabled, double damage, bool sunk)
    {
        var game = ScenarioFixture.LoadSession().GameState;
        Assert.True(game.scenarioState.sinkOnStructuralDamage);
        game.scenarioState.sinkOnStructuralDamage = enabled;
        var ship = game.shipLogs.First();
        ship.shipClass.damagePoint = 100;
        ship.mapState = MapState.Deployed;
        ship.damagePoint = damage;
        ship.StepDamageResolution(1);
        Assert.Equal(sunk, ship.mapState == MapState.Destroyed);
        Assert.Equal(sunk ? 1 : 0, ship.logs.OfType<ShipLogStringLog>()
            .Count(l => l.description.Contains("structural damage")));
    }

    [Fact]
    public void FireDamageCrossingTheThresholdSinksInTheSameStep()
    {
        var game = ScenarioFixture.LoadSession().GameState;
        var ship = game.shipLogs.First();
        ship.mapState = MapState.Deployed;
        ship.shipClass.damagePoint = 100;
        ship.damagePoint = 1000;
        ship.subStates.Add(new DamageDuringStep());
        ship.StepDamageResolution(1);
        Assert.Equal(MapState.Destroyed, ship.mapState);
        Assert.Equal(1001d, ship.damagePoint);
        Assert.Equal(0d, ship.pendingDamagePoint);
        Assert.Contains(ship.logs.OfType<ShipLogStringLog>(), l => l.description.Contains("structural damage"));
    }

    sealed class DamageDuringStep : SubState
    {
        public override void DoStep(ISubject subject, double deltaSeconds) => ((ShipLog)subject).AddDamagePoint(1);
    }
}
