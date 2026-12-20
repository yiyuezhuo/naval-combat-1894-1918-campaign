namespace LandCombat.Core;

public sealed record AssaultOutcome(ActionResult Result, double AttackerValue = 0, double DefenderValue = 0,
    int AttackerLosses = 0, int DefenderLosses = 0);

public sealed partial class Battle
{
    private const double assaultValuePerPerson = 20;
    private const double attackerLossLow = 24, attackerLossHigh = 240;
    private const double defenderLossLow = 12, defenderLossHigh = 120;
    private readonly Dictionary<LandUnit, Hex> assaults = [];

    public Hex? AssaultTarget(LandUnit unit) => assaults.TryGetValue(unit, out var hex) ? hex : null;
    public bool IsAssaulting(LandUnit unit) => assaults.ContainsKey(unit);
    public IReadOnlyList<LandUnit> AssaultParticipants(Hex target) => assaults.Where(p => p.Value == target && p.Key.Side == ActiveSide &&
        p.Key.State == UnitState.OnMap && !p.Key.Routed && p.Key.Position.Steps(target) == 1).Select(p => p.Key).ToArray();
    public bool HasAssault(Hex target) => assaults.Any(p => p.Value == target && p.Key.Side == ActiveSide);

    public ActionResult CanJoinAssault(LandUnit unit, Hex target)
    {
        if (!IsActive(unit)) return ActionResult.Fail("Inactive");
        if (unit.Routed) return ActionResult.Fail("Routed");
        if (IsAssaulting(unit)) return ActionResult.Fail("AssaultCommitted");
        if (unit.Fired) return ActionResult.Fail("AlreadyFired");
        if (unit.Position.Steps(target) != 1 || !OnMapUnits.Any(u => u.Side != unit.Side && u.Position == target && IsVisible(unit.Side, u))) return ActionResult.Fail("InvalidTarget");
        if (!CanCrossForAssault(unit, unit.Position, target)) return ActionResult.Fail("Unreachable");
        return ActionResult.Ok();
    }
    public ActionResult JoinAssault(LandUnit unit, Hex target)
    {
        var allowed = CanJoinAssault(unit, target); if (!allowed.Success) return allowed;
        OpportunityFire(unit);
        if (unit.State != UnitState.OnMap || unit.Routed || Finished) return ActionResult.Fail("AssaultInterrupted");
        unit.ActedBeforeFiring = true;
        assaults.Add(unit, target);
        Events.Add(new("JoinedAssault", unit.Name, target.ToString(), Audience: 1 << unit.Side));
        return ActionResult.Ok();
    }
    public ActionResult CancelAssault(Hex target)
    {
        if (!HasAssault(target)) return ActionResult.Fail("NoAssault");
        foreach (var unit in assaults.Where(p => p.Value == target && p.Key.Side == ActiveSide).Select(p => p.Key).ToArray()) assaults.Remove(unit);
        Events.Add(new("CancelledAssault", Target: target.ToString(), Audience: 1 << ActiveSide));
        return ActionResult.Ok();
    }

