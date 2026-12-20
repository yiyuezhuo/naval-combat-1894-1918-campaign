using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import US General Samples")]
    public static void ImportUSGeneral()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "USGeneral";
        const string collection = "US General ";
        var index = UMAAssetIndexer.Instance;
        var atlas = Texture(Folder + prefix + "Fabric.png");
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        UMAWardrobeRecipe Piece(string key, string title, string category, string coverage = null, bool shared = false,
            Texture2D swatch = null)
        {
            string id = prefix + key;
            string shader = category == "Hair" ? "UMA/Anime Hair" : "UMA/Illustrated Fabric";
            var original = coverage == null ? null : ExistingPiece(coverage);
            SlotData part;
            if (shared)
            {
                // Reuse the fitted mesh, its panel callbacks and coverage, with a new swatch.
                var slot = original.PackedLoad().slotsV3.Single().id;
                part = new SlotData(index.GetAsset<SlotDataAsset>(slot));
                part.AddOverlay(new OverlayData(FabricOverlay(id, shader, swatch ? swatch : atlas)));
            }
            else
                part = Part(id, shader, category == "Hair" ? Texture(Folder + prefix + "HairColor.png") : atlas);
            if (category == "Helmet")
                FemaleNavalOfficerUniformImporter.ConfigureCap(part.asset, officerCap: true);

            var recipe = WardrobePiece(id, title, category, part);
            if (original)
            {
                recipe.MeshHideAssets = new List<MeshHideAsset>(original.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(original.suppressWardrobeSlots);
            }
            if (category != "Hair" && !recipe.compatibleRaces.Contains(Human))
            {
                recipe.compatibleRaces.Add(Human);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(PreviewPath(recipe));
                if (sprite)
                    recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, sprite)).ToList();
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var tunic = Piece("Tunic", collection + "Service Tunic", "Chest", "RedcoatTunic");
        var jacket = Piece("Jacket", collection + "Jacket and Map Case", "Chest", "RedcoatTunic");
        var skirt = Piece("Skirt", collection + "Inverted Pleat Skirt", "Legs", "RedcoatSkirt");
        var coat = Piece("Coat", collection + "Field Coat Dress", "Chest", "RedcoatDress");
        var hat = Piece("Hat", "Montana Peak Campaign Hat", "Helmet");
        var hair = Piece("Hair", "Chestnut Side Ponytail", "Hair");
        var breeches = Piece("Breeches", "Olive Riding Breeches", "Legs", "MeijiMarshalBreeches", true);
        // The shorter service tunic leaves the seat visible below the hem.
        breeches.MeshHideAssets.Add(PartCoverage(breeches, Body + "1002",
            p => Mathf.Abs(p.x) < .245f && p.z < 1.25f));
        var boots = Piece("RidingBoots", "Chestnut Riding Boots", "Feet", "RussianAdmiralTallBoots", true);
        var fieldBoots = Piece("FieldBoots", "Dark Brown Field Boots", "Feet", "RussianAdmiralTallBoots", true,
            Texture(Folder + prefix + "FieldLeather.png"));
        var gloves = Piece("Gloves", "Brown Leather Gloves", "Hands", "AdmiralGloves", true);
        var tights = Piece("Tights", "Dark Brown Opaque Tights", "Socks", "MidnightBlueTights", true);
        var cape = Piece("Cape", "Ochre-Lined Officer Cape", "Shoulders", "AdmiralCape", true);
        var laced = Piece("LaceBoots", "Chestnut Lace-Up Boots", "Feet");
        laced.MeshHideAssets = new[] { Body + "1004", "MidnightBlueTights" }
            .Select(id => PartCoverage(laced, id, p => p.z < .359f)).ToList();

        var cap = Piece("Cap", collection + "Service Cap", "Helmet");
        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "British Redcoat A.asset");

        void Preset(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var def = source.Definition;
            var dna = def.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura);
            dna["eyeSize"] = .46f;
            dna["eyeAspect"] = .45f;
            dna["eyeTilt"] = .57f;
            dna["lowerFaceTaper"] = .60f;
            dna["chinSize"] = .48f;
            dna["headSize"] = .70f;
            dna["height"] = .44f;
            dna["shoulderWidth"] = .34f;
            dna["waist"] = .30f;
            dna["armLength"] = .25f;
            def.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            def.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(102, 146, 169, 255)), 0) }
            }};
            def.Wardrobe = pieces.Select(r => r.name).ToArray();
            var preset = Asset<UMAPreset>(collection + variant);
            preset.WardrobeRecipes = pieces;
            preset.Definition = def;
            preset.Icon = Texture(Folder + prefix + variant + "Portrait.png");
            RegisterPreset(preset);
        }

        Preset("A", tunic, breeches, hair, boots, cap, gloves);
        Preset("B", jacket, skirt, hair, tights, laced, cap, gloves);
        Preset("C", coat, hair, tights, fieldBoots, hat, gloves, cape);
        SaveUniformEntries(index, dependencies);
    }
}
