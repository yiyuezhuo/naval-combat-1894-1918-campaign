// Run from the project root with the Unity Editor in Edit Mode. See README.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.SceneManagement;
using UnityEngine;
using NavalCombat.Unity;

public static class VerifyContent
{
    static void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidDataException(description);
    }

    static async Task CheckCouncil(ContentFiles files)
    {
        // Exercise the live internal loader without starting a campaign or exposing
        // campaign presentation types to other player assemblies.
        var type = typeof(Campaign3.NationalCampaign).Assembly.GetType("Campaign3.CouncilScene", true);
        var xml = XElement.Parse(files.Text("Campaign3/Council/Scene.xml"));
        var sign = xml.Element("speaker");
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var stage = new GameObject("Check council content");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(stage, preview);
            for (int count = 1; count <= 5; count++)
            {
                Mesh[] models;
                Texture[] images;
                var load = (Task)type.GetMethod("LoadAsync").Invoke(null,
                    new object[] { files, stage.transform, count, CancellationToken.None });
                await load;
                using (var room = (IDisposable)load.GetType().GetProperty("Result").GetValue(load))
                {
                    var renderers = stage.GetComponentsInChildren<Renderer>();
                    Check(stage.GetComponentsInChildren<Camera>().Length == 1 &&
                        renderers.All(r => r.gameObject.layer == 28 &&
                            r.sharedMaterials.All(m => m && m.shader.isSupported)),
                        $"Missing camera or material in council layout {count}.");
                    var filters = stage.GetComponentsInChildren<MeshFilter>();
                    Check(filters.All(f => f.sharedMesh && f.sharedMesh.vertexCount > 0),
                        $"Empty mesh in layout {count}.");
                    models = filters.Select(f => f.sharedMesh).Where(m => !EditorUtility.IsPersistent(m)).Distinct().ToArray();
                    Check(models.All(m => !m.isReadable), $"Readable council model in layout {count}.");
                    var expected = xml.Descendants("model").Where(m => m.AncestorsAndSelf().All(node =>
                        node.Attribute("delegates") is not XAttribute mask || mask.Value.Split(' ').Contains(count.ToString())))
                        .Select(node => (string)node.Attribute("name") ?? "model").ToArray();
                    var instances = stage.GetComponentsInChildren<Transform>()
                        .Where(t => t.name == "GLB" && t.GetComponentInChildren<Renderer>()).ToArray();
                    Check(expected.OrderBy(s => s).SequenceEqual(instances.Select(t => t.parent.name).OrderBy(s => s)),
                        $"Missing GLB instance for {count} delegates.");
                    images = renderers.SelectMany(r => r.sharedMaterials).Distinct()
                        .SelectMany(m => m.GetTexturePropertyNames().Select(n => m.GetTexture(n)))
                        .Concat(stage.GetComponentsInChildren<Light>().Select(l => l.cookie)).Where(t => t).Distinct().ToArray();
                    Check(images.All(t => !t.isReadable), $"Readable texture in layout {count}.");
                    var marker = sign == null ? null : stage.GetComponentsInChildren<Transform>()
                        .Single(t => t.name == ((string)sign.Attribute("name") ?? "Speaker"));
                    var layout = xml.Elements("layout").Single(l => (int)l.Attribute("count") == count);
                    var seats = layout.Elements("seat").ToArray();
                    var camera = stage.GetComponentInChildren<Camera>();
                    camera.aspect = 1280f / 560;
                    var wide = camera.orthographicSize;
                    var poses = (List<Pose>)type.GetField("Seats").GetValue(room);
                    var chair = (Pose)type.GetProperty("Chair").GetValue(room);
                    Vector3 Head(Pose p) => camera.WorldToViewportPoint(stage.transform.TransformPoint(p.position + Vector3.up * 1.7f));
                    Check(poses.All(p => Head(p).x is > .05f and < .95f && Head(p).y is > 0 and < 1),
                        $"Officer outside the opening shot in layout {count}.");
                    for (int i = 0; i < count; i++)
                    {
                        type.GetMethod("Highlight").Invoke(room, new object[] { i });
                        type.GetMethod("FrameSpeaker").Invoke(room, new object[] { i, 1.7f });
                        type.GetMethod("MoveCamera").Invoke(room, new object[] { 1f });
                        if ((layout.Element("speakerCamera") ?? xml.Element("speakerCamera")) != null)
                        {
                            var head = Head(poses[i]);
                            Check(camera.orthographicSize < wide && head.x is > .3f and < .7f && head.y is > .45f and < .8f
                                && Mathf.Abs(head.x - Head(chair).x) > .17f,
                                $"Speaker obscured or off center at seat {i} in layout {count}.");
                        }
                        else Check(camera.orthographicSize == wide, "Fixed council camera changed size.");
                        if (marker && seats[i].Attribute("marker") is XAttribute xyz)
                        {
                            var v = xyz.Value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries)
                                .Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                            Check(marker.localPosition == new Vector3(v[0], v[1], v[2]), $"Wrong marker for seat {i} in layout {count}.");
                        }
                    }
                }
                Check(stage.transform.childCount == 0 && models.All(m => !m) && images.All(t => !t),
                    "A closed council retained scenery, meshes or textures.");
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
    }

    public static async Task<string> Main()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
        var files = new ContentFiles(Application.streamingAssetsPath, null);
        await CheckCouncil(files);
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
        return $"OK. {catalog.Count} naval catalog entries and five council layouts.";
    }
}
