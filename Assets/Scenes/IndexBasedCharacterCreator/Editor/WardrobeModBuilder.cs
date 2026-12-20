using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Build.DataBuilders;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.Initialization;
using UnityEngine.SceneManagement;

namespace IndexedCharacters.Editor
{
    [InitializeOnLoad]
    internal sealed class WardrobeModBuilder : IProcessSceneWithReport
    {
        const string Menu = WardrobeReleasePlan.Menu;
        const string Development = Menu + "Play Mode/Development (project first)";
        const string Commercial = Menu + "Play Mode/Simulate commercial with mods";
        static string PlayPreference => "WardrobeMods.Simulate." + Application.dataPath;

        static WardrobeModBuilder() => EditorApplication.playModeStateChanged += PlayChanged;
        static void PlayChanged(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.ExitingEditMode)
            {
                string excluded = EditorPrefs.GetBool(PlayPreference)
                    ? string.Join(";", WardrobeReleasePlan.Create(WardrobeReleaseMode.Commercial).guids) : "";
                SessionState.SetString(WardrobeMods.SimulationKey, excluded);
            }
            if (change == PlayModeStateChange.ExitingPlayMode) WardrobeMods.EndSession();
        }

        [MenuItem(Development, false, 13)] static void UseProject() => EditorPrefs.SetBool(PlayPreference, false);
        [MenuItem(Commercial, false, 14)] static void SimulateCommercial() => EditorPrefs.SetBool(PlayPreference, true);
        [MenuItem(Development, true)] static bool ProjectCheck() => Check(Development, false);
        [MenuItem(Commercial, true)] static bool CommercialCheck() => Check(Commercial, true);
        static bool Check(string menu, bool value)
        {
            UnityEditor.Menu.SetChecked(menu, EditorPrefs.GetBool(PlayPreference) == value);
            return !EditorApplication.isPlayingOrWillChangePlaymode;
        }

