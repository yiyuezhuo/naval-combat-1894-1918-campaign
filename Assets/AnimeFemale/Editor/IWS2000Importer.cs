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
    [MenuItem("UMA/Import IWS 2000")]
    public static void ImportIws2000()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the IWS 2000 wardrobe in Edit Mode.");
        var index = UMAAssetIndexer.Instance;
        var fabric = Texture(Folder + "IWS2000Fabric.png");
        UMAWardrobeRecipe Piece(string suffix, string title, string slot, bool head = false)
        {
            string id = "IWS2000" + suffix;
            var recipe = Hair(id, title, suffix == "Hair" ? Texture(Folder + "IWS2000Strands.png") : fabric,
                wardrobeSlot: slot, shader: suffix == "Hair" ? "Universal Render Pipeline/Lit" : "UMA/Illustrated Fabric");
            if (head)
            {
                recipe.compatibleRaces = new List<string>{Human};
                foreach (var thumb in recipe.wardrobeRecipeThumbs) thumb.race = Human;
            }
            return recipe;
        }
        var outfit = Piece("Outfit", "IWS 2000 White Uniform and Wine-Lined Cape", "Chest");
        outfit.suppressWardrobeSlots = new List<string>{"Legs", "TopUnderlayer"};
        bool UnderUniform(Vector3 p)
        {
            float x = Mathf.Abs(p.x);
            if (x < .23f && p.z > 1.07f && p.z < 1.55f) return true;
            if (x < .14f && p.z >= 1.55f && p.z < 1.68f) return true;
            return (x > .184f && p.z > 1.13f) || (x > .38f && p.z > .87f);
        }
        outfit.MeshHideAssets = new[]{"1002","1004","1005"}.Select(id =>
            CoveredSurface("IWS2000ClothingCoverage"+id,index.GetAsset<SlotDataAsset>(Body+id),UnderUniform)).ToList();
        var shoes = Piece("Shoes", "IWS 2000 Blush Ankle-Strap Pumps", "Feet");
        bool InShoe(Vector3 p) => p.z < .034f || (p.y < -.067f && p.z < .063f);
        shoes.MeshHideAssets = new[]{Body+"1004","YukineHosiery"}.Select(id =>
            PartCoverage(shoes, id, InShoe)).ToList();
        var wig = Piece("Hair", "IWS 2000 Silver-Lilac Long Hair", "Hair", true);
        var hairMaterial=AssetDatabase.LoadAssetAtPath<Material>(Folder+"IWS2000Hair.mat");
        hairMaterial.shader=Shader.Find("Universal Render Pipeline/Lit");
        hairMaterial.SetTexture("_BaseMap",Texture(Folder+"IWS2000Strands.png"));
        hairMaterial.SetColor("_BaseColor",new Color(.80f,.80f,.87f,1f));
        hairMaterial.SetFloat("_Cull",0);
        hairMaterial.SetFloat("_Smoothness",.24f);
        hairMaterial.SetFloat("_SpecularHighlights",0);
        hairMaterial.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        hairMaterial.SetFloat("_AlphaClip",1);
        hairMaterial.SetFloat("_Cutoff",.42f);
        hairMaterial.EnableKeyword("_ALPHATEST_ON");
        hairMaterial.SetOverrideTag("RenderType","TransparentCutout");
        hairMaterial.renderQueue=(int)UnityEngine.Rendering.RenderQueue.AlphaTest;
        EditorUtility.SetDirty(hairMaterial);
        var clips = Piece("Clips", "IWS 2000 Black Ribbon Bow", "Helmet", true);

        var face = PortraitMakeup(index,"IWS2000","Asian Woman 1");
        face.MeshModifiers.Add(IwsPortraitFit(index));
        string portrait = Folder+"IWS2000Portrait.png";

        var parts = new[]{face, index.GetAsset<UMAWardrobeRecipe>("KyudoBrows_Recipe"), wig, clips, outfit,
            index.GetAsset<UMAWardrobeRecipe>("underwear_whiteLace_Recipe"),
            index.GetAsset<UMAWardrobeRecipe>("WhiteSchoolKneeSocks_Wardrobe"), shoes};
        if (parts.Any(r=>!r)) throw new InvalidOperationException("Missing IWS 2000 wardrobe component.");
        var basis = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder+"Kyudo Archer.asset").Definition;
        var dna = basis.Dna.ToDictionary(d=>d.Name,d=>d.Value);
        dna["eyeSize"]=.57f; dna["eyeRotation"]=.53f; dna["cheekSize"]=.61f; dna["jawsSize"]=.30f;
        dna["chinSize"]=.34f; dna["lipsSize"]=.47f; dna["mouthSize"]=.38f; dna["noseWidth"]=.39f;
        dna["waist"]=.36f; dna["shoulderWidth"]=.38f; dna["legsSize"]=.41f; dna["lowerWeight"]=.39f;
        var colors = basis.Colors.ToArray();
        for (int i=0;i<colors.Length;i++)
        {
            if (colors[i].name!="Eyes" && colors[i].name!="Brows") continue;
            var shared=colors[i];
            shared.channels=(ColorDef[])shared.channels.Clone();
            shared.channels[0].mCol=ColorDef.ToUInt(shared.name=="Eyes"?new Color32(143,58,76,255):new Color32(79,57,67,255));
            colors[i]=shared;
        }
        var preset = Asset<UMAPreset>("IWS 2000");
        preset.Definition = new AvatarDefinition{RaceName=Human, Wardrobe=parts.Select(r=>r.name).ToArray(),
            Colors=colors, Dna=dna.Select(kv=>new DnaDef(kv.Key,kv.Value)).ToArray()};
        preset.WardrobeRecipes=parts;
        if (File.Exists(portrait)) preset.Icon=Texture(portrait);
        RegisterPreset(preset);
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static MeshModifier IwsPortraitFit(UMAAssetIndexer index)
    {
        var head=index.GetAsset<SlotDataAsset>("KyudoHumanHead");
        var mesh=head.meshData;
        var boneNames=mesh.umaBones.ToDictionary(b=>b.hash,b=>b.name);
        var channels=mesh.boneNameHashes.Select(hash=>{
            boneNames.TryGetValue(hash,out string name);
            if (name?.Contains("LipsInferior")==true) return 1f;
            if (name?.Contains("LipsSuperior")==true) return -1f;
            return 0f;
        }).ToArray();
        string slot=string.IsNullOrEmpty(head.sourceSlot)?head.slotName:head.sourceSlot;
        var changes=new VertexDeltaAdjustmentCollection();
        int offset=0;
        for (int i=0;i<mesh.vertexCount;i++)
        {
            var p=mesh.vertices[i];
            float lip=0;
            for (int j=0;j<mesh.ManagedBonesPerVertex[i];j++)
            {
                var influence=mesh.ManagedBoneWeights[offset++];
                lip+=influence.weight*channels[influence.boneIndex];
            }
            float Field(float x,float y,float z,float rx,float ry,float rz)
            {
                var d=new Vector3((Mathf.Abs(p.x)-x)/rx,(p.y-y)/ry,(p.z-z)/rz);
                return Mathf.Exp(-d.sqrMagnitude);
            }
            float chin=Field(0,-.057f,1.747f,.039f,.024f,.026f);
            float cheek=Field(.054f,-.061f,1.810f,.020f,.025f,.028f);
            float mouth=Field(0,-.082f,1.779f,.031f,.018f,.013f);
            float tip=Field(0,-.094f,1.808f,.016f,.017f,.013f);
            var delta=new Vector3(.0038f*Mathf.Sign(p.x)*cheek-.115f*p.x*mouth,
                -.0027f*cheek+.0023f*tip,
                .0065f*chin+.0032f*mouth+.0026f*lip*mouth+.0015f*tip);
            if (delta.sqrMagnitude>1e-11f)
                changes.vertexAdjustments.Add(new VertexDeltaAdjustment{slotName=slot,vertexIndex=i,weight=1f,delta=delta});
        }
        var fit=Asset<MeshModifier>("IWS2000Features");
        fit.EditorModifiers=new List<MeshModifier.Modifier>{new MeshModifier.Modifier{ModifierName="IWS 2000 portrait",
            SlotName=slot,keepAsIs=true,manuallyModified=true,Scale=1,adjustments=changes}};
        fit.SyncRuntimeModifiersFromEditorModifiers();
        return fit;
    }
}

