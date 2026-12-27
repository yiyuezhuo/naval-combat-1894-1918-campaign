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

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void Install()
    {
        UMAData.SlotProcessingBegun -= FitUnderHat;
        UMAData.SlotProcessingBegun += FitUnderHat;
    }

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
            float height = LimitHeight(p.z, limit);
            if (height == p.z) continue;
            adjusted ??= (Vector3[])vertices.Clone();
            adjusted[i].z = height;
        }
        if (adjusted == null) return;

        OverrideHair(avatar, hair, adjusted);
    }

    // Ease into the ceiling over the last 16 mm, keeping consecutive strands in order.
    static float LimitHeight(float z, float limit)
    {
        const float ease = .016f;
        float above = z - (limit - ease);
        return above <= 0 ? z : limit - ease / (1 + above / ease);
    }

    // Many men's hats have no fit callback. At this point the final cap geometry
    // is available for every wearer, including slots resized by ApplyOfficerCap.
    static void FitUnderHat(UMAData data)
    {
        if (!Application.isPlaying || data is not DynamicCharacterAvatar wearer ||
            !wearer.WardrobeRecipes.TryGetValue("Helmet", out var hat) || !hat ||
            !wearer.WardrobeRecipes.TryGetValue("Hair", out var hair) || !hair) return;

        var race = data.umaRecipe.raceData?.raceName;
        if (race is not ("Human Male 3.0" or "Human Female 3.0" or "Anime Female")) return;
        var slots = data.umaRecipe.slotDataList;
        bool From(SlotData slot, string id) => slot != null && !slot.Suppressed && slot.asset &&
            slot.OverlayCount > 0 && slot.GetOverlay(0)?.mergedFromRecipe == id;

        foreach (var cap in slots)
        {
            if (!From(cap, hat.name) || cap.asset.meshData == null) continue;
            if (!data.VertexOverrides.TryGetValue(cap.slotName, out var fitted))
                fitted = cap.asset.meshData.vertices;
            if (!Crown.TryMeasure(cap.asset.meshData, fitted, race == "Anime Female", out var crown)) continue;

            // Use the actual contributing slots, including ties on multipart UMA hair.
            // Preserve explicit fits (including the authored AnimeFit limits above).
            foreach (var slot in slots)
            {
                if (!From(slot, hair.name) || data.VertexOverrides.ContainsKey(slot.slotName)) continue;
                var source = slot.asset.meshData?.vertices;
                if (source == null) continue;
                Vector3[] adjusted = null;
                for (int i = 0; i < source.Length; i++)
                {
                    var point = crown.Tuck(source[i]);
                    if (point == source[i]) continue;
                    adjusted ??= (Vector3[])source.Clone();
                    adjusted[i] = point;
                }
                if (adjusted != null) OverrideHair(data, slot.asset, adjusted);
            }
            return;
        }
    }

    // UMA 3 bind space in metres. Z is up and positive Y points towards the nape.
    struct Crown
    {
        float centreY, radiusX, frontRadius, backRadius, brim, top;

        public static bool TryMeasure(UMAMeshData mesh, Vector3[] points, bool anime, out Crown fit)
        {
            fit = default;
            if (points == null || points.Length == 0 || mesh.submeshes == null) return false;
            float y = anime ? .039f : .025f;
            // Require a roof over both temples, forehead and back. A central probe
            // alone would mistake a plume or a tilted half-hat for a closed hat.
            float temple = anime ? .092f : .075f;
            float left = 0, right = 0, front = 0, back = 0;
            foreach (var part in mesh.submeshes)
            {
                var tris = part.GetTriangles(0);
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    var a = points[tris[i]];
                    var b = points[tris[i + 1]] - a;
                    var c = points[tris[i + 2]] - a;
                    float det = b.x * c.y - b.y * c.x;
                    if (Mathf.Abs(det) < 1e-10f) continue;
                    float inv = 1 / det;
                    void Probe(float x, float depth, ref float height)
                    {
                        float u = ((x - a.x) * c.y - (depth - a.y) * c.x) * inv;
                        float v = (b.x * (depth - a.y) - b.y * (x - a.x)) * inv;
                        if (u >= -.0001f && v >= -.0001f && u + v <= 1.0001f)
                            height = Mathf.Max(height, a.z + b.z * u + c.z * v);
                    }
                    Probe(-temple, y, ref left);
                    Probe(temple, y, ref right);
                    Probe(0, y - .065f, ref front);
                    Probe(0, y + .065f, ref back);
                }
            }
            float roof = Mathf.Min(Mathf.Min(left, right), Mathf.Min(front, back));
            if (roof < 1.94f) return false;

            // Sample the sides of the band, excluding peaks and trailing ribbons.
            float edge = float.PositiveInfinity, forehead = float.PositiveInfinity;
            foreach (var p in points)
            {
                forehead = Mathf.Min(forehead, p.y);
                if (Mathf.Abs(p.y - y) < .035f && Mathf.Abs(p.x) > .075f)
                    edge = Mathf.Min(edge, p.z);
            }
            if (float.IsInfinity(edge)) return false;
            // Keep the tuck inside the standard fitted hat band for this head.
            // Shallow caps without a visor need extra clearance at the forehead.
            fit.centreY = y;
            fit.radiusX = anime ? .133f : .098f;
            fit.backRadius = anime ? .154f : .115f;
            fit.frontRadius = Mathf.Min(fit.backRadius, y - forehead - .018f);
            fit.brim = anime ? Mathf.Clamp(edge + .002f, 1.898f, 1.973f)
                             : Mathf.Clamp(edge - .006f, 1.85f, 1.936f);
            fit.top = Mathf.Min(roof - .020f, anime ? 2.07f : 2.015f);
            return true;
        }

        public Vector3 Tuck(Vector3 p)
        {
            // Ease bulky hair inside the hat over the last 40 mm below its band.
            // Leave the fringe, sideburns and lower lengths in their original pose.
            float height = p.z - brim;
            if (height <= -.04f) return p;
            float x = p.x / radiusX, y = (p.y - centreY) / (p.y < centreY ? frontRadius : backRadius);
            float r = Mathf.Sqrt(x * x + y * y);
            if (r > .91f)
            {
                float inner = 1 - .09f / (1 + (r - .91f) / .09f);
                float scale = Mathf.SmoothStep(1, inner / r, (height + .04f) / .035f);
                p.x *= scale;
                p.y = centreY + (p.y - centreY) * scale;
                r *= scale;
            }
            float limit = top - .035f * Mathf.Min(1, r * r);
            p.z = LimitHeight(p.z, limit);
            return p;
        }
    }

    static void OverrideHair(UMAData avatar, SlotDataAsset hair, Vector3[] adjusted)
    {
        string slot = hair.slotName;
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
