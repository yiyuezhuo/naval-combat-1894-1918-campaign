using NavalCombat.Avalonia.Resources;
using NavalCombatCore;
using UnityEngine.UIElements;

namespace NavalCombat.Unity;

public sealed partial class NavalGame
{
    void OpenAttackDetails(ShipLog target)
    {
        if (!Session.CanDisplay(target) || !target.IsOnMap()) return;

        var title = $"{L("AttackDetails")} · {NavalDisplayNames.Ship(target)}";
        var body = new ScrollView { name = "attackDetails" };
        body.AddToClassList("grow");
        var targetSide = Session.GetSideId(target);
        // Use a single fire check across the fleet so concentration modifiers match combat.
        using var fire = GunneryFireContext.Begin();
        foreach (var ship in Session.GameState.shipLogsOnMap)
        {
            if (Session.IsObserverMode ? Session.GetSideId(ship) == targetSide : !Session.IsPlayerSideMember(ship))
                continue;

            var attacks = new VisualElement();
            AddGunAttacks(attacks, ship, target, fire);
            var tubes = ship.torpedoSectorStatus.mountStatus
                .Where(m => m.IsOperational() && m.GetFiringTarget() == target).Sum(m => m.barrels);
            if (tubes > 0)
                attacks.Add(Text($"{L("TorpedoBattery")} · {L("Tubes")} ×{tubes}"));

            if (attacks.childCount == 0)
            {
                if (ship.shipLevelFiringTargetObjectId != target.objectId) continue;
                attacks.Add(Text(L("AttackDetailsPending")));
            }
            var yards = fire.GetOrCalcualteShipLogPairSupplementary(ship, target).stats.distanceYards;
            body.Add(Text($"{NavalDisplayNames.Ship(ship)} · {U("Core.{0} yards", yards.ToString("N0"))}", "section-title"));
            body.Add(attacks);
        }

        if (body.childCount == 0)
        {
            PushDialog(title, Text(L("AttackDetailsEmpty")));
            return;
        }
        var groups = body.Query<Foldout>().ToList();
        if (groups.Count == 1) groups[0].value = true;
        PushDialog(title, body, size: "medium");
    }

    static void AddGunAttacks(VisualElement parent, ShipLog ship, ShipLog target, GunneryFireContext fire)
    {
        foreach (var (battery, index) in ship.batteryStatus.Select((battery, index) => (battery, index)))
        {
            var groups = battery.mountStatus.Where(m => m.GetFiringTarget() == target)
                .Select(m => (mount: m, result: m.GetCurrentHitProbabilityBreakdown(fire)))
                .GroupBy(x => (x.mount.ammunitionType, x.result.GetBreakdownSignature()));
            foreach (var group in groups)
            {
                var result = group.First().result;
                var mounts = group.Select(x => x.mount.GetMountRecordInfo()).Where(m => m != null).ToList();
                var positions = string.Join(", ", mounts.Select(m => $"#{m.recordIndex + 1}"));
                var name = NavalDisplayNames.Global(battery.GetBatteryRecord()?.name);
                var label = $"B{index + 1} · {name} · {positions} · {GetAmmunitionAcronym(group.Key.ammunitionType)}";
                AddFireControlRow(parent, label, result.canFire, result.finalFireControlScore, result.finalHitProbability,
                    MountStatusRecord.BuildHitProbabilityBreakdownLines(result, mounts.Select(m => m.Summary())));
            }
        }

        foreach (var (battery, index) in ship.rapidFiringStatus.Select((battery, index) => (battery, index)))
        {
            foreach (var assignment in battery.targettingRecords.Where(a => a is { allocated: > 0 } && a.GetTarget() == target))
            {
                var result = battery.GetCurrentHitProbabilityBreakdown(assignment, fire);
                var name = NavalDisplayNames.Global(battery.GetRapidFireBatteryRecord()?.name);
                var label = $"RF{index + 1} · {name} · {U("Ui.Barrels")} ×{assignment.allocated}";
                AddFireControlRow(parent, label, result.canResolveProbability, result.finalFireControlScore, result.finalHitProbability,
                    RapidFiringStatus.BuildHitProbabilityBreakdownLines(result));
            }
        }
    }

    static void AddFireControlRow(VisualElement parent, string label, bool resolved, double score, double probability, List<string> lines)
    {
        var row = new Foldout { text = label, value = false };
        row.AddToClassList("dossier-record");
        var summary = resolved
            ? $"{L("FireControl")} {score:0.##}  ·  {U("Ui.Hit Probability")} {probability * 100:0.##}%"
            : L("NoFireControlSolution");
        row.Q<Toggle>().Add(Text(summary, "attack-score"));
        row.Add(Text(string.Join("\n", lines)));
        parent.Add(row);
    }
}
