using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class SpanishNavyImporter
{
    [MenuItem("Tools/Wardrobe/Import Spanish Navy Service Uniform")]
    public static void Import()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("ServiceCoat","ServiceCoat","Chest","TopUnderlayer",
                NavyJapanImporter.UnderJacket,1002,1005) { DisplayName="Dark Service Coat" },
            new NavyJapanImporter.Part("PeakedCap","PeakedCap","Helmet",null,null) { DisplayName="Dark Peaked Cap" },
        };
        NavyJapanImporter.ImportOutfit("NavySpain","Spanish Navy",parts,new[]{"Male"});
        var index=UMAAssetIndexer.Instance;
        var coat=(UMAWardrobeRecipe)index.GetRecipe("SpanishNavyServiceCoatMale_Recipe",false);
        var trousers=index.GetAsset<SlotDataAsset>("RoyalNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavySpain/ServiceCoat/CoveredServiceTrousers.asset",trousers,p=>p.z>.987f));
        EditorUtility.SetDirty(coat);
        ImportPortraits();
    }

    [MenuItem("Tools/Wardrobe/Update Spanish Naval Officer Portraits")]
    public static void ImportPortraits() => NavalOfficerPortraitImporter.ImportPresets("ArtSource/Wardrobe/NavySpain/");
}
