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
    static UMAWardrobeRecipe PortraitMakeup(UMAAssetIndexer index,string id,string title)
    {
        // Share the fitted Human Female head, eye surface and blink rig. The makeup
        // belongs to this Face recipe, so other users of the head keep their own skin.
        var source = index.GetAsset<UMAWardrobeRecipe>("KyudoFace_Recipe");
        var face = Asset<UMAWardrobeRecipe>(id+"Face_Recipe");
        EditorUtility.CopySerialized(source, face);
        face.name = id+"Face_Recipe";
        face.DisplayValue = title;
        var makeupRecipe = new UMAData.UMARecipe();
        source.Load(makeupRecipe,index);
        var skin = makeupRecipe.slotDataList.Single(s => s != null && s.slotName == "KyudoHumanHead").GetOverlay(0);
        var makeup = Asset<OverlayDataAsset>(id+"Face_Overlay");
        EditorUtility.CopySerialized(skin.asset,makeup);
        makeup.name = id+"Face_Overlay";
        makeup._oldOverlayName = "";
        makeup.textureList[0] = Texture(Folder+id+"Face.png");
        makeup.textureNames[0] = makeup.textureList[0].name;
        Index(makeup);
        skin.asset = makeup;
        face.Save(makeupRecipe);
        face.MeshModifiers = new List<MeshModifier>(source.MeshModifiers);
        face.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>();
        string preview = Folder+id+"FacePreview.png";
        if (File.Exists(preview))
        {
            WardrobeThumbnailUtility.Configure(preview);
            face.wardrobeRecipeThumbs.Add(new WardrobeRecipeThumb(Human,AssetDatabase.LoadAssetAtPath<Sprite>(preview)));
        }
        Index(face);
        return face;
    }

    [MenuItem("UMA/Import White High Priest")]
    public static void ImportWhiteHighPriest()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import White High Priest in Edit Mode.");
        const string id="WhiteHighPriest";
        var index=UMAAssetIndexer.Instance;
        var fabric=Texture(Folder+id+"Fabric.png");
        var robe=Hair(id+"Robe","White High Priest Embroidered Robe",fabric,wardrobeSlot:"Chest",shader:"UMA/Illustrated Fabric");
        robe.suppressWardrobeSlots=new List<string>{"Legs","TopUnderlayer"};
        bool Covered(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            if(x<.24f && p.z<1.55f) return true;
            if(x<.136f && p.z>=1.55f && p.z<1.665f) return true;
            float along=(x-.175f)*.71f+(1.621f-p.z)*.704f;
            return x>.18f && p.z>1.10f && along>0 && along<.50f;
        }
        robe.MeshHideAssets=DressCoverage(id+"Coverage",Covered);
        var hair=Hair(id+"Hair","Honey Chestnut Side-Swept Waves",Texture(Folder+id+"Strands.png"),shader:"Universal Render Pipeline/Lit");
        var material=AssetDatabase.LoadAssetAtPath<Material>(Folder+id+"Hair.mat");
        var style=AssetDatabase.LoadAssetAtPath<Material>(Folder+"IWS2000Hair.mat");
        material.CopyPropertiesFromMaterial(style);
        material.SetTexture("_BaseMap",Texture(Folder+id+"Strands.png"));
        material.SetColor("_BaseColor",Color.white);
        EditorUtility.SetDirty(material);
        var cap=Hair(id+"Cap","Gathered White Cap with Cobalt Ribbon",fabric,wardrobeSlot:"Helmet",shader:"UMA/Illustrated Fabric");
        foreach(var headpiece in new[]{hair,cap})
        {
            headpiece.compatibleRaces=new List<string>{Human};
            foreach(var thumb in headpiece.wardrobeRecipeThumbs) thumb.race=Human;
        }
        var face=PortraitMakeup(index,id,"Asian Woman 4");
        face.MeshModifiers.Add(WhitePriestSmile(index));
        var parts=new[]{face,index.GetAsset<UMAWardrobeRecipe>("KyudoBrows_Recipe"),hair,cap,robe,
            index.GetAsset<UMAWardrobeRecipe>("underwear_whiteLace_Recipe"),index.GetAsset<UMAWardrobeRecipe>("WhiteCrossBoots_Wardrobe")};
        if(parts.Any(r=>!r)) throw new InvalidOperationException("Incomplete White High Priest wardrobe.");
        var basis=AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder+"Kyudo Archer.asset").Definition;
        var dna=basis.Dna.ToDictionary(d=>d.Name,d=>d.Value);
        dna["headWidth"]=.51f; dna["cheekSize"]=.63f; dna["chinSize"]=.34f; dna["jawsSize"]=.36f;
        dna["eyeSize"]=.47f; dna["eyeRotation"]=.53f; dna["eyeSpacing"]=.48f; dna["BrowPosition"]=.48f;
        dna["mouthSize"]=.42f; dna["lipsSize"]=.48f; dna["Happy_DNA"]=.61f;
        dna["noseWidth"]=.44f; dna["shoulderWidth"]=.39f; dna["waist"]=.38f;
        var colors=basis.Colors.ToArray();
        for(int i=0;i<colors.Length;i++)
        {
            var c=colors[i];
            if(c.name!="Eyes" && c.name!="Brows") continue;
            c.channels=(ColorDef[])c.channels.Clone();
            c.channels[0].mCol=ColorDef.ToUInt(c.name=="Eyes"?new Color32(111,73,56,255):new Color32(109,74,48,255));
            colors[i]=c;
        }
        var preset=Asset<UMAPreset>("White High Priest");
        preset.WardrobeRecipes=parts;
        preset.Definition=new AvatarDefinition{RaceName=Human,Wardrobe=parts.Select(r=>r.name).ToArray(),
            Dna=dna.Select(kv=>new DnaDef(kv.Key,kv.Value)).ToArray(),Colors=colors};
        string portrait=Folder+id+"Portrait.png";
        if(File.Exists(portrait)) preset.Icon=Texture(portrait);
        RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static MeshModifier WhitePriestSmile(UMAAssetIndexer index)
    {
        var head=index.GetAsset<SlotDataAsset>("KyudoHumanHead");
        var mesh=head.meshData;
        var slot=string.IsNullOrEmpty(head.sourceSlot)?head.slotName:head.sourceSlot;
        var corners=new VertexDeltaAdjustmentCollection();
        var names=mesh.umaBones.ToDictionary(b=>b.hash,b=>b.name);
        var lipDirection=mesh.boneNameHashes.Select(h=>{
            if (!names.TryGetValue(h,out var name)) return 0f;
            if (name.Contains("LipsInferior")) return 1f;
            return name.Contains("LipsSuperior") ? -1f : 0f;
        }).ToArray();
        int offset=0;
        for (int i=0;i<mesh.vertexCount;i++)
        {
            float closure=0;
            for (int j=0;j<mesh.ManagedBonesPerVertex[i];j++)
            {
                var weight=mesh.ManagedBoneWeights[offset++];
                closure+=lipDirection[weight.boneIndex]*weight.weight;
            }
            var p=mesh.vertices[i];
            float distance=Mathf.Pow((p.y+.081f)/.020f,2)+Mathf.Pow((p.z-1.778f)/.010f,2);
            float corner=Mathf.Exp(-distance-Mathf.Pow((Mathf.Abs(p.x)-.022f)/.010f,2));
            float centre=Mathf.Exp(-distance-Mathf.Pow(p.x/.023f,2));
            var delta=new Vector3(Mathf.Sign(p.x)*.0018f*corner,0,.0036f*corner+.0034f*centre*closure);
            if(delta.sqrMagnitude>1e-11f)
                corners.vertexAdjustments.Add(new VertexDeltaAdjustment{slotName=slot,vertexIndex=i,weight=1f,delta=delta});
        }
        var fit=Asset<MeshModifier>("WhiteHighPriestSmile");
        fit.EditorModifiers=new List<MeshModifier.Modifier>{new MeshModifier.Modifier{
            ModifierName="White High Priest resting smile",SlotName=slot,keepAsIs=true,manuallyModified=true,Scale=1,adjustments=corners}};
        fit.SyncRuntimeModifiersFromEditorModifiers();
        return fit;
    }
}
