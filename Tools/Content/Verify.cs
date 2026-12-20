// Run from the project root with the Unity Editor in Edit Mode. See README.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEngine;
using NavalCombat.Unity;

public static class VerifyContent
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidDataException(description);
    }

    public static string Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var files = new ContentFiles(Application.streamingAssetsPath, null);
        var example = new ContentFiles(Application.streamingAssetsPath, Path.GetFullPath("Tools/Content"));
        var tracks = "Music/playlist.json";
        Check(Path.GetFullPath(example.Resolve(tracks)) == Path.GetFullPath("Tools/Content/ExampleMod/" + tracks),
            "The example playlist did not take precedence.");
        Check(example.Resolve("Music/ravel-bolero.mp3") == files.Resolve("Music/ravel-bolero.mp3"),
            "A pack should inherit the built-in music.");
        foreach (var name in new[] { "../x", "/x", "C:/x", @"a\..\b", "a//x", "a/./x" })
        {
            try { example.Resolve(name); }
            catch (InvalidDataException) { continue; }
            throw new InvalidDataException("Accepted unsafe path " + name);
        }

        var en = new Dictionary<string, string>();
        example.Merge("Localization/NavalCombatStrings.xml", xml =>
        {
            foreach (var row in XDocument.Parse(xml).Root.Elements("data"))
                en[(string)row.Attribute("name")] = row.Element("value")?.Value;
        });
        Check(en["Ui.Creator.RandomAppearance"].Contains("example pack") && en.ContainsKey("Ui.Creator.Mods"),
            "Localization should preserve untouched keys and merge overrides.");

        foreach (var suffix in new[] { "", ".zh-CN", ".zh-TW", ".ja-JP" })
        {
            var language = XDocument.Parse(files.Text("Localization/NavalCombatStrings" + suffix + ".xml"));
            Check(language.Root.Elements("data").Any(), "Empty language " + suffix);
        }
        var catalog = NavalScenarioCatalog.Load();
        foreach (var entry in catalog)
            Check(File.Exists(files.Resolve("NavalCombat/" + entry.FileName)), entry.FileName);

        foreach (var name in new[] { "SeaLanes.bytes", "PortRegions.bytes", "CoastalDetail.bytes",
            "PortRegionOwners.bytes", "Ports.csv", "PortNeighbors.csv", "HistoricalGeography.xml" })
            Check(files.Bytes("Geography/" + name).Length > 0, "Missing " + name);

        Texture2D chart = null, flags = null;
        try
        {
            chart = files.Chart;
            flags = files.Texture("Flags/HistoricalFlags.png");
            Check(chart.width == 8192 && chart.height == 4096 && chart.mipmapCount == 14 && chart == files.Chart,
                "Expected one shared mipmapped campaign chart.");
            var cells = File.ReadAllLines(files.Resolve("Flags/HistoricalFlagIndex.txt")).Where(s => s.Length > 0).ToArray();
            var geography = XDocument.Parse(files.Text("Geography/HistoricalGeography.xml"));
            foreach (var flag in geography.Descendants().Attributes("flag"))
                Check(cells.Contains(flag.Value), "Missing historical flag " + flag.Value);
            Check(flags.width == 1024 && flags.height >= (cells.Length + 7) / 8 * 64 &&
                cells.Distinct().Count() == cells.Length, "Flag index does not match the atlas.");
        }
        finally
        {
            if (chart) UnityEngine.Object.DestroyImmediate(chart);
            if (flags) UnityEngine.Object.DestroyImmediate(flags);
        }

        var paths = AssetDatabase.GetAllAssetPaths();
        var roots = paths.Where(p => p.StartsWith("Assets/") && p.Contains("/Resources/") &&
            !p.Contains("/Editor/") && !AssetDatabase.IsValidFolder(p))
            .Concat(EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path)).ToArray();
        var dependencies = AssetDatabase.GetDependencies(roots, true).ToHashSet();
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        foreach (var p in paths.Where(p => p.StartsWith("Assets/StreamingAssets/")))
            Check(!dependencies.Contains(p) && settings.FindAssetEntry(AssetDatabase.AssetPathToGUID(p)) == null,
                "Streaming file also referenced by Unity content: " + p);
        return $"OK. {catalog.Count} naval catalog entries.";
    }
}
