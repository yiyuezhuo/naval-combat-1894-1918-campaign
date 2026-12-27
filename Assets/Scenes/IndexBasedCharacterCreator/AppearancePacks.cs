using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NavalCombat.Unity;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        // Authoring uses UMAPreset assets. The player scene retains only IDs and imported thumbnails.
        public const string PresetFile = "Appearances/BuiltIn.json";
        public const string OriginalsFile = "Appearances/Originals.json";
        public const string CompatibilityFile = "Appearances/compatibility.json";
        public const string RandomFile = "Appearances/random.json";
#if UNITY_EDITOR
        public static string FilterAppearanceFile(string file, string json, ISet<string> recipes) => file switch
        {
            OriginalsFile => WardrobeCompatibility.FilterForRelease(json, recipes, originalsOnly: true),
            CompatibilityFile => WardrobeCompatibility.FilterForRelease(json, recipes),
            RandomFile => AppearanceRules.FilterForRelease(json, recipes),
            _ => throw new ArgumentException("Unknown appearance file: " + file)
        };
#endif
        [SerializeField, HideInInspector] Texture2D[] presetIcons = Array.Empty<Texture2D>();
        readonly List<UMAPreset> filePresets = new();

        [Serializable]
        public sealed class PresetData
        {
            public string guid, name, appearance;
            public bool nonHistorical;
            public AvatarDefinition definition;
        }

        [Serializable]
        public sealed class PresetCatalog
        {
            public PresetData[] entries;
#if UNITY_EDITOR
            public string ExportOriginals() =>
                WardrobeCompatibility.ExportOriginals(entries.Select(p => p.definition.Wardrobe));
#endif
        }

        static Dictionary<string, PresetData> ReadBuiltIns(string path)
        {
            var data = JsonUtility.FromJson<PresetCatalog>(File.ReadAllText(path));
            return data.entries.ToDictionary(p => p.guid, StringComparer.Ordinal);
        }

        // Campaigns can start without ever loading the Creator scene. Read its
        // authored wardrobe definitions without instantiating portraits or avatars.
        internal static Dictionary<string, AvatarDefinition> HistoricalPresets()
        {
#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.GetDependencies(ScenePath, false)
                .Where(path => UnityEditor.AssetDatabase.GetMainAssetTypeAtPath(path) == typeof(UMAPreset))
                .Select(UnityEditor.AssetDatabase.LoadAssetAtPath<UMAPreset>)
                .Where(p => p && !UnityEditor.AssetDatabase.GetLabels(p).Contains(CorrectedAppearance.NonHistoricalLabel))
                .ToDictionary(p => p.name, p => p.Definition, StringComparer.Ordinal);
#else
            return ContentFiles.Current.Read(PresetFile, ReadBuiltIns).Values.Where(p => !p.nonHistorical)
                .ToDictionary(p => p.name, p => p.definition, StringComparer.Ordinal);
#endif
        }

        UMAPreset CreateFilePreset(PresetData data, Texture2D icon)
        {
            if (string.IsNullOrWhiteSpace(data.name)) throw new InvalidDataException("Missing preset name.");
            var def = string.IsNullOrEmpty(data.appearance) ? data.definition : Parse(data.appearance);
            if (!string.IsNullOrEmpty(def.RaceName) && !HasModel(def.RaceName))
                throw new InvalidDataException("Unknown model: " + def.RaceName);
            if (def.Wardrobe == null && def.Colors == null && def.Dna == null)
                throw new InvalidDataException("Empty preset: " + data.name);
            // Installed presets must be complete. Only recover the player's own appearances.
            foreach (var key in def.Wardrobe ?? Array.Empty<string>())
                if (UMAAssetIndexer.Instance.GetRecipe(key, false) == null)
                    throw new InvalidDataException(T("ClothingError", key));
            var preset = ScriptableObject.CreateInstance<UMAPreset>();
            filePresets.Add(preset);
            preset.name = data.name;
            preset.Icon = icon;
            preset.Definition = def;
            return preset;
        }

        void LoadPresets()
        {
            var files = ContentFiles.Current;
            if (presetGuids.Length > 0 && presets.Length == 0)
            {
                var byId = files.Read(PresetFile, ReadBuiltIns);
                presets = new UMAPreset[presetGuids.Length];
                for (int i = 0; i < presets.Length; i++)
                {
                    if (string.IsNullOrEmpty(presetGuids[i]) || !byId.TryGetValue(presetGuids[i], out var data)) continue;
                    try { presets[i] = CreateFilePreset(data, presetIcons[i]); }
                    catch (Exception e) { Debug.LogWarning($"Skipping {data.name}: {e.Message}"); }
                }
            }

            var merged = WardrobeMods.MergePresets(presets, presetGuids).Where(p => p).ToList();
            void Add(PresetData data)
            {
                try
                {
                    int i = merged.FindIndex(p => p.name == data.name);
                    var preset = CreateFilePreset(data, i >= 0 ? merged[i].Icon : null);
                    if (i < 0) merged.Add(preset);
                    else merged[i] = preset;
                }
                catch (Exception e) { Debug.LogWarning($"Skipping preset '{data?.name}': {e.Message}"); }
            }

            // A raw Creator export is enough for one preset. A saved library can distribute many.
            const string directory = "Appearances/Presets";
            foreach (var path in files.PackFiles(directory))
            {
                try
                {
                    if (path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
                        Add(new PresetData { name = Path.GetFileNameWithoutExtension(path), appearance = File.ReadAllText(path) });
                    else if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                        foreach (var entry in JsonUtility.FromJson<PresetCatalog>(File.ReadAllText(path)).entries)
                            Add(entry);
                }
                catch (Exception e) { Debug.LogWarning($"Ignoring {path}: {e.Message}"); }
            }
            presets = merged.ToArray();
        }
    }
}
