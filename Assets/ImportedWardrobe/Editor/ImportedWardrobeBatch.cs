using UMA;
using UnityEngine;

public static class ImportedWardrobeBatch
{
    // These source folders still supply the shoe and stocking meshes and their shared atlases.
    public static readonly string[] Names =
    {
        "Ceicilia2", "Jiang_Chengxue2", "Licy", "Mizuho", "Rin", "Rin2", "Riri2", "town_bride"
    };

    public static string AtlasId(string source) => WardrobeRecipeNames.PartId(source + "_OriginalShoes") + "Atlas";

    public static SlotDataAsset CreateSlot()
    {
        // Each imported part comes from the first submesh of its exported mesh.
        var slot = ScriptableObject.CreateInstance<SlotDataAsset>();
        slot.sourceSubmeshIndex = 0;
        return slot;
    }
}
