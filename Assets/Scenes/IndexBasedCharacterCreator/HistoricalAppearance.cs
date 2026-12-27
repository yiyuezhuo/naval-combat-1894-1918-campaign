using System;
using System.Collections.Generic;
using System.Linq;
using CoreUtils;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using Random = UnityEngine.Random;

namespace IndexedCharacters
{
    // Presets supply clothing as a unit. The wearer's identity and colouring
    // are generated separately so a uniform does not copy its original owner.
    public sealed class HistoricalAppearance
    {
        // A standalone Creator has no campaign constraints. Recruits use their
        // background and officers in an existing campaign use their current duty.
        public readonly struct Context
        {
            public readonly int year;
            public readonly Country country;
            public readonly IReadOnlyCollection<LeaderBackground> backgrounds;

            public Context(int year, Country country, IReadOnlyCollection<LeaderBackground> backgrounds)
            {
                this.year = year;
                this.country = country;
                this.backgrounds = backgrounds;
            }
        }

        [Serializable]
        internal sealed class Style
        {
            public string race;
            public string[] hair, presetHair, faces, brows, beards;
            public float baldChance, beardChance;
            public bool Valid => !string.IsNullOrWhiteSpace(race) && hair != null && presetHair != null &&
                faces != null && brows != null && beards != null &&
                baldChance is >= 0 and <= 1 && beardChance is >= 0 and <= 1;
        }

        [Serializable]
        internal sealed class Outfit
        {
            public string country, role;
            public int from, until;
            public bool keepHair;
            public string[] presets;
            public bool Valid => role is "Army" or "Navy" or "Sailor" or "Infantry" or "Formal" or "Civilian" &&
                (until == 0 || until >= from) && presets != null && presets.Length > 0 &&
                !presets.Any(string.IsNullOrWhiteSpace);
        }

        sealed class Template
        {
            public Outfit rule;
            public List<UMAWardrobeRecipe> clothes, hair;
            public bool bald;
        }

        sealed class Pool
        {
            public RandomAvatar profile;
            public Style style;
            public List<UMAWardrobeRecipe> faces, brows, beards;
            public readonly List<Template> templates = new();
        }

        readonly UMARandomizer[] profiles;
        readonly ISet<string> excluded;
        readonly Dictionary<string, Pool> pools = new(StringComparer.Ordinal);
        Dictionary<string, AvatarDefinition> presets;

        public HistoricalAppearance(UMARandomizer[] profiles, ISet<string> excluded)
        {
            this.profiles = profiles;
            this.excluded = excluded;
        }

        Pool BuildPool(string race)
        {
            var rules = AppearanceRules.Current;
            var index = UMAAssetIndexer.Instance;
            var model = index.GetRace(race);
            var style = rules.historicalStyles.Single(s => s.race == race);
            var all = index.GetAllAssets<UMAWardrobeRecipe>().Where(r => r && !r.disabled)
                .ToDictionary(r => r.name, StringComparer.Ordinal);
            UMAWardrobeRecipe Find(string id)
            {
                if (!all.TryGetValue(id, out var item) || excluded.Contains(id) ||
                    !CorrectedAppearance.Compatible(item, model) || !rules.Allows(item, race)) return null;
                return item;
            }
            List<UMAWardrobeRecipe> Choices(string[] ids, string slot) =>
                ids.Select(Find).Where(item => item && item.wardrobeSlot == slot).ToList();
            var pool = new Pool
            {
                style = style,
                profile = CorrectedAppearance.SettingsForRace(profiles, race).RandomAvatars.First(p => p.RaceName == race),
                faces = Choices(style.faces, "Face"),
                brows = Choices(style.brows, "Eyebrows"),
                beards = Choices(style.beards, "Beard")
            };
            var compatibility = WardrobeCompatibility.Current;
            presets ??= IndexCharacterCreator.HistoricalPresets();
            foreach (var rule in rules.historicalOutfits)
            foreach (var name in rule.presets)
            {
                if (!presets.TryGetValue(name, out var source) || source.Wardrobe == null) continue;
                bool male = race == "Human Male 3.0";
                bool uniform = rule.role is "Army" or "Navy" or "Sailor" or "Infantry";
                // Service uniforms have paired fits. Civilian templates use the original cut.
                if (!uniform && male != (source.RaceName == "Human Male 3.0")) continue;
                var clothes = new List<UMAWardrobeRecipe>();
                string originalHair = null;
                bool valid = true;
                foreach (var id in source.Wardrobe)
                {
                    if (!all.TryGetValue(id, out var original)) { valid = false; break; }
                    if (original.wardrobeSlot == "Hair") { originalHair = id; continue; }
                    if (original.wardrobeSlot is "Beard" or "Eyebrows" or "Face") continue;
                    var fit = !male && uniform ? id.Replace("Male_", "Female_") : id;
                    var item = Find(fit);
                    if (!item || item.wardrobeSlot != original.wardrobeSlot ||
                        clothes.Any(c => c.wardrobeSlot == item.wardrobeSlot || Conflicts(c, item)))
                    {
                        valid = false;
                        break;
                    }
                    clothes.Add(item);
                }
                if (!valid) continue;
                var chest = clothes.Find(c => c.wardrobeSlot == "Chest");
                var legs = clothes.Find(c => c.wardrobeSlot == "Legs");
                var hat = clothes.Find(c => c.wardrobeSlot == "Helmet");
                if (!chest || !clothes.Any(c => c.wardrobeSlot == "Feet") ||
                    (legs ? !compatibility.Allows(chest, legs) : chest.suppressWardrobeSlots?.Contains("Legs") != true)) continue;

                bool keep = rule.keepHair && (originalHair != null || male);
                var hair = Choices(keep ? style.presetHair : style.hair, "Hair");
                if (keep)
                {
                    // Regional hair ornaments and the Qing queue have specific companion meshes.
                    if (race == "Anime Female" && originalHair != null)
                        originalHair = originalHair.StartsWith("Human", StringComparison.Ordinal)
                            ? "Anime" + originalHair[5..] : originalHair.Replace("_Wardrobe", "Anime_Wardrobe");
                    hair.RemoveAll(h => h.name != originalHair);
                }
                hair.RemoveAll(h => (hat && !compatibility.Allows(h, hat)) || clothes.Any(c => Conflicts(h, c)));
                bool bald = male && (!keep || originalHair == null) && (!hat || compatibility.Allows(null, hat));
                if (hair.Count == 0 && !bald) continue;
                pool.templates.Add(new Template { rule = rule, clothes = clothes, hair = hair, bald = bald });
            }
            return pool;
        }

