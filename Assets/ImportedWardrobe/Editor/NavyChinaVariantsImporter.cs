using UnityEditor;
using UnityEngine;
using Part = NavyJapanImporter.Part;

public static class NavyChinaVariantsImporter
{
    private static readonly Part Cap = new Part("Hat", "CapII", "Helmet", null, null) { DisplayName = "Cap II" };
    private static readonly Part[] Parts =
    {
        new Part("Uniform", "UniformII", "Chest", "TopUnderlayer", UnderUniform, 1002, 1005)
            { DisplayName = "Uniform II" },
        new Part("Cape", "Cape", "Shoulders", null, null),
        Cap
    };

    [MenuItem("Tools/Wardrobe/Import Chinese Navy Variants")]
    private static void ImportFromMenu() => Debug.Log(Import());

    public static string Import() => NavyJapanImporter.ImportOutfit("NavyChinaVariants", "Chinese Navy", Parts);

    public static string ImportCap() => NavyJapanImporter.ImportOutfit("NavyChinaVariants", "Chinese Navy", new[] { Cap });

    private static bool UnderUniform(Vector3 point)
    {
        float width = Mathf.Abs(point.x);
        bool torso = width < .235f && point.z > 1.140f && point.z < 1.664f;
        bool arm = width > .185f && width < .585f && point.z > 1.255f && point.z < 1.666f;
        return torso || arm;
    }
}