    public double AssaultValue(LandUnit unit, bool attacking, Hex target)
    {
        if (unit.State != UnitState.OnMap) return 0;
        var value = unit.Strength * assaultValuePerPerson;
        value *= attacking ? (1 - unit.Suppression) * unit.Morale * (1 - unit.Fatigue) :
            (1 - .5 * unit.Suppression) * (.5 + .5 * unit.Morale) * (1 - .5 * unit.Fatigue);
        if (attacking)
        {
            var height = Map.Tiles[unit.Position].Elevation.CompareTo(Map.Tiles[target].Elevation);
            value *= height < 0 ? .5 : height > 0 ? 1.5 : 1;
        }
        return unit.Routed ? value * .1 : value;
    }
    public AssaultOutcome ResolveAssault(Hex target)
    {
        if (Finished) return new(ActionResult.Fail("Inactive"));
        if (!HasAssault(target)) return new(ActionResult.Fail("NoAssault"));
        var attackers = AssaultParticipants(target).Where(u => !u.Fired && CanCrossForAssault(u, u.Position, target)).ToArray();
        var defenders = OnMapUnits.Where(u => u.Position == target && u.Side != ActiveSide).ToArray();
        foreach (var unit in assaults.Where(p => p.Value == target).Select(p => p.Key).ToArray()) assaults.Remove(unit);
        if (attackers.Length == 0 || defenders.Length == 0) return new(ActionResult.Fail("NoAssault"));
        var soundSources = attackers.Select(u => new BattleSoundSource(u.Id, u.Position, VisibleAudience(u))).ToArray();
        var attackerContributions = attackers.Select(u => (Unit: u, Value: AssaultValue(u, true, target))).ToArray();
        var defenderContributions = defenders.Select(u => (Unit: u, Value: AssaultValue(u, false, target))).ToArray();
        var attackerValue = attackerContributions.Sum(c => c.Value);
        var defenderValue = defenderContributions.Sum(c => c.Value);
        var attackerLoss = defenderValue * (attackerLossLow + random.NextDouble() * (attackerLossHigh - attackerLossLow)) / 10000;
        var defenderLoss = attackerValue * (defenderLossLow + random.NextDouble() * (defenderLossHigh - defenderLossLow)) / 10000;
        // Both totals use pre-combat strengths. Density is deliberately absent.
        var commandDamage = attackers.Concat(defenders).ToDictionary(u => u, u => TacticalCommand(u).Damage);
        var attackerHits = PrepareAssaultLosses(attackers, attackerLoss);
        var defenderHits = PrepareAssaultLosses(defenders, defenderLoss);
        // Judge displacement from base effects first; outcome multipliers must not feed back into that decision.
        var baseline = attackerHits.Concat(defenderHits).ToDictionary(h => h.Unit,
            h => ResolveImpact(h.Unit, h.Loss, h.Casualties, 1, commandDamage[h.Unit]));
        var survivingDefenders = defenders.Where(u => baseline[u].Strength > 0).ToArray();
        var highestDefenderMorale = survivingDefenders.Select(u => baseline[u].Morale).DefaultIfEmpty(0).Max();
        var shouldRetreat = survivingDefenders.All(u => baseline[u].Suppression > .5) &&
            attackers.Any(u => baseline[u].Strength > 0 && baseline[u].Suppression < .5) &&
            attackers.Any(u => baseline[u].Strength > 0 && baseline[u].Morale > highestDefenderMorale);
        var defenderLost = survivingDefenders.Length == 0 || shouldRetreat;
        var attackerCasualties = ApplyAssaultLosses(attackerHits, defenderContributions, commandDamage, defenderLost ? .5 : 2);
        var defenderCasualties = ApplyAssaultLosses(defenderHits, attackerContributions, commandDamage, defenderLost ? 2 : .5);
        foreach (var unit in attackers) { unit.Fired = true; unit.Minutes = 0; }
        Events.Add(new("AssaultResolved", Target: target.ToString(), Value: attackerCasualties, Expected: defenderCasualties));

        RecordBoundary(new("Assault", To: target, Audience: soundSources.Aggregate(0, (mask, source) => mask | source.Audience), SoundSources: soundSources));
        var survivors = defenders.Where(u => u.State == UnitState.OnMap).ToArray();
        var finalHighestMorale = survivors.Select(u => u.Morale).DefaultIfEmpty(0).Max();
        var advancing = attackers.Where(u => u.State == UnitState.OnMap && !u.Routed && u.Suppression < .5 && u.Morale > finalHighestMorale).ToArray();
        if (shouldRetreat)
        {
            var origins = attackers.Select(u => u.Position).Distinct().ToArray();
            foreach (var defender in survivors)
            {
                var destinations = Enumerable.Range(0, 6).Select(target.Neighbor)
                    .Where(h => CanOccupyAfterAssault(defender, h) && !EnemyControl(defender, h))
                    .OrderByDescending(h => origins.Min(h.Steps)).ThenBy(h => h.Y).ThenBy(h => h.X).ToArray();
                if (destinations.Length == 0)
                {
                    defenderCasualties += defender.Strength;
                    CreditAssaultKills(defender, defender.Strength, attackerContributions);
                    ApplyImpact(defender, 0, defender.Strength);
                    Events.Add(new("AssaultSurrounded", defender.Name, target.ToString()));
                }
                else RelocateAfterAssault(defender, destinations[0], "AssaultRetreat");
            }
            foreach (var unit in advancing)
                if (unit.State == UnitState.OnMap && CanOccupyAfterAssault(unit, target)) RelocateAfterAssault(unit, target, "AssaultAdvance");
        }
        RefreshObservation(); CheckAnnihilation();
        return new(ActionResult.Ok(), attackerValue, defenderValue, attackerCasualties, defenderCasualties);
    }
    private sealed record AssaultHit(LandUnit Unit, double Loss, int Casualties);
    private AssaultHit[] PrepareAssaultLosses(LandUnit[] units, double loss)
    {
        var totalStrength = units.Sum(u => u.Strength);
        var casualties = (int)Math.Min(totalStrength, Math.Floor(loss) + (random.NextDouble() < loss % 1 ? 1 : 0));
        var shares = units.Select(u => (Unit: u, Strength: u.Strength, Share: (double)casualties * u.Strength / totalStrength)).ToArray();
        var counts = shares.Select(s => (int)Math.Floor(s.Share)).ToArray();
        var remainder = casualties - counts.Sum();
        foreach (var i in Enumerable.Range(0, shares.Length).OrderByDescending(i => shares[i].Share - counts[i]).ThenBy(i => shares[i].Unit.Id, StringComparer.Ordinal).Take(remainder)) counts[i]++;
        return shares.Select((share, i) => new AssaultHit(share.Unit, loss * share.Strength / totalStrength, counts[i])).ToArray();
    }
    private int ApplyAssaultLosses(AssaultHit[] hits, (LandUnit Unit, double Value)[] sources,
        IReadOnlyDictionary<LandUnit, double> commandDamage, double conditionScale)
    {
        foreach (var hit in hits)
        {
            CreditAssaultKills(hit.Unit, hit.Casualties, sources);
            ApplyImpact(hit.Unit, hit.Loss, hit.Casualties, conditionScale, commandDamage[hit.Unit]);
            Events.Add(new("AssaultHit", hit.Unit.Name, Value: hit.Casualties, Audience: 1 << hit.Unit.Side));
        }
        return hits.Sum(h => h.Casualties);
    }
    private static void CreditAssaultKills(LandUnit target, int casualties, (LandUnit Unit, double Value)[] sources)
    {
        if (casualties == 0) return;
        var total = sources.Sum(s => s.Value);
        var shares = sources.Select(s => casualties * (total > 0 ? s.Value / total : 1d / sources.Length)).ToArray();
        var counts = shares.Select(s => (int)Math.Floor(s)).ToArray();
        foreach (var i in Enumerable.Range(0, sources.Length).OrderByDescending(i => shares[i] - counts[i]).ThenBy(i => sources[i].Unit.Id, StringComparer.Ordinal).Take(casualties - counts.Sum())) counts[i]++;
        for (var i = 0; i < sources.Length; i++) sources[i].Unit.RecordKills(target.Id, counts[i]);
    }
    private bool CanCrossForAssault(LandUnit unit, Hex from, Hex to)
    {
        if (from.Steps(to) != 1 || !Map.Tiles.TryGetValue(from, out var origin) || !Map.Tiles.TryGetValue(to, out var tile)) return false;
        var edge = Map.Feature(from, to);
        return (origin.Terrain != Terrain.Water && tile.Terrain != Terrain.Water && edge.River != River.Creek) ||
            unit.Formation == Formation.Travel && edge.Road != Road.None;
    }
    private bool CanOccupyAfterAssault(LandUnit unit, Hex to)
    {
        if (!CanCrossForAssault(unit, unit.Position, to)) return false;
        var occupants = OnMapUnits.Where(u => u != unit && u.Position == to).ToArray();
        return occupants.All(u => u.Side == unit.Side) && occupants.Sum(u => u.Strength) + unit.Strength <= 1000 && occupants.Sum(u => u.Guns) + unit.Guns <= 12 + 1e-9;
    }
    private void RelocateAfterAssault(LandUnit unit, Hex to, string code)
    {
        var from = unit.Position; unit.Facing = Enumerable.Range(0, 6).Single(d => from.Neighbor(d) == to);
        unit.Position = to; unit.Moved = true; unit.ActedBeforeFiring = true; unit.Minutes = 0;
        Capture(unit); RefreshObservation(); UnitMoved?.Invoke(new(unit, from, to, unit.Facing));
        Events.Add(new(code, unit.Name, to.ToString()));
        RecordBoundary(new("Move", unit.Id, from, to, unit.Facing, Audience: VisibleAudience(unit)));
        OpportunityFire(unit);
    }
}
