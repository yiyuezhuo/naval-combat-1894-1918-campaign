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
    [MenuItem("UMA/Import Healers")]
    public static void ImportHealers()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import in Edit Mode.");
        MakeHealer("StarHealer","Healer","Ivory Star Robe","Champagne Braided Waves",
            ShionaHeadControls.EyeStyle.Sakura,new Color32(140,214,41,255));
        MakeHealer("LaurelHealer","Healer 2","Azure Laurel Dress","Apricot Braided Waves",
            ShionaHeadControls.EyeStyle.Sakura,new Color32(31,188,225,255));
        MakeHealer("CrownHealer","Healer 3","Sapphire Vestments","Golden Shoulder Curls",
            ShionaHeadControls.EyeStyle.Sakura,new Color32(49,168,228,255));
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeHealer(string key, string label, string dress, string style,
        ShionaHeadControls.EyeStyle eyeStyle, Color32 iris)
    {
        bool ivory=key=="StarHealer", boots=key=="CrownHealer";
        var fabric=Texture(Folder+key+"Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix,string title,string slot) =>
            Hair(key+suffix,title,fabric,wardrobeSlot:slot,shader:"UMA/Illustrated Fabric");
        MeshHideAsset Mask(string name,string target,Func<Vector3,bool> covered) =>
            CoveredSurface(key+name,UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(target),covered);
        bool Covered(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            if(x<.214f && p.z>1.079f && p.z<1.64f) return true;
            if(x<.07f && p.z>=1.55f && p.z<1.686f) return true;
            float along=(x-.175f)*.71f+(1.621f-p.z)*.704f;
            return x>.177f && p.z>1.105f && along>-.025f && along<.505f;
        }
        var outfit=Cloth("Outfit",dress,"Chest");
        outfit.suppressWardrobeSlots=new List<string>{"Legs","TopUnderlayer"};
        outfit.MeshHideAssets=new[]{"1002","1004","1005"}.Select(id=>Mask("Coverage"+id,Body+id,Covered)).ToList();
        EditorUtility.SetDirty(outfit);
        var parts=new List<UMATextRecipe>{outfit,Hair(key+"Hair",style,Texture(Folder+key+"Fringe.png"))};
        if(ivory)
        {
            foreach(string existing in new[]{"ChapelClericHosiery","ElysiaShoes"})
                parts.Add(ExistingPiece(existing)
                    ?? throw new InvalidDataException(existing));
        }
        else
        {
            parts.Add(Cloth("Headwear",boots?"Sapphire Cross Mitre":"Laurel Bows and Earrings","Helmet"));
            if(!boots)
            {
                var hosiery=Cloth("Hosiery","Rose Lace Stockings","Socks");
                hosiery.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(hosiery, Body+"1004",p=>p.z<.868f)};
                EditorUtility.SetDirty(hosiery);
                parts.Add(hosiery);
            }
            var shoes=Cloth(boots?"Boots":"Shoes",boots?"Sapphire Chevron Boots":"Gilded Azure Pumps","Feet");
            bool Inside(Vector3 p)=>boots?p.z<.241f:p.z<.034f||(p.y<-.069f && p.z<.061f);
            shoes.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(shoes, Body+"1004",Inside)};
            if(!boots)shoes.MeshHideAssets.Add(PartCoverage(shoes, key+"Hosiery",Inside));
            EditorUtility.SetDirty(shoes);
            parts.Add(shoes);
        }
        var preset=Asset<UMAPreset>(label);
        preset.WardrobeRecipes=parts.ToArray();
        preset.Definition=new AvatarDefinition {
            RaceName=RaceName, Wardrobe=parts.Select(r=>r.name).ToArray(),
            Colors=new[]{new SharedColorDef("Eyes",2){channels=new[]{new ColorDef(0,ColorDef.ToUInt(iris),0)}}},
            Dna=new[]{
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(eyeStyle)),
                new DnaDef("eyeSize",ivory?.42f:.44f),new DnaDef("eyeAspect",ivory?.46f:.57f),
                new DnaDef("eyeSpacing",.47f),new DnaDef("eyeTilt",.48f),
                new DnaDef("mouthClosed",1f),new DnaDef("mouthWidth",.35f),
                new DnaDef("lowerFaceTaper",boots?.65f:.69f),new DnaDef("jawWidth",.34f),
                new DnaDef("headSize",boots?.53f:.63f),new DnaDef("headWidth",.45f),
                new DnaDef("waist",.27f),new DnaDef("shoulderWidth",.28f),
                new DnaDef("armWidth",.33f),new DnaDef("forearmWidth",.34f),
                new DnaDef("legsSize",.35f),new DnaDef("lowerWeight",.225f),
                new DnaDef("lowerMuscle",.25f),new DnaDef("legSeparation",.17f),new DnaDef("feetSize",.39f)
            }
        };
        string icon=Folder+key+"Portrait.png";
        if(File.Exists(icon))preset.Icon=Texture(icon);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
