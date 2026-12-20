using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class RoseDressImporter
{
    private const string CreatorScene = "Assets/UMA/SRP/Samples/Scenes/U3-Character Creator.unity";
    private const string Race = "Human Female 3.0";

    [MenuItem("Tools/Wardrobe/Import Rose Dress")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import() => ImportDress("Rose_Dress", "RoseDress", "Rose Dress", true);

    internal static string ImportDress(string directory, string slotName, string displayName, bool suppressBra)
    {
        var folder = $"Assets/ImportedWardrobe/{directory}";
        var source = $".artifacts/wardrobe/WardrobeBatch/{directory}";
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException($"Import {displayName} in Edit mode.");

        var scene = EditorSceneManager.GetSceneByPath(CreatorScene);
        bool openedForImport = !scene.isLoaded;
        if (openedForImport)
            scene = EditorSceneManager.OpenScene(CreatorScene, OpenSceneMode.Additive);

        try
        {
            var creator = scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<NewUMAGUI>(true)).Single();
            var recipePath = $"{folder}/{slotName}_Wardrobe.asset";
            var existingRecipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(recipePath);
            bool needsRegistration = existingRecipe == null || !creator.BodyItems.Contains(existingRecipe);
            if (needsRegistration && scene.isDirty)
                throw new InvalidOperationException($"Save the creator scene's current edits before importing {displayName}.");

            var data = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText($"{source}/Dress-weighted.json"));
            var colorPath = $"{source}/BaseColor.png";
            var previewPath = $"{source}/DressPreview.png";
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (data == null || data.vertexCount == 0 || shader == null ||
                !File.Exists(colorPath) || !File.Exists(previewPath))
                throw new InvalidOperationException($"{displayName} needs its exported slot, base color, thumbnail and the URP Lit shader.");

            var mesh = new Mesh();
            try
            {
                mesh.vertices = data.vertices;
                mesh.uv = data.uv;
                mesh.normals = data.normals;
                mesh.triangles = data.submeshes[0].GetTriangles(0).ToArray();
                mesh.RecalculateTangents();
                data.tangents = mesh.tangents;
                data.PrepareBuildData();
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(mesh);
            }

            Directory.CreateDirectory(folder);
            File.Copy(colorPath, $"{folder}/BaseColor.png", true);
            File.Copy(previewPath, $"{folder}/DressPreview.png", true);
            AssetDatabase.Refresh();
            WardrobeThumbnailUtility.Configure($"{folder}/DressPreview.png");

            var material = Asset($"{folder}/{slotName}.mat", () => new Material(shader));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{folder}/BaseColor.png"));
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 0f);
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.doubleSidedGI = true;

            var umaMaterial = Asset<UMAMaterial>($"{folder}/{slotName}_UMAMaterial.asset");
            umaMaterial.material = material;
            umaMaterial.materialType = UMAMaterial.MaterialType.UseExistingMaterial;
            umaMaterial.channels = Array.Empty<UMAMaterial.MaterialChannel>();

            var overlay = Asset<OverlayDataAsset>($"{folder}/{slotName}_Overlay.asset");
            overlay.material = umaMaterial;

            var renderer = Asset<UMARendererAsset>($"{folder}/{slotName}_Renderer.asset");
            var rendererSettings = new SerializedObject(renderer);
            rendererSettings.FindProperty("_RendererName").stringValue = slotName;
            rendererSettings.ApplyModifiedPropertiesWithoutUndo();

            var slotPath = $"{folder}/{slotName}_slot.asset";
            var slot = Asset<SlotDataAsset>(slotPath);
            slot.meshData = data;
            slot.RendererAsset = renderer;
            slot.PrepareForAssetPath(slotPath, slotName);
            BindFrontPanel(slot);

            var index = UMAAssetIndexer.Instance;
            Register(index, slot, slot.slotName);
            Register(index, overlay, overlay.name);
            Register(index, umaMaterial, umaMaterial.name);

            var recipe = Asset<UMAWardrobeRecipe>(recipePath);
            recipe.DisplayValue = displayName;
            recipe.recipeType = "Wardrobe";
            recipe.wardrobeSlot = "Chest";
            recipe.compatibleRaces = new List<string> { Race };
            recipe.suppressWardrobeSlots = new List<string> { "Legs" };
            if (suppressBra) recipe.suppressWardrobeSlots.Add("TopUnderlayer");
            recipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb>
            {
                new WardrobeRecipeThumb(Race, AssetDatabase.LoadAssetAtPath<Sprite>($"{folder}/DressPreview.png"))
            };
            var slotData = new SlotData(slot);
            slotData.AddOverlay(new OverlayData(overlay));
            recipe.Save(new UMAData.UMARecipe { slotDataList = new[] { slotData } });
            Register(index, recipe, recipe.name);
            foreach (var asset in new UnityEngine.Object[] { material, umaMaterial, overlay, slot, recipe })
                EditorUtility.SetDirty(asset);
            index.ForceSave();
            AssetDatabase.SaveAssets();

            if (needsRegistration)
            {
                Undo.RecordObject(creator, $"Add {displayName} to Body wardrobe");
                creator.BodyItems.Add(recipe);
                PrefabUtility.RecordPrefabInstancePropertyModifications(creator);
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene))
                    throw new IOException($"Could not save {CreatorScene}");
            }
            return $"{displayName} registered in {Race} Chest ({data.vertexCount} vertices).";
        }
        finally
        {
            if (openedForImport && !scene.isDirty)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    internal static void BindFrontPanel(SlotDataAsset slot)
    {
        if (!VesperPanelSetup.SupportsSlot(slot.slotName)) return;
        var setup = AssetDatabase.LoadAssetAtPath<VesperPanelSetup>("Assets/AnimeFemale/VesperPanelSetup.asset");
        if (!setup) throw new InvalidOperationException("Front panel setup asset is missing.");
        slot.CharacterCompleted ??= new UMADataEvent();
        for (int i = 0; i < slot.CharacterCompleted.GetPersistentEventCount(); i++)
            if (slot.CharacterCompleted.GetPersistentTarget(i) == setup &&
                slot.CharacterCompleted.GetPersistentMethodName(i) == nameof(setup.Configure)) return;
        UnityEditor.Events.UnityEventTools.AddPersistentListener(slot.CharacterCompleted, setup.Configure);
    }

    internal static T Asset<T>(string path) where T : ScriptableObject =>
        Asset(path, ScriptableObject.CreateInstance<T>);

    internal static T Asset<T>(string path, Func<T> create) where T : UnityEngine.Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null)
            return asset;

        asset = create();
        asset.name = Path.GetFileNameWithoutExtension(path);
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    internal static void Register(UMAAssetIndexer index, UnityEngine.Object asset, string key)
    {
        var type = asset.GetType();
        var existing = index.GetAssetItem(type, key);
        if (existing == null)
        {
            if (!index.EvilAddAsset(type, asset))
                throw new InvalidOperationException($"Could not index {key}");
        }
        else if (existing._Path != AssetDatabase.GetAssetPath(asset))
        {
            throw new InvalidOperationException($"UMA index key {key} already belongs to {existing._Path}");
        }
    }
}
