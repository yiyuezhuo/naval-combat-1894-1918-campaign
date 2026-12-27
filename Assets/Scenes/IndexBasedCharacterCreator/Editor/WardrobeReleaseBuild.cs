using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UMA;
using UnityEditor;
using UnityEditor.AddressableAssets;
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
    // Prepare the same release inventory for ordinary Player builds and standalone packed-content builds.
    internal sealed class WardrobeReleaseBuild : BuildPlayerProcessor, IPostprocessBuildWithReport, IProcessSceneWithReport
    {
        const string Backup = "Library/WardrobeRelease/Authoring";
        const string StreamingAssets = "Assets/StreamingAssets/";
        static WardrobeReleasePlan active;
        static string authoringLibrary;
        public override int callbackOrder => -1000;

        [InitializeOnLoadMethod]
        static void RecoverInterruptedBuild()
        {
            EditorApplication.delayCall += RecoverWhenIdle;
        }

        static void RecoverWhenIdle()
        {
            if (BuildPipeline.isBuildingPlayer) { EditorApplication.delayCall += RecoverWhenIdle; return; }
            if (Directory.Exists(Backup)) Restore();
        }

        public override void PrepareForBuild(BuildPlayerContext context)
        {
            Begin(player: true);
            if (active != null) EditorApplication.delayCall += RecoverWhenIdle;
            try
            {
                var catalog = CollectPresets(active);
                Directory.CreateDirectory("Library/WardrobeRelease");
                string path = Path.Combine("Library/WardrobeRelease", Path.GetFileName(IndexCharacterCreator.PresetFile));
                File.WriteAllText(path, JsonUtility.ToJson(catalog, true));
                context.AddAdditionalPathToStreamingAssets(path, IndexCharacterCreator.PresetFile);
            }
            catch { Restore(); throw; }
        }

        [MenuItem(WardrobeReleasePlan.Menu + "Rebuild Original Pairings", false, 101)]
        static void RebuildOriginalPairings()
        {
            const string path = StreamingAssets + IndexCharacterCreator.OriginalsFile;
            var json = CollectPresets(null).ExportOriginals();
            if (File.Exists(path) && File.ReadAllText(path) == json) return;
            File.WriteAllText(path, json);
            AssetDatabase.ImportAsset(path);
        }

        static IndexCharacterCreator.PresetCatalog CollectPresets(WardrobeReleasePlan release)
        {
            var data = AssetDatabase.GetDependencies(IndexCharacterCreator.ScenePath, true)
                .Where(p => AssetDatabase.GetMainAssetTypeAtPath(p) == typeof(UMA.CharacterSystem.UMAPreset))
                .Where(p => release?.paths.Contains(p) != true)
                .OrderBy(p => p, StringComparer.Ordinal)
                .Select(p =>
                {
                    var preset = AssetDatabase.LoadAssetAtPath<UMA.CharacterSystem.UMAPreset>(p);
                    return new IndexCharacterCreator.PresetData
                    {
                        name = preset.name, guid = AssetDatabase.AssetPathToGUID(p), definition = preset.Definition,
                        nonHistorical = AssetDatabase.GetLabels(preset).Contains(CorrectedAppearance.NonHistoricalLabel)
                    };
                }).ToArray();
            return new IndexCharacterCreator.PresetCatalog { entries = data };
        }

        internal static bool Begin(bool player)
        {
            if (active != null) return false;
            if (Directory.Exists(Backup)) Restore();
            var plan = WardrobeReleasePlan.Create(WardrobeReleasePlan.Mode);
            var index = UMAAssetIndexer.Instance;
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var addressables = new WardrobeAddressablePlan(index, settings, plan);
            if (plan.paths.Count == 0 && !addressables.HasEntries) return false;
            var entries = settings ? plan.guids.Select(id => settings.FindAssetEntry(id)).Where(e => e != null).ToArray()
                : Array.Empty<AddressableAssetEntry>();
            var files = new HashSet<string> { AssetDatabase.GetAssetPath(index) };
            if (settings) files.Add(AssetDatabase.GetAssetPath(settings));
            if (addressables.HasEntries) files.Add(addressables.GroupPath);
            files.UnionWith(addressables.OverlayFiles);
            foreach (var entry in entries) files.Add(AssetDatabase.GetAssetPath(entry.parentGroup));
            var profiles = AssetDatabase.FindAssets("t:UMARandomizer").Select(AssetDatabase.GUIDToAssetPath)
                .Select(AssetDatabase.LoadAssetAtPath<UMARandomizer>)
                .Where(p => p && p.RandomAvatars != null && p.RandomAvatars.Any(a =>
                    a?.RandomWardrobeSlots?.Any(IsOmitted) == true)).ToList();
            bool IsOmitted(RandomWardrobeSlot slot) => slot?.WardrobeSlot && plan.paths.Contains(AssetDatabase.GetAssetPath(slot.WardrobeSlot));
            foreach (var profile in profiles) files.Add(AssetDatabase.GetAssetPath(profile));
            // Back up the actual binary index and group files. A domain reload or failed build can
            // recover the author's exact serialized references and Addressables labels.
            string staging = Backup + ".tmp";
            Directory.CreateDirectory(staging);
            foreach (var path in files)
            {
                AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path));
                File.Copy(path, Path.Combine(staging, AssetDatabase.AssetPathToGUID(path)), true);
            }
            File.WriteAllLines(Path.Combine(staging, "paths.txt"), files);
            Directory.Move(staging, Backup);
            active = plan;
            authoringLibrary = Addressables.LibraryPath;
            try
            {
                string inventory = string.Join("\n", plan.guids.Concat(addressables.CacheKeys).OrderBy(s => s, StringComparer.Ordinal));
                Addressables.LibraryPath = "Library/WardrobeRelease/" + Hash128.Compute(inventory) + "/";
                AddressablesRuntimeProperties.ClearCachedPropertyValues();
                if (settings && string.IsNullOrEmpty(settings.ContentStateBuildPath))
                    settings.ContentStateBuildPath = Path.Combine(Addressables.LibraryPath, "ContentState", EditorUserBuildSettings.activeBuildTarget.ToString());
                foreach (var profile in profiles)
                {
                    foreach (var avatar in profile.RandomAvatars) avatar?.RandomWardrobeSlots?.RemoveAll(IsOmitted);
                    EditorUtility.SetDirty(profile);
                }
                index.SerializedItems.RemoveAll(i => i == null || i.isInvalid || plan.paths.Contains(i._Path) || plan.guids.Contains(i._Guid));
                foreach (var entry in entries) settings.RemoveAssetEntry(entry.guid, false);
                addressables.Apply(settings);
                index.RebuildIndex();
                index.UpdateReferences();
                if (settings && player && !File.Exists(Path.Combine(Addressables.BuildPath, "settings.json")))
                    settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
                foreach (var path in files) AssetDatabase.SaveAssetIfDirty(AssetDatabase.GUIDFromAssetPath(path));
                ValidateRoots(plan, settings, addressables);
                return true;
            }
            catch { Restore(); throw; }
        }

        static void ValidateRoots(WardrobeReleasePlan plan, AddressableAssetSettings settings, WardrobeAddressablePlan addressables)
        {
            var roots = AssetDatabase.GetAllAssetPaths().Where(p => p.Contains("/Resources/") &&
                !p.Contains("/Editor/") && !AssetDatabase.IsValidFolder(p)).ToList();
            addressables.ValidateResources(roots.ToArray());
            if (settings)
            {
                var remaining = new List<AddressableAssetEntry>();
                settings.GetAllAssets(remaining, false, group => group.GetSchema<BundledAssetGroupSchema>()?.IncludeInBuild == true);
                roots.AddRange(remaining.Select(e => e.AssetPath).Where(p => !string.IsNullOrEmpty(p)));
            }
            // A direct dependency can silently pull an excluded mesh or texture back into a bundle.
            var leak = AssetDatabase.GetDependencies(roots.ToArray(), true).FirstOrDefault(plan.paths.Contains);
            if (leak == null) return;
            var source = roots.FirstOrDefault(p => p == leak || AssetDatabase.GetDependencies(p, true).Contains(leak));
            throw new BuildFailedException($"Excluded wardrobe asset '{leak}' is still required by '{source}'. Remove that release reference or share the asset through a retained recipe.");
        }

        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (active == null || report == null) return;
            // Unity builds a scene copy. Remove excluded assets from explicitly serialized picker lists.
            foreach (var root in scene.GetRootGameObjects())
                foreach (var behaviour in root.GetComponentsInChildren<MonoBehaviour>(true))
                {
                    if (!behaviour) continue;
                    using var data = new SerializedObject(behaviour);
                    var property = data.GetIterator();
                    var visited = new HashSet<long>();
                    bool descend = true;
                    while (property.Next(descend))
                    {
                        descend = property.propertyType == SerializedPropertyType.Generic ||
                            (property.propertyType == SerializedPropertyType.ManagedReference && visited.Add(property.managedReferenceId));
                        if (property.propertyType == SerializedPropertyType.ObjectReference && property.objectReferenceValue &&
                            active.paths.Contains(AssetDatabase.GetAssetPath(property.objectReferenceValue)))
                            property.objectReferenceValue = null;
                    }
                    if (data.hasModifiedProperties) data.ApplyModifiedPropertiesWithoutUndo();
                }
        }

        static void FilterPlayerFiles(IEnumerable<string> builtFiles, WardrobeReleasePlan release)
        {
            // A retained pair can come from a preset that is excluded from this release.
            var recipes = UMAAssetIndexer.Instance.GetAssetItems<UMA.CharacterSystem.UMAWardrobeRecipe>()
                .Where(i => !i.isInvalid && release?.paths.Contains(i._Path) != true && release?.guids.Contains(i._Guid) != true)
                .Select(i => i._Name).ToHashSet(StringComparer.Ordinal);
            if (recipes.Count == 0) throw new BuildFailedException("The release wardrobe index is empty.");

            var outputs = builtFiles.Select(p => p.Replace('\\', '/')).ToArray();
            foreach (string file in new[] { IndexCharacterCreator.OriginalsFile, IndexCharacterCreator.CompatibilityFile, IndexCharacterCreator.RandomFile })
            {
                try
                {
                    string source = Path.GetFullPath(StreamingAssets + file);
                    string output = outputs.SingleOrDefault(p => p.EndsWith("/StreamingAssets/" + file, StringComparison.Ordinal));
                    if (output == null || !File.Exists(output) || Path.GetFullPath(output).Equals(source, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("Missing or invalid StreamingAssets output path.");

                    // Always start from the full source, even when reusing a previous build directory.
                    string filtered = IndexCharacterCreator.FilterAppearanceFile(file, File.ReadAllText(source), recipes);
                    if (File.ReadAllText(output) != filtered)
                    {
                        // Replace the directory entry without writing through a possible hard link.
                        string temp = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
                        try
                        {
                            File.WriteAllText(temp, filtered);
                            File.Replace(temp, output, null);
                        }
                        finally { File.Delete(temp); }
                    }
                    string written = File.ReadAllText(output);
                    if (written != filtered || IndexCharacterCreator.FilterAppearanceFile(file, written, recipes) != written)
                        throw new InvalidDataException("Filtered output failed validation.");
                }
                catch (Exception e) { throw new BuildFailedException($"Failed to filter {file}: {e.Message}"); }
            }
        }

        public void OnPostprocessBuild(BuildReport report)
        {
            try
            {
                FilterPlayerFiles(report.GetFiles().Select(f => f.path), active);
                if (active == null) return;
                foreach (var file in report.packedAssets)
                    foreach (var entry in file.contents)
                        if (active.guids.Contains(entry.sourceAssetGUID.ToString()))
                            throw new BuildFailedException("Player contains excluded wardrobe asset: " + entry.sourceAssetPath);
            }
            finally { Restore(); }
        }

        internal static void Restore()
        {
            if (authoringLibrary != null)
            {
                Addressables.LibraryPath = authoringLibrary;
                AddressablesRuntimeProperties.ClearCachedPropertyValues();
            }
            active = null;
            authoringLibrary = null;
            if (!Directory.Exists(Backup)) return;
            var paths = File.ReadAllLines(Path.Combine(Backup, "paths.txt"));
            var settings = AddressableAssetSettingsDefaultObject.Settings;
            var releaseLabels = settings ? settings.GetLabels() : null;
            foreach (var path in paths)
                File.Copy(Path.Combine(Backup, AssetDatabase.AssetPathToGUID(path)), path, true);
            foreach (var path in paths)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
                // Reimport resets the entry map but not the hash used by FindAssetEntry's cache.
                // Invalidate it without dirtying the restored file or notifying authoring tools.
                var group = AssetDatabase.LoadAssetAtPath<AddressableAssetGroup>(path);
                if (group) group.SetDirty(AddressableAssetSettings.ModificationEvent.BatchModification, null, false, false);
            }
            // Addressables 2.11 reimports the serialized label names but retains its lookup set.
            // Its internal labelTable implements IList.Remove, which also invalidates the label hash.
            if (settings && releaseLabels != null &&
                typeof(AddressableAssetSettings).GetProperty("labelTable", BindingFlags.NonPublic | BindingFlags.Instance)
                    ?.GetValue(settings) is IList table)
                foreach (var label in releaseLabels.Except(settings.GetLabels())) table.Remove(label);
            // Reimport restores the serialized list. UMA still caches the filtered GUID, name and race lookups.
            var index = UMAAssetIndexer.Instance;
            if (index && paths.Contains(AssetDatabase.GetAssetPath(index)))
            {
                index.RebuildIndex();
                // RebuildIndex marks the just-restored authoring asset dirty while refreshing its caches.
                EditorUtility.ClearDirty(index);
            }
            Directory.Delete(Backup, true);
        }
    }
}
