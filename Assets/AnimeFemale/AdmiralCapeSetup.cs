using UMA;
using UnityEngine;

public sealed class AdmiralCapeSetup : ScriptableObject
{
    // The human race can skip blend shapes. Request the two reach correctives
    // for this build only, without changing the avatar's loadBlendShapes option.
    public void Prepare(UMAData data) => data.blendShapeSettings.ignoreBlendShapes = false;

    internal static bool IsCape(SlotData slot) =>
        slot?.slotName is "AdmiralCape" or "RussianAdmiralCape" or "QingAdmiralCape";

    // Run on the hair slot so removing the cape also restores the close fit.
    public void FitHair(UMAData data)
    {
        var slots = data.umaRecipe.slotDataList;
        var hair = System.Array.Find(slots, s => s?.slotName is "RussianAdmiralHair" or "QingAdmiralHair");
        if (hair == null) return;
        var renderer = data.GetRenderer(hair.skinnedMeshRenderer);
        if (!renderer || !renderer.sharedMesh) return;
        int index = renderer.sharedMesh.GetBlendShapeIndex(hair.slotName + "Cape");
        if (index < 0) return;
        bool worn = System.Array.Exists(slots, IsCape);
        renderer.SetBlendShapeWeight(index, worn ? 100f : 0f);
    }

    public void Configure(UMAData data)
    {
        if (!Application.isPlaying) return;
        if (!data.TryGetComponent<AdmiralCapeMotion>(out var motion))
            motion = data.gameObject.AddComponent<AdmiralCapeMotion>();
        motion.Bind(data);
    }
}
