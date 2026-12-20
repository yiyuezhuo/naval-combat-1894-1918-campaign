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
    [MenuItem("UMA/Import Chang Kaishen, Hero, GM and GT")]
    public static void ImportFourHeroes()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the wardrobes in Edit Mode.");

        AddEyeStyles(AssetDatabase.LoadAssetAtPath<DNAGroup>(Folder + "AnimeFace.asset"));
        UMAAssetIndexer.Instance.GetRace(RaceName).DNACollection.LoadDictionary();
        var faceControls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        faceControls.heroPortrait = Texture(Folder + "HeroFace.png");
        faceControls.heroRegions = Texture(Folder + "HeroRegions.png", true);
        faceControls.gmPortrait = Texture(Folder + "GMFace.png");
        faceControls.gmRegions = Texture(Folder + "GMRegions.png", true);
        faceControls.gtPortrait = Texture(Folder + "GTFace.png");
        faceControls.gtRegions = Texture(Folder + "GTRegions.png", true);
        EditorUtility.SetDirty(faceControls);

        ImportIllustratedHero("ChangKaishen", "Chang Kaishen", "Rosette Tailcoat and Pleats", "Onyx Long Hair",
            "Ribbon Pumps", "Dark Thigh Highs", "White Crown Bow", ShionaHeadControls.EyeStyle.Cameo,
            new Color32(89, 136, 184, 255), .43f, .47f, .45f, .70f, 1f);
        ImportIllustratedHero("Hero", "Hero", "Blue Mantle and Laced Tunic", "Silver Long Hair",
            "Laced Cuff Boots", "Grey Thigh Highs", null, ShionaHeadControls.EyeStyle.Hero,
            new Color32(92, 152, 217, 255), .50f, .53f, .43f, .69f, 1f);
        ImportIllustratedHero("GM", "GM", "Gathered Tunic and Puff Sleeves", "Blue Tied Locks",
            "Soft Cuff Boots", "Red-banded Blue Socks", null, ShionaHeadControls.EyeStyle.GM,
            new Color32(61, 109, 228, 255), .40f, .59f, .55f, .56f, 1f);
        ImportIllustratedHero("GT", "GT", "Belted Uniform and Slit Skirt", "Chestnut Bob",
            "Black Riding Boots", null, "Side Cap", ShionaHeadControls.EyeStyle.GT,
            new Color32(139, 93, 65, 255), .59f, .61f, .50f, .60f, 0f);
        // All four pairs cover the foot below the ankle. Clip only this common
        // enclosed area so a low pump also works without thigh highs.
        var index = UMAAssetIndexer.Instance;
        var covered = new[] { Body + "1004", "ChangKaishenHosiery", "HeroHosiery", "GMHosiery" };
        var masks = new List<MeshHideAsset>();
        foreach (string name in covered.Select(WardrobeRecipeNames.PartId))
        {
            var slot = index.GetAsset<SlotDataAsset>(name);
            var mask = Asset<MeshHideAsset>("IllustratedShoeCoverage_" + name);
            mask.asset = slot;
            mask.Initialize();
            for (int sm = 0; sm < slot.meshData.subMeshCount; sm++)
            {
                var triangles = slot.meshData.submeshes[sm].GetBaseTriangles();
                var vertices = slot.meshData.vertices;
                for (int i = 0; i < triangles.Length; i += 3)
                    mask.triangleFlags[sm][i / 3] = vertices[triangles[i]].z < .125f &&
                        vertices[triangles[i + 1]].z < .125f && vertices[triangles[i + 2]].z < .125f;
            }
            mask.UpdateEditorHashAndUVMaskFromFlags(slot);
            masks.Add(mask);
        }
        foreach (string key in new[] { "ChangKaishen", "Hero", "GM", "GT" })
        {
            var shoes = ExistingPiece(key + "Footwear");
            shoes.MeshHideAssets = new List<MeshHideAsset>(masks);
            EditorUtility.SetDirty(shoes);
        }
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static MeshHideAsset GMUnderSkirtCoverage()
    {
        var body = UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(Body + "1002");
        var mask = Asset<MeshHideAsset>("GMUnderSkirtCoverage");
        mask.asset = body;
        mask.Initialize();
        bool Enclosed(Vector3 p) => p.z > 1.09f && p.z < 1.34f && Mathf.Abs(p.x) < .27f;
        for (int sm = 0; sm < body.meshData.subMeshCount; sm++)
        {
            var tris = body.meshData.submeshes[sm].GetBaseTriangles();
            var vertices = body.meshData.vertices;
            for (int i=0; i<tris.Length; i+=3)
                mask.triangleFlags[sm][i/3] = Enclosed(vertices[tris[i]]) &&
                    Enclosed(vertices[tris[i+1]]) && Enclosed(vertices[tris[i+2]]);
        }
        mask.UpdateEditorHashAndUVMaskFromFlags(body);
        return mask;
    }

    static void ImportIllustratedHero(string key, string label, string outfitName, string hairName,
        string shoeName, string hosieryName, string hatName, ShionaHeadControls.EyeStyle eyeStyle,
        Color32 iris, float eyeSize, float aspect, float width, float taper, float mouthClosed)
    {
        var fabric = Texture(Folder + key + "CostumeFabric.png");
        UMAWardrobeRecipe FabricPart(string part, string title, string slot) =>
            Hair(key + part, label + " " + title, fabric, wardrobeSlot: slot, shader: "UMA/Illustrated Fabric");

        var outfit = FabricPart("Outfit", outfitName, "Chest");
        outfit.MeshHideAssets = new[] { 1002, 1004, 1005 }.Select(id =>
            AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder + "ChapelCoverage" + id + ".asset")).ToList();
        if (key == "GM") outfit.MeshHideAssets.Add(GMUnderSkirtCoverage());
        outfit.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        EditorUtility.SetDirty(outfit);
        var hair = Hair(key + "Hair", label + " " + hairName, Texture(Folder + key + "Fringe.png"));
        if (key == "GM")
        {
            var recipe = new UMAData.UMARecipe();
            hair.Load(recipe, UMAAssetIndexer.Instance);
            recipe.slotDataList = recipe.slotDataList.Append(Part(key + "HairTies", "UMA/Illustrated Fabric", fabric)).ToArray();
            hair.Save(recipe);
            EditorUtility.SetDirty(hair);
        }
        var shoes = FabricPart("Footwear", shoeName, "Feet");

        var wardrobe = new List<UMATextRecipe> { outfit, hair, shoes };
        if (hosieryName != null) wardrobe.Add(FabricPart("Hosiery", hosieryName, "Socks"));
        if (hatName != null) wardrobe.Add(FabricPart("Headwear", hatName, "Helmet"));
        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = wardrobe.ToArray();
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = wardrobe.Select(r => r.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(eyeStyle)),
                new DnaDef("mouthClosed", mouthClosed), new DnaDef("eyeSize", eyeSize),
                new DnaDef("eyeAspect", aspect), new DnaDef("eyeSpacing", .50f), new DnaDef("eyeTilt", .50f),
                new DnaDef("headWidth", width), new DnaDef("lowerFaceTaper", taper),
                new DnaDef("jawWidth", .43f), new DnaDef("chinSize", .50f), new DnaDef("browHeight", .50f),
                new DnaDef("mouthWidth", .44f), new DnaDef("shoulderWidth", key == "GM" ? .14f : .33f),
                new DnaDef("waist", key == "GM" ? .25f : .38f), new DnaDef("headSize", key == "GM" ? .68f : .61f)
            },
            Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(iris), 0) } } }
        };
        string portrait = Folder + key + "PresetPortrait.png";
        if (File.Exists(portrait)) preset.Icon = Texture(portrait);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
