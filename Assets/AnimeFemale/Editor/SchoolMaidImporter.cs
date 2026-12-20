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
    [MenuItem("UMA/Import Illustrated School Uniforms and Maid")]
    public static void ImportSchoolAndMaid()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import these wardrobes in Edit Mode.");

        ImportSchoolLook("MagicSchool", "Magic School Female Student", "Lined Robe and Uniform", "Chestnut Waves",
            null, ShionaHeadControls.EyeStyle.Sakura, new Color32(102,69,78,255));
        ImportSchoolLook("EnglandSchool", "England Female Student", "Piped Blazer and Pleated Skirt", "Pinned Honey Waves",
            "Ribbon Boater", ShionaHeadControls.EyeStyle.Cameo, new Color32(101,125,148,255));
        ImportSchoolLook("FrenchSchool", "French Female Student", "Cockade Jacket and Pleated Skirt", "Golden Ringlets",
            "Claret Bow", ShionaHeadControls.EyeStyle.Cameo, new Color32(97,144,176,255));
        ImportSchoolLook("ManorMaid", "Maid", "Navy Dress and Pinafore", "Braided Updo",
            "Navy Hair Ribbon", ShionaHeadControls.EyeStyle.Cameo, new Color32(100,145,158,255));
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void ImportSchoolLook(string key, string label, string dressName, string hairName, string hatName,
        ShionaHeadControls.EyeStyle eyes, Color32 iris)
    {
        bool robe=key=="MagicSchool", british=key=="EnglandSchool", french=key=="FrenchSchool";
        var textile=Texture(Folder+key+"Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix,string title,string category) =>
            Hair(key+suffix,label+" "+title,textile,wardrobeSlot:category,shader:"UMA/Illustrated Fabric");

        var dress=Cloth("Outfit",dressName,"Chest");
        dress.suppressWardrobeSlots=new List<string>{"Legs","TopUnderlayer"};
        dress.MeshHideAssets=new[]{1002,1004,1005}.Select(id=>
            AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder+"ChapelCoverage"+id+".asset")).ToList();
        var style=Hair(key+"Hair",label+" "+hairName,Texture(Folder+key+"Fringe.png"));
        var shoes=robe?Cloth("Shoes","Black Loafers","Feet"):
            british?Cloth("Boots","Black Lace Boots","Feet"):ExistingPiece("ROCStudentShoes");
        var socks=robe||british||french?Cloth("Hosiery",robe?"Charcoal Knee Socks":british?"Dark Stockings":"Ivory Stockings","Socks"):
            ExistingPiece("FrenchSchoolHosiery");
        if(robe||british||french)
        {
            float height=robe?.559f:.906f;
            socks.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(socks, Body+"1004", p=>p.z<height)};
            string footId=key+"Hosiery";
            var toeMask=PartCoverage(shoes, footId,
                p=>british?p.z<.242f:p.z<.035f||(p.y<-.067f&&p.z<.067f));
            if(robe||british)
                shoes.MeshHideAssets=new List<MeshHideAsset>(ExistingPiece(british?"PeriodLaceBoots":"ROCStudentShoes").MeshHideAssets
                    .Where(m=>m&&m.asset.slotName.StartsWith(Body,StringComparison.Ordinal)));
            if(!shoes.MeshHideAssets.Contains(toeMask))shoes.MeshHideAssets.Add(toeMask);
            EditorUtility.SetDirty(shoes);
            EditorUtility.SetDirty(socks);
        }
        var parts=new List<UMATextRecipe>{dress,style,shoes,socks};
        if(hatName!=null)parts.Add(Cloth("Headwear",hatName,"Helmet"));
        parts.Add(french || key == "ManorMaid" ? WhiteUnderlayer() : BlackUnderlayer());
        var preset=Asset<UMAPreset>(label);
        preset.WardrobeRecipes=parts.ToArray();
        preset.Definition=new AvatarDefinition{
            RaceName=RaceName,Wardrobe=parts.Select(r=>r.name).ToArray(),
            Colors=new[]{new SharedColorDef("Eyes",2){channels=new[]{new ColorDef(0,ColorDef.ToUInt(iris),0)}}},
            Dna=new[]{
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(eyes)),
                new DnaDef("mouthClosed",1f), new DnaDef("eyeSize",robe?.44f:french?.36f:.41f),
                new DnaDef("eyeAspect",french?.57f:robe?.47f:.50f), new DnaDef("eyeSpacing",british?.52f:.49f),
                new DnaDef("eyeTilt",french?.52f:.49f), new DnaDef("browHeight",french?.53f:.49f),
                new DnaDef("lowerFaceTaper",french?.77f:robe?.68f:.73f), new DnaDef("headWidth",british?.46f:.43f),
                new DnaDef("chinSize",robe?.48f:.51f),new DnaDef("jawWidth",.37f),new DnaDef("mouthWidth",.41f),
                new DnaDef("headSize",robe?.63f:.61f),new DnaDef("waist",french?.33f:.37f),
                new DnaDef("shoulderWidth",british?.31f:.29f),new DnaDef("armWidth",.42f),new DnaDef("forearmWidth",.43f),
                new DnaDef("legsSize",.44f),new DnaDef("legSeparation",.30f),new DnaDef("lowerWeight",.36f),new DnaDef("feetSize",.43f)
            }
        };
        if(File.Exists(Folder+key+"Portrait.png"))preset.Icon=Texture(Folder+key+"Portrait.png");
        EditorUtility.SetDirty(dress);
        RegisterPreset(preset);
    }
}
