using UMA.PoseTools;
using UnityEngine;

[DefaultExecutionOrder(1000)]
public sealed class ShionaHeadExpressions : MonoBehaviour
{
    static readonly int LeftBlink = Shader.PropertyToID("_LeftBlink");
    static readonly int RightBlink = Shader.PropertyToID("_RightBlink");
    MaterialPropertyBlock properties;
    SkinnedMeshRenderer target;
    ExpressionPlayer player;
    Mesh mesh;
    int left, right, mouth, materialIndex;
    float nextBlink;
    public bool EyesClosed { get; set; }

    public void Bind(SkinnedMeshRenderer renderer, ExpressionPlayer expressionPlayer)
    {
        properties ??= new MaterialPropertyBlock();
        target = renderer;
        player = expressionPlayer;
        mesh = renderer.sharedMesh;
        left = mesh.GetBlendShapeIndex("ShionaBlinkLeft");
        right = mesh.GetBlendShapeIndex("ShionaBlinkRight");
        mouth = mesh.GetBlendShapeIndex("ShionaMouthOpen");
        materialIndex = System.Array.FindIndex(renderer.sharedMaterials, m => m && m.HasProperty(LeftBlink));
        if (nextBlink == 0) nextBlink = Time.time + 3;
    }

    void LateUpdate()
    {
        if (!target || target.sharedMesh != mesh || materialIndex < 0 || mesh.GetBlendShapeIndex("ShionaBlinkLeft") != left) return;
        float l = 1, r = 1;
        if (!EyesClosed)
        {
            float elapsed = Time.time - nextBlink;
            float blink = Mathf.Clamp01(1 - Mathf.Abs(elapsed - .09f) / .09f);
            if (elapsed > .18f) nextBlink = Time.time + Random.Range(2.8f, 5.2f);
            l = player ? Mathf.Clamp01(-player.leftEyeOpen_Close) : blink;
            r = player ? Mathf.Clamp01(-player.rightEyeOpen_Close) : blink;
        }
        // The atlas provides the lid surface; the morph narrows the silhouette.
        target.SetBlendShapeWeight(left, l * 45);
        target.SetBlendShapeWeight(right, r * 45);
        if (player && mouth >= 0) target.SetBlendShapeWeight(mouth, Mathf.Clamp01(player.jawOpen_Close) * 100);
        target.GetPropertyBlock(properties, materialIndex);
        properties.SetFloat(LeftBlink, l);
        properties.SetFloat(RightBlink, r);
        properties.SetFloat("_SpeechOpen", player ? Mathf.Clamp01(player.jawOpen_Close) : 0f);
        target.SetPropertyBlock(properties, materialIndex);
    }
}

