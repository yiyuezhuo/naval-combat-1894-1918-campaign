using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using IndexedCharacters;
using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;

public static partial class AnimeFemaleImporter
{
    const string Folder = "Assets/AnimeFemale/";
    const string Source = "Assets/ImportedWardrobe/ShionaHead/";
    const string RaceName = "Anime Female";
    const string Human = "Human Female 3.0";
    const string Body = "UMA30_Body_UDIM";
    const string NeckName = Body + "1003_AnimeNeck";

    static readonly Color32 BlueEyes = new Color32(52, 139, 226, 255);

    static T Asset<T>(string name) where T : ScriptableObject
    {
        string path = Folder + name + ".asset";
        var result = AssetDatabase.LoadAssetAtPath<T>(path);
        if (!result)
        {
            result = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(result, path);
        }
        EditorUtility.SetDirty(result);
        return result;
    }

    static void Index(UnityEngine.Object asset)
    {
        var index = UMAAssetIndexer.Instance;
        if (!index.SerializedItems.Any(i => i != null && i._Path == AssetDatabase.GetAssetPath(asset)))
            index.EvilAddAsset(asset.GetType(), asset);
    }

    static Texture2D Texture(string path, bool mask = false)
    {
        if (mask)
        {
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            if (importer.sRGBTexture || importer.textureCompression != TextureImporterCompression.Uncompressed || importer.wrapMode != TextureWrapMode.Clamp)
            {
                importer.sRGBTexture = false;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
            }
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static OverlayDataAsset FabricOverlay(string name, string shader, Texture2D color, string maskName = null, Texture2D mask = null)
    {
        string path = Folder + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!material)
        {
            material = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetTexture("_BaseMap", color);
        if (name == "AnimeBaseHead") material.SetFloat("_AnimeIrisEnabled", 1);
        if (maskName != null) material.SetTexture(maskName, mask);
        EditorUtility.SetDirty(material);
        var wrapper = Asset<UMAMaterial>(name + "Material");
        wrapper.material = material;
        wrapper.materialType = UMAMaterial.MaterialType.UseExistingMaterial;
        wrapper.channels = Array.Empty<UMAMaterial.MaterialChannel>();
        var overlay = Asset<OverlayDataAsset>(name + "_overlay");
        overlay.material = wrapper;
        Index(wrapper); Index(overlay);
        return overlay;
    }

    static SlotData Part(string source, string shader, Texture2D color, string maskName = null, Texture2D mask = null)
    {
        string name = WardrobeRecipeNames.PartId(source);
        var overlay = FabricOverlay(name, shader, color, maskName, mask);
        var slot = Asset<SlotDataAsset>(name + "_slot");
        slot.meshData = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText(".artifacts/AnimeFemale/" + source + ".json"));
        slot.PrepareForAssetPath(AssetDatabase.GetAssetPath(slot), name);
        slot.meshData.PrepareBuildData();
        if (VesperPanelSetup.SupportsSlot(name))
        {
            var setup = Asset<VesperPanelSetup>("VesperPanelSetup");
            slot.CharacterCompleted = new UMADataEvent();
            UnityEventTools.AddPersistentListener(slot.CharacterCompleted, setup.Configure);
        }
        if (name == "AnimeBaseHead")
        {
            var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
            slot.CharacterBegun = new UMADataEvent();
            slot.DNAApplied = new UMADataEvent();
            slot.CharacterCompleted = new UMADataEvent();
            UnityEventTools.AddPersistentListener(slot.CharacterBegun, controls.Prepare);
            UnityEventTools.AddPersistentListener(slot.DNAApplied, controls.Apply);
            UnityEventTools.AddPersistentListener(slot.CharacterCompleted, controls.Apply);
        }
        Index(slot);
        var part = new SlotData(slot);
        part.AddOverlay(new OverlayData(overlay));
        return part;
    }

    static void ConfigureWardrobeCompatibility(UMAWardrobeRecipe recipe, string previewPath)
    {
        recipe.compatibleRaces = new List<string> { RaceName };
        if (recipe.wardrobeSlot is "Chest" or "Legs" or "Socks" or "Feet")
            recipe.compatibleRaces.Add(Human);

        if (!File.Exists(previewPath)) return;
        WardrobeThumbnailUtility.Configure(previewPath);
        var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(previewPath);
        recipe.wardrobeRecipeThumbs = recipe.compatibleRaces.Select(r => new WardrobeRecipeThumb(r, sprite)).ToList();
    }

    static UMAWardrobeRecipe Hair(string name, string label, Texture2D color, Texture2D mask = null, string wardrobeSlot = "Hair", string shader = "UMA/Anime Hair")
    {
        var part = Part(name, shader, color, mask ? "_CutMap" : null, mask);
        return WardrobePiece(name, label, wardrobeSlot, part);
    }

    static UMAWardrobeRecipe ExistingPiece(string source)
    {
        string id = WardrobeRecipeNames.ForImport(source + "_Wardrobe", null).id;
        return AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + id + ".asset");
    }

