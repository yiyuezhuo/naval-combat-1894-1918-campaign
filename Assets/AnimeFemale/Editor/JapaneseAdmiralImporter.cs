using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    const string AdmiralHat = "Assets/ImportedWardrobe/NavyJapan/Hat/";

    [MenuItem("UMA/Export Japanese Admiral Cap Source")]
    public static void ExportAdmiralCap()
    {
        var cap = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(AdmiralHat + "JapaneseNavyCapFemale_slot.asset");
        Directory.CreateDirectory(".artifacts/admiral");
        File.WriteAllText(".artifacts/admiral/cap.json", JsonUtility.ToJson(cap.meshData));
    }

    [MenuItem("UMA/Import Japanese Admiral Samples")]
    public static void ImportJapaneseAdmiral() => ImportAdmiral(AdmiralSeries.Japanese);

    [MenuItem("UMA/Export Russian Admiral Cap Source")]
    public static void ExportRussianAdmiralCap()
    {
        var cap = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(RussianHat + "RussianNavyCapFemale_slot.asset");
        Directory.CreateDirectory(".artifacts/rusadm");
        File.WriteAllText(".artifacts/rusadm/cap.json", JsonUtility.ToJson(cap.meshData));
    }

    const string RussianHat = "Assets/ImportedWardrobe/NavyRussia/Hat/";

    [MenuItem("UMA/Import Russian Admiral Samples")]
    public static void ImportRussianAdmiral() => ImportAdmiral(AdmiralSeries.Russian);

    const string QingHat = "Assets/ImportedWardrobe/NavyChinaVariants/Hat/";

    [MenuItem("UMA/Export Qing Admiral Cap Source")]
    public static void ExportQingAdmiralCap()
    {
        var cap = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(QingHat + "ChineseNavyCapIIFemale_slot.asset");
        Directory.CreateDirectory(".artifacts/qingadm");
        File.WriteAllText(".artifacts/qingadm/cap.json", JsonUtility.ToJson(cap.meshData));
    }

    [MenuItem("UMA/Import Qing Admiral Samples")]
    public static void ImportQingAdmiral() => ImportAdmiral(AdmiralSeries.Qing);

    enum AdmiralSeries { Japanese, Russian, Qing }

    static void ImportAdmiral(AdmiralSeries series)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");

        var index = UMAAssetIndexer.Instance;
        bool russian = series == AdmiralSeries.Russian;
        bool qing = series == AdmiralSeries.Qing;
        string prefix = series == AdmiralSeries.Japanese ? "Admiral" : series + "Admiral";
        string collection = series + " Admiral ";
        var atlas = Texture(Folder + prefix + "Fabric.png");
        var dependencies = new List<(string slot, string overlay, string recipe)>();

        UMAWardrobeRecipe Piece(string key, string title, string category,
            string coverage = null, Texture2D texture = null, string sharedSlot = null)
        {
            var id = prefix + key;
            var shader = category == "Hair" ? "UMA/Anime Hair" : "UMA/Illustrated Fabric";
            SlotData part;
            if (sharedSlot == null)
                part = Part(id, shader, texture ? texture : atlas);
            else
            {
                part = new SlotData(AssetDatabase.LoadAssetAtPath<SlotDataAsset>(Folder + WardrobeRecipeNames.PartId(sharedSlot) + "_slot.asset"));
                part.AddOverlay(new OverlayData(FabricOverlay(id, shader, atlas)));
            }
            if (category == "Helmet") FemaleNavalOfficerUniformImporter.ConfigureCap(part.asset);
            if (key == "Cape")
            {
                var setup = Asset<AdmiralCapeSetup>("AdmiralCapeSetup");
                part.asset.CharacterBegun = new UMADataEvent();
                UnityEventTools.AddPersistentListener(part.asset.CharacterBegun, setup.Prepare);
                part.asset.CharacterCompleted = new UMADataEvent();
                UnityEventTools.AddPersistentListener(part.asset.CharacterCompleted, setup.Configure);
            }
            if ((russian || qing) && category == "Hair")
            {
                var setup = Asset<AdmiralCapeSetup>("AdmiralCapeSetup");
                part.asset.CharacterCompleted = new UMADataEvent();
                UnityEventTools.AddPersistentListener(part.asset.CharacterCompleted, setup.FitHair);
            }
            var recipe = WardrobePiece(id, collection + title, category, part);
            if (coverage != null)
            {
                var original = ExistingPiece(coverage);
                recipe.MeshHideAssets = new List<MeshHideAsset>(original.MeshHideAssets);
                recipe.suppressWardrobeSlots = new List<string>(original.suppressWardrobeSlots);
            }
            if (category != "Hair" && !recipe.compatibleRaces.Contains(Human))
            {
                recipe.compatibleRaces.Add(Human);
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(Folder + id + "Preview.png");
                if (sprite)
                    recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, sprite)).ToList();
            }
            dependencies.Add((part.slotName, id + "_overlay", recipe.name));
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var source = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "British Redcoat A.asset");

        void Preset(string variant, params UMAWardrobeRecipe[] pieces)
        {
            var preset = Asset<UMAPreset>(collection + variant);
            var def = source.Definition;
            var dna = def.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["eyeSize"] = .48f;
            dna["eyeAspect"] = .47f;
            dna["eyeTilt"] = .54f;
            dna["lowerFaceTaper"] = .64f;
            dna["chinSize"] = .45f;
            dna["headSize"] = .75f;
            dna["height"] = .30f;
            if (russian)
            {
                dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Sakura);
                dna["eyeSize"] = .54f;
                dna["eyeAspect"] = .60f;
                dna["eyeTilt"] = .42f;
                dna["lowerFaceTaper"] = .57f;
                dna["height"] = .42f;
                dna["shoulderWidth"] = .30f;
                dna["headSize"] = .74f;
            }
            if (qing)
            {
                dna["eyeStyle"] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Hero);
                dna["eyeSize"] = .53f;
                dna["eyeAspect"] = .53f;
                dna["eyeTilt"] = .56f;
                dna["lowerFaceTaper"] = .59f;
                dna["height"] = .34f;
                dna["shoulderWidth"] = .31f;
                dna["headSize"] = .74f;
            }
            var iris = qing ? new Color32(178, 100, 26, 255)
                : russian ? new Color32(100, 164, 208, 255) : new Color32(96, 82, 125, 255);
            def.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            def.Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(iris), 0) }
            }};
            preset.WardrobeRecipes = pieces;
            def.Wardrobe = pieces.Select(r => r.name).ToArray();
            preset.Definition = def;
            preset.Icon = Texture(Folder + prefix + variant + "Portrait.png");
            RegisterPreset(preset);
        }

        if (qing)
        {
            var jacket = Piece("Tunic", "Frog Closure Jacket", "Chest", "RedcoatTunic");
            var pleats = Piece("Skirt", "Cloud Pleated Skirt", "Legs", "RedcoatSkirt");
            var mamian = Piece("Mamian", "Mamian Skirt", "Legs", "RedcoatSkirt");
            var gown = Piece("Dress", "Embroidered Dress", "Chest", "RedcoatDress");
            var qipao = Piece("Qipao", "Plum Blossom Qipao", "Chest", "RedcoatDress",
                Texture(Folder + prefix + "QipaoFabric.png"));
            var mantle = Piece("Cape", "Crimson Lined Cape", "Shoulders");
            var hat = Piece("Cap", "Tasselled Cap", "Helmet", texture: Texture(QingHat + "BaseColor.png"));
            var braids = Piece("Hair", "Jade Black Braids", "Hair", texture: Texture(Folder + prefix + "HairColor.png"));
            var blackTights = ExistingPiece("RussianAdmiralTights");
            var longBoots = ExistingPiece("RussianAdmiralTallBoots");
            var underlayer = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(
                "Assets/ImportedWardrobe/Underwear/underwear_black_Recipe.asset");
            Preset("A", jacket, pleats, braids, ExistingPiece("RussianAdmiralHosiery"),
                ExistingPiece("RussianAdmiralBoots"), hat, underlayer);
            Preset("B", gown, braids, blackTights, longBoots, hat);
            Preset("C", jacket, mamian, braids, blackTights, longBoots, hat, mantle);
            Preset("D", qipao, braids, blackTights, ExistingPiece("NoirShoes"), hat);
            SaveUniformEntries(index, dependencies);
            return;
        }

        var tunic = Piece("Tunic", "Stand Collar Tunic", "Chest", "RedcoatTunic");
        var skirt = Piece("Skirt", "Box Pleat Skirt", "Legs", "RedcoatSkirt");
        var dress = Piece("Dress", russian ? "Officer Coat Dress" : "Eight Panel Dress", "Chest", "RedcoatDress");
        var boots = Piece("Boots", "Black Lace Boots", "Feet", "RedcoatBoots", sharedSlot: "RedcoatBoots");
        var heels = Piece("Heels", "Heeled Boots", "Feet", "RedcoatBoots", sharedSlot: russian ? "AdmiralHeels" : null);
        var gloves = russian ? ExistingPiece("AdmiralGloves") : Piece("Gloves", "White Gloves", "Hands");
        if (!russian)
            gloves.MeshHideAssets = new List<MeshHideAsset>
            {
                CoveredSurface("AdmiralHands1005", index.GetAsset<SlotDataAsset>(Body + "1005"),
                    p => Mathf.Abs(p.x) > .45f && p.z > .87f &&
                        (Mathf.Abs(p.x) - .175f) * .71f + (1.621f - p.z) * .704f > .53f)
            };
        var cape = Piece("Cape", russian ? "Fur Collar Cape" : "Lined Cape", "Shoulders");
        var cap = Piece("Cap", "Peaked Cap", "Helmet",
            texture: Texture((russian ? RussianHat : AdmiralHat) + "BaseColor.png"));
        var hair = Piece("Hair", russian ? "Silver Braids" : "Low Ponytail", "Hair",
            texture: Texture(Folder + prefix + "HairColor.png"));
        var tights = russian ? Piece("Tights", "Sheer Black Tights", "Socks", "GalleryCamelliaHosiery",
            sharedSlot: "GalleryCamelliaHosiery") : ExistingPiece("GalleryCamelliaHosiery");
        var socks = tights;
        var winter = dress;
        var tall = heels;
        if (russian)
        {
            winter = Piece("WinterDress", "Winter Coat Dress", "Chest", "RedcoatDress");
            socks = Piece("Hosiery", "Black Over-Knee Socks", "Socks");
            socks.MeshHideAssets = new List<MeshHideAsset>
            {
                CoveredSurface(prefix + "SockCoverage", index.GetAsset<SlotDataAsset>(Body + "1004"), p => p.z < .737f)
            };
            tall = Piece("TallBoots", "Riding Boots", "Feet");
            var sock = index.GetAsset<SlotDataAsset>(prefix + "Hosiery");
            var ankle = CoveredSurface(prefix + "AnkleOverSock", sock, p => p.z < .235f);
            boots.MeshHideAssets.Add(ankle);
            heels.MeshHideAssets.Add(ankle);
            tall.MeshHideAssets = new[] { Body + "1004", "GalleryCamelliaHosiery", prefix + "Hosiery" }
                .Select(WardrobeRecipeNames.PartId)
                .Select(id => CoveredSurface(prefix + "TallOver" + id, index.GetAsset<SlotDataAsset>(id),
                    p => p.z < .558f)).ToList();
        }
        Preset("A", tunic, skirt, hair, socks, boots, cap);
        Preset("B", dress, hair, tights, heels, cap, gloves);
        Preset("C", winter, hair, tights, tall, cap, gloves, cape);
        SaveUniformEntries(index, dependencies);
    }
}
