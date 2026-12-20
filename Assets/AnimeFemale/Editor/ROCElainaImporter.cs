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
    [MenuItem("UMA/Import ROC Student, ROC Floral Qipao and Elaina")]
    public static void ImportROCAndElaina()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the presets in Edit Mode.");

        ImportIllustratedTraveler("ROCStudent", "ROC Female Student", "Mandarin Blouse and Pleated Skirt",
            "Twin Braids", "Strap Shoes", ShionaHeadControls.EyeStyle.Sakura, new Color32(89,73,67,255));
        ImportIllustratedTraveler("ROCFloral", "ROC Female", "Blue Floral Qipao",
            "Low Chignon", "Ivory Strap Pumps", ShionaHeadControls.EyeStyle.Cameo, new Color32(110,84,91,255));
        ImportIllustratedTraveler("Elaina", "Elaina", "Travel Coat and Satchel",
            "Ash Silver Waves", "Folded Cuff Boots", ShionaHeadControls.EyeStyle.Hero, new Color32(136,121,191,255));
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static MeshHideAsset CoveredSurface(string name, SlotDataAsset slot, Func<Vector3,bool> inside)
    {
        var mask = Asset<MeshHideAsset>(name);
        mask.asset = slot;
        mask.Initialize();
        for (int sm = 0; sm < slot.meshData.subMeshCount; sm++)
        {
            var tri = slot.meshData.submeshes[sm].GetBaseTriangles();
            var pos = slot.meshData.vertices;
            for (int i=0; i<tri.Length; i+=3)
                mask.triangleFlags[sm][i/3] = inside(pos[tri[i]]) && inside(pos[tri[i+1]]) && inside(pos[tri[i+2]]);
        }
        mask.UpdateEditorHashAndUVMaskFromFlags(slot);
        return mask;
    }

    static void ImportIllustratedTraveler(string key, string label, string dressLabel,
        string hairLabel, string shoeLabel, ShionaHeadControls.EyeStyle style, Color32 iris)
    {
        bool witch = key == "Elaina", floral = key == "ROCFloral";
        var index = UMAAssetIndexer.Instance;
        var textile = Texture(Folder + key + "Fabric.png");
        UMAWardrobeRecipe Cloth(string part, string display, string category) =>
            Hair(key + part, label + " " + display, textile, wardrobeSlot: category, shader: "UMA/Illustrated Fabric");

        var outfit = Cloth("Outfit", dressLabel, "Chest");
        outfit.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        outfit.MeshHideAssets = new List<MeshHideAsset>();
        if (floral)
        {
            // Both slits expose the legs. The short sleeves leave most of each arm visible.
            foreach (int id in new[] {1002,1005})
                outfit.MeshHideAssets.Add(CoveredSurface(key+"Coverage"+id,index.GetAsset<SlotDataAsset>(Body+id),
                    p => p.z > 1.185f && p.z < 1.665f && Mathf.Abs(p.x) < .245f));
        }
        else
            foreach (int id in new[] {1002,1004,1005})
                outfit.MeshHideAssets.Add(AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder+"ChapelCoverage"+id+".asset"));

        var hair = Hair(key+"Hair", label+" "+hairLabel, Texture(Folder+key+"Fringe.png"));
        var shoes = Cloth(witch ? "Boots" : "Shoes",shoeLabel,"Feet");
        var pieces = new List<UMATextRecipe> {outfit,hair,shoes};
        if (witch)
        {
            pieces.Add(Cloth("Hat","Witch Hat","Helmet"));
            var boots = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder+"PeriodLaceBoots_Wardrobe.asset");
            shoes.MeshHideAssets = new List<MeshHideAsset>(boots.MeshHideAssets);
        }
        else
        {
            bool InsideShoe(Vector3 p) => p.z < .035f || (p.y < -.067f && p.z < .067f);
            var skin = index.GetAsset<SlotDataAsset>(Body+"1004");
            // A shared shoe can also carry coverage for separately registered stockings.
            shoes.MeshHideAssets ??= new List<MeshHideAsset>();
            var skinMask = CoveredSurface("PumpToeCoverage",skin,InsideShoe);
            if (!shoes.MeshHideAssets.Contains(skinMask)) shoes.MeshHideAssets.Add(skinMask);
            if (floral)
                pieces.Add(Cloth("Blossom","Chignon Blossom","Helmet"));
            else
            {
                pieces.Add(Cloth("Hosiery","White Ankle Socks","Socks"));
                var sockMask = PartCoverage(shoes, key+"Hosiery", InsideShoe);
                if (!shoes.MeshHideAssets.Contains(sockMask)) shoes.MeshHideAssets.Add(sockMask);
            }
            pieces.Add(floral ? BlackUnderlayer() : WhiteUnderlayer());
        }
        EditorUtility.SetDirty(shoes);
        EditorUtility.SetDirty(outfit);
        var preset = Asset<UMAPreset>(label);
        preset.WardrobeRecipes = pieces.ToArray();
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = pieces.Select(p=>p.name).ToArray(),
            Dna = new[] {
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(style)),
                new DnaDef("mouthClosed",1f), new DnaDef("eyeSize",witch?.45f:floral?.39f:.44f),
                new DnaDef("eyeAspect",floral?.53f:.49f), new DnaDef("eyeSpacing",witch?.51f:.50f),
                new DnaDef("eyeTilt",floral?.55f:.50f), new DnaDef("headWidth",floral?.41f:.45f),
                new DnaDef("lowerFaceTaper",floral?.72f:witch?.68f:.60f), new DnaDef("jawWidth",floral?.39f:.43f),
                new DnaDef("chinSize",floral?.52f:.48f), new DnaDef("mouthWidth",.42f),
                new DnaDef("headSize",floral?.57f:witch?.64f:.62f), new DnaDef("waist",floral?.37f:.38f),
                new DnaDef("shoulderWidth",floral?.27f:.34f), new DnaDef("legsSize",witch?.35f:.40f),
                new DnaDef("lowerWeight",witch?.33f:floral?.26f:.39f), new DnaDef("armWidth",.43f),
                new DnaDef("forearmWidth",.43f), new DnaDef("feetSize",floral?.40f:.44f)
            },
            Colors = new[] { new SharedColorDef("Eyes",2) {channels = new[] {new ColorDef(0,ColorDef.ToUInt(iris),0)} } }
        };
        if (floral)
            preset.Definition.Dna = preset.Definition.Dna.Append(new DnaDef("legSeparation",.20f)).ToArray();
        string image = Folder+key+"Portrait.png";
        if (File.Exists(image)) preset.Icon = Texture(image);
        RegisterPreset(preset);
    }
}
