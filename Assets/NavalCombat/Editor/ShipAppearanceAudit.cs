using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NavalCombat.Application;
using NavalCombat.Avalonia.Services;
using NavalCombatCore;
using UnityEngine;

namespace NavalCombat.Unity.Editor
{
// Run against the files on disk without installing a scenario into the live game.
public static class ShipAppearanceAudit
{
    public static string[] Run(string scenarioFile, bool exportPlans = false)
    {
        const string data = "Assets/StreamingAssets/NavalCombat";
        var path = Path.Combine(data, scenarioFile);
        var envelope = YYZ.XmlUtils.FromXML<FullStateEnvelope>(File.ReadAllText(path));
        var state = envelope.navalGameState;
        var refs = envelope.streamingAssetReference;
        if (!state.shipClassesBuiltin && state.shipClasses.Count == 0)
            state.ShipClassesFromXML(File.ReadAllText(Path.Combine(data, refs.shipClassesPath)));
        if (!state.namedShipsBuiltin && state.namedShips.Count == 0)
            state.NamedShipsFromXML(File.ReadAllText(Path.Combine(data, refs.namedShipsPath)));

        var classes = state.shipClasses.ToDictionary(c => c.objectId);
        var names = state.namedShips.ToDictionary(n => n.objectId);
        var groups = state.shipLogs.GroupBy(log => classes[names[log.namedShipObjectId].shipClassObjectId])
            .OrderBy(group => group.Key.name.english, StringComparer.Ordinal).ToList();
        var output = Path.Combine("AgentPreview", "ShipAppearance", Path.GetFileNameWithoutExtension(path));
        if (exportPlans) Directory.CreateDirectory(output);

        var report = new List<string> { $"{scenarioFile} | {groups.Count} classes, {state.shipLogs.Count} ships" };
        foreach (var bucket in groups.GroupBy(g => g.Key.AppearanceStatus))
            report.Add($"{bucket.Key} | {bucket.Count()} classes, {bucket.Sum(g => g.Count())} ships");

        foreach (var group in groups)
        {
            var ship = group.Key;
            var layout = ShipGraphicLayoutBuilder.Build(ShipClassPlaceholderRenderAdapter.CreateRenderInput(ship));
            var issues = new List<string>(layout.Warnings);
            var g = ship.graphicParameters;
            var replaced = g?.replaceStructures == true;
            var structureCount = g?.structures.Count ?? 0;
            var guns = layout.Parts.Where(p => p.Kind == ShipGraphicPartKind.Gun).ToList();
            if (!string.IsNullOrEmpty(g?.mainBridgeId) && layout.MainBridgeId != g.mainBridgeId)
                issues.Add("Unresolved main bridge");
            if (guns.Count != ship.batteryRecords.Sum(b => b.mountLocationRecords.Count))
                issues.Add("Gun count differs from mount records");

            var model = NavalWorld.BuildShipModel(ship);
            try
            {
                if (model.vertexCount == 0 || model.vertices.Any(v => !float.IsFinite(v.x) || !float.IsFinite(v.y) || !float.IsFinite(v.z)))
                    issues.Add("Empty or non-finite ship mesh");
            }
            finally { UnityEngine.Object.DestroyImmediate(model); }

            if (exportPlans)
            {
                var plan = ShipDetailRenderer.RenderClassBitmapFresh(ship);
                try
                {
                    var file = string.Concat((ship.name.english + "-" + ship.objectId).Select(c => char.IsLetterOrDigit(c) || c == '-' ? c : '_'));
                    File.WriteAllBytes(Path.Combine(output, file + ".png"), plan.EncodeToPNG());
                }
                finally { UnityEngine.Object.DestroyImmediate(plan); }
            }

            var vessels = string.Join(", ", group.Select(log => names[log.namedShipObjectId].name.english));
            var batteries = ship.batteryRecords.Select(b =>
                $"{b.name.english} {b.mountLocationRecords.Count} mounts/{b.mountLocationRecords.Sum(m => m.barrels)} barrels");
            report.Add($"{ship.name.english} [{ship.objectId}] | reference year {ship.referenceYear} | {vessels} | {ship.AppearanceStatus}" +
                $" | replaceStructures={replaced}, {structureCount} structures, {guns.Count(p => p.AuthoredRestAngle)}/{guns.Count} gun overrides" +
                $" | {string.Join(", ", batteries)}");
            foreach (var issue in issues) report.Add($"  Check {ship.name.english} | {issue}");
        }
        if (exportPlans) report.Add($"Plans saved in {output}");
        return report.ToArray();
    }
}
}
