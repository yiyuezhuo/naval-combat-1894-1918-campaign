using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace CharacterAnimations
{
    [DisallowMultipleComponent]
    public sealed class CharacterClipPlayer : MonoBehaviour
    {
        static readonly int FootIKState = Animator.StringToHash("Base Layer.Foot IK");
        static readonly int RawState = Animator.StringToHash("Base Layer.Raw");
        DynamicCharacterAvatar character;
        AnimatorOverrideController controller;
        CharacterClipSettings settings;
        CharacterRetargeting retargeting;
        bool restartAfterBuild;
        AnimationClip slot, clip;
        int state;
        float rate;
        Animator animator;
        AsyncOperationHandle<GameObject> poseProp;
        public float ElapsedSeconds => animator && animator.isInitialized && clip
            ? animator.GetCurrentAnimatorStateInfo(0).normalizedTime * clip.length : 0f;

        public static CharacterClipPlayer Attach(DynamicCharacterAvatar character)
        {
            if (character.TryGetComponent<CharacterClipPlayer>(out var existing)) return existing;
            var player = character.gameObject.AddComponent<CharacterClipPlayer>();
            player.character = character;
            player.settings = CharacterClipSettings.Load();
            player.retargeting = new CharacterRetargeting(character, player.settings);
            var template = Resources.Load<RuntimeAnimatorController>("Character Clip");
            player.slot = template.animationClips[0];
            player.controller = new AnimatorOverrideController(template);
            character.raceAnimationControllers.defaultAnimationController = player.controller;
            character.animationController = player.controller;
            character.CharacterUpdated ??= new UMADataEvent();
            character.CharacterUpdated.AddListener(player.OnCharacterUpdated);
            return player;
        }

        public void Play(AnimationClip next, float speed = 1f, bool footIK = false)
        {
            if (!next) return;
            clip = next;
            rate = speed;
            state = footIK || settings.UsesFootIK(clip) ? FootIKState : RawState;
            restartAfterBuild = retargeting.Select(settings.FindLibrary(clip));
            if (!restartAfterBuild) StartAt(0f);
        }

        void OnCharacterUpdated(UMAData data)
        {
            animator = data.GetComponent<Animator>();
            if (!animator || !clip) return;
            var current = animator.isInitialized ? animator.GetCurrentAnimatorStateInfo(0) : default;
            StartAt(!restartAfterBuild && current.fullPathHash == state ? current.normalizedTime : 0f);
            restartAfterBuild = false;
        }

        void StartAt(float normalizedTime)
        {
            if (!animator) animator = GetComponent<Animator>();
            if (!animator || !animator.avatar) return;
            if (controller[slot] != clip) controller[slot] = clip;
            if (animator.runtimeAnimatorController != controller) animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.speed = rate;
            animator.Play(state, 0, normalizedTime);
            // UMA can replace the hand transform during a character rebuild.
            ClearProp();
            var prop = settings.FindProp(clip);
            if (prop != null && animator.isHuman)
            {
                var anchor = animator.GetBoneTransform(prop.bone);
                if (anchor) poseProp = Addressables.InstantiateAsync(prop.addressablePrefab, anchor, false, false);
            }
        }

        void ClearProp()
        {
            if (!poseProp.IsValid()) return;
            if (poseProp.IsDone && poseProp.Result) poseProp.Result.SetActive(false);
            Addressables.ReleaseInstance(poseProp);
            poseProp = default;
        }

        void OnDestroy()
        {
            ClearProp();
            if (character)
            {
                character.CharacterUpdated?.RemoveListener(OnCharacterUpdated);
                retargeting?.Detach();
            }
            if (controller) Destroy(controller);
        }
    }
}
