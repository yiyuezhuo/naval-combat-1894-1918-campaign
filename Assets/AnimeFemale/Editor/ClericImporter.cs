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
    [MenuItem("UMA/Import Cleric, Cleric 2, Lunacia and Elysia")]
    public static void ImportClerics()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the cleric wardrobes in Edit Mode.");

        AddEyeStyles(Asset<DNAGroup>("AnimeFace"));
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.lunaciaPortrait = Texture(Folder + "LunaciaFace.png");
        controls.lunaciaRegions = Texture(Folder + "LunaciaRegions.png", true);
        controls.elysiaPortrait = Texture(Folder + "ElysiaFace.png");
        controls.elysiaRegions = Texture(Folder + "ElysiaRegions.png", true);
        EditorUtility.SetDirty(controls);

        var hosiery = Hair("ChapelClericHosiery","Ivory Thigh-High Stockings",Texture(Folder+"ChapelClericFabric.png"),
            wardrobeSlot:"Socks",shader:"UMA/Illustrated Fabric");
        hosiery.MeshHideAssets = new List<MeshHideAsset>{PartCoverage(hosiery, Body+"1004", p=>p.z<.944f)};
        EditorUtility.SetDirty(hosiery);

        MakeCleric("ChapelCleric","Cleric","Ivory Split Robe and Satchel","Champagne Waves","Navy and Gold Hair Bow",
            "Brown Chapel Mary Janes",hosiery,ShionaHeadControls.EyeStyle.Vesper,new Color32(136,125,195,255),.46f,.53f,.63f);
        MakeCleric("MitredCleric","Cleric 2","Blue and Gold Vestments","Golden Curls","White and Gold Mitre",
            "Ivory Chevron Boots",null,ShionaHeadControls.EyeStyle.Cameo,new Color32(123,77,45,255),.49f,.57f,.67f);
        MakeCleric("Lunacia","Lunacia","Midnight Corset and Lace Train","Long Silver Waves","Pearled Lace Headband",
            "Midnight Mary Janes",hosiery,ShionaHeadControls.EyeStyle.Lunacia,new Color32(222,150,51,255),.48f,.60f,.68f);
        MakeCleric("Elysia","Elysia","Cross Bodice and High-Low Dress","Long Flaxen Hair","Black Satin Headband",
            "Black Buckled Mary Janes",hosiery,ShionaHeadControls.EyeStyle.Elysia,new Color32(170,177,21,255),.61f,.71f,.59f);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void MakeCleric(string key,string label,string outfitTitle,string hairTitle,string crownTitle,string shoeTitle,
        UMAWardrobeRecipe hosiery,ShionaHeadControls.EyeStyle eyes,Color32 iris,float eyeSize,float eyeAspect,float taper)
    {
        var fabric=Texture(Folder+key+"Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix,string title,string slot) =>
            Hair(key+suffix,title,fabric,wardrobeSlot:slot,shader:"UMA/Illustrated Fabric");
        MeshHideAsset Mask(string name,string target,Func<Vector3,bool> covered) =>
            CoveredSurface(key+name,UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(target),covered);
        bool openShoulder=key=="ChapelCleric";
        bool boots=key=="MitredCleric";
        bool UnderDress(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            if (x<.214f && p.z>1.062f && p.z<(openShoulder?1.555f:1.645f)) return true;
            if (x<.068f && p.z>=1.55f && p.z<1.686f) return true;
            float along=(x-.175f)*.71f+(1.621f-p.z)*.704f;
            return x>.177f && p.z>1.105f && along>(openShoulder?.141f:-.025f) && along<.535f;
        }
        var outfit=Cloth("Outfit",outfitTitle,"Chest");
        outfit.suppressWardrobeSlots=new List<string>{"Legs","TopUnderlayer"};
        outfit.MeshHideAssets=new[]{"1002","1004","1005"}.Select(id=>Mask("Coverage"+id,Body+id,UnderDress)).ToList();
        EditorUtility.SetDirty(outfit);
        var shoes=Cloth(boots?"Boots":"Shoes",shoeTitle,"Feet");
        bool InsideShoe(Vector3 p)=> boots?p.z<.539f:p.z<.034f || (p.y<-.069f && p.z<.061f);
        shoes.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(shoes, Body+"1004",InsideShoe)};
        if (hosiery!=null) shoes.MeshHideAssets.Add(PartCoverage(shoes, "ChapelClericHosiery",InsideShoe));
        EditorUtility.SetDirty(shoes);
        var parts=new List<UMATextRecipe>{outfit,Hair(key+"Hair",hairTitle,Texture(Folder+key+"Fringe.png")),
            Cloth("Headwear",crownTitle,"Helmet"),shoes};
        if (hosiery!=null) parts.Add(hosiery);
        var preset=Asset<UMAPreset>(label);
        preset.WardrobeRecipes=parts.ToArray();
        var dna = new List<DnaDef> {
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(eyes)),
                new DnaDef("eyeSize",eyeSize),new DnaDef("eyeAspect",eyeAspect),new DnaDef("eyeSpacing",boots?.46f:.50f),
                new DnaDef("eyeTilt",key=="Lunacia"?.46f:.50f),new DnaDef("mouthClosed",1f),
                new DnaDef("mouthWidth",boots?.39f:.33f),new DnaDef("lowerFaceTaper",taper),
                new DnaDef("jawWidth",key=="Elysia"?.45f:.37f),new DnaDef("headSize",key=="Elysia"?.69f:.60f),
                new DnaDef("headWidth",key=="Lunacia"?.41f:.47f),new DnaDef("waist",boots?.29f:.32f),
                new DnaDef("shoulderWidth",key=="Lunacia"?.24f:.27f),new DnaDef("armWidth",.37f),
                new DnaDef("forearmWidth",.37f),new DnaDef("legsSize",.37f),new DnaDef("lowerWeight",boots?.35f:.22f),
                new DnaDef("legSeparation",.24f),new DnaDef("feetSize",.39f)
        };
        if (!boots)
            dna.Add(new DnaDef("lowerMuscle",key=="Lunacia"?.15f:key=="Elysia"?.10f:.21f));
        preset.Definition=new AvatarDefinition{
            RaceName=RaceName,Wardrobe=parts.Select(r=>r.name).ToArray(),Dna=dna.ToArray(),
            Colors=new[]{new SharedColorDef("Eyes",2){channels=new[]{new ColorDef(0,ColorDef.ToUInt(iris),0)}}}
        };
        string icon=Folder+key+"Portrait.png";
        if(File.Exists(icon)) preset.Icon=Texture(icon);
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
    }
}
