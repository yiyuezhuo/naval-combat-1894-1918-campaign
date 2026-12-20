using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class NavalOfficerPortraitImporter
{
    const string Source = "ArtSource/Wardrobe/NavalOfficers/";
    const string Output = "Assets/ImportedWardrobe/NavalOfficers/";

    sealed class Officer
    {
        public string id { get; set; }
        public string name { get; set; }
        public string uniform { get; set; }
        public string brows { get; set; }
        public string iris { get; set; }
        public bool removeCape { get; set; }
        public bool bareScalp { get; set; }
        public float moustacheWing { get; set; }
        public string[] hair { get; set; }
        public string[] browHair { get; set; }
        public string[] beards { get; set; }
        public string[] moustacheColor { get; set; }
        public float length { get; set; }
        public float taper { get; set; }
        public Dictionary<string,float> dna { get; set; }
        public FaceShape shape { get; set; }
    }

    internal sealed class FaceShape
    {
        public float ala { get; set; }
        public float bridge { get; set; }
        public float jaw { get; set; }
        public float chinDrop { get; set; }
        public float mouthCornerDrop { get; set; }
        public float lid { get; set; }
    }

    [MenuItem("Tools/Wardrobe/Import Japanese Russian and Qing Officers")]
    public static void Import() => ImportPresets(Source);

    internal static void ImportPresets(string source)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the officer presets in Edit Mode.");

        var uniforms = JsonConvert.DeserializeObject<Dictionary<string,string>>(File.ReadAllText(source+"uniforms.json"));
        var officers = JsonConvert.DeserializeObject<Officer[]>(File.ReadAllText(source+"officers.json"));
        var index = UMAAssetIndexer.Instance;
        var race = index.GetRace("Human Male 3.0");
        var body = new UMAData.UMARecipe();
        race.baseRaceRecipe.Load(body,race);
        var head = body.slotDataList.Single(s => s?.slotName == "UMA30_Body_UDIM1001_baked_Human Male 3.0").asset;
        foreach (var officer in officers)
        {
            var definition = AvatarDefinition.FromCompressedString(uniforms[officer.uniform]);
            string folder = Output + officer.id + "/";
            var original = definition.Wardrobe.Where(n => !string.IsNullOrEmpty(n))
                .Select(n => RequireRecipe(index,n)).ToArray();
            var faceBase = original.Single(r => r.wardrobeSlot == "Face").name.Replace("_Wardrobe","");
            var face = JohnJellicoeImporter.ImportFace(index,folder,officer.id,ShapeHead(officer.id,officer.shape,folder,head),faceBase);
            var beard = officer.beards.Length > 0 ? MakeBeard(index,officer,folder,definition.RaceName) : null;
            var brows = RequireRecipe(index,officer.brows);
            var wardrobe = original.Where(r => r.wardrobeSlot != "Face" && r.wardrobeSlot != "Beard" &&
                r.wardrobeSlot != "Eyebrows" && !(officer.bareScalp && r.wardrobeSlot == "Hair") &&
                !(officer.removeCape && r.name == "ChineseNavyCapeMale_Recipe"))
                .Concat(beard == null ? new[]{face,brows} : new[]{face,beard,brows}).ToArray();
            definition.Wardrobe = wardrobe.Select(r => r.name).ToArray();
            definition.Dna = definition.Dna.Where(d => !officer.dna.ContainsKey(d.Name)).Concat(
                officer.dna.Select(kv => new DnaDef(kv.Key,kv.Value))).ToArray();
            var hairProperties = HairProperties(officer.hair);
            for (int i = 0; i < definition.Colors.Length; i++)
            {
                ref var color = ref definition.Colors[i];
                if (color.name == "Hair") color.shaderParms = hairProperties;
                if (color.name == "Eyes") color.channels[0].mCol = ColorDef.ToUInt(ParseColor(officer.iris));
                if (color.name == "Skin") color.shaderParms = color.shaderParms.Concat(new[] {
                    "Vector;0.10,0.35,0,0;_Smoothness_Remap","Float;0.07;_OilLobeWeight" }).ToArray();
            }
            var browHair = officer.browHair ?? officer.hair;
            var browsColor = new SharedColorDef("Brows",3) {
                channels = new[]{new ColorDef(0,ColorDef.ToUInt(ParseColor(browHair[1])),0)},
                shaderParms = HairProperties(browHair) };
            definition.Colors = definition.Colors.Where(c => c.name != "Brows").Append(browsColor).ToArray();
            var preset = RoseDressImporter.Asset<UMAPreset>(folder+officer.name+".asset");
            preset.Definition = definition;
            preset.WardrobeRecipes = wardrobe;
            preset.Icon = AssetDatabase.LoadAssetAtPath<Texture2D>(folder+officer.id+"Portrait.png");
            EditorUtility.SetDirty(preset);
            AnimeFemaleImporter.RegisterPreset(preset);
        }
        index.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static Color32 ParseColor(string hex)
    {
        if (!ColorUtility.TryParseHtmlString("#"+hex,out var color))
            throw new FormatException("Invalid portrait colour "+hex);
        return color;
    }

    static string[] HairProperties(string[] colors) => new[] {
        $"Color;#{colors[0]}FF;_RootColor",$"Color;#{colors[1]}FF;_BaseColor",$"Color;#{colors[2]}FF;_Tip_Color" };

    internal static MeshModifier ShapeHead(string id,FaceShape shape,string folder,SlotDataAsset head)
    {
        string key = head.sourceSlot;
        var offsets = new VertexDeltaAdjustmentCollection();
        for (int i=0;i<head.meshData.vertexCount;i++)
        {
            Vector3 p = head.meshData.vertices[i];
            float Field(float x,float y,float z,float rx,float ry,float rz)
            {
                var d = new Vector3((Mathf.Abs(p.x)-x)/rx,(p.y-y)/ry,(p.z-z)/rz);
                return Mathf.Exp(-d.sqrMagnitude);
            }
            float ala = Field(.016f,-.094f,1.809f,.010f,.014f,.009f);
            float bridge = Field(0,-.092f,1.833f,.011f,.020f,.022f);
            float jaw = Field(.049f,-.038f,1.761f,.020f,.040f,.023f);
            float chin = Field(0,-.069f,1.740f,.038f,.031f,.018f);
            float upperLid = Field(.035f,-.065f,1.857f,.014f,.008f,.003f);
            float mouthCorner = Field(.025f,-.077f,1.778f,.011f,.012f,.009f);
            Vector3 delta = .001f * new Vector3(Mathf.Sign(p.x)*(ala*shape.ala+jaw*shape.jaw),
                -bridge*shape.bridge,-chin*shape.chinDrop-upperLid*shape.lid-mouthCorner*shape.mouthCornerDrop);
            if (delta.sqrMagnitude > 2.5e-11f)
                offsets.vertexAdjustments.Add(new VertexDeltaAdjustment{slotName=key,vertexIndex=i,weight=1f,delta=delta});
        }
        var sculpt = RoseDressImporter.Asset<MeshModifier>(folder+id+"Features.asset");
        sculpt.EditorModifiers = new List<MeshModifier.Modifier> { new MeshModifier.Modifier {
            ModifierName=id,SlotName=key,Scale=1f,manuallyModified=true,keepAsIs=true,adjustments=offsets }};
        sculpt.SyncRuntimeModifiersFromEditorModifiers();
        EditorUtility.SetDirty(sculpt);
        return sculpt;
    }

    static UMATextRecipe RequireRecipe(UMAAssetIndexer index,string name)
    {
        var recipe = index.GetRecipe(name,false);
        if (!recipe) throw new InvalidOperationException("Missing officer wardrobe recipe: "+name);
        return recipe;
    }

    static UMATextRecipe MakeBeard(UMAAssetIndexer index,Officer officer,string folder,string race)
    {
        var first = RequireRecipe(index,officer.beards[0]);
        if (officer.beards.Length == 1 && officer.length == 0f && officer.moustacheWing == 0f) return first;
        var assembled = new UMAData.UMARecipe();
        first.Load(assembled,index);
        foreach (var name in officer.beards.Skip(1))
        {
            var addition = new UMAData.UMARecipe();
            RequireRecipe(index,name).Load(addition,index);
            assembled.Merge(addition,false);
        }
        var beard = RoseDressImporter.Asset<UMAWardrobeRecipe>(folder+officer.id+"Beard_Recipe.asset");
        if (officer.moustacheColor != null)
        {
            foreach (var slot in assembled.slotDataList.Where(s => s.slotName.StartsWith("Mustache_",StringComparison.Ordinal)))
            {
                var overlay = slot.GetOverlay(0);
                var tint = overlay.colorData.Clone();
                tint.name = string.Empty;
                tint.PropertyBlock = new UMAMaterialPropertyBlock();
                tint.PropertyBlock.SetPropertyStrings(HairProperties(officer.moustacheColor));
                overlay.colorData = tint;
            }
        }
        var beardSlots = assembled.slotDataList;
        assembled.slotDataList = beardSlots.Append(BeardRoots(index,officer,folder)).ToArray();
        beard.DisplayValue = officer.id + " Facial Hair";
        beard.recipeType = "Wardrobe";
        beard.wardrobeSlot = "Beard";
        beard.compatibleRaces = new List<string>{race};
        beard.Save(assembled);
        var shape = RoseDressImporter.Asset<MeshModifier>(folder+officer.id+"BeardShape.asset");
        shape.EditorModifiers = new List<MeshModifier.Modifier>();
        foreach (var slot in beardSlots)
        {
            bool wing = officer.moustacheWing > 0 && slot.slotName.StartsWith("Mustache_",StringComparison.Ordinal);
            if (!wing && !slot.slotName.StartsWith("Beard_",StringComparison.Ordinal)) continue;
            string key = slot.asset.sourceSlot;
            var adjustment = new VertexDeltaAdjustmentCollection();
            var vertices = slot.asset.meshData.vertices;
            for (int i = 0; i < vertices.Length; i++)
            {
                // Card roots at the mouth and along the cheek keep their stock binding.
                var p = vertices[i];
                float end = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(1.759f,1.718f,p.z));
                float center = Mathf.Exp(-Mathf.Pow(p.x/.044f,2));
                var delta = new Vector3(-officer.taper * end * p.x,-.002f * center * end,
                    -officer.length * end * (.35f+.65f*center));
                if (wing)
                {
                    float tip = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.021f,.044f,Mathf.Abs(p.x)));
                    delta = new Vector3(Mathf.Sign(p.x)*tip,-.10f*tip,
                        .77f*tip*tip-.37f*Mathf.Sin(Mathf.PI*tip)) * officer.moustacheWing;
                }
                if (delta.sqrMagnitude == 0f) continue;
                adjustment.vertexAdjustments.Add(new VertexDeltaAdjustment {
                    vertexIndex=i,slotName=key,weight=1f,delta=delta });
            }
            shape.EditorModifiers.Add(new MeshModifier.Modifier {
                ModifierName=officer.id,SlotName=key,Scale=1f,manuallyModified=true,keepAsIs=true,
                adjustments=adjustment });
        }
        shape.SyncRuntimeModifiersFromEditorModifiers();
        EditorUtility.SetDirty(shape);
        beard.MeshModifiers = new List<MeshModifier>{shape};
        string icon = folder+officer.id+"BeardPreview.png";
        if (AssetDatabase.LoadAssetAtPath<Texture2D>(icon))
        {
            WardrobeThumbnailUtility.Configure(icon);
            beard.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>{
                new WardrobeRecipeThumb(race,AssetDatabase.LoadAssetAtPath<Sprite>(icon)) };
        }
        RoseDressImporter.Register(index,beard,beard.name);
        EditorUtility.SetDirty(beard);
        return beard;
    }

    // Use the same skinned lip/chin surface as Scheer, with a separately indexed
    // cutout material. Removing the beard removes its short inner hairs too.
    static SlotData BeardRoots(UMAAssetIndexer index,Officer officer,string folder)
    {
        var shell = index.GetAsset<SlotDataAsset>("ImperialNavyFacialHairMale");
        var original = index.GetAsset<OverlayDataAsset>("ImperialNavyFacialHair_Overlay");
        string stem = folder + officer.id + "BeardRoots";
        var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(stem+".png");
        if (!texture) throw new InvalidOperationException("Missing beard texture "+stem);
        var material = RoseDressImporter.Asset(stem+".mat",() => new Material(original.material.material));
        material.CopyPropertiesFromMaterial(original.material.material);
        material.SetTexture("_BaseMap",texture);
        var umaMaterial = RoseDressImporter.Asset<UMAMaterial>(stem+"_UMAMaterial.asset");
        umaMaterial.material = material;
        umaMaterial.materialType = UMAMaterial.MaterialType.UseExistingMaterial;
        umaMaterial.channels = Array.Empty<UMAMaterial.MaterialChannel>();
        var overlay = RoseDressImporter.Asset<OverlayDataAsset>(stem+"_Overlay.asset");
        overlay.material = umaMaterial;
        RoseDressImporter.Register(index,umaMaterial,umaMaterial.name);
        RoseDressImporter.Register(index,overlay,overlay.name);
        EditorUtility.SetDirty(material);
        EditorUtility.SetDirty(umaMaterial);
        EditorUtility.SetDirty(overlay);
        var result = new SlotData(shell);
        result.AddOverlay(new OverlayData(overlay));
        return result;
    }
}
