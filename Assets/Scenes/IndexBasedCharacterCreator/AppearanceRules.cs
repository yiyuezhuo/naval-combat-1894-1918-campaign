using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NavalCombat.Unity;
#if UNITY_EDITOR
using Newtonsoft.Json.Linq;
#endif
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using Random = UnityEngine.Random;

namespace IndexedCharacters
{
    [Serializable]
    internal sealed class AppearanceRules
    {
        [Serializable] sealed class Weight { public string name; public int weight; }
        [Serializable] sealed class Exclusion { public string race, slot, prefix; public string[] names; }
        [Serializable] sealed class HairTint { public string name, color; }

        public float dnaMin, dnaMax, heightMin, heightMax, headSizeMin, headSizeMax, skipSocksChance;
        public float originalLegsChance = 0.5f, originalHelmetChance = 0.5f;
        public string[] skipSlots, historicalExclude, historicalInclude;
        public string[] historicalSkin, historicalHairColors, historicalEyes;
        [SerializeField] HairTint[] historicalHairTints;
        public HistoricalAppearance.Style[] historicalStyles;
        public HistoricalAppearance.Outfit[] historicalOutfits;
        [SerializeField] float animeMouthClosedChance = 0.95f;
        [SerializeField] string[] excludeAnimeEyeStyles = Array.Empty<string>();
        [SerializeField] string[] excludeRecipes;
        [SerializeField] Exclusion[] excludeByRace;
        [SerializeField] Weight[] skinWeights, recipeWeights;

        static AppearanceRules current;
        static ContentFiles source;
        Dictionary<string, int> skin, recipes;
        HashSet<string> excluded;

        internal static AppearanceRules Current
        {
            get
            {
                var files = ContentFiles.Current;
                if (files == source) return current;
                AppearanceRules result = null;
                files.Merge(IndexCharacterCreator.RandomFile, json =>
                {
                    // Merge fields in load order. Validate a copy before replacing good settings.
                    var next = result == null ? new AppearanceRules() : JsonUtility.FromJson<AppearanceRules>(JsonUtility.ToJson(result));
                    JsonUtility.FromJsonOverwrite(json, next);
                    next.Validate();
                    result = next;
                });
                current = result ?? throw new InvalidDataException("Missing appearance rules.");
                source = files;
                return current;
            }
        }

#if UNITY_EDITOR
        internal static string FilterForRelease(string json, ISet<string> recipes)
        {
            var rules = new AppearanceRules();
            JsonUtility.FromJsonOverwrite(json, rules);
            rules.Validate();

            // Edit just the ID lists. Round-tripping the settings through Unity floats changes the DNA ranges in JSON.
            var data = JObject.Parse(json);
            bool changed = false;
            void Filter(JToken list, string field = null)
            {
                foreach (var entry in list.ToArray())
                {
                    if (recipes.Contains((string)(field == null ? entry : entry[field]))) continue;
                    entry.Remove();
                    changed = true;
                }
            }
            Filter(data[nameof(excludeRecipes)]);
            Filter(data[nameof(historicalExclude)]);
            Filter(data[nameof(historicalInclude)]);
            Filter(data[nameof(historicalHairTints)], nameof(HairTint.name));
            foreach (var style in data[nameof(historicalStyles)])
                foreach (var field in new[] { "hair", "presetHair", "brows", "faces", "beards" })
                    if (style[field] != null) Filter(style[field]);
            foreach (var rule in data[nameof(excludeByRace)]) Filter(rule[nameof(Exclusion.names)]);
            Filter(data[nameof(recipeWeights)], nameof(Weight.name));
            return changed ? data.ToString() : json;
        }
#endif

