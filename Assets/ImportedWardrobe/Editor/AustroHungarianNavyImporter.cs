using UMA;
using UMA.CharacterSystem;
using UnityEditor;

public static class AustroHungarianNavyImporter
{
    [MenuItem("Tools/Wardrobe/Import Austro-Hungarian Navy Service Dress")]
    public static void Import()
    {
        var parts = new[] {
            new NavyJapanImporter.Part("ServiceCoat", "ServiceCoat", "Chest", "TopUnderlayer",
                NavyJapanImporter.UnderJacket, 1002, 1005) { DisplayName = "Double-Breasted Reefer" },
            new NavyJapanImporter.Part("BoatCloak", "BoatCloak", "Shoulders", null, null) { DisplayName = "Boat Cloak" },
            new NavyJapanImporter.Part("PeakedCap", "PeakedCap", "Helmet", null, null) { DisplayName = "Peaked Cap" }
        };
        NavyJapanImporter.ImportOutfit("NavyAustria", "Austro Hungarian Navy", parts, new[] { "Male" });
        var index = UMAAssetIndexer.Instance;
        var coat = (UMAWardrobeRecipe)index.GetRecipe("AustroHungarianNavyServiceCoatMale_Recipe", false);
        var trousers = index.GetAsset<SlotDataAsset>("RoyalNavyServiceTrousersMale");
        coat.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyAustria/ServiceCoat/CoveredServiceTrousers.asset", trousers, p => p.z > .987f));
        EditorUtility.SetDirty(coat);
        var cap = (UMAWardrobeRecipe)index.GetRecipe("AustroHungarianNavyPeakedCapMale_Recipe", false);
        var hair = index.GetAsset<SlotDataAsset>("bb_Male_Military_Hair_slot");
        cap.MeshHideAssets.Add(ToukaSatomiDressImporter.CreateCoveredSkinMask(
            "Assets/ImportedWardrobe/NavyAustria/PeakedCap/CoveredMilitaryHair.asset", hair, p => p.z > 1.955f));
        EditorUtility.SetDirty(cap);
        ImportPortrait();
    }

    [MenuItem("Tools/Wardrobe/Update Anton Haus Portrait")]
    public static void ImportPortrait() => NavalOfficerPortraitImporter.ImportPresets("ArtSource/Wardrobe/NavyAustria/");
}
