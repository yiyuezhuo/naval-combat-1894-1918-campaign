namespace LandCombat.Core;

public enum VictoryLevel { DecisiveDefeat, MajorDefeat, Defeat, MinorDefeat, MarginalDefeat, Draw, MarginalVictory, MinorVictory, Victory, MajorVictory, DecisiveVictory }
public sealed record SideScore(int Side, int InitialStrength, int Losses, int ObjectivePoints, int VictoryPoints, VictoryLevel Level);
public sealed record VictoryResult(SideScore A, SideScore B, double Ratio, double Achievement);

public static class Victory
{
    public static VictoryResult Calculate(int initialA, int initialB, int lossA, int lossB, int objectivesA, int objectivesB, int objectiveTotal)
    {
        var vpA = lossB + objectivesA; var vpB = lossA + objectivesB;
        var epsilon = Math.Max(1, .01 * (initialA + initialB) / 2);
        var winnerA = vpA >= vpB;
        var ratio = (Math.Max(vpA, vpB) + epsilon) / (Math.Min(vpA, vpB) + epsilon);
        var achievement = (double)Math.Max(vpA, vpB) / Math.Max(1, (winnerA ? initialB : initialA) + objectiveTotal);
        var level = vpA == vpB ? VictoryLevel.Draw :
            ratio > 5 && achievement > .5 ? VictoryLevel.DecisiveVictory :
            ratio > 2 && achievement > .25 ? VictoryLevel.MajorVictory :
            ratio > 1.5 ? VictoryLevel.Victory : ratio > 1.3 ? VictoryLevel.MinorVictory :
            ratio > 1.1 ? VictoryLevel.MarginalVictory : VictoryLevel.Draw;
        if (initialA > 0 && initialB > 0 && (lossA >= initialA || lossB >= initialB))
        {
            winnerA = lossB >= initialB;
            level = lossA >= initialA && lossB >= initialB ? VictoryLevel.Draw : VictoryLevel.DecisiveVictory;
        }
        var opposite = (VictoryLevel)(10 - (int)level);
        return new(new(0, initialA, lossA, objectivesA, vpA, winnerA ? level : opposite),
            new(1, initialB, lossB, objectivesB, vpB, winnerA ? opposite : level), ratio, achievement);
    }
}
