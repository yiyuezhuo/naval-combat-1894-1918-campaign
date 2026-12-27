using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.UIElements;

namespace IndexedCharacters
{
    public sealed partial class IndexCharacterCreator
    {
        void Refresh()
        {
            controls.Clear();
            foreach (var button in root.Q("tabs").Children().OfType<Button>())
                button.EnableInClassList("selected", button.name == section);
            switch (section)
            {
                case "Body": ShowDna(); break;
                case "Wardrobe": ShowWardrobe(); break;
                case "Colors": ShowColors(); break;
                case "Presets": ShowPresets(); break;
            }
        }

        static string Choose(VisualElement parent, string label, List<string> choices, string current, Action<string> select)
        {
            if (!choices.Contains(current)) current = choices[0];
            var field = new DropdownField(label, choices.Select(OptionName).ToList(), choices.IndexOf(current));
            field.RegisterValueChangedCallback(_ => select(choices[field.index]));
            parent.Add(field);
            return current;
        }

        UMARandomizer ActiveRandomSettings => CorrectedAppearance.SettingsForRace(randomProfiles, avatar.activeRace.name);
        RandomAvatar ActiveRandomProfile => ActiveRandomSettings?.RandomAvatars.First(d => d.RaceName == avatar.activeRace.name);
        bool showIncompatible;

        void RandomButton(string label, bool dna, bool clothes, bool colors, VisualElement parent = null)
        {
            if (ActiveRandomProfile == null) return;
            (parent ?? controls).Add(new Button(() => Run(() => {
                if (!randomizer.RandomizeSelective(avatar, false, dna, clothes, colors)) return;
                if (clothes)
                {
                    // UMA's profile draw is independent of the indexed outfit generator.
                    CheckDependent("Legs", ActiveRandomProfile);
                    CheckDependent("Helmet", ActiveRandomProfile);
                }
                if (dna && avatar.activeRace.name == "Anime Female")
                {
                    var setters = avatar.GetDNA();
                    var rules = AppearanceRules.Current;
                    if (setters.TryGetValue("eyeStyle", out var eye))
                        eye.Set(rules.FilterAnimeEyeStyle(ActiveRandomProfile, eye.Value));
                    if (setters.TryGetValue("mouthClosed", out var mouth))
                        mouth.Set(rules.DrawAnimeMouthClosed());
                }
                Rebuild();
            })) { text = label });
        }

        // Use UMA IDs so every language presents the same anatomical order.
        static readonly Dictionary<string, int> DnaDisplayOrder = new[]
        {
            "headSize", "headWidth", "Happy_DNA",
            "foreheadSize", "foreheadPosition", "browHeight", "BrowPosition",
            "eyeStyle", "eyeSize", "eyeAspect", "eyeSpacing", "EyePosition", "eyeDepth", "eyeTilt", "eyeRotation",
            "earsSize", "earsPosition", "earsRotation", "earsPitch", "earsYaw", "ElfEars",
            "noseSize", "noseWidth", "nosePosition", "nosePronounced", "noseInclination", "noseCurve", "noseBroken", "noseFlatten",
            "cheekSize", "cheekWidth", "cheekPosition", "cheekPronounced", "lowCheekPosition", "lowCheekPronounced",
            "mouthSize", "mouthWidth", "lipsSize", "mouthClosed",
            "lowerFaceTaper", "jawWidth", "jawsSize", "jawsPosition", "mandibleSize", "chinSize", "chinPosition", "chinPronounced",
            "neckThickness",
            "height", "bodyFitness", "shoulderWidth", "upperMuscle", "upperWeight",
            "chestSize", "breastSize", "breastWidth", "breastPosition", "breastOrientation", "breastCleavage",
            "armLength", "armWidth", "waist", "belly", "forearmLength", "forearmWidth",
            "gluteusSize", "handsSize", "lowerMuscle", "lowerWeight", "legsSize", "legSeparation", "feetSize", "feetHighHeels"
        }.Select((name, index) => (name, index)).ToDictionary(entry => entry.name, entry => entry.index, StringComparer.OrdinalIgnoreCase);