        static bool Conflicts(UMAWardrobeRecipe a, UMAWardrobeRecipe b) =>
            a.suppressWardrobeSlots?.Contains(b.wardrobeSlot) == true || b.suppressWardrobeSlots?.Contains(a.wardrobeSlot) == true;

        static Template Choose(Pool pool, Context context)
        {
            var options = pool.templates;
            int year = context.year;
            if (year > 0)
            {
                var backgrounds = context.backgrounds;
                bool navy = backgrounds == null || backgrounds.Count == 0 || backgrounds.Contains(LeaderBackground.Navy);
                bool army = backgrounds == null || backgrounds.Count == 0 || backgrounds.Contains(LeaderBackground.Army);
                string key = context.country.ToString();
                var period = options.Where(t => t.rule.from <= year && (t.rule.until == 0 || t.rule.until >= year)).ToList();
                options = period.Where(t => t.rule.country == key &&
                    (navy && t.rule.role == "Navy" || army && t.rule.role == "Army")).ToList();
                if (options.Count == 0)
                {
                    options = period.Where(t => t.rule.role == "Formal" && t.rule.country == key).ToList();
                    if (options.Count == 0)
                        options = period.Where(t => t.rule.role == "Formal" && string.IsNullOrEmpty(t.rule.country)).ToList();
                }
            }
            if (options.Count == 0) throw new InvalidOperationException("No complete historical outfit for " + pool.style.race);
            return options[Random.Range(0, options.Count)];
        }

        internal AvatarDefinition Draw(string race, Context context)
        {
            if (!pools.TryGetValue(race, out var pool)) pools.Add(race, pool = BuildPool(race));
            var template = Choose(pool, context);
            var outfit = new List<UMAWardrobeRecipe>(template.clothes);
            void Add(List<UMAWardrobeRecipe> options)
            {
                if (options.Count == 0) return;
                var item = AppearanceRules.Current.Pick(options);
                if (!outfit.Any(o => Conflicts(o, item))) outfit.Add(item);
            }
            if (!template.bald || Random.value >= pool.style.baldChance) Add(template.hair);
            Add(pool.faces);
            Add(pool.brows);
            if (Random.value < pool.style.beardChance) Add(pool.beards);
            var definition = new AvatarDefinition { RaceName = race, Wardrobe = outfit.Select(o => o.name).ToArray() };
            definition.SetDNA(CorrectedAppearance.DrawDna(pool.profile));
            definition.SetColors(Colors(pool.profile, outfit.Find(o => o.wardrobeSlot == "Hair")?.name));
            return definition;
        }

        OverlayColorData[] Colors(RandomAvatar profile, string hairstyle)
        {
            var rules = AppearanceRules.Current;
            var result = new List<OverlayColorData>();
            OverlayColorData Pick(string channel, string[] allowed, string preferred = null)
            {
                var table = profile.SharedColors.First(c => c.ColorName == channel).ColorTable;
                var choices = table.colors.Where(c => c != null && allowed.Contains(c.name)).ToArray();
                if (choices.Length == 0) throw new InvalidOperationException("No historical colors for " + channel);
                var match = channel == "Skin" ? CorrectedAppearance.DrawCorrectedSkin(choices)
                    : choices.FirstOrDefault(c => c.name == preferred);
                var color = (match ?? choices[Random.Range(0, choices.Length)]).Clone();
                color.name = channel;
                result.Add(color);
                return color;
            }
            Pick("Skin", rules.historicalSkin);
            var eyes = Pick("Eyes", rules.historicalEyes);
            if (profile.RaceName == "Anime Female")
            {
                // Keep the illustrated eye mask but borrow natural iris tints.
                // This profile has just one natural swatch and two red ones.
                var human = profiles.SelectMany(p => p.RandomAvatars).FirstOrDefault(p => p.RaceName == "Human Female 3.0");
                var tints = human?.SharedColors.FirstOrDefault(c => c.ColorName == "Eyes")?.ColorTable?.colors?
                    .Where(c => c != null && rules.historicalEyes.Contains(c.name)).ToArray();
                if (tints?.Length > 0) eyes.color = tints[Random.Range(0, tints.Length)].color;
            }
            else
            {
                var hair = Pick("Hair", rules.historicalHairColors, rules.HairTintFor(hairstyle));
                var brows = hair.Clone();
                brows.name = "Brows";
                var shade = hair.PropertyBlock?.GetProperty<UMAColorProperty>("_RootColor")?.Value ?? hair.color;
                shade.a = 1;
                brows.color = shade;
                result.Add(brows);
            }
            return result.ToArray();
        }

        public string Generate(string race, int seed, Context context = default)
        {
            var previous = Random.state;
            try
            {
                Random.InitState(seed);
                return Draw(race, context).ToCompressedString();
            }
            finally { Random.state = previous; }
        }
    }
}
