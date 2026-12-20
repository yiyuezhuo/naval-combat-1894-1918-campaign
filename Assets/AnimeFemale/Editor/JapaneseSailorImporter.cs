using System;
using System.Collections.Generic;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Japanese Sailor Samples")]
    public static void ImportJapaneseSailor()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        const string prefix = "JapaneseSailor";
        const string collection = "Japanese Sailor ";
        var index = UMAAssetIndexer.Instance;
        var dependencies = new List<(string slot, string overlay, string recipe)>();
        var fabric = Texture(Folder + prefix + "Fabric.png");
        UMAWardrobeRecipe Piece(string key, string title, string category, string coverage = null, string sharedSlot = null)
        {
            string id = prefix + key;
            SlotData part;
            if (sharedSlot != null)
            {
                part = new SlotData(index.GetAsset<SlotDataAsset>(sharedSlot));
                part.AddOverlay(new OverlayData(FabricOverlay(id, "UMA/Illustrated Fabric", fabric)));
            }
            else
            {
                part = category == "Hair"
                    ? Part(id, "UMA/Anime Hair", Texture(Folder + prefix + "HairColor.png"))
                    : Part(id, "UMA/Illustrated Fabric", fabric);
            }
            var recipe = WardrobePiece(id, collection + title, category, part);
            if (category == "Helmet")
            {
                FemaleNavalOfficerUniformImporter.ConfigureCap(part.asset);
                recipe.compatibleRaces.Add(Human);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Folder + id + "Preview.png");
                if (sprite)
                    recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, sprite)).ToList();
            }
            if (coverage != null)
            {
                var original = ExistingPiece(coverage);
                recipe.MeshHideAssets = new List<MeshHideAsset>(original.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(original.suppressWardrobeSlots);
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var cap = Piece("Cap", "Plain Cap", "Helmet");
        var bob = Piece("Bob", "Ink Bob", "Hair");
        var blouse = Piece("Blouse", "Blouse", "Chest", "RedcoatTunicWaist");
        var white = Piece("Skirt", "White Box Pleat Skirt", "Legs", "RedcoatSkirt");
        var navy = Piece("NavySkirt", "Navy Pleated Skirt", "Legs", "RedcoatSkirt");
        var dress = Piece("Dress", "Day Dress", "Chest", "RedcoatDress");
        // The lace boots already mask the foot section of this knee-length pattern.
        var socks = Piece("Socks", "Ink Knee Socks", "Socks", "RedcoatHosiery", "RedcoatHosiery");
        var shoes = Piece("Shoes", "Navy Strap Shoes", "Feet", "ROCStudentShoes");
        // Leave the instep visible between the strap and the vamp.
        var whiteSocks = ExistingPiece("YukineHosiery");
        var kneeSock = index.GetAsset<SlotDataAsset>(whiteSocks.PackedLoad().slotsV3.Single().id);
        shoes.MeshHideAssets.Add(CoveredSurface(prefix + "ShoeCoverage", kneeSock,
            p => p.z < .035f || (p.y < -.067f && p.z < .067f) || (p.y > .083f && p.z < .084f)));
        EditorUtility.SetDirty(shoes);
        var underlayer = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(
            "Assets/ImportedWardrobe/Underwear/underwear_black_Recipe.asset");

        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "Japanese Admiral A.asset");
        void Preset(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var preset = Asset<UMAPreset>(collection + variant);
            var def = source.Definition;
            var dna = def.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura);
            dna["eyeSize"] = .55f;
            dna["eyeAspect"] = .62f;
            dna["eyeTilt"] = .53f;
            dna["lowerFaceTaper"] = .56f;
            dna["chinSize"] = .40f;
            dna["mouthClosed"] = .85f;
            dna["height"] = .21f;
            dna["shoulderWidth"] = .27f;
            dna["headSize"] = .77f;
            def.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            def.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(164, 89, 37, 255)), 0) }
            }};
            preset.WardrobeRecipes = pieces;
            def.Wardrobe = pieces.Select(r => r.name).ToArray();
            preset.Definition = def;
            preset.Icon = Texture(Folder + prefix + variant + "Portrait.png");
            EditorUtility.SetDirty(preset);
            RegisterPreset(preset);
        }

        Preset("A", blouse, white, bob, socks, ExistingPiece("RussianAdmiralBoots"), cap, underlayer);
        Preset("B", blouse, navy, bob, whiteSocks, shoes, cap, underlayer);
        Preset("C", dress, bob, ExistingPiece("RussianAdmiralTights"), ExistingPiece("NoirShoes"), cap);
        SaveUniformEntries(index, dependencies);
    }
}
