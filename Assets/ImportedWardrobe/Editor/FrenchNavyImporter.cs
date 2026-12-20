using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class FrenchNavyImporter
{
    [MenuItem("Tools/Wardrobe/Import French Navy Service Uniform")]
    public static void Import()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("ServiceCoat","ServiceCoat","Chest","TopUnderlayer",
                NavyJapanImporter.UnderJacket,1002,1005) { DisplayName="Dark Service Coat" },
            new NavyJapanImporter.Part("PeakedCap","PeakedCap","Helmet",null,null) { DisplayName="Dark Peaked Cap" },
        };
        NavyJapanImporter.ImportOutfit("NavyFrance","French Navy",parts,new[]{"Male"});
        var index=UMAAssetIndexer.Instance;
        var coat=(UMAWardrobeRecipe)index.GetRecipe("FrenchNavyServiceCoatMale_Recipe",false);
        var trousers=index.GetAsset<SlotDataAsset>("RoyalNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyFrance/ServiceCoat/CoveredServiceTrousers.asset",trousers,p=>p.z>.987f));
        EditorUtility.SetDirty(coat);

        var cap = (UMAWardrobeRecipe)index.GetRecipe("FrenchNavyPeakedCapMale_Recipe", false);
        var hair = index.GetAsset<SlotDataAsset>("bb_Male_Military_Hair_slot");
        cap.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyFrance/PeakedCap/CoveredMilitaryHair.asset", hair, p => p.z > 1.955f));
        EditorUtility.SetDirty(cap);
        ImportGuepratte();
    }

    [MenuItem("Tools/Wardrobe/Import Guépratte White Cap")]
    public static void ImportGuepratte()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("WhiteCap", "WhiteCap", "Helmet", null, null) { DisplayName = "White-Covered Cap" }
        };
        NavyJapanImporter.ImportOutfit("NavyFrance", "French Navy", parts, new[]{"Male"});
        var index = UMAAssetIndexer.Instance;
        var original = (UMAWardrobeRecipe)index.GetRecipe("FrenchNavyPeakedCapMale_Recipe", false);
        var whiteCap = (UMAWardrobeRecipe)index.GetRecipe("FrenchNavyWhiteCapMale_Recipe", false);
        whiteCap.MeshHideAssets = new System.Collections.Generic.List<MeshHideAsset>(original.MeshHideAssets);
        EditorUtility.SetDirty(whiteCap);
        ImportPortraits();
    }

    [MenuItem("Tools/Wardrobe/Update French Naval Officer Portraits")]
    public static void ImportPortraits() => NavalOfficerPortraitImporter.ImportPresets("ArtSource/Wardrobe/NavyFrance/");
}
