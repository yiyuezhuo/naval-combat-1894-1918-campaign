using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    const string ConradSource = "Assets/ImportedWardrobe/ArmyCommand/";

    [MenuItem("UMA/Export Austrian General Cap Source")]
    public static void ExportAustrianCap()
    {
        var cap = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(ConradSource + "Patterns/ArmyCommandFeldkappeFemale_slot.asset");
        Directory.CreateDirectory(".artifacts/austria");
        File.WriteAllText(".artifacts/austria/cap.json", JsonUtility.ToJson(cap.meshData));
    }

    [MenuItem("UMA/Import Austro-Hungarian General Samples")]
    public static void ImportAustrianGeneral()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "AustrianGeneral";
        const string collection = "Austro-Hungarian General ";
        var index = UMAAssetIndexer.Instance;
        var atlas = Texture(Folder + prefix + "Fabric.png");
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        UMAWardrobeRecipe Piece(string key, string label, string category, string coverage = null)
        {
            string id = prefix + key;
            const string shader = "UMA/Illustrated Fabric";
            SlotData part;
            if (category is "Socks" or "Hair")
            {
                // These are palette variants. Keep the shared mesh and all its existing labels.
                string slot = WardrobeRecipeNames.PartId(category == "Hair" ? "JapaneseSailorBob" : coverage);
                part = new SlotData(AssetDatabase.LoadAssetAtPath<SlotDataAsset>(Folder + slot + "_slot.asset"));
                var overlay = category == "Hair"
                    ? FabricOverlay(id, "UMA/Anime Hair", Texture(Folder + prefix + "HairColor.png"))
                    : FabricOverlay(id, shader, atlas);
                part.AddOverlay(new OverlayData(overlay));
            }
            else
                part = Part(id, shader, category == "Helmet" ? Texture(ConradSource + "Conrad/Cloth.png") : atlas);

            var recipe = WardrobePiece(id, label, category, part);
            if (coverage != null)
            {
                var original = ExistingPiece(coverage);
                recipe.MeshHideAssets = new List<MeshHideAsset>(original.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(original.suppressWardrobeSlots);
            }
            if (category == "Helmet")
            {
                FemaleNavalOfficerUniformImporter.ConfigureCap(part.asset, officerCap: true);
                recipe.compatibleRaces.Add(Human);
                var icon = AssetDatabase.LoadAssetAtPath<Sprite>(PreviewPath(recipe));
                if (icon)
                    recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, icon)).ToList();
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var tunic = Piece("Tunic", collection + "Short Tunic", "Chest", "RedcoatTunic");
        var skirt = Piece("Skirt", collection + "Box Pleat Skirt", "Legs", "RedcoatSkirt");
        var dress = Piece("Dress", collection + "Coat Dress", "Chest", "RedcoatDress");
        var cap = Piece("Cap", collection + "Low Feldkappe", "Helmet");
        var tights = Piece("Tights", "Charcoal Opaque Tights", "Socks", "GalleryCamelliaHosiery");
        var hair = Piece("Bob", "Ash Blonde Side-Part Bob", "Hair");
        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "British Redcoat A.asset");

        void Preset(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var def = source.Definition;
            var dna = def.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura);
            dna["eyeSize"] = .50f;
            dna["eyeAspect"] = .49f;
            dna["eyeTilt"] = .61f;
            dna["lowerFaceTaper"] = .62f;
            dna["chinSize"] = .43f;
            dna["headSize"] = .74f;
            dna["height"] = .40f;
            dna["shoulderWidth"] = .34f;
            dna["waist"] = .24f;
            dna["armLength"] = .215f;
            def.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            def.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(108, 144, 171, 255)), 0) }
            }};
            def.Wardrobe = pieces.Select(r => r.name).ToArray();
            var preset = Asset<UMAPreset>(collection + variant);
            preset.WardrobeRecipes = pieces;
            preset.Definition = def;
            preset.Icon = Texture(Folder + prefix + variant + "Portrait.png");
            RegisterPreset(preset);
        }

        Preset("A", tunic, skirt, hair, tights, ExistingPiece("RedcoatBoots"), cap);
        Preset("B", dress, hair, ExistingPiece("RussianAdmiralTights"), ExistingPiece("RussianAdmiralTallBoots"), cap);
        SaveUniformEntries(index, dependencies);
    }
}
