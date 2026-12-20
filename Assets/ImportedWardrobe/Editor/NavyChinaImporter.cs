using UnityEditor;
using UnityEngine;
using Part = NavyJapanImporter.Part;

public static class NavyChinaImporter
{
    private static readonly Part[] Parts =
    {
        new Part("Uniform", "Uniform", "Chest", "TopUnderlayer", NavyJapanImporter.UnderJacket, 1002, 1005),
        new Part("Bottom", "Trousers", "Legs", "BottomUnderlayer", NavyJapanImporter.UnderTrousers, 1002, 1004),
        new Part("Hat", "Cap", "Helmet", null, null),
        new Part("Shoes", "Boots", "Feet", null, UnderBoots, 1004)
    };

    [MenuItem("Tools/Wardrobe/Import Chinese Navy Uniform")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import() => NavyJapanImporter.ImportOutfit("NavyChina", "Chinese Navy", Parts);

    private static bool UnderBoots(Vector3 point) => point.z < .375f;
}