    static UMAWardrobeRecipe BlackUnderlayer() =>
        AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/ImportedWardrobe/Underwear/underwear_black_Recipe.asset")
        ?? throw new InvalidOperationException("Missing Underwear Black recipe.");

    static UMAWardrobeRecipe WhiteUnderlayer() =>
        AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/ImportedWardrobe/Underwear/underwear_white_Recipe.asset")
        ?? throw new InvalidOperationException("Missing Underwear White recipe.");

    // A recipe may combine several slots or borrow its first slot from another item.
    static string PreviewPath(UMAWardrobeRecipe recipe) =>
        Folder + WardrobeRecipeNames.PartFromRecipe(recipe.name) + "Preview.png";

    static MeshHideAsset PartCoverage(UMAWardrobeRecipe owner, string source, Func<Vector3, bool> inside)
    {
        string target = WardrobeRecipeNames.PartId(source);
        string name = WardrobeRecipeNames.PartFromRecipe(owner.name) + "Hide_" + target;
        return CoveredSurface(name, UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(target), inside);
    }

    static UMAWardrobeRecipe WardrobePiece(string name, string label, string wardrobeSlot, SlotData part)
    {
        var names = WardrobeRecipeNames.ForImport(name + "_Wardrobe", label);
        var recipe = Asset<UMAWardrobeRecipe>(names.id);
        recipe.recipeType = "Wardrobe";
        recipe.DisplayValue = names.display;
        recipe.wardrobeSlot = wardrobeSlot;
        ConfigureWardrobeCompatibility(recipe, PreviewPath(recipe));
        recipe.Save(new UMAData.UMARecipe { slotDataList = new[] { part } });
        Index(recipe);
        return recipe;
    }

    static List<MeshHideAsset> ChapelCoverage()
    {
        var masks = new List<MeshHideAsset>();
        foreach (string id in new[] { "1002", "1004", "1005" })
        {
            var body = UMAAssetIndexer.Instance.GetAsset<SlotDataAsset>(Body + id);
            var mask = Asset<MeshHideAsset>("ChapelCoverage" + id);
            mask.asset = body;
            mask.Initialize();
            bool Covered(Vector3 v)
            {
                float x = Mathf.Abs(v.x);
                // The split reaches the sash. Keep the hip and thigh intact
                // around their full circumference, including above stocking tops.
                bool underBodice = v.z > 1.26f;
                bool underSleeve = x > .30f && v.z > .90f;
                return v.z < 1.665f && x < .573f && (underBodice || underSleeve);
            }
            for (int sm = 0; sm < body.meshData.subMeshCount; sm++)
            {
                var tris = body.meshData.submeshes[sm].GetBaseTriangles();
                var vertices = body.meshData.vertices;
                for (int i = 0; i < tris.Length; i += 3)
                    mask.triangleFlags[sm][i / 3] = Covered(vertices[tris[i]]) && Covered(vertices[tris[i+1]]) && Covered(vertices[tris[i+2]]);
            }
            mask.UpdateEditorHashAndUVMaskFromFlags(body);
            masks.Add(mask);
        }
        return masks;
    }