        void ShowDna()
        {
            if (ActiveRandomProfile != null)
            {
                var row = new VisualElement();
                row.AddToClassList("row");
                controls.Add(row);
                RandomButton(T("RandomBody"), true, false, false, row);
                row.Add(new Button(() => Run(() => RandomizeCorrected(body: true, colors: false))) { text = T("Corrected", T("RandomBody")) });
            }
            var dna = avatar.GetDNA();
            var groups = dna.Values
                .OrderBy(d => DnaDisplayOrder.TryGetValue(d.Name, out int index) ? index : int.MaxValue)
                .GroupBy(d => string.IsNullOrEmpty(d.Category) ? "Other" : d.Category)
                .ToList();
            if (groups.Count == 0) { controls.Add(new Label(T("NoDNA"))); return; }
            group = Choose(controls, T("Region"), groups.Select(g => g.Key).ToList(), group, value => { group = value; Refresh(); });
            var definitions = avatar.activeRace.data.useNewDNA ? avatar.activeRace.data.DNACollection?.dnaDictionary : null;
            foreach (var dnaValue in groups.Single(g => g.Key == group))
            {
                if (definitions != null && definitions.TryGetValue(dnaValue.Name, out var definition) && definition.HasChoices)
                {
                    var field = new DropdownField(OptionName(dnaValue.Name, definition.GetDisplayName()), definition.choices.Select(OptionName).ToList(), definition.GetChoiceIndex(dnaValue.Value))
                        { name = "dna-" + dnaValue.Name };
                    field.RegisterValueChangedCallback(e => {
                        avatar.SetDNA(dnaValue.Name, definition.GetChoiceValue(field.index));
                        avatar.ForceUpdate(true, false, false);
                    });
                    controls.Add(field);
                    continue;
                }
                var slider = new Slider(OptionName(dnaValue.Name), 0, 1) { value = dnaValue.Value, showInputField = true, name = "dna-" + dnaValue.Name };
                slider.RegisterValueChangedCallback(e => {
                    avatar.SetDNA(dnaValue.Name, e.newValue);
                    avatar.ForceUpdate(true, false, false);
                    // Some UMA DNA groups constrain their combined value.
                    var current = avatar.GetDNA();
                    foreach (var field in controls.Children().OfType<Slider>())
                        if (current.TryGetValue(field.name.Substring("dna-".Length), out var v)) field.SetValueWithoutNotify(v.Value);
                });
                controls.Add(slider);
            }
        }

        HistoricalAppearance historicalGenerator;

        void RandomizeAppearance(bool historical)
        {
            if (historical)
            {
                if (historicalGenerator == null)
                {
#if UNITY_EDITOR
                    BakeAppearanceTags();
#endif
                    historicalGenerator = new HistoricalAppearance(randomProfiles,
                        CorrectedAppearance.NonHistoricalExclusions(nonHistoricalRecipes));
                }
                LoadDefinition(historicalGenerator.Draw(avatar.activeRace.name, request?.context ?? default));
                return;
            }
            ApplyIndexedOutfit(IndexedOutfitCandidates(), corrected: true);
            RandomizeCorrected(body: true, colors: true);
        }

        void RandomizeCorrected(bool body, bool colors)
        {
            var profile = ActiveRandomProfile;
            if (body)
            {
                var setters = avatar.GetDNA();
                foreach (var value in CorrectedAppearance.DrawDna(profile).PreloadValues)
                    if (setters.TryGetValue(value.Name, out var setter)) setter.Set(value.Value);
            }
            if (colors)
            {
                var worn = avatar.WardrobeRecipes.Values.OfType<UMAWardrobeRecipe>()
                    .Concat(avatar.AdditiveRecipes.Values.SelectMany(group => group).OfType<UMAWardrobeRecipe>());
                foreach (var color in CorrectedAppearance.DrawColors(ActiveRandomSettings, profile, worn))
                    avatar.SetRawColor(color.Key, color.Value, false);
            }
            Rebuild();
        }

        List<UMAWardrobeRecipe> IndexedOutfitCandidates(ISet<string> excluded = null) =>
            CorrectedAppearance.Candidates(recipes, avatar.activeRace.data, excluded);

