using UMA;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;

public static class ItalianNavyImporter
{
    [MenuItem("Tools/Wardrobe/Import Italian Navy Service Uniform")]
    public static void Import()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("ServiceCoat","ServiceCoat","Chest","TopUnderlayer",
                NavyJapanImporter.UnderJacket,1002,1005) { DisplayName="Standing-Collar Tunic" },
            new NavyJapanImporter.Part("PeakedCap","PeakedCap","Helmet",null,null) { DisplayName="Dark Peaked Cap" },
            new NavyJapanImporter.Part("ServiceTrousers","ServiceTrousers","Legs","BottomUnderlayer",
                p => p.z < 1.271f && (p.z > .103f || (p.z > .058f && p.y > -.005f)),1002,1004)
                { DisplayName="Service Trousers" }
        };
        NavyJapanImporter.ImportOutfit("NavyItaly","Italian Navy",parts,new[]{"Male"});
        var index=UMAAssetIndexer.Instance;
        var coat=(UMAWardrobeRecipe)index.GetRecipe("ItalianNavyServiceCoatMale_Recipe",false);
        var trousers=index.GetAsset<SlotDataAsset>("ItalianNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyItaly/ServiceCoat/CoveredServiceTrousers.asset",trousers,p=>p.z>.987f));
        EditorUtility.SetDirty(coat);

        var cap = (UMAWardrobeRecipe)index.GetRecipe("ItalianNavyPeakedCapMale_Recipe", false);
        var hair = index.GetAsset<SlotDataAsset>("bb_Male_Military_Hair_slot");
        cap.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyItaly/PeakedCap/CoveredMilitaryHair.asset", hair, p => p.z > 1.955f));
        EditorUtility.SetDirty(cap);
        ImportPortraits();
    }

    [MenuItem("Tools/Wardrobe/Update Revel Portrait")]
    public static void ImportPortraits() => NavalOfficerPortraitImporter.ImportPresets("ArtSource/Wardrobe/NavyItaly/");
}