    static void ChapelDress(string name, string label, List<MeshHideAsset> coverage)
    {
        string path = Folder + name + "Color.png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer.anisoLevel != 8)
        {
            importer.anisoLevel = 8;
            importer.SaveAndReimport();
        }
        var part = Part(name, "UMA/Illustrated Fabric", Texture(path));
        var recipe = Asset<UMAWardrobeRecipe>(name + "_Wardrobe");
        recipe.recipeType = "Wardrobe";
        recipe.DisplayValue = label;
        recipe.wardrobeSlot = "Chest";
        ConfigureWardrobeCompatibility(recipe, PreviewPath(recipe));
        recipe.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
        recipe.MeshHideAssets = coverage;
        var skirt = Part(name + "Skirt", "UMA/Illustrated Fabric", Texture(Folder + name + "Reference.png"));
        var layers = new List<SlotData> { part, skirt };
        if (name == "RoseChapel")
            layers.Add(Part("RoseChapelCollar", "UMA/Illustrated Fabric", Texture(Folder + name + "Reference.png")));
        recipe.Save(new UMAData.UMARecipe { slotDataList = layers.ToArray() });
        Index(recipe);
    }

    [MenuItem("UMA/Import Chapel Wardrobe")]
    public static void ImportChapelWardrobe()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        ImportChapelAssets();
    }

    public static void ImportChapelAssets()
    {
        var coverage = ChapelCoverage();
        var face = AssetDatabase.LoadAssetAtPath<Material>(Folder + "AnimeBaseHead.mat");
        face.SetTexture("_ClosedFaceMap", Texture(Folder + "ChapelClosedFace.png"));
        EditorUtility.SetDirty(face);
        AddClosedMouth(AssetDatabase.LoadAssetAtPath<DNAGroup>(Folder + "AnimeFace.asset"));
        UMAAssetIndexer.Instance.GetRace(RaceName).DNACollection.LoadDictionary();
        foreach (bool rose in new[] { false, true })
        {
            string stem = rose ? "RoseChapel" : "CrimsonChapel";
            string label = rose ? "Rose Chapel" : "Crimson Chapel";
            var atlas = Texture(Folder + stem + "Reference.png");
            ChapelDress(stem, label + " Dress", coverage);
            var hair = Hair(rose ? "RoseChapelHair" : "CrimsonSidePony", rose ? "Rose Chapel Long Hair" : "Crimson Side Ponytail", atlas, Texture(Folder + (rose ? "Rose" : "Crimson") + "FringeCut.png", true));
            var shoes = Hair(stem + "Shoes", rose ? "Rose Ribbon Shoes" : "Crimson Gold Boots", atlas, wardrobeSlot: "Feet");
            var footMasks = ImportedFootwearBatch.Load(rose ? "Ceicilia2" : "Rin", "Shoes");
            shoes.MeshHideAssets = new List<MeshHideAsset>(footMasks.MeshHideAssets);
            EditorUtility.SetDirty(shoes);
            var preset = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + label + ".asset");
            var clothes = new List<UMATextRecipe> {
                AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(Folder + stem + "_Wardrobe.asset"), hair, shoes };
            if (rose)
            {
                clothes.Add(Hair("RoseChapelHat", "Rose Chapel Veiled Hat", atlas, wardrobeSlot: "Helmet"));
                clothes.Add(ImportedFootwearBatch.Load("Ceicilia2", "Stockings"));
            }
            preset.WardrobeRecipes = clothes.ToArray();
            preset.Definition.Wardrobe = clothes.Select(r => r.name).ToArray();
            var dna = preset.Definition.Dna.ToDictionary(d => d.Name, d => d.Value);
            dna["mouthClosed"] = 1f;
            dna[ShionaHeadControls.EyeStyleDna] = ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Default);
            dna["eyeSize"] = rose ? .43f : .38f;
            dna["eyeAspect"] = rose ? .39f : .37f;
            dna["armLength"] = rose ? .10f : .43f;
            dna["forearmLength"] = rose ? .22f : .46f;
            dna["shoulderWidth"] = rose ? .19f : .29f;
            dna["headSize"] = rose ? .92f : .72f;
            preset.Definition.Dna = dna.Select(d => new DnaDef(d.Key, d.Value)).ToArray();
            EditorUtility.SetDirty(preset);
        }
        var shiona = AssetDatabase.LoadAssetAtPath<UMAPreset>(Folder + "Shiona.asset");
        if (!shiona.Definition.Dna.Any(d => d.Name == "mouthClosed"))
        {
            shiona.Definition.Dna = shiona.Definition.Dna.Append(new DnaDef("mouthClosed", 0f)).ToArray();
            EditorUtility.SetDirty(shiona);
        }
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static void AddClosedMouth(DNAGroup group)
    {
        var mouth = Asset<DNA>("DNA/mouthClosed");
        mouth.displayName = "Resting mouth closure";
        mouth.defaultValue = 0f;
        if (!group.dnaList.Contains(mouth)) group.dnaList.Add(mouth);
        AddEyeStyles(group);
    }

    static void AddEyeStyles(DNAGroup group)
    {
        var eyes = Asset<DNA>("DNA/" + ShionaHeadControls.EyeStyleDna);
        eyes.displayName = "Eye style";
        eyes.defaultValue = 0;
        eyes.choices = Enum.GetNames(typeof(ShionaHeadControls.EyeStyle));
        eyes.choiceValues = Enum.GetValues(typeof(ShionaHeadControls.EyeStyle)).Cast<ShionaHeadControls.EyeStyle>()
            .Select(ShionaHeadControls.StyleValue).ToArray();
        EditorUtility.SetDirty(eyes);
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.eyeStyleDefinition = eyes;
        EditorUtility.SetDirty(controls);
        if (!group.dnaList.Contains(eyes)) group.dnaList.Add(eyes);
        EditorUtility.SetDirty(group);
    }

    public static void ImportBrideHair()
    {
        const string folder = "Assets/ImportedWardrobe/Bride4/";
        var slot = AssetDatabase.LoadAssetAtPath<SlotDataAsset>(folder + "Hair_slot.asset");
        var mesh = JsonUtility.FromJson<UMAMeshData>(File.ReadAllText(".artifacts/AnimeFemale/Bride4AnimeHair.json"));
        mesh.PrepareBuildData();
        slot.meshData = mesh;
        EditorUtility.SetDirty(slot);
        var material = AssetDatabase.LoadAssetAtPath<Material>(folder + "Hair.mat");
        material.shader = Shader.Find("UMA/Anime Hair");
        material.SetTexture("_BaseMap", Texture(folder+"BaseColor.png"));
        EditorUtility.SetDirty(material);
        var recipe = AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>(folder + "Hair_Wardrobe.asset");
        recipe.compatibleRaces = new List<string> { RaceName };
        recipe.wardrobeRecipeThumbs = new List<WardrobeRecipeThumb> { new WardrobeRecipeThumb(RaceName,
            AssetDatabase.LoadAssetAtPath<Sprite>(folder + "HairPreview.png")) };
        EditorUtility.SetDirty(recipe);
        Index(slot);
        Index(recipe);
    }

    [MenuItem("UMA/Import Anime Female Hairstyles")]
    public static void ImportHairstyles()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        ImportBrideHair();
        Hair("LicyHair", "Licy Hair", Texture(Folder + "LicyHairColor.png"));
        Hair("HolygirlHair", "Holygirl Hair", Texture(Folder + "HolygirlHairColor.png"));
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
    }

    static DNAGroup FaceDNA()
    {
        if (!AssetDatabase.IsValidFolder(Folder + "DNA")) AssetDatabase.CreateFolder("Assets/AnimeFemale", "DNA");
        var group = Asset<DNAGroup>("AnimeFace");
        group.DNAArea = "Anime Face";
        group.dnaList.Clear();
        foreach (var (id, shape, label) in new[] {
            ("eyeSize","ShionaEyeSize","Eye size"), ("eyeSpacing","ShionaEyeSpacing","Eye spacing"),
            ("headWidth","ShionaFaceWidth","Face width"), ("chinSize","ShionaChinLength","Chin length"),
            ("eyeAspect","AnimeEyeAspect","Eye aspect"), ("eyeTilt","AnimeEyeTilt","Eye tilt"),
            ("browHeight","AnimeBrowHeight","Brow height"), ("mouthWidth","AnimeMouthWidth","Mouth width"),
            ("jawWidth","AnimeJawWidth","Jaw width"), ("lowerFaceTaper","AnimeLowerFaceTaper","Lower face taper") })
        {
            var dna = Asset<DNA>("DNA/" + id);
            dna.displayName = label;
            dna.defaultValue = .5f;
            dna.effects = new List<DNAEffect> { new DNAEffect_BlendShape {
                BlendShapeName = shape, curve = AnimationCurve.Linear(0,0,1,1), minMapping = -1, maxMapping = 1 } };
            group.dnaList.Add(dna);
        }
        AddClosedMouth(group);
        return group;
    }

    static SlotData Neck(SlotData original)
    {
        var slot = Asset<SlotDataAsset>(NeckName + "_slot");
        EditorUtility.CopySerialized(original.asset, slot);
        slot.name = NeckName + "_slot";
        slot._oldSlotName = NeckName;
        var mesh = slot.meshData;
        foreach (var submesh in mesh.submeshes)
        {
            var tri = submesh.getManagedTriangles(-1);
            for (int i = 0; i < tri.Length; i += 3)
                if (mesh.vertices[tri[i]].z > 1.716f && mesh.vertices[tri[i+1]].z > 1.716f && mesh.vertices[tri[i+2]].z > 1.716f)
                    tri[i+1] = tri[i+2] = tri[i];
            submesh.SetTriangles(tri);
        }
        mesh.PrepareBuildData();
        Index(slot);
        var neck = new SlotData(slot);
        neck.SetOverlayList(original.GetOverlayList());
        return neck;
    }

    static void BuildRace(SlotData head)
    {
        var index = UMAAssetIndexer.Instance;
        var human = index.GetRace(Human);
        var race = Asset<RaceData>(RaceName);
        EditorUtility.CopySerialized(human, race);
        race.name = race._oldRaceName = race._friendlyName = RaceName;
        race.wardrobeSlots.RemoveAll(s => new[] { "Face","Eyes","Ears","Eyebrows","Beard","Complexion","Scar" }.Contains(s));
        race.SetCrossCompatibleRaces(new List<string> { Human });
        var serialized = new SerializedObject(race);
        var mappings = serialized.FindProperty("_crossCompatibilitySettings.settingsData").GetArrayElementAtIndex(0).FindPropertyRelative("ccSettings");
        mappings.arraySize = 4;
        for (int i=0; i<4; i++)
        {
            var item = mappings.GetArrayElementAtIndex(i);
            var stock = Body + (1002+i);
            item.FindPropertyRelative("raceSlot").stringValue = i == 1 ? NeckName : stock;
            item.FindPropertyRelative("compatibleRaceSlot").stringValue = stock;
            item.FindPropertyRelative("overlaysMatch").boolValue = true;
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
        race.DNACollection.DNAGroups = human.DNACollection.DNAGroups.Select(g => g.name == "MaleFace" ? FaceDNA() : g).ToList();
        var proportions = Asset<DNAGroup>("HeadAndNeck");
        proportions.DNAArea = "Head and Neck";
        proportions.dnaList = new List<DNA> { human.DNACollection.dnaDictionary["headSize"], human.DNACollection.dnaDictionary["neckThickness"] };
        race.DNACollection.DNAGroups.Add(proportions);
        race.DNACollection.LoadDictionary();
        var recipe = new UMAData.UMARecipe();
        human.baseRaceRecipe.Load(recipe,index);
        var parts = new List<SlotData>();
        foreach (var slot in recipe.slotDataList)
        {
            if (slot == null) continue;
            switch (slot.slotName)
            {
                case Body+"1001": parts.Add(head); break;
                case Body+"1003": parts.Add(Neck(slot)); break;
                case Body+"1002": case Body+"1004": case Body+"1005": parts.Add(slot); break;
            }
        }
        if (!parts.Contains(head) || parts.Count != 5) throw new InvalidDataException("Unexpected female base slots.");
        recipe.SetRace(race);
        recipe.dnaInstanceCollection = race.DNACollection.GetDefaultDNA(race);
        recipe.SetSlots(parts.ToArray());
        var eyes = recipe.sharedColors.First(c => c.name == "Eyes");
        eyes.color = BlueEyes;
        var baseRecipe = Asset<UMATextRecipe>("AnimeFemaleBase");
        race.baseRaceRecipe = baseRecipe;
        Index(race);
        baseRecipe.Save(recipe);
        Index(baseRecipe);
    }

    internal static void RegisterPreset(UMAPreset preset)
    {
        var scene = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(IndexCharacterCreator.ScenePath);
        bool opened = !scene.isLoaded;
        if (opened) scene = EditorSceneManager.OpenScene(IndexCharacterCreator.ScenePath, OpenSceneMode.Additive);
        try
        {
            var creator = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<IndexCharacterCreator>(true)).Single();
            var so = new SerializedObject(creator);
            var list = so.FindProperty("presets");
            for (int i=0; i<list.arraySize; i++) if (list.GetArrayElementAtIndex(i).objectReferenceValue == preset) return;
            list.GetArrayElementAtIndex(list.arraySize++).objectReferenceValue = preset;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }
        finally { if (opened) EditorSceneManager.CloseScene(scene,true); }
    }

    [MenuItem("UMA/Import Vesper Preset")]
    public static void ImportVesper()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        var atlas = Texture(Folder + "VesperFabric.png");
        AddClosedMouth(AssetDatabase.LoadAssetAtPath<DNAGroup>(Folder + "AnimeFace.asset"));
        UMAAssetIndexer.Instance.GetRace(RaceName).DNACollection.LoadDictionary();
        var controls = AssetDatabase.LoadAssetAtPath<ShionaHeadControls>(Source + "ShionaHeadControls.asset");
        controls.vesperPortrait = Texture(Folder + "VesperPortraitFace.png");
        controls.vesperRegions = Texture(Folder + "VesperFaceRegions.png", true);
        EditorUtility.SetDirty(controls);
        UMAWardrobeRecipe Fabric(string id, string label, string category, string fittedBase = null)
        {
            var slot = Part(id, "UMA/Illustrated Fabric", atlas);
            var names = WardrobeRecipeNames.ForImport(id + "_Wardrobe", label);
            var item = Asset<UMAWardrobeRecipe>(names.id);
            var model = new UMAData.UMARecipe();
            if (fittedBase != null)
            {
                var original = ImportedFootwearBatch.Load("Ceicilia2", fittedBase);
                original.Load(model, UMAAssetIndexer.Instance);
                item.MeshHideAssets = new List<MeshHideAsset>(original.MeshHideAssets);
            }
            item.recipeType = "Wardrobe";
            item.DisplayValue = names.display;
            item.wardrobeSlot = category;
            ConfigureWardrobeCompatibility(item, PreviewPath(item));
            if (category == "Chest")
            {
                item.suppressWardrobeSlots = new List<string> { "Legs", "TopUnderlayer" };
                item.MeshHideAssets = new[] {1002, 1004, 1005}.Select(n =>
                    AssetDatabase.LoadAssetAtPath<MeshHideAsset>(Folder + "ChapelCoverage" + n + ".asset")).ToList();
            }
            model.slotDataList = (model.slotDataList ?? Array.Empty<SlotData>()).Append(slot).ToArray();
            item.Save(model);
            Index(item);
            return item;
        }
        var preset = Asset<UMAPreset>("Vesper");
        preset.WardrobeRecipes = new UMATextRecipe[] {
            Fabric("VesperHabit", "Vesper Split Habit", "Chest"),
            Fabric("VesperVeil", "Vesper Lined Veil", "Helmet"),
            Hair("VesperHair", "Vesper Silver Hair", Texture(Folder + "VesperHairColor.png")),
            Fabric("VesperStockingPins", "Vesper Cross Stockings", "Socks", "Stockings"),
            Fabric("VesperShoePins", "Vesper Cross Mary Janes", "Feet", "Shoes")
        };
        var values = new Dictionary<string, float> {
            { "mouthClosed", 1 }, { ShionaHeadControls.EyeStyleDna, ShionaHeadControls.StyleValue(ShionaHeadControls.EyeStyle.Vesper) },
            { "eyeSize", .44f }, { "eyeAspect", .39f }, { "eyeSpacing", .52f },
            { "eyeTilt", .48f }, { "headWidth", .49f }, { "chinSize", .43f }, { "jawWidth", .47f }, { "lowerFaceTaper", .5f },
            { "mouthWidth", .41f }, { "headSize", .61f }, { "shoulderWidth", .33f }, { "waist", .41f }
        };
        preset.Definition = new AvatarDefinition {
            RaceName = RaceName, Wardrobe = preset.WardrobeRecipes.Select(r => r.name).ToArray(),
            Dna = values.Select(d => new DnaDef(d.Key, d.Value)).ToArray(),
            Colors = new[] { new SharedColorDef("Eyes", 2) {
                channels = new[] { new ColorDef(0, ColorDef.ToUInt(new Color32(146,112,167,255)), 0) } } }
        };
        preset.Icon = Texture(Folder + "VesperPortrait.png");
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
        RegisterPreset(preset);
    }

    [MenuItem("UMA/Import Anime Female")]
    public static void Import()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Import in Edit Mode.");
        var head = Part("AnimeBaseHead","UMA/Shiona Painted Face",Texture(Folder+"FaceColor.png"),"_SkinRegion",Texture(Folder+"FaceRegions.png",true));
        BuildRace(head);
        var hair = Hair("ShionaLongHair","Shiona long hair",Texture(Source+"BaseColor.png"),Texture(Folder+"LongHairCut.png",true));
        Hair("ForeheadBob","Side-parted bob",Texture(Folder+"BobColor.png"));
        var preset = Asset<UMAPreset>("Shiona");
        preset.Icon = Texture(Folder+"ShionaLongHairPreview.png");
        preset.WardrobeRecipes = new UMATextRecipe[] { hair,
            AssetDatabase.LoadAssetAtPath<UMAWardrobeRecipe>("Assets/ImportedWardrobe/Shiona_Skirt_2/Shiona_Skirt_2_Wardrobe.asset"),
            ImportedFootwearBatch.Load("Mizuho", "Shoes") };
        preset.Definition = new AvatarDefinition { RaceName = RaceName, Wardrobe = preset.WardrobeRecipes.Select(r => r.name).ToArray(),
            Colors = new[] { new SharedColorDef("Eyes", 2) { channels = new[] { new ColorDef(0, ColorDef.ToUInt(BlueEyes), 0) } } },
            Dna = AssetDatabase.LoadAssetAtPath<DNAGroup>(Folder+"AnimeFace.asset").dnaList.Select(d => new DnaDef(d.name,d.defaultValue)).ToArray() };
        UMAAssetIndexer.Instance.ForceSave();
        AssetDatabase.SaveAssets();
        RegisterPreset(preset);
    }
}
