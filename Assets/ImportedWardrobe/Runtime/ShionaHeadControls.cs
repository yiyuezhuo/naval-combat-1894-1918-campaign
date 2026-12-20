using UMA;
using UMA.CharacterSystem;
using UMA.PoseTools;
using UnityEngine;

public sealed class ShionaHeadControls : ScriptableObject
{
    // The original twelfths keep their DNA values. Leave room between them for more styles.
    const float EyeStyleScale = 120f;
    public enum EyeStyle
    {
        Default = 0, Elysia = 10, Hero = 20, Poppy = 30, Vesper = 40, Nocturne = 50, GM = 60,
        Aster = 70, Sakura = 80, Celeste = 90, Yuki = 95, GT = 100, Quill = 105, Lunacia = 110,
        Camellia = 115, Cameo = 120
    }
    public const string EyeStyleDna = "eyeStyle";
    public static float StyleValue(EyeStyle style) => (int)style / EyeStyleScale;
    public DNA eyeStyleDefinition;
    public Texture2D lunaciaPortrait, lunaciaRegions, elysiaPortrait, elysiaRegions;
    public Texture2D poppyPortrait, poppyRegions;
    public Texture2D nocturnePortrait, nocturneRegions, asterPortrait, asterRegions;
    public Texture2D celestePortrait, celesteRegions;
    public Texture2D yukiPortrait, yukiRegions;
    public Texture2D quillPortrait, quillRegions;
    public Texture2D camelliaPortrait, camelliaRegions;
    public UMAMaterial paintedBody;
    public Texture2D vesperPortrait, vesperRegions;
    public Texture2D sakuraPortrait, sakuraRegions, cameoPortrait, cameoRegions;
    public Texture2D heroPortrait, heroRegions, gmPortrait, gmRegions, gtPortrait, gtRegions;
    static readonly int SkinTint = Shader.PropertyToID("_ShionaSkinTint");
    static readonly int IrisTint = Shader.PropertyToID("_AnimeIrisTint");
    static readonly string[] DnaNames = { "eyeSize", "eyeSpacing", "headWidth", "chinSize" };
    static readonly string[] ShapeNames = { "ShionaEyeSize", "ShionaEyeSpacing", "ShionaFaceWidth", "ShionaChinLength" };

    // The indexed creator normally skips morphs. Enable them for this build
    // when the Shiona slot is present. DCA reapplies its defaults on rebuild.
    public void Prepare(UMAData data)
    {
        data.blendShapeSettings.ignoreBlendShapes = false;
        if (!paintedBody) return;
        foreach (var slot in data.umaRecipe.slotDataList)
        {
            if (slot != null && slot.slotName.StartsWith("UMA30_Body_UDIM", System.StringComparison.Ordinal))
                slot.altMaterial = paintedBody;
        }
    }

    static Vector4 SharedTint(OverlayColorData skin)
    {
        if (skin == null) return Vector4.one;
        Color multiplier = skin.color;
        if (skin.HasProperties)
            foreach (var property in skin.PropertyBlock.shaderProperties)
                if (property is UMAColorProperty color && color.name == "_Base_Color")
                    multiplier *= color.Value;
        if (skin.channelAdditiveMask != null && skin.channelAdditiveMask.Length > 0)
        {
            var additive = skin.channelAdditiveMask[0];
            multiplier.r = Mathf.Lerp(multiplier.r, 1, additive.r);
            multiplier.g = Mathf.Lerp(multiplier.g, 1, additive.g);
            multiplier.b = Mathf.Lerp(multiplier.b, 1, additive.b);
        }
        if (QualitySettings.activeColorSpace == ColorSpace.Linear) multiplier = multiplier.linear;
        return new Vector4(multiplier.r, multiplier.g, multiplier.b, 1);
    }

