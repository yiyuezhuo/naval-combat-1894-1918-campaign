using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace IndexedCharacters.Editor
{
    internal enum WardrobeReleaseMode
    {
        OpenSource,
        Commercial,
        CommercialHistorical
    }

    internal sealed class WardrobeReleasePlan
    {
        internal const string Menu = "Tools/Wardrobe Release/";
        const string BuildMenu = Menu + "Build Mode/";
        const string OpenSourceMenu = BuildMenu + "Open-source";
        const string CommercialMenu = BuildMenu + "Commercial";
        const string HistoricalMenu = BuildMenu + "Commercial & Historical";
        static string PreferenceKey => "IndexedCharacters.WardrobeRelease." + Application.dataPath;

        internal static WardrobeReleaseMode Mode
        {
            get
            {
                string value = Environment.GetEnvironmentVariable("WARDROBE_RELEASE");
                if (string.IsNullOrEmpty(value))
                {
                    // Preserve the project's previous two-mode selection until the first explicit change.
                    bool commercial = EditorPrefs.GetBool("IndexedCharacters.CommercialRelease." + Application.dataPath, false);
                    value = EditorPrefs.GetString(PreferenceKey, commercial ? "commercial" : "commercial-historical");
                }
                return value switch
                {
                    "open-source" => WardrobeReleaseMode.OpenSource,
                    "commercial" => WardrobeReleaseMode.Commercial,
                    "commercial-historical" => WardrobeReleaseMode.CommercialHistorical,
                    _ => throw new BuildFailedException("WARDROBE_RELEASE must be open-source, commercial or commercial-historical.")
                };
            }
        }

        [MenuItem(OpenSourceMenu, false, 10)]
        static void OpenSource() => EditorPrefs.SetString(PreferenceKey, "open-source");
        [MenuItem(CommercialMenu, false, 11)]
        static void SelectCommercial() => EditorPrefs.SetString(PreferenceKey, "commercial");
        [MenuItem(HistoricalMenu, false, 12)]
        static void SelectHistorical() => EditorPrefs.SetString(PreferenceKey, "commercial-historical");

        [MenuItem(OpenSourceMenu, true)]
        static bool ShowOpenSource() => Check(OpenSourceMenu, WardrobeReleaseMode.OpenSource);
        [MenuItem(CommercialMenu, true)]
        static bool ShowCommercial() => Check(CommercialMenu, WardrobeReleaseMode.Commercial);
        [MenuItem(HistoricalMenu, true)]
        static bool ShowHistorical() => Check(HistoricalMenu, WardrobeReleaseMode.CommercialHistorical);

        static bool Check(string path, WardrobeReleaseMode mode)
        {
            UnityEditor.Menu.SetChecked(path, Mode == mode);
            return string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WARDROBE_RELEASE"));
        }

        internal readonly HashSet<string> paths = new(StringComparer.Ordinal);
        internal readonly HashSet<string> guids = new(StringComparer.Ordinal);
        internal readonly HashSet<string> recipes = new(StringComparer.Ordinal);
        internal readonly Dictionary<string, HashSet<string>> placeholderLabels = new(StringComparer.Ordinal);

        internal static WardrobeReleasePlan Create(WardrobeReleaseMode mode)
        {
            var plan = new WardrobeReleasePlan();
            var tags = mode switch
            {
                WardrobeReleaseMode.OpenSource => new[] { "deprecated" },
                WardrobeReleaseMode.Commercial => new[] { "deprecated", "non-commercial" },
                WardrobeReleaseMode.CommercialHistorical => new[] { "deprecated", "non-commercial", CorrectedAppearance.NonHistoricalLabel },
                _ => throw new ArgumentOutOfRangeException(nameof(mode))
            };
            // Standalone overlay variants can pin textures in the UMA index even without a recipe.
            foreach (var tag in tags)
                foreach (var type in new[] { nameof(UMAWardrobeRecipe), nameof(UMAPreset), nameof(OverlayDataAsset) })
                    foreach (string id in AssetDatabase.FindAssets("t:" + type + " l:" + tag))
                        plan.paths.Add(AssetDatabase.GUIDToAssetPath(id));
            var indexed = UMAAssetIndexer.Instance.SerializedItems.Where(i => i != null && !string.IsNullOrEmpty(i._Name) && !string.IsNullOrEmpty(i._Path));
            var slots = indexed.Where(i => i._Type == typeof(SlotDataAsset)).ToLookup(i => i._Name, i => i._Path);
            var overlays = indexed.Where(i => i._Type == typeof(OverlayDataAsset)).ToLookup(i => i._Name, i => i._Path);
            var textures = indexed.Where(i => i._Type == typeof(Texture2D)).ToLookup(i => i._Name, i => i._Path);
            var materials = indexed.Where(i => i._Type == typeof(UMAMaterial)).ToLookup(i => i._Name, i => i._Path);
            var lods = slots.Where(s => s.Key.Contains("_LOD")).SelectMany(s => s.Select(path =>
                (key: s.Key.Substring(0, s.Key.LastIndexOf("_LOD", StringComparison.Ordinal)), path))).ToLookup(i => i.key, i => i.path);
            var removed = new HashSet<string>(plan.paths);
            var retained = new HashSet<string>();
            var localOverlays = new HashSet<string>();
            // Packed UMA recipes refer to slots and overlays by name, including LOD siblings.
            foreach (string id in AssetDatabase.FindAssets("t:UMAPackedRecipeBase"))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                var recipe = AssetDatabase.LoadAssetAtPath<UMAPackedRecipeBase>(path);
                if (!recipe) continue;
                bool omit = plan.paths.Contains(path);
                if (omit && recipe is UMAWardrobeRecipe) plan.recipes.Add(recipe.name);
                var roots = omit ? removed : retained;
                roots.Add(path);
                if (recipe is UMAWardrobeCollection) continue;
                // An Addressable slot can be in SerializedItems while absent from the loaded character dictionary.
                var packed = recipe.PackedLoad();
                void IncludeSlot(string name, IEnumerable<string> overlayNames, bool placeholder = false)
                {
                    // A placeholder matches meshes by tag. Its ID need not resolve to a SlotDataAsset.
                    if (!placeholder && !string.IsNullOrEmpty(name))
                    {
                        roots.UnionWith(slots[name]);
                        int lod = name.LastIndexOf("_LOD", StringComparison.Ordinal);
                        roots.UnionWith(lods[lod < 0 ? name : name.Substring(0, lod)]);
                    }
                    if (overlayNames == null) return;
                    foreach (var overlay in overlayNames)
                    foreach (var overlayPath in overlays[overlay])
                    {
                        roots.Add(overlayPath);
                        if (omit) continue;
                        if (recipe.resourcesOnly || recipe is IUMAIndexOptions { LabelLocalFiles: true })
                        {
                            localOverlays.Add(overlayPath);
                            continue;
                        }
                        if (!placeholder) continue;
                        if (!plan.placeholderLabels.TryGetValue(overlayPath, out var labels))
                            plan.placeholderLabels.Add(overlayPath, labels = new HashSet<string>(StringComparer.Ordinal));
                        labels.Add(recipe.AssignedLabel);
                    }
                }
                if (packed?.slotsV3 != null)
                    foreach (var s in packed.slotsV3) IncludeSlot(s?.id, s?.overlays?.Select(o => o?.id), s?.isPlaceholderSlot == true);
                else if (packed?.slotsV2 != null)
                    foreach (var s in packed.slotsV2) IncludeSlot(s?.id, s?.overlays?.Select(o => o?.id));
                else if (packed?.packedSlotDataList != null)
                    foreach (var s in packed.packedSlotDataList) IncludeSlot(s?.slotID, s?.OverlayDataList?.Select(o => o?.overlayID));
            }
            foreach (var path in localOverlays) plan.placeholderLabels.Remove(path);
            if (plan.paths.Count == 0) return plan;
            foreach (var path in plan.paths)
                if (retained.Contains(path))
                    throw new BuildFailedException($"A retained wardrobe recipe requires excluded asset '{path}'. Check its release labels.");
            foreach (string id in AssetDatabase.FindAssets("t:UMAPreset"))
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>(path);
                if (preset && (preset.Definition.Wardrobe ?? Array.Empty<string>()).Any(plan.recipes.Contains))
                    plan.paths.Add(path);
                (plan.paths.Contains(path) ? removed : retained).Add(path);
            }
            // A generated Addressables group can strip direct texture and material references from overlays.
            foreach (var path in overlays.SelectMany(group => group).Distinct())
            {
                if (!removed.Contains(path) && !retained.Contains(path)) continue;
                var overlay = AssetDatabase.LoadAssetAtPath<OverlayDataAsset>(path);
                if (!overlay) continue;
                var references = new HashSet<string>(materials[overlay.materialName]);
                foreach (string name in overlay.textureNames ?? Array.Empty<string>()) references.UnionWith(textures[name]);
                if (removed.Contains(path)) removed.UnionWith(references);
                if (retained.Contains(path)) retained.UnionWith(references);
            }
            var privateAssets = AssetDatabase.GetDependencies(removed.ToArray(), true).ToHashSet();
            privateAssets.ExceptWith(AssetDatabase.GetDependencies(retained.ToArray(), true));
            foreach (string path in privateAssets)
                if (path.StartsWith("Assets/", StringComparison.Ordinal) && IsContent(path)) plan.paths.Add(path);
            foreach (string path in plan.paths) plan.guids.Add(AssetDatabase.AssetPathToGUID(path));
            return plan;
        }

        static bool IsContent(string path)
        {
            var type = AssetDatabase.GetMainAssetTypeAtPath(path);
            return type != typeof(MonoScript) && type != typeof(Shader) && type != typeof(DefaultAsset);
        }

        [MenuItem(Menu + "Preview exclusions", false, 100)]
        static void Preview()
        {
            var mode = Mode;
            var plan = Create(mode);
            string name = mode switch
            {
                WardrobeReleaseMode.OpenSource => "open-source",
                WardrobeReleaseMode.Commercial => "commercial",
                _ => "commercial & historical"
            };
            Debug.Log($"Wardrobe release ({name}): {plan.paths.Count} excluded assets.\n" +
                string.Join("\n", plan.paths.OrderBy(p => p)));
        }
    }
}
