using NavalCombat.Unity;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using Object = UnityEngine.Object;

namespace IndexedCharacters
{
    [Serializable]
    public sealed class WardrobeModManifest
    {
        public const int CurrentFormat = 1;
        public int format = CurrentFormat;
        public string id, platform, unityVersion, catalog;
        public Entry[] assets;

        [Serializable]
        public sealed class Entry
        {
            public string guid, type, name;
            public bool nonHistorically;
        }

        public static readonly Type[] AssetTypes = { typeof(UMAWardrobeRecipe), typeof(SlotDataAsset),
            typeof(OverlayDataAsset), typeof(UMAMaterial), typeof(Texture2D), typeof(UMAPreset) };
    }

    public static class WardrobeMods
    {
        public static string Folder => ContentFiles.ModsFolder.Replace('\\', '/');
        public const string SimulationKey = "IndexedCharacters.CommercialPlay.Exclusions";
        static readonly List<AsyncOperationHandle<Object>> handles = new();
        static readonly List<AsyncOperationHandle<IResourceLocator>> catalogs = new();
        sealed class PendingPreset
        {
            public string name;
            public Func<UMAPreset> load;
            public UMAPreset asset;
        }

        static readonly Dictionary<string, PendingPreset> presets = new();
        static readonly HashSet<string> exclusions = new(StringComparer.Ordinal);
        static readonly HashSet<string> modLabels = new();
        static readonly HashSet<string> nonHistoricalRecipes = new(StringComparer.Ordinal);
        public static IEnumerable<string> NonHistoricalRecipes => nonHistoricalRecipes;
        static UMAAssetIndexer index;