        void Validate()
        {
            bool Range(float min, float max) => 0 <= min && min <= max && max <= 1;
            if (!Range(dnaMin, dnaMax) || !Range(heightMin, heightMax) || !Range(headSizeMin, headSizeMax) ||
                !Range(0, skipSocksChance) || !Range(0, originalLegsChance) || !Range(0, originalHelmetChance) ||
                !Range(0, animeMouthClosedChance))
                throw new InvalidDataException("Invalid appearance range.");
            Dictionary<string, int> Weights(Weight[] list)
            {
                if (list.Any(w => string.IsNullOrWhiteSpace(w.name) || w.weight < 0 || w.weight > 100000)
                    || list.Sum(w => (long)w.weight) > 1000000000)
                    throw new InvalidDataException("Invalid appearance weights.");
                return list.ToDictionary(w => w.name, w => w.weight, StringComparer.Ordinal);
            }
            skin = Weights(skinWeights);
            recipes = Weights(recipeWeights);
            excluded = new HashSet<string>(excludeRecipes, StringComparer.Ordinal);
            if (skipSlots == null || historicalExclude == null || historicalInclude == null || excludeAnimeEyeStyles == null ||
                excludeByRace == null || excludeByRace.Any(e => e == null || e.names == null))
                throw new InvalidDataException("Invalid appearance exclusions.");
            if (historicalSkin == null || historicalSkin.Length == 0 || historicalHairColors == null ||
                historicalHairColors.Length == 0 || historicalEyes == null || historicalEyes.Length == 0 ||
                historicalHairTints == null || historicalHairTints.Any(t => t == null || string.IsNullOrEmpty(t.name)) ||
                historicalStyles == null || historicalStyles.Any(s => s == null || !s.Valid) ||
                historicalStyles.Select(s => s.race).Distinct().Count() != historicalStyles.Length ||
                IndexCharacterCreator.StandardModels.Except(historicalStyles.Select(s => s.race)).Any() ||
                historicalOutfits == null || !historicalOutfits.Any(o => o?.role == "Formal" && string.IsNullOrEmpty(o.country)) ||
                historicalOutfits.Any(o => o == null || !o.Valid))
                throw new InvalidDataException("Invalid historical appearance settings.");
        }

        internal string HairTintFor(string recipe) => historicalHairTints.FirstOrDefault(t => t.name == recipe)?.color;

        internal int SkinWeight(string name) => name != null && skin.TryGetValue(name, out int weight) ? weight : 0;

        // Intermediate values blend both painted mouths on the resting face.
        internal float DrawAnimeMouthClosed() =>
            animeMouthClosedChance >= 1f || Random.value < animeMouthClosedChance ? 1f : 0f;

        internal float FilterAnimeEyeStyle(RandomAvatar profile, float value)
        {
            if (profile.RaceName != "Anime Female" || excludeAnimeEyeStyles.Length == 0) return value;
            var definitions = profile.raceData?.DNACollection?.dnaDictionary;
            if (definitions == null || !definitions.TryGetValue("eyeStyle", out var eye) || !eye.HasChoices ||
                !excludeAnimeEyeStyles.Contains(eye.choices[eye.GetChoiceIndex(value)])) return value;

            // Keep UMA's other DNA draws intact. Eye style values are not evenly spaced.
            var range = profile.RandomDna?.Find(d => d?.DnaName == "eyeStyle");
            if (range == null) return value;
            int first = eye.GetChoiceIndex(range.MinValue);
            int last = eye.GetChoiceIndex(range.MaxValue);
            var allowed = Enumerable.Range(first, last - first + 1)
                .Where(i => !excludeAnimeEyeStyles.Contains(eye.choices[i])).ToArray();
            return allowed.Length == 0 ? eye.defaultValue : eye.GetChoiceValue(allowed[Random.Range(0, allowed.Length)]);
        }

        internal bool Allows(UMAWardrobeRecipe item, string race)
        {
            if (excluded.Contains(item.name) || recipes.GetValueOrDefault(item.name, 1) == 0) return false;
            foreach (var rule in excludeByRace)
                if (race == rule.race && item.wardrobeSlot == rule.slot && (rule.names.Contains(item.name) ||
                    (!string.IsNullOrEmpty(rule.prefix) && item.name.StartsWith(rule.prefix, StringComparison.Ordinal))))
                    return false;
            return true;
        }

        internal UMAWardrobeRecipe Pick(List<UMAWardrobeRecipe> options)
        {
            // Preserve both order and the number of RNG draws for existing campaign seeds.
            if (recipes.Count == 0) return options[Random.Range(0, options.Count)];
            int total = options.Sum(item => recipes.GetValueOrDefault(item.name, 1));
            int roll = Random.Range(0, total);
            foreach (var item in options)
            {
                roll -= recipes.GetValueOrDefault(item.name, 1);
                if (roll < 0) return item;
            }
            throw new InvalidOperationException("No weighted wardrobe choice.");
        }
    }
}