    public void Apply(UMAData data)
    {
        var avatar = data.GetComponent<DynamicCharacterAvatar>();
        if (avatar == null) return;
        var dna = avatar.GetDNA();
        var skin = SharedTint(avatar.GetColor("Skin"));
        var eyes = SharedTint(avatar.GetColor("Eyes"));
        var properties = new MaterialPropertyBlock();
        foreach (var renderer in data.GetRenderers())
        {
            var materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                if (!materials[i] || !materials[i].HasProperty(SkinTint)) continue;
                renderer.GetPropertyBlock(properties, i);
                properties.SetVector(SkinTint, skin);
                if (materials[i].HasProperty(IrisTint)) properties.SetVector(IrisTint, eyes);
                if (materials[i].HasProperty("_ClosedMouth"))
                {
                    properties.SetFloat("_ClosedMouth", dna.TryGetValue("mouthClosed", out var mouth) ? mouth.Value : 0);
                    if (materials[i].HasProperty("_AnimeIrisEnabled") && materials[i].GetFloat("_AnimeIrisEnabled") > 0)
                    {
                        var style = EyeStyle.Default;
                        if (dna.TryGetValue(EyeStyleDna, out var choice) && eyeStyleDefinition)
                        {
                            int index = eyeStyleDefinition.GetChoiceIndex(choice.Value);
                            style = (EyeStyle)Mathf.RoundToInt(EyeStyleScale * eyeStyleDefinition.GetChoiceValue(index));
                        }
                        (Texture2D face, Texture2D region) = style switch
                        {
                            EyeStyle.Lunacia => (lunaciaPortrait, lunaciaRegions),
                            EyeStyle.Elysia => (elysiaPortrait, elysiaRegions),
                            EyeStyle.Poppy => (poppyPortrait, poppyRegions),
                            EyeStyle.Nocturne => (nocturnePortrait, nocturneRegions),
                            EyeStyle.Aster => (asterPortrait, asterRegions),
                            EyeStyle.Celeste => (celestePortrait, celesteRegions),
                            EyeStyle.Yuki => (yukiPortrait, yukiRegions),
                            EyeStyle.Quill => (quillPortrait, quillRegions),
                            EyeStyle.Camellia => (camelliaPortrait, camelliaRegions),
                            EyeStyle.Hero => (heroPortrait, heroRegions),
                            EyeStyle.GM => (gmPortrait, gmRegions),
                            EyeStyle.GT => (gtPortrait, gtRegions),
                            EyeStyle.Vesper => (vesperPortrait, vesperRegions),
                            EyeStyle.Sakura => (sakuraPortrait, sakuraRegions),
                            EyeStyle.Cameo => (cameoPortrait, cameoRegions),
                            _ => (null, null)
                        };
                        properties.SetFloat("_UseEyeStyle", face ? 1 : 0);
                        properties.SetTexture("_ClosedFaceMap", face ? face : materials[i].GetTexture("_ClosedFaceMap"));
                        properties.SetTexture("_SkinRegion", region ? region : materials[i].GetTexture("_SkinRegion"));
                    }
                }
                renderer.SetPropertyBlock(properties, i);
            }
            var mesh = renderer.sharedMesh;
            if (mesh == null || mesh.GetBlendShapeIndex(ShapeNames[0]) < 0) continue;
            for (int i = 0; i < ShapeNames.Length; i++)
            {
                int index = mesh.GetBlendShapeIndex(ShapeNames[i]);
                if (index >= 0 && dna.TryGetValue(DnaNames[i], out var value))
                    renderer.SetBlendShapeWeight(index, (value.Value - .5f) * 200f);
            }
            var player = avatar.GetComponent<ExpressionPlayer>();
            if (Application.isPlaying)
            {
                var driver = renderer.GetComponent<ShionaHeadExpressions>();
                if (driver == null) driver = renderer.gameObject.AddComponent<ShionaHeadExpressions>();
                driver.Bind(renderer, player);
            }
        }
    }
}
