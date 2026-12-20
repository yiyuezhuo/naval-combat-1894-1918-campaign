using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class NavyJapanImporter
{
    private static readonly string[] Sexes = { "Female", "Male" };

    internal sealed class Part
    {
        public readonly string Source, Name, Slot, Suppressed;
        public readonly Predicate<Vector3> Covered;
        public readonly int[] Udims;
        public string DisplayName { get; set; }

        public Part(string source, string name, string slot, string suppressed,
            Predicate<Vector3> covered, params int[] udims)
        {
            Source = source;
            Name = name;
            DisplayName = name;
            Slot = slot;
            Suppressed = suppressed;
            Covered = covered;
            Udims = udims;
        }
    }

    private static readonly Part[] Parts =
    {
        new Part("Uniform", "Uniform", "Chest", "TopUnderlayer", UnderJacket, 1002, 1005),
        new Part("Bottom", "Trousers", "Legs", "BottomUnderlayer", UnderTrousers, 1002, 1004),
        new Part("Hat", "Cap", "Helmet", null, null),
        new Part("Shoes", "Shoes", "Feet", null, UnderShoes, 1004)
    };

    private static readonly Part[] VariantParts =
    {
        new Part("Uniform", "UniformII", "Chest", "TopUnderlayer", UnderJacket, 1002, 1005)
            { DisplayName = "Uniform II" }
    };

    [MenuItem("Tools/Wardrobe/Import Japanese Navy Uniform")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import() => ImportOutfit("NavyJapan", "Japanese Navy", Parts);

    [MenuItem("Tools/Wardrobe/Import Japanese Navy Uniform II")]
    private static void ImportVariantFromMenu() => Debug.Log(ImportVariant());

    public static string ImportVariant() => ImportOutfit("NavyJapanVariant", "Japanese Navy", VariantParts);

    internal static string ImportOutfit(string directory, string label, IReadOnlyList<Part> parts, IReadOnlyList<string> sexes = null)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Import the navy outfit in Edit mode.");
        sexes ??= Sexes;
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null)
            throw new InvalidOperationException("The navy outfit requires URP Lit.");
        string input = $".artifacts/wardrobe/{directory}";
        string output = $"Assets/ImportedWardrobe/{directory}";
        string prefix = label.Replace(" ", "");
        var data = new Dictionary<(Part, string), UMAMeshData>();
        foreach (var part in parts)
        {
            string source = $"{input}/{part.Source}";
            foreach (string name in new[] { "BaseColor.png", "DressPreview.png" })
                if (!File.Exists($"{source}/{name}"))
                    throw new FileNotFoundException($"Export {part.Name} before importing.", $"{source}/{name}");
            foreach (string sex in sexes)
            {
                var mesh = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText($"{source}/{sex}.json"));
                if (mesh == null || mesh.vertexCount == 0 || mesh.subMeshCount != 1)
                    throw new InvalidDataException($"Missing fitted {sex} geometry for {part.Name}.");
                data.Add((part, sex), mesh);
            }
        }
        foreach (var part in parts)
        {
            string folder = $"{output}/{part.Source}";
            Directory.CreateDirectory(folder);
            foreach (string name in new[] { "BaseColor.png", "DressPreview.png" })
                File.Copy($"{input}/{part.Source}/{name}", $"{folder}/{name}", true);
        }
        AssetDatabase.Refresh();
        var index = UMAAssetIndexer.Instance;
        var male = index.GetRace("Human Male 3.0");
        var maleBody = new UMAData.UMARecipe();
        male.baseRaceRecipe.Load(maleBody, male);
        foreach (var part in parts)
        {
            string folder = $"{output}/{part.Source}";
            string stem = prefix + part.Name;
            WardrobeThumbnailUtility.Configure($"{folder}/DressPreview.png");
            var thumb = AssetDatabase.LoadAssetAtPath<Sprite>($"{folder}/DressPreview.png");
            var baseColorPath = $"{folder}/BaseColor.png";
            if (part.Slot == "Helmet" && AssetImporter.GetAtPath(baseColorPath) is TextureImporter textureImporter)
            {
                textureImporter.textureCompression = TextureImporterCompression.Uncompressed;
                textureImporter.mipmapEnabled = false;
                textureImporter.SaveAndReimport();
            }
            var material = RoseDressImporter.Asset($"{folder}/{stem}.mat", () => new Material(shader));
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(baseColorPath));
            material.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            material.SetFloat("_Smoothness", part.Slot == "Feet" ? .26f : .12f);
            material.doubleSidedGI = true;
            var umaMaterial = RoseDressImporter.Asset<UMAMaterial>($"{folder}/{stem}_UMAMaterial.asset");
            umaMaterial.material = material;
            umaMaterial.materialType = UMAMaterial.MaterialType.UseExistingMaterial;
            umaMaterial.channels = Array.Empty<UMAMaterial.MaterialChannel>();
            var overlay = RoseDressImporter.Asset<OverlayDataAsset>($"{folder}/{stem}_Overlay.asset");
            overlay.material = umaMaterial;
            SaveIndexed(index, material);
            SaveIndexed(index, umaMaterial);
            SaveIndexed(index, overlay);
            var femaleMasks = !sexes.Contains("Female") ? null : part.Udims.Select(udim =>
                ToukaSatomiDressImporter.CreateCoveredSkinMask(folder, udim, part.Covered)).ToList();
            var maleMasks = part.Udims.Select(udim =>
            {
                string slotName = $"UMA30_Body_UDIM{udim}_baked_Human Male 3.0";
                var slot = maleBody.slotDataList.Single(s => s?.slotName == slotName).asset;
                return ToukaSatomiDressImporter.CreateCoveredSkinMask(
                    $"{folder}/Hide_UMA30_Body_UDIM{udim}_Male.asset", slot, part.Covered);
            }).ToList();
            foreach (string sex in sexes)
                CreateRecipe(folder, stem + sex, $"{label} {part.DisplayName}", $"Human {sex} 3.0",
                    part, data[(part, sex)], overlay, thumb, sex == "Male" ? maleMasks : femaleMasks, index);
        }
        index.ForceSave();
        AssetDatabase.SaveAssets();
        return $"Indexed {parts.Count} {label} pieces for {string.Join(", ", sexes.Select(sex => $"Human {sex} 3.0"))}.";
    }

    internal static void CreateRecipe(string folder, string name, string display, string race, Part part,
        UMAMeshData data, OverlayDataAsset overlay, Sprite thumb, List<MeshHideAsset> masks, UMAAssetIndexer index)
    {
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
        var renderer = RoseDressImporter.Asset<UMARendererAsset>($"{folder}/{name}_Renderer.asset");
        var settings = new SerializedObject(renderer);
        settings.FindProperty("_RendererName").stringValue = name;
        settings.ApplyModifiedPropertiesWithoutUndo();
        string slotPath = $"{folder}/{name}_slot.asset";
        var slot = RoseDressImporter.Asset<SlotDataAsset>(slotPath);
        slot.meshData = data;
        slot.RendererAsset = renderer;
        slot.PrepareForAssetPath(slotPath, name);
        if (race == "Human Female 3.0" && part.Slot == "Helmet")
            FemaleNavalOfficerUniformImporter.ConfigureCap(slot, part.Source == "PeakedCap" || part.Source == "WhiteCap");
        SaveIndexed(index, slot, slot.slotName);
        var recipe = RoseDressImporter.Asset<UMAWardrobeRecipe>($"{folder}/{name}_Recipe.asset");
        recipe.DisplayValue = display;
        recipe.recipeType = "Wardrobe";
        recipe.wardrobeSlot = part.Slot;
        recipe.compatibleRaces = new List<string> { race };
        recipe.suppressWardrobeSlots = part.Suppressed == null ? new List<string>() : new List<string> { part.Suppressed };
        recipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> { new WardrobeRecipeThumb(race, thumb) };
        recipe.MeshHideAssets = masks;
        var slotData = new SlotData(slot);
        slotData.AddOverlay(new OverlayData(overlay));
        recipe.Save(new UMAData.UMARecipe { slotDataList = new[] { slotData } });
        SaveIndexed(index, recipe);
    }

    private static void SaveIndexed(UMAAssetIndexer index, UnityEngine.Object asset, string key = null)
    {
        if (!(asset is Material))
            RoseDressImporter.Register(index, asset, key ?? asset.name);
        EditorUtility.SetDirty(asset);
    }

    internal static bool UnderJacket(Vector3 p)
    {
        float width = Mathf.Abs(p.x);
        bool torso = width < .235f && p.z > 1.157f && p.z < 1.675f;
        bool arm = width > .166f && width < .548f && p.z > 1.228f && p.z < 1.670f;
        return torso || arm;
    }

    internal static bool UnderTrousers(Vector3 p) => p.z > .134f && p.z < 1.271f;

    private static bool UnderShoes(Vector3 p) =>
        p.z < .045f || (p.z < .067f && (p.y < .044f || p.y > .090f));
}