        public static string Platform
        {
            get
            {
#if UNITY_EDITOR
                return UnityEditor.EditorUserBuildSettings.activeBuildTarget.ToString();
#elif UNITY_STANDALONE_WIN
                return IntPtr.Size == 8 ? "StandaloneWindows64" : "StandaloneWindows";
#elif UNITY_STANDALONE_OSX
                return "StandaloneOSX";
#elif UNITY_STANDALONE_LINUX
                return "StandaloneLinux64";
#else
                return "";
#endif
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartSession()
        {
            if (!Supported) return;
            try
            {
                Directory.CreateDirectory(Folder);
#if UNITY_EDITOR
                exclusions.UnionWith(UnityEditor.SessionState.GetString(SimulationKey, "").Split(new[]{';'}, StringSplitOptions.RemoveEmptyEntries));
#endif
                var files = Directory.GetDirectories(ContentFiles.ModsFolder).Where(ContentFiles.Current.PackEnabled).Select(p => Path.Combine(p, "wardrobe.json"))
                    .Where(File.Exists).OrderBy(p => p, StringComparer.Ordinal).ToArray();
                if (files.Length == 0 && exclusions.Count == 0) return;
                index = UMAAssetIndexer.Instance;
                if (exclusions.Count != 0) index.HideRuntimeWardrobeAssets(exclusions);
                var guids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var names = new Dictionary<(string, string), string>();
                foreach (var item in index.SerializedItems)
                {
                    if (item == null || item.isInvalid || string.IsNullOrEmpty(item._Guid) || exclusions.Contains(item._Guid)) continue;
                    guids.Add(item._Guid);
                    names[(item._Type.Name, item._Name)] = item._Guid;
                }
                foreach (var file in files)
                {
                    try { LoadPack(file, guids, names); }
                    catch (Exception error) { Debug.LogWarning($"Wardrobe mod '{file}' skipped: {error.GetBaseException().Message}"); }
                }
                foreach (var handle in handles) index.FinishRuntimeWardrobeAsset(handle.Result);
                if (exclusions.Count != 0 || modLabels.Count != 0) index.RebuildRaceRecipes();
                if (modLabels.Count != 0) index.BeforeProcessingLabels.AddListener(FilterPreloadLabels);
            }
            catch (Exception error) { Debug.LogError("Could not initialize wardrobe mods: " + error.Message); }
        }

        public static bool Supported => Platform.StartsWith("Standalone", StringComparison.Ordinal);
        public static void OpenFolder()
        {
            Directory.CreateDirectory(Folder);
            Application.OpenURL(new Uri(Folder + Path.DirectorySeparatorChar).AbsoluteUri);
        }

        static void FilterPreloadLabels(List<string> labels)
        {
            // Mod objects are pinned. Keep any base-game label that supplies shared dependencies.
            labels.RemoveAll(label => modLabels.Contains(label) &&
                !Addressables.ResourceLocators.Any(locator => locator.Locate(label, typeof(Object), out _)));
        }

        static void LoadPack(string file, HashSet<string> known, Dictionary<(string, string), string> names)
        {
            var mod = JsonUtility.FromJson<WardrobeModManifest>(File.ReadAllText(file));
            var dir = Path.GetDirectoryName(file);
            if (mod == null || mod.format != WardrobeModManifest.CurrentFormat || mod.platform != Platform ||
                mod.assets == null ||
                mod.id != Path.GetFileName(dir) || (mod.catalog != "catalog.bin" && mod.catalog != "catalog.json"))
                throw new InvalidDataException("Invalid manifest, folder name, catalog or build target.");

            var additions = new List<WardrobeModManifest.Entry>();
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var keys = new HashSet<(string, string)>();
            foreach (var entry in mod.assets)
            {
                if (entry == null || !Guid.TryParseExact(entry.guid, "N", out _) || string.IsNullOrWhiteSpace(entry.name) ||
                    !WardrobeModManifest.AssetTypes.Any(t => t.Name == entry.type) || !ids.Add(entry.guid) || !keys.Add((entry.type, entry.name)))
                    throw new InvalidDataException("Invalid or repeated asset in manifest.");
                if (known.Contains(entry.guid)) continue;
                if (names.TryGetValue((entry.type, entry.name), out var existing))
                    throw new InvalidDataException($"{entry.type} '{entry.name}' has conflicting GUIDs {existing} and {entry.guid}.");
                additions.Add(entry);
            }
            if (additions.Count == 0) return;
            AsyncOperationHandle<IResourceLocator> catalog = default;
            IResourceLocator locator = null;
            AsyncOperationHandle<Object> Load(WardrobeModManifest.Entry entry)
            {
                if (locator == null)
                {
                    catalog = Addressables.LoadContentCatalogAsync(Path.Combine(dir, mod.catalog), false);
                    locator = catalog.WaitForCompletion();
                    if (locator == null)
                    {
                        var error = catalog.OperationException;
                        if (catalog.IsValid()) Addressables.Release(catalog);
                        throw new InvalidDataException("Could not load content catalog.", error);
                    }
                    // The locator is private. A mod cannot replace the base game's address or label lookup.
                    Addressables.RemoveResourceLocator(locator);
                    catalogs.Add(catalog);
                }
                var type = WardrobeModManifest.AssetTypes.First(t => t.Name == entry.type);
                if (!locator.Locate(mod.id + "/" + entry.guid, type, out var locations) || locations.Count != 1)
                    throw new InvalidDataException("Missing catalog entry for " + entry.name);
                var handle = Addressables.LoadAssetAsync<Object>(locations[0]);
                try
                {
                    var asset = handle.WaitForCompletion();
                    if (!asset || asset.GetType() != type || AssetItem.GetEvilName(asset) != entry.name)
                        throw new InvalidDataException("Asset identity mismatch: " + entry.name, handle.OperationException);
                    return handle;
                }
                catch { if (handle.IsValid()) Addressables.Release(handle); throw; }
            }

            var acquired = new Dictionary<string, AsyncOperationHandle<Object>>();
            try
            {
                foreach (var entry in additions.Where(e => e.type != nameof(UMAPreset)))
                {
                    var type = WardrobeModManifest.AssetTypes.First(t => t.Name == entry.type);
                    if (!index.IsIndexedType(type) || index.GetAssetDictionary(type).ContainsKey(entry.name))
                        throw new InvalidDataException($"Cannot register {entry.type} '{entry.name}' in this UMA index.");
                    acquired.Add(entry.guid, Load(entry));
                }
                foreach (var entry in additions)
                {
                    if (entry.type == nameof(UMAPreset))
                    {
                        // Presets live on the Creator scene. Only load one after comparing its baked source GUIDs.
                        presets.Add(entry.guid, new PendingPreset { name = entry.name, load = () => {
                            var handle = Load(entry);
                            handles.Add(handle);
                            return (UMAPreset)handle.Result;
                        } });
                    }
                    else
                    {
                        var asset = acquired[entry.guid].Result;
                        index.RegisterRuntimeWardrobeAsset(entry.guid, asset);
                        if (asset is UMAWardrobeRecipe recipe)
                        {
                            modLabels.Add(recipe.AssignedLabel);
                            if (entry.nonHistorically) nonHistoricalRecipes.Add(recipe.name);
                        }
                    }
                    known.Add(entry.guid);
                    names.Add((entry.type, entry.name), entry.guid);
                }
                handles.AddRange(acquired.Values);
            }
            catch
            {
                foreach (var handle in acquired.Values) if (handle.IsValid()) Addressables.Release(handle);
                if (catalog.IsValid()) { catalogs.Remove(catalog); Addressables.Release(catalog); }
                throw;
            }
        }

        internal static UMAPreset[] MergePresets(UMAPreset[] original, string[] presetGuids)
        {
            if (exclusions.Count == 0 && presets.Count == 0) return original;
            var merged = new List<UMAPreset>();
            var occupied = new Dictionary<string, string>();
            var baseIds = new HashSet<string>();
            for (int n = 0; n < original.Length; n++)
            {
                var preset = original[n];
                if (!preset) continue;
#if UNITY_EDITOR
                var guid = UnityEditor.AssetDatabase.AssetPathToGUID(UnityEditor.AssetDatabase.GetAssetPath(preset));
#else
                var guid = n < presetGuids.Length ? presetGuids[n] : "";
#endif
                if (exclusions.Contains(guid)) continue;
                merged.Add(preset);
                occupied[preset.name] = guid;
                baseIds.Add(guid);
            }
            foreach (var pair in presets)
            {
                if (baseIds.Contains(pair.Key)) continue;
                var preset = pair.Value;
                if (occupied.ContainsKey(preset.name)) { Debug.LogWarning("Wardrobe preset name conflict: " + preset.name); continue; }
                try
                {
                    if (!preset.asset) preset.asset = preset.load();
                    merged.Add(preset.asset);
                }
                catch (Exception error) { Debug.LogWarning($"Could not load wardrobe preset '{preset.name}': {error.Message}"); }
            }
            return merged.ToArray();
        }

#if UNITY_EDITOR
        public static void EndSession()
        {
            if (index)
            {
                index.BeforeProcessingLabels.RemoveListener(FilterPreloadLabels);
                index.ResetRuntimeWardrobe();
            }
            foreach (var handle in handles) if (handle.IsValid()) Addressables.Release(handle);
            foreach (var handle in catalogs) if (handle.IsValid()) Addressables.Release(handle);
            handles.Clear();
            catalogs.Clear();
            presets.Clear();
            exclusions.Clear();
            modLabels.Clear();
            nonHistoricalRecipes.Clear();
            index = null;
        }
#endif
    }
}
