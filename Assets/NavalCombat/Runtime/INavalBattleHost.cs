using NavalCombat.Application;

namespace NavalCombat.Unity;

public interface INavalBattleHost
{
    bool Resuming { get; }
    string SuspendLabel { get; }
    void Load(BattleSession session);
    void Checkpoint(BattleSession session);
    void Suspend(BattleSession session);
    void Finish(BattleSession session);
    void ReturnToHost();
}
