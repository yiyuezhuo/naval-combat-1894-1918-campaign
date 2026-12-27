using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using Random = UnityEngine.Random;

namespace IndexedCharacters
{
    public static class CorrectedAppearance
    {
        public const string NonHistoricalLabel = "non-historically";

#if UNITY_EDITOR
        // Bake names into the scene copies since AssetDatabase labels aren't available in players.
        public static string[] NonHistoricalRecipeNames() =>
            UnityEditor.AssetDatabase.FindAssets("t:UMAWardrobeRecipe l:" + NonHistoricalLabel)
                .Select(UnityEditor.AssetDatabase.GUIDToAssetPath)
                .Select(UnityEditor.AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>)
                .Where(recipe => recipe).Select(recipe => recipe.name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
#endif

        public static HashSet<string> NonHistoricalExclusions(IEnumerable<string> projectRecipes)
        {
            var excluded = new HashSet<string>(projectRecipes, StringComparer.Ordinal);
            excluded.UnionWith(WardrobeMods.NonHistoricalRecipes);
            excluded.UnionWith(AppearanceRules.Current.historicalExclude);
            excluded.ExceptWith(AppearanceRules.Current.historicalInclude);
            return excluded;
        }

        internal static UMARandomizer SettingsForRace(IEnumerable<UMARandomizer> profiles, string race) =>
            profiles.FirstOrDefault(p => p != null && p.RandomAvatars.Any(entry => entry.RaceName == race));

        public static Func<string, int, string> CreateGenerator(params UMARandomizer[] profiles) =>
            CreateGenerator(profiles, null);

        public static Func<string, int, string> CreateGenerator(UMARandomizer[] profiles, ISet<string> excludedRecipes)
        {
            if (excludedRecipes != null)
            {
                var historical = new HistoricalAppearance(profiles, excludedRecipes);
                return (race, seed) => historical.Generate(race, seed);
            }
            var candidates = new Dictionary<string, List<UMAWardrobeRecipe>>();
            return (race, seed) =>
            {
                var settings = SettingsForRace(profiles, race) ?? throw new InvalidOperationException("Missing appearance profile for " + race);
                var profile = settings.RandomAvatars.First(p => p.RaceName == race);
                if (!candidates.TryGetValue(race, out var pool))
                {
                    var index = UMAAssetIndexer.Instance;
                    pool = Candidates(index.GetAllAssets<UMAWardrobeRecipe>(), index.GetRace(race));
                    candidates.Add(race, pool);
                }
                var previous = Random.state;
                try
                {
                    Random.InitState(seed);
                    var outfit = DrawIndexedOutfit(pool, race, true);
                    var definition = new AvatarDefinition { RaceName = race, Wardrobe = outfit.Select(r => r.name).ToArray() };
                    definition.SetDNA(DrawDna(profile));
                    var colors = DrawColors(settings, profile, outfit).Select(pair =>
                    {
                        var value = pair.Value.Clone();
                        value.name = pair.Key;
                        return value;
                    }).ToArray();
                    definition.SetColors(colors);
                    return definition.ToCompressedString();
                }
                finally { Random.state = previous; }
            };
        }

        internal static UMAPredefinedDNA DrawDna(RandomAvatar profile)
        {
            var rules = AppearanceRules.Current;
            if (profile.RaceName == "Anime Female")
            {
                var generated = profile.GetRandomDNA();
                var eye = generated.PreloadValues.Find(d => d.Name == "eyeStyle");
                if (eye != null) eye.Value = rules.FilterAnimeEyeStyle(profile, eye.Value);
                generated.AddDNA("mouthClosed", rules.DrawAnimeMouthClosed());
                return generated;
            }
            var dna = new UMAPredefinedDNA();
            if (profile.RandomDna != null)
            {
                foreach (var entry in profile.RandomDna)
                {
                    if (entry == null || entry.DnaName == "height" || entry.DnaName == "headSize") continue;
                    dna.AddDNA(entry.DnaName, Random.Range(rules.dnaMin, rules.dnaMax));
                }
            }
            dna.AddDNA("height", Random.Range(rules.heightMin, rules.heightMax));
            dna.AddDNA("headSize", Random.Range(rules.headSizeMin, rules.headSizeMax));
            return dna;
        }

        internal static Dictionary<string, OverlayColorData> DrawColors(UMARandomizer settings, RandomAvatar profile,
            IEnumerable<UMAWardrobeRecipe> outfit)
        {
            var result = new Dictionary<string, OverlayColorData>();
            void Draw(List<RandomColors> entries)
            {
                if (entries == null) return;
                foreach (var entry in entries)
                {
                    var colors = entry?.ColorTable?.colors?.Where(c => c != null).ToArray();
                    if (colors?.Length > 0) result[entry.ColorName] = colors[Random.Range(0, colors.Length)];
                }
            }
            if (settings.useGlobalColors) Draw(settings.Global.SharedColors);
            Draw(profile.SharedColors);
            var worn = outfit.ToHashSet();
            foreach (var slot in profile.RandomWardrobeSlots)
                if (slot?.WardrobeSlot != null && worn.Contains(slot.WardrobeSlot)) Draw(slot.Colors);
            if (profile.RaceName != "Anime Female")
            {
                var skin = DrawCorrectedSkin(profile.SharedColors?.FirstOrDefault(c => c.ColorName == "Skin")?.ColorTable?.colors);
                if (skin != null) result["Skin"] = skin;
            }
            return result;
        }

        internal static List<UMAWardrobeRecipe> Candidates(IEnumerable<UMAWardrobeRecipe> recipes, RaceData race,
            ISet<string> excludedRecipes = null) =>
            recipes.Where(r => r != null && !r.disabled && r.wardrobeSlot != "None" &&
                excludedRecipes?.Contains(r.name) != true && Compatible(r, race))
                .Distinct().OrderBy(r => r.name, StringComparer.Ordinal).ToList();

        internal static bool Compatible(UMAWardrobeRecipe item, RaceData model) =>
            model.wardrobeSlots.Contains(item.wardrobeSlot) &&
            (model.raceName != "Anime Female" || item.wardrobeSlot != "Hair" || item.compatibleRaces.Contains(model.raceName)) && (item.compatibleRaces.Count == 0 ||
            item.compatibleRaces.Contains(model.raceName) || item.compatibleRaces.Any(model.IsCrossCompatibleWith));

        static int SkinWeight(OverlayColorData entry) => AppearanceRules.Current.SkinWeight(entry?.name);

        internal static OverlayColorData DrawCorrectedSkin(OverlayColorData[] colors)
        {
            int total = colors?.Sum(SkinWeight) ?? 0;
            if (total == 0) return null;
            int roll = UnityEngine.Random.Range(0, total);
            foreach (var entry in colors)
            {
                roll -= SkinWeight(entry);
                if (roll < 0) return entry;
            }
            return null;
        }

        internal static List<UMAWardrobeRecipe> DrawIndexedOutfit(List<UMAWardrobeRecipe> indexed, string race, bool corrected)
        {
            var rules = AppearanceRules.Current;
            var pools = indexed.Where(r => !corrected || rules.Allows(r, race))
                .GroupBy(r => r.wardrobeSlot).ToDictionary(g => g.Key, g => g.ToList());
            var outfit = new List<UMAWardrobeRecipe>();
            var compatibility = WardrobeCompatibility.Current;
            UMAWardrobeRecipe Pick(List<UMAWardrobeRecipe> options) =>
                corrected ? rules.Pick(options) : options[Random.Range(0, options.Count)];

            if (corrected)
            {
                foreach (var slot in rules.skipSlots) pools.Remove(slot);
                UMAWardrobeRecipe chest = null;
                if (pools.TryGetValue("Chest", out var tops))
                {
                    chest = Pick(tops);
                    outfit.Add(chest);
                    pools.Remove("Chest");
                    if (chest.suppressWardrobeSlots != null)
                        foreach (var suppressed in chest.suppressWardrobeSlots) pools.Remove(suppressed);
                }
                bool coversLegs = chest?.suppressWardrobeSlots?.Contains("Legs") == true;
                if (!coversLegs || Random.value < rules.skipSocksChance) pools.Remove("Socks");
            }

            // Keep the existing draw order unless a dependent slot precedes its parent.
            void Draw(string slot)
            {
                if (!pools.Remove(slot, out var options)) return;
                string parentSlot = WardrobeCompatibility.ParentSlot(slot);
                if (parentSlot != null)
                {
                    Draw(parentSlot);
                    var parent = outfit.Find(r => r.wardrobeSlot == parentSlot);
                    options.RemoveAll(item => !compatibility.Allows(parent, item));
                    options = compatibility.OriginalPool(parent, options, r => r) ?? options;
                }
                if (options.Count > 0) outfit.Add(Pick(options));
            }
            foreach (var slot in pools.Keys.ToArray()) Draw(slot);
            return outfit;
        }

    }
}
