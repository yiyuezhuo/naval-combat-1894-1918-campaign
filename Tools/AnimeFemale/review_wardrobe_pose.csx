// Run with Unity script eval in Index Based Character Creator Play Mode.
// Select the appearance and clip first. Change phase in a scratch copy for other frames.
using System.IO;
using UMA.CharacterSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

const float phase = 0.25f;
const int size = 704;
const float halfHeight = 1.23f;
var creator = UnityEngine.Object.FindAnyObjectByType<IndexedCharacters.IndexCharacterCreator>();
if (!EditorApplication.isPlaying || EditorApplication.isPaused || !creator)
    throw new System.InvalidOperationException("Run in unpaused Creator Play Mode.");
var avatar = creator.GetComponentInChildren<DynamicCharacterAvatar>();
var animator = avatar ? avatar.GetComponent<Animator>() : null;
if (!animator || !animator.isInitialized || avatar.UpdatePending() || animator.IsInTransition(0))
    throw new System.InvalidOperationException("Wait for the avatar and animation to settle.");
var root = creator.GetComponent<UIDocument>().rootVisualElement;
var library = root.Q<DropdownField>("animationLibrary").value;
var motion = root.Q<DropdownField>("animationClip").value;
var active = animator.GetCurrentAnimatorClipInfo(0);
if (active.Length != 1 || !active[0].clip || active[0].clip.name != motion)
    throw new System.InvalidOperationException("The current clip does not match the Creator selection.");
var clip = active[0].clip;
var original = animator.GetCurrentAnimatorStateInfo(0);
var speed = animator.speed;
var angles = new[] { 0, 35, 90, 180 };
var dir = Path.Combine("AgentPreview", "WardrobeReview", System.DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
Directory.CreateDirectory(dir);
var cameraObject = new GameObject("Wardrobe review") { hideFlags = HideFlags.HideAndDontSave };
var cam = cameraObject.AddComponent<Camera>();
cam.enabled = false;
cam.orthographic = true;
cam.orthographicSize = halfHeight;
cam.aspect = 1;
cam.farClipPlane = 6;
cam.clearFlags = CameraClearFlags.SolidColor;
cam.backgroundColor = new Color(.29f, .34f, .39f);
try
{
    animator.speed = 0;
    animator.Play(original.fullPathHash, 0, phase);
    animator.Update(0);
    // Let LateUpdate settle the skirt and any sleeve bones before sampling all views.
    var frame = Time.frameCount;
    await Wait.Until(() => Time.frameCount >= frame + 3);
    if (!avatar || !animator || avatar.UpdatePending() || animator.GetCurrentAnimatorClipInfo(0).Length != 1 ||
        animator.GetCurrentAnimatorClipInfo(0)[0].clip != clip ||
        Mathf.Abs(animator.GetCurrentAnimatorStateInfo(0).normalizedTime - phase) > .002f)
        throw new System.InvalidOperationException("Pose changed during capture. Wait for the build to finish.");

    var pivot = avatar.transform.position + Vector3.up * 1.04f;
    var previous = RenderTexture.active;
    var rt = RenderTexture.GetTemporary(size, size, 24);
    var strip = new Texture2D(size * angles.Length, size, TextureFormat.RGB24, false);
    try
    {
        cam.targetTexture = rt;
        for (int i = 0; i < angles.Length; i++)
        {
            cam.transform.position = pivot + Quaternion.Euler(0, angles[i], 0) * avatar.transform.forward * 4;
            cam.transform.LookAt(pivot);
            cam.Render();
            RenderTexture.active = rt;
            strip.ReadPixels(new Rect(0, 0, size, size), i * size, 0);
        }
        strip.Apply();
        File.WriteAllBytes(Path.Combine(dir, "views.png"), strip.EncodeToPNG());
        File.WriteAllText(Path.Combine(dir, "appearance.txt"), avatar.GetAvatarDefinition(true, true).ToCompressedString());
        File.WriteAllLines(Path.Combine(dir, "pose.txt"), new[] {
            avatar.activeRace.name, library, motion, AssetDatabase.GetAssetPath(clip),
            $"Normalized time {phase}, orthographic half-height {halfHeight}, angles {string.Join(", ", angles)}"
        });
    }
    finally
    {
        cam.targetTexture = null;
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(rt);
        UnityEngine.Object.DestroyImmediate(strip);
    }
}
finally
{
    UnityEngine.Object.DestroyImmediate(cameraObject);
    if (animator)
    {
        animator.speed = speed;
        if (animator.isInitialized && animator.GetCurrentAnimatorStateInfo(0).fullPathHash == original.fullPathHash &&
            animator.GetCurrentAnimatorClipInfo(0).Length == 1 && animator.GetCurrentAnimatorClipInfo(0)[0].clip == clip)
        {
            animator.Play(original.fullPathHash, 0, original.normalizedTime);
            animator.Update(0);
        }
    }
}
return dir;
