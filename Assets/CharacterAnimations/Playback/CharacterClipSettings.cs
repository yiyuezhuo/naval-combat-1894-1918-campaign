using System;
using UMA;
using UMA.CharacterSystem;
using UnityEngine;
using UnityEngine.AddressableAssets;

namespace CharacterAnimations
{
    public sealed class CharacterClipSettings : ScriptableObject
    {
        [Serializable]
        public sealed class Library
        {
            [SerializeField] AnimationClip[] clips;
            [SerializeField] UmaTPose female, male;
            public AnimationClip[] Clips => clips;
            internal UmaTPose Pose(bool useFemale) => useFemale ? female : male;
        }

        [SerializeField] AnimationClip[] footIKClips;
        // Optional props are part of the pose, independent of the UMA wardrobe.
        [Serializable]
        internal sealed class PoseProp
        {
            public AnimationClip clip;
            public HumanBodyBones bone = HumanBodyBones.RightHand;
            // A direct prefab reference would pull shared wardrobe textures into Resources.
            public AssetReferenceGameObject addressablePrefab;
        }
        [SerializeField] PoseProp[] poseProps = Array.Empty<PoseProp>();
        internal PoseProp FindProp(AnimationClip clip)
        {
            foreach (var prop in poseProps)
                if (prop.clip == clip && prop.addressablePrefab?.RuntimeKeyIsValid() == true) return prop;
            return null;
        }
        [SerializeField] AnimationClip umaIdle, umaRun;
        public AnimationClip UmaIdle => umaIdle;
        public AnimationClip UmaRun => umaRun;
        [SerializeField] UmaTPose stockFemale, stockMale;
        [SerializeField] Library libraryOne, libraryTwo, mixamo, custom;
        public Library LibraryOne => libraryOne;
        public Library LibraryTwo => libraryTwo;
        public Library Mixamo => mixamo;
        public Library Custom => custom;

        public static CharacterClipSettings Load() => Resources.Load<CharacterClipSettings>("Character Clip Settings");
        public bool UsesFootIK(AnimationClip clip) => Array.IndexOf(footIKClips, clip) >= 0;

        internal Library FindLibrary(AnimationClip clip)
        {
            if (Array.IndexOf(libraryOne.Clips, clip) >= 0) return libraryOne;
            if (Array.IndexOf(libraryTwo.Clips, clip) >= 0) return libraryTwo;
            if (Array.IndexOf(mixamo.Clips, clip) >= 0) return mixamo;
            if (custom?.Clips != null && Array.IndexOf(custom.Clips, clip) >= 0) return custom;
            return null;
        }

        internal UmaTPose Resolve(Library library, UmaTPose original)
        {
            if (library == null || !original) return null;
            if (original == stockFemale) return library.Pose(true);
            if (original == stockMale) return library.Pose(false);
            return null;
        }

        // These controllers play one external library throughout the character's lifetime.
        public static void ConfigureController(DynamicCharacterAvatar character, RuntimeAnimatorController controller)
        {
            if (!controller) return;
            var clips = controller.animationClips;
            if (clips.Length == 0) return;
            var settings = Load();
            var library = settings.FindLibrary(clips[0]);
            if (library == null || !Array.TrueForAll(clips, clip => settings.FindLibrary(clip) == library)) return;
            new CharacterRetargeting(character, settings).Select(library);
        }

        // A Playables mixer has a single Avatar. Both inputs must use the same
        // retargeting poses, even when the clips belong to different libraries.
        public void ConfigureBlend(DynamicCharacterAvatar character, AnimationClip idle, AnimationClip gesture)
        {
            var library = FindLibrary(idle);
            var other = gesture ? FindLibrary(gesture) : library;
            if (library?.Pose(true) != other?.Pose(true) || library?.Pose(false) != other?.Pose(false))
                throw new ArgumentException($"Incompatible character poses for {idle.name} and {gesture.name}.");
            new CharacterRetargeting(character, this).Select(library);
        }
    }

    // UMA applies the selected pose before DNA and builds the Animator Avatar itself.
    internal sealed class CharacterRetargeting
    {
        readonly DynamicCharacterAvatar character;
        readonly CharacterClipSettings settings;
        CharacterClipSettings.Library library;
        UmaTPose applied, originalOverride;
        bool restoreKeepAvatar;

        public CharacterRetargeting(DynamicCharacterAvatar character, CharacterClipSettings settings)
        {
            this.character = character;
            this.settings = settings;
            character.CharacterBegun ??= new UMADataEvent();
            character.CharacterBegun.AddListener(BeginBuild);
            character.CharacterUpdated ??= new UMADataEvent();
            character.CharacterUpdated.AddListener(EndBuild);
        }

        UmaTPose DesiredOverride()
        {
            if (!applied || character.OverrideTpose != applied)
                originalOverride = character.OverrideTpose;
            var baseline = originalOverride ? originalOverride : character.umaRecipe?.raceData?.TPose;
            return settings.Resolve(library, baseline) ?? originalOverride;
        }

        public bool Select(CharacterClipSettings.Library next)
        {
            library = next;
            if (!character.animator || character.OverrideTpose == DesiredOverride()) return false;
            character.Dirty(true, false, false);
            return true;
        }

        void BeginBuild(UMAData data)
        {
            var desired = DesiredOverride();
            if (data.OverrideTpose == desired) return;
            applied = desired != originalOverride ? desired : null;
            data.OverrideTpose = desired;
            data.isShapeDirty = true;
            if (data.KeepAvatar)
            {
                data.KeepAvatar = false;
                restoreKeepAvatar = true;
            }
        }

        void EndBuild(UMAData data)
        {
            if (restoreKeepAvatar) data.KeepAvatar = true;
            restoreKeepAvatar = false;
        }

        public void Detach()
        {
            character.CharacterBegun.RemoveListener(BeginBuild);
            character.CharacterUpdated.RemoveListener(EndBuild);
            if (applied && character.OverrideTpose == applied)
            {
                character.OverrideTpose = originalOverride;
                if (character.isActiveAndEnabled) character.Dirty(true, false, false);
            }
            EndBuild(character);
        }
    }
}
