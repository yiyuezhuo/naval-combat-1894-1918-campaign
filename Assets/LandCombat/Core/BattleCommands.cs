namespace LandCombat.Core;

public enum BattleCommandKind { Move, Turn, Formation, Fire, JoinAssault, CancelAssault, ResolveAssault, EndPhase, Fog, EndPlayerAction }
public sealed record BattleCommand(int Side, BattleCommandKind Kind, string? UnitId = null,
    Hex? Target = null, string? TargetId = null, int Steps = 0, bool Enabled = false, FireRate Rate = FireRate.Normal);
public sealed record CommandOutcome(ActionResult Result, FireOutcome? Fire = null, AssaultOutcome? Assault = null);

// These are resolved presentation cues, not instructions to roll combat again.
public sealed record BattleSoundSource(string UnitId, Hex Position, int Audience);
public sealed record BattleCue(string Kind, string? UnitId = null, Hex? From = null, Hex? To = null,
    int Facing = 0, int Casualties = 0, int Audience = 3, BattleCommand? Command = null, BattleSoundSource[]? SoundSources = null,
    string? TargetId = null, int TargetAudience = 0);

public sealed partial class Battle
{
    internal event Action<BattleCue>? ReplayBoundary;
    private void RecordBoundary(BattleCue cue) => ReplayBoundary?.Invoke(cue);
    private int VisibleAudience(LandUnit unit) => (IsVisible(0, unit) ? 1 : 0) | (IsVisible(1, unit) ? 2 : 0);

    /// <summary>Common authoritative command entry for humans and AI. Call only on the simulation owner.</summary>
    public CommandOutcome Execute(BattleCommand command)
    {
        if (displayOnly) throw new InvalidOperationException("A display cannot execute battle commands.");
        if (command.Side != ActiveSide || command.Side is < 0 or > 1) return new(ActionResult.Fail("Inactive"));
        var unit = Units.FirstOrDefault(u => u.Id == command.UnitId);
        if ((command.Kind is BattleCommandKind.Move or BattleCommandKind.Turn or BattleCommandKind.Formation
            or BattleCommandKind.Fire or BattleCommandKind.JoinAssault) && (unit is null || unit.Side != command.Side))
            return new(ActionResult.Fail("Inactive"));
        CommandOutcome outcome;
        switch (command.Kind)
        {
            case BattleCommandKind.Move when command.Target is { } target: outcome = new(Move(unit!, target)); break;
            case BattleCommandKind.Turn: outcome = new(Turn(unit!, command.Steps)); break;
            case BattleCommandKind.Formation: outcome = new(ChangeFormation(unit!)); break;
            case BattleCommandKind.Fire when Units.FirstOrDefault(u => u.Id == command.TargetId) is { } victim:
                var fire = Fire(unit!, victim, command.Rate); outcome = new(fire.Result, Fire: fire); break;
            case BattleCommandKind.JoinAssault when command.Target is { } target: outcome = new(JoinAssault(unit!, target)); break;
            case BattleCommandKind.CancelAssault when command.Target is { } target: outcome = new(CancelAssault(target)); break;
            case BattleCommandKind.ResolveAssault when command.Target is { } target:
                var assault = ResolveAssault(target); outcome = new(assault.Result, Assault: assault); break;
            case BattleCommandKind.EndPlayerAction:
                if (Finished || FriendlyAiActive) return new(ActionResult.Fail("Inactive"));
                if (Units.Any(u => u.Side == ActiveSide && IsAssaulting(u))) return new(ActionResult.Fail("PendingAssaults"));
                FriendlyAiActive = true; outcome = new(ActionResult.Ok()); break;
            case BattleCommandKind.EndPhase: outcome = new(EndPhase()); break;
            case BattleCommandKind.Fog: SetFogOfWar(command.Enabled); outcome = new(ActionResult.Ok()); break;
            default: outcome = new(ActionResult.Fail("InvalidTarget")); break;
        }
        // Includes partially successful actions, e.g. an interrupted multi-hex move.
        RecordBoundary(new("CommandCompleted", command.UnitId, To: command.Target, Command: command));
        return outcome;
    }
}
