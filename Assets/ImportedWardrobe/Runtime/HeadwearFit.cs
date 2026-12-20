using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

// SlotBeginProcessing runs in UMA bind space before the meshes are combined.
// The fitted vertices belong to this avatar. Never resize a shared slot in place.
[MovedFrom(true, sourceClassName: "NavalCapHeadFit")]
public sealed class HeadwearFit : ScriptableObject
{
    [System.Serializable]
    public struct AnimeFit
    {
        public string slot;
        [Tooltip("Optional wardrobe recipe for a hairstyle that needs extra room.")]
        public string hair;
        public Vector3 scale;
        public Vector3 offset;
        [Tooltip("Optional hair limit in fitted bind space. X/Y are brim slopes, Z is its centre height. Zero disables it.")]
        public Vector3 brim;
        [Tooltip("Space inside the crown above the brim. X/Y are radii, Z is height.")]
        public Vector3 crown;
    }

    [Tooltip("Bind space in metres. X is lateral, Y is depth, Z is up.")]
    public Vector3 pivot = new(0f, .039f, 1.878f);
    public AnimeFit[] animeFits = System.Array.Empty<AnimeFit>();

    public void Apply(UMAData avatar, SlotData cap) => Fit(avatar, cap, false);
    public void ApplyOfficerCap(UMAData avatar, SlotData cap) => Fit(avatar, cap, true);

    void Fit(UMAData avatar, SlotData cap, bool allowHairRoom)
    {
        bool anime = avatar.umaRecipe.raceData.raceName == "Anime Female";
        var wearer = avatar as DynamicCharacterAvatar;
        var hair = wearer != null && wearer.WardrobeRecipes.TryGetValue("Hair", out var recipe) ? recipe : null;
        if (!anime && !(allowHairRoom && hair != null))
        {
            avatar.RemoveVertexOverride(cap.asset);
            return;
        }

        // Existing military headgear and men's formal hats retain their original fit.
        var origin = new Vector3(0f, .025f, 1.89f);
        var scale = Vector3.one * (anime ? 1.28f : 1.12f);
        var offset = anime ? new Vector3(0f, .018f, .053f) : new Vector3(0f, 0f, .006f);
        if (anime)
        {
            AnimeFit selected = default;
            foreach (var fit in animeFits)
            {
                if (fit.slot != cap.slotName) continue;
                bool specific = !string.IsNullOrEmpty(fit.hair);
                if (specific && fit.hair != hair?.name) continue;
                origin = pivot;
                selected = fit;
                scale = fit.scale;
                offset = fit.offset;
                if (specific) break;
            }
            if (selected.brim.z > 0 && hair != null)
                FitCrown(avatar, hair.name, selected, origin + offset);
        }

        var source = cap.asset.meshData.vertices;
        var fitted = new Vector3[source.Length];
        for (int i = 0; i < fitted.Length; i++)
            fitted[i] = origin + Vector3.Scale(source[i] - origin, scale) + offset;
        avatar.AddVertexOverride(cap.asset, fitted);
    }

    static void FitCrown(UMAData avatar, string hairRecipe, AnimeFit fit, Vector3 centre)
    {
        // Only single-piece project hairstyles with a matching slot are eligible.
        const string suffix = "_Wardrobe";
        if (!hairRecipe.EndsWith(suffix, System.StringComparison.Ordinal)) return;
        string slot = hairRecipe[..^suffix.Length];
        var hair = avatar.umaRecipe.GetSlot(slot)?.asset;
        if (!hair || avatar.VertexOverrides.ContainsKey(slot)) return;

        var radius = fit.crown;
        if (radius.x <= 0 || radius.y <= 0) return;
        var vertices = hair.meshData.vertices;
        Vector3[] adjusted = null;
        for (int i = 0; i < vertices.Length; ++i)
        {
            var p = vertices[i];
            float x = p.x - centre.x, y = p.y - centre.y;
            float r2 = x * x / (radius.x * radius.x) + y * y / (radius.y * radius.y);
            float limit = fit.brim.z + x * fit.brim.x + y * fit.brim.y + radius.z * Mathf.Max(0, 1 - r2);
            // Ease into the ceiling over the last 16 mm, keeping consecutive strands in order.
            float above = p.z - (limit - .016f);
            if (above <= 0) continue;
            adjusted ??= (Vector3[])vertices.Clone();
            adjusted[i].z = limit - .016f / (1 + above / .016f);
        }
        if (adjusted == null) return;

        avatar.AddVertexOverride(hair, adjusted);
        // UMA retains overrides between wardrobe changes. Restore our own on the
        // next build, even when the hat is no longer present to receive a callback.
        avatar.CharacterBegun ??= new UMADataEvent();
        avatar.CharacterBegun.AddListener(Restore);
        void Restore(UMAData data)
        {
            data.CharacterBegun.RemoveListener(Restore);
            if (data.VertexOverrides.TryGetValue(slot, out var current) && current == adjusted)
                data.VertexOverrides.Remove(slot);
        }
    }
}
