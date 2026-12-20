using UnityEditor;
using UnityEngine;

internal sealed class UniversalAnimationImport : AssetPostprocessor
{
    // Jaw Close at frame zero of the UMA 3 Idle clip.
    private const float ClosedJaw = 1.028553f;

    private void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        if (assetPath != "Assets/CharacterAnimations/UAL1_Standard.fbx" &&
            assetPath != "Assets/CharacterAnimations/UAL2_Standard.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/Catwalk Idle.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@Idle.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@Injured Idle.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@Rifle Run.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@Female Standing Pose Pigeon Toed.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@Female Standing Pose Cross Leg.fbx" &&
            assetPath != "Assets/CharacterAnimations/Mixamo/X Bot@T-Pose.fbx")
            return;

        // These source skeletons have no jaw. Their imported zero muscle value opens a UMA mouth.
        var jaw = EditorCurveBinding.FloatCurve("", typeof(Animator), "Jaw Close");
        AnimationUtility.SetEditorCurve(clip, jaw, AnimationCurve.Constant(0, clip.length, ClosedJaw));
    }
}
