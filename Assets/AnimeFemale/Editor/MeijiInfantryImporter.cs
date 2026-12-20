using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
#if UMA_ADDRESSABLES
using UnityEditor.AddressableAssets;
#endif

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Meiji Infantry Samples")]
    public static void ImportMeijiInfantry()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        var navy = Texture(Folder + "MeijiFabric.png");
        var summer = Texture(Folder + "MeijiSummerFabric.png");
        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "British Redcoat A.asset");
        var index = UMAAssetIndexer.Instance;
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        UMAWardrobeRecipe Piece(string key, string label, string category, Texture2D atlas,
            string sharedSlot = null, string coverage = null)
        {
            var id = "Meiji" + key;
            var shader = category == "Hair" ? "UMA/Anime Hair" : "UMA/Illustrated Fabric";
            SlotData part;
            if (sharedSlot == null)
                part = Part(id, shader, atlas);
            else
            {
                part = new SlotData(AssetDatabase.LoadAssetAtPath<SlotDataAsset>(Folder + WardrobeRecipeNames.PartId(sharedSlot) + "_slot.asset"));
                part.AddOverlay(new OverlayData(FabricOverlay(id, shader, atlas)));
            }

            var recipe = WardrobePiece(id, "Meiji " + label, category, part);
            if (coverage != null)
            {
                // Same fitted jacket, waistband and ankle last as the Redcoat patterns.
                var previous = ExistingPiece(coverage);
                recipe.MeshHideAssets = new List<MeshHideAsset>(previous.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(previous.suppressWardrobeSlots);
            }
            if (category == "Helmet")
            {
                FemaleNavalOfficerUniformImporter.ConfigureCap(part.asset);
                recipe.compatibleRaces.Add(Human);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Folder + id + "Preview.png");
                if (sprite)
                    recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, sprite)).ToList();
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var tunic = Piece("Tunic", "Field Tunic", "Chest", navy, coverage: "RedcoatTunic");
        var white = Piece("SummerTunic", "Summer Tunic", "Chest", summer, coverage: "RedcoatTunic");
        var waist = Piece("Waist", "Waist-Length Tunic", "Chest", navy, coverage: "RedcoatTunicWaist");
        var whiteWaist = Piece("SummerWaist", "Summer Waist-Length Tunic", "Chest", summer,
            "MeijiWaist", "RedcoatTunicWaist");
        var skirt = Piece("Skirt", "Pleated Skirt", "Legs", navy, coverage: "RedcoatSkirt");
        var whiteSkirt = Piece("SummerSkirt", "Summer Pleated Skirt", "Legs", summer, "MeijiSkirt", "RedcoatSkirt");
        var hakama = Piece("Hakama", "Hakama Skirt", "Legs", navy, coverage: "RedcoatSkirt");
        var blueHakama = Piece("SummerHakama", "Summer Hakama Skirt", "Legs", summer, "MeijiHakama", "RedcoatSkirt");
        var boots = Piece("Boots", "Ankle Boots", "Feet", navy, "RedcoatBoots", "RedcoatBoots");
        var tall = Piece("TallBoots", "Calf Boots", "Feet", navy);
        tall.MeshHideAssets = new[] { Body + "1004", "GalleryCamelliaHosiery", "RedcoatHosiery" }
            .Select(WardrobeRecipeNames.PartId)
            .Select(slot => CoveredSurface("MeijiBootsOver" + slot, index.GetAsset<SlotDataAsset>(slot),
                p => p.z < .331f)).ToList();
        var cap = Piece("Kepi", "Star Cap", "Helmet", navy);
        var hair = Piece("Bob", "Dark Brown Bob", "Hair", Texture(Folder + "GalleryPoppyHairColor.png"), "Gallery3Hair");
        var socks = ExistingPiece("RedcoatHosiery");
        var tights = ExistingPiece("GalleryCamelliaHosiery");

        void Preset(string variant, UMAWardrobeRecipe jacket, UMAWardrobeRecipe bottom,
            UMAWardrobeRecipe legwear, UMAWardrobeRecipe shoes)
        {
            var preset = Asset<UMAPreset>("Meiji Infantry " + variant);
            var definition = source.Definition;
            definition.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(117, 70, 49, 255)), 0) }
            }};
            var pieces = new List<UMAWardrobeRecipe> { jacket, bottom, hair, legwear, shoes, cap };
            if (legwear == socks) pieces.Add(WhiteUnderlayer());
            preset.WardrobeRecipes = pieces.ToArray();
            definition.Wardrobe = preset.WardrobeRecipes.Select(r => r.name).ToArray();
            preset.Definition = definition;
            preset.Icon = Texture(Folder + "Meiji" + variant.Replace(" ", "") + "Portrait.png");
            EditorUtility.SetDirty(preset);
            RegisterPreset(preset);
        }

        Preset("A", tunic, skirt, tights, boots);
        Preset("Summer A", white, whiteSkirt, socks, boots);
        Preset("B", waist, hakama, tights, tall);
        Preset("Summer B", whiteWaist, blueHakama, socks, tall);

        SaveUniformEntries(index, dependencies);
    }

    static void SaveUniformEntries(UMAAssetIndexer index, IEnumerable<(string slot, string overlay, string recipe)> dependencies)
    {
#if UMA_ADDRESSABLES
        // Shared slots retain all their original wardrobe labels.
        var settings = AddressableAssetSettingsDefaultObject.Settings;
        var group = settings.FindGroup("UMA_SharedItems");
        void Label(Type type, string id, string recipe)
        {
            var item = index.GetAssetItem(type, id) ?? throw new InvalidOperationException(id);
            var labels = (item.AddressableLabels ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Concat(new[] { recipe, "UMA_Base", "UMA_Default" }).Distinct().ToList();
            item.IsAddressable = true;
            item.AddressableGroup = group.name;
            item.AddressableLabels = string.Join(";", labels) + ";";
            UMAAddressablesSupport.Instance.AddItemToSharedGroup(item._Guid, item.AddressableAddress, labels, group);
        }
        foreach (var (slot, overlay, recipe) in dependencies)
        {
            Label(typeof(SlotDataAsset), slot, recipe);
            Label(typeof(OverlayDataAsset), overlay, recipe);
        }
        EditorUtility.SetDirty(group);
        EditorUtility.SetDirty(settings);
#endif
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }
}
