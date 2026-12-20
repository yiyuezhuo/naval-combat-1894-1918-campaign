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
    const string MarshalSource = "Assets/ImportedWardrobe/ArmyCommand/";

    [MenuItem("UMA/Export Meiji Marshal Sources")]
    public static void ExportMeijiMarshalSources()
    {
        var cap = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(MarshalSource + "Patterns/ArmyCommandPlumedKepiFemale_slot.asset");
        Directory.CreateDirectory(".artifacts/marshal");
        File.WriteAllText(".artifacts/marshal/cap.json", JsonUtility.ToJson(cap.meshData));
        var trousers = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(
            "Assets/ImportedWardrobe/PeriodInfantry/Patterns/PeriodInfantryStraightFemale_slot.asset");
        File.WriteAllText(".artifacts/marshal/breeches.json", JsonUtility.ToJson(trousers.meshData));
    }

    [MenuItem("UMA/Import Meiji Marshal Samples")]
    public static void ImportMeijiMarshal()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "MeijiMarshal";
        const string collection = "Meiji Marshal ";
        var index = UMAAssetIndexer.Instance;
        var atlas = Texture(Folder + prefix + "Fabric.png");
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        UMAWardrobeRecipe Piece(string key, string label, string category, string coverage = null)
        {
            string id = prefix + key;
            var fabric = category switch
            {
                "Hair" => Texture(Folder + prefix + "HairColor.png"),
                "Helmet" => Texture(MarshalSource + "Oyama/Cloth.png"),
                _ => atlas
            };
            var part = Part(id, category == "Hair" ? "UMA/Anime Hair" : "UMA/Illustrated Fabric", fabric);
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

        var coat = Piece("Tailcoat", collection + "Tailcoat", "Chest", "RedcoatTunic");
        var trousers = Piece("Breeches", "Ivory Riding Breeches", "Legs");
        trousers.suppressWardrobeSlots = new List<string> { "BottomUnderlayer" };
        trousers.MeshHideAssets = new List<MeshHideAsset> {
            CoveredSurface(prefix + "BreechesCoverage", index.GetAsset<SlotDataAsset>(Body + "1004"),
                p => p.z > .55f && p.z < 1.26f)
        };
        var wrap = Piece("Furisode", collection + "Furisode", "Chest", "RedcoatDress");
        var bell = Piece("BellDress", collection + "Petal Dress", "Chest", "RedcoatDress");
        var cap = Piece("Cap", collection + "Plumed Kepi", "Helmet");
        var tilt = Piece("TiltCap", collection + "Tilted Kepi", "Helmet");
        var ponytail = Piece("Ponytail", "Ebony High Ponytail", "Hair");
        var bun = Piece("Bun", "Gold Hairpin Chignon", "Hair");
        var bob = Piece("Bob", "Ebony Wavy Bob", "Hair");
        var gloves = ExistingPiece("AdmiralGloves");
        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "British Redcoat A.asset");

        void Preset(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var def = source.Definition;
            var dna = def.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura);
            dna["eyeSize"] = .50f;
            dna["eyeAspect"] = .46f;
            dna["eyeTilt"] = .56f;
            dna["lowerFaceTaper"] = .62f;
            dna["chinSize"] = .43f;
            dna["headSize"] = .72f;
            dna["height"] = .40f;
            dna["shoulderWidth"] = .34f;
            dna["waist"] = .24f;
            dna["armLength"] = .215f;
            def.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            def.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(146, 82, 47, 255)), 0) }
            }};
            def.Wardrobe = pieces.Select(r => r.name).ToArray();
            var preset = Asset<UMAPreset>(collection + variant);
            preset.WardrobeRecipes = pieces;
            preset.Definition = def;
            preset.Icon = Texture(Folder + prefix + variant + "Portrait.png");
            RegisterPreset(preset);
        }

        Preset("A", coat, trousers, ponytail, ExistingPiece("RussianAdmiralTallBoots"), cap, gloves);
        Preset("B", wrap, bun, ExistingPiece("RussianAdmiralTights"), ExistingPiece("AdmiralBoots"), cap, gloves);
        Preset("C", bell, bob, ExistingPiece("AustrianGeneralTights"), ExistingPiece("NoirShoes"), tilt, gloves);
        SaveUniformEntries(index, dependencies);
    }
}