        void ApplyIndexedOutfit(List<UMAWardrobeRecipe> indexed, bool corrected)
        {
            var outfit = CorrectedAppearance.DrawIndexedOutfit(indexed, avatar.activeRace.name, corrected);
            avatar.ClearSlots();
            avatar.WardrobeCollections.Clear();
            foreach (var item in outfit) avatar.SetSlot(item);
        }

        bool FitsCurrentOutfit(UMATextRecipe item)
        {
            string parentSlot = WardrobeCompatibility.ParentSlot(item.wardrobeSlot);
            if (parentSlot == null) return true;
            avatar.WardrobeRecipes.TryGetValue(parentSlot, out var parent);
            return WardrobeCompatibility.Current.Allows(parent, item);
        }

        void CheckDependent(string dependent, RandomAvatar profile = null)
        {
            avatar.WardrobeRecipes.TryGetValue(dependent, out var item);
            bool invalid = item && !FitsCurrentOutfit(item);
            if (profile == null || !profile.GetRandomSlots().TryGetValue(dependent, out var pool))
            {
                if (invalid) avatar.ClearSlot(dependent);
                return;
            }
            // Keep UMA's race filter, slot weights and empty choices in the normal draw.
            bool Eligible(RandomWardrobeSlot slot)
            {
                if (slot.Chance <= 0) return false;
                if (!slot.WardrobeSlot) return true;
                var recipe = UMAAssetIndexer.ResolveRuntimeWardrobe(slot.WardrobeSlot);
                return recipe && !recipe.disabled && (recipe.compatibleRaces == null || recipe.compatibleRaces.Count == 0 ||
                    recipe.compatibleRaces.Contains(avatar.activeRace.name)) && FitsCurrentOutfit(recipe);
            }
            pool.RemoveAll(s => !Eligible(s));
            avatar.WardrobeRecipes.TryGetValue(WardrobeCompatibility.ParentSlot(dependent), out var parent);
            var originals = WardrobeCompatibility.Current.OriginalPool(parent, pool, s => s.WardrobeSlot);
            if (!invalid && originals == null) return;
            var replacement = randomizer.GetRandomWardrobe(originals ?? pool)?.WardrobeSlot;
            if (replacement == item) return;
            avatar.ClearSlot(dependent);
            if (replacement) avatar.SetSlot(replacement);
        }

        void ChangeWardrobeItem(UMAWardrobeRecipe item)
        {
            if (!item) avatar.ClearSlot(slot);
            else if (!avatar.SetSlot(item)) return;
            if (!showIncompatible)
            {
                if (slot == "Hair") CheckDependent("Helmet");
                if (slot == "Chest") CheckDependent("Legs");
            }
            Rebuild();
        }

        void ShowWardrobe()
        {
            var model = avatar.activeRace.data;
            var available = recipes.Where(r => CorrectedAppearance.Compatible(r, model)).OrderBy(r => r.DisplayValue).ThenBy(r => r.name).ToList();
            var actions = new VisualElement();
            actions.AddToClassList("row");
            controls.Add(actions);
            RandomButton(T("RandomProfile"), false, true, false, actions);
            var indexed = IndexedOutfitCandidates();
            void OutfitButton(string caption, string hint, bool corrected)
            {
                var button = new Button(() => Run(() => {
                    ApplyIndexedOutfit(indexed, corrected);
                    Rebuild();
                })) { text = caption, tooltip = hint };
                button.SetEnabled(indexed.Count > 0);
                actions.Add(button);
            }
            OutfitButton(T("RandomIndex"), T("IndexHint"), false);
            OutfitButton(T("RandomOutfit"), T("OutfitHint"), true);
            var slots = model.wardrobeSlots.Where(s => available.Any(r => r.wardrobeSlot == s) || avatar.WardrobeRecipes.ContainsKey(s)).Distinct().ToList();
            if (slots.Count == 0) { controls.Add(new Label(T("NoClothes"))); return; }
            slot = Choose(controls, T("Slot"), slots, slot, value => { slot = value; Refresh(); });
            if (!EditingMetadata)
            {
                var toggle = new Toggle(T("ShowIncompatible")) { name = "showIncompatible", value = showIncompatible };
                toggle.RegisterValueChangedCallback(e => { showIncompatible = e.newValue; Refresh(); });
                controls.Add(toggle);
            }
            avatar.WardrobeRecipes.TryGetValue(slot, out var worn);
            var tiles = Tiles();
            if (!EditingMetadata) Tile(tiles, null, T("None"), null, null, worn == null, () => ChangeWardrobeItem(null));
            foreach (var item in available.Where(r => r.wardrobeSlot == slot))
            {
                if (!EditingMetadata && !showIncompatible && !FitsCurrentOutfit(item)) continue;
                string name = string.IsNullOrWhiteSpace(item.DisplayValue) ? item.name : item.DisplayValue;
                Tile(tiles, item, name, item.GetWardrobeRecipeThumbFor(model.raceName), null, worn == item, () => ChangeWardrobeItem(item));
            }
            actions.SetEnabled(!EditingMetadata);
        }

