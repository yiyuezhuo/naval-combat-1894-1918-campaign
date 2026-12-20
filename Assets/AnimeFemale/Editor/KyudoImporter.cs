using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class AnimeFemaleImporter
{
    [MenuItem("UMA/Import Kyudo Archer")]
    public static void ImportKyudo()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the archer in Edit Mode.");
        var index = UMAAssetIndexer.Instance;
        var fabric = Texture(Folder + "KyudoFabric.png");
        UMAWardrobeRecipe Piece(string suffix, string title, string category, bool humanHair = false)
        {
            string id = "Kyudo" + suffix;
            string part = WardrobeRecipeNames.PartId(id);
            string icon = Folder + part + "Preview.png";
            var recipe = Hair(id, title, humanHair ? Texture(Folder + "KyudoStrands.png") : fabric,
                wardrobeSlot: category, shader: "Universal Render Pipeline/Lit");
            recipe.compatibleRaces = humanHair ? new List<string>{Human} : new List<string>{Human,RaceName};
            var mat = AssetDatabase.LoadAssetAtPath<Material>(Folder + part + ".mat");
            mat.SetFloat("_Cull", (float)CullMode.Off);
            mat.SetFloat("_Smoothness", humanHair ? .23f : suffix=="Guard" ? .30f : .12f);
            if (humanHair)
            {
                mat.SetFloat("_SpecularHighlights", 0);
                mat.SetFloat("_EnvironmentReflections", 0);
                mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
                mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
                mat.SetFloat("_AlphaClip",1); mat.SetFloat("_Cutoff",.43f);
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType","TransparentCutout");
                mat.renderQueue=(int)RenderQueue.AlphaTest;
            }
            if(File.Exists(icon))
                recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r =>
                    new WardrobeRecipeThumb(r,AssetDatabase.LoadAssetAtPath<Sprite>(icon))).ToList();
            EditorUtility.SetDirty(mat);
            EditorUtility.SetDirty(recipe);
            return recipe;
        }

        var jacket=Piece("Jacket","White Cross-Collar Kyudogi","Chest");
        jacket.suppressWardrobeSlots = new List<string>{"TopUnderlayer"};
        bool UnderJacket(Vector3 p)
        {
            float x=Mathf.Abs(p.x);
            if (x<.202f && p.z>1.267f && p.z<1.554f) return true;
            if (p.y>.036f && x<.17f && p.z>1.54f && p.z<1.673f) return true;
            float d=(x-.175f)*.71f+(1.621f-p.z)*.704f;
            return x>.158f && p.z>1.29f && d>-.030f && d<.275f;
        }
        jacket.MeshHideAssets=new[]{"1002","1004","1005"}.Select(n=>CoveredSurface("KyudoJacketCoverage"+n,
            index.GetAsset<SlotDataAsset>(Body+n),UnderJacket)).ToList();
        var guard=Piece("Guard","Black Chest Protector","Shoulders");
        var skirt=Piece("Skirt","Indigo Pleated Skirt and Sash","Legs");
        var stockings=Piece("Hosiery","Blue-Edged Black Thigh-Highs","Socks");
        stockings.MeshHideAssets=new List<MeshHideAsset>{PartCoverage(stockings, Body+"1004", p=>p.z<.802f)};
        var shoes=Piece("Shoes","Black Practice Loafers","Feet");
        bool InShoe(Vector3 p)=>p.z<.035f||(p.y<-.065f&&p.z<.064f);
        shoes.MeshHideAssets=new[]{Body+"1004","KyudoHosiery"}.Select(n=>PartCoverage(shoes, n, InShoe)).ToList();
        var hair=Piece("Hair","Dark Brown Side Ponytail","Hair",true);

        var baseHead=index.GetAsset<SlotDataAsset>(Body+"1001");
        var head=ImportKyudoHead(index,baseHead);
        var lashes=KyudoLashes(index);
        var face=JohnJellicoeImporter.ImportFace(index, Folder, "Kyudo", FitKyudoFaceAccessories(index,baseHead,head,lashes.asset), "Adult_F", Human);
        // A complete head overlay gives this slot its own skin material and atlas.
        var packed=face.PackedLoad();
        var headSlot=packed.slotsV3.Single();
        headSlot.id=head.slotName;
        headSlot.isPlaceholderSlot=false;
        var recipe=UMAPackedRecipeBase.UnpackRecipe(packed);
        var eyes=KyudoEyes(index);
        recipe.slotDataList=new[]{recipe.slotDataList.Single(),lashes,eyes};
        recipe.sharedColors=recipe.sharedColors.Concat(eyes.GetOverlayList().Select(o=>o.colorData)).ToArray();
        face.Save(recipe);
        face.replaces=string.Empty;
        face.Hides=new List<string>{baseHead.slotName,"UMA30_Eyelashes","UMA30_Eyes"};
        var faceOverlay=index.GetAsset<OverlayDataAsset>("KyudoFace_Overlay");
        string normalPath=Folder+"KyudoFaceNormal.png";
        var normalImport=(TextureImporter)AssetImporter.GetAtPath(normalPath);
        if(normalImport.textureType!=TextureImporterType.NormalMap)
        {
            normalImport.textureType=TextureImporterType.NormalMap;
            normalImport.sRGBTexture=false;
            normalImport.SaveAndReimport();
        }
        var normal=Texture(normalPath);
        faceOverlay.textureList[1]=normal;
        faceOverlay.textureNames[1]=normal.name;
        var faceMask=Texture(Folder+"KyudoFaceMask.png", true);
        faceOverlay.textureList[2]=faceMask;
        faceOverlay.textureNames[2]=faceMask.name;
        var bodySkin=index.GetAsset<OverlayDataAsset>(baseHead.slotName);
        faceOverlay.textureList[3]=bodySkin.textureList[3];
        faceOverlay.textureNames[3]=bodySkin.textureList[3].name;
        faceOverlay.material=KyudoSkinMaterial(index,bodySkin.GetMaterial());
        faceOverlay.materialName=faceOverlay.material.name;
        EditorUtility.SetDirty(faceOverlay);
        face.DisplayValue="Asian Woman 2";
        EditorUtility.SetDirty(face);
        var brows=KyudoBrows(index);
        var underwear=index.GetAsset<UMAWardrobeRecipe>("underwear_whiteLace_Recipe");
        var parts=new[]{face,brows,hair,jacket,guard,skirt,underwear,stockings,shoes};
        if(parts.Any(p=>!p))throw new InvalidOperationException("Missing archer wardrobe piece.");

        var preset=Asset<UMAPreset>("Kyudo Archer");
        var colors=AssetDatabase.LoadAssetAtPath<UMAPreset>("Assets/UMA/UMA3/Presets/Annie.asset").Definition.Colors
            .Where(c=>new[]{"Skin","Eyes","Brows","Hair","Sclera"}.Contains(c.name)).ToArray();
        for(int i=0;i<colors.Length;i++)
        {
            var c=colors[i];
            if(c.name=="Eyes"||c.name=="Brows"||c.name=="Sclera")
            {
                c.channels=(ColorDef[])c.channels.Clone();
                c.channels[0].mCol=ColorDef.ToUInt(c.name=="Eyes"?new Color32(148,99,82,255):
                    c.name=="Sclera"?new Color32(217,204,201,255):new Color32(94,74,65,255));
                c.channels[0].aCol=0;
                colors[i]=c;
            }
        }
        preset.Definition=new AvatarDefinition{RaceName=Human,Wardrobe=parts.Select(r=>r.name).ToArray(),Colors=colors,
            Dna=new[]{
                new DnaDef("headWidth",.48f),new DnaDef("headSize",.51f),new DnaDef("neckThickness",.37f),
                new DnaDef("foreheadSize",.51f),new DnaDef("eyeSize",.54f),new DnaDef("EyePosition",.52f),
                new DnaDef("eyeSpacing",.51f),new DnaDef("eyeRotation",.53f),
                new DnaDef("Happy_DNA",.55f),new DnaDef("BrowPosition",.51f),new DnaDef("jawsSize",.32f),new DnaDef("mandibleSize",.36f),
                new DnaDef("jawsPosition",.49f),new DnaDef("cheekSize",.54f),new DnaDef("cheekWidth",.50f),
                new DnaDef("lowCheekPronounced",.34f),new DnaDef("chinSize",.39f),new DnaDef("chinPronounced",.42f),
                new DnaDef("noseSize",.40f),new DnaDef("noseWidth",.42f),new DnaDef("nosePronounced",.43f),
                new DnaDef("noseInclination",.49f),new DnaDef("lipsSize",.48f),new DnaDef("mouthSize",.43f),
                new DnaDef("shoulderWidth",.42f),new DnaDef("waist",.40f),new DnaDef("armWidth",.39f),
                new DnaDef("upperWeight",.41f),new DnaDef("lowerWeight",.42f),new DnaDef("legsSize",.44f),
                new DnaDef("breastSize",.45f),new DnaDef("feetSize",.44f)
            }};
        preset.WardrobeRecipes=parts;
        if(File.Exists(Folder+"KyudoPortrait.png"))preset.Icon=Texture(Folder+"KyudoPortrait.png");
        EditorUtility.SetDirty(preset);
        RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static UMAWardrobeRecipe KyudoBrows(UMAAssetIndexer index)
    {
        var template=index.GetAsset<UMAWardrobeRecipe>("HDEyeBrows_Thin_Wardrobe");
        var source=index.GetAsset<OverlayDataAsset>("UMA30_Eyebrows_Eyebrow2_Overlay");
        var overlay=Asset<OverlayDataAsset>("KyudoBrows_Overlay");
        EditorUtility.CopySerialized(source,overlay);
        overlay.name="KyudoBrows_Overlay";
        overlay._oldOverlayName="";
        var color=Texture(Folder+"KyudoBrows.png");
        overlay.textureList[0]=color;
        overlay.textureNames[0]=color.name;
        overlay.alphaMask=Texture(Folder+"KyudoBrowsMask.png",true);
        EditorUtility.SetDirty(overlay);
        RoseDressImporter.Register(index,overlay,overlay.overlayName);

        var recipe=Asset<UMAWardrobeRecipe>("KyudoBrows_Recipe");
        recipe.DisplayValue="Kyudo Soft Brows";
        recipe.recipeType=template.recipeType;
        recipe.wardrobeSlot=template.wardrobeSlot;
        recipe.compatibleRaces=new List<string>{Human};
        recipe.recipeString=template.recipeString.Replace(source.overlayName,overlay.overlayName);
        string icon=Folder+"KyudoBrowsPreview.png";
        if(File.Exists(icon))
        {
            WardrobeThumbnailUtility.Configure(icon);
            recipe.wardrobeRecipeThumbs=new List<WardrobeRecipeThumb>{
                new WardrobeRecipeThumb(Human,AssetDatabase.LoadAssetAtPath<Sprite>(icon))};
        }
        EditorUtility.SetDirty(recipe);
        RoseDressImporter.Register(index,recipe,recipe.name);
        return recipe;
    }

    static SlotData KyudoEyes(UMAAssetIndexer index)
    {
        // Keep the race eye bones, UVs, iris overlay and both live colour channels.
        var baseRecipe=new UMAData.UMARecipe();
        index.GetAsset<RaceData>(Human).baseRaceRecipe.Load(baseRecipe,index);
        var eyes=baseRecipe.slotDataList.Single(s=>s!=null&&s.slotName=="UMA30_Eyes");
        var slot=Asset<SlotDataAsset>("KyudoEyes_slot");
        EditorUtility.CopySerialized(eyes.asset,slot);
        slot.PrepareForAssetPath(AssetDatabase.GetAssetPath(slot),"KyudoEyes");
        EditorUtility.SetDirty(slot);
        RoseDressImporter.Register(index,slot,slot.slotName);
        eyes.asset=slot;

        var sclera=eyes.GetOverlay(0);
        var source=sclera.asset;
        var overlay=Asset<OverlayDataAsset>("KyudoEyeSurface_Overlay");
        EditorUtility.CopySerialized(source,overlay);
        overlay.name="KyudoEyeSurface_Overlay";
        overlay._oldOverlayName="";
        var surface=Asset<UMAMaterial>("KyudoEyeSurfaceMaterial");
        EditorUtility.CopySerialized(source.GetMaterial(),surface);
        surface.name="KyudoEyeSurfaceMaterial";
        string path=Folder+"KyudoEyeSurface.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material)
        {
            material=new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material,path);
        }
        // The glossy reflection follows the convex globe normals and actual scene lights.
        material.SetFloat("_Metallic",0f);
        material.SetFloat("_Smoothness",.77f);
        material.SetFloat("_BumpScale",0f);
        material.DisableKeyword("_NORMALMAP");
        surface.material=material;
        overlay.material=surface;
        overlay.materialName=surface.name;
        sclera.asset=overlay;
        EditorUtility.SetDirty(material);
        EditorUtility.SetDirty(surface);
        EditorUtility.SetDirty(overlay);
        RoseDressImporter.Register(index,surface,surface.name);
        RoseDressImporter.Register(index,overlay,overlay.overlayName);
        return eyes;
    }

    static SlotData KyudoLashes(UMAAssetIndexer index)
    {
        var sourceSlot=index.GetAsset<SlotDataAsset>("UMA30_Eyelashes");
        var slot=Asset<SlotDataAsset>("KyudoSoftLashes_slot");
        EditorUtility.CopySerialized(sourceSlot,slot);
        slot.PrepareForAssetPath(AssetDatabase.GetAssetPath(slot),"KyudoSoftLashes");
        EditorUtility.SetDirty(slot);
        RoseDressImporter.Register(index,slot,slot.slotName);

        var sourceOverlay=index.GetAsset<OverlayDataAsset>("UMA30_Eyelashes_UMA_EYELASHES");
        var overlay=Asset<OverlayDataAsset>("KyudoSoftLashes_Overlay");
        EditorUtility.CopySerialized(sourceOverlay,overlay);
        overlay.name="KyudoSoftLashes_Overlay";
        overlay._oldOverlayName="";
        var path=Folder+"KyudoLashes.png";
        var importer=(TextureImporter)AssetImporter.GetAtPath(path);
        if(!importer.mipMapsPreserveCoverage || !importer.alphaIsTransparency)
        {
            importer.alphaIsTransparency=true;
            importer.mipMapsPreserveCoverage=true;
            importer.alphaTestReferenceValue=.5f;
            importer.SaveAndReimport();
        }
        var texture=Texture(path);
        overlay.textureList[0]=texture;
        overlay.textureNames[0]=texture.name;
        EditorUtility.SetDirty(overlay);
        RoseDressImporter.Register(index,overlay,overlay.overlayName);
        var data=new SlotData(slot);
        var fibre=new OverlayData(overlay);
        fibre.colorData.color=Color.white;
        data.AddOverlay(fibre);
        return data;
    }

    static UMAMaterial KyudoSkinMaterial(UMAAssetIndexer index, UMAMaterial stock)
    {
        string path=Folder+"KyudoPortraitSkin.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(!material)
        {
            material=new Material(stock.material);
            AssetDatabase.CreateAsset(material,path);
        }
        material.CopyPropertiesFromMaterial(stock.material);
        material.SetFloat("_BumpScale",.34f);
        material.SetFloat("_SkinIOR",1.30f);
        material.SetFloat("_OilLobeWeight",.012f);
        material.SetFloat("_Detail_Normal_Scale",.08f);
        material.SetFloat("_Detail_Gloss_Scale",.04f);
        material.SetVector("_Smoothness_Remap",new Vector4(.12f,.34f,0,0));
        EditorUtility.SetDirty(material);
        var skin=Asset<UMAMaterial>("KyudoPortraitSkinMaterial");
        EditorUtility.CopySerialized(stock,skin);
        skin.name="KyudoPortraitSkinMaterial";
        skin.material=material;
        EditorUtility.SetDirty(skin);
        RoseDressImporter.Register(index,skin,skin.name);
        return skin;
    }

    static SlotDataAsset ImportKyudoHead(UMAAssetIndexer index, SlotDataAsset source)
    {
        const string id="KyudoHumanHead";
        var positions=new List<Vector3>();
        var normals=new List<Vector3>();
        foreach(string line in File.ReadLines("ArtSource/AnimeFemale/KyudoHead.obj"))
        {
            bool vertex=line.StartsWith("v ",StringComparison.Ordinal);
            if(!vertex&&!line.StartsWith("vn ",StringComparison.Ordinal)) continue;
            var fields=line.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
            float Value(int i)=>float.Parse(fields[i],CultureInfo.InvariantCulture);
            (vertex?positions:normals).Add(new Vector3(Value(1),Value(2),Value(3)));
        }
        if(positions.Count!=source.meshData.vertexCount || normals.Count!=positions.Count)
            throw new InvalidDataException("Kyudo head does not match the Human Female rig layout.");
        var slot=Asset<SlotDataAsset>(id+"_slot");
        EditorUtility.CopySerialized(source,slot);
        slot.PrepareForAssetPath(AssetDatabase.GetAssetPath(slot),id);
        var m=slot.meshData;
        for(int i=0;i<positions.Count;i++)
        {
            var tangent=m.tangents[i];
            var turn=Quaternion.FromToRotation(m.normals[i], normals[i]);
            var direction=turn*new Vector3(tangent.x,tangent.y,tangent.z);
            m.tangents[i]=new Vector4(direction.x,direction.y,direction.z,tangent.w);
        }
        m.vertices=positions.ToArray();
        m.normals=normals.ToArray();
        m.PrepareBuildData();
        EditorUtility.SetDirty(slot);
        RoseDressImporter.Register(index,slot,id);
        return slot;
    }

    static MeshModifier FitKyudoFaceAccessories(UMAAssetIndexer index, SlotDataAsset source, SlotDataAsset fitted, SlotDataAsset lashes)
    {
        var asset=Asset<MeshModifier>("KyudoFeatures");
        var result=new List<MeshModifier.Modifier>();
        var skin=source.meshData.vertices;
        var eyeRegion=Enumerable.Range(0,skin.Length).Where(i=>skin[i].z>1.824f &&
            skin[i].z<1.907f && skin[i].y<-.036f).ToArray();
        foreach(var slot in new[]{index.GetAsset<SlotDataAsset>("UMA30_Eyebrows"),lashes})
        {
            string id=slot.slotName;
            var adjustments=new VertexDeltaAdjustmentCollection();
            for(int i=0;i<slot.meshData.vertexCount;i++)
            {
                var pos=slot.meshData.vertices[i];
                Vector3 delta=Vector3.zero;
                float sum=0;
                foreach(int j in eyeRegion)
                {
                    float distance=(skin[j]-pos).sqrMagnitude;
                    if(distance>.00025f) continue;
                    float w=1f/Mathf.Pow(.000004f+distance,2);
                    delta+=(fitted.meshData.vertices[j]-skin[j])*w;
                    sum+=w;
                }
                if(sum==0) continue;
                delta/=sum;
                if(id=="UMA30_Eyebrows")delta.y-=.0012f;
                else if(slot.meshData.uv[i].y>.5f)
                {
                    float pupil=(Mathf.Abs(pos.x)-.034f)/.012f;
                    delta.z+=.00085f*Mathf.Exp(-pupil*pupil);
                    delta.y-=.00045f;
                }
                adjustments.vertexAdjustments.Add(new VertexDeltaAdjustment {
                    slotName=slot.sourceSlot,vertexIndex=i,weight=1f,delta=delta});
            }
            result.Add(new MeshModifier.Modifier{ModifierName="Kyudo "+id,SlotName=slot.sourceSlot,
                manuallyModified=true,keepAsIs=true,Scale=1,adjustments=adjustments});
        }
        var mouth=index.GetAsset<SlotDataAsset>("UMA30_InnerMouth");
        var dentalFit=new VertexDeltaAdjustmentCollection();
        var mesh=mouth.meshData;
        int upperArch=UMAUtils.StringToHash("HeadAdjust");
        int lowerArch=UMAUtils.StringToHash("Mandible");
        int weightIndex=0;
        for(int i=0;i<mesh.vertexCount;i++)
        {
            Vector3 delta=Vector3.zero;
            for(int j=0;j<mesh.ManagedBonesPerVertex[i];j++)
            {
                var influence=mesh.ManagedBoneWeights[weightIndex++];
                int bone=mesh.boneNameHashes[influence.boneIndex];
                // Move each rigid dental arch with its gum. The lip lining and tongue keep their bind positions.
                if(bone==upperArch)delta+=influence.weight*new Vector3(0,.0028f,.0024f);
                if(bone==lowerArch)delta+=influence.weight*new Vector3(0,.0024f,-.0030f);
            }
            if(delta==Vector3.zero)continue;
            dentalFit.vertexAdjustments.Add(new VertexDeltaAdjustment {
                slotName=mouth.sourceSlot,vertexIndex=i,weight=1f,delta=delta});
        }
        result.Add(new MeshModifier.Modifier{ModifierName="Kyudo dental fit",SlotName=mouth.sourceSlot,
            manuallyModified=true,keepAsIs=true,Scale=1,adjustments=dentalFit});
        asset.EditorModifiers=result;
        asset.SyncRuntimeModifiersFromEditorModifiers();
        EditorUtility.SetDirty(asset);
        return asset;
    }
}
