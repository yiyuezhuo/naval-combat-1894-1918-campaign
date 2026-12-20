using UnityEditor;
using UnityEngine;
using Part = NavyJapanImporter.Part;

public static class NavyRussiaImporter
{
    private static readonly Part[] Parts =
    {
        new Part("Uniform", "Uniform", "Chest", "TopUnderlayer", UnderCoat, 1002, 1005),
        new Part("Bottom", "Trousers", "Legs", "BottomUnderlayer", NavyJapanImporter.UnderTrousers, 1002, 1004),
        new Part("Hat", "Cap", "Helmet", null, null),
        new Part("Shoes", "Shoes", "Feet", null, UnderShoes, 1004)
    };

    [MenuItem("Tools/Wardrobe/Import Russian Navy Uniform")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import() => NavyJapanImporter.ImportOutfit("NavyRussia", "Russian Navy", Parts);

    private static bool UnderCoat(Vector3 point)
    {
        float width = Mathf.Abs(point.x);
        return (width < .239f && point.z > 1.18f && point.z < 1.67f)
            || (width > .132f && width < .558f && point.z > 1.273f && point.z < 1.687f)
            || (width > .087f && width < .178f && point.z > 1.65f && point.z < 1.705f);
    }

    private static bool UnderShoes(Vector3 point) => point.z < .047f
        || (point.z < .075f && (point.y < .034f || point.y > .093f));
}
