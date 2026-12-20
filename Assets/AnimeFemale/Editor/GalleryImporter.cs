using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEditor;
using UMA;
using UMA.CharacterSystem;
using Eyes = ShionaHeadControls.EyeStyle;

public static partial class AnimeFemaleImporter
{
    static JArray GalleryRows => JArray.Parse(File.ReadAllText("Tools/AnimeFemale/gallery.json"));

    [MenuItem("UMA/Import Gallery Characters")]
    public static void ImportGallery()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        int n=0;
        foreach(var r in GalleryRows) GalleryCharacter(++n,r);
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    [MenuItem("UMA/Update Gallery Icons")]
    public static void GalleryIcons()
    {
        if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Update icons in Edit Mode.");
        AssetDatabase.Refresh();
        foreach(var row in GalleryRows)
        {
            var preset=Asset<UMAPreset>((string)row["name"]);
            preset.Icon=Texture(Folder+(string)row["key"]+"Portrait.png");
            EditorUtility.SetDirty(preset);
            foreach(var r in preset.WardrobeRecipes.Cast<UMAWardrobeRecipe>().Where(r=>r.PackedLoad().slotsV3[0].id.StartsWith("Gallery")))
            {
                ConfigureWardrobeCompatibility(r,PreviewPath(r));
                EditorUtility.SetDirty(r);
            }
        }
        AssetDatabase.SaveAssets();
    }

    static void GalleryCharacter(int i,JToken row)
    {
        string key=(string)row["key"],label=(string)row["name"];
        var fabric=Texture(Folder+key+"Fabric.png");
        UMAWardrobeRecipe Cloth(string suffix,string title,string slot) =>
            Hair(key+suffix,label+" "+title,fabric,wardrobeSlot:slot,shader:"UMA/Illustrated Fabric");
        UMAWardrobeRecipe Existing(string id) => ExistingPiece(id)
            ?? throw new InvalidDataException(id);
        MeshHideAsset Mask(string name,string target,Func<Vector3,bool> covered) =>
            CoveredSurface(key+name,UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(target),covered);
        bool Covered(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            if(x<(i==9?.17f:.213f) && p.z>1.088f && p.z<1.649f)return true;
            if(x<.07f && p.z>=1.55f && p.z<1.687f)return true;
            if(x>.557f && (i==4 || i==10 || (i==8 && x<.64f)))return true;
            float d=(x-.175f)*.71f+(1.621f-p.z)*.704f;
            return i!=9 && x>.177f && p.z>1.09f && d>-.025f && d<(i==5?.204f:i==6?.351f:.516f);
        }
        var outfit=Cloth("Outfit",(string)row["dress"],"Chest");
        outfit.suppressWardrobeSlots=new List<string>{"Legs","TopUnderlayer"};
        outfit.MeshHideAssets=new[]{"1002","1004","1005"}.Select(id=>Mask("Coverage"+id,Body+id,Covered)).ToList();
        EditorUtility.SetDirty(outfit);
        var parts=new List<UMATextRecipe>{outfit,Hair(key+"Hair",label+" "+(string)row["hair"],Texture(Folder+key+"HairColor.png"))};
        if(!string.IsNullOrEmpty((string)row["hat"]))parts.Add(Cloth("Headwear",(string)row["hat"],"Helmet"));
        int socks=(int)row["hosiery"];
        if(socks==i)
        {
            var r=Cloth("Hosiery",i==11?"Socks":"Stockings","Socks");
            float z=i switch{1=>.808f,3=>.810f,9=>.818f,10=>.792f,11=>.433f,12=>.856f,_=>throw new ArgumentException()};
            r.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(r, Body+"1004",p=>p.z<z-.006f)};
            EditorUtility.SetDirty(r);
            parts.Add(r);
        }
        else if(socks>0)parts.Add(Existing("Gallery"+socks+"Hosiery"));
        if(i==10)
        {
            var r=Cloth("Shoes","Brown Penny Loafers","Feet");
            bool Toe(Vector3 p)=>p.z<.032f||(p.y<-.044f && p.z<.069f);
            r.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(r, Body+"1004",Toe),PartCoverage(r, key+"Hosiery",Toe)};
            EditorUtility.SetDirty(r);
            parts.Add(r);
        }
        else if((string)row["shoes"] is string shoe) parts.Add(Existing(shoe));
        else
        {
            var r=Cloth("Boots","Boots","Feet");
            bool Inside(Vector3 p)=>p.z<(i==7?.468f:i==8?.492f:.266f);
            r.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(r, Body+"1004",Inside)};
            if(socks!=0)r.MeshHideAssets.Add(PartCoverage(r, key+"Hosiery",Inside));
            EditorUtility.SetDirty(r);
            parts.Add(r);
        }
        if (key == "Gallery1") parts.Add(WhiteUnderlayer());
        var pset=Asset<UMAPreset>(label);
        var eye=i switch {3 or 5 or 7 or 11=>Eyes.Cameo, _=>Eyes.Sakura};
        if(!ColorUtility.TryParseHtmlString("#"+(string)row["cols"][7],out var iris))throw new InvalidDataException(key);
        pset.WardrobeRecipes=parts.ToArray();
        pset.Definition=new AvatarDefinition{
            RaceName=RaceName,Wardrobe=parts.Select(r=>r.name).ToArray(),
            Colors=new[]{new SharedColorDef("Eyes",2){channels=new[]{new ColorDef(0,ColorDef.ToUInt(iris),0)}}},
            Dna=new[]{
                new DnaDef(ShionaHeadControls.EyeStyleDna,ShionaHeadControls.StyleValue(eye)),
                new DnaDef("mouthClosed",i is 6 or 8?0f:1f),new DnaDef("mouthWidth",i is 6 or 8?.68f:.29f),
                new DnaDef("armWidth",.33f),new DnaDef("legSeparation",.19f),
                new DnaDef("lowerWeight",.25f),new DnaDef("lowerMuscle",.21f),new DnaDef("feetSize",.38f)
            }.Concat(((JObject)row["dna"]).Properties().Select(d=> new DnaDef(d.Name,(float)d.Value))).ToArray()};
        pset.Icon=Texture(Folder+key+"Portrait.png");
        EditorUtility.SetDirty(pset);
        RegisterPreset(pset);
    }
}
