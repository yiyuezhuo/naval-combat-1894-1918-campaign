using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class USNavyImporter
{
    [MenuItem("Tools/Wardrobe/Import US Navy Summer Service Uniform")]
    public static void Import()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("ServiceCoat","ServiceCoat","Chest","TopUnderlayer",
                NavyJapanImporter.UnderJacket,1002,1005) { DisplayName="White Service Coat" },
            new NavyJapanImporter.Part("PeakedCap","PeakedCap","Helmet",null,null) { DisplayName="White Peaked Cap" },
            new NavyJapanImporter.Part("ServiceTrousers","ServiceTrousers","Legs","BottomUnderlayer",
                p => p.z < 1.271f && (p.z > .103f || (p.z > .058f && p.y > -.005f)),1002,1004)
                { DisplayName="White Service Trousers" }
        };
        NavyJapanImporter.ImportOutfit("NavyUS","US Navy",parts,new[]{"Male"});
        var index=UMAAssetIndexer.Instance;
        var coat=(UMAWardrobeRecipe)index.GetRecipe("USNavyServiceCoatMale_Recipe",false);
        var trousers=index.GetAsset<SlotDataAsset>("USNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyUS/ServiceCoat/CoveredServiceTrousers.asset",trousers,p=>p.z>.987f));
        EditorUtility.SetDirty(coat);
        ImportPortraits();
    }

    [MenuItem("Tools/Wardrobe/Update Dewey and Mahan Portraits")]
    public static void ImportPortraits() => NavalOfficerPortraitImporter.ImportPresets("ArtSource/Wardrobe/NavyUS/");
}