        public int callbackOrder => 1;
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null) return;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var creator in root.GetComponentsInChildren<IndexCharacterCreator>(true))
                {
                    creator.BakeAppearanceTags();
                    BakePresetReferences(creator);
                }
        }

        internal static void BakePresetReferences(IndexCharacterCreator creator)
        {
            using var data = new SerializedObject(creator);
            var presets = data.FindProperty("presets");
            var ids = data.FindProperty("presetGuids");
            var icons = data.FindProperty("presetIcons");
            ids.arraySize = icons.arraySize = presets.arraySize;
            for (int i = 0; i < ids.arraySize; i++)
            {
                var preset = presets.GetArrayElementAtIndex(i).objectReferenceValue as UMAPreset;
                icons.GetArrayElementAtIndex(i).objectReferenceValue = preset ? preset.Icon : null;
                ids.GetArrayElementAtIndex(i).stringValue = preset ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(preset)) : "";
            }
            presets.arraySize = 0;
            data.ApplyModifiedPropertiesWithoutUndo();
        }

        [MenuItem(Menu + "Build non-commercial runtime mod (.zip)", false, 120)]
        static void ExportNonCommercial() =>
            Export("non-commercial-wardrobe", WardrobeReleaseMode.Commercial, WardrobeReleaseMode.OpenSource);

        [MenuItem(Menu + "Build commercial & non-historical mod (.zip)", false, 121)]
        static void ExportNonHistorical() =>
            Export("commercial-non-historical-wardrobe", WardrobeReleaseMode.CommercialHistorical, WardrobeReleaseMode.Commercial);

        static void Export(string packId, WardrobeReleaseMode baseGame, WardrobeReleaseMode withMod)
        {
            if (!WardrobeMods.Supported) throw new BuildFailedException("Select a desktop build target to build a wardrobe mod.");
            var paths = ModPaths(baseGame, withMod);
            if (paths.Count == 0) { Debug.Log($"No assets to export for {packId}."); return; }
            string file = EditorUtility.SaveFilePanel("Export runtime wardrobe mod", "", packId, "zip");
            if (!string.IsNullOrEmpty(file)) Build(paths, file);
        }

        internal static HashSet<string> ModPaths(WardrobeReleaseMode baseGame, WardrobeReleaseMode withMod)
        {
            // Restore exactly the content missing from the base release, including dependent presets.
            var paths = WardrobeReleasePlan.Create(baseGame).paths;
            var excluded = WardrobeReleasePlan.Create(withMod).paths;
            paths.ExceptWith(excluded);
            // Addressables also bundles direct dependencies that aren't catalog entries.
            if (paths.Count != 0 && excluded.Count != 0)
            {
                string leak = AssetDatabase.GetDependencies(paths.ToArray(), true).FirstOrDefault(excluded.Contains);
                if (leak != null) throw new BuildFailedException($"Wardrobe mod depends on excluded asset '{leak}'.");
            }
            return paths;
        }

        internal static void Build(HashSet<string> paths, string output)
        {
            string packId = Path.GetFileNameWithoutExtension(output);
            if (!System.Text.RegularExpressions.Regex.IsMatch(packId, "^[a-z0-9][a-z0-9_-]{0,63}$"))
                throw new BuildFailedException("Use a ZIP name with 1–64 lowercase letters, digits, hyphens or underscores. It is the mod folder ID.");
            string token = Guid.NewGuid().ToString("N");
            string work = "Library/WardrobeModBuild/" + token;
            string payload = Path.Combine(work, "zip", packId);
            string bundles = Path.Combine(payload, "bundles");
            Directory.CreateDirectory(bundles);
            string previousLibrary = Addressables.LibraryPath;
            string tempZip = output + "." + token + ".tmp";
            AddressableAssetSettings settings = null;
            AddressableAssetGroup group = null;
            BuildScriptPackedMode builder = null;
            try
            {
                // Isolate the content build from the base game's groups, catalogs and platform build data.
                Addressables.LibraryPath = Path.Combine(work, "Addressables").Replace('\\', '/') + "/";
                AddressablesRuntimeProperties.ClearCachedPropertyValues();
                settings = AddressableAssetSettings.Create("", "WardrobeModSettings", false, false);
                // SBP unloads unused Unity objects between tasks. Losing this transient settings graph
                // makes Addressables fall back to the project's default group during catalog generation.
                settings.hideFlags = HideFlags.HideAndDontSave;
                var profile = settings.profileSettings;
                profile.SetValue(settings.activeProfileId, AddressableAssetSettings.kLocalBuildPath, bundles.Replace('\\', '/'));
                profile.SetValue(settings.activeProfileId, AddressableAssetSettings.kLocalLoadPath,
                    "{IndexedCharacters.WardrobeMods.Folder}/" + packId + "/bundles");
                settings.BuiltInBundleNaming = BuiltInBundleNaming.Custom;
                settings.BuiltInBundleCustomNaming = packId + "-shaders";
                settings.MonoScriptBundleNaming = MonoScriptBundleNaming.Custom;
                settings.MonoScriptBundleCustomNaming = packId + "-scripts";
                settings.ContentStateBuildPath = work;
                group = settings.CreateGroup(packId, true, false, false, null, typeof(BundledAssetGroupSchema));
                group.hideFlags = HideFlags.HideAndDontSave;
                settings.UniqueBundleIds = true;
                var schema = group.GetSchema<BundledAssetGroupSchema>();
                schema.hideFlags = HideFlags.HideAndDontSave;
                schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kLocalBuildPath);
                schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kLocalLoadPath);
                schema.IncludeGUIDInCatalog = false;
                schema.IncludeLabelsInCatalog = false;
                var entries = new List<WardrobeModManifest.Entry>();
                var index = UMAAssetIndexer.Instance;
                foreach (var path in paths.OrderBy(p => p, StringComparer.Ordinal))
                {
                    var asset = AssetDatabase.LoadMainAssetAtPath(path);
                    if (!asset) throw new BuildFailedException("Missing wardrobe asset: " + path);
                    var guid = AssetDatabase.AssetPathToGUID(path);
                    settings.CreateOrMoveEntry(guid, group).address = packId + "/" + guid;
                    var type = asset.GetType();
                    if (WardrobeModManifest.AssetTypes.Contains(type) && (index.IsIndexedType(type) || asset is UMAPreset))
                        entries.Add(new WardrobeModManifest.Entry
                        {
                            guid = guid, type = type.Name, name = AssetItem.GetEvilName(asset),
                            nonHistorically = asset is UMAWardrobeRecipe && AssetDatabase.GetLabels(asset).Contains(CorrectedAppearance.NonHistoricalLabel)
                        });
                }
                builder = ScriptableObject.CreateInstance<BuildScriptPackedMode>();
                builder.hideFlags = HideFlags.HideAndDontSave;
                var result = builder.BuildData<AddressablesPlayerBuildResult>(new AddressablesDataBuilderInput(settings));
                if (!string.IsNullOrEmpty(result.Error)) throw new BuildFailedException(result.Error);
                if (!Directory.EnumerateFiles(bundles, "*.bundle").Any() || result.AssetBundleBuildResults.Any(b =>
                    !File.Exists(Path.Combine(bundles, Path.GetFileName(b.FilePath)))))
                    throw new BuildFailedException("Addressables did not write all runtime bundles into the mod directory.");
                var catalog = new[]{"catalog.bin", "catalog.json"}.First(p => File.Exists(Path.Combine(Addressables.BuildPath, p)));
                File.Copy(Path.Combine(Addressables.BuildPath, catalog), Path.Combine(payload, catalog));
                var manifest = new WardrobeModManifest { id = packId, platform = WardrobeMods.Platform, unityVersion = Application.unityVersion,
                    catalog = catalog, assets = entries.ToArray() };
                File.WriteAllText(Path.Combine(payload, "wardrobe.json"), JsonUtility.ToJson(manifest, true));
                ZipFile.CreateFromDirectory(Path.GetDirectoryName(payload), tempZip, System.IO.Compression.CompressionLevel.Fastest, false);
                if (File.Exists(output)) File.Replace(tempZip, output, null);
                else File.Move(tempZip, output);
                Debug.Log($"Exported {entries.Count} wardrobe entries for {manifest.platform} to {output}");
            }
            finally
            {
                Addressables.LibraryPath = previousLibrary;
                AddressablesRuntimeProperties.ClearCachedPropertyValues();
                if (builder) UnityEngine.Object.DestroyImmediate(builder);
                if (group)
                {
                    foreach (var schema in group.Schemas) UnityEngine.Object.DestroyImmediate(schema);
                    UnityEngine.Object.DestroyImmediate(group);
                }
                if (settings) UnityEngine.Object.DestroyImmediate(settings);
                if (File.Exists(tempZip)) File.Delete(tempZip);
                if (Directory.Exists(work)) Directory.Delete(work, true);
            }
        }
    }
}
