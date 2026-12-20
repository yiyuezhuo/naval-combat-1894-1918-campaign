namespace LandCombat.Core;

public enum CommandAbility { BarelyCompetent, Average, AboveAverage, Outstanding, Gifted }
public enum CommandStatus { NoHQ, RootHQ, InCommand, OutOfCommand, HQOffMap, HQDestroyed }
public sealed record CommandLink(LandUnit Headquarters, CommandStatus Status, double Contribution);
public sealed record TacticalModifiers(double Damage, double Recovery);

public sealed partial class Battle
{
    public const double CommandEnemyDistance = 3000;
    private readonly Dictionary<LandUnit, (double Normal, double Disconnected)> commandRolls = [];
    private readonly Random commandRandom;
    public CommandAbility OperationalAbility(LandUnit hq) => hq.Leader?.Operational ?? CommandAbility.Average;
    public CommandAbility TacticalAbility(LandUnit hq) => hq.Leader?.Tactical ?? CommandAbility.Average;
    public double CommandRadius(LandUnit hq) => CommandRadius(Organizations.FirstOrDefault(o => o.Id == hq.ParentId)?.Size);
    public static double CommandRadius(UnitSize? size) => size switch
    {
        UnitSize.Platoon => 150, UnitSize.Company => 150, UnitSize.Battalion => 450, UnitSize.Regiment => 1200,
        UnitSize.Brigade => 2250, UnitSize.Division => 2850, UnitSize.Corps => 5000, _ => 0
    };
    public LandUnit? DirectHeadquarters(LandUnit unit)
    {
        var orgId = unit.Template.Type == UnitType.HeadQuarter ? Organizations.FirstOrDefault(o => o.Id == unit.ParentId)?.ParentId : unit.ParentId;
        var visited = new HashSet<string>();
        while (!string.IsNullOrEmpty(orgId) && visited.Add(orgId))
        {
            var hq = Units.Where(u => u.Side == unit.Side && u.ParentId == orgId && u.Template.Type == UnitType.HeadQuarter).OrderBy(u => u.SortOrder).FirstOrDefault();
            if (hq is not null) return hq;
            orgId = Organizations.FirstOrDefault(o => o.Id == orgId)?.ParentId;
        }
        return null;
    }
    private CommandStatus LinkStatus(LandUnit lower, LandUnit upper, Hex? position = null)
    {
        if (upper.State == UnitState.Destroyed) return CommandStatus.HQDestroyed;
        if (upper.State == UnitState.OffMap) return CommandStatus.HQOffMap;
        if (lower.State != UnitState.OnMap || (position ?? lower.Position).Distance(upper.Position) > CommandRadius(upper) + 1e-8) return CommandStatus.OutOfCommand;
        return CommandStatus.InCommand;
    }
    public CommandStatus CommandState(LandUnit unit) => DirectHeadquarters(unit) is { } hq ? LinkStatus(unit, hq) :
        unit.Template.Type == UnitType.HeadQuarter ? CommandStatus.RootHQ : CommandStatus.NoHQ;
    // Roll both alternatives once per full round; queries only select cached values.
    private void RollCommand()
    {
        commandRolls.Clear();
        foreach (var hq in Units.Where(u => u.Template.Type == UnitType.HeadQuarter))
        {
            var low = OperationalAbility(hq) switch { CommandAbility.BarelyCompetent => -.03, CommandAbility.Average => -.04,
                CommandAbility.AboveAverage => -.05, CommandAbility.Outstanding => -.06, _ => -.07 };
            commandRolls[hq] = (low + commandRandom.NextDouble() * .08, -.01 + commandRandom.NextDouble() * .08);
        }
    }
    public IReadOnlyList<CommandLink> CommandChain(LandUnit unit, Hex? position = null)
    {
        var result = new List<CommandLink>(); var visited = new HashSet<LandUnit> { unit }; var lower = unit;
        while (DirectHeadquarters(lower) is { } upper && visited.Add(upper))
        {
            var status = LinkStatus(lower, upper, ReferenceEquals(lower, unit) ? position : null);
            var roll = commandRolls.GetValueOrDefault(upper);
            result.Add(new(upper, status, status == CommandStatus.InCommand ? roll.Normal : roll.Disconnected));
            // A broken lower link replaces this parent's roll, not the rest of the chain.
            lower = upper;
        }
        return result;
    }
    public double CommandFriction(LandUnit unit, Hex? position = null) => Math.Clamp(CommandChain(unit, position).Sum(c => c.Contribution), 0, .25);
    private bool NearObservedEnemy(LandUnit unit, Hex at) => OnMapUnits.Any(enemy => enemy.Side != unit.Side && IsVisible(unit.Side, enemy) && at.Distance(enemy.Position) <= CommandEnemyDistance + 1e-8);
    public double OperationalPenalty(LandUnit unit, Hex? position = null)
    {
        var at = position ?? unit.Position;
        return unit.Side == ActiveSide && NearObservedEnemy(unit, at) ? CommandFriction(unit, at) : 0;
    }
    private double MovementCommandMultiplier(LandUnit unit, Hex from, Hex to) => unit.Side == ActiveSide && (NearObservedEnemy(unit, from) || NearObservedEnemy(unit, to)) ?
        1 + CommandFriction(unit, to) : 1;
    public TacticalModifiers TacticalCommand(LandUnit unit)
    {
        if (unit.Template.Type == UnitType.HeadQuarter || DirectHeadquarters(unit) is not { } hq) return new(1, 1);
        if (LinkStatus(unit, hq) != CommandStatus.InCommand) return new(1.25, .75);
        return TacticalAbility(hq) switch
        {
            CommandAbility.BarelyCompetent => new(1.1, .9), CommandAbility.AboveAverage => new(.95, 1.05),
            CommandAbility.Outstanding => new(.9, 1.1), CommandAbility.Gifted => new(.85, 1.15), _ => new(1, 1)
        };
    }
}