        VisualElement Tiles()
        {
            var tiles = new VisualElement();
            tiles.AddToClassList("tiles");
            controls.Add(tiles);
            return tiles;
        }

        void Tile(VisualElement container, UnityEngine.Object asset, string label, Sprite sprite, Texture texture, bool selected, Action action)
        {
            var button = new Button { tooltip = label };
            button.EnableInClassList("selected", selected);
            if (sprite != null || texture != null)
            {
                var image = new Image { scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
                if (sprite != null) image.sprite = sprite; else image.image = texture;
                button.Add(image);
            }
            button.Add(new Label(label) { pickingMode = PickingMode.Ignore });
#if UNITY_EDITOR
            if (EditingMetadata && asset)
            {
                UpdateMetadataBadges(button, asset);
                action = () => InspectAsset(asset, button);
            }
#endif
            button.clicked += () => Run(action);
            container.Add(button);
        }

        void ShowPresets()
        {
            if (ActiveRandomProfile != null)
            {
                var row = new VisualElement();
                row.AddToClassList("row");
                controls.Add(row);
                row.Add(new Button(() => Run(() => RandomizeAppearance(historical: false))) { text = T("RandomAppearance") });
                row.Add(new Button(() => Run(() => RandomizeAppearance(historical: true))) { text = T("RandomAppearanceHistorically") });
            }
            var tiles = Tiles();
            foreach (var p in presets.Where(p => p != null && (string.IsNullOrEmpty(p.Definition.RaceName) || HasModel(p.Definition.RaceName))))
            {
                Tile(tiles, p, p.name, null, p.Icon, false, () => {
                    foreach (string recipe in p.Definition.Wardrobe ?? Array.Empty<string>())
                        if (UMAAssetIndexer.Instance.GetRecipe(recipe, false) == null)
                            throw new InvalidOperationException(T("PresetError", recipe));
                    if (p.Definition.RaceName != avatar.activeRace.name)
                        drafts[avatar.activeRace.name] = avatar.GetAvatarDefinition(true, true);
                    p.ApplyTo(avatar, false);
                    SelectModel(avatar.activeRace.name);
                    Rebuild();
                });
            }
        }

        void ShowColors()
        {
            var profile = ActiveRandomProfile;
            if (profile != null)
            {
                var actions = new VisualElement();
                actions.AddToClassList("row");
                controls.Add(actions);
                RandomButton(T("RandomColors"), false, false, true, actions);
                actions.Add(new Button(() => Run(() => RandomizeCorrected(body: false, colors: true))) { text = T("Corrected", T("RandomColors")) });
            }
            var names = avatar.characterColors.Colors.Where(c => c != null && !string.IsNullOrEmpty(c.name))
                .Select(c => c.name).Distinct().OrderBy(n => n).ToList();
            var profileColors = (profile ?? randomProfiles.FirstOrDefault(p => p != null)?.RandomAvatars.FirstOrDefault())?.SharedColors ?? new List<RandomColors>();
            foreach (var part in profileColors.Select(c => c.ColorName).Concat(names).Distinct())
            {
                var palette = avatar.activeRace.data.GetColorTable(part);
                if (palette?.colors == null || palette.colors.Length == 0)
                    palette = profileColors.FirstOrDefault(c => c.ColorName == part)?.ColorTable;
                if (palette?.colors == null || palette.colors.Length == 0) continue;
                var swatches = new VisualElement();
                swatches.AddToClassList("palette-row");
                controls.Add(swatches);
                swatches.Add(new Label(OptionName(part)));
                foreach (var entry in palette.colors.Where(c => c != null))
                {
                    var swatch = new Button(() => Run(() => {
                        avatar.SetRawColor(part, entry, true);
                        colorName = part;
                        Refresh();
                    })) { tooltip = entry.name };
                    swatch.AddToClassList("swatch");
                    swatch.style.backgroundColor = PreviewColor(entry);
                    swatches.Add(swatch);
                }
            }
            if (names.Count == 0) { controls.Add(new Label(T("NoColors"))); return; }
            if (!names.Contains(colorName)) colorName = names.Contains("Skin") ? "Skin" : names[0];
            var parts = new VisualElement();
            parts.AddToClassList("row");
            controls.Add(parts);
            VisualElement selectedSample = null;
            foreach (string part in names)
            {
                var button = new Button(() => { colorName = part; Refresh(); });
                button.EnableInClassList("selected", part == colorName);
                button.AddToClassList("color-part");
                var sample = new VisualElement { pickingMode = PickingMode.Ignore };
                sample.AddToClassList("part-sample");
                sample.style.backgroundColor = PreviewColor(avatar.GetColor(part));
                button.Add(sample);
                button.Add(new Label(OptionName(part)) { pickingMode = PickingMode.Ignore });
                parts.Add(button);
                if (part == colorName) selectedSample = sample;
            }
            var color = avatar.GetColor(colorName).Clone();
            void Apply()
            {
                avatar.SetRawColor(colorName, color, true);
                selectedSample.style.backgroundColor = PreviewColor(avatar.GetColor(colorName));
            }
            for (int i = 0; i < color.channelCount; i++)
            {
                int channel = i;
                ColorField(T("Channel", i + 1), color.channelMask[i], v => { color.channelMask[channel] = v; Apply(); });
                ColorField(T("Additive", i + 1), color.channelAdditiveMask[i], v => { color.channelAdditiveMask[channel] = v; Apply(); });
            }
            if (!color.HasProperties) return;
            foreach (var property in color.PropertyBlock.shaderProperties)
            {
                if (property is UMAColorProperty c) ColorField(c.name, c.Value, v => { c.Value = v; Apply(); });
                else if (property is UMAFloatProperty f) Number(f.name, f.Value, v => { f.Value = v; Apply(); });
                else if (property is UMAIntProperty n) Number(n.name, n.Value, v => { n.Value = Mathf.RoundToInt(v); Apply(); });
                else if (property is UMAVectorProperty vector)
                    for (int i = 0; i < 4; i++)
                    {
                        int axis = i;
                        Number(vector.name + " " + "XYZW"[i], vector.Value[i], v => {
                            var changed = vector.Value; changed[axis] = v; vector.Value = changed; Apply();
                        });
                    }
            }
        }

        static Color PreviewColor(OverlayColorData color)
        {
            // UMA palettes can carry a display swatch even when the tint channel is white.
            if (color.displayColor != Color.white) return color.displayColor;
            var tint = color.color;
            if (color.HasProperties)
                foreach (var property in color.PropertyBlock.shaderProperties)
                    if (property is UMAColorProperty c && (c.name == "_Base_Color" || c.name == "_BaseColor"))
                        return tint * c.Value;
            return tint;
        }

        void Number(string label, float value, Action<float> apply)
        {
            var field = new FloatField(label) { value = value, isDelayed = true };
            field.RegisterValueChangedCallback(e => { if (float.IsFinite(e.newValue)) apply(e.newValue); });
            controls.Add(field);
        }

        void ColorField(string label, Color value, Action<Color> apply)
        {
            var field = new TextField(label) { value = ColorUtility.ToHtmlStringRGBA(value), isDelayed = true, tooltip = "RRGGBBAA" };
            var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
            swatch.style.width = 24; swatch.style.backgroundColor = value;
            field.Add(swatch);
            field.RegisterValueChangedCallback(e => {
                if (ColorUtility.TryParseHtmlString("#" + e.newValue.Trim().TrimStart('#'), out var parsed))
                {
                    swatch.style.backgroundColor = parsed;
                    apply(parsed);
                }
                else { field.SetValueWithoutNotify(e.previousValue); SetStatus("ColorError"); }
            });
            controls.Add(field);
        }
    }
}
